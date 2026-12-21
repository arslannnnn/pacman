using System.Globalization;
using Pacman.Shared;

namespace Pacman.Client;

public sealed record HudPlayerViewModel(
    Guid? PlayerId,
    int? Score,
    int? Lives,
    GameEntityColor Color,
    bool IsLocalPlayer,
    bool IsEliminated = false)
{
    public string LivesLabel => (IsEliminated ? "OUT | " : "") +
        "LIVES " + (Lives?.ToString(CultureInfo.InvariantCulture) ?? "--");
}

public sealed record HudViewModel(
    string Status,
    string RemainingTime,
    HudPlayerViewModel PlayerOne,
    HudPlayerViewModel PlayerTwo,
    bool IsTimeLow = false);

public static class HudViewModelBuilder
{
    public static HudViewModel? Build(GameStateDto? state, Guid? localPlayerId)
    {
        if (state is null
            || state.RoomId == Guid.Empty
            || !string.Equals(state.Status, "running", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        Dictionary<Guid, GameEntityColor> colors = PlayerColorAssignment.Create(state.Players);

        return new HudViewModel(
            "Running",
            FormatRemainingTime(state.RemainingTimeMilliseconds),
            CreatePlayer(
                state.Players,
                colors,
                GameEntityColor.PlayerOneYellow,
                localPlayerId),
            CreatePlayer(
                state.Players,
                colors,
                GameEntityColor.PlayerTwoSkyBlue,
                localPlayerId),
            state.RemainingTimeMilliseconds is >= 0 and <= 10_000);
    }

    public static string FormatRemainingTime(int milliseconds)
    {
        if (milliseconds < 0)
        {
            return "--:--";
        }

        int totalSeconds = milliseconds / 1_000;
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{minutes:00}:{seconds:00}");
    }

    private static HudPlayerViewModel CreatePlayer(
        NetworkPlayerDto[]? players,
        IReadOnlyDictionary<Guid, GameEntityColor> colors,
        GameEntityColor requestedColor,
        Guid? localPlayerId)
    {
        NetworkPlayerDto? player = players?.FirstOrDefault(candidate =>
            candidate is not null
            && colors.TryGetValue(candidate.PlayerId, out GameEntityColor color)
            && color == requestedColor);

        if (player is null)
        {
            return new HudPlayerViewModel(
                null,
                null,
                null,
                requestedColor,
                false);
        }

        return new HudPlayerViewModel(
            player.PlayerId,
            player.Score >= 0 ? player.Score : null,
            player.Lives >= 0 ? player.Lives : null,
            requestedColor,
            localPlayerId is not null && player.PlayerId == localPlayerId.Value,
            player.IsEliminated || player.Lives == 0);
    }
}

internal static class PlayerColorAssignment
{
    public static Dictionary<Guid, GameEntityColor> Create(NetworkPlayerDto[]? players)
    {
        if (players is null)
        {
            return [];
        }

        return players
            .Where(player => player is not null && player.PlayerId != Guid.Empty)
            .Select(player => player.PlayerId)
            .Distinct()
            .Order()
            .Take(2)
            .Select((playerId, index) => new
            {
                PlayerId = playerId,
                Color = index == 0
                    ? GameEntityColor.PlayerOneYellow
                    : GameEntityColor.PlayerTwoSkyBlue,
            })
            .ToDictionary(item => item.PlayerId, item => item.Color);
    }
}
