using System.Text.Json.Serialization;

namespace Pacman.Shared;

public abstract record ProtocolMessage
{
    [JsonPropertyName("type")]
    public abstract string Type { get; }
}

public static class MessageTypes
{
    public const string Hello = "hello";
    public const string Welcome = "welcome";
    public const string Ping = "ping";
    public const string Pong = "pong";
    public const string Error = "error";
    public const string CreateRoom = "create_room";
    public const string RoomCreated = "room_created";
    public const string ListRooms = "list_rooms";
    public const string RoomList = "room_list";
    public const string JoinRoom = "join_room";
    public const string RoomJoined = "room_joined";
    public const string LeaveRoom = "leave_room";
    public const string RoomLeft = "room_left";
    public const string RoomState = "room_state";
    public const string PlayerInput = "player_input";
    public const string GameState = "game_state";
    public const string GameOver = "game_over";
    public const string GetLeaderboard = "get_leaderboard";
    public const string Leaderboard = "leaderboard";
    public const string GetAchievements = "get_achievements";
    public const string Achievements = "achievements";
    public const string SendChat = "send_chat";
    public const string ChatMessage = "chat_message";
}

public sealed record HelloMessage(int ProtocolVersion, string ClientName) : ProtocolMessage
{
    public override string Type => MessageTypes.Hello;
}

public sealed record WelcomeMessage(int ProtocolVersion, Guid ConnectionId) : ProtocolMessage
{
    public override string Type => MessageTypes.Welcome;
}

public sealed record PingMessage(Guid RequestId) : ProtocolMessage
{
    public override string Type => MessageTypes.Ping;
}

public sealed record PongMessage(Guid RequestId) : ProtocolMessage
{
    public override string Type => MessageTypes.Pong;
}

public sealed record ErrorMessage(string Code, string Message) : ProtocolMessage
{
    public override string Type => MessageTypes.Error;
}
