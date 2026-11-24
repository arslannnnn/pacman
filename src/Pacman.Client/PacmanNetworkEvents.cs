using Pacman.Shared;

namespace Pacman.Client;

public enum NetworkConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    ConnectionError,
}

public abstract record PacmanNetworkEvent;

public sealed record ConnectionStateChangedEvent(
    NetworkConnectionState State,
    string? Detail = null) : PacmanNetworkEvent;

public sealed record MessageReceivedEvent(ProtocolMessage Message) : PacmanNetworkEvent;
