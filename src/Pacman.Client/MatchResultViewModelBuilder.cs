using Pacman.Shared;

namespace Pacman.Client;

public enum LocalMatchOutcome
{
    Neutral,
    Win,
    Lose,
    Draw,
}

public sealed record MatchResultPlayerViewModel(
    string Slot,
    Guid? PlayerId,
    int? Score,
    GameEntityColor Color,
    bool IsWinner,
    bool IsLocalPlayer);

public sealed record MatchResultViewModel(
    LocalMatchOutcome LocalOutcome,
    string OutcomeText,
    string WinnerText,
    string ReasonText,
    bool IsTechnicalVictory,
    MatchResultPlayerViewModel PlayerOne,
    MatchResultPlayerViewModel PlayerTwo);

public static class MatchResultViewModelBuilder
{
    public static MatchResultViewModel Build(
        GameResultDto? result,
        GameStateDto? finalState,
        Guid? localPlayerId)
    {
        result ??= finalState?.Result;
        Dictionary<Guid, GameEntityColor> colors =
            PlayerColorAssignment.Create(finalState?.Players);
        Guid? winnerId = result?.IsDraw == true ? null : result?.WinnerPlayerId;
        MatchResultPlayerViewModel playerOne = CreatePlayer(
            "P1",
            GameEntityColor.PlayerOneYellow,
            finalState?.Players,
            colors,
            winnerId,
            localPlayerId);
        MatchResultPlayerViewModel playerTwo = CreatePlayer(
            "P2",
            GameEntityColor.PlayerTwoSkyBlue,
            finalState?.Players,
            colors,
            winnerId,
            localPlayerId);
        LocalMatchOutcome outcome = GetLocalOutcome(result, localPlayerId);
        bool technical = result?.Reason is not null
            && (result.Reason.Equals("disconnect", StringComparison.OrdinalIgnoreCase)
                || result.Reason.Equals("forfeit", StringComparison.OrdinalIgnoreCase));

        return new MatchResultViewModel(
            outcome,
            outcome switch
            {
                LocalMatchOutcome.Win => "You Win",
                LocalMatchOutcome.Lose => "You Lose",
                LocalMatchOutcome.Draw => "Draw",
                _ => "Match Finished",
            },
            GetWinnerText(result, winnerId, playerOne, playerTwo),
            GetReasonText(result?.Reason, technical, outcome),
            technical,
            playerOne,
            playerTwo);
    }

    private static MatchResultPlayerViewModel CreatePlayer(
        string slot,
        GameEntityColor requestedColor,
        NetworkPlayerDto[]? players,
        IReadOnlyDictionary<Guid, GameEntityColor> colors,
        Guid? winnerId,
        Guid? localPlayerId)
    {
        NetworkPlayerDto? player = players?.FirstOrDefault(candidate =>
            candidate is not null
            && colors.TryGetValue(candidate.PlayerId, out GameEntityColor color)
            && color == requestedColor);

        return new MatchResultPlayerViewModel(
            slot,
            player?.PlayerId,
            player is not null && player.Score >= 0 ? player.Score : null,
            requestedColor,
            player is not null && winnerId == player.PlayerId,
            player is not null && localPlayerId == player.PlayerId);
    }

    private static LocalMatchOutcome GetLocalOutcome(
        GameResultDto? result,
        Guid? localPlayerId)
    {
        if (result?.IsDraw == true && localPlayerId is not null)
            return LocalMatchOutcome.Draw;

        if (result is null || localPlayerId is null || result.WinnerPlayerId is null)
        {
            return LocalMatchOutcome.Neutral;
        }

        return result.WinnerPlayerId == localPlayerId
            ? LocalMatchOutcome.Win
            : LocalMatchOutcome.Lose;
    }

    private static string GetWinnerText(
        GameResultDto? result,
        Guid? winnerId,
        MatchResultPlayerViewModel playerOne,
        MatchResultPlayerViewModel playerTwo)
    {
        if (result?.IsDraw == true)
        {
            return "No winner";
        }

        if (winnerId is not null && winnerId == playerOne.PlayerId)
        {
            return "Winner: P1";
        }

        if (winnerId is not null && winnerId == playerTwo.PlayerId)
        {
            return "Winner: P2";
        }

        return winnerId is null ? "Winner unavailable" : "Winner: server player";
    }

    private static string GetReasonText(string? reason, bool technical, LocalMatchOutcome outcome)
    {
        if (technical)
        {
            string label = outcome switch
            {
                LocalMatchOutcome.Win => "Technical victory",
                LocalMatchOutcome.Lose => "Technical defeat",
                _ => "Match ended",
            };
            return $"{label}: {reason!.ToLowerInvariant()}";
        }

        return reason?.ToLowerInvariant() switch
        {
            "timeexpired" => "Reason: time expired",
            "allpelletscollected" => "Reason: all pellets collected",
            "allplayerseliminated" => "Reason: all players eliminated",
            null or "" => "Reason unavailable",
            _ => $"Reason: {reason}",
        };
    }
}
