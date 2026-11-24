namespace Pacman.Client;

public sealed record PacmanNetworkClientOptions(
    string Host,
    int Port,
    string ClientName)
{
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan HandshakeTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(15);

    public int EventQueueCapacity { get; init; } = 256;

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Host))
        {
            throw new ArgumentException("Server host cannot be empty.", nameof(Host));
        }

        if (Port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(Port), "Port must be in the range 1..65535.");
        }

        if (string.IsNullOrWhiteSpace(ClientName) || ClientName.Length > 64)
        {
            throw new ArgumentException(
                "Client name must contain 1..64 characters.",
                nameof(ClientName));
        }

        ValidateTimeout(ConnectTimeout, nameof(ConnectTimeout));
        ValidateTimeout(HandshakeTimeout, nameof(HandshakeTimeout));
        ValidateTimeout(HeartbeatInterval, nameof(HeartbeatInterval));

        if (EventQueueCapacity < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(EventQueueCapacity),
                "Event queue capacity must be positive.");
        }
    }

    private static void ValidateTimeout(TimeSpan timeout, string parameterName)
    {
        if (timeout <= TimeSpan.Zero
            || timeout > TimeSpan.FromMilliseconds(uint.MaxValue - 1))
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                "Timeout must be a positive supported cancellation delay.");
        }
    }
}
