namespace Pacman.Client;

/// <summary>Presentation of existing connection states; never reconnects or sends messages.</summary>
public sealed record ConnectionNoticeViewModel(string Title, string Detail, string Hint)
{
    public const string RestartHint = "After checking: close and restart the client to reconnect.";

    public static ConnectionNoticeViewModel? Build(NetworkConnectionState state, string? detail, string serverAddress)
    {
        if (state is NetworkConnectionState.Connected or NetworkConnectionState.Connecting)
            return null;

        // Match known client messages, but do not display arbitrary server rejection text.
        if (detail == $"Connection to {serverAddress} timed out.")
            return new("CONNECTION TIMED OUT", "The server did not respond to the connection attempt.",
                "Check the server address, port and network connection.");
        if (detail == $"Server {serverAddress} did not complete the handshake in time.")
            return new("SERVER RESPONSE TIMED OUT", "The server did not finish accepting the connection.",
                "Check that the Pac-Man server is running and responsive.");
        if (detail?.StartsWith("Server protocol version ", StringComparison.Ordinal) == true
            && detail.Contains(" is incompatible with client version ", StringComparison.Ordinal))
            return new("VERSION MISMATCH", "This client and the server use different protocol versions.",
                "Use matching client and server versions.");
        if (detail?.StartsWith("Server rejected the connection:", StringComparison.Ordinal) == true)
            return new("CONNECTION REJECTED", "The server did not accept this client.",
                "Check the player name and client/server versions.");
        if (detail == "The server sent an invalid protocol message."
            || detail?.StartsWith("Expected welcome, but received '", StringComparison.Ordinal) == true)
            return new("INVALID SERVER RESPONSE", "The server response could not be understood.",
                "Check the server address and use matching game versions.");
        if (detail == "The client event queue is full; the connection was closed safely.")
            return new("CONNECTION INTERRUPTED", "The client could not keep up with incoming updates.",
                "Close other busy applications before trying again.");
        if (state == NetworkConnectionState.Disconnected
            || detail is "The server closed the connection." or "The server closed the connection before sending welcome.")
            return new("CONNECTION CLOSED", "The connection to the server has ended.",
                "Check that the server is still running and the network is available.");
        return new("CONNECTION FAILED", "The client could not communicate with the server.",
            "Check the server address, port and that the server is running.");
    }
}
