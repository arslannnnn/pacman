namespace Pacman.Shared;

public sealed record GridPointDto(int X, int Y);

public sealed record RoomInfoDto(
    Guid RoomId,
    string Status,
    int ParticipantCount,
    int Capacity);

public sealed record RoomStateDto(
    Guid RoomId,
    string Status,
    long SnapshotNumber,
    int ParticipantCount,
    int Capacity,
    GameResultDto? Result);

public sealed record NetworkPlayerDto(
    Guid PlayerId,
    GridPointDto Position,
    string Direction,
    int Score,
    int Lives,
    bool IsEliminated);

public sealed record NetworkGhostDto(
    int GhostId,
    GridPointDto Position,
    string Direction);

public sealed record GameResultDto(
    Guid? WinnerPlayerId,
    string Reason,
    Guid? DisconnectedPlayerId,
    bool IsDraw);

public sealed record GameStateDto(
    Guid RoomId,
    string Status,
    long SnapshotNumber,
    int Width,
    int Height,
    GridPointDto[] Walls,
    NetworkPlayerDto[] Players,
    NetworkGhostDto[] Ghosts,
    GridPointDto[] RemainingPellets,
    int RemainingTimeMilliseconds,
    GameResultDto? Result);

public sealed record LeaderboardEntryDto(
    int Rank,
    string PlayerName,
    int Score,
    string Result,
    DateTimeOffset FinishedAtUtc);

public sealed record AchievementEntryDto(
    string Id,
    string Title,
    string Description,
    long Current,
    int Target,
    bool Unlocked);
