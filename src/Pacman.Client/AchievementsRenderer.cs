using System.Numerics;
using Pacman.Shared;
using Raylib_cs;

namespace Pacman.Client;

public static class AchievementsRenderer
{
    public static UiButton LobbyButton(bool enabled) =>
        new("G Achievements", new(466, UiStyle.Margin, 210, UiButton.Height), enabled);

    public static void Draw(AchievementsViewModel model, string name, LeaderboardControls controls, Vector2 pointer)
    {
        const int width = UiViewport.DesignWidth;
        UiText.DrawCentered("ACHIEVEMENTS", UiStyle.Margin, UiStyle.TitleSize, UiPalette.AccentHeading, width);
        UiText.DrawCentered($"Player: {name}", 62, UiStyle.SmallSize, UiPalette.SecondaryText, width);
        if (model.State == ClientAchievementsState.Ready)
        {
            for (int i = 0; i < model.Entries.Count; i++)
                DrawEntry(model.Entries[i], 94 + i * 84);
        }
        else
        {
            UiText.DrawCentered(model.Error ?? "Loading achievements...", 280, UiStyle.BodySize,
                model.Error is null ? UiPalette.SecondaryText : UiPalette.Error, width);
        }

        controls.Refresh.Draw(LobbyPointerInput.Contains(controls.Refresh.Bounds, pointer.X, pointer.Y));
        controls.Back.Draw(LobbyPointerInput.Contains(controls.Back.Bounds, pointer.X, pointer.Y));
        UiText.DrawCentered("Backspace: lobby | F1: help", UiViewport.DesignHeight - UiStyle.Gap - UiStyle.SmallSize,
            UiStyle.SmallSize, UiPalette.MutedText, width);
    }

    private static void DrawEntry(AchievementEntryDto entry, int y)
    {
        const int left = UiStyle.Margin + UiStyle.Gap;
        const int barX = 546;
        const int barWidth = UiViewport.DesignWidth - left - barX;
        Color accent = entry.Unlocked ? UiPalette.Highlight : UiPalette.SecondaryText;
        Raylib.DrawRectangle(UiStyle.Margin, y, UiViewport.DesignWidth - 2 * UiStyle.Margin, 76,
            entry.Unlocked ? UiPalette.LeaderboardFirstPlace : UiPalette.LeaderboardRow);
        UiText.Draw(entry.Title, left, y + 12, UiStyle.BodySize, accent, barX - left - UiStyle.Gap);
        UiText.Draw(entry.Description, left, y + 43, UiStyle.SmallSize, UiPalette.SecondaryText, barX - left - UiStyle.Gap);
        UiText.Draw(entry.Unlocked ? "Unlocked" : "Locked", barX, y + 12, UiStyle.SmallSize, accent, 100);
        string progress = $"{entry.Current}/{entry.Target}";
        int x = Math.Max(barX + 104, barX + barWidth - Raylib.MeasureText(progress, UiStyle.SmallSize));
        UiText.Draw(progress, x, y + 12, UiStyle.SmallSize, UiPalette.Text, barX + barWidth - x);
        Raylib.DrawRectangle(barX, y + 47, barWidth, 9, UiPalette.Border);
        int filled = (int)Math.Round(barWidth * Math.Min(1d, entry.Current / (double)entry.Target));
        if (filled > 0)
            Raylib.DrawRectangle(barX, y + 47, filled, 9, entry.Unlocked ? accent : UiPalette.PlayerTwo);
    }
}
