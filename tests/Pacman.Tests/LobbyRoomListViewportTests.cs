using Pacman.Client;

namespace Pacman.Tests;

public sealed class LobbyRoomListViewportTests
{
    [Theory]
    [InlineData(0, -10, 0)]
    [InlineData(5, -10, 0)]
    [InlineData(20, -1, 3)]
    [InlineData(20, -100, 13)]
    [InlineData(20, 100, 0)]
    [InlineData(20, float.NaN, 0)]
    [InlineData(20, float.PositiveInfinity, 0)]
    public void ScrollingIsBounded(int count, float wheel, int expected)
    {
        var viewport = new LobbyRoomListViewport();
        viewport.Synchronize(count, 0);
        viewport.Scroll(count, wheel);
        Assert.Equal(expected, viewport.FirstVisible);
    }

    [Fact]
    public void ScrollSurvivesFramesAndClicksUseVisibleRows()
    {
        var viewport = new LobbyRoomListViewport();
        viewport.Synchronize(20, 0);
        viewport.Scroll(20, -2);
        viewport.Synchronize(20, 0);
        var layout = viewport.GetLayout(20, 800);
        var row = layout.GetRowBounds(2);
        Assert.Equal(8, layout.HitTest(row.X + 1, row.Y + 1));
        viewport.Synchronize(20, 8);
        Assert.Equal(6, viewport.FirstVisible);
        Assert.Equal("7-13 / 20", viewport.GetLayout(20, 800).RangeText(20));
    }

    [Fact]
    public void KeyboardCanRevealSameSelectionAfterMouseScrolling()
    {
        var viewport = new LobbyRoomListViewport();
        viewport.Synchronize(20, 0);
        viewport.Scroll(20, -3);
        viewport.Reveal(20, 0);
        Assert.Equal(0, viewport.FirstVisible);
        viewport.Reveal(20, 19);
        Assert.Equal(13, viewport.FirstVisible);
    }

    [Fact]
    public void RefreshClampsAndEmptyListResetsViewport()
    {
        var viewport = new LobbyRoomListViewport();
        viewport.Synchronize(20, 0);
        viewport.Scroll(20, -100);
        viewport.Synchronize(9, 0);
        Assert.Equal(2, viewport.FirstVisible);
        viewport.Synchronize(0, -1);
        Assert.Equal(0, viewport.FirstVisible);
        Assert.Equal("0 / 0", viewport.GetLayout(0, 800).RangeText(0));
    }

    [Fact]
    public void FractionalWheelMovementsAccumulate()
    {
        var viewport = new LobbyRoomListViewport();
        viewport.Scroll(20, -0.2f);
        Assert.Equal(0, viewport.FirstVisible);
        viewport.Scroll(20, -0.2f);
        Assert.Equal(1, viewport.FirstVisible);
    }

    [Fact]
    public void ScrollThumbReachesBothEndsAndDisappearsForShortList()
    {
        var viewport = new LobbyRoomListViewport();
        var layout = viewport.GetLayout(20, 800);
        var top = Assert.IsType<MazeRectangle>(layout.ScrollThumb(20));
        Assert.Equal(LobbyRoomListLayout.FirstRowY, top.Y);
        viewport.Scroll(20, -100);
        layout = viewport.GetLayout(20, 800);
        var bottom = Assert.IsType<MazeRectangle>(layout.ScrollThumb(20));
        Assert.Equal(layout.ViewportBounds.Y + layout.ViewportBounds.Height, bottom.Y + bottom.Height);
        Assert.Null(viewport.GetLayout(5, 800).ScrollThumb(5));
    }
}
