using System.Collections.Concurrent;
using System.Net;
using Microsoft.Data.Sqlite;
using Pacman.GameLogic;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class MatchResultPersistenceIntegrationTests
{
    [Fact]
    public async Task WaitingRoomDoesNotCreateDatabaseRows()
    {
        using var timeout = CreateTimeout();
        using var persistence = await TestPersistence.CreateAsync();
        await using var server = await StartServerAsync(
            persistence.Repository,
            cancellationToken: timeout.Token);
        await using var client = await ConnectAsync(server, "waiting-player", timeout.Token);

        (RoomCreatedMessage room, _) = await CreateRoomAsync(client, timeout.Token);
        await client.ReceiveUntilAsync<RoomStateMessage>(
            state => state.Room.RoomId == room.RoomId,
            timeout.Token);

        Assert.Empty(await persistence.ReadRowsAsync());
    }

    [Fact]
    public async Task RunningMatchDoesNotSaveIntermediateScores()
    {
        using var timeout = CreateTimeout();
        using var persistence = await TestPersistence.CreateAsync();
        await using var server = await StartServerAsync(
            persistence.Repository,
            cancellationToken: timeout.Token);
        await using var first = await ConnectAsync(server, "Alice", timeout.Token);
        await using var second = await ConnectAsync(server, "Bob", timeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(first, timeout.Token);
        await JoinRoomAsync(second, room.RoomId, timeout.Token);

        GameStateMessage running = await first.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == room.RoomId
                && state.State.SnapshotNumber > 0,
            timeout.Token);

        Assert.Equal("running", running.State.Status);
        Assert.Empty(await persistence.ReadRowsAsync());
    }

    [Fact]
    public async Task TimedMatchIsSavedWithHelloNamesAndUtcFinishTime()
    {
        using var timeout = CreateTimeout();
        using var persistence = await TestPersistence.CreateAsync();
        var manager = new MatchManager(engineOptions: new GameEngineOptions
        {
            MatchDuration = TimeSpan.FromMilliseconds(100),
        });
        await using var server = await StartServerAsync(
            persistence.Repository,
            manager,
            cancellationToken: timeout.Token);
        await using var first = await ConnectAsync(server, "Alice", timeout.Token);
        await using var second = await ConnectAsync(server, "Bob", timeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(first, timeout.Token);
        await JoinRoomAsync(second, room.RoomId, timeout.Token);

        GameOverMessage gameOver = await first.ReceiveUntilAsync<GameOverMessage>(
            state => state.State.RoomId == room.RoomId,
            timeout.Token);
        await persistence.WaitForRowCountAsync(2, timeout.Token);

        StoredResultRow[] rows = await persistence.ReadRowsAsync();
        Assert.Equal("timeexpired", gameOver.State.Result!.Reason);
        Assert.Equal(["Alice", "Bob"], rows.Select(row => row.PlayerName).Order().ToArray());
        Assert.All(rows, row => Assert.Equal("timeexpired", row.EndReason));
        Assert.All(rows, row => Assert.Equal(TimeSpan.Zero, row.FinishedAtUtc.Offset));
    }

    [Fact]
    public async Task DisconnectSavesTechnicalWinAndLossForBothPlayers()
    {
        using var timeout = CreateTimeout();
        using var persistence = await TestPersistence.CreateAsync();
        await using var server = await StartServerAsync(
            persistence.Repository,
            cancellationToken: timeout.Token);
        var leaving = await ConnectAsync(server, "Leaving", timeout.Token);
        await using var winner = await ConnectAsync(server, "Winner", timeout.Token);

        try
        {
            (RoomCreatedMessage room, RoomJoinedMessage leavingJoined) =
                await CreateRoomAsync(leaving, timeout.Token);
            RoomJoinedMessage winnerJoined = await JoinRoomAsync(
                winner,
                room.RoomId,
                timeout.Token);
            await winner.ReceiveUntilAsync<GameStateMessage>(cancellationToken: timeout.Token);
            await winner.SendAsync(new PlayerInputMessage("left"), timeout.Token);
            await winner.ReceiveUntilAsync<GameStateMessage>(
                state => state.State.Players.Single(
                    player => player.PlayerId == winnerJoined.PlayerId).Score == 10,
                timeout.Token);

            await leaving.DisposeAsync();

            GameOverMessage gameOver = await winner.ReceiveUntilAsync<GameOverMessage>(
                cancellationToken: timeout.Token);
            await persistence.WaitForRowCountAsync(2, timeout.Token);
            StoredResultRow[] rows = await persistence.ReadRowsAsync();

            Assert.Equal(winnerJoined.PlayerId, gameOver.State.Result!.WinnerPlayerId);
            Assert.Equal(
                "loss",
                rows.Single(row => row.PlayerId == leavingJoined.PlayerId).Result);
            Assert.Equal(
                "win",
                rows.Single(row => row.PlayerId == winnerJoined.PlayerId).Result);
            Assert.Equal(
                10,
                rows.Single(row => row.PlayerId == winnerJoined.PlayerId).Score);
            Assert.All(rows, row => Assert.Equal("disconnect", row.EndReason));
        }
        finally
        {
            await leaving.DisposeAsync();
        }
    }

    [Fact]
    public async Task PersistenceFailureIsLoggedAndDoesNotStopAnotherMatch()
    {
        using var timeout = CreateTimeout();
        var repository = new FailingRepository();
        var logs = new ConcurrentQueue<string>();
        await using var server = await StartServerAsync(
            repository,
            log: logs.Enqueue,
            cancellationToken: timeout.Token);
        var leavingA = await ConnectAsync(server, "a1", timeout.Token);
        await using var winnerA = await ConnectAsync(server, "a2", timeout.Token);
        await using var firstB = await ConnectAsync(server, "b1", timeout.Token);
        await using var secondB = await ConnectAsync(server, "b2", timeout.Token);

        try
        {
            (RoomCreatedMessage roomA, _) = await CreateRoomAsync(leavingA, timeout.Token);
            await JoinRoomAsync(winnerA, roomA.RoomId, timeout.Token);
            (RoomCreatedMessage roomB, _) = await CreateRoomAsync(firstB, timeout.Token);
            await JoinRoomAsync(secondB, roomB.RoomId, timeout.Token);
            GameStateMessage beforeB = await firstB.ReceiveUntilAsync<GameStateMessage>(
                state => state.State.RoomId == roomB.RoomId,
                timeout.Token);

            await leavingA.DisposeAsync();

            await winnerA.ReceiveUntilAsync<GameOverMessage>(
                state => state.State.RoomId == roomA.RoomId,
                timeout.Token);
            await WaitUntilAsync(() => repository.AttemptCount == 1, timeout.Token);
            GameStateMessage afterB = await firstB.ReceiveUntilAsync<GameStateMessage>(
                state => state.State.RoomId == roomB.RoomId
                    && state.State.SnapshotNumber > beforeB.State.SnapshotNumber,
                timeout.Token);

            Assert.Equal("running", afterB.State.Status);
            Assert.True(server.IsRunning);
            Assert.Contains(
                logs,
                message => message.Contains(
                    "Не удалось сохранить результат комнаты",
                    StringComparison.Ordinal));
        }
        finally
        {
            await leavingA.DisposeAsync();
        }
    }

    [Fact]
    public async Task DisconnectAfterNormalFinishDoesNotReplaceHistoricalResult()
    {
        using var timeout = CreateTimeout();
        using var persistence = await TestPersistence.CreateAsync();
        var manager = new MatchManager(engineOptions: new GameEngineOptions
        {
            MatchDuration = TimeSpan.FromMilliseconds(100),
        });
        await using var server = await StartServerAsync(
            persistence.Repository,
            manager,
            cancellationToken: timeout.Token);
        var first = await ConnectAsync(server, "Alice", timeout.Token);
        await using var second = await ConnectAsync(server, "Bob", timeout.Token);

        try
        {
            (RoomCreatedMessage room, _) = await CreateRoomAsync(first, timeout.Token);
            await JoinRoomAsync(second, room.RoomId, timeout.Token);
            await second.ReceiveUntilAsync<GameOverMessage>(
                state => state.State.RoomId == room.RoomId,
                timeout.Token);
            await persistence.WaitForRowCountAsync(2, timeout.Token);

            await first.DisposeAsync();

            StoredResultRow[] rows = await persistence.ReadRowsAsync();
            Assert.Equal(2, rows.Length);
            Assert.All(rows, row => Assert.Equal("timeexpired", row.EndReason));
        }
        finally
        {
            await first.DisposeAsync();
        }
    }

    [Fact]
    public async Task ServerStopWaitsForAlreadyStartedPersistence()
    {
        using var timeout = CreateTimeout();
        var repository = new BlockingRepository();
        await using var server = await StartServerAsync(
            repository,
            cancellationToken: timeout.Token);
        var leaving = await ConnectAsync(server, "leaving", timeout.Token);
        await using var winner = await ConnectAsync(server, "winner", timeout.Token);

        try
        {
            (RoomCreatedMessage room, _) = await CreateRoomAsync(leaving, timeout.Token);
            await JoinRoomAsync(winner, room.RoomId, timeout.Token);
            await winner.ReceiveUntilAsync<GameStateMessage>(cancellationToken: timeout.Token);
            await leaving.DisposeAsync();
            await winner.ReceiveUntilAsync<GameOverMessage>(cancellationToken: timeout.Token);
            await repository.Started.WaitAsync(timeout.Token);

            Task stopping = server.StopAsync(timeout.Token);
            Assert.False(stopping.IsCompleted);

            repository.AllowCompletion();
            await stopping;

            Assert.True(repository.Completed);
            Assert.False(server.IsRunning);
        }
        finally
        {
            repository.AllowCompletion();
            await leaving.DisposeAsync();
        }
    }

    private static async Task<PacmanTcpServer> StartServerAsync(
        IMatchResultRepository repository,
        MatchManager? manager = null,
        Action<string>? log = null,
        CancellationToken cancellationToken = default)
    {
        var server = new PacmanTcpServer(
            IPAddress.Loopback,
            0,
            log,
            matchManager: manager,
            resultRepository: repository);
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
        return new CancellationTokenSource(TimeSpan.FromSeconds(10));
    }

    private sealed class FailingRepository : IMatchResultRepository
    {
        private int _attemptCount;

        public int AttemptCount => Volatile.Read(ref _attemptCount);

        public Task SaveAsync(
            CompletedMatchResult matchResult,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _attemptCount);
            return Task.FromException(new IOException("Simulated SQLite write failure."));
        }
    }

    private sealed class BlockingRepository : IMatchResultRepository
    {
        private readonly TaskCompletionSource _completion = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _started = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private int _completed;

        public Task Started => _started.Task;

        public bool Completed => Volatile.Read(ref _completed) == 1;

        public async Task SaveAsync(
            CompletedMatchResult matchResult,
            CancellationToken cancellationToken = default)
        {
            _started.TrySetResult();
            await _completion.Task;
            Volatile.Write(ref _completed, 1);
        }

        public void AllowCompletion() => _completion.TrySetResult();
    }

    private sealed record StoredResultRow(
        Guid PlayerId,
        string PlayerName,
        int Score,
        string Result,
        string EndReason,
        DateTimeOffset FinishedAtUtc);

    private sealed class TestPersistence : IDisposable
    {
        private readonly string _directoryPath;

        private TestPersistence(
            string directoryPath,
            ScoreDatabase database,
            MatchResultRepository repository)
        {
            _directoryPath = directoryPath;
            Database = database;
            Repository = repository;
        }

        public ScoreDatabase Database { get; }

        public MatchResultRepository Repository { get; }

        public static async Task<TestPersistence> CreateAsync()
        {
            string directoryPath = Path.Combine(
                Path.GetTempPath(),
                $"pacman-persistence-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directoryPath);
            var database = new ScoreDatabase(Path.Combine(directoryPath, "scores.db"));
            await database.InitializeAsync();
            return new TestPersistence(
                directoryPath,
                database,
                new MatchResultRepository(database));
        }

        public async Task<StoredResultRow[]> ReadRowsAsync()
        {
            await using SqliteConnection connection = await OpenConnectionAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT player_id, player_name, score, result, end_reason, finished_at_utc
                FROM match_results
                ORDER BY player_id;
                """;
            await using SqliteDataReader reader = await command.ExecuteReaderAsync();
            var rows = new List<StoredResultRow>();

            while (await reader.ReadAsync())
            {
                rows.Add(new StoredResultRow(
                    Guid.Parse(reader.GetString(0)),
                    reader.GetString(1),
                    reader.GetInt32(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    DateTimeOffset.Parse(reader.GetString(5))));
            }

            return rows.ToArray();
        }

        public async Task WaitForRowCountAsync(
            int expectedCount,
            CancellationToken cancellationToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));

            while ((await ReadRowsAsync()).Length != expectedCount)
            {
                await timer.WaitForNextTickAsync(cancellationToken);
            }
        }

        public void Dispose()
        {
            Repository.Dispose();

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
