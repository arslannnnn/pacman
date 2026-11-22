using Pacman.GameLogic;

namespace Pacman.Server;

public readonly record struct RoomInputCommand(Guid ParticipantId, Direction Direction);
