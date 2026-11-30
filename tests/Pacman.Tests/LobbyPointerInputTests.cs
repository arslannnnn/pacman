using Pacman.Client;

namespace Pacman.Tests;

public sealed class LobbyPointerInputTests
{
    [Theory]
    [InlineData(0, LobbyPointerAction.Create)]
    [InlineData(1, LobbyPointerAction.Refresh)]
    [InlineData(2, LobbyPointerAction.Scores)]
    [InlineData(3, LobbyPointerAction.Join)]
    [InlineData(4, LobbyPointerAction.Leave)]
    public void ClickRoutesEachButtonExactlyOnce(int index, LobbyPointerAction expected)
    {
        var buttons = LobbyButtonBar.Create(800, 600, true, true, true, true, true);
        var bounds = buttons[index].Bounds;
        Assert.Equal(expected, LobbyPointerInput.GetAction(buttons, bounds.X + 1, bounds.Y + 1, true));
        Assert.Equal(LobbyPointerAction.None, LobbyPointerInput.GetAction(buttons, bounds.X + 1, bounds.Y + 1, false));
        buttons[index] = buttons[index] with { Enabled = false };
        Assert.Equal(LobbyPointerAction.None, LobbyPointerInput.GetAction(buttons, bounds.X + 1, bounds.Y + 1, true));
    }

    [Theory]
    [InlineData(20, 40, true)]
    [InlineData(119, 71, true)]
    [InlineData(120, 40, false)]
    [InlineData(20, 72, false)]
    [InlineData(19, 40, false)]
    [InlineData(float.NaN, 40, false)]
    public void HitTestUsesExclusiveRightAndBottomEdges(float x, float y, bool expected)
    {
        Assert.Equal(expected, LobbyPointerInput.Contains(new(20, 40, 100, 32), x, y));
    }

    [Fact]
    public void GapsAndOtherScreensDoNotActivateActions()
    {
        var buttons = LobbyButtonBar.Create(800, 600, true, true, true, true, true);
        var first = buttons[0].Bounds;
        Assert.Equal(LobbyPointerAction.None, LobbyPointerInput.GetAction(buttons, first.X + first.Width + 1, first.Y, true));
        Assert.Equal(LobbyPointerAction.None, LobbyPointerInput.GetAction([], first.X, first.Y, true));
    }
}
