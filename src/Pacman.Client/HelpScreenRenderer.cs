using System.Numerics;
using Raylib_cs;

namespace Pacman.Client;

public static class HelpScreenRenderer
{
    private static readonly (string Keys, string Action)[] LobbyControls =
    [
        ("C", "Create a room"),
        ("R", "Refresh room list"),
        ("Up / Down", "Select a room"),
        ("Enter", "Join selected room"),
        ("Mouse", "Select / use buttons"),
        ("Wheel", "Scroll room list"),
        ("T", "Open Top-Scores"),
        ("G", "Open Achievements"),
        ("Y", "Lobby / room chat"),
    ];
    private static readonly (string Keys, string Action)[] OtherControls =
    [
        ("WASD / arrows", "Move during a match"),
        ("L", "Leave room / match"),
        ("Enter", "Result: return to lobby"),
        ("T / G screens", "Scores / Achievements"),
        ("R", "Refresh current list"),
        ("Esc/Backspace", "Return to lobby"),
        ("F1 / Esc", "Close this help"),
        ("Esc", "Other screens: exit"),
    ];

    public static UiButton CreateBackButton(int width, int height)
    {
        int buttonWidth = Math.Min(240, Math.Max(0, width - 2 * UiStyle.Margin));
        return new("Back (F1 / Esc)", new((Math.Max(0, width) - buttonWidth) / 2f,
            Math.Max(0, height - 80), buttonWidth, Math.Min(UiButton.Height, Math.Max(0, height))));
    }

    public static void Draw(int width, int height, Vector2 pointer)
    {
        UiText.DrawCentered("CONTROLS & HELP", UiStyle.Margin, UiStyle.TitleSize, UiPalette.AccentHeading, width);
        UiText.DrawCentered("F1: open or close help", 70, UiStyle.BodySize, UiPalette.SecondaryText, width);
        UiText.DrawCentered("Online matches keep running while help is open.", 106, UiStyle.SmallSize, UiPalette.Error, width);
        int panelWidth = Math.Max(0, (width - 2 * UiStyle.Margin - UiStyle.Gap) / 2);
        DrawPanel("LOBBY", UiStyle.Margin, panelWidth, LobbyControls);
        DrawPanel("MATCH & NAVIGATION", UiStyle.Margin + panelWidth + UiStyle.Gap, panelWidth, OtherControls);
        UiButton back = CreateBackButton(width, height);
        back.Draw(LobbyPointerInput.Contains(back.Bounds, pointer.X, pointer.Y));
        UiText.DrawCentered("Chat: Enter send | Backspace delete | Esc close", height - UiStyle.Gap - UiStyle.CaptionSize,
            UiStyle.CaptionSize, UiPalette.MutedText, width);
    }

    private static void DrawPanel(string heading, int x, int width, IReadOnlyList<(string Keys, string Action)> controls)
    {
        var bounds = new Rectangle(x, 148, width, 332);
        Raylib.DrawRectangleRec(bounds, UiPalette.ButtonBackground);
        Raylib.DrawRectangleLinesEx(bounds, 1, UiPalette.Border);
        UiText.Draw(heading, x + UiStyle.Gap, 164, UiStyle.SmallSize, UiPalette.Heading, width - 2 * UiStyle.Gap);
        for (int i = 0; i < controls.Count; i++)
        {
            int y = 202 + i * 32;
            int keyWidth = Math.Min(132, Math.Max(0, width / 2));
            UiText.Draw(controls[i].Keys, x + UiStyle.Gap, y, UiStyle.CaptionSize, UiPalette.Highlight, keyWidth - UiStyle.SmallGap);
            UiText.Draw(controls[i].Action, x + UiStyle.Gap + keyWidth, y, UiStyle.CaptionSize,
                UiPalette.Text, width - keyWidth - 2 * UiStyle.Gap);
        }
    }
}
