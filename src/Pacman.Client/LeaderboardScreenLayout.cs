namespace Pacman.Client;

public sealed record LeaderboardScreenLayout(
    MazeRectangle Table, MazeRectangle Header, int RowHeight,
    MazeRectangle Rank, MazeRectangle Player, MazeRectangle Score,
    MazeRectangle Result, MazeRectangle Date, int SummaryY, int FooterY)
{
    public static LeaderboardScreenLayout? Create(int width, int height)
    {
        if (width < 640 || height < 480) return null;

        const int headerY = 96;
        const int headerHeight = 32;
        int rowHeight = Math.Min(36, (height - 240) / LeaderboardViewModelBuilder.MaximumVisibleEntries);
        int tableWidth = width - 2 * UiStyle.Margin;
        int x = UiStyle.Margin + UiStyle.Gap;
        const int rankWidth = 40, scoreWidth = 130, resultWidth = 80, dateWidth = 132;
        int playerWidth = tableWidth - 2 * UiStyle.Gap - 4 * UiStyle.Gap
            - rankWidth - scoreWidth - resultWidth - dateWidth;
        MazeRectangle Column(int columnWidth)
        {
            var column = new MazeRectangle(x, headerY, columnWidth, headerHeight);
            x += columnWidth + UiStyle.Gap;
            return column;
        }
        var rank = Column(rankWidth);
        var player = Column(playerWidth);
        var score = Column(scoreWidth);
        var result = Column(resultWidth);
        var date = Column(dateWidth);
        var table = new MazeRectangle(UiStyle.Margin, headerY, tableWidth,
            headerHeight + rowHeight * LeaderboardViewModelBuilder.MaximumVisibleEntries);
        return new(table, new(table.X, headerY, tableWidth, headerHeight), rowHeight,
            rank, player, score, result, date, (int)(table.Y + table.Height) + UiStyle.Gap,
            height - UiStyle.Margin - UiStyle.SmallSize);
    }

    public MazeRectangle Row(int index)
    {
        if (index < 0 || index >= LeaderboardViewModelBuilder.MaximumVisibleEntries)
            throw new ArgumentOutOfRangeException(nameof(index));
        return new(Table.X, Header.Y + Header.Height + index * RowHeight, Table.Width, RowHeight);
    }
}
