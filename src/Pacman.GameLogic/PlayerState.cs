namespace Pacman.GameLogic;

public sealed class PlayerState
{
    internal PlayerState(Guid id, GridPosition startPosition, int initialLives)
    {
        Id = id;
        StartPosition = startPosition;
        Position = startPosition;
        Lives = initialLives;
    }

    public Guid Id { get; }

    public GridPosition StartPosition { get; }

    public GridPosition Position { get; internal set; }

    public Direction Direction { get; internal set; }

    public int Lives { get; internal set; }

    public int Score { get; internal set; }

    public TimeSpan RespawnProtectionRemaining { get; internal set; }

    public bool IsEliminated => Lives == 0;
}
