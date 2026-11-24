using Microsoft.Data.Sqlite;
using Pacman.Server;

namespace Pacman.Tests;

public sealed class ScoreDatabaseTests
{
    [Fact]
    public async Task InitializeCreatesDatabaseInNewDirectory()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        string databasePath = Path.Combine(
            temporaryDirectory.Path,
            "nested",
            "scores.db");
        var database = new ScoreDatabase(databasePath);

        await database.InitializeAsync(CancellationToken.None);

        Assert.True(File.Exists(databasePath));
        Assert.Equal(Path.GetFullPath(databasePath), database.DatabasePath);
    }

    [Fact]
    public async Task InitializeCreatesMatchResultsTable()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        var database = CreateDatabase(temporaryDirectory);
        await database.InitializeAsync(CancellationToken.None);
        await using SqliteConnection connection = await OpenConnectionAsync(database.DatabasePath);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'table' AND name = 'match_results';
            """;

        long tableCount = (long)(await command.ExecuteScalarAsync(
            CancellationToken.None))!;

        Assert.Equal(1, tableCount);
    }

    [Fact]
    public async Task SchemaContainsExpectedColumnsConstraintsAndLeaderboardIndex()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        var database = CreateDatabase(temporaryDirectory);
        await database.InitializeAsync(CancellationToken.None);
        await using SqliteConnection connection = await OpenConnectionAsync(database.DatabasePath);

        Dictionary<string, ColumnInfo> columns = await ReadColumnsAsync(connection);
        Assert.Equal(8, columns.Count);
        AssertColumn(columns, "id", "INTEGER", isRequired: false, isPrimaryKey: true);
        AssertColumn(columns, "room_id", "TEXT", isRequired: true);
        AssertColumn(columns, "player_id", "TEXT", isRequired: true);
        AssertColumn(columns, "player_name", "TEXT", isRequired: true);
        AssertColumn(columns, "score", "INTEGER", isRequired: true);
        AssertColumn(columns, "result", "TEXT", isRequired: true);
        AssertColumn(columns, "end_reason", "TEXT", isRequired: true);
        AssertColumn(columns, "finished_at_utc", "TEXT", isRequired: true);

        string tableSql = await ReadSchemaSqlAsync(connection, "table", "match_results");
        Assert.Contains("CHECK (score >= 0)", tableSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "CHECK (result IN ('win', 'loss', 'draw'))",
            tableSql,
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "UNIQUE (room_id, player_id)",
            tableSql,
            StringComparison.OrdinalIgnoreCase);

        string indexSql = await ReadSchemaSqlAsync(
            connection,
            "index",
            ScoreDatabase.LeaderboardIndexName);
        Assert.Contains(
            "score DESC, finished_at_utc ASC",
            indexSql,
            StringComparison.OrdinalIgnoreCase);

        await Assert.ThrowsAsync<SqliteException>(() => InsertResultAsync(
            connection,
            roomId: "room-invalid-result",
            playerId: "player-1",
            result: "unknown"));
    }

    [Fact]
    public async Task RepeatedInitializationSucceedsWithoutDuplicatingSchema()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        var database = CreateDatabase(temporaryDirectory);

        await database.InitializeAsync(CancellationToken.None);
        await database.InitializeAsync(CancellationToken.None);

        await using SqliteConnection connection = await OpenConnectionAsync(database.DatabasePath);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'index' AND name = $indexName;
            """;
        command.Parameters.AddWithValue("$indexName", ScoreDatabase.LeaderboardIndexName);
        Assert.Equal(
            1L,
            (long)(await command.ExecuteScalarAsync(CancellationToken.None))!);
    }

    [Fact]
    public async Task RepeatedInitializationPreservesExistingRows()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        var database = CreateDatabase(temporaryDirectory);
        await database.InitializeAsync(CancellationToken.None);

        await using (SqliteConnection connection = await OpenConnectionAsync(database.DatabasePath))
        {
            await InsertResultAsync(connection, "room-1", "player-1", playerName: "Pacman");
        }

        await database.InitializeAsync(CancellationToken.None);

        await using SqliteConnection verification = await OpenConnectionAsync(database.DatabasePath);
        await using SqliteCommand command = verification.CreateCommand();
        command.CommandText = "SELECT player_name FROM match_results WHERE room_id = 'room-1';";
        Assert.Equal(
            "Pacman",
            (string)(await command.ExecuteScalarAsync(CancellationToken.None))!);
    }

    [Fact]
    public async Task RoomAndPlayerPairMustBeUnique()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        var database = CreateDatabase(temporaryDirectory);
        await database.InitializeAsync(CancellationToken.None);
        await using SqliteConnection connection = await OpenConnectionAsync(database.DatabasePath);
        await InsertResultAsync(connection, "room-1", "player-1");

        SqliteException exception = await Assert.ThrowsAsync<SqliteException>(
            () => InsertResultAsync(connection, "room-1", "player-1"));

        Assert.Equal(19, exception.SqliteErrorCode);
    }

    [Fact]
    public async Task NegativeScoreIsRejected()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        var database = CreateDatabase(temporaryDirectory);
        await database.InitializeAsync(CancellationToken.None);
        await using SqliteConnection connection = await OpenConnectionAsync(database.DatabasePath);

        SqliteException exception = await Assert.ThrowsAsync<SqliteException>(() =>
            InsertResultAsync(connection, "room-1", "player-1", score: -1));

        Assert.Equal(19, exception.SqliteErrorCode);
    }

    [Fact]
    public async Task InitializationReleasesDatabaseFile()
    {
        using var temporaryDirectory = new TemporaryDirectory();
        var database = CreateDatabase(temporaryDirectory);
        await database.InitializeAsync(CancellationToken.None);
        string movedPath = Path.Combine(temporaryDirectory.Path, "moved.db");

        File.Move(database.DatabasePath, movedPath);

        Assert.True(File.Exists(movedPath));
        await using SqliteConnection connection = await OpenConnectionAsync(movedPath);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM match_results;";
        Assert.Equal(
            0L,
            (long)(await command.ExecuteScalarAsync(CancellationToken.None))!);
    }

    private static ScoreDatabase CreateDatabase(TemporaryDirectory temporaryDirectory)
    {
        return new ScoreDatabase(Path.Combine(temporaryDirectory.Path, "scores.db"));
    }

    private static async Task<SqliteConnection> OpenConnectionAsync(string databasePath)
    {
        string connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
        }.ToString();
        var connection = new SqliteConnection(connectionString);

        try
        {
            await connection.OpenAsync(CancellationToken.None);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task<Dictionary<string, ColumnInfo>> ReadColumnsAsync(
        SqliteConnection connection)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info('match_results');";
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(
            CancellationToken.None);
        var columns = new Dictionary<string, ColumnInfo>(StringComparer.Ordinal);

        while (await reader.ReadAsync(CancellationToken.None))
        {
            columns.Add(
                reader.GetString(1),
                new ColumnInfo(
                    reader.GetString(2),
                    reader.GetInt64(3) == 1,
                    reader.GetInt64(5) == 1));
        }

        return columns;
    }

    private static void AssertColumn(
        IReadOnlyDictionary<string, ColumnInfo> columns,
        string name,
        string type,
        bool isRequired,
        bool isPrimaryKey = false)
    {
        Assert.True(columns.TryGetValue(name, out ColumnInfo? column), $"Missing column '{name}'.");
        Assert.Equal(type, column.Type);
        Assert.Equal(isRequired, column.IsRequired);
        Assert.Equal(isPrimaryKey, column.IsPrimaryKey);
    }

    private static async Task<string> ReadSchemaSqlAsync(
        SqliteConnection connection,
        string objectType,
        string objectName)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT sql
            FROM sqlite_master
            WHERE type = $objectType AND name = $objectName;
            """;
        command.Parameters.AddWithValue("$objectType", objectType);
        command.Parameters.AddWithValue("$objectName", objectName);
        return (string)(await command.ExecuteScalarAsync(CancellationToken.None))!;
    }

    private static async Task InsertResultAsync(
        SqliteConnection connection,
        string roomId,
        string playerId,
        string playerName = "Player",
        int score = 100,
        string result = "win")
    {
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
                '2026-11-24T00:00:00.0000000Z');
            """;
        command.Parameters.AddWithValue("$roomId", roomId);
        command.Parameters.AddWithValue("$playerId", playerId);
        command.Parameters.AddWithValue("$playerName", playerName);
        command.Parameters.AddWithValue("$score", score);
        command.Parameters.AddWithValue("$result", result);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private sealed record ColumnInfo(string Type, bool IsRequired, bool IsPrimaryKey);

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"pacman-score-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
