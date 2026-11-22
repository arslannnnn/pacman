using System.Collections.ObjectModel;
using Pacman.GameLogic;

namespace Pacman.Server;

public sealed record ParticipantSnapshot(Guid ParticipantId, Guid PlayerId, int Slot);

public sealed record PlayerSnapshot(
    Guid PlayerId,
    GridPosition Position,
    Direction Direction,
    int Lives,
    int Score,
    bool IsEliminated,
    TimeSpan RespawnProtectionRemaining);

public sealed record GhostSnapshot(int GhostId, GridPosition Position, Direction Direction);

public sealed record PelletSnapshot(GridPosition Position, bool IsCollected);

public sealed record MatchResultSnapshot(
    Guid? WinnerPlayerId,
    GameEndReason Reason,
    Guid? DisconnectedPlayerId)
{
    public bool IsDraw => WinnerPlayerId is null;
}

public sealed class GameStateSnapshot
{
    internal GameStateSnapshot(GameState state)
    {
        Status = state.Status;
        ElapsedTime = state.ElapsedTime;
        RemainingPelletCount = state.RemainingPelletCount;
        Width = state.Maze.Width;
        Height = state.Maze.Height;
        var walls = new List<GridPosition>();

        for (int y = 0; y < state.Maze.Height; y++)
        {
            for (int x = 0; x < state.Maze.Width; x++)
            {
                var position = new GridPosition(x, y);

                if (state.Maze.GetTile(position) == TileType.Wall)
                {
                    walls.Add(position);
                }
            }
        }

        Walls = walls.AsReadOnly();
        Players = Array.AsReadOnly(state.Players.Values
            .OrderBy(player => player.Id)
            .Select(player => new PlayerSnapshot(
                player.Id,
                player.Position,
                player.Direction,
                player.Lives,
                player.Score,
                player.IsEliminated,
                player.RespawnProtectionRemaining))
            .ToArray());
        Ghosts = Array.AsReadOnly(state.Ghosts
            .OrderBy(ghost => ghost.Id)
            .Select(ghost => new GhostSnapshot(ghost.Id, ghost.Position, ghost.Direction))
            .ToArray());
        Pellets = Array.AsReadOnly(state.Pellets.Values
            .OrderBy(pellet => pellet.Position.Y)
            .ThenBy(pellet => pellet.Position.X)
            .Select(pellet => new PelletSnapshot(pellet.Position, pellet.IsCollected))
            .ToArray());
        Result = state.Result is null
            ? null
            : new MatchResultSnapshot(
                state.Result.WinnerPlayerId,
                state.Result.Reason,
                state.Result.DisconnectedPlayerId);
    }

    public GameStatus Status { get; }

    public TimeSpan ElapsedTime { get; }

    public int RemainingPelletCount { get; }

    public int Width { get; }

    public int Height { get; }

    public ReadOnlyCollection<GridPosition> Walls { get; }

    public ReadOnlyCollection<PlayerSnapshot> Players { get; }

    public ReadOnlyCollection<GhostSnapshot> Ghosts { get; }

    public ReadOnlyCollection<PelletSnapshot> Pellets { get; }

    public MatchResultSnapshot? Result { get; }
}

public sealed class MatchRoomSnapshot
{
    internal MatchRoomSnapshot(
        Guid roomId,
        MatchRoomStatus status,
        IEnumerable<Guid> participants,
        GameState? gameState,
        TimeSpan matchDuration)
    {
        RoomId = roomId;
        Status = status;
        Participants = Array.AsReadOnly(participants
            .Select((participantId, index) => new ParticipantSnapshot(
                participantId,
                participantId,
                index + 1))
            .ToArray());
        GameState = gameState is null ? null : new GameStateSnapshot(gameState);
        MatchDuration = matchDuration;
    }

    public Guid RoomId { get; }

    public MatchRoomStatus Status { get; }

    public ReadOnlyCollection<ParticipantSnapshot> Participants { get; }

    public GameStateSnapshot? GameState { get; }

    public TimeSpan MatchDuration { get; }

    public MatchResultSnapshot? Result => GameState?.Result;
}

public sealed record MatchRoomSummary(Guid RoomId, MatchRoomStatus Status, int ParticipantCount);
