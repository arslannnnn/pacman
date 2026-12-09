using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class HudPresentationTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(64)]
    [InlineData(320)]
    [InlineData(800)]
    [InlineData(3840)]
    public void PanelsStayInsideHudWithoutOverlapping(int width)
    {
        HudLayout layout = HudLayout.Create(width);
        foreach (var panel in new[] { layout.PlayerOne, layout.Timer, layout.PlayerTwo })
        {
            Assert.True(panel.Width >= 0 && panel.Height >= 0);
            Assert.True(panel.X >= 0 && panel.Y >= 0);
            Assert.True(panel.X + panel.Width <= Math.Max(0, width) + 0.001f);
            Assert.True(panel.Y + panel.Height <= GameScreenLayout.HudHeight);
        }
        Assert.True(layout.PlayerOne.X + layout.PlayerOne.Width <= layout.Timer.X + 0.001f);
        Assert.True(layout.Timer.X + layout.Timer.Width <= layout.PlayerTwo.X + 0.001f);
        Assert.Equal(layout.PlayerOne.Width, layout.PlayerTwo.Width);
    }

    [Fact]
    public void TimerIsCenteredAndMazeViewportDoesNotMove()
    {
        var layout = HudLayout.Create(800);
        Assert.Equal(400, layout.Timer.X + layout.Timer.Width / 2);
        Assert.Equal(160, layout.Timer.Width);
        Assert.True(layout.PlayerOne.Width > layout.Timer.Width);
        Assert.Equal(new MazeViewport(30, 70, 740, 500), GameScreenLayout.CreateMazeViewport(800, 600));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(9999, true)]
    [InlineData(10000, true)]
    [InlineData(10001, false)]
    [InlineData(120000, false)]
    public void TimeWarningUsesOnlyValidServerMilliseconds(int milliseconds, bool expected)
    {
        var model = HudViewModelBuilder.Build(State(milliseconds), null)!;
        Assert.Equal(expected, model.IsTimeLow);
        Assert.Equal(HudViewModelBuilder.FormatRemainingTime(milliseconds), model.RemainingTime);
    }

    [Fact]
    public void WarningResetsWithNextSnapshotAndMissingValuesRemainUnknown()
    {
        var state = State(5000);
        Assert.True(HudViewModelBuilder.Build(state, null)!.IsTimeLow);
        var next = HudViewModelBuilder.Build(state with { RemainingTimeMilliseconds = -1 }, null)!;
        Assert.False(next.IsTimeLow);
        Assert.Equal("--:--", next.RemainingTime);
        Assert.Null(next.PlayerOne.Score);
        Assert.Null(next.PlayerTwo.Lives);
        Assert.False(HudViewModelBuilder.Build(state with { RemainingTimeMilliseconds = 60000 }, null)!.IsTimeLow);
        Assert.Equal(5000, state.RemainingTimeMilliseconds);
    }

    private static GameStateDto State(int milliseconds) =>
        new(Guid.Parse("10000000-0000-0000-0000-000000000001"), "running", 1, 3, 3, [], [], [], [], milliseconds, null);
}
