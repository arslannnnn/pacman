using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pacman.Shared;

public static class ProtocolSerializer
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static byte[] Serialize(ProtocolMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(
            message,
            message.GetType(),
            SerializerOptions);

        if (json.Length > ProtocolConstants.MaxMessageSize)
        {
            throw new ProtocolException(
                $"JSON message size {json.Length} exceeds the limit of {ProtocolConstants.MaxMessageSize} bytes.");
        }

        return json;
    }

    public static ProtocolMessage Deserialize(ReadOnlySpan<byte> utf8Json)
    {
        if (utf8Json.IsEmpty)
        {
            throw new ProtocolException("JSON message cannot be empty.");
        }

        if (utf8Json.Length > ProtocolConstants.MaxMessageSize)
        {
            throw new ProtocolException(
                $"JSON message size {utf8Json.Length} exceeds the limit of {ProtocolConstants.MaxMessageSize} bytes.");
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(utf8Json.ToArray());
            JsonElement root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out JsonElement typeElement)
                || typeElement.ValueKind != JsonValueKind.String)
            {
                throw new ProtocolException("JSON message must contain a string 'type' property.");
            }

            string? type = typeElement.GetString();

            return type switch
            {
                MessageTypes.Hello => DeserializeMessage<HelloMessage>(utf8Json),
                MessageTypes.Welcome => DeserializeMessage<WelcomeMessage>(utf8Json),
                MessageTypes.Ping => DeserializeMessage<PingMessage>(utf8Json),
                MessageTypes.Pong => DeserializeMessage<PongMessage>(utf8Json),
                MessageTypes.Error => DeserializeMessage<ErrorMessage>(utf8Json),
                MessageTypes.CreateRoom => DeserializeMessage<CreateRoomMessage>(utf8Json),
                MessageTypes.RoomCreated => DeserializeMessage<RoomCreatedMessage>(utf8Json),
                MessageTypes.ListRooms => DeserializeMessage<ListRoomsMessage>(utf8Json),
                MessageTypes.RoomList => DeserializeMessage<RoomListMessage>(utf8Json),
                MessageTypes.JoinRoom => DeserializeMessage<JoinRoomMessage>(utf8Json),
                MessageTypes.RoomJoined => DeserializeMessage<RoomJoinedMessage>(utf8Json),
                MessageTypes.LeaveRoom => DeserializeMessage<LeaveRoomMessage>(utf8Json),
                MessageTypes.RoomLeft => DeserializeMessage<RoomLeftMessage>(utf8Json),
                MessageTypes.RoomState => DeserializeMessage<RoomStateMessage>(utf8Json),
                MessageTypes.PlayerInput => DeserializeMessage<PlayerInputMessage>(utf8Json),
                MessageTypes.GameState => DeserializeMessage<GameStateMessage>(utf8Json),
                MessageTypes.GameOver => DeserializeMessage<GameOverMessage>(utf8Json),
                MessageTypes.GetLeaderboard => DeserializeMessage<GetLeaderboardMessage>(utf8Json),
                MessageTypes.Leaderboard => DeserializeMessage<LeaderboardMessage>(utf8Json),
                MessageTypes.GetAchievements => DeserializeMessage<GetAchievementsMessage>(utf8Json),
                MessageTypes.Achievements => DeserializeMessage<AchievementsMessage>(utf8Json),
                MessageTypes.SendChat => DeserializeMessage<SendChatMessage>(utf8Json),
                MessageTypes.ChatMessage => DeserializeMessage<ChatMessage>(utf8Json),
                _ => throw new ProtocolException($"Unknown message type '{type}'."),
            };
        }
        catch (JsonException exception)
        {
            throw new ProtocolException("Message contains invalid JSON.", exception);
        }
    }

    private static T DeserializeMessage<T>(ReadOnlySpan<byte> utf8Json)
        where T : ProtocolMessage
    {
        return JsonSerializer.Deserialize<T>(utf8Json, SerializerOptions)
            ?? throw new ProtocolException($"Could not deserialize message as {typeof(T).Name}.");
    }
}
