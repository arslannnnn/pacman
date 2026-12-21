using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class ClientInputControllerTests
{
    private static readonly Guid PlayerId =
        Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid OpponentId =
        Guid.Parse("10000000-0000-0000-0000-000000000002");

    [Theory]
    [InlineData("W", "up")]
    [InlineData("A", "left")]
    [InlineData("S", "down")]
    [InlineData("D", "right")]
    public void MapsWasdKeys(string key, string expectedDirection)
    {
        Assert.Equal(expectedDirection, ClientInputController.SelectDirection(CreateKeys(key)));
    }

    [Theory]
    [InlineData("Up", "up")]
    [InlineData("Left", "left")]
    [InlineData("Down", "down")]
    [InlineData("Right", "right")]
    public void MapsArrowKeys(string key, string expectedDirection)
    {
        Assert.Equal(expectedDirection, ClientInputController.SelectDirection(CreateKeys(key)));
    }

    [Fact]
    public async Task DoesNotSendWhileRoomIsWaiting()
    {
        var sender = new RecordingInputSender();
        ClientGameStateStore store = CreateWaitingStore(Guid.NewGuid());
        var controller = new ClientInputController(sender, store);

        bool sent = await controller.TrySendAsync(CreateKeys("W"));

        Assert.False(sent);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task DoesNotSendFromLobby()
    {
        var sender = new RecordingInputSender();
        var controller = new ClientInputController(sender, new ClientGameStateStore());

        bool sent = await controller.TrySendAsync(CreateKeys("A"));

        Assert.False(sent);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task DoesNotSendAfterGameOver()
    {
        var sender = new RecordingInputSender();
        ClientGameStateStore store = CreateRunningStore(Guid.NewGuid());
        Guid roomId = store.CurrentRoomId!.Value;
        Apply(store, new GameOverMessage(CreateState(roomId, "finished", 2)));
        var controller = new ClientInputController(sender, store);

        bool sent = await controller.TrySendAsync(CreateKeys("S"));

        Assert.False(sent);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task DoesNotSendAfterDisconnect()
    {
        var sender = new RecordingInputSender
        {
            State = NetworkConnectionState.Disconnected,
        };
        var controller = new ClientInputController(sender, CreateRunningStore(Guid.NewGuid()));

        bool sent = await controller.TrySendAsync(CreateKeys("D"));

        Assert.False(sent);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task SendsFirstDirection()
    {
        var sender = new RecordingInputSender();
        var controller = new ClientInputController(sender, CreateRunningStore(Guid.NewGuid()));

        bool sent = await controller.TrySendAsync(CreateKeys("D"));

        Assert.True(sent);
        Assert.Equal("right", Assert.Single(sender.Messages).Direction);
    }

    [Fact]
    public async Task HoldingDirectionDoesNotSendDuplicate()
    {
        var sender = new RecordingInputSender();
        var controller = new ClientInputController(sender, CreateRunningStore(Guid.NewGuid()));

        Assert.True(await controller.TrySendAsync(CreateKeys("W")));
        Assert.False(await controller.TrySendAsync(CreateKeys("W")));

        Assert.Equal("up", Assert.Single(sender.Messages).Direction);
    }

    [Fact]
    public async Task DirectionChangeSendsNewMessage()
    {
        var sender = new RecordingInputSender();
        var controller = new ClientInputController(sender, CreateRunningStore(Guid.NewGuid()));

        Assert.True(await controller.TrySendAsync(CreateKeys("W")));
        Assert.True(await controller.TrySendAsync(CreateKeys("A")));

        Assert.Equal(["up", "left"], sender.Messages.Select(message => message.Direction));
    }

    [Fact]
    public async Task ReturningToPreviouslyUsedDirectionSendsAgain()
    {
        var sender = new RecordingInputSender();
        var controller = new ClientInputController(sender, CreateRunningStore(Guid.NewGuid()));

        await controller.TrySendAsync(CreateKeys("D"));
        await controller.TrySendAsync(CreateKeys("A"));
        await controller.TrySendAsync(CreateKeys("D"));

        Assert.Equal(
            ["right", "left", "right"],
            sender.Messages.Select(message => message.Direction));
    }

    [Fact]
    public async Task ReleasingKeysDoesNotSendStopOrResetDirection()
    {
        var sender = new RecordingInputSender();
        var controller = new ClientInputController(sender, CreateRunningStore(Guid.NewGuid()));

        Assert.True(await controller.TrySendAsync(CreateKeys("D")));
        Assert.False(await controller.TrySendAsync(default));
        Assert.False(await controller.TrySendAsync(CreateKeys("D")));

        Assert.Equal("right", Assert.Single(sender.Messages).Direction);
    }

    [Fact]
    public async Task ServerConfirmedRespawnAllowsSameDirectionAgain()
    {
        Guid roomId = Guid.NewGuid();
        var sender = new RecordingInputSender();
        ClientGameStateStore store = CreateRunningStore(roomId);
        var controller = new ClientInputController(sender, store);

        Assert.True(await controller.TrySendAsync(CreateKeys("D")));
        Apply(store, controller, new GameStateMessage(
            CreateState(roomId, "running", 2, playerLives: 2)));

        Assert.True(await controller.TrySendAsync(CreateKeys("D")));
        Assert.Equal(["right", "right"], sender.Messages.Select(message => message.Direction));
    }

    [Fact]
    public async Task OrdinaryGameStateDoesNotResetDirectionDeduplication()
    {
        Guid roomId = Guid.NewGuid();
        var sender = new RecordingInputSender();
        ClientGameStateStore store = CreateRunningStore(roomId);
        var controller = new ClientInputController(sender, store);

        Assert.True(await controller.TrySendAsync(CreateKeys("D")));
        Apply(store, controller, new GameStateMessage(
            CreateState(roomId, "running", 2, playerLives: 3)));

        Assert.False(await controller.TrySendAsync(CreateKeys("D")));
        Assert.Single(sender.Messages);
    }

    [Fact]
    public async Task OpponentLifeLossDoesNotResetDirectionDeduplication()
    {
        Guid roomId = Guid.NewGuid();
        var sender = new RecordingInputSender();
        ClientGameStateStore store = CreateRunningStore(roomId, opponentLives: 3);
        var controller = new ClientInputController(sender, store);

        Assert.True(await controller.TrySendAsync(CreateKeys("D")));
        Apply(store, controller, new GameStateMessage(
            CreateState(roomId, "running", 2, playerLives: 3, opponentLives: 2)));

        Assert.False(await controller.TrySendAsync(CreateKeys("D")));
        Assert.Single(sender.Messages);
    }

    [Fact]
    public async Task RespawnDuringPendingSendDoesNotRestoreStaleDirection()
    {
        Guid roomId = Guid.NewGuid();
        var sender = new RecordingInputSender(blockSends: true);
        ClientGameStateStore store = CreateRunningStore(roomId);
        var controller = new ClientInputController(sender, store);

        Task<bool> pendingSend = controller.TrySendAsync(CreateKeys("D"));
        await sender.FirstSendStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Apply(store, controller, new GameStateMessage(
            CreateState(roomId, "running", 2, playerLives: 2)));
        sender.ReleaseSends();

        Assert.True(await pendingSend);
        Assert.True(await controller.TrySendAsync(CreateKeys("D")));
        Assert.Equal(["right", "right"], sender.Messages.Select(message => message.Direction));
    }

    [Fact]
    public void SimultaneousKeysUseDocumentedPriority()
    {
        var keys = new ClientDirectionalKeys(
            W: false,
            A: true,
            S: true,
            D: true,
            UpArrow: true,
            LeftArrow: true,
            DownArrow: true,
            RightArrow: true);

        Assert.Equal("up", ClientInputController.SelectDirection(keys));
    }

    [Fact]
    public async Task RoomChangeResetsLastDirection()
    {
        Guid firstRoomId = Guid.NewGuid();
        Guid secondRoomId = Guid.NewGuid();
        var sender = new RecordingInputSender();
        ClientGameStateStore store = CreateRunningStore(firstRoomId);
        var controller = new ClientInputController(sender, store);
        await controller.TrySendAsync(CreateKeys("D"));

        Apply(store, new RoomLeftMessage(firstRoomId));
        JoinRunningRoom(store, secondRoomId);
        bool sentInNewRoom = await controller.TrySendAsync(CreateKeys("D"));

        Assert.True(sentInNewRoom);
        Assert.Equal(2, sender.Messages.Count);
    }

    [Fact]
    public async Task ReconnectionEventResetsLastDirection()
    {
        var sender = new RecordingInputSender();
        ClientGameStateStore store = CreateRunningStore(Guid.NewGuid());
        var controller = new ClientInputController(sender, store);
        await controller.TrySendAsync(CreateKeys("D"));

        sender.State = NetworkConnectionState.Disconnected;
        var disconnected = new ConnectionStateChangedEvent(NetworkConnectionState.Disconnected);
        store.Apply(disconnected);
        controller.HandleEvent(disconnected);
        sender.State = NetworkConnectionState.Connected;
        var reconnected = new ConnectionStateChangedEvent(NetworkConnectionState.Connected);
        store.Apply(reconnected);
        controller.HandleEvent(reconnected);

        Assert.True(await controller.TrySendAsync(CreateKeys("D")));
        Assert.Equal(2, sender.Messages.Count);
    }

    [Fact]
    public async Task ConcurrentRequestsNeverRunParallelSends()
    {
        var sender = new RecordingInputSender(blockSends: true);
        var controller = new ClientInputController(sender, CreateRunningStore(Guid.NewGuid()));

        Task<bool> first = controller.TrySendAsync(CreateKeys("W"));
        await sender.FirstSendStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Task<bool> second = controller.TrySendAsync(CreateKeys("A"));
        Task<bool> third = controller.TrySendAsync(CreateKeys("S"));
        sender.ReleaseSends();

        await Task.WhenAll(first, second, third);

        Assert.Equal(1, sender.MaximumConcurrentSends);
        Assert.Equal(3, sender.Messages.Count);
    }

    [Fact]
    public async Task NetworkErrorIsHandledWithoutEscapingController()
    {
        var sender = new RecordingInputSender
        {
            SendException = new IOException("Test transport failure."),
        };
        var controller = new ClientInputController(sender, CreateRunningStore(Guid.NewGuid()));

        bool sent = await controller.TrySendAsync(CreateKeys("S"));

        Assert.False(sent);
        Assert.Equal("Could not send player input to the server.", controller.LastError);
    }

    [Fact]
    public async Task SendingCommandDoesNotChangeLocalCoordinates()
    {
        var sender = new RecordingInputSender();
        ClientGameStateStore store = CreateRunningStore(Guid.NewGuid());
        GridPointDto before = Assert.Single(store.LastGameState!.Players).Position;
        var controller = new ClientInputController(sender, store);

        await controller.TrySendAsync(CreateKeys("D"));
        GridPointDto after = Assert.Single(store.LastGameState!.Players).Position;

        Assert.Equal(before, after);
    }

    private static ClientDirectionalKeys CreateKeys(string key)
    {
        return new ClientDirectionalKeys(
            W: key == "W",
            A: key == "A",
            S: key == "S",
            D: key == "D",
            UpArrow: key == "Up",
            LeftArrow: key == "Left",
            DownArrow: key == "Down",
            RightArrow: key == "Right");
    }

    private static ClientGameStateStore CreateWaitingStore(Guid roomId)
    {
        var store = new ClientGameStateStore();
        Apply(store, new ConnectionStateChangedEvent(NetworkConnectionState.Connected));
        Apply(store, new RoomJoinedMessage(roomId, PlayerId, 1));
        Apply(store, new RoomStateMessage(new RoomStateDto(
            roomId,
            "waiting",
            0,
            1,
            2,
            null)));
        return store;
    }

    private static ClientGameStateStore CreateRunningStore(
        Guid roomId,
        int? opponentLives = null)
    {
        var store = new ClientGameStateStore();
        Apply(store, new ConnectionStateChangedEvent(NetworkConnectionState.Connected));
        JoinRunningRoom(store, roomId, opponentLives);
        return store;
    }

    private static void JoinRunningRoom(
        ClientGameStateStore store,
        Guid roomId,
        int? opponentLives = null)
    {
        Apply(store, new RoomJoinedMessage(roomId, PlayerId, 1));
        Apply(store, new GameStateMessage(
            CreateState(roomId, "running", 1, opponentLives: opponentLives)));
    }

    private static GameStateDto CreateState(
        Guid roomId,
        string status,
        long snapshotNumber,
        int playerLives = 3,
        int? opponentLives = null)
    {
        NetworkPlayerDto[] players = opponentLives is int lives
            ?
            [
                new NetworkPlayerDto(
                    PlayerId,
                    new GridPointDto(1, 1),
                    "none",
                    0,
                    playerLives,
                    false),
                new NetworkPlayerDto(
                    OpponentId,
                    new GridPointDto(3, 3),
                    "none",
                    0,
                    lives,
                    false),
            ]
            :
            [
                new NetworkPlayerDto(
                    PlayerId,
                    new GridPointDto(1, 1),
                    "none",
                    0,
                    playerLives,
                    false),
            ];

        return new GameStateDto(
            roomId,
            status,
            snapshotNumber,
            5,
            5,
            [],
            players,
            [],
            [],
            60_000,
            null);
    }

    private static void Apply(ClientGameStateStore store, ProtocolMessage message)
    {
        Assert.True(store.Apply(new MessageReceivedEvent(message)));
    }

    private static void Apply(
        ClientGameStateStore store,
        ClientInputController controller,
        ProtocolMessage message)
    {
        var networkEvent = new MessageReceivedEvent(message);
        Assert.True(store.Apply(networkEvent));
        controller.HandleEvent(networkEvent);
    }

    private static void Apply(ClientGameStateStore store, PacmanNetworkEvent networkEvent)
    {
        Assert.True(store.Apply(networkEvent));
    }

    private sealed class RecordingInputSender : IClientInputSender
    {
        private readonly object _sync = new();
        private readonly TaskCompletionSource _sendGate = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly bool _blockSends;
        private int _activeSends;

        public RecordingInputSender(bool blockSends = false)
        {
            _blockSends = blockSends;
        }

        public NetworkConnectionState State { get; set; } = NetworkConnectionState.Connected;

        public Exception? SendException { get; init; }

        public List<PlayerInputMessage> Messages { get; } = [];

        public TaskCompletionSource FirstSendStarted { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public int MaximumConcurrentSends { get; private set; }

        public async ValueTask SendAsync(
            ProtocolMessage message,
            CancellationToken cancellationToken)
        {
            int active = Interlocked.Increment(ref _activeSends);
            MaximumConcurrentSends = Math.Max(MaximumConcurrentSends, active);
            FirstSendStarted.TrySetResult();

            try
            {
                if (_blockSends)
                {
                    await _sendGate.Task.WaitAsync(cancellationToken);
                }

                if (SendException is not null)
                {
                    throw SendException;
                }

                lock (_sync)
                {
                    Messages.Add(Assert.IsType<PlayerInputMessage>(message));
                }
            }
            finally
            {
                Interlocked.Decrement(ref _activeSends);
            }
        }

        public void ReleaseSends() => _sendGate.TrySetResult();
    }
}
