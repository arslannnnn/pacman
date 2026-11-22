namespace Pacman.GameLogic;

/// <summary>
/// Server-side scoring rules. Clients must only display the score sent by the server.
/// </summary>
public static class ScoreRules
{
    public const int PelletPoints = 10;

    public static int CalculatePelletScore(int collectedPellets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(collectedPellets);

        return checked(collectedPellets * PelletPoints);
    }
}
