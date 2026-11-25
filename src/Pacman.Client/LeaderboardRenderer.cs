using Raylib_cs;

namespace Pacman.Client;

public sealed class LeaderboardRenderer
{
    public void Draw(LeaderboardViewModel model, int screenWidth, int screenHeight)
    {
        ArgumentNullException.ThrowIfNull(model);

        DrawCenteredText("TOP SCORES", 35, 36, UiPalette.AccentHeading, screenWidth);

        if (model.Message is not null)
        {
            Color messageColor = model.State == ClientLeaderboardState.Error
                ? UiPalette.Error
                : UiPalette.SecondaryText;
            DrawCenteredText(model.Message, 260, 24, messageColor, screenWidth);
        }
        else
        {
            DrawTable(model.Rows);
        }

        DrawCenteredText(
            "R: refresh   ESC/BACKSPACE: lobby",
            screenHeight - 45,
            18,
            UiPalette.MutedText,
            screenWidth);
    }

    private static void DrawTable(IReadOnlyList<LeaderboardRowViewModel> rows)
    {
        const int headerY = 95;
        const int firstRowY = 128;
        const int rowHeight = 38;

        Raylib.DrawText("#", 25, headerY, 18, UiPalette.MutedText);
        Raylib.DrawText("PLAYER", 70, headerY, 18, UiPalette.MutedText);
        Raylib.DrawText("SCORE", 390, headerY, 18, UiPalette.MutedText);
        Raylib.DrawText("RESULT", 500, headerY, 18, UiPalette.MutedText);
        Raylib.DrawText("DATE (UTC)", 635, headerY, 18, UiPalette.MutedText);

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

            Raylib.DrawText(row.Rank, 25, y, 18, UiPalette.Text);
            Raylib.DrawText(row.PlayerName, 70, y, 18, UiPalette.Text);
            Raylib.DrawText(row.Score, 390, y, 18, UiPalette.Text);
            Raylib.DrawText(row.Result, 500, y, 18, resultColor);
            Raylib.DrawText(row.FinishedAtUtc, 635, y, 16, UiPalette.SecondaryText);
        }
    }

    private static void DrawCenteredText(
        string text,
        int y,
        int fontSize,
        Color color,
        int screenWidth)
    {
        int x = (screenWidth - Raylib.MeasureText(text, fontSize)) / 2;
        Raylib.DrawText(text, x, y, fontSize, color);
    }
}
