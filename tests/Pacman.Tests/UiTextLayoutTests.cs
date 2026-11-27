using System.Globalization;
using Pacman.Client;

namespace Pacman.Tests;

public sealed class UiTextLayoutTests
{
    private static int Measure(string text) => StringInfo.ParseCombiningCharacters(text).Length * 10;

    [Theory]
    [InlineData("Short", 50, "Short")]
    [InlineData("Long player name", 80, "Long ...")]
    [InlineData("Long player name", 30, "...")]
    [InlineData("Long player name", 20, "")]
    [InlineData("Text", 0, "")]
    [InlineData("Text", -10, "")]
    [InlineData("", 100, "")]
    [InlineData("e\u0301abcdef", 40, "e\u0301...")]
    [InlineData("😀abcdef", 40, "😀...")]
    public void FittingRespectsWidthAndTextElements(string text, int width, string expected)
    {
        string fitted = UiTextLayout.Fit(text, width, Measure);

        Assert.Equal(expected, fitted);
        Assert.InRange(Measure(fitted), 0, Math.Max(0, width));
    }

    [Fact]
    public void FittingUsesMeasuredGlyphWidthsInsteadOfCharacterCount()
    {
        int VariableWidth(string text) => text.Sum(c => c == 'W' ? 20 : 4);

        Assert.Equal("W...", UiTextLayout.Fit("WWiii", 36, VariableWidth));
    }

    [Theory]
    [InlineData(800, 200, 300)]
    [InlineData(801, 200, 300)]
    [InlineData(800, 800, 0)]
    public void TextIsCenteredUsingMeasuredWidth(int width, int textWidth, int expected)
    {
        Assert.Equal(expected, UiTextLayout.CenterX(width, textWidth));
    }
}
