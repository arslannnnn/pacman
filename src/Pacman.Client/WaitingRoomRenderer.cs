using Raylib_cs;

namespace Pacman.Client;

public static class WaitingRoomRenderer
{
    public static void Draw(WaitingRoomViewModel model, string playerName, int width, int height, bool chatOpen = false)
    {
        UiText.DrawCentered("ROOM " + model.RoomCode, 40, UiStyle.TitleSize, UiPalette.AccentHeading, width);
        UiText.DrawCentered(model.Title, 105, UiStyle.HeadingSize, UiPalette.Heading, width);

        int margin = 60;
        int gap = UiStyle.Margin;
        int cardWidth = Math.Max(0, (width - 2 * margin - gap) / 2);
        DrawSeat(margin, 185, cardWidth, "YOU ARE READY", playerName, UiPalette.PlayerOne);
        DrawSeat(margin + cardWidth + gap, 185, cardWidth, "OPEN SEAT", "Waiting for an opponent", UiPalette.SecondaryText);

        UiText.DrawCentered(model.Detail, 355, UiStyle.BodySize, UiPalette.SecondaryText, width);
        UiText.DrawCentered("Ask your teammate to select this room in the lobby.",
            395, UiStyle.SmallSize, UiPalette.SecondaryText, width);
        if (model.Error is not null)
            UiText.DrawCentered(model.Error, 445, UiStyle.SmallSize, UiPalette.Error, width);
        if (!chatOpen)
            UiText.DrawCentered("L: leave | F1: help | Esc: exit",
                height - UiStyle.Gap - UiStyle.CaptionSize, UiStyle.CaptionSize, UiPalette.MutedText, width);
    }

    private static void DrawSeat(int x, int y, int width, string title, string detail, Color color)
    {
        var bounds = new Rectangle(x, y, width, 125);
        Raylib.DrawRectangleRec(bounds, UiPalette.ButtonBackground);
        Raylib.DrawRectangleLinesEx(bounds, 1, UiPalette.Border);
        UiText.Draw(title, x + UiStyle.Gap, y + UiStyle.Margin, UiStyle.SmallSize, color, width - 2 * UiStyle.Gap);
        UiText.Draw(detail, x + UiStyle.Gap, y + 65, UiStyle.SmallSize, UiPalette.Text, width - 2 * UiStyle.Gap);
    }
}
