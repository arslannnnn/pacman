using Pacman.Client;

namespace Pacman.Tests;

public sealed class LeaderboardScreenLayoutTests
{
    [Theory]
    [InlineData(640, 480)]
    [InlineData(800, 600)]
    [InlineData(1280, 720)]
    public void TenRowsAndColumnsFitWithoutOverlappingFooter(int width, int height)
    {
        var layout = Assert.IsType<LeaderboardScreenLayout>(LeaderboardScreenLayout.Create(width, height));
        var columns = new[] { layout.Rank, layout.Player, layout.Score, layout.Result, layout.Date };
        for (int i = 0; i < columns.Length; i++)
        {
            Assert.True(columns[i].Width > 0);
            Assert.True(columns[i].X >= layout.Table.X + UiStyle.Gap);
            Assert.True(columns[i].X + columns[i].Width <= layout.Table.X + layout.Table.Width - UiStyle.Gap);
            if (i > 0) Assert.True(columns[i - 1].X + columns[i - 1].Width < columns[i].X);
        }
        for (int i = 0; i < 10; i++)
        {
            var row = layout.Row(i);
            Assert.True(row.Height >= UiStyle.SmallSize + UiStyle.SmallGap);
            Assert.True(row.Y >= layout.Header.Y + layout.Header.Height);
            Assert.True(row.Y + row.Height <= layout.Table.Y + layout.Table.Height);
            if (i > 0) Assert.Equal(layout.Row(i - 1).Y + layout.Row(i - 1).Height, row.Y);
        }
        Assert.True(layout.Table.X + layout.Table.Width <= width);
        Assert.True(layout.Table.Y + layout.Table.Height < layout.SummaryY);
        Assert.True(layout.SummaryY + UiStyle.CaptionSize < layout.FooterY);
        Assert.True(layout.FooterY + UiStyle.SmallSize <= height);
    }

    [Theory]
    [InlineData(639, 600)]
    [InlineData(800, 479)]
    [InlineData(0, 0)]
    public void UnsupportedSizesDoNotProduceOverlappingTables(int width, int height) =>
        Assert.Null(LeaderboardScreenLayout.Create(width, height));

    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public void RowOutsideTopTenIsRejected(int index) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => LeaderboardScreenLayout.Create(800, 600)!.Row(index));
}
