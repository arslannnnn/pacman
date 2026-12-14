using System.Globalization;
using Raylib_cs;

namespace Pacman.Client;

public static class MatchResultScreenRenderer
{
    public static bool TryDraw(MatchResultViewModel result, int width, int height)
    {
        MatchResultScreenLayout? layout = MatchResultScreenLayout.Create(result.LocalOutcome, width, height);
        if (layout is null) return false;

        var presentation = MatchResultPresentation.Create(result);
        Panel(layout.Banner, presentation.Background, presentation.Accent, 2);
        Centered(result.OutcomeText.ToUpperInvariant(), layout.Banner, 20, UiStyle.TitleSize, presentation.Accent);
        Centered(result.WinnerText, layout.Banner, 66, UiStyle.HeadingSize, UiPalette.Text);
        Centered(presentation.Caption, layout.Banner,
            102, UiStyle.CaptionSize, result.IsTechnicalVictory ? UiPalette.Error : UiPalette.SecondaryText);

        DrawPlayer(result.PlayerOne, layout.PlayerOne, result.LocalOutcome);
        DrawPlayer(result.PlayerTwo, layout.PlayerTwo, result.LocalOutcome);
        Panel(layout.Reason, UiPalette.ButtonBackground, UiPalette.Border);
        Centered(result.ReasonText, layout.Reason, 18, UiStyle.BodySize, UiPalette.SecondaryText);
        UiText.DrawCentered("ENTER: return to lobby", layout.ReturnHintY, UiStyle.BodySize, UiPalette.Highlight, width);
        UiText.DrawCentered("Esc: exit | F1: help", layout.FooterY, UiStyle.CaptionSize, UiPalette.MutedText, width);
        return true;
    }

    private static void DrawPlayer(MatchResultPlayerViewModel player, MazeRectangle bounds, LocalMatchOutcome outcome)
    {
        Panel(bounds, player.IsWinner ? UiPalette.VictoryPanelBackground : UiPalette.ButtonBackground,
            player.IsWinner ? UiPalette.Win : UiPalette.Border, player.IsWinner ? 2 : 1);
        Centered(player.Slot + (player.IsLocalPlayer ? " (YOU)" : ""), bounds, 16,
            UiStyle.BodySize, UiPalette.FromEntityColor(player.Color));
        Centered("FINAL SCORE", bounds, 46, UiStyle.CaptionSize, UiPalette.SecondaryText);
        Centered(player.Score?.ToString(CultureInfo.InvariantCulture) ?? "--", bounds, 68,
            UiStyle.TitleSize, UiPalette.Text);
        if (outcome == LocalMatchOutcome.Draw)
            Centered("DRAW", bounds, (int)bounds.Height - 24, UiStyle.CaptionSize, UiPalette.Draw);
        else if (player.IsWinner)
            Centered("WINNER", bounds, (int)bounds.Height - 24, UiStyle.CaptionSize, UiPalette.Win);
        else if (player.IsLocalPlayer && outcome == LocalMatchOutcome.Lose)
            Centered("DEFEAT", bounds, (int)bounds.Height - 24, UiStyle.CaptionSize, UiPalette.Loss);
    }

    private static void Panel(MazeRectangle bounds, Color background, Color border, float thickness = 1)
    {
        var rectangle = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        Raylib.DrawRectangleRec(rectangle, background);
        Raylib.DrawRectangleLinesEx(rectangle, thickness, border);
    }

    private static void Centered(string text, MazeRectangle bounds, int offsetY, int size, Color color)
    {
        string fitted = UiTextLayout.Fit(text, (int)bounds.Width - 2 * UiStyle.Gap,
            value => Raylib.MeasureText(value, size));
        int x = (int)(bounds.X + (bounds.Width - Raylib.MeasureText(fitted, size)) / 2);
        UiText.Draw(fitted, x, (int)bounds.Y + offsetY, size, color, (int)bounds.Width - 2 * UiStyle.Gap);
    }
}
