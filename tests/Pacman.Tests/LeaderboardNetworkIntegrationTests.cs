using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.Data.Sqlite;
using Pacman.Client;
using Pacman.GameLogic;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class LeaderboardNetworkIntegrationTests
{
    private static readonly DateTimeOffset BaseTime =
        new(2026, 2, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ClientControllerReceivesLeaderboardFromRealSocketServer()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Controller player", 321, "win", BaseTime);
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var network = CreatePacmanNetworkClient(server, "controller-reader");
        var controller = new ClientLeaderboardController(network);
        await network.ConnectAsync(timeout.Token);

        Assert.True(await controller.RequestTopAsync(timeout.Token));
        await PumpControllerUntilAsync(
            network,
            controller,
            () => controller.State == ClientLeaderboardState.Ready,
            timeout.Token);

        LeaderboardEntryDto entry = Assert.Single(controller.Entries);
        Assert.Equal("Controller player", entry.PlayerName);
        Assert.Equal(321, entry.Score);
    }

    [Fact]
    public async Task ClientControllerRefreshShowsNewlyFinishedMatch()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        var manager = new MatchManager(engineOptions: new GameEngineOptions
        {
            MatchDuration = TimeSpan.FromMilliseconds(100),
        });
        await using var server = await StartServerAsync(database, manager, timeout.Token);
        await using var reader = CreatePacmanNetworkClient(server, "leaderboard-reader");
        var controller = new ClientLeaderboardController(reader);
        await reader.ConnectAsync(timeout.Token);
        Assert.True(await controller.RequestTopAsync(timeout.Token));
        await PumpControllerUntilAsync(
            reader,
            controller,
            () => controller.State == ClientLeaderboardState.Ready,
            timeout.Token);
        Assert.Empty(controller.Entries);

        await using var first = await ConnectAsync(server, "Alice", timeout.Token);
        await using var second = await ConnectAsync(server, "Bob", timeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(first, timeout.Token);
        await JoinRoomAsync(second, room.RoomId, timeout.Token);
        await first.ReceiveUntilAsync<GameOverMessage>(
            message => message.State.RoomId == room.RoomId,
            timeout.Token);
        await WaitUntilAsync(
            async () => (await database.Leaderboard.GetTopAsync()).Count == 2,
            timeout.Token);

        Assert.True(await controller.RequestTopAsync(timeout.Token));
        await PumpControllerUntilAsync(
            reader,
            controller,
            () => controller.State == ClientLeaderboardState.Ready,
            timeout.Token);

        Assert.Equal(2, controller.Entries.Count);
        Assert.Equal(
            ["Alice", "Bob"],
            controller.Entries.Select(entry => entry.PlayerName).Order());
    }

    [Fact]
    public async Task RequestWithoutLimitReturnsAtMostTenEntries()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();

        for (int score = 0; score < 12; score++)
        {
            await database.InsertAsync($"Player {score}", score, "win", BaseTime);
        }

        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        LeaderboardMessage response = await client.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal(10, response.Entries.Length);
        Assert.Equal(11, response.Entries[0].Score);
        Assert.Equal(2, response.Entries[^1].Score);
    }

    [Fact]
    public async Task RequestUsesCustomLimit()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();

        for (int score = 1; score <= 5; score++)
        {
            await database.InsertAsync($"Player {score}", score, "win", BaseTime);
        }

        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendAsync(new GetLeaderboardMessage(3), timeout.Token);
        LeaderboardMessage response = await client.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal([5, 4, 3], response.Entries.Select(entry => entry.Score));
    }

    [Fact]
    public async Task EmptyDatabaseReturnsEmptyEntries()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        LeaderboardMessage response = await client.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token);

        Assert.Empty(response.Entries);
    }

    [Fact]
    public async Task ResponseUsesScoreTimeAndIdOrdering()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Later", 100, "win", BaseTime.AddMinutes(1));
        await database.InsertAsync("Earlier first", 100, "loss", BaseTime);
        await database.InsertAsync("Earlier second", 100, "draw", BaseTime);
        await database.InsertAsync("Highest", 200, "win", BaseTime.AddMinutes(2));
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        LeaderboardMessage response = await client.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal(
            ["Highest", "Earlier first", "Earlier second", "Later"],
            response.Entries.Select(entry => entry.PlayerName));
        Assert.Equal([1, 2, 3, 4], response.Entries.Select(entry => entry.Rank));
    }

    [Fact]
    public async Task NetworkResponseMatchesLeaderboardRepository()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Alice", 90, "win", BaseTime);
        await database.InsertAsync("Bob", 40, "loss", BaseTime.AddSeconds(1));
        IReadOnlyList<LeaderboardEntry> expected = await database.Leaderboard.GetTopAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        LeaderboardMessage response = await client.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal(expected.Count, response.Entries.Length);

        for (int index = 0; index < expected.Count; index++)
        {
            Assert.Equal(expected[index].Rank, response.Entries[index].Rank);
            Assert.Equal(expected[index].PlayerName, response.Entries[index].PlayerName);
            Assert.Equal(expected[index].Score, response.Entries[index].Score);
            Assert.Equal(expected[index].Result, response.Entries[index].Result);
            Assert.Equal(expected[index].FinishedAtUtc, response.Entries[index].FinishedAtUtc);
        }
    }

    [Fact]
    public async Task LeaderboardIsAvailableBeforeJoiningRoom()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        LeaderboardMessage response = await client.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token);

        Assert.Empty(response.Entries);
        Assert.Equal(0, server.MatchManager.RoomCount);
    }

    [Fact]
    public async Task LeaderboardIsAvailableDuringRunningMatch()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var first = await ConnectAsync(server, "first", timeout.Token);
        await using var second = await ConnectAsync(server, "second", timeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(first, timeout.Token);
        await JoinRoomAsync(second, room.RoomId, timeout.Token);
        await first.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == room.RoomId,
            timeout.Token);

        await first.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        LeaderboardMessage response = await first.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token);

        Assert.Empty(response.Entries);
        Assert.Equal(MatchRoomStatus.Running, server.MatchManager.GetRoomSnapshot(room.RoomId)!.Status);
    }

    [Fact]
    public async Task LeaderboardRequestDoesNotChangeWaitingRoomState()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "creator", timeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(client, timeout.Token);
        MatchRoomSnapshot before = server.MatchManager.GetRoomSnapshot(room.RoomId)!;

        await client.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        await client.ReceiveUntilAsync<LeaderboardMessage>(cancellationToken: timeout.Token);
        MatchRoomSnapshot after = server.MatchManager.GetRoomSnapshot(room.RoomId)!;

        Assert.Equal(before.RoomId, after.RoomId);
        Assert.Equal(before.Status, after.Status);
        Assert.Equal(
            before.Participants.Select(participant => participant.ParticipantId),
            after.Participants.Select(participant => participant.ParticipantId));
        Assert.Null(before.GameState);
        Assert.Null(after.GameState);
        Assert.Null(before.Result);
        Assert.Null(after.Result);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(101)]
    public async Task OutOfRangeLimitReturnsRecoverableError(int limit)
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendAsync(new GetLeaderboardMessage(limit), timeout.Token);
        ErrorMessage error = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal(ProtocolErrorCodes.InvalidLimit, error.Code);
        await AssertPingWorksAsync(client, timeout.Token);
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("\"10\"")]
    public async Task NonIntegerLimitIsAProtocolError(string jsonValue)
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendRawJsonAsync(
            $"{{\"type\":\"get_leaderboard\",\"limit\":{jsonValue}}}",
            timeout.Token);
        ErrorMessage error = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal(ProtocolErrorCodes.InvalidMessage, error.Code);
        Assert.Null(await client.Transport.ReceiveAsync(timeout.Token));
        Assert.True(server.IsRunning);
    }

    [Fact]
    public async Task UnknownRequestFieldIsRejectedByStrictSchema()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendRawJsonAsync(
            "{\"type\":\"get_leaderboard\",\"limit\":5,\"roomId\":\"hidden\"}",
            timeout.Token);
        ErrorMessage error = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal(ProtocolErrorCodes.InvalidMessage, error.Code);
        Assert.Null(await client.Transport.ReceiveAsync(timeout.Token));
    }

    [Fact]
    public async Task LeaderboardRequestBeforeHandshakeIsRejected()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(server.LocalEndPoint!, timeout.Token);
        using var transport = new SocketMessageTransport(socket);

        await transport.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        ErrorMessage error = Assert.IsType<ErrorMessage>(
            await transport.ReceiveAsync(timeout.Token));

        Assert.Equal(ProtocolErrorCodes.ExpectedHello, error.Code);
        Assert.Null(await transport.ReceiveAsync(timeout.Token));
    }

    [Fact]
    public async Task SqliteFailureReturnsSafeErrorWithoutStoppingServer()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);
        database.MakeDatabaseUnavailable();

        await client.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        ErrorMessage error = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal(ProtocolErrorCodes.LeaderboardUnavailable, error.Code);
        Assert.Equal("The leaderboard is temporarily unavailable.", error.Message);
        Assert.DoesNotContain("SQLite", error.Message, StringComparison.OrdinalIgnoreCase);
        await AssertPingWorksAsync(client, timeout.Token);
        Assert.True(server.IsRunning);
    }

    [Fact]
    public async Task NewlyFinishedMatchAppearsInNetworkLeaderboard()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        var manager = new MatchManager(engineOptions: new GameEngineOptions
        {
            MatchDuration = TimeSpan.FromMilliseconds(100),
        });
        await using var server = await StartServerAsync(
            database,
            manager,
            timeout.Token);
        await using var first = await ConnectAsync(server, "Alice", timeout.Token);
        await using var second = await ConnectAsync(server, "Bob", timeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(first, timeout.Token);
        await JoinRoomAsync(second, room.RoomId, timeout.Token);
        await first.ReceiveUntilAsync<GameOverMessage>(
            message => message.State.RoomId == room.RoomId,
            timeout.Token);
        await WaitUntilAsync(
            async () => (await database.Leaderboard.GetTopAsync()).Count == 2,
            timeout.Token);

        await first.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        LeaderboardMessage response = await first.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token);

        Assert.Equal(2, response.Entries.Length);
        Assert.Equal(["Alice", "Bob"], response.Entries.Select(entry => entry.PlayerName).Order());
    }

    [Fact]
    public async Task PingPongStillWorksAfterLeaderboardRequest()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "reader", timeout.Token);

        await client.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        await client.ReceiveUntilAsync<LeaderboardMessage>(cancellationToken: timeout.Token);

        await AssertPingWorksAsync(client, timeout.Token);
    }

    [Fact]
    public async Task LeaderboardRequestsDoNotAffectTwoParallelMatches()
    {
        using var timeout = CreateTimeout();
        using var database = await TestDatabase.CreateAsync();
        await using var server = await StartServerAsync(database, cancellationToken: timeout.Token);
        await using var firstA = await ConnectAsync(server, "a1", timeout.Token);
        await using var secondA = await ConnectAsync(server, "a2", timeout.Token);
        await using var firstB = await ConnectAsync(server, "b1", timeout.Token);
        await using var secondB = await ConnectAsync(server, "b2", timeout.Token);
        (RoomCreatedMessage roomA, _) = await CreateRoomAsync(firstA, timeout.Token);
        (RoomCreatedMessage roomB, _) = await CreateRoomAsync(firstB, timeout.Token);
        await JoinRoomAsync(secondA, roomA.RoomId, timeout.Token);
        await JoinRoomAsync(secondB, roomB.RoomId, timeout.Token);
        GameStateMessage beforeA = await firstA.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == roomA.RoomId,
            timeout.Token);
        GameStateMessage beforeB = await firstB.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == roomB.RoomId,
            timeout.Token);

        await firstA.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        await firstB.SendAsync(new GetLeaderboardMessage(), timeout.Token);
        Assert.Empty((await firstA.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token)).Entries);
        Assert.Empty((await firstB.ReceiveUntilAsync<LeaderboardMessage>(
            cancellationToken: timeout.Token)).Entries);
        GameStateMessage afterA = await firstA.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == roomA.RoomId
                && state.State.SnapshotNumber > beforeA.State.SnapshotNumber,
            timeout.Token);
        GameStateMessage afterB = await firstB.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == roomB.RoomId
                && state.State.SnapshotNumber > beforeB.State.SnapshotNumber,
            timeout.Token);

        Assert.Equal("running", afterA.State.Status);
        Assert.Equal("running", afterB.State.Status);
        Assert.NotEqual(afterA.State.RoomId, afterB.State.RoomId);
    }

    private static async Task AssertPingWorksAsync(
        NetworkTestClient client,
        CancellationToken cancellationToken)
    {
        Guid requestId = Guid.NewGuid();
        await client.SendAsync(new PingMessage(requestId), cancellationToken);
        PongMessage pong = await client.ReceiveUntilAsync<PongMessage>(
            message => message.RequestId == requestId,
            cancellationToken);
        Assert.Equal(requestId, pong.RequestId);
    }

    private static async Task<PacmanTcpServer> StartServerAsync(
        TestDatabase database,
        MatchManager? matchManager = null,
        CancellationToken cancellationToken = default)
    {
        var server = new PacmanTcpServer(
            IPAddress.Loopback,
            0,
            matchManager: matchManager,
            resultRepository: database.ResultRepository,
            leaderboardRepository: database.Leaderboard);
        await server.StartAsync(cancellationToken);
        return server;
    }

    private static Task<NetworkTestClient> ConnectAsync(
        PacmanTcpServer server,
        string name,
        CancellationToken cancellationToken)
    {
        return NetworkTestClient.ConnectAsync(
            server.LocalEndPoint!,
            name,
            cancellationToken);
    }

    private static PacmanNetworkClient CreatePacmanNetworkClient(
        PacmanTcpServer server,
        string name)
    {
        return new PacmanNetworkClient(new PacmanNetworkClientOptions(
            server.LocalEndPoint!.Address.ToString(),
            server.LocalEndPoint.Port,
            name));
    }

    private static async Task PumpControllerUntilAsync(
        PacmanNetworkClient network,
        ClientLeaderboardController controller,
        Func<bool> condition,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(5));

        while (!condition())
        {
            while (network.TryReadEvent(out PacmanNetworkEvent? networkEvent))
            {
                controller.HandleEvent(networkEvent);
            }

            if (!condition())
            {
                await timer.WaitForNextTickAsync(cancellationToken);
            }
        }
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

    private static async Task JoinRoomAsync(
        NetworkTestClient client,
        Guid roomId,
        CancellationToken cancellationToken)
    {
        await client.SendAsync(new JoinRoomMessage(roomId), cancellationToken);
        await client.ReceiveUntilAsync<RoomJoinedMessage>(
            message => message.RoomId == roomId,
            cancellationToken);
    }

    private static async Task WaitUntilAsync(
        Func<Task<bool>> condition,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));

        while (!await condition())
        {
            await timer.WaitForNextTickAsync(cancellationToken);
        }
    }

    private static CancellationTokenSource CreateTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(10));
    }

    private sealed class TestDatabase : IDisposable
    {
        private readonly string _directoryPath;

        private TestDatabase(string directoryPath, ScoreDatabase database)
        {
            _directoryPath = directoryPath;
            Database = database;
            ResultRepository = new MatchResultRepository(database);
            Leaderboard = new LeaderboardRepository(database);
        }

        public ScoreDatabase Database { get; }

        public MatchResultRepository ResultRepository { get; }

        public LeaderboardRepository Leaderboard { get; }

        public static async Task<TestDatabase> CreateAsync()
        {
            string directoryPath = Path.Combine(
                Path.GetTempPath(),
                $"pacman-leaderboard-network-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directoryPath);
            var database = new ScoreDatabase(Path.Combine(directoryPath, "scores.db"));
            await database.InitializeAsync();
            return new TestDatabase(directoryPath, database);
        }

        public async Task InsertAsync(
            string playerName,
            int score,
            string result,
            DateTimeOffset finishedAtUtc)
        {
            await using SqliteConnection connection = await OpenConnectionAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO match_results (
                    room_id, player_id, player_name, score, result, end_reason, finished_at_utc)
                VALUES (
                    $roomId, $playerId, $playerName, $score, $result, 'timeexpired', $finishedAtUtc);
                """;
            command.Parameters.AddWithValue("$roomId", Guid.NewGuid().ToString("D"));
            command.Parameters.AddWithValue("$playerId", Guid.NewGuid().ToString("D"));
            command.Parameters.AddWithValue("$playerName", playerName);
            command.Parameters.AddWithValue("$score", score);
            command.Parameters.AddWithValue("$result", result);
            command.Parameters.AddWithValue(
                "$finishedAtUtc",
                finishedAtUtc.ToString("O", CultureInfo.InvariantCulture));
            await command.ExecuteNonQueryAsync();
        }

        public void MakeDatabaseUnavailable()
        {
            File.Move(Database.DatabasePath, Database.DatabasePath + ".unavailable");
        }

        public void Dispose()
        {
            ResultRepository.Dispose();

            if (Directory.Exists(_directoryPath))
            {
                Directory.Delete(_directoryPath, recursive: true);
            }
        }

        private async Task<SqliteConnection> OpenConnectionAsync()
        {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Database.DatabasePath,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false,
            }.ToString());

            try
            {
                await connection.OpenAsync();
                return connection;
            }
            catch
            {
                await connection.DisposeAsync();
                throw;
            }
        }
    }
}
