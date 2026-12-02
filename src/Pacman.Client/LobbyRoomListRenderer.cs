using Pacman.Shared;
using Raylib_cs;

namespace Pacman.Client;

public static class LobbyRoomListRenderer
{
    public static void Draw(IReadOnlyList<RoomInfoDto> rooms, int selectedIndex, LobbyRoomListLayout layout)
    {
        UiText.Draw("Rooms (R to refresh):", UiStyle.Margin, LobbyRoomListLayout.TitleY,
            UiStyle.HeadingSize, UiPalette.Heading);
        UiText.Draw(layout.RangeText(rooms.Count), layout.ScreenWidth - 200, LobbyRoomListLayout.TitleY,
            UiStyle.SmallSize, UiPalette.SecondaryText, 180);
        if (rooms.Count == 0)
            UiText.Draw("No rooms. Create one or refresh.", UiStyle.Margin + UiStyle.Gap,
                LobbyRoomListLayout.FirstRowY, UiStyle.SmallSize, UiPalette.MutedText);

        for (int row = 0; row < layout.VisibleCount; row++)
        {
            int index = layout.FirstVisible + row;
            RoomInfoDto room = rooms[index];
            MazeRectangle bounds = layout.GetRowBounds(row);
            bool selected = index == selectedIndex;
            bool joinable = room.Status == "waiting" && room.ParticipantCount < room.Capacity;
            if (selected)
                Raylib.DrawRectangleRec(new(bounds.X, bounds.Y, bounds.Width, bounds.Height), UiPalette.ButtonBackground);
            string text = $"{(selected ? ">" : " ")} {room.RoomId.ToString("N")[..8]}  {room.Status}  {room.ParticipantCount}/{room.Capacity}";
            UiText.Draw(text, (int)bounds.X, (int)bounds.Y, UiStyle.SmallSize,
                selected ? UiPalette.Highlight : joinable ? UiPalette.SecondaryText : UiPalette.MutedText,
                (int)bounds.Width);
        }

        if (layout.ScrollThumb(rooms.Count) is MazeRectangle thumb)
        {
            Raylib.DrawRectangle((int)thumb.X, LobbyRoomListLayout.FirstRowY, 4,
                (int)layout.ViewportBounds.Height, UiPalette.Border);
            Raylib.DrawRectangleRec(new(thumb.X, thumb.Y, thumb.Width, thumb.Height), UiPalette.Highlight);
        }
    }
}
