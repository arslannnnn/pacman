using System.Numerics;
using Pacman.Client;

namespace Pacman.Tests;

public sealed class UiViewportTests
{
    [Theory]
    [InlineData(800, 600)]
    [InlineData(640, 480)]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(600, 900)]
    [InlineData(1001, 701)]
    public void CanvasFitsCenteredWithoutChangingAspectRatio(int width, int height)
    {
        var viewport = UiViewport.Create(width, height);
        Assert.True(viewport.Scale > 0);
        Assert.InRange(viewport.X, 0, width);
        Assert.InRange(viewport.Y, 0, height);
        Assert.True(viewport.X + viewport.Width <= width + 0.001f);
        Assert.True(viewport.Y + viewport.Height <= height + 0.001f);
        Assert.Equal(4f / 3, viewport.Width / viewport.Height, 4);
        Assert.Equal(width / 2f, viewport.X + viewport.Width / 2, 3);
        Assert.Equal(height / 2f, viewport.Y + viewport.Height / 2, 3);
        var center = viewport.ToCanvas(new(width / 2f, height / 2f));
        Assert.Equal(400, center.X, 3);
        Assert.Equal(300, center.Y, 3);
    }

    [Theory]
    [InlineData(640, 480)]
    [InlineData(1280, 720)]
    [InlineData(600, 900)]
    public void ScaledLeaderboardButtonUsesVisibleBounds(int width, int height)
    {
        var viewport = UiViewport.Create(width, height);
        var controls = LeaderboardControls.Create(800, 600, true, false);
        var button = controls.Refresh.Bounds;
        var physical = new Vector2(viewport.X + (button.X + button.Width / 2) * viewport.Scale,
            viewport.Y + (button.Y + button.Height / 2) * viewport.Scale);
        var pointer = viewport.ToCanvas(physical);
        Assert.Equal(LeaderboardAction.Refresh, controls.GetAction(pointer.X, pointer.Y, true));
    }

    [Theory]
    [InlineData(1280, 720, 0, 360)]
    [InlineData(600, 900, 300, 0)]
    [InlineData(800, 600, 800, 300)]
    [InlineData(800, 600, 400, 600)]
    public void BordersAndOutsidePointsCannotClickControls(int width, int height, int x, int y)
    {
        var pointer = UiViewport.Create(width, height).ToCanvas(new(x, y));
        Assert.True(float.IsNaN(pointer.X));
        Assert.False(LobbyPointerInput.Contains(new(0, 0, 800, 600), pointer.X, pointer.Y));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(800, 0)]
    [InlineData(-1, 600)]
    public void MinimizedOrInvalidWindowHasNoInput(int width, int height)
    {
        var viewport = UiViewport.Create(width, height);
        Assert.Equal(0, viewport.Scale);
        Assert.True(float.IsNaN(viewport.ToCanvas(Vector2.Zero).X));
    }

    [Fact]
    public void NativeSizePreservesCoordinatesAndRejectsNonFiniteInput()
    {
        var viewport = UiViewport.Create(800, 600);
        Assert.Equal(new Vector2(32, 356), viewport.ToCanvas(new(32, 356)));
        Assert.True(float.IsNaN(viewport.ToCanvas(new(float.NaN, 0)).X));
        Assert.True(float.IsNaN(viewport.ToCanvas(new(0, float.PositiveInfinity)).Y));
    }
}
