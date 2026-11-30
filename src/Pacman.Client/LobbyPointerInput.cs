namespace Pacman.Client;

public enum LobbyPointerAction { None, Create, Refresh, Scores, Join, Leave }

public static class LobbyPointerInput
{
    public static bool Contains(MazeRectangle bounds, float x, float y) =>
        float.IsFinite(bounds.X) && float.IsFinite(bounds.Y)
        && float.IsFinite(bounds.Width) && float.IsFinite(bounds.Height)
        && bounds.Width > 0 && bounds.Height > 0
        && x >= bounds.X && x < bounds.X + bounds.Width
        && y >= bounds.Y && y < bounds.Y + bounds.Height;

    public static LobbyPointerAction GetAction(IReadOnlyList<UiButton> buttons,
        float x, float y, bool leftPressed)
    {
        if (!leftPressed) return LobbyPointerAction.None;
        for (int index = 0; index < Math.Min(buttons.Count, 5); index++)
        {
            if (buttons[index].Enabled && Contains(buttons[index].Bounds, x, y))
                return (LobbyPointerAction)(index + 1);
        }
        return LobbyPointerAction.None;
    }
}
