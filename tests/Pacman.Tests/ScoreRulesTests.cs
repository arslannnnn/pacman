using Pacman.GameLogic;

namespace Pacman.Tests;

public sealed class ScoreRulesTests
{
    [Fact]
    public void CalculatePelletScore_ReturnsTenPointsPerPellet()
    {
        int score = ScoreRules.CalculatePelletScore(3);

        Assert.Equal(30, score);
    }
}
