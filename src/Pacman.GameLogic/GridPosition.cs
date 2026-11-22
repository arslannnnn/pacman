namespace Pacman.GameLogic;

public readonly record struct GridPosition(int X, int Y)
{
    public GridPosition Move(Direction direction)
    {
        return direction switch
        {
            Direction.Up => this with { Y = Y - 1 },
            Direction.Down => this with { Y = Y + 1 },
            Direction.Left => this with { X = X - 1 },
            Direction.Right => this with { X = X + 1 },
            Direction.None => this,
            _ => throw new ArgumentOutOfRangeException(nameof(direction)),
        };
    }
}
