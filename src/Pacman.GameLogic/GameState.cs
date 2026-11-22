using System.Collections.ObjectModel;

namespace Pacman.GameLogic;

public sealed class GameState
{
    private readonly Dictionary<GridPosition, Pellet> _pellets;

    internal GameState(
        Maze maze,
        IEnumerable<PlayerState> players,
        IEnumerable<GhostState> ghosts,
        Dictionary<GridPosition, Pellet> pellets)
    {
        Maze = maze;
        var playerDictionary = players.ToDictionary(player => player.Id);
        Players = new ReadOnlyDictionary<Guid, PlayerState>(playerDictionary);
        Ghosts = Array.AsReadOnly(ghosts.ToArray());
        _pellets = pellets;
        Pellets = new ReadOnlyDictionary<GridPosition, Pellet>(_pellets);
    }

    public Maze Maze { get; }

    public IReadOnlyDictionary<Guid, PlayerState> Players { get; }

    public IReadOnlyList<GhostState> Ghosts { get; }

    public IReadOnlyDictionary<GridPosition, Pellet> Pellets { get; }

    public GameStatus Status { get; internal set; } = GameStatus.Waiting;

    public TimeSpan ElapsedTime { get; internal set; }

    public GameResult? Result { get; internal set; }

    public int RemainingPelletCount => _pellets.Values.Count(pellet => !pellet.IsCollected);
}
