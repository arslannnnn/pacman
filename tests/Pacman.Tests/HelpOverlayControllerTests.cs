using Pacman.Client;

namespace Pacman.Tests;

public sealed class HelpOverlayControllerTests
{
    [Fact]
    public void ClosedHelpDoesNotConsumeNormalInput()
    {
        var help = new HelpOverlayController();
        Assert.False(help.HandleInput());
        Assert.False(help.HandleInput(escapePressed: true, backspacePressed: true, backClicked: true));
        Assert.False(help.IsOpen);
    }

    [Fact]
    public void OpeningAndVisibleFramesConsumeUnderlyingActions()
    {
        var help = new HelpOverlayController();
        Assert.True(help.HandleInput(togglePressed: true));
        Assert.True(help.IsOpen);
        Assert.True(help.HandleInput());
        Assert.True(help.IsOpen);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryCloseMethodConsumesClosingFrameThenReleasesInput(int method)
    {
        var help = new HelpOverlayController();
        help.HandleInput(togglePressed: true);
        Assert.True(help.HandleInput(togglePressed: method == 0, escapePressed: method == 1,
            backspacePressed: method == 2, backClicked: method == 3));
        Assert.False(help.IsOpen);
        Assert.False(help.HandleInput());
    }

    [Fact]
    public void SimultaneousToggleAndEscapeCannotFallThroughToExit()
    {
        var help = new HelpOverlayController();
        Assert.True(help.HandleInput(togglePressed: true, escapePressed: true));
        Assert.True(help.IsOpen);
        Assert.True(help.HandleInput(togglePressed: true, escapePressed: true));
        Assert.False(help.IsOpen);
    }

    [Fact]
    public void ReopeningDoesNotRetainOldCloseActions()
    {
        var help = new HelpOverlayController();
        for (int i = 0; i < 3; i++)
        {
            Assert.True(help.HandleInput(togglePressed: true));
            Assert.True(help.IsOpen);
            Assert.True(help.HandleInput(backClicked: true));
            Assert.False(help.IsOpen);
        }
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(320, 240)]
    [InlineData(20, 20)]
    [InlineData(0, 0)]
    public void BackButtonBoundsRemainInsideWindow(int width, int height)
    {
        var bounds = HelpScreenRenderer.CreateBackButton(width, height).Bounds;
        Assert.True(bounds.X >= 0 && bounds.Y >= 0 && bounds.Width >= 0 && bounds.Height >= 0);
        Assert.True(bounds.X + bounds.Width <= width);
        Assert.True(bounds.Y + bounds.Height <= height);
    }

    [Fact]
    public void MouseCloseUsesVisibleButtonBounds()
    {
        var bounds = HelpScreenRenderer.CreateBackButton(800, 600).Bounds;
        var help = new HelpOverlayController();
        help.HandleInput(togglePressed: true);
        Assert.True(help.HandleInput(backClicked: LobbyPointerInput.Contains(bounds, bounds.X + 1, bounds.Y + 1)));
        Assert.False(help.IsOpen);
        Assert.False(LobbyPointerInput.Contains(bounds, bounds.X + bounds.Width, bounds.Y));
    }
}
