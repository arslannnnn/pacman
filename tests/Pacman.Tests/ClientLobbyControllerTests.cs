using System.Net;
using Pacman.Client;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class ClientLobbyControllerTests
{
    [Fact]
    public async Task MouseSelectedRoomIsJoinedOnlyAfterExplicitJoin()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var first = await LobbyClient.ConnectAsync(server, "first", timeout.Token);
        await using var second = await LobbyClient.ConnectAsync(server, "second", timeout.Token);
        await using var browser = await LobbyClient.ConnectAsync(server, "browser", timeout.Token);
        await CreateRoomAsync(first, timeout.Token);
        Guid target = await CreateRoomAsync(second, timeout.Token);
        await RefreshRoomsAsync(browser, timeout.Token);
        var rooms = browser.Controller.Rooms;
        int targetIndex = rooms.ToList().FindIndex(room => room.RoomId == target);
        var layout = LobbyRoomListLayout.Create(rooms.Count, browser.Controller.SelectedRoomIndex, 800);
        var bounds = layout.GetRowBounds(targetIndex);
        int clicked = layout.HitTest(bounds.X + 1, bounds.Y + 1);
        Assert.True(browser.Controller.SelectRoomById(rooms[clicked].RoomId));
        Assert.Null(browser.Store.CurrentRoomId);
        Assert.Equal(LobbyPendingAction.None, browser.Controller.PendingAction);

        Assert.True(await browser.Controller.JoinSelectedRoomAsync(timeout.Token));
        Assert.False(browser.Controller.SelectRoomById(rooms[0].RoomId));
        await browser.PumpUntilAsync(() => browser.Store.CurrentRoomId == target, timeout.Token);
        Assert.Equal(target, browser.Store.CurrentRoomId);
        Assert.False(browser.Controller.SelectRoomById(rooms[0].RoomId));
    }

    [Fact]
    public async Task CreateRoomReceivesServerConfirmation()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await LobbyClient.ConnectAsync(server, "creator", timeout.Token);

        Assert.True(await client.Controller.CreateRoomAsync(timeout.Token));
        await client.PumpUntilAsync(
            () => client.Store.CurrentRoomId is not null
                && client.Controller.PendingAction == LobbyPendingAction.None,
            timeout.Token);

        Assert.NotEqual(Guid.Empty, client.Store.CurrentRoomId);
        Assert.Null(client.Controller.LastError);
    }

    [Fact]
    public async Task RoomCreatorIsAutomaticallyJoinedByServer()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await LobbyClient.ConnectAsync(server, "creator", timeout.Token);

        await client.Controller.CreateRoomAsync(timeout.Token);
        await client.PumpUntilAsync(
            () => client.Store.PlayerId is not null,
            timeout.Token);

        Assert.NotEqual(Guid.Empty, client.Store.PlayerId);
        Assert.Equal(LobbyPendingAction.None, client.Controller.PendingAction);
    }

    [Fact]
    public async Task CreatorStoresServerRoomAndPlayerIdentifiers()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await LobbyClient.ConnectAsync(server, "creator", timeout.Token);

        await CreateRoomAsync(client, timeout.Token);

        Assert.NotEqual(Guid.Empty, client.Store.CurrentRoomId);
        Assert.NotEqual(Guid.Empty, client.Store.PlayerId);
        Assert.Equal("waiting", client.Store.RoomStatus);
    }

    [Fact]
    public async Task RefreshRoomsReceivesExistingRoomList()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var creator = await LobbyClient.ConnectAsync(server, "creator", timeout.Token);
        await using var browser = await LobbyClient.ConnectAsync(server, "browser", timeout.Token);
        Guid roomId = await CreateRoomAsync(creator, timeout.Token);

        Assert.True(await browser.Controller.RefreshRoomsAsync(timeout.Token));
        await browser.PumpUntilAsync(
            () => browser.Controller.PendingAction == LobbyPendingAction.None,
            timeout.Token);

        RoomInfoDto room = Assert.Single(browser.Controller.Rooms);
        Assert.Equal(roomId, room.RoomId);
        Assert.Equal("waiting", room.Status);
        Assert.Equal(1, room.ParticipantCount);
    }

    [Fact]
    public async Task EmptyRoomListIsHandled()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await LobbyClient.ConnectAsync(server, "browser", timeout.Token);

        await client.Controller.RefreshRoomsAsync(timeout.Token);
        await client.PumpUntilAsync(
            () => client.Controller.PendingAction == LobbyPendingAction.None,
            timeout.Token);

        Assert.Empty(client.Controller.Rooms);
        Assert.Equal(-1, client.Controller.SelectedRoomIndex);
        Assert.Contains("No rooms", client.Controller.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelectionSkipsFullAndFinishedRooms()
    {
        await using var network = CreateUnconnectedNetworkClient("selector");
        var store = new ClientGameStateStore();
        var controller = new ClientLobbyController(network, store);
        var available = new RoomInfoDto(Guid.NewGuid(), "waiting", 1, 2);
        var full = new RoomInfoDto(Guid.NewGuid(), "running", 2, 2);
        var finished = new RoomInfoDto(Guid.NewGuid(), "finished", 1, 2);

        controller.HandleEvent(new MessageReceivedEvent(
            new RoomListMessage([full, available, finished])));

        Assert.Equal(available.RoomId, controller.SelectedRoom!.RoomId);
        Assert.True(controller.SelectNextRoom());
        Assert.Equal(available.RoomId, controller.SelectedRoom!.RoomId);
    }

    [Fact]
    public async Task SecondPlayerJoinsSelectedRoom()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var creator = await LobbyClient.ConnectAsync(server, "creator", timeout.Token);
        await using var joiner = await LobbyClient.ConnectAsync(server, "joiner", timeout.Token);
        Guid roomId = await CreateRoomAsync(creator, timeout.Token);
        await RefreshRoomsAsync(joiner, timeout.Token);

        Assert.True(await joiner.Controller.JoinSelectedRoomAsync(timeout.Token));
        await joiner.PumpUntilAsync(
            () => joiner.Store.PlayerId is not null
                && joiner.Controller.PendingAction == LobbyPendingAction.None,
            timeout.Token);

        Assert.Equal(roomId, joiner.Store.CurrentRoomId);
        Assert.NotEqual(Guid.Empty, joiner.Store.PlayerId);
    }

    [Fact]
    public async Task BothPlayersTransitionToRunningFromServerSnapshots()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var creator = await LobbyClient.ConnectAsync(server, "creator", timeout.Token);
        await using var joiner = await LobbyClient.ConnectAsync(server, "joiner", timeout.Token);
        await CreateRoomAsync(creator, timeout.Token);
        await RefreshRoomsAsync(joiner, timeout.Token);
        await joiner.Controller.JoinSelectedRoomAsync(timeout.Token);

        await Task.WhenAll(
            creator.PumpUntilAsync(
                () => creator.Store.RoomStatus == "running",
                timeout.Token),
            joiner.PumpUntilAsync(
                () => joiner.Store.RoomStatus == "running",
                timeout.Token));

        Assert.NotNull(creator.Store.LastGameState);
        Assert.NotNull(joiner.Store.LastGameState);
        Assert.Equal("Match is running.", creator.Controller.StatusMessage);
        Assert.Equal("Match is running.", joiner.Controller.StatusMessage);
    }

    [Fact]
    public async Task ThirdPlayerReceivesRoomFullForStaleSelection()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var creator = await LobbyClient.ConnectAsync(server, "creator", timeout.Token);
        await using var joiner = await LobbyClient.ConnectAsync(server, "joiner", timeout.Token);
        await using var third = await LobbyClient.ConnectAsync(server, "third", timeout.Token);
        await CreateRoomAsync(creator, timeout.Token);
        await RefreshRoomsAsync(joiner, timeout.Token);
        await RefreshRoomsAsync(third, timeout.Token);
        await joiner.Controller.JoinSelectedRoomAsync(timeout.Token);
        await joiner.PumpUntilAsync(
            () => joiner.Store.PlayerId is not null,
            timeout.Token);

        Assert.True(await third.Controller.JoinSelectedRoomAsync(timeout.Token));
        await third.PumpUntilAsync(
            () => third.Controller.LastError?.Contains(
                ProtocolErrorCodes.RoomFull,
                StringComparison.Ordinal) == true,
            timeout.Token);

        Assert.Null(third.Store.CurrentRoomId);
        Assert.Equal(LobbyPendingAction.None, third.Controller.PendingAction);
    }

    [Fact]
    public async Task LeaveWaitingRoomClearsClientState()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await LobbyClient.ConnectAsync(server, "creator", timeout.Token);
        await CreateRoomAsync(client, timeout.Token);

        Assert.True(await client.Controller.LeaveRoomAsync(timeout.Token));
        await client.PumpUntilAsync(
            () => client.Store.CurrentRoomId is null
                && client.Controller.PendingAction == LobbyPendingAction.None,
            timeout.Token);

        Assert.Null(client.Store.PlayerId);
        Assert.Equal("Left the room.", client.Controller.StatusMessage);
    }

    [Fact]
    public async Task LeaveRunningRoomProducesTechnicalFinishForOpponent()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var leaving = await LobbyClient.ConnectAsync(server, "leaving", timeout.Token);
        await using var opponent = await LobbyClient.ConnectAsync(server, "opponent", timeout.Token);
        await CreateRoomAsync(leaving, timeout.Token);
        await RefreshRoomsAsync(opponent, timeout.Token);
        await opponent.Controller.JoinSelectedRoomAsync(timeout.Token);
        await Task.WhenAll(
            leaving.PumpUntilAsync(() => leaving.Store.RoomStatus == "running", timeout.Token),
            opponent.PumpUntilAsync(() => opponent.Store.RoomStatus == "running", timeout.Token));
        Guid opponentPlayerId = opponent.Store.PlayerId!.Value;

        await leaving.Controller.LeaveRoomAsync(timeout.Token);
        await Task.WhenAll(
            leaving.PumpUntilAsync(() => leaving.Store.CurrentRoomId is null, timeout.Token),
            opponent.PumpUntilAsync(() => opponent.Store.Result is not null, timeout.Token));

        Assert.Equal("disconnect", opponent.Store.Result!.Reason);
        Assert.Equal(opponentPlayerId, opponent.Store.Result.WinnerPlayerId);
        Assert.Equal("finished", opponent.Store.RoomStatus);
    }

    [Fact]
    public async Task DuplicateActionIsRejectedWhileResponseIsPending()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await LobbyClient.ConnectAsync(server, "creator", timeout.Token);

        Task<bool> firstAction = client.Controller.CreateRoomAsync(timeout.Token);
        bool duplicateAccepted = await client.Controller.RefreshRoomsAsync(timeout.Token);

        Assert.True(await firstAction);
        Assert.False(duplicateAccepted);
        Assert.Equal(LobbyPendingAction.CreateRoom, client.Controller.PendingAction);
        Assert.Contains("pending", client.Controller.LastError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UnknownRoomErrorClearsPendingJoin()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await LobbyClient.ConnectAsync(server, "joiner", timeout.Token);
        Guid unknownRoomId = Guid.NewGuid();
        client.Controller.HandleEvent(new MessageReceivedEvent(new RoomListMessage(
        [
            new RoomInfoDto(unknownRoomId, "waiting", 1, 2),
        ])));

        Assert.True(await client.Controller.JoinSelectedRoomAsync(timeout.Token));
        await client.PumpUntilAsync(
            () => client.Controller.LastError?.Contains(
                ProtocolErrorCodes.RoomNotFound,
                StringComparison.Ordinal) == true,
            timeout.Token);

        Assert.Equal(LobbyPendingAction.None, client.Controller.PendingAction);
        Assert.Null(client.Store.CurrentRoomId);
    }

    [Fact]
    public async Task ServerDisconnectClearsPendingActionAndShowsError()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await LobbyClient.ConnectAsync(server, "client", timeout.Token);
        await server.StopAsync(timeout.Token);

        await client.PumpUntilAsync(
            () => client.Store.ConnectionState is NetworkConnectionState.Disconnected
                or NetworkConnectionState.ConnectionError,
            timeout.Token);

        Assert.Equal(LobbyPendingAction.None, client.Controller.PendingAction);
        Assert.False(string.IsNullOrWhiteSpace(client.Controller.LastError));
    }

    [Fact]
    public async Task ImmediateGameStateAfterRoomStateTransitionsControllerToRunning()
    {
        await using var network = CreateUnconnectedNetworkClient("state-client");
        var store = new ClientGameStateStore();
        var controller = new ClientLobbyController(network, store);
        Guid roomId = Guid.NewGuid();
        Guid playerId = Guid.NewGuid();
        controller.HandleEvent(new MessageReceivedEvent(
            new RoomJoinedMessage(roomId, playerId, 2)));
        controller.HandleEvent(new MessageReceivedEvent(new RoomStateMessage(
            new RoomStateDto(roomId, "waiting", 0, 2, 2, null))));

        controller.HandleEvent(new MessageReceivedEvent(
            new GameStateMessage(CreateGameState(roomId, playerId, 1))));

        Assert.Equal("running", store.RoomStatus);
        Assert.Equal(1, store.LastSnapshotNumber);
        Assert.Equal("Match is running.", controller.StatusMessage);
    }

    [Fact]
    public async Task IndependentControllersDoNotShareRoomsOrSelection()
    {
        await using var firstNetwork = CreateUnconnectedNetworkClient("first");
        await using var secondNetwork = CreateUnconnectedNetworkClient("second");
        var first = new ClientLobbyController(firstNetwork, new ClientGameStateStore());
        var second = new ClientLobbyController(secondNetwork, new ClientGameStateStore());
        RoomInfoDto firstRoom = new(Guid.NewGuid(), "waiting", 1, 2);
        RoomInfoDto secondRoom = new(Guid.NewGuid(), "waiting", 1, 2);

        first.HandleEvent(new MessageReceivedEvent(new RoomListMessage([firstRoom])));
        second.HandleEvent(new MessageReceivedEvent(new RoomListMessage([secondRoom])));

        Assert.Equal(firstRoom.RoomId, first.SelectedRoom!.RoomId);
        Assert.Equal(secondRoom.RoomId, second.SelectedRoom!.RoomId);
        Assert.DoesNotContain(secondRoom, first.Rooms);
        Assert.DoesNotContain(firstRoom, second.Rooms);
    }

    [Fact]
    public async Task CanStartSecondMatchOnSameTcpConnectionAfterFinishedRoomRemoval()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var first = await LobbyClient.ConnectAsync(server, "first", timeout.Token);
        await using var second = await LobbyClient.ConnectAsync(server, "second", timeout.Token);
        Guid connectionId = first.Network.ConnectionId!.Value;
        Guid firstRoomId = await CreateRoomAsync(first, timeout.Token);
        await RefreshRoomsAsync(second, timeout.Token);
        Assert.True(await second.Controller.JoinSelectedRoomAsync(timeout.Token));
        await Task.WhenAll(
            first.PumpUntilAsync(() => first.Store.RoomStatus == "running", timeout.Token),
            second.PumpUntilAsync(() => second.Store.RoomStatus == "running", timeout.Token));

        Assert.True(await second.Controller.LeaveRoomAsync(timeout.Token));
        await Task.WhenAll(
            first.PumpUntilAsync(() => first.Store.HasGameOverReceived, timeout.Token),
            second.PumpUntilAsync(() => second.Store.CurrentRoomId is null, timeout.Token));
        await WaitUntilAsync(
            () => server.MatchManager.GetRoomSnapshot(firstRoomId) is null,
            timeout.Token);

        Assert.True(first.Controller.ReturnToLobbyAfterFinishedMatch());
        Assert.Null(first.Store.CurrentRoomId);
        Assert.Equal(NetworkConnectionState.Connected, first.Network.State);
        Assert.Equal(connectionId, first.Network.ConnectionId);

        Guid secondRoomId = await CreateRoomAsync(first, timeout.Token);
        await RefreshRoomsAsync(second, timeout.Token);
        Assert.True(await second.Controller.JoinSelectedRoomAsync(timeout.Token));
        await Task.WhenAll(
            first.PumpUntilAsync(() => first.Store.RoomStatus == "running", timeout.Token),
            second.PumpUntilAsync(() => second.Store.RoomStatus == "running", timeout.Token));

        Assert.NotEqual(firstRoomId, secondRoomId);
        Assert.Equal(secondRoomId, first.Store.CurrentRoomId);
        Assert.Equal(connectionId, first.Network.ConnectionId);
    }

    [Fact]
    public async Task HeartbeatContinuesAfterReturningFromResultScreen()
    {
        using var timeout = CreateTimeout();
        TimeSpan idleTimeout = TimeSpan.FromMilliseconds(250);
        TimeSpan heartbeatInterval = TimeSpan.FromMilliseconds(40);
        await using var server = await StartServerAsync(timeout.Token, idleTimeout);
        await using var first = await LobbyClient.ConnectAsync(
            server,
            "heartbeat-first",
            timeout.Token,
            heartbeatInterval);
        await using var second = await LobbyClient.ConnectAsync(
            server,
            "heartbeat-second",
            timeout.Token,
            heartbeatInterval);
        Guid connectionId = first.Network.ConnectionId!.Value;
        await CreateRoomAsync(first, timeout.Token);
        await RefreshRoomsAsync(second, timeout.Token);
        Assert.True(await second.Controller.JoinSelectedRoomAsync(timeout.Token));
        await Task.WhenAll(
            first.PumpUntilAsync(() => first.Store.RoomStatus == "running", timeout.Token),
            second.PumpUntilAsync(() => second.Store.RoomStatus == "running", timeout.Token));

        Assert.True(await second.Controller.LeaveRoomAsync(timeout.Token));
        await Task.WhenAll(
            first.PumpUntilAsync(() => first.Store.HasGameOverReceived, timeout.Token),
            second.PumpUntilAsync(() => second.Store.CurrentRoomId is null, timeout.Token));
        Assert.True(first.Controller.ReturnToLobbyAfterFinishedMatch());

        using (var observationWindow = new PeriodicTimer(idleTimeout * 3))
        {
            Assert.True(await observationWindow.WaitForNextTickAsync(timeout.Token));
        }

        Assert.Equal(NetworkConnectionState.Connected, first.Network.State);
        Assert.Equal(connectionId, first.Network.ConnectionId);
        Assert.True(await first.Controller.RefreshRoomsAsync(timeout.Token));
        await first.PumpUntilAsync(
            () => first.Controller.PendingAction == LobbyPendingAction.None,
            timeout.Token);
        Assert.Equal(NetworkConnectionState.Connected, first.Store.ConnectionState);
    }

    private static async Task<Guid> CreateRoomAsync(
        LobbyClient client,
        CancellationToken cancellationToken)
    {
        Assert.True(await client.Controller.CreateRoomAsync(cancellationToken));
        await client.PumpUntilAsync(
            () => client.Store.CurrentRoomId is not null
                && client.Store.PlayerId is not null
                && client.Store.RoomStatus == "waiting"
                && client.Controller.PendingAction == LobbyPendingAction.None,
            cancellationToken);
        return client.Store.CurrentRoomId!.Value;
    }

    private static async Task RefreshRoomsAsync(
        LobbyClient client,
        CancellationToken cancellationToken)
    {
        Assert.True(await client.Controller.RefreshRoomsAsync(cancellationToken));
        await client.PumpUntilAsync(
            () => client.Controller.PendingAction == LobbyPendingAction.None,
            cancellationToken);
    }

    private static async Task<PacmanTcpServer> StartServerAsync(
        CancellationToken cancellationToken,
        TimeSpan? idleTimeout = null)
    {
        var server = new PacmanTcpServer(
            IPAddress.Loopback,
            0,
            idleTimeout: idleTimeout);
        await server.StartAsync(cancellationToken);
        return server;
    }

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(5));

        while (!condition())
        {
            await timer.WaitForNextTickAsync(cancellationToken);
        }
    }

    private static PacmanNetworkClient CreateUnconnectedNetworkClient(string name)
    {
        return new PacmanNetworkClient(new PacmanNetworkClientOptions(
            "127.0.0.1",
            1,
            name));
    }

    private static GameStateDto CreateGameState(
        Guid roomId,
        Guid playerId,
        long snapshotNumber)
    {
        return new GameStateDto(
            roomId,
            "running",
            snapshotNumber,
            21,
            21,
            [],
            [
                new NetworkPlayerDto(
                    playerId,
                    new GridPointDto(1, 1),
                    "none",
                    0,
                    3,
                    false),
            ],
            [],
            [],
            120_000,
            null);
    }

    private static CancellationTokenSource CreateTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(10));
    }

    private sealed class LobbyClient : IAsyncDisposable
    {
        private LobbyClient(
            PacmanNetworkClient network,
            ClientGameStateStore store,
            ClientLobbyController controller)
        {
            Network = network;
            Store = store;
            Controller = controller;
        }

        public PacmanNetworkClient Network { get; }

        public ClientGameStateStore Store { get; }

        public ClientLobbyController Controller { get; }

        public static async Task<LobbyClient> ConnectAsync(
            PacmanTcpServer server,
            string name,
            CancellationToken cancellationToken,
            TimeSpan? heartbeatInterval = null)
        {
            var network = new PacmanNetworkClient(new PacmanNetworkClientOptions(
                server.LocalEndPoint!.Address.ToString(),
                server.LocalEndPoint.Port,
                name)
            {
                HeartbeatInterval = heartbeatInterval ?? TimeSpan.FromSeconds(15),
            });
            var store = new ClientGameStateStore();
            var controller = new ClientLobbyController(network, store);
            var client = new LobbyClient(network, store, controller);

            try
            {
                await network.ConnectAsync(cancellationToken);
                client.PumpEvents();
                return client;
            }
            catch
            {
                await network.DisposeAsync();
                throw;
            }
        }

        public async Task PumpUntilAsync(
            Func<bool> condition,
            CancellationToken cancellationToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(5));

            while (!condition())
            {
                PumpEvents();

                if (!condition())
                {
                    await timer.WaitForNextTickAsync(cancellationToken);
                }
            }
        }

        public ValueTask DisposeAsync() => Network.DisposeAsync();

        private void PumpEvents()
        {
            while (Network.TryReadEvent(out PacmanNetworkEvent? networkEvent))
            {
                Controller.HandleEvent(networkEvent);
            }
        }
    }
}
