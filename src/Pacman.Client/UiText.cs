using Raylib_cs;

namespace Pacman.Client;

/// <summary>All UI text uses Raylib's built-in font, with shared fitting rules.</summary>
public static class UiText
{
    internal static int? CanvasWidth { get; set; }
    public static void Draw(string text, int x, int y, int size, Color color, int? maxWidth = null)
    {
        string fitted = Fit(text, size, maxWidth ?? (CanvasWidth ?? Raylib.GetScreenWidth()) - x - UiStyle.Margin);
        Raylib.DrawText(fitted, x, y, size, color);
    }

    public static void DrawCentered(string text, int y, int size, Color color, int screenWidth)
    {
        string fitted = Fit(text, size, screenWidth - 2 * UiStyle.Margin);
        int x = UiTextLayout.CenterX(screenWidth, Raylib.MeasureText(fitted, size));
        Raylib.DrawText(fitted, x, y, size, color);
    }

    private static string Fit(string text, int size, int availableWidth) =>
        UiTextLayout.Fit(text, availableWidth, value => Raylib.MeasureText(value, size));
}
