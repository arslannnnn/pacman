namespace Pacman.GameLogic;

public sealed class Pellet
{
    internal Pellet(GridPosition position)
    {
        Position = position;
    }

    public GridPosition Position { get; }

    public bool IsCollected { get; internal set; }
}
