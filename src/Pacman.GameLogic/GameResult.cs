namespace Pacman.GameLogic;

public sealed record GameResult(Guid? WinnerPlayerId)
{
    public bool IsDraw => WinnerPlayerId is null;
}
