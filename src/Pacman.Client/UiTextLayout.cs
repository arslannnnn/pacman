using System.Globalization;

namespace Pacman.Client;

/// <summary>Text geometry independent of the graphics context.</summary>
public static class UiTextLayout
{
    public static int CenterX(int width, int textWidth) => (width - textWidth) / 2;

    public static string Fit(string text, int availableWidth, Func<string, int> measure)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(measure);
        if (availableWidth <= 0 || text.Length == 0)
        {
            return string.Empty;
        }

        if (measure(text) <= availableWidth)
        {
            return text;
        }

        const string ellipsis = "...";
        if (measure(ellipsis) > availableWidth)
        {
            return string.Empty;
        }

        // Use text-element boundaries so truncation never cuts a surrogate pair
        // or detaches a combining accent from its character.
        int[] boundaries = StringInfo.ParseCombiningCharacters(text);
        int low = 0;
        int high = boundaries.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (measure(text[..boundaries[middle]] + ellipsis) <= availableWidth)
                low = middle;
            else
                high = middle - 1;
        }

        return text[..boundaries[low]] + ellipsis;
    }
}
