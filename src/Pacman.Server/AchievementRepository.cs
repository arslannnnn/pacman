using Microsoft.Data.Sqlite;
using Pacman.Shared;

namespace Pacman.Server;

public sealed class AchievementRepository(ScoreDatabase database)
{
    public async Task<AchievementEntryDto[]> GetAsync(
        string playerName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerName);
        await using SqliteConnection connection = database.CreateReadOnlyConnection();
        await connection.OpenAsync(cancellationToken);
        await using SqliteCommand command = connection.CreateCommand();
        // Two participants can share a name, but a room counts as one completed match.
        command.CommandText = """
            SELECT COUNT(DISTINCT room_id),
                   COUNT(CASE WHEN result = 'win' THEN 1 END),
                   COALESCE(MAX(score), 0)
            FROM match_results
            WHERE player_name = $name COLLATE BINARY;
            """;
        command.Parameters.AddWithValue("$name", playerName);
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        long matches = reader.GetInt64(0);
        long wins = reader.GetInt64(1);
        long best = reader.GetInt64(2);

        return
        [
            Entry("first_victory", "First Victory", "Win your first match", wins, 1),
            Entry("collector", "Collector", "Score 100 points in one match", best, 100),
            Entry("expert_collector", "Expert Collector", "Score 500 points in one match", best, 500),
            Entry("experienced_player", "Experienced Player", "Finish 3 matches", matches, 3),
            Entry("champion", "Champion", "Win 3 matches", wins, 3),
        ];
    }

    private static AchievementEntryDto Entry(
        string id, string title, string description, long current, int target) =>
        new(id, title, description, current, target, current >= target);
}
