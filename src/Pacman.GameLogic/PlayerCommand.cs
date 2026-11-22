namespace Pacman.GameLogic;

public readonly record struct PlayerCommand(Guid PlayerId, Direction Direction);
