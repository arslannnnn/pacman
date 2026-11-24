using System.Net;
using System.Text;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class NetworkMatchIntegrationTests
{
    [Fact]
    public async Task CreatorCreatesRoomAndIsAutomaticallyAssignedFirstPlayer()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var creator = await ConnectAsync(server, "creator", timeout.Token);

        (RoomCreatedMessage created, RoomJoinedMessage joined) =
            await CreateRoomAsync(creator, timeout.Token);

        Assert.Equal(created.RoomId, joined.RoomId);
        Assert.NotEqual(Guid.Empty, joined.PlayerId);
        Assert.Equal(1, joined.PlayerSlot);
        RoomStateMessage waiting = await creator.ReceiveUntilAsync<RoomStateMessage>(
            room => room.Room.RoomId == created.RoomId,
            timeout.Token);
        Assert.Equal("waiting", waiting.Room.Status);
        Assert.Equal(1, waiting.Room.ParticipantCount);
    }

    [Fact]
    public async Task SecondClientListsRoomJoinsAndStartsMatchForBothClients()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var creator = await ConnectAsync(server, "creator", timeout.Token);
        await using var joiner = await ConnectAsync(server, "joiner", timeout.Token);
        (RoomCreatedMessage created, _) = await CreateRoomAsync(creator, timeout.Token);

        await joiner.SendAsync(new ListRoomsMessage(), timeout.Token);
        RoomListMessage roomList = await joiner.ReceiveUntilAsync<RoomListMessage>(
            cancellationToken: timeout.Token);
        RoomInfoDto listed = Assert.Single(roomList.Rooms, room => room.RoomId == created.RoomId);
        Assert.Equal("waiting", listed.Status);

        await joiner.SendAsync(new JoinRoomMessage(created.RoomId), timeout.Token);
        RoomJoinedMessage joined = await joiner.ReceiveUntilAsync<RoomJoinedMessage>(
            cancellationToken: timeout.Token);
        Assert.Equal(2, joined.PlayerSlot);

        GameStateMessage creatorState = await creator.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == created.RoomId,
            timeout.Token);
        GameStateMessage joinerState = await joiner.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == created.RoomId,
            timeout.Token);

        Assert.Equal("running", creatorState.State.Status);
        Assert.Equal(creatorState.State.SnapshotNumber, joinerState.State.SnapshotNumber);
        Assert.Equal(
            Encoding.UTF8.GetString(ProtocolSerializer.Serialize(creatorState)),
            Encoding.UTF8.GetString(ProtocolSerializer.Serialize(joinerState)));
    }

    [Fact]
    public async Task ThirdClientIsRejectedFromFullRoom()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var first = await ConnectAsync(server, "first", timeout.Token);
        await using var second = await ConnectAsync(server, "second", timeout.Token);
        await using var third = await ConnectAsync(server, "third", timeout.Token);
        (RoomCreatedMessage created, _) = await CreateRoomAsync(first, timeout.Token);
        await JoinRoomAsync(second, created.RoomId, timeout.Token);

        await third.SendAsync(new JoinRoomMessage(created.RoomId), timeout.Token);
        ErrorMessage error = await third.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal("room_full", error.Code);
    }

    [Fact]
    public async Task PlayerInputMovesOnlyServerAssignedPlayer()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var first = await ConnectAsync(server, "first", timeout.Token);
        await using var second = await ConnectAsync(server, "second", timeout.Token);
        (RoomCreatedMessage created, RoomJoinedMessage firstJoined) =
            await CreateRoomAsync(first, timeout.Token);
        await JoinRoomAsync(second, created.RoomId, timeout.Token);
        await first.ReceiveUntilAsync<GameStateMessage>(cancellationToken: timeout.Token);

        await first.SendAsync(new PlayerInputMessage("right"), timeout.Token);
        GameStateMessage moved = await first.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.Players.Single(
                player => player.PlayerId == firstJoined.PlayerId).Position.X == 2,
            timeout.Token);

        NetworkPlayerDto firstPlayer = moved.State.Players.Single(
            player => player.PlayerId == firstJoined.PlayerId);
        Assert.Equal(new GridPointDto(2, 1), firstPlayer.Position);
        Assert.Equal(10, firstPlayer.Score);
    }

    [Fact]
    public async Task InvalidDirectionIsRejectedWithoutChangingConnectionIdentity()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await ConnectAsync(server, "input", timeout.Token);

        await client.SendAsync(new PlayerInputMessage("north"), timeout.Token);
        ErrorMessage error = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);
        Assert.Equal("invalid_direction", error.Code);

        await client.SendAsync(new PingMessage(Guid.Empty), timeout.Token);
        Assert.IsType<PongMessage>(await client.ReceiveUntilAsync<PongMessage>(
            cancellationToken: timeout.Token));
    }

    [Fact]
    public async Task ClientCannotSupplyAnotherPlayerIdOrArbitraryScore()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var attacker = await ConnectAsync(server, "attacker", timeout.Token);
        await using var remaining = await ConnectAsync(server, "remaining", timeout.Token);
        (RoomCreatedMessage created, _) = await CreateRoomAsync(attacker, timeout.Token);
        RoomJoinedMessage remainingJoined = await JoinRoomAsync(
            remaining,
            created.RoomId,
            timeout.Token);
        await remaining.ReceiveUntilAsync<GameStateMessage>(cancellationToken: timeout.Token);

        await attacker.SendRawJsonAsync(
            $"{{\"type\":\"player_input\",\"direction\":\"right\",\"playerId\":\"{remainingJoined.PlayerId}\",\"score\":999999}}",
            timeout.Token);

        ErrorMessage rejection = await attacker.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);
        Assert.Equal("invalid_message", rejection.Code);
        Assert.Null(await attacker.Transport.ReceiveAsync(timeout.Token));

        GameOverMessage gameOver = await remaining.ReceiveUntilAsync<GameOverMessage>(
            cancellationToken: timeout.Token);
        Assert.Equal("disconnect", gameOver.State.Result!.Reason);
        Assert.Equal(remainingJoined.PlayerId, gameOver.State.Result.WinnerPlayerId);
        Assert.All(gameOver.State.Players, player => Assert.Equal(0, player.Score));
    }

    [Fact]
    public async Task TwoMatchesWithFourClientsRemainIsolated()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var firstA = await ConnectAsync(server, "a1", timeout.Token);
        await using var secondA = await ConnectAsync(server, "a2", timeout.Token);
        await using var firstB = await ConnectAsync(server, "b1", timeout.Token);
        await using var secondB = await ConnectAsync(server, "b2", timeout.Token);
        (RoomCreatedMessage roomA, RoomJoinedMessage playerA) =
            await CreateRoomAsync(firstA, timeout.Token);
        (RoomCreatedMessage roomB, _) = await CreateRoomAsync(firstB, timeout.Token);
        await JoinRoomAsync(secondA, roomA.RoomId, timeout.Token);
        await JoinRoomAsync(secondB, roomB.RoomId, timeout.Token);
        await firstA.ReceiveUntilAsync<GameStateMessage>(cancellationToken: timeout.Token);
        await firstB.ReceiveUntilAsync<GameStateMessage>(cancellationToken: timeout.Token);

        await firstA.SendAsync(new PlayerInputMessage("right"), timeout.Token);
        GameStateMessage changedA = await firstA.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.Players.Single(
                player => player.PlayerId == playerA.PlayerId).Score == 10,
            timeout.Token);
        GameStateMessage unchangedB = await firstB.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.SnapshotNumber >= changedA.State.SnapshotNumber,
            timeout.Token);

        Assert.Equal(roomA.RoomId, changedA.State.RoomId);
        Assert.Equal(roomB.RoomId, unchangedB.State.RoomId);
        Assert.All(unchangedB.State.Players, player => Assert.Equal(0, player.Score));
        Assert.Contains(unchangedB.State.RemainingPellets, point => point == new GridPointDto(2, 1));
        Assert.Equal(3, changedA.State.Ghosts.Length);
        Assert.Equal(3, unchangedB.State.Ghosts.Length);
    }

    [Fact]
    public async Task DisconnectDuringMatchProducesForfeitWithoutStoppingOtherRoom()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var leaving = await ConnectAsync(server, "leaving", timeout.Token);
        await using var winner = await ConnectAsync(server, "winner", timeout.Token);
        await using var otherCreator = await ConnectAsync(server, "other1", timeout.Token);
        await using var otherJoiner = await ConnectAsync(server, "other2", timeout.Token);
        (RoomCreatedMessage firstRoom, _) = await CreateRoomAsync(leaving, timeout.Token);
        RoomJoinedMessage winnerJoined = await JoinRoomAsync(
            winner,
            firstRoom.RoomId,
            timeout.Token);
        (RoomCreatedMessage otherRoom, _) = await CreateRoomAsync(otherCreator, timeout.Token);
        await JoinRoomAsync(otherJoiner, otherRoom.RoomId, timeout.Token);
        await winner.ReceiveUntilAsync<GameStateMessage>(cancellationToken: timeout.Token);
        await otherCreator.ReceiveUntilAsync<GameStateMessage>(cancellationToken: timeout.Token);

        await leaving.DisposeAsync();

        GameOverMessage over = await winner.ReceiveUntilAsync<GameOverMessage>(
            cancellationToken: timeout.Token);
        Assert.Equal("disconnect", over.State.Result!.Reason);
        Assert.Equal(winnerJoined.PlayerId, over.State.Result.WinnerPlayerId);

        GameStateMessage otherStillRunning = await otherCreator.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == otherRoom.RoomId
                && state.State.SnapshotNumber > 0,
            timeout.Token);
        Assert.Equal("running", otherStillRunning.State.Status);
        Assert.True(server.IsRunning);
    }

    [Fact]
    public async Task FinishedRoomIsRemovedWhenBothClientsDisconnectBeforePublication()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        var first = await ConnectAsync(server, "first", timeout.Token);
        var second = await ConnectAsync(server, "second", timeout.Token);

        try
        {
            (RoomCreatedMessage room, _) = await CreateRoomAsync(first, timeout.Token);
            await JoinRoomAsync(second, room.RoomId, timeout.Token);
            await first.ReceiveUntilAsync<GameStateMessage>(cancellationToken: timeout.Token);

            await first.DisposeAsync();
            await second.DisposeAsync();

            await WaitUntilAsync(
                () => server.MatchManager.RoomCount == 0,
                timeout.Token);

            Assert.Equal(0, server.MatchManager.RoomCount);
            Assert.True(server.IsRunning);
        }
        finally
        {
            await first.DisposeAsync();
            await second.DisposeAsync();
        }
    }

    [Fact]
    public async Task TypicalGameStateJsonFitsProtocolLimitAndContainsMap()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var first = await ConnectAsync(server, "first", timeout.Token);
        await using var second = await ConnectAsync(server, "second", timeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(first, timeout.Token);
        await JoinRoomAsync(second, room.RoomId, timeout.Token);

        GameStateMessage state = await first.ReceiveUntilAsync<GameStateMessage>(
            cancellationToken: timeout.Token);
        byte[] json = ProtocolSerializer.Serialize(state);

        Assert.InRange(json.Length, 1, ProtocolConstants.MaxMessageSize);
        Assert.Equal(21, state.State.Width);
        Assert.Equal(21, state.State.Height);
        Assert.NotEmpty(state.State.Walls);
        Assert.NotEmpty(state.State.RemainingPellets);
    }

    private static CancellationTokenSource CreateTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(10));
    }

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));

        while (!condition())
        {
            await timer.WaitForNextTickAsync(cancellationToken);
        }
    }

    private static async Task<PacmanTcpServer> StartServerAsync(CancellationToken cancellationToken)
    {
        var server = new PacmanTcpServer(IPAddress.Loopback, 0);
        await server.StartAsync(cancellationToken);
        return server;
    }

    private static Task<NetworkTestClient> ConnectAsync(
        PacmanTcpServer server,
        string name,
        CancellationToken cancellationToken)
    {
        return NetworkTestClient.ConnectAsync(server.LocalEndPoint!, name, cancellationToken);
    }

    private static async Task<(RoomCreatedMessage Created, RoomJoinedMessage Joined)> CreateRoomAsync(
        NetworkTestClient client,
        CancellationToken cancellationToken)
    {
        await client.SendAsync(new CreateRoomMessage(), cancellationToken);
        RoomCreatedMessage created = await client.ReceiveUntilAsync<RoomCreatedMessage>(
            cancellationToken: cancellationToken);
        RoomJoinedMessage joined = await client.ReceiveUntilAsync<RoomJoinedMessage>(
            message => message.RoomId == created.RoomId,
            cancellationToken);
        return (created, joined);
    }

    private static async Task<RoomJoinedMessage> JoinRoomAsync(
        NetworkTestClient client,
        Guid roomId,
        CancellationToken cancellationToken)
    {
        await client.SendAsync(new JoinRoomMessage(roomId), cancellationToken);
        return await client.ReceiveUntilAsync<RoomJoinedMessage>(
            message => message.RoomId == roomId,
            cancellationToken);
    }
}
