namespace Pacman.GameLogic;

public sealed class GhostState
{
    internal GhostState(int id, GridPosition position)
    {
        Id = id;
        StartPosition = position;
        Position = position;
    }

    public int Id { get; }

    public GridPosition StartPosition { get; }

    public GridPosition Position { get; internal set; }

    public Direction Direction { get; internal set; }
}
