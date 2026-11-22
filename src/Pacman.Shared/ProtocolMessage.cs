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
