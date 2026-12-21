using System.Text;
using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class ClientChatTests
{
    private readonly Sender _sender = new();
    private readonly ClientGameStateStore _store = new();
    private readonly ClientChatController _chat;

    public ClientChatTests()
    {
        _store.Apply(new ConnectionStateChangedEvent(NetworkConnectionState.Connected));
        _chat = new ClientChatController(_sender);
    }

    [Fact]
    public void RequestHasOnlyTypeAndText()
    {
        var request = new SendChatMessage("Привет! 🌍");
        var json = ProtocolSerializer.Serialize(request);
        Assert.Equal(request, ProtocolSerializer.Deserialize(json));
        using var document = System.Text.Json.JsonDocument.Parse(json);
        Assert.Equal(2, document.RootElement.EnumerateObject().Count());
        Assert.Equal("send_chat", document.RootElement.GetProperty("type").GetString());
        Assert.Equal(request.Text, document.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public void Utf8RoomResponsePreservesServerFields()
    {
        var message = new ChatMessage("Алёна", "Здравствуй, мир!", "room", Guid.NewGuid(), DateTimeOffset.UtcNow);
        var bytes = ProtocolSerializer.Serialize(message);
        Assert.Equal(message, ProtocolSerializer.Deserialize(bytes));
        Assert.Contains("\"type\":\"chat_message\"", Encoding.UTF8.GetString(bytes));
        var request = ProtocolSerializer.Deserialize("""{"type":"send_chat","text":"Ёж"}"""u8);
        Assert.Equal("Ёж", Assert.IsType<SendChatMessage>(request).Text);
    }

    [Fact]
    public void ChatConsumesOpeningCharacterAndEscapeFrame()
    {
        Assert.True(Frame("y", open: true));
        Assert.True(_chat.IsOpen);
        Assert.Empty(_chat.Input);
        Assert.True(Frame(escape: true));
        Assert.False(_chat.IsOpen);
        Assert.False(Frame());
    }

    [Fact]
    public void OtherModalsCannotOpenChat()
    {
        Assert.False(Frame("y", open: true, allowed: false));
        Assert.False(_chat.IsOpen);
    }

    [Theory]
    [InlineData("WASD")]
    [InlineData("L")]
    [InlineData("CRTG")]
    [InlineData("Привет")]
    public void HotkeysAreOnlyTextWhileChatIsOpen(string text)
    {
        Frame(open: true);
        Assert.True(Frame(text));
        Assert.Equal(text, _chat.Input);
        Assert.Empty(_sender.Messages);
        Assert.True(Frame(enter: true));
        Assert.Equal(new SendChatMessage(text), Assert.Single(_sender.Messages));
    }

    [Fact]
    public void EmptyEnterIsConsumedWithoutSending()
    {
        Frame(open: true);
        Assert.True(Frame(enter: true));
        Assert.True(Frame("  ", enter: true));
        Assert.Empty(_sender.Messages);
    }

    [Fact]
    public void OnlyServerEchoAppearsInHistory()
    {
        Frame(open: true);
        Frame(" hello ", enter: true);
        Frame();
        Assert.Empty(_chat.Input);
        Assert.Empty(_chat.History);
        Receive("hello");
        Assert.Equal("hello", Assert.Single(_chat.History).Text);
        Assert.Equal(0, _chat.Unread);
    }

    [Fact]
    public void UnicodeEditingNeverSplitsSurrogatesOrCombiningMarks()
    {
        Frame(open: true);
        Frame("я🌍е\u0301");
        Frame(back: true);
        Assert.Equal("я🌍", _chat.Input);
        Frame(back: true);
        Assert.Equal("я", _chat.Input);
        Frame(string.Concat(Enumerable.Repeat("🌍", 150)));
        Assert.Equal(150, _chat.Length);
        Assert.Equal(299, _chat.Input.Length);
    }

    [Fact]
    public void HistoryAndUnreadAreBounded()
    {
        for (int i = 0; i < 40; i++) Receive(i.ToString());
        Assert.Equal(30, _chat.History.Count);
        Assert.Equal("10", _chat.History.First().Text);
        Assert.Equal(30, _chat.Unread);
        Frame(open: true);
        Assert.Equal(0, _chat.Unread);
    }

    [Fact]
    public void RoomChangesClearDraftHistoryAndRejectOldChannel()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        Receive("lobby");
        Apply(new RoomJoinedMessage(a, Guid.NewGuid(), 1));
        Assert.Empty(_chat.History);
        Receive("room A", a);
        Frame(open: true);
        Frame("draft");
        Apply(new RoomLeftMessage(a));
        Assert.False(_chat.IsOpen);
        Assert.Empty(_chat.Input);
        Assert.Equal("lobby", _chat.Channel);
        Apply(new RoomJoinedMessage(b, Guid.NewGuid(), 1));
        Receive("late A", a);
        Receive("late lobby");
        Receive("room B", b);
        Assert.Equal("room B", Assert.Single(_chat.History).Text);
    }

    [Fact]
    public void GameOverClosesChatAndConsumesReturnKeyInSameFrame()
    {
        var room = Guid.NewGuid();
        Apply(new RoomJoinedMessage(room, Guid.NewGuid(), 1));
        Frame(open: true);
        Apply(new GameOverMessage(new GameStateDto(room, "finished", 3, 5, 5, [], [], [], [], 0, null)));
        Assert.False(_chat.IsOpen);
        Assert.True(Frame(enter: true));
        Assert.False(Frame(open: true));
        Assert.Empty(_sender.Messages);
    }

    [Fact]
    public void DisconnectClosesAndClearsChat()
    {
        Frame(open: true);
        Receive("last");
        _sender.State = NetworkConnectionState.Disconnected;
        _store.Apply(new ConnectionStateChangedEvent(_sender.State));
        _chat.Synchronize(_store);
        Assert.False(_chat.IsOpen);
        Assert.Empty(_chat.History);
    }

    [Fact]
    public void PendingSendCannotBeDuplicatedOrRestoreOldRoomDraft()
    {
        var gate = new TaskCompletionSource();
        _sender.Gate = gate.Task;
        Frame(open: true);
        Frame("test", enter: true);
        Frame(enter: true);
        Assert.Single(_sender.Messages);
        Assert.Equal("test", _chat.Input);
        Apply(new RoomJoinedMessage(Guid.NewGuid(), Guid.NewGuid(), 1));
        Frame();
        gate.SetResult();
        Frame(open: true);
        Assert.Empty(_chat.Input);
        Assert.Empty(_chat.History);
    }

    [Fact]
    public void FailedSendKeepsDraftAndShowsSafeError()
    {
        _sender.Fail = true;
        Frame(open: true);
        Frame("draft", enter: true);
        Frame();
        Assert.Equal("draft", _chat.Input);
        Assert.Equal("Could not send message.", _chat.Error);
    }

    [Fact]
    public void RateLimitIsShownOnlyInChat()
    {
        Frame(open: true);
        _chat.HandleEvent(new MessageReceivedEvent(new ErrorMessage(ProtocolErrorCodes.ChatRateLimited, "ignored")), _store);
        Assert.Contains("5 messages", _chat.Error);
        Assert.True(_chat.IsOpen);
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(640, 480)]
    public void LongLinesFitAfterScalingWithoutLosingCharacters(int width, int height)
    {
        var viewport = UiViewport.Create(width, height);
        string text = string.Concat(Enumerable.Repeat("Ш🌍е\u0301", 37));
        static int Measure(string value) => value.EnumerateRunes().Count() * 18;
        var lines = ChatLayout.Wrap(text, ChatLayout.BodyWidth, Measure).ToArray();
        Assert.Equal(text, string.Concat(lines));
        Assert.InRange(lines.Length, 2, 7);
        Assert.All(lines, line =>
        {
            Assert.True(Measure(line) <= ChatLayout.BodyWidth);
            Assert.False(line.StartsWith('\u0301'));
            Assert.DoesNotContain("�", line);
        });
        Assert.True((ChatLayout.Width + UiStyle.Margin * 2) * viewport.Scale <= width);
        Assert.True(564 * viewport.Scale < height);
    }

    private bool Frame(string text = "", bool open = false, bool escape = false,
        bool back = false, bool enter = false, bool allowed = true)
    {
        var input = new Queue<int>(text.EnumerateRunes().Select(r => r.Value));
        return _chat.HandleInput(allowed, open, escape, back, enter, () => input.TryDequeue(out int c) ? c : 0);
    }

    private void Apply(ProtocolMessage message)
    {
        Assert.True(_store.Apply(new MessageReceivedEvent(message)));
        _chat.Synchronize(_store);
    }

    private void Receive(string text, Guid? room = null) =>
        _chat.HandleEvent(new MessageReceivedEvent(new ChatMessage(
            "Peer", text, room is null ? "lobby" : "room", room, DateTimeOffset.UtcNow)), _store);

    private sealed class Sender : IClientChatSender
    {
        public NetworkConnectionState State { get; set; } = NetworkConnectionState.Connected;
        public List<ProtocolMessage> Messages { get; } = [];
        public bool Fail { get; set; }
        public Task Gate { get; set; } = Task.CompletedTask;

        public ValueTask SendAsync(ProtocolMessage message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Fail ? ValueTask.FromException(new IOException("internal")) : new ValueTask(Gate);
        }
    }
}
