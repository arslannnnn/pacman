namespace Pacman.Client;

public sealed record WaitingRoomViewModel(
    string RoomCode, string Title, string Detail, string? Error)
{
    public static WaitingRoomViewModel? Build(
        NetworkConnectionState connection, Guid? roomId, string? roomStatus,
        bool hasResult, LobbyPendingAction pendingAction, string? error)
    {
        if (connection != NetworkConnectionState.Connected || roomId is null || hasResult
            || !string.Equals(roomStatus, "waiting", StringComparison.OrdinalIgnoreCase))
            return null;

        bool leaving = pendingAction == LobbyPendingAction.LeaveRoom;
        return new(roomId.Value.ToString("N")[..8],
            leaving ? "Leaving room..." : "Waiting for player two",
            leaving ? "Waiting for the server to confirm your exit."
                : "The match starts automatically when another player joins.",
            string.IsNullOrWhiteSpace(error) ? null : error);
    }
}
