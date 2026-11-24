using System.Globalization;
using Microsoft.Data.Sqlite;
using Pacman.GameLogic;
using Pacman.Server;

namespace Pacman.Tests;

public sealed class LeaderboardRepositoryTests
{
    private static readonly DateTimeOffset BaseTime =
        new(2026, 1, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EmptyDatabaseReturnsEmptyLeaderboard()
    {
        using var database = await TestDatabase.CreateAsync();

        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync();

        Assert.Empty(entries);
    }

    [Fact]
    public async Task OneSavedResultIsMappedToLeaderboardEntry()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Alice", 120, "win", BaseTime);

        LeaderboardEntry entry = Assert.Single(
            await database.Leaderboard.GetTopAsync());

        Assert.Equal(1, entry.Rank);
        Assert.Equal("Alice", entry.PlayerName);
        Assert.Equal(120, entry.Score);
        Assert.Equal("win", entry.Result);
        Assert.Equal(BaseTime, entry.FinishedAtUtc);
        Assert.Equal(TimeSpan.Zero, entry.FinishedAtUtc.Offset);
    }

    [Fact]
    public async Task ResultsAreOrderedByScoreDescending()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Middle", 50, "loss", BaseTime);
        await database.InsertAsync("Low", 10, "win", BaseTime);
        await database.InsertAsync("High", 100, "draw", BaseTime);

        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync();

        Assert.Equal(["High", "Middle", "Low"], entries.Select(entry => entry.PlayerName));
    }

    [Fact]
    public async Task EqualScoresAreOrderedByEarlierFinishTime()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Later", 100, "win", BaseTime.AddMinutes(1));
        await database.InsertAsync("Earlier", 100, "loss", BaseTime);

        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync();

        Assert.Equal(["Earlier", "Later"], entries.Select(entry => entry.PlayerName));
    }

    [Fact]
    public async Task EqualScoresAndTimesAreOrderedById()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Inserted first", 100, "win", BaseTime);
        await database.InsertAsync("Inserted second", 100, "loss", BaseTime);

        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync();

        Assert.Equal(
            ["Inserted first", "Inserted second"],
            entries.Select(entry => entry.PlayerName));
    }

    [Fact]
    public async Task DefaultLimitReturnsTenResults()
    {
        using var database = await TestDatabase.CreateAsync();

        for (int score = 0; score < 12; score++)
        {
            await database.InsertAsync($"Player {score}", score, "win", BaseTime);
        }

        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync();

        Assert.Equal(LeaderboardRepository.DefaultLimit, entries.Count);
        Assert.Equal(11, entries[0].Score);
        Assert.Equal(2, entries[^1].Score);
    }

    [Fact]
    public async Task CustomLimitRestrictsResultCount()
    {
        using var database = await TestDatabase.CreateAsync();

        for (int score = 1; score <= 5; score++)
        {
            await database.InsertAsync($"Player {score}", score, "win", BaseTime);
        }

        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync(limit: 3);

        Assert.Equal(3, entries.Count);
        Assert.Equal([5, 4, 3], entries.Select(entry => entry.Score));
    }

    [Fact]
    public async Task InvalidLimitsAreRejected()
    {
        using var database = await TestDatabase.CreateAsync();

        foreach (int invalidLimit in new[] { -1, 0, 101 })
        {
            ArgumentOutOfRangeException exception =
                await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                    () => database.Leaderboard.GetTopAsync(invalidLimit));
            Assert.Equal("limit", exception.ParamName);
        }
    }

    [Fact]
    public async Task EqualPlayerNamesAreNotMerged()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Same name", 80, "win", BaseTime);
        await database.InsertAsync("Same name", 30, "loss", BaseTime.AddMinutes(1));

        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync();

        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry => Assert.Equal("Same name", entry.PlayerName));
        Assert.Equal([80, 30], entries.Select(entry => entry.Score));
    }

    [Fact]
    public async Task WinsLossesAndDrawsAreIncluded()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Winner", 30, "win", BaseTime);
        await database.InsertAsync("Loser", 20, "loss", BaseTime);
        await database.InsertAsync("Drawing player", 10, "draw", BaseTime);

        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync();

        Assert.Equal(["win", "loss", "draw"], entries.Select(entry => entry.Result));
    }

    [Fact]
    public async Task RanksAreSequentialWithinRequestedSelection()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("First", 30, "win", BaseTime);
        await database.InsertAsync("Second", 20, "loss", BaseTime);
        await database.InsertAsync("Third", 10, "draw", BaseTime);

        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync(limit: 3);

        Assert.Equal([1, 2, 3], entries.Select(entry => entry.Rank));
    }

    [Fact]
    public async Task ZeroScoreIsIncluded()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Zero", 0, "loss", BaseTime);

        LeaderboardEntry entry = Assert.Single(
            await database.Leaderboard.GetTopAsync());

        Assert.Equal(0, entry.Score);
    }

    [Fact]
    public async Task SqlCharactersInPlayerNameAreReturnedLiterally()
    {
        const string playerName = "Robert'); DROP TABLE match_results;--";
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync(playerName, 42, "win", BaseTime);

        LeaderboardEntry entry = Assert.Single(
            await database.Leaderboard.GetTopAsync());

        Assert.Equal(playerName, entry.PlayerName);
        Assert.Equal(1, await database.CountRowsAsync());
    }

    [Fact]
    public async Task ReopenedDatabaseCanBeRead()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("Persistent", 55, "win", BaseTime);
        var reopenedDatabase = new ScoreDatabase(database.Database.DatabasePath);
        await reopenedDatabase.InitializeAsync();
        var reopenedLeaderboard = new LeaderboardRepository(reopenedDatabase);

        LeaderboardEntry entry = Assert.Single(await reopenedLeaderboard.GetTopAsync());

        Assert.Equal("Persistent", entry.PlayerName);
        Assert.Equal(55, entry.Score);
    }

    [Fact]
    public async Task NewlySavedResultsAppearWithoutRecreatingRepository()
    {
        using var database = await TestDatabase.CreateAsync();
        Assert.Empty(await database.Leaderboard.GetTopAsync());
        using var writer = new MatchResultRepository(database.Database);
        var result = new CompletedMatchResult(
            Guid.NewGuid(),
            [
                new CompletedMatchPlayer(Guid.NewGuid(), "New winner", 90),
                new CompletedMatchPlayer(Guid.NewGuid(), "New loser", 10),
            ],
            WinnerPlayerId: null,
            GameEndReason.TimeExpired,
            BaseTime);

        await writer.SaveAsync(result);
        IReadOnlyList<LeaderboardEntry> entries =
            await database.Leaderboard.GetTopAsync();

        Assert.Equal(2, entries.Count);
        Assert.Equal([90, 10], entries.Select(entry => entry.Score));
    }

    [Fact]
    public async Task ReadingLeaderboardDoesNotChangeStoredRows()
    {
        using var database = await TestDatabase.CreateAsync();
        await database.InsertAsync("First", 100, "win", BaseTime);
        await database.InsertAsync("Second", 50, "loss", BaseTime);
        string[] before = await database.ReadStoredRowsAsync();

        await database.Leaderboard.GetTopAsync();

        Assert.Equal(before, await database.ReadStoredRowsAsync());
    }

    private sealed class TestDatabase : IDisposable
    {
        private readonly string _directoryPath;

        private TestDatabase(string directoryPath, ScoreDatabase database)
        {
            _directoryPath = directoryPath;
            Database = database;
            Leaderboard = new LeaderboardRepository(database);
        }

        public ScoreDatabase Database { get; }

        public LeaderboardRepository Leaderboard { get; }

        public static async Task<TestDatabase> CreateAsync()
        {
            string directoryPath = Path.Combine(
                Path.GetTempPath(),
                $"pacman-leaderboard-tests-{Guid.NewGuid():N}");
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
                    room_id,
                    player_id,
                    player_name,
                    score,
                    result,
                    end_reason,
                    finished_at_utc)
                VALUES (
                    $roomId,
                    $playerId,
                    $playerName,
                    $score,
                    $result,
                    'timeexpired',
                    $finishedAtUtc);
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

        public async Task<long> CountRowsAsync()
        {
            await using SqliteConnection connection = await OpenConnectionAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM match_results;";
            return (long)(await command.ExecuteScalarAsync())!;
        }

        public async Task<string[]> ReadStoredRowsAsync()
        {
            await using SqliteConnection connection = await OpenConnectionAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT id, room_id, player_id, player_name, score, result, end_reason, finished_at_utc
                FROM match_results
                ORDER BY id;
                """;
            await using SqliteDataReader reader = await command.ExecuteReaderAsync();
            var rows = new List<string>();

            while (await reader.ReadAsync())
            {
                rows.Add(string.Join(
                    '\u001f',
                    Enumerable.Range(0, reader.FieldCount).Select(
                        index => Convert.ToString(
                            reader.GetValue(index),
                            CultureInfo.InvariantCulture))));
            }

            return rows.ToArray();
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
