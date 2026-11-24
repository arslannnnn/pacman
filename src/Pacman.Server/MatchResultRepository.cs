using System.Globalization;
using Microsoft.Data.Sqlite;
using Pacman.GameLogic;

namespace Pacman.Server;

public sealed record CompletedMatchPlayer(Guid PlayerId, string PlayerName, int Score);

public sealed record CompletedMatchResult(
    Guid RoomId,
    IReadOnlyList<CompletedMatchPlayer> Players,
    Guid? WinnerPlayerId,
    GameEndReason EndReason,
    DateTimeOffset FinishedAtUtc);

public interface IMatchResultRepository
{
    Task SaveAsync(
        CompletedMatchResult matchResult,
        CancellationToken cancellationToken = default);
}

public sealed class MatchResultRepository : IMatchResultRepository, IDisposable
{
    private const string InsertSql = """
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
            $endReason,
            $finishedAtUtc)
        ON CONFLICT(room_id, player_id) DO NOTHING;
        """;

    private const string SelectSql = """
        SELECT player_name, score, result, end_reason, finished_at_utc
        FROM match_results
        WHERE room_id = $roomId AND player_id = $playerId;
        """;

    private readonly ScoreDatabase _database;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private bool _disposed;

    public MatchResultRepository(ScoreDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
    }

    public async Task SaveAsync(
        CompletedMatchResult matchResult,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Validate(matchResult);
        await _writeLock.WaitAsync(cancellationToken);

        try
        {
            await SaveCoreAsync(matchResult, cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _writeLock.Dispose();
    }

    private async Task SaveCoreAsync(
        CompletedMatchResult matchResult,
        CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = _database.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using SqliteTransaction transaction =
            (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            foreach (CompletedMatchPlayer player in matchResult.Players)
            {
                string outcome = GetOutcome(matchResult, player.PlayerId);
                await InsertIfMissingAsync(
                    connection,
                    transaction,
                    matchResult,
                    player,
                    outcome,
                    cancellationToken);
                await VerifyStoredRowAsync(
                    connection,
                    transaction,
                    matchResult,
                    player,
                    outcome,
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static async Task InsertIfMissingAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CompletedMatchResult matchResult,
        CompletedMatchPlayer player,
        string outcome,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = InsertSql;
        AddKeyParameters(command, matchResult.RoomId, player.PlayerId);
        command.Parameters.AddWithValue("$playerName", player.PlayerName);
        command.Parameters.AddWithValue("$score", player.Score);
        command.Parameters.AddWithValue("$result", outcome);
        command.Parameters.AddWithValue("$endReason", ToStorageName(matchResult.EndReason));
        command.Parameters.AddWithValue(
            "$finishedAtUtc",
            matchResult.FinishedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task VerifyStoredRowAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CompletedMatchResult matchResult,
        CompletedMatchPlayer player,
        string outcome,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = SelectSql;
        AddKeyParameters(command, matchResult.RoomId, player.PlayerId);
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException("Saved match result row could not be read back.");
        }

        string finishedAtUtc = matchResult.FinishedAtUtc.ToString("O", CultureInfo.InvariantCulture);
        bool matches = reader.GetString(0) == player.PlayerName
            && reader.GetInt32(1) == player.Score
            && reader.GetString(2) == outcome
            && reader.GetString(3) == ToStorageName(matchResult.EndReason)
            && reader.GetString(4) == finishedAtUtc;

        if (!matches)
        {
            throw new MatchResultConflictException(matchResult.RoomId, player.PlayerId);
        }
    }

    private static void AddKeyParameters(
        SqliteCommand command,
        Guid roomId,
        Guid playerId)
    {
        command.Parameters.AddWithValue("$roomId", roomId.ToString("D"));
        command.Parameters.AddWithValue("$playerId", playerId.ToString("D"));
    }

    private static string GetOutcome(CompletedMatchResult matchResult, Guid playerId)
    {
        if (matchResult.WinnerPlayerId is null)
        {
            return "draw";
        }

        return matchResult.WinnerPlayerId == playerId ? "win" : "loss";
    }

    private static string ToStorageName<T>(T value)
        where T : struct, Enum
    {
        return value.ToString().ToLowerInvariant();
    }

    private static void Validate(CompletedMatchResult matchResult)
    {
        ArgumentNullException.ThrowIfNull(matchResult);

        if (matchResult.RoomId == Guid.Empty)
        {
            throw new ArgumentException("Room identifier cannot be empty.", nameof(matchResult));
        }

        if (matchResult.Players.Count != MatchRoom.MaximumParticipants
            || matchResult.Players.Select(player => player.PlayerId).Distinct().Count()
                != MatchRoom.MaximumParticipants)
        {
            throw new ArgumentException(
                "A completed match must contain exactly two distinct players.",
                nameof(matchResult));
        }

        if (matchResult.Players.Any(player =>
            player.PlayerId == Guid.Empty
            || string.IsNullOrWhiteSpace(player.PlayerName)
            || player.Score < 0))
        {
            throw new ArgumentException("Completed player data is invalid.", nameof(matchResult));
        }

        if (matchResult.WinnerPlayerId is not null
            && matchResult.Players.All(
                player => player.PlayerId != matchResult.WinnerPlayerId.Value))
        {
            throw new ArgumentException("Winner must be one of the match players.", nameof(matchResult));
        }

        if (matchResult.FinishedAtUtc.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Finish time must be UTC.", nameof(matchResult));
        }
    }
}

public sealed class MatchResultConflictException : Exception
{
    public MatchResultConflictException(Guid roomId, Guid playerId)
        : base($"Stored result conflicts with room {roomId} and player {playerId}.")
    {
        RoomId = roomId;
        PlayerId = playerId;
    }

    public Guid RoomId { get; }

    public Guid PlayerId { get; }
}
