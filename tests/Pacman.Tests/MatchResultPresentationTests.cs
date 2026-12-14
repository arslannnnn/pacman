using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class MatchResultPresentationTests
{
    private static readonly Guid One = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Two = Guid.Parse("20000000-0000-0000-0000-000000000002");

    [Theory]
    [InlineData(false, "disconnect")]
    [InlineData(true, "forfeit")]
    public void TechnicalLoserWithHigherScoreGetsDefeatPresentation(bool secondLoses, string reason)
    {
        Guid loser = secondLoses ? Two : One;
        var result = new GameResultDto(secondLoses ? One : Two, reason, loser, false);
        var model = Build(result, loser, secondLoses ? 10 : 500, secondLoses ? 500 : 10);
        var presentation = MatchResultPresentation.Create(model);
        Assert.Equal(LocalMatchOutcome.Lose, model.LocalOutcome);
        Assert.Equal("You Lose", model.OutcomeText);
        Assert.Equal("Technical defeat: " + reason, model.ReasonText);
        Assert.Equal("TECHNICAL DEFEAT", presentation.Caption);
        Assert.Equal(UiPalette.Loss, presentation.Accent);
        Assert.Equal(UiPalette.LossPanelBackground, presentation.Background);
        var local = secondLoses ? model.PlayerTwo : model.PlayerOne;
        Assert.True(local.IsLocalPlayer);
        Assert.False(local.IsWinner);
        Assert.Equal(500, local.Score);
        Assert.True((secondLoses ? model.PlayerOne : model.PlayerTwo).IsWinner);
    }

    [Theory]
    [InlineData("timeexpired")]
    [InlineData("allplayerseliminated")]
    public void NormalLossDoesNotClaimTechnicalDefeat(string reason)
    {
        var model = Build(new(Two, reason, null, false), One);
        Assert.Equal(LocalMatchOutcome.Lose, model.LocalOutcome);
        Assert.Equal("MATCH COMPLETE", MatchResultPresentation.Create(model).Caption);
        Assert.StartsWith("Reason: ", model.ReasonText);
        Assert.False(model.IsTechnicalVictory);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ServerDrawNeverMarksWinnerEvenWithUnequalScoresOrResidualWinnerId(bool secondLocal, bool hasWinnerId)
    {
        var model = Build(new(hasWinnerId ? One : null, "timeexpired", null, true), secondLocal ? Two : One);
        var presentation = MatchResultPresentation.Create(model);
        Assert.Equal(LocalMatchOutcome.Draw, model.LocalOutcome);
        Assert.Equal("Draw", model.OutcomeText);
        Assert.Equal("No winner", model.WinnerText);
        Assert.False(model.PlayerOne.IsWinner);
        Assert.False(model.PlayerTwo.IsWinner);
        Assert.Equal(120, model.PlayerOne.Score);
        Assert.Equal(80, model.PlayerTwo.Score);
        Assert.Equal("MATCH COMPLETE", presentation.Caption);
        Assert.Equal(UiPalette.Draw, presentation.Accent);
        Assert.Equal(UiPalette.DrawPanelBackground, presentation.Background);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingSnapshotPreservesOutcomeWithoutInventingScores(bool isDraw)
    {
        var result = new GameResultDto(isDraw ? null : Two, "timeexpired", null, isDraw);
        var model = MatchResultViewModelBuilder.Build(result, null, One);
        Assert.Equal(isDraw ? LocalMatchOutcome.Draw : LocalMatchOutcome.Lose, model.LocalOutcome);
        Assert.Null(model.PlayerOne.Score);
        Assert.Null(model.PlayerTwo.Score);
        Assert.NotNull(MatchResultScreenLayout.Create(model.LocalOutcome, 800, 600));
    }

    private static MatchResultViewModel Build(GameResultDto result, Guid local, int oneScore = 120, int twoScore = 80)
    {
        var state = new GameStateDto(Guid.NewGuid(), "finished", 1, 3, 3, [],
            [new(One, new(0, 0), "right", oneScore, 1, false),
             new(Two, new(2, 2), "left", twoScore, 1, false)], [], [], 0, result);
        return MatchResultViewModelBuilder.Build(result, state, local);
    }
}
