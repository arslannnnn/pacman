namespace Pacman.Server;

public enum RoomJoinResult
{
    Joined,
    RoomNotFound,
    AlreadyJoined,
    AlreadyInAnotherRoom,
    RoomFull,
    RoomFinished,
    RoomLimitReached,
}
