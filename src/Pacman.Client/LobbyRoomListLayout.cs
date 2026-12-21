using Pacman.Shared;

namespace Pacman.Client;

/// <summary>One layout shared by visible room rows and mouse hit testing.</summary>
public sealed record LobbyRoomListLayout(int FirstVisible, int VisibleCount, int ScreenWidth)
{
    public const int TitleY = 320;
    public const int FirstRowY = TitleY + UiStyle.HeadingSize + UiStyle.Gap;

    public static LobbyRoomListLayout Create(int roomCount, int selectedIndex, int screenWidth)
    {
        int count = Math.Min(Math.Max(0, roomCount), LobbyRoomListViewport.Capacity);
        int first = Math.Clamp(selectedIndex - count + 1, 0, Math.Max(0, roomCount - count));
        return new(first, count, screenWidth);
    }

    public MazeRectangle GetRowBounds(int row)
    {
        if (row < 0 || row >= VisibleCount) throw new ArgumentOutOfRangeException(nameof(row));
        return new(UiStyle.Margin + UiStyle.Gap, FirstRowY + row * UiStyle.CompactLineHeight,
            Math.Max(0, ScreenWidth - 2 * UiStyle.Margin - 2 * UiStyle.Gap), UiStyle.SmallSize);
    }

    public MazeRectangle ViewportBounds => new(UiStyle.Margin, FirstRowY,
        Math.Max(0, ScreenWidth - 2 * UiStyle.Margin),
        (LobbyRoomListViewport.Capacity - 1) * UiStyle.CompactLineHeight + UiStyle.SmallSize);

    public string RangeText(int roomCount) => VisibleCount == 0 ? "0 / 0"
        : $"{FirstVisible + 1}-{FirstVisible + VisibleCount} / {roomCount}";

    public string? HiddenSelectionHint(IReadOnlyList<RoomInfoDto> rooms, int selectedIndex)
    {
        if (selectedIndex < 0 || selectedIndex >= rooms.Count || VisibleCount == 0)
            return null;
        if (selectedIndex >= FirstVisible && selectedIndex < FirstVisible + VisibleCount)
            return null;

        string direction = selectedIndex < FirstVisible ? "above" : "below";
        string code = rooms[selectedIndex].RoomId.ToString("N")[..8];
        return $"Selected {code} ({direction})";
    }

    public MazeRectangle? ScrollThumb(int roomCount)
    {
        if (roomCount <= VisibleCount || VisibleCount == 0) return null;
        float height = Math.Max(12, ViewportBounds.Height * VisibleCount / roomCount);
        float y = FirstRowY + (ViewportBounds.Height - height) * FirstVisible / (roomCount - VisibleCount);
        return new(ScreenWidth - UiStyle.Margin - 4, y, 4, height);
    }

    public int HitTest(float x, float y)
    {
        for (int row = 0; row < VisibleCount; row++)
            if (LobbyPointerInput.Contains(GetRowBounds(row), x, y)) return FirstVisible + row;
        return -1;
    }
}
