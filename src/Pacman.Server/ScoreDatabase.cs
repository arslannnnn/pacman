using Microsoft.Data.Sqlite;

namespace Pacman.Server;

public sealed class ScoreDatabase
{
    public const string MatchResultsTableName = "match_results";
    public const string LeaderboardIndexName = "ix_match_results_leaderboard";

    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS match_results (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            room_id TEXT NOT NULL,
            player_id TEXT NOT NULL,
            player_name TEXT NOT NULL,
            score INTEGER NOT NULL CHECK (score >= 0),
            result TEXT NOT NULL CHECK (result IN ('win', 'loss', 'draw')),
            end_reason TEXT NOT NULL,
            finished_at_utc TEXT NOT NULL,
            CONSTRAINT uq_match_results_room_player UNIQUE (room_id, player_id)
        );

        CREATE INDEX IF NOT EXISTS ix_match_results_leaderboard
            ON match_results (score DESC, finished_at_utc ASC);
        """;

    private readonly string _connectionString;
    private readonly string _readOnlyConnectionString;

    public ScoreDatabase(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path cannot be empty.", nameof(databasePath));
        }

        DatabasePath = Path.GetFullPath(databasePath);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString();
        _readOnlyConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();
    }

    public string DatabasePath { get; }

    internal SqliteConnection CreateConnection() => new(_connectionString);

    internal SqliteConnection CreateReadOnlyConnection() => new(_readOnlyConnectionString);

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            string? directoryPath = Path.GetDirectoryName(DatabasePath);

            if (!string.IsNullOrEmpty(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            await using SqliteConnection connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = SchemaSql;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is SqliteException
                or IOException
                or UnauthorizedAccessException)
        {
            throw new ScoreDatabaseException(
                $"Не удалось открыть или инициализировать SQLite-базу '{DatabasePath}'.",
                exception);
        }
    }
}

public sealed class ScoreDatabaseException : Exception
{
    public ScoreDatabaseException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
