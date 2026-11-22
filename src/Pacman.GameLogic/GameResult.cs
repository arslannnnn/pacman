namespace Pacman.GameLogic;

public sealed record GameResult(
    Guid? WinnerPlayerId,
    GameEndReason Reason,
    Guid? DisconnectedPlayerId = null)
{
    public bool IsDraw => WinnerPlayerId is null;
}
