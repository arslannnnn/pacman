using Raylib_cs;

namespace Pacman.Client;

/// <summary>Visual treatment of the server-provided outcome; never compares scores.</summary>
public sealed record MatchResultPresentation(Color Background, Color Accent, string Caption)
{
    public static MatchResultPresentation Create(MatchResultViewModel result) => result.LocalOutcome switch
    {
        LocalMatchOutcome.Win => new(UiPalette.VictoryPanelBackground, UiPalette.Win,
            result.IsTechnicalVictory ? "TECHNICAL VICTORY" : "MATCH COMPLETE"),
        LocalMatchOutcome.Lose => new(UiPalette.LossPanelBackground, UiPalette.Loss,
            result.IsTechnicalVictory ? "TECHNICAL DEFEAT" : "MATCH COMPLETE"),
        LocalMatchOutcome.Draw => new(UiPalette.DrawPanelBackground, UiPalette.Draw, "MATCH COMPLETE"),
        _ => new(UiPalette.ButtonBackground, UiPalette.Text, "MATCH COMPLETE"),
    };
}
