using Microsoft.Data.Sqlite;
using Pacman.GameLogic;
using Pacman.Server;

namespace Pacman.Tests;

public sealed class MatchResultRepositoryTests
{
    private static readonly Guid FirstPlayerId =
        Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid SecondPlayerId =
        Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset FinishedAtUtc =
        new(2026, 11, 24, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task SaveWritesTwoPlayersWithNamesScoresWinLossAndReason()
    {
        using var database = await TestDatabase.CreateAsync();
        using var repository = new MatchResultRepository(database.Database);
        CompletedMatchResult result = CreateResult(
            winnerPlayerId: FirstPlayerId,
            firstScore: 120,
            secondScore: 80,
            reason: GameEndReason.TimeExpired);

        await repository.SaveAsync(result);

        MatchResultRow[] rows = await database.ReadRowsAsync();
        Assert.Equal(2, rows.Length);
        MatchResultRow first = Assert.Single(rows, row => row.PlayerId == FirstPlayerId);
        MatchResultRow second = Assert.Single(rows, row => row.PlayerId == SecondPlayerId);
        Assert.Equal(("Alice", 120, "win"), (first.PlayerName, first.Score, first.Result));
        Assert.Equal(("Bob", 80, "loss"), (second.PlayerName, second.Score, second.Result));
        Assert.All(rows, row => Assert.Equal("timeexpired", row.EndReason));
        Assert.All(rows, row => Assert.Equal(FinishedAtUtc, row.FinishedAtUtc));
    }

    [Fact]
    public async Task DrawIsStoredForBothPlayers()
    {
        using var database = await TestDatabase.CreateAsync();
        using var repository = new MatchResultRepository(database.Database);

        await repository.SaveAsync(CreateResult(
            isDraw: true,
            firstScore: 50,
            secondScore: 50,
            reason: GameEndReason.AllPelletsCollected));

        MatchResultRow[] rows = await database.ReadRowsAsync();
        Assert.Equal(2, rows.Length);
        Assert.All(rows, row => Assert.Equal("draw", row.Result));
        Assert.All(rows, row => Assert.Equal("allpelletscollected", row.EndReason));
    }

    [Fact]
    public async Task DisconnectWinnerComesFromGameResultInsteadOfScoreComparison()
    {
        using var database = await TestDatabase.CreateAsync();
        using var repository = new MatchResultRepository(database.Database);

        await repository.SaveAsync(CreateResult(
            winnerPlayerId: FirstPlayerId,
            firstScore: 10,
            secondScore: 500,
            reason: GameEndReason.Disconnect));

        MatchResultRow[] rows = await database.ReadRowsAsync();
        Assert.Equal("win", rows.Single(row => row.PlayerId == FirstPlayerId).Result);
        Assert.Equal("loss", rows.Single(row => row.PlayerId == SecondPlayerId).Result);
        Assert.All(rows, row => Assert.Equal("disconnect", row.EndReason));
    }

    [Fact]
    public async Task AllPlayersEliminatedReasonIsStoredForBothPlayers()
    {
        using var database = await TestDatabase.CreateAsync();
        using var repository = new MatchResultRepository(database.Database);

        await repository.SaveAsync(CreateResult(reason: GameEndReason.AllPlayersEliminated));

        MatchResultRow[] rows = await database.ReadRowsAsync();
        Assert.Equal(2, rows.Length);
        Assert.All(rows, row => Assert.Equal("allplayerseliminated", row.EndReason));
    }

    [Fact]
    public async Task RepeatedIdenticalSaveDoesNotCreateDuplicates()
    {
        using var database = await TestDatabase.CreateAsync();
        using var repository = new MatchResultRepository(database.Database);
        CompletedMatchResult result = CreateResult();

        await repository.SaveAsync(result);
        await repository.SaveAsync(result);

        Assert.Equal(2, (await database.ReadRowsAsync()).Length);
    }

    [Fact]
    public async Task ConflictingRepeatedSaveThrowsAndPreservesOriginalRows()
    {
        using var database = await TestDatabase.CreateAsync();
        using var repository = new MatchResultRepository(database.Database);
        CompletedMatchResult original = CreateResult(firstScore: 100, secondScore: 20);
        await repository.SaveAsync(original);
        CompletedMatchResult conflicting = original with
        {
            Players =
            [
                new CompletedMatchPlayer(FirstPlayerId, "Alice", 999),
                new CompletedMatchPlayer(SecondPlayerId, "Bob", 20),
            ],
        };

        await Assert.ThrowsAsync<MatchResultConflictException>(
            () => repository.SaveAsync(conflicting));

        MatchResultRow[] rows = await database.ReadRowsAsync();
        Assert.Equal(2, rows.Length);
        Assert.Equal(100, rows.Single(row => row.PlayerId == FirstPlayerId).Score);
    }

    [Fact]
    public async Task ConflictOnSecondPlayerRollsBackFirstPlayerInsert()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertRowAsync(
            CreateResult().RoomId,
            SecondPlayerId,
            "Existing Bob",
            score: 777,
            result: "win",
            endReason: "disconnect",
            FinishedAtUtc);
        using var repository = new MatchResultRepository(database.Database);

        await Assert.ThrowsAsync<MatchResultConflictException>(
            () => repository.SaveAsync(CreateResult()));

        MatchResultRow[] rows = await database.ReadRowsAsync();
        MatchResultRow existing = Assert.Single(rows);
        Assert.Equal(SecondPlayerId, existing.PlayerId);
        Assert.Equal(777, existing.Score);
    }

    [Fact]
    public async Task ResultsFromTwoRoomsAreStoredIndependently()
    {
        using var database = await TestDatabase.CreateAsync();
        using var repository = new MatchResultRepository(database.Database);
        CompletedMatchResult firstRoom = CreateResult(roomId: Guid.NewGuid());
        CompletedMatchResult secondRoom = CreateResult(roomId: Guid.NewGuid());

        await repository.SaveAsync(firstRoom);
        await repository.SaveAsync(secondRoom);

        MatchResultRow[] rows = await database.ReadRowsAsync();
        Assert.Equal(4, rows.Length);
        Assert.Equal(2, rows.Count(row => row.RoomId == firstRoom.RoomId));
        Assert.Equal(2, rows.Count(row => row.RoomId == secondRoom.RoomId));
    }

    [Fact]
    public async Task NewRepositoryInstanceUsesExistingDatabaseWithoutLosingResults()
    {
        using var database = await TestDatabase.CreateAsync();
        CompletedMatchResult firstRoom = CreateResult(roomId: Guid.NewGuid());

        using (var firstRepository = new MatchResultRepository(database.Database))
        {
            await firstRepository.SaveAsync(firstRoom);
        }

        var reopenedDatabase = new ScoreDatabase(database.Database.DatabasePath);
        await reopenedDatabase.InitializeAsync();
        using (var secondRepository = new MatchResultRepository(reopenedDatabase))
        {
            await secondRepository.SaveAsync(CreateResult(roomId: Guid.NewGuid()));
        }

        Assert.Equal(4, (await database.ReadRowsAsync()).Length);
    }

    private static CompletedMatchResult CreateResult(
        Guid? roomId = null,
        Guid? winnerPlayerId = null,
        bool isDraw = false,
        int firstScore = 100,
        int secondScore = 20,
        GameEndReason reason = GameEndReason.TimeExpired)
    {
        return new CompletedMatchResult(
            roomId ?? Guid.Parse("30000000-0000-0000-0000-000000000003"),
            [
                new CompletedMatchPlayer(FirstPlayerId, "Alice", firstScore),
                new CompletedMatchPlayer(SecondPlayerId, "Bob", secondScore),
            ],
            isDraw ? null : winnerPlayerId ?? FirstPlayerId,
            reason,
            FinishedAtUtc);
    }

    private sealed record MatchResultRow(
        Guid RoomId,
        Guid PlayerId,
        string PlayerName,
        int Score,
        string Result,
        string EndReason,
        DateTimeOffset FinishedAtUtc);

    private sealed class TestDatabase : IDisposable
    {
        private readonly string _directoryPath;

        private TestDatabase(string directoryPath, ScoreDatabase database)
        {
            _directoryPath = directoryPath;
            Database = database;
        }

        public ScoreDatabase Database { get; }

        public static async Task<TestDatabase> CreateAsync()
        {
            string directoryPath = Path.Combine(
                Path.GetTempPath(),
                $"pacman-result-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directoryPath);
            var database = new ScoreDatabase(Path.Combine(directoryPath, "scores.db"));
            await database.InitializeAsync();
            return new TestDatabase(directoryPath, database);
        }

        public async Task<MatchResultRow[]> ReadRowsAsync()
        {
            await using SqliteConnection connection = await OpenConnectionAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT room_id, player_id, player_name, score, result, end_reason, finished_at_utc
                FROM match_results
                ORDER BY room_id, player_id;
                """;
            await using SqliteDataReader reader = await command.ExecuteReaderAsync();
            var rows = new List<MatchResultRow>();

            while (await reader.ReadAsync())
            {
                rows.Add(new MatchResultRow(
                    Guid.Parse(reader.GetString(0)),
                    Guid.Parse(reader.GetString(1)),
                    reader.GetString(2),
                    reader.GetInt32(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    DateTimeOffset.Parse(
                        reader.GetString(6),
                        null,
                        System.Globalization.DateTimeStyles.RoundtripKind)));
            }

            return rows.ToArray();
        }

        public async Task InsertRowAsync(
            Guid roomId,
            Guid playerId,
            string playerName,
            int score,
            string result,
            string endReason,
            DateTimeOffset finishedAtUtc)
        {
            await using SqliteConnection connection = await OpenConnectionAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO match_results (
                    room_id, player_id, player_name, score, result, end_reason, finished_at_utc)
                VALUES (
                    $roomId, $playerId, $playerName, $score, $result, $endReason, $finishedAtUtc);
                """;
            command.Parameters.AddWithValue("$roomId", roomId.ToString("D"));
            command.Parameters.AddWithValue("$playerId", playerId.ToString("D"));
            command.Parameters.AddWithValue("$playerName", playerName);
            command.Parameters.AddWithValue("$score", score);
            command.Parameters.AddWithValue("$result", result);
            command.Parameters.AddWithValue("$endReason", endReason);
            command.Parameters.AddWithValue("$finishedAtUtc", finishedAtUtc.ToString("O"));
            await command.ExecuteNonQueryAsync();
        }

        public void Dispose()
        {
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
