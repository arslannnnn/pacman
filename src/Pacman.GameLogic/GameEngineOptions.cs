namespace Pacman.GameLogic;

public sealed record GameEngineOptions
{
    public TimeSpan MovementStepInterval { get; init; } = TimeSpan.FromMilliseconds(150);

    public TimeSpan GhostMovementStepInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    public TimeSpan MatchDuration { get; init; } = TimeSpan.FromSeconds(180);

    public TimeSpan RespawnProtectionDuration { get; init; } = TimeSpan.FromMilliseconds(500);

    public int InitialLives { get; init; } = 3;

    public int PelletPoints { get; init; } = ScoreRules.PelletPoints;

    internal void Validate()
    {
        if (MovementStepInterval < GameEngine.TickDuration)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MovementStepInterval),
                "Movement interval cannot be shorter than one simulation tick.");
        }

        if (GhostMovementStepInterval < GameEngine.TickDuration
            || GhostMovementStepInterval.Ticks % GameEngine.TickDuration.Ticks != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(GhostMovementStepInterval),
                "Ghost movement interval must be a positive multiple of the simulation tick.");
        }

        if (MatchDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(MatchDuration));
        }

        if (RespawnProtectionDuration < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(RespawnProtectionDuration));
        }

        if (InitialLives <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(InitialLives));
        }

        if (PelletPoints <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(PelletPoints));
        }
    }
}
