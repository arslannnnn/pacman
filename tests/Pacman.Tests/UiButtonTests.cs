using Pacman.Client;

namespace Pacman.Tests;

public sealed class UiButtonTests
{
    [Fact]
    public void LabelIsCenteredWithinButton()
    {
        UiButtonRenderData data = Assert.IsType<UiButtonRenderData>(UiButtonLayout.Prepare(
            "Join", new MazeRectangle(20, 40, 140, 32), text => text.Length * 10));

        Assert.Equal("Join", data.Label);
        Assert.Equal(70, data.TextX);
        Assert.Equal(47, data.TextY);
    }

    [Fact]
    public void LongLabelFitsInsideHorizontalPadding()
    {
        UiButtonRenderData data = Assert.IsType<UiButtonRenderData>(UiButtonLayout.Prepare(
            "Join selected room", new MazeRectangle(20, 40, 96, 32), text => text.Length * 10));

        Assert.Equal("Join ...", data.Label);
        Assert.Equal(28, data.TextX);
        Assert.True(data.TextX + data.Label.Length * 10 <= 116 - UiStyle.SmallGap);
    }

    [Theory]
    [InlineData(0, 32)]
    [InlineData(-1, 32)]
    [InlineData(100, 0)]
    [InlineData(100, -1)]
    [InlineData(float.NaN, 32)]
    [InlineData(100, float.PositiveInfinity)]
    public void InvalidBoundsAreNotRendered(float width, float height)
    {
        Assert.Null(UiButtonLayout.Prepare("Join", new MazeRectangle(0, 0, width, height), text => text.Length));
    }

    [Theory]
    [InlineData(12, 32)]
    [InlineData(100, 10)]
    public void UndersizedButtonDoesNotDrawOverflowingText(int width, int height)
    {
        UiButtonRenderData data = Assert.IsType<UiButtonRenderData>(UiButtonLayout.Prepare(
            "Join", new MazeRectangle(0, 0, width, height), text => text.Length * 10));

        Assert.Empty(data.Label);
    }

    [Theory]
    [InlineData(800)]
    [InlineData(801)]
    [InlineData(1024)]
    public void RowKeepsMarginsAndGapsWithoutOverlapping(int width)
    {
        MazeRectangle[] bounds = Enumerable.Range(0, 5)
            .Select(index => UiButtonLayout.GetRowBounds(width, 532, index, 5)).ToArray();

        Assert.Equal(UiStyle.Margin, bounds[0].X);
        Assert.Equal(width - UiStyle.Margin, bounds[^1].X + bounds[^1].Width);
        for (int index = 1; index < bounds.Length; index++)
            Assert.Equal(UiStyle.SmallGap, bounds[index].X - bounds[index - 1].X - bounds[index - 1].Width);
    }

    [Fact]
    public void LobbyButtonsReflectCallerAvailabilityWithoutChangingInput()
    {
        UiButton[] buttons = LobbyButtonBar.Create(800, 600,
            canCreate: false, canRefresh: true, canViewScores: false, canJoin: false, canLeave: true);

        Assert.Equal([false, true, false, false, true], buttons.Select(button => button.Enabled));
        Assert.Equal(["C Create", "R Refresh", "T Scores", "Enter Join", "L Leave"], buttons.Select(button => button.Label));
        Assert.All(buttons, button => Assert.False(button.Highlighted));
        // Seven existing room rows end at 524; the button row starts at 532.
        Assert.True(buttons[0].Bounds.Y >= 320 + UiStyle.HeadingSize + UiStyle.Gap
            + 6 * UiStyle.CompactLineHeight + UiStyle.SmallSize + UiStyle.SmallGap);
        Assert.True(buttons[0].Bounds.Y + buttons[0].Bounds.Height
            + UiStyle.SmallGap + UiStyle.CaptionSize <= 600 - UiStyle.Gap);
    }

    [Fact]
    public void AvailableJoinActionIsHighlighted()
    {
        UiButton[] buttons = LobbyButtonBar.Create(800, 600, true, true, true, true, false);

        Assert.True(buttons[3].Highlighted);
        Assert.True(buttons[3].Enabled);
    }
}
