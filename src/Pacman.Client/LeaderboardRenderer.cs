using Raylib_cs;

namespace Pacman.Client;

public sealed class LeaderboardRenderer
{
    public void Draw(LeaderboardViewModel model, int screenWidth, int screenHeight)
    {
        ArgumentNullException.ThrowIfNull(model);

        UiText.DrawCentered("TOP SCORES", UiStyle.Margin, UiStyle.TitleSize, UiPalette.AccentHeading, screenWidth);

        if (model.Message is not null)
        {
            Color messageColor = model.State == ClientLeaderboardState.Error
                ? UiPalette.Error
                : UiPalette.SecondaryText;
            UiText.DrawCentered(model.Message, 260, UiStyle.HeadingSize, messageColor, screenWidth);
        }
        else
        {
            DrawTable(model.Rows);
        }

        UiText.DrawCentered(
            "R: refresh   ESC/BACKSPACE: lobby   F1: help",
            screenHeight - UiStyle.Margin - UiStyle.SmallSize,
            UiStyle.SmallSize,
            UiPalette.MutedText,
            screenWidth);
    }

    private static void DrawTable(IReadOnlyList<LeaderboardRowViewModel> rows)
    {
        const int headerY = 95;
        const int firstRowY = headerY + UiStyle.SmallSize + UiStyle.Gap;
        const int rowHeight = UiStyle.SmallSize + UiStyle.Margin;

        UiText.Draw("#", UiStyle.Margin, headerY, UiStyle.SmallSize, UiPalette.MutedText);
        UiText.Draw("PLAYER", 70, headerY, UiStyle.SmallSize, UiPalette.MutedText);
        UiText.Draw("SCORE", 390, headerY, UiStyle.SmallSize, UiPalette.MutedText);
        UiText.Draw("RESULT", 500, headerY, UiStyle.SmallSize, UiPalette.MutedText);
        UiText.Draw("DATE (UTC)", 635, headerY, UiStyle.SmallSize, UiPalette.MutedText);

        for (int index = 0; index < rows.Count; index++)
        {
            LeaderboardRowViewModel row = rows[index];
            int y = firstRowY + (index * rowHeight);
            Color resultColor = row.Result switch
            {
                "WIN" => UiPalette.Win,
                "LOSS" => UiPalette.Loss,
                "DRAW" => UiPalette.Draw,
                _ => UiPalette.SecondaryText,
            };

            UiText.Draw(row.Rank, UiStyle.Margin, y, UiStyle.SmallSize, UiPalette.Text);
            UiText.Draw(row.PlayerName, 70, y, UiStyle.SmallSize, UiPalette.Text, 390 - 70 - UiStyle.Gap);
            UiText.Draw(row.Score, 390, y, UiStyle.SmallSize, UiPalette.Text, 500 - 390 - UiStyle.Gap);
            UiText.Draw(row.Result, 500, y, UiStyle.SmallSize, resultColor);
            UiText.Draw(row.FinishedAtUtc, 635, y, UiStyle.CaptionSize, UiPalette.SecondaryText);
        }
    }
}
