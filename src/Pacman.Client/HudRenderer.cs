using System.Globalization;
using Raylib_cs;

namespace Pacman.Client;

public static class HudRenderer
{
    public static void Draw(HudViewModel hud, int screenWidth)
    {
        HudLayout layout = HudLayout.Create(screenWidth);
        DrawPlayer(hud.PlayerOne, "P1", layout.PlayerOne);
        DrawPlayer(hud.PlayerTwo, "P2", layout.PlayerTwo);
        MazeRectangle timer = layout.Timer;
        if (timer.Width > 2 * UiStyle.SmallGap)
        {
            DrawPanel(timer, hud.IsTimeLow ? UiPalette.HudUrgentBackground : UiPalette.HudPanelBackground);
            Color timeColor = hud.IsTimeLow ? UiPalette.Error : UiPalette.Text;
            int x = (int)timer.X + UiStyle.SmallGap;
            int width = (int)timer.Width - 2 * UiStyle.SmallGap;
            DrawFitted(hud.IsTimeLow ? "TIME LOW" : hud.Status.ToUpperInvariant(), x, 12, width,
                UiStyle.CaptionSize, timeColor, 0.5f);
            DrawFitted(hud.RemainingTime, x, 32, width, UiStyle.HeadingSize, timeColor, 0.5f);
        }
    }

    private static void DrawPlayer(HudPlayerViewModel player, string slot, MazeRectangle bounds)
    {
        if (bounds.Width <= 2 * UiStyle.SmallGap) return;
        DrawPanel(bounds, player.IsLocalPlayer ? UiPalette.LocalPlayerPanelBackground : UiPalette.HudPanelBackground,
            player.IsLocalPlayer);
        Color color = UiPalette.FromEntityColor(player.Color);
        Raylib.DrawRectangleRec(new(bounds.X, bounds.Y, 3, bounds.Height), color);
        int x = (int)bounds.X + UiStyle.SmallGap;
        int width = (int)bounds.Width - 2 * UiStyle.SmallGap;
        int titleWidth = (int)(width * 0.4f);
        DrawFitted(slot + (player.IsLocalPlayer ? " (YOU)" : ""), x, 12, titleWidth,
            UiStyle.CaptionSize, color);
        string lives = player.Lives?.ToString(CultureInfo.InvariantCulture) ?? "--";
        DrawFitted("LIVES " + lives, x + titleWidth, 12, width - titleWidth,
            UiStyle.CaptionSize, UiPalette.SecondaryText, 1);
        string score = player.Score?.ToString(CultureInfo.InvariantCulture) ?? "--";
        DrawFitted("SCORE " + score, x, 34, width, UiStyle.BodySize, UiPalette.Text);
    }

    private static void DrawPanel(MazeRectangle bounds, Color background, bool isLocal = false)
    {
        var rectangle = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        Raylib.DrawRectangleRec(rectangle, background);
        Raylib.DrawRectangleLinesEx(rectangle, isLocal ? 2 : 1,
            isLocal ? UiPalette.LocalPlayerMarker : UiPalette.Border);
    }

    private static void DrawFitted(string text, int x, int y, int width, int size, Color color, float alignment = 0)
    {
        string fitted = UiTextLayout.Fit(text, width, value => Raylib.MeasureText(value, size));
        int offset = (int)((width - Raylib.MeasureText(fitted, size)) * alignment);
        UiText.Draw(fitted, x + offset, y, size, color, width);
    }
}
