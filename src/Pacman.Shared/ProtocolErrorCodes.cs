namespace Pacman.Shared;

public static class ProtocolErrorCodes
{
    public const string ExpectedHello = "expected_hello";
    public const string IncompatibleProtocolVersion = "incompatible_protocol_version";
    public const string InvalidClientName = "invalid_client_name";
    public const string InvalidMessage = "invalid_message";
    public const string UnexpectedMessage = "unexpected_message";
    public const string RoomNotFound = "room_not_found";
    public const string AlreadyJoined = "already_joined";
    public const string AlreadyInRoom = "already_in_room";
    public const string RoomFull = "room_full";
    public const string RoomFinished = "room_finished";
    public const string RoomLimitReached = "room_limit_reached";
    public const string JoinFailed = "join_failed";
    public const string NotInRoom = "not_in_room";
    public const string InvalidDirection = "invalid_direction";
    public const string InputRejected = "input_rejected";
    public const string InvalidLimit = "invalid_limit";
    public const string LeaderboardUnavailable = "leaderboard_unavailable";
    public const string AchievementsUnavailable = "achievements_unavailable";
    public const string InvalidChatMessage = "invalid_chat_message";
    public const string ChatRateLimited = "chat_rate_limited";
}
