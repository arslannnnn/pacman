using System.Numerics;
using Pacman.Client;

namespace Pacman.Tests;

public sealed class ScaledRoomListRegressionTests
{
    [Theory]
    [InlineData(640, 480)]
    [InlineData(1280, 720)]
    [InlineData(800, 900)]
    [InlineData(1001, 701)]
    public void ScrolledVisibleRowsMapToOriginalIndicesAfterWindowScaling(int width, int height)
    {
        var transform = UiViewport.Create(width, height);
        foreach (int count in new[] { 0, 1, 7, 8, 50 })
        {
            var scroll = new LobbyRoomListViewport();
            scroll.Synchronize(count, count == 0 ? -1 : 0);
            foreach (float wheel in new[] { 0f, -2f, -100f, 1f, 100f })
            {
                scroll.Scroll(count, wheel);
                var layout = scroll.GetLayout(count, UiViewport.DesignWidth);
                Assert.Equal(Math.Min(count, LobbyRoomListViewport.Capacity), layout.VisibleCount);
                for (int row = 0; row < layout.VisibleCount; row++)
                {
                    var bounds = layout.GetRowBounds(row);
                    var center = Map(transform, bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
                    Assert.Equal(layout.FirstVisible + row, layout.HitTest(center.X, center.Y));
                    // The gap between visible rows must never select either adjacent room.
                    var gap = Map(transform, bounds.X + 1, bounds.Y + bounds.Height + 2);
                    Assert.Equal(-1, layout.HitTest(gap.X, gap.Y));
                }
                var thumb = layout.ScrollThumb(count);
                if (count > LobbyRoomListViewport.Capacity)
                {
                    Assert.NotNull(thumb);
                    Assert.True(thumb.Value.Y >= layout.ViewportBounds.Y);
                    Assert.True(thumb.Value.Y + thumb.Value.Height <=
                        layout.ViewportBounds.Y + layout.ViewportBounds.Height + 0.001f);
                }
                else Assert.Null(thumb);
            }
        }
    }

    [Theory]
    [InlineData(640, 480)]
    [InlineData(1280, 720)]
    [InlineData(800, 900)]
    public void RefreshShrinkAndSelectionRevealKeepHitTestingOnVisibleRooms(int width, int height)
    {
        var transform = UiViewport.Create(width, height);
        var scroll = new LobbyRoomListViewport();
        scroll.Synchronize(50, 0);
        scroll.Scroll(50, -100);
        scroll.Synchronize(3, 0);
        var layout = scroll.GetLayout(3, 800);
        Assert.Equal(0, layout.FirstVisible);
        var removedRow = Map(transform, 100, LobbyRoomListLayout.FirstRowY + 4 * UiStyle.CompactLineHeight + 1);
        Assert.Equal(-1, layout.HitTest(removedRow.X, removedRow.Y));

        scroll.Synchronize(50, 49);
        layout = scroll.GetLayout(50, 800);
        var last = layout.GetRowBounds(layout.VisibleCount - 1);
        var pointer = Map(transform, last.X + 5, last.Y + 5);
        Assert.Equal(49, layout.HitTest(pointer.X, pointer.Y));
    }

    private static Vector2 Map(UiViewport transform, float x, float y) =>
        transform.ToCanvas(new(transform.X + x * transform.Scale, transform.Y + y * transform.Scale));
}
