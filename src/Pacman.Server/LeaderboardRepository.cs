using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Pacman.Server;

public sealed record LeaderboardEntry(
    int Rank,
    string PlayerName,
    int Score,
    string Result,
    DateTimeOffset FinishedAtUtc);

public sealed class LeaderboardRepository
{
    public const int DefaultLimit = 10;
    public const int MaximumLimit = 100;

    private const string SelectTopScoresSql = """
        SELECT player_name, score, result, finished_at_utc
        FROM match_results
        ORDER BY score DESC, finished_at_utc ASC, id ASC
        LIMIT $limit;
        """;

    private readonly ScoreDatabase _database;

    public LeaderboardRepository(ScoreDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
    }

    public async Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(
        int limit = DefaultLimit,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > MaximumLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(limit),
                limit,
                $"Limit must be between 1 and {MaximumLimit}.");
        }

        await using SqliteConnection connection = _database.CreateReadOnlyConnection();
        await connection.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = SelectTopScoresSql;
        command.Parameters.AddWithValue("$limit", limit);
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        var entries = new List<LeaderboardEntry>();

        while (await reader.ReadAsync(cancellationToken))
        {
            string storedFinishedAtUtc = reader.GetString(3);

            if (!DateTimeOffset.TryParseExact(
                storedFinishedAtUtc,
                "O",
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out DateTimeOffset finishedAtUtc))
            {
                throw new InvalidDataException(
                    "A leaderboard row contains an invalid UTC finish time.");
            }

            entries.Add(new LeaderboardEntry(
                entries.Count + 1,
                reader.GetString(0),
                reader.GetInt32(1),
                reader.GetString(2),
                finishedAtUtc.ToUniversalTime()));
        }

        return entries.AsReadOnly();
    }
}
