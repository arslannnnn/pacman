using Raylib_cs;

namespace Pacman.Client;

public sealed record UiButton(
    string Label,
    MazeRectangle Bounds,
    bool Enabled = true,
    bool Highlighted = false)
{
    public const int Height = 32;

    public void Draw(bool hovered = false)
    {
        UiButtonRenderData? data = UiButtonLayout.Prepare(
            Label, Bounds, text => Raylib.MeasureText(text, UiStyle.SmallSize));
        if (data is null)
        {
            return;
        }

        bool highlighted = Enabled && (Highlighted || hovered);
        Color background = highlighted ? UiPalette.ButtonHighlightedBackground : UiPalette.ButtonBackground;
        Color border = highlighted ? UiPalette.Highlight : UiPalette.Border;
        Color foreground = !Enabled ? UiPalette.MutedText : highlighted ? UiPalette.Highlight : UiPalette.Text;
        var rectangle = new Rectangle(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height);
        Raylib.DrawRectangleRec(rectangle, background);
        Raylib.DrawRectangleLinesEx(rectangle, 1, border);
        UiText.Draw(data.Label, data.TextX, data.TextY, UiStyle.SmallSize, foreground,
            (int)MathF.Floor(Bounds.Width) - 2 * UiStyle.SmallGap);
    }
}

public sealed record UiButtonRenderData(string Label, int TextX, int TextY);

/// <summary>Button label geometry; safe to use without loading native Raylib.</summary>
public static class UiButtonLayout
{
    public static UiButtonRenderData? Prepare(
        string label, MazeRectangle bounds, Func<string, int> measure)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(measure);
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y)
            || !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height)
            || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        string fitted = bounds.Height < UiStyle.SmallSize + 2
            ? string.Empty
            : UiTextLayout.Fit(label, (int)MathF.Floor(bounds.Width) - 2 * UiStyle.SmallGap, measure);
        int x = (int)MathF.Round(bounds.X + (bounds.Width - measure(fitted)) / 2f);
        int y = (int)MathF.Round(bounds.Y + (bounds.Height - UiStyle.SmallSize) / 2f);
        return new UiButtonRenderData(fitted, x, y);
    }

    public static MazeRectangle GetRowBounds(int screenWidth, int y, int index, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if (index < 0 || index >= count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        int available = Math.Max(0, screenWidth - 2 * UiStyle.Margin - (count - 1) * UiStyle.SmallGap);
        // Partition with integer boundaries so the last button keeps the right margin.
        int left = UiStyle.Margin + index * available / count + index * UiStyle.SmallGap;
        int right = UiStyle.Margin + (index + 1) * available / count + index * UiStyle.SmallGap;
        return new MazeRectangle(left, y, right - left, UiButton.Height);
    }
}
