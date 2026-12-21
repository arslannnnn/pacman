using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class MatchResultScreenLayoutTests
{
    [Theory]
    [InlineData(LocalMatchOutcome.Win, 640, 480)]
    [InlineData(LocalMatchOutcome.Lose, 640, 480)]
    [InlineData(LocalMatchOutcome.Draw, 640, 480)]
    [InlineData(LocalMatchOutcome.Win, 800, 600)]
    [InlineData(LocalMatchOutcome.Lose, 800, 600)]
    [InlineData(LocalMatchOutcome.Draw, 800, 600)]
    [InlineData(LocalMatchOutcome.Win, 1280, 720)]
    [InlineData(LocalMatchOutcome.Lose, 1280, 720)]
    [InlineData(LocalMatchOutcome.Draw, 1280, 720)]
    public void PanelsAndHintsDoNotOverlapAtSupportedSizes(LocalMatchOutcome outcome, int width, int height)
    {
        var layout = Assert.IsType<MatchResultScreenLayout>(MatchResultScreenLayout.Create(outcome, width, height));
        foreach (var panel in new[] { layout.Banner, layout.PlayerOne, layout.PlayerTwo, layout.Reason })
        {
            Assert.True(panel.X >= 0 && panel.Y >= 0 && panel.Width > 0 && panel.Height > 0);
            Assert.True(panel.X + panel.Width <= width);
            Assert.True(panel.Y + panel.Height <= height);
        }
        Assert.True(layout.Banner.Y + layout.Banner.Height < layout.PlayerOne.Y);
        Assert.True(layout.PlayerOne.X + layout.PlayerOne.Width < layout.PlayerTwo.X);
        Assert.Equal(layout.PlayerOne.Width, layout.PlayerTwo.Width);
        Assert.Equal(layout.PlayerOne.Y, layout.PlayerTwo.Y);
        Assert.True(layout.PlayerOne.Height >= 132);
        Assert.True(layout.PlayerOne.Y + layout.PlayerOne.Height < layout.Reason.Y);
        var back = MatchResultScreenLayout.ReturnButton(width, height).Bounds;
        Assert.True(layout.Reason.Y + layout.Reason.Height < back.Y);
        Assert.True(back.Y + back.Height < layout.FooterY);
        Assert.True(layout.FooterY + UiStyle.CaptionSize <= height);
    }

    [Theory]
    [InlineData(640, 480)]
    [InlineData(1280, 720)]
    [InlineData(800, 900)]
    public void ReturnTargetFollowsScaledCanvasAndExcludesTheFooter(int width, int height)
    {
        var viewport = UiViewport.Create(width, height);
        var button = MatchResultScreenLayout.ReturnButton(UiViewport.DesignWidth, UiViewport.DesignHeight);
        bool Hits(float x, float y)
        {
            var point = viewport.ToCanvas(new(x, y));
            return LobbyPointerInput.Contains(button.Bounds, point.X, point.Y);
        }

        Assert.True(Hits(width / 2f, viewport.Y + 536 * viewport.Scale));
        Assert.False(Hits(width / 2f, viewport.Y + 570 * viewport.Scale));
        Assert.False(Hits(viewport.X + 100 * viewport.Scale, viewport.Y + 536 * viewport.Scale));
    }

    [Theory]
    [InlineData(LocalMatchOutcome.Neutral)]
    public void NeutralResultsKeepExistingRenderer(LocalMatchOutcome outcome)
    {
        Assert.Null(MatchResultScreenLayout.Create(outcome, 800, 600));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 600)]
    [InlineData(639, 600)]
    [InlineData(800, 479)]
    public void UnsupportedSizesUseFallback(int width, int height)
    {
        Assert.Null(MatchResultScreenLayout.Create(LocalMatchOutcome.Win, width, height));
    }

    [Theory]
    [InlineData(false, "disconnect")]
    [InlineData(true, "forfeit")]
    public void TechnicalVictoryWithLowerScoreStillSelectsWinnerScreen(bool secondWins, string reason)
    {
        Guid one = Guid.Parse("10000000-0000-0000-0000-000000000001");
        Guid two = Guid.Parse("20000000-0000-0000-0000-000000000002");
        Guid winner = secondWins ? two : one;
        var result = new GameResultDto(winner, reason, secondWins ? one : two, false);
        var state = new GameStateDto(Guid.NewGuid(), "finished", 1, 3, 3, [],
            [new(one, new(0, 0), "right", secondWins ? 500 : 10, 1, false),
             new(two, new(2, 2), "left", secondWins ? 10 : 500, 1, false)], [], [], 0, result);
        var model = MatchResultViewModelBuilder.Build(result, state, winner);
        Assert.NotNull(MatchResultScreenLayout.Create(model.LocalOutcome, 800, 600));
        var winningCard = secondWins ? model.PlayerTwo : model.PlayerOne;
        Assert.True(winningCard.IsWinner && winningCard.IsLocalPlayer);
        Assert.Equal(10, winningCard.Score);
        Assert.True(model.IsTechnicalVictory);
        Assert.Contains(reason, model.ReasonText);
        Assert.NotNull(MatchResultScreenLayout.Create(
            MatchResultViewModelBuilder.Build(result, state, secondWins ? one : two).LocalOutcome, 800, 600));
    }
}
