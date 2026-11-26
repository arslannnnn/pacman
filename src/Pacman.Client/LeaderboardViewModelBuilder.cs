using System.Globalization;
using Pacman.Shared;

namespace Pacman.Client;

public sealed record LeaderboardRowViewModel(
    string Rank,
    string PlayerName,
    string Score,
    string Result,
    string FinishedAtUtc);

public sealed record LeaderboardViewModel(
    ClientLeaderboardState State,
    IReadOnlyList<LeaderboardRowViewModel> Rows,
    string? Message);

public static class LeaderboardViewModelBuilder
{
    public const int MaximumVisibleEntries = 10;
    public const int MaximumVisibleNameLength = 24;

    public static LeaderboardViewModel Build(
        ClientLeaderboardState state,
        IReadOnlyList<LeaderboardEntryDto>? entries,
        string? error)
    {
        LeaderboardRowViewModel[] rows = state == ClientLeaderboardState.Ready
            ? (entries ?? [])
                .Where(entry => entry is not null)
                .Take(MaximumVisibleEntries)
                .Select(CreateRow)
                .ToArray()
            : [];
        string? message = state switch
        {
            ClientLeaderboardState.Loading => "Loading Top-Scores...",
            ClientLeaderboardState.Error => string.IsNullOrWhiteSpace(error)
                ? "Top-Scores are unavailable."
                : error,
            ClientLeaderboardState.Ready when rows.Length == 0 => "No scores yet.",
            _ => null,
        };

        return new LeaderboardViewModel(state, rows, message);
    }

    private static LeaderboardRowViewModel CreateRow(LeaderboardEntryDto entry)
    {
        string name = string.IsNullOrWhiteSpace(entry.PlayerName)
            ? "--"
            : Truncate(entry.PlayerName, MaximumVisibleNameLength);
        string result = entry.Result?.ToLowerInvariant() switch
        {
            "win" => "WIN",
            "loss" => "LOSS",
            "draw" => "DRAW",
            _ => "--",
        };

        return new LeaderboardRowViewModel(
            entry.Rank.ToString(CultureInfo.InvariantCulture),
            name,
            entry.Score.ToString(CultureInfo.InvariantCulture),
            result,
            entry.FinishedAtUtc.ToUniversalTime().ToString(
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture));
    }

    private static string Truncate(string value, int maximumLength)
    {
        if (value.Length <= maximumLength)
        {
            return value;
        }

        return value[..(maximumLength - 3)] + "...";
    }
}
