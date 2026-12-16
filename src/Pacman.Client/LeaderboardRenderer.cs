using System.Numerics;
using Raylib_cs;

namespace Pacman.Client;

public sealed class LeaderboardRenderer
{
    public void Draw(LeaderboardViewModel model, int screenWidth, int screenHeight,
        LeaderboardControls? controls = null, Vector2? pointer = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        UiText.DrawCentered("TOP SCORES", UiStyle.Margin, UiStyle.TitleSize, UiPalette.AccentHeading, screenWidth);
        UiText.DrawCentered("Best match scores | Top 10", 64, UiStyle.CaptionSize, UiPalette.SecondaryText, screenWidth);
        var layout = LeaderboardScreenLayout.Create(screenWidth, screenHeight);
        if (layout is null)
        {
            UiText.DrawCentered("Enlarge the window to view scores.", 110,
                UiStyle.SmallSize, UiPalette.SecondaryText, screenWidth);
            return;
        }

        controls ??= LeaderboardControls.Create(screenWidth, screenHeight, connected: true,
            requestPending: model.State == ClientLeaderboardState.Loading);
        var status = LeaderboardStatusViewModel.Create(model, canRetry: controls.Refresh.Enabled);
        if (status is not null)
            DrawStatus(status, model.State, layout, screenWidth);
        else
            DrawTable(model.Rows, layout, screenWidth);

        foreach (UiButton button in new[] { controls.Refresh, controls.Back })
            button.Draw(pointer is Vector2 position && LobbyPointerInput.Contains(button.Bounds, position.X, position.Y));

        UiText.DrawCentered("Click a button | Backspace: lobby | F1: help",
            layout.FooterY, UiStyle.SmallSize, UiPalette.MutedText, screenWidth);
    }

    private static void DrawTable(IReadOnlyList<LeaderboardRowViewModel> rows,
        LeaderboardScreenLayout layout, int width)
    {
        Fill(layout.Header, UiPalette.LeaderboardHeader);
        Cell("#", layout.Rank, layout.Header, UiPalette.SecondaryText);
        Cell("PLAYER", layout.Player, layout.Header, UiPalette.SecondaryText);
        Cell("SCORE", layout.Score, layout.Header, UiPalette.SecondaryText, rightAligned: true);
        Cell("RESULT", layout.Result, layout.Header, UiPalette.SecondaryText);
        Cell("DATE (UTC)", layout.Date, layout.Header, UiPalette.SecondaryText);

        int count = Math.Min(rows.Count, LeaderboardViewModelBuilder.MaximumVisibleEntries);
        for (int index = 0; index < count; index++)
        {
            var row = rows[index];
            var bounds = layout.Row(index);
            bool firstPlace = row.Rank == "1";
            Fill(bounds, firstPlace ? UiPalette.LeaderboardFirstPlace
                : index % 2 == 0 ? UiPalette.LeaderboardRow : UiPalette.LeaderboardAlternateRow);
            Color resultColor = row.Result switch
            {
                "WIN" => UiPalette.Win,
                "LOSS" => UiPalette.Loss,
                "DRAW" => UiPalette.Draw,
                _ => UiPalette.SecondaryText,
            };
            Cell(row.Rank, layout.Rank, bounds, firstPlace ? UiPalette.Highlight : UiPalette.SecondaryText);
            Cell(row.PlayerName, layout.Player, bounds, UiPalette.Text, UiStyle.SmallSize);
            Cell(row.Score, layout.Score, bounds, UiPalette.Text, rightAligned: true);
            Cell(row.Result, layout.Result, bounds, resultColor);
            Cell(row.FinishedAtUtc, layout.Date, bounds, UiPalette.SecondaryText);
        }
        UiText.DrawCentered($"Showing {count} of up to 10 scores", layout.SummaryY,
            UiStyle.CaptionSize, UiPalette.SecondaryText, width);
    }

    private static void DrawStatus(LeaderboardStatusViewModel status, ClientLeaderboardState state,
        LeaderboardScreenLayout layout, int width)
    {
        var bounds = new MazeRectangle(layout.Table.X, layout.Table.Y + 32, layout.Table.Width, 180);
        Fill(bounds, UiPalette.LeaderboardRow);
        Raylib.DrawRectangleLinesEx(new(bounds.X, bounds.Y, bounds.Width, bounds.Height), 1, UiPalette.Border);
        Color accent = state == ClientLeaderboardState.Error ? UiPalette.Error : UiPalette.Highlight;
        UiText.DrawCentered(status.Title, (int)bounds.Y + 30, UiStyle.HeadingSize, accent, width);
        UiText.DrawCentered(status.Detail, (int)bounds.Y + 78, UiStyle.SmallSize, UiPalette.Text, width);
        UiText.DrawCentered(status.Hint, (int)bounds.Y + 124, UiStyle.CaptionSize, UiPalette.SecondaryText, width);
    }

    private static void Fill(MazeRectangle bounds, Color color) =>
        Raylib.DrawRectangleRec(new(bounds.X, bounds.Y, bounds.Width, bounds.Height), color);

    private static void Cell(string text, MazeRectangle column, MazeRectangle row, Color color,
        int size = UiStyle.CaptionSize, bool rightAligned = false)
    {
        string fitted = UiTextLayout.Fit(text, (int)column.Width, value => Raylib.MeasureText(value, size));
        int x = (int)column.X;
        if (rightAligned) x += (int)column.Width - Raylib.MeasureText(fitted, size);
        UiText.Draw(fitted, x, (int)(row.Y + (row.Height - size) / 2), size, color, (int)column.Width);
    }
}
