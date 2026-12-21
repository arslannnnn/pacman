using System.Text.Json.Serialization;

namespace Pacman.Shared;

public sealed record CreateRoomMessage : ProtocolMessage
{
    public override string Type => MessageTypes.CreateRoom;
}

public sealed record RoomCreatedMessage(Guid RoomId) : ProtocolMessage
{
    public override string Type => MessageTypes.RoomCreated;
}

public sealed record ListRoomsMessage : ProtocolMessage
{
    public override string Type => MessageTypes.ListRooms;
}

public sealed record RoomListMessage(RoomInfoDto[] Rooms) : ProtocolMessage
{
    public override string Type => MessageTypes.RoomList;
}

public sealed record JoinRoomMessage(Guid RoomId) : ProtocolMessage
{
    public override string Type => MessageTypes.JoinRoom;
}

public sealed record RoomJoinedMessage(Guid RoomId, Guid PlayerId, int PlayerSlot) : ProtocolMessage
{
    public override string Type => MessageTypes.RoomJoined;
}

public sealed record LeaveRoomMessage : ProtocolMessage
{
    public override string Type => MessageTypes.LeaveRoom;
}

public sealed record RoomLeftMessage(Guid RoomId) : ProtocolMessage
{
    public override string Type => MessageTypes.RoomLeft;
}

public sealed record RoomStateMessage(RoomStateDto Room) : ProtocolMessage
{
    public override string Type => MessageTypes.RoomState;
}

public sealed record PlayerInputMessage(string Direction) : ProtocolMessage
{
    public override string Type => MessageTypes.PlayerInput;
}

public sealed record GameStateMessage(GameStateDto State) : ProtocolMessage
{
    public override string Type => MessageTypes.GameState;
}

public sealed record GameOverMessage(GameStateDto State) : ProtocolMessage
{
    public override string Type => MessageTypes.GameOver;
}

public sealed record GetLeaderboardMessage(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Limit = null)
    : ProtocolMessage
{
    public override string Type => MessageTypes.GetLeaderboard;
}

public sealed record LeaderboardMessage(LeaderboardEntryDto[] Entries) : ProtocolMessage
{
    public override string Type => MessageTypes.Leaderboard;
}

public sealed record GetAchievementsMessage : ProtocolMessage
{
    public override string Type => MessageTypes.GetAchievements;
}

public sealed record AchievementsMessage(AchievementEntryDto[] Entries) : ProtocolMessage
{
    public override string Type => MessageTypes.Achievements;
}

public sealed record SendChatMessage(string Text) : ProtocolMessage
{
    public override string Type => MessageTypes.SendChat;
}

public sealed record ChatMessage(
    string SenderName, string Text, string Channel, Guid? RoomId, DateTimeOffset SentAtUtc) : ProtocolMessage
{
    public override string Type => MessageTypes.ChatMessage;
}
