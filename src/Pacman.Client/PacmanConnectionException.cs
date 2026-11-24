namespace Pacman.Client;

public sealed class PacmanConnectionException : Exception
{
    public PacmanConnectionException(string message, string? serverErrorCode = null)
        : base(message)
    {
        ServerErrorCode = serverErrorCode;
    }

    public string? ServerErrorCode { get; }
}
