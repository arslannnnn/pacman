namespace Pacman.Client;

public enum LeaderboardAction { None, Refresh, Back }

/// <summary>Shared button presentation and keyboard/pointer routing for Top-Scores.</summary>
public sealed record LeaderboardControls(UiButton Refresh, UiButton Back)
{
    public static LeaderboardControls Create(int width, int height, bool connected,
        bool requestPending, bool actionPending = false)
    {
        int y = height - 76;
        return new(
            new(requestPending ? "Loading..." : "R Refresh",
                UiButtonLayout.GetRowBounds(width, y, 0, 2), connected && !requestPending && !actionPending),
            new("Esc Back to lobby", UiButtonLayout.GetRowBounds(width, y, 1, 2)));
    }

    public LeaderboardAction GetAction(float x, float y, bool leftPressed,
        bool refreshPressed = false, bool backPressed = false, bool inputBlocked = false)
    {
        if (inputBlocked) return LeaderboardAction.None;
        // Returning to the lobby wins over a simultaneous refresh, just like Escape did.
        if (backPressed || leftPressed && LobbyPointerInput.Contains(Back.Bounds, x, y))
            return LeaderboardAction.Back;
        if (Refresh.Enabled && (refreshPressed || leftPressed && LobbyPointerInput.Contains(Refresh.Bounds, x, y)))
            return LeaderboardAction.Refresh;
        return LeaderboardAction.None;
    }
}
