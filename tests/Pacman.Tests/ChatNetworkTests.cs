using System.Net;
using System.Net.Sockets;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class ChatNetworkTests : IAsyncLifetime
{
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(12));
    private readonly PacmanTcpServer _server = new(IPAddress.Loopback, 0);
    private CancellationToken Token => _timeout.Token;

    public Task InitializeAsync() => _server.StartAsync(Token);

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        _timeout.Dispose();
    }

    private Task<NetworkTestClient> Connect(string name) =>
        NetworkTestClient.ConnectAsync(_server.LocalEndPoint!, name, Token);

    private async Task<Guid> Create(NetworkTestClient client)
    {
        await client.SendAsync(new CreateRoomMessage(), Token);
        return (await client.ReceiveUntilAsync<RoomJoinedMessage>(cancellationToken: Token)).RoomId;
    }

    private async Task Join(NetworkTestClient client, Guid room)
    {
        await client.SendAsync(new JoinRoomMessage(room), Token);
        await client.ReceiveUntilAsync<RoomJoinedMessage>(cancellationToken: Token);
    }

    private async Task<ChatMessage> Say(NetworkTestClient client, string text)
    {
        await client.SendAsync(new SendChatMessage(text), Token);
        return await client.ReceiveUntilAsync<ChatMessage>(cancellationToken: Token);
    }

    // A pong fences earlier sends on this stream without a timing-based negative assertion.
    private async Task AssertNoChatUntilPong(NetworkTestClient client)
    {
        Guid id = Guid.NewGuid();
        await client.SendAsync(new PingMessage(id), Token);
        while (true)
        {
            ProtocolMessage? next = await client.Transport.ReceiveAsync(Token);
            Assert.NotNull(next);
            Assert.IsNotType<ChatMessage>(next);
            if (next is PongMessage pong)
            {
                Assert.Equal(id, pong.RequestId);
                return;
            }
        }
    }

    [Fact]
    public async Task FirstMessageMustStillBeHello()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(_server.LocalEndPoint!, Token);
        using var transport = new SocketMessageTransport(socket);
        await transport.SendAsync(new SendChatMessage("hello"), Token);
        Assert.Equal(ProtocolErrorCodes.ExpectedHello, Assert.IsType<ErrorMessage>(await transport.ReceiveAsync(Token)).Code);
        Assert.Null(await transport.ReceiveAsync(Token));
    }

    [Fact]
    public async Task LobbyEchoAndPeerReceiveSameTrimmedUnicodeMessageOnce()
    {
        await using var a = await Connect("Арслан");
        await using var b = await Connect("Bob");
        var echo = await Say(a, "  Привет, мир! 🌍  ");
        Assert.Equal("Арслан", echo.SenderName);
        Assert.Equal("Привет, мир! 🌍", echo.Text);
        Assert.Equal("lobby", echo.Channel);
        Assert.Null(echo.RoomId);
        Assert.Equal(TimeSpan.Zero, echo.SentAtUtc.Offset);
        Assert.Equal(echo, await b.ReceiveUntilAsync<ChatMessage>(cancellationToken: Token));
        await AssertNoChatUntilPong(a);
        await AssertNoChatUntilPong(b);
    }

    [Fact]
    public async Task WaitingRoomIsIsolatedAndLeavingRestoresLobby()
    {
        await using var a = await Connect("Alice");
        await using var b = await Connect("Bob");
        Guid room = await Create(a);
        var echo = await Say(a, "waiting");
        Assert.Equal(room, echo.RoomId);
        Assert.Equal("room", echo.Channel);
        await AssertNoChatUntilPong(b);
        await Say(b, "public");
        await AssertNoChatUntilPong(a);
        await a.SendAsync(new LeaveRoomMessage(), Token);
        await a.ReceiveUntilAsync<RoomLeftMessage>(cancellationToken: Token);
        var returned = await Say(a, "back");
        Assert.Null(returned.RoomId);
        Assert.Equal(returned, await b.ReceiveUntilAsync<ChatMessage>(cancellationToken: Token));
    }

    [Fact]
    public async Task RunningRoomsAndLobbyAreIsolatedWhileSnapshotsContinue()
    {
        await using var a = await Connect("Alice");
        await using var b = await Connect("Bob");
        await using var c = await Connect("Carol");
        await using var d = await Connect("Dave");
        await using var lobby = await Connect("Lobby");
        Guid room = await Create(a);
        await Join(b, room);
        await Join(d, await Create(c));
        var before = await b.ReceiveUntilAsync<GameStateMessage>(cancellationToken: Token);

        var echo = await Say(a, "room A");
        Assert.Equal(room, echo.RoomId);
        Assert.Equal(echo, await b.ReceiveUntilAsync<ChatMessage>(cancellationToken: Token));
        await AssertNoChatUntilPong(c);
        await AssertNoChatUntilPong(d);
        await AssertNoChatUntilPong(lobby);
        await Say(lobby, "lobby");
        await AssertNoChatUntilPong(b);
        await AssertNoChatUntilPong(c);
        await b.ReceiveUntilAsync<GameStateMessage>(
            m => m.State.SnapshotNumber > before.State.SnapshotNumber, Token);
    }

    [Fact]
    public async Task SimultaneousRoomMessagesArriveOnBothSockets()
    {
        await using var a = await Connect("Alice");
        await using var b = await Connect("Bob");
        await Join(b, await Create(a));
        await a.ReceiveUntilAsync<GameStateMessage>(cancellationToken: Token);
        await Task.WhenAll(a.SendAsync(new SendChatMessage("a"), Token).AsTask(),
            b.SendAsync(new SendChatMessage("b"), Token).AsTask());
        foreach (var client in new[] { a, b })
        {
            var first = await client.ReceiveUntilAsync<ChatMessage>(cancellationToken: Token);
            var second = await client.ReceiveUntilAsync<ChatMessage>(cancellationToken: Token);
            Assert.Equal(["a", "b"], new[] { first.Text, second.Text }.Order());
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a\rb")]
    [InlineData("a\n")]
    [InlineData("\tabc")]
    [InlineData("x\0y")]
    [InlineData("a\u2028b")]
    [InlineData("a\u2029b")]
    public async Task InvalidContentIsRecoverable(string text)
    {
        await using var a = await Connect("Alice");
        await a.SendAsync(new SendChatMessage(text), Token);
        Assert.Equal(ProtocolErrorCodes.InvalidChatMessage, Assert.IsType<ErrorMessage>(await a.Transport.ReceiveAsync(Token)).Code);
        await AssertNoChatUntilPong(a);
        Assert.Equal("ok", (await Say(a, "ok")).Text);
    }

    [Fact]
    public async Task LimitCountsUnicodeScalarsNotUtf16Units()
    {
        await using var a = await Connect("Alice");
        string text = string.Concat(Enumerable.Repeat("🌍", 150));
        Assert.Equal(text, (await Say(a, text)).Text);
        await a.SendAsync(new SendChatMessage(text + "я"), Token);
        Assert.Equal(ProtocolErrorCodes.InvalidChatMessage, (await a.ReceiveUntilAsync<ErrorMessage>(cancellationToken: Token)).Code);
    }

    [Theory]
    [InlineData("senderName")]
    [InlineData("roomId")]
    [InlineData("channel")]
    [InlineData("senderId")]
    [InlineData("recipientId")]
    [InlineData("sentAtUtc")]
    public async Task ExtraFieldsAreRejectedByStrictSchema(string field)
    {
        await using var client = await Connect("Alice");
        await client.SendRawJsonAsync($$"""{"type":"send_chat","text":"ok","{{field}}":"{{Guid.NewGuid()}}"}""", Token);
        Assert.Equal(ProtocolErrorCodes.InvalidMessage, Assert.IsType<ErrorMessage>(await client.Transport.ReceiveAsync(Token)).Code);
        Assert.Null(await client.Transport.ReceiveAsync(Token));
    }

    [Fact]
    public async Task RateLimitIsPerSessionAndDoesNotBlockHeartbeatOrLobby()
    {
        await using var a = await Connect("Alice");
        await using var b = await Connect("Alice");
        for (int i = 0; i < 6; i++)
            await a.SendAsync(new SendChatMessage(i.ToString()), Token);
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(i.ToString(), (await a.ReceiveUntilAsync<ChatMessage>(cancellationToken: Token)).Text);
            await b.ReceiveUntilAsync<ChatMessage>(cancellationToken: Token);
        }
        Assert.Equal(ProtocolErrorCodes.ChatRateLimited, Assert.IsType<ErrorMessage>(await a.Transport.ReceiveAsync(Token)).Code);
        await AssertNoChatUntilPong(a);
        await AssertNoChatUntilPong(b);
        Assert.Equal("independent", (await Say(b, "independent")).Text);
        await Create(a);
    }

    [Fact]
    public async Task DisconnectDoesNotBreakOtherDeliveries()
    {
        await using var a = await Connect("Alice");
        await using var b = await Connect("Bob");
        await using var c = await Connect("Carol");
        var echo = Say(a, "still connected");
        await b.DisposeAsync();
        Assert.Equal(await echo, await c.ReceiveUntilAsync<ChatMessage>(cancellationToken: Token));
        await AssertNoChatUntilPong(a);
    }
}
