namespace Pacman.Client;

public sealed record LeaderboardStatusViewModel(string Title, string Detail, string Hint)
{
    public static LeaderboardStatusViewModel? Create(LeaderboardViewModel model, bool canRetry = true) => model.State switch
    {
        ClientLeaderboardState.Loading => new("LOADING", model.Message ?? "Loading Top-Scores...",
            "Waiting for the server response."),
        ClientLeaderboardState.Error => new("SCORES UNAVAILABLE", model.Message ?? "Top-Scores are unavailable.",
            canRetry ? "Press R to retry or Esc to return to the lobby."
                : "Return to the lobby to check the connection."),
        ClientLeaderboardState.Ready when model.Rows.Count == 0 => new("NO SCORES YET",
            "Completed matches will appear here.", "Return to the lobby to start a match."),
        _ => null,
    };
}
