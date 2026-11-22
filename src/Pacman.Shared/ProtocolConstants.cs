namespace Pacman.Shared;

/// <summary>
/// Constants shared by the server and independent clients.
/// </summary>
public static class ProtocolConstants
{
    public const int CurrentVersion = 1;
    public const int LengthPrefixSize = 4;
    public const int MaxMessageSize = 64 * 1024;
    public const string DefaultServerAddress = "127.0.0.1";
    public const int DefaultServerPort = 5000;
}
