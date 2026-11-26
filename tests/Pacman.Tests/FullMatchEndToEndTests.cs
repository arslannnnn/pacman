using System.Net;
using Microsoft.Data.Sqlite;
using Pacman.Client;
using Pacman.GameLogic;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class FullMatchEndToEndTests
{
    [Fact]
    public async Task FullTimedMatchPersistsLeaderboardAndAllowsAnotherRoomOnSameConnection()
    {
        using var timeout = CreateTimeout();
        using var database = await EndToEndDatabase.CreateAsync();
        var manager = new MatchManager(engineOptions: new GameEngineOptions
        {
            MatchDuration = TimeSpan.FromMilliseconds(1_500),
        });
        await using var server = await StartServerAsync(database, manager, timeout.Token);
        await using var first = await FullClient.ConnectAsync(server, "E2E Alice", timeout.Token);
        await using var second = await FullClient.ConnectAsync(server, "E2E Bob", timeout.Token);
        Guid firstConnectionId = first.Network.ConnectionId!.Value;
        Guid secondConnectionId = second.Network.ConnectionId!.Value;

        await first.SendAsync(new CreateRoomMessage(), timeout.Token);
        RoomCreatedMessage created = await first.WaitForMessageAsync<RoomCreatedMessage>(
            cancellationToken: timeout.Token);
        RoomJoinedMessage firstJoined = await first.WaitForMessageAsync<RoomJoinedMessage>(
            joined => joined.RoomId == created.RoomId,
            timeout.Token);

        await second.SendAsync(new ListRoomsMessage(), timeout.Token);
        RoomListMessage rooms = await second.WaitForMessageAsync<RoomListMessage>(
            cancellationToken: timeout.Token);
        RoomInfoDto listed = Assert.Single(
            rooms.Rooms,
            room => room.RoomId == created.RoomId);
        Assert.Equal("waiting", listed.Status);

        await second.SendAsync(new JoinRoomMessage(created.RoomId), timeout.Token);
        RoomJoinedMessage secondJoined = await second.WaitForMessageAsync<RoomJoinedMessage>(
            joined => joined.RoomId == created.RoomId,
            timeout.Token);
        Assert.Equal(firstJoined.RoomId, secondJoined.RoomId);

        GameStateMessage firstInitial = await first.WaitForMessageAsync<GameStateMessage>(
            state => state.State.RoomId == created.RoomId
                && state.State.Status == "running",
            timeout.Token);
        GameStateMessage secondInitial = await second.WaitForMessageAsync<GameStateMessage>(
            state => state.State.RoomId == created.RoomId
                && state.State.Status == "running",
            timeout.Token);
        Assert.Equal(created.RoomId, firstInitial.State.RoomId);
        Assert.Equal(firstInitial.State.RoomId, secondInitial.State.RoomId);

        NetworkPlayerDto initialPlayer = secondInitial.State.Players.Single(
            player => player.PlayerId == firstJoined.PlayerId);
        int initialPelletCount = secondInitial.State.RemainingPellets.Length;
        GridPointDto clientPositionBeforeInput = first.Store.LastGameState!.Players.Single(
            player => player.PlayerId == firstJoined.PlayerId).Position;

        await first.SendAsync(new PlayerInputMessage("right"), timeout.Token);

        Assert.Equal(
            clientPositionBeforeInput,
            first.Store.LastGameState!.Players.Single(
                player => player.PlayerId == firstJoined.PlayerId).Position);

        GameStateMessage moved = await second.WaitForMessageAsync<GameStateMessage>(
            state => state.State.RoomId == created.RoomId
                && state.State.Players.Any(player =>
                    player.PlayerId == firstJoined.PlayerId
                    && player.Position != initialPlayer.Position
                    && player.Score > initialPlayer.Score),
            timeout.Token);
        NetworkPlayerDto movedPlayer = moved.State.Players.Single(
            player => player.PlayerId == firstJoined.PlayerId);
        Assert.NotEqual(initialPlayer.Position, movedPlayer.Position);
        Assert.True(movedPlayer.Score >= 10);
        Assert.True(moved.State.RemainingPellets.Length < initialPelletCount);

        GameOverMessage firstOver = await first.WaitForMessageAsync<GameOverMessage>(
            over => over.State.RoomId == created.RoomId,
            timeout.Token);
        GameOverMessage secondOver = await second.WaitForMessageAsync<GameOverMessage>(
            over => over.State.RoomId == created.RoomId,
            timeout.Token);
        Assert.Equal("timeexpired", firstOver.State.Result!.Reason);
        Assert.Equal(firstJoined.PlayerId, firstOver.State.Result.WinnerPlayerId);
        Assert.Equal(firstOver.State.Result, secondOver.State.Result);

        await database.WaitForRoomRowCountAsync(created.RoomId, 2, timeout.Token);
        StoredMatchRow[] rows = await database.ReadRoomRowsAsync(created.RoomId);
        Assert.Equal(2, rows.Length);
        Assert.Equal(
            "win",
            rows.Single(row => row.PlayerId == firstJoined.PlayerId).Result);
        Assert.Equal(
            "loss",
            rows.Single(row => row.PlayerId == secondJoined.PlayerId).Result);
        Assert.All(rows, row => Assert.Equal("timeexpired", row.EndReason));

        Assert.True(await first.Leaderboard.RequestTopAsync(timeout.Token));
        await first.WaitUntilAsync(
            () => first.Leaderboard.State == ClientLeaderboardState.Ready,
            timeout.Token);
        Assert.Equal(2, first.Leaderboard.Entries.Count);
        Assert.Equal(
            ["E2E Alice", "E2E Bob"],
            first.Leaderboard.Entries.Select(entry => entry.PlayerName).Order());

        await WaitUntilAsync(
            () => server.MatchManager.GetRoomSnapshot(created.RoomId) is null,
            timeout.Token);
        await first.SendAsync(new CreateRoomMessage(), timeout.Token);
        RoomCreatedMessage nextRoom = await first.WaitForMessageAsync<RoomCreatedMessage>(
            room => room.RoomId != created.RoomId,
            timeout.Token);
        RoomJoinedMessage nextJoined = await first.WaitForMessageAsync<RoomJoinedMessage>(
            joined => joined.RoomId == nextRoom.RoomId,
            timeout.Token);

        Assert.NotEqual(created.RoomId, nextRoom.RoomId);
        Assert.Equal(nextRoom.RoomId, nextJoined.RoomId);
        Assert.Equal(firstConnectionId, first.Network.ConnectionId);
        Assert.Equal(secondConnectionId, second.Network.ConnectionId);
        Assert.Equal(NetworkConnectionState.Connected, first.Network.State);
        Assert.Equal(NetworkConnectionState.Connected, second.Network.State);
    }

    [Fact]
    public async Task TwoConcurrentRoomsRemainIsolatedWhenOneMatchFinishes()
    {
        using var timeout = CreateTimeout();
        using var database = await EndToEndDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, null, timeout.Token);
        await using var firstA = await FullClient.ConnectAsync(server, "Room A 1", timeout.Token);
        await using var secondA = await FullClient.ConnectAsync(server, "Room A 2", timeout.Token);
        await using var firstB = await FullClient.ConnectAsync(server, "Room B 1", timeout.Token);
        await using var secondB = await FullClient.ConnectAsync(server, "Room B 2", timeout.Token);

        (RoomCreatedMessage roomA, RoomJoinedMessage playerA) =
            await CreateRoomAsync(firstA, timeout.Token);
        (RoomCreatedMessage roomB, _) = await CreateRoomAsync(firstB, timeout.Token);
        RoomJoinedMessage otherA = await JoinRoomAsync(secondA, roomA.RoomId, timeout.Token);
        await JoinRoomAsync(secondB, roomB.RoomId, timeout.Token);

        GameStateMessage initialA1 = await WaitForRunningAsync(firstA, roomA.RoomId, timeout.Token);
        GameStateMessage initialA2 = await WaitForRunningAsync(secondA, roomA.RoomId, timeout.Token);
        GameStateMessage initialB1 = await WaitForRunningAsync(firstB, roomB.RoomId, timeout.Token);
        await WaitForRunningAsync(secondB, roomB.RoomId, timeout.Token);
        Assert.Equal(initialA1.State.RoomId, initialA2.State.RoomId);
        Assert.NotEqual(initialA1.State.RoomId, initialB1.State.RoomId);

        firstB.DrainEvents();
        GameStateDto beforeInputB = firstB.Store.LastGameState!;
        Dictionary<Guid, GridPointDto> positionsBeforeB = beforeInputB.Players
            .ToDictionary(player => player.PlayerId, player => player.Position);

        await firstA.SendAsync(new PlayerInputMessage("right"), timeout.Token);
        GameStateMessage changedA = await secondA.WaitForMessageAsync<GameStateMessage>(
            state => state.State.RoomId == roomA.RoomId
                && state.State.Players.Any(player =>
                    player.PlayerId == playerA.PlayerId
                    && player.Score >= 10),
            timeout.Token);
        GameStateMessage unchangedB = await firstB.WaitForMessageAsync<GameStateMessage>(
            state => state.State.RoomId == roomB.RoomId
                && state.State.SnapshotNumber > beforeInputB.SnapshotNumber,
            timeout.Token);

        Assert.NotEqual(
            initialA2.State.Players.Single(
                player => player.PlayerId == playerA.PlayerId).Position,
            changedA.State.Players.Single(
                player => player.PlayerId == playerA.PlayerId).Position);
        Assert.All(
            unchangedB.State.Players,
            player => Assert.Equal(positionsBeforeB[player.PlayerId], player.Position));
        Assert.Contains(
            unchangedB.State.RemainingPellets,
            point => point == new GridPointDto(2, 1));

        AssertSnapshotsBelongTo(firstA, roomA.RoomId);
        AssertSnapshotsBelongTo(secondA, roomA.RoomId);
        AssertSnapshotsBelongTo(firstB, roomB.RoomId);
        AssertSnapshotsBelongTo(secondB, roomB.RoomId);

        secondB.DrainEvents();
        long secondBBeforeFinish = secondB.Store.LastSnapshotNumber!.Value;
        await secondA.DisposeAsync();

        GameOverMessage overA = await firstA.WaitForMessageAsync<GameOverMessage>(
            over => over.State.RoomId == roomA.RoomId,
            timeout.Token);
        GameStateMessage stillRunningB1 = await firstB.WaitForMessageAsync<GameStateMessage>(
            state => state.State.RoomId == roomB.RoomId
                && state.State.Status == "running"
                && state.State.SnapshotNumber > unchangedB.State.SnapshotNumber,
            timeout.Token);
        GameStateMessage stillRunningB2 = await secondB.WaitForMessageAsync<GameStateMessage>(
            state => state.State.RoomId == roomB.RoomId
                && state.State.Status == "running"
                && state.State.SnapshotNumber > secondBBeforeFinish,
            timeout.Token);

        Assert.Equal("disconnect", overA.State.Result!.Reason);
        Assert.Equal(playerA.PlayerId, overA.State.Result.WinnerPlayerId);
        Assert.Equal(roomB.RoomId, stillRunningB1.State.RoomId);
        Assert.Equal(roomB.RoomId, stillRunningB2.State.RoomId);
        Assert.Equal(
            MatchRoomStatus.Running,
            server.MatchManager.GetRoomSnapshot(roomB.RoomId)!.Status);
        Assert.True(server.IsRunning);

        await database.WaitForRoomRowCountAsync(roomA.RoomId, 2, timeout.Token);
        StoredMatchRow[] rowsA = await database.ReadRoomRowsAsync(roomA.RoomId);
        Assert.Equal(2, rowsA.Length);
        Assert.Equal(
            "win",
            rowsA.Single(row => row.PlayerId == playerA.PlayerId).Result);
        Assert.Equal(
            "loss",
            rowsA.Single(row => row.PlayerId == otherA.PlayerId).Result);
        Assert.All(rowsA, row => Assert.Equal("disconnect", row.EndReason));

        AssertSnapshotsBelongTo(firstA, roomA.RoomId);
        AssertSnapshotsBelongTo(firstB, roomB.RoomId);
        AssertSnapshotsBelongTo(secondB, roomB.RoomId);
    }

    private static async Task<(RoomCreatedMessage Created, RoomJoinedMessage Joined)>
        CreateRoomAsync(FullClient client, CancellationToken cancellationToken)
    {
        await client.SendAsync(new CreateRoomMessage(), cancellationToken);
        RoomCreatedMessage created = await client.WaitForMessageAsync<RoomCreatedMessage>(
            cancellationToken: cancellationToken);
        RoomJoinedMessage joined = await client.WaitForMessageAsync<RoomJoinedMessage>(
            message => message.RoomId == created.RoomId,
            cancellationToken);
        return (created, joined);
    }

    private static async Task<RoomJoinedMessage> JoinRoomAsync(
        FullClient client,
        Guid roomId,
        CancellationToken cancellationToken)
    {
        await client.SendAsync(new JoinRoomMessage(roomId), cancellationToken);
        return await client.WaitForMessageAsync<RoomJoinedMessage>(
            message => message.RoomId == roomId,
            cancellationToken);
    }

    private static Task<GameStateMessage> WaitForRunningAsync(
        FullClient client,
        Guid roomId,
        CancellationToken cancellationToken)
    {
        return client.WaitForMessageAsync<GameStateMessage>(
            state => state.State.RoomId == roomId && state.State.Status == "running",
            cancellationToken);
    }

    private static void AssertSnapshotsBelongTo(FullClient client, Guid expectedRoomId)
    {
        Assert.NotEmpty(client.GameStateHistory);
        Assert.All(
            client.GameStateHistory,
            state => Assert.Equal(expectedRoomId, state.State.RoomId));
    }

    private static async Task<PacmanTcpServer> StartServerAsync(
        EndToEndDatabase database,
        MatchManager? manager,
        CancellationToken cancellationToken)
    {
        var server = new PacmanTcpServer(
            IPAddress.Loopback,
            0,
            matchManager: manager,
            resultRepository: database.ResultRepository,
            leaderboardRepository: database.Leaderboard);
        await server.StartAsync(cancellationToken);
        return server;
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

    private static CancellationTokenSource CreateTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(20));
    }

    private sealed class FullClient : IAsyncDisposable
    {
        private readonly List<ProtocolMessage> _pendingMessages = [];
        private readonly List<GameStateMessage> _gameStateHistory = [];

        private FullClient(PacmanNetworkClient network)
        {
            Network = network;
            Store = new ClientGameStateStore();
            Leaderboard = new ClientLeaderboardController(network);
        }

        public PacmanNetworkClient Network { get; }

        public ClientGameStateStore Store { get; }

        public ClientLeaderboardController Leaderboard { get; }

        public IReadOnlyList<GameStateMessage> GameStateHistory =>
            _gameStateHistory.AsReadOnly();

        public static async Task<FullClient> ConnectAsync(
            PacmanTcpServer server,
            string name,
            CancellationToken cancellationToken)
        {
            var network = new PacmanNetworkClient(new PacmanNetworkClientOptions(
                server.LocalEndPoint!.Address.ToString(),
                server.LocalEndPoint.Port,
                name));
            var client = new FullClient(network);

            try
            {
                await network.ConnectAsync(cancellationToken);
                client.DrainEvents();
                return client;
            }
            catch
            {
                await network.DisposeAsync();
                throw;
            }
        }

        public ValueTask SendAsync(
            ProtocolMessage message,
            CancellationToken cancellationToken)
        {
            return Network.SendAsync(message, cancellationToken);
        }

        public async Task<TMessage> WaitForMessageAsync<TMessage>(
            Func<TMessage, bool>? predicate = null,
            CancellationToken cancellationToken = default)
            where TMessage : ProtocolMessage
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(5));

            while (true)
            {
                DrainEvents();
                int index = _pendingMessages.FindIndex(message =>
                    message is TMessage typed && (predicate is null || predicate(typed)));

                if (index >= 0)
                {
                    TMessage result = (TMessage)_pendingMessages[index];
                    _pendingMessages.RemoveAt(index);
                    return result;
                }

                await timer.WaitForNextTickAsync(cancellationToken);
            }
        }

        public async Task WaitUntilAsync(
            Func<bool> condition,
            CancellationToken cancellationToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(5));

            while (!condition())
            {
                DrainEvents();

                if (!condition())
                {
                    await timer.WaitForNextTickAsync(cancellationToken);
                }
            }
        }

        public void DrainEvents()
        {
            while (Network.TryReadEvent(out PacmanNetworkEvent? networkEvent))
            {
                Store.Apply(networkEvent);
                Leaderboard.HandleEvent(networkEvent);

                if (networkEvent is MessageReceivedEvent received)
                {
                    _pendingMessages.Add(received.Message);

                    if (received.Message is GameStateMessage gameState)
                    {
                        _gameStateHistory.Add(gameState);
                    }
                }
            }
        }

        public ValueTask DisposeAsync()
        {
            return Network.DisposeAsync();
        }
    }

    private sealed record StoredMatchRow(
        Guid PlayerId,
        string PlayerName,
        int Score,
        string Result,
        string EndReason);

    private sealed class EndToEndDatabase : IDisposable
    {
        private readonly string _directoryPath;

        private EndToEndDatabase(string directoryPath, ScoreDatabase database)
        {
            _directoryPath = directoryPath;
            Database = database;
            ResultRepository = new MatchResultRepository(database);
            Leaderboard = new LeaderboardRepository(database);
        }

        public ScoreDatabase Database { get; }

        public MatchResultRepository ResultRepository { get; }

        public LeaderboardRepository Leaderboard { get; }

        public static async Task<EndToEndDatabase> CreateAsync()
        {
            string directoryPath = Path.Combine(
                Path.GetTempPath(),
                $"pacman-full-e2e-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directoryPath);
            var database = new ScoreDatabase(Path.Combine(directoryPath, "scores.db"));
            await database.InitializeAsync();
            return new EndToEndDatabase(directoryPath, database);
        }

        public async Task<StoredMatchRow[]> ReadRoomRowsAsync(Guid roomId)
        {
            await using var connection = new SqliteConnection(
                new SqliteConnectionStringBuilder
                {
                    DataSource = Database.DatabasePath,
                    Mode = SqliteOpenMode.ReadWrite,
                    Pooling = false,
                }.ToString());
            await connection.OpenAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT player_id, player_name, score, result, end_reason
                FROM match_results
                WHERE room_id = $roomId
                ORDER BY player_id;
                """;
            command.Parameters.AddWithValue("$roomId", roomId.ToString("D"));
            await using SqliteDataReader reader = await command.ExecuteReaderAsync();
            var rows = new List<StoredMatchRow>();

            while (await reader.ReadAsync())
            {
                rows.Add(new StoredMatchRow(
                    Guid.Parse(reader.GetString(0)),
                    reader.GetString(1),
                    reader.GetInt32(2),
                    reader.GetString(3),
                    reader.GetString(4)));
            }

            return rows.ToArray();
        }

        public async Task WaitForRoomRowCountAsync(
            Guid roomId,
            int expectedCount,
            CancellationToken cancellationToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));

            while ((await ReadRoomRowsAsync(roomId)).Length != expectedCount)
            {
                await timer.WaitForNextTickAsync(cancellationToken);
            }
        }

        public void Dispose()
        {
            ResultRepository.Dispose();

            if (Directory.Exists(_directoryPath))
            {
                Directory.Delete(_directoryPath, recursive: true);
            }
        }
    }
}
