using System.Net.Sockets;
using Pacman.Shared;

namespace Pacman.Client;

public interface IClientLeaderboardSender
{
    NetworkConnectionState State { get; }

    ValueTask SendAsync(
        ProtocolMessage message,
        CancellationToken cancellationToken = default);
}

public enum ClientLeaderboardState
{
    Loading,
    Ready,
    Error,
}

public sealed class ClientLeaderboardController
{
    public const int RequestedLimit = 10;

    private readonly IClientLeaderboardSender _sender;
    private readonly object _sync = new();

    private LeaderboardEntryDto[] _entries = [];
    private ClientLeaderboardState _state = ClientLeaderboardState.Ready;
    private string? _lastError;

    public ClientLeaderboardController(IClientLeaderboardSender sender)
    {
        ArgumentNullException.ThrowIfNull(sender);
        _sender = sender;
    }

    public IReadOnlyList<LeaderboardEntryDto> Entries
    {
        get
        {
            lock (_sync)
            {
                return Array.AsReadOnly(_entries.Select(Clone).ToArray());
            }
        }
    }

    public ClientLeaderboardState State
    {
        get
        {
            lock (_sync)
            {
                return _state;
            }
        }
    }

    public string? LastError
    {
        get
        {
            lock (_sync)
            {
                return _lastError;
            }
        }
    }

    public bool IsRequestPending => State == ClientLeaderboardState.Loading;

    public async Task<bool> RequestTopAsync(
        CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (_state == ClientLeaderboardState.Loading)
            {
                return false;
            }

            if (_sender.State != NetworkConnectionState.Connected)
            {
                SetError("Top-Scores are unavailable while disconnected.");
                return false;
            }

            _state = ClientLeaderboardState.Loading;
            _lastError = null;
        }

        try
        {
            await _sender.SendAsync(
                new GetLeaderboardMessage(RequestedLimit),
                cancellationToken);
            return true;
        }
        catch (Exception exception) when (
            exception is SocketException
                or IOException
                or ProtocolException
                or PacmanConnectionException
                or InvalidOperationException
                or ObjectDisposedException
                or OperationCanceledException
                or TimeoutException)
        {
            lock (_sync)
            {
                SetError(exception is OperationCanceledException
                    ? "Top-Scores request was cancelled."
                    : "Could not request Top-Scores from the server.");
            }

            return false;
        }
    }

    public bool HandleEvent(PacmanNetworkEvent? networkEvent)
    {
        if (networkEvent is null)
        {
            return false;
        }

        lock (_sync)
        {
            switch (networkEvent)
            {
                case MessageReceivedEvent { Message: LeaderboardMessage leaderboard }
                    when _state == ClientLeaderboardState.Loading:
                    _entries = (leaderboard.Entries ?? [])
                        .Where(entry => entry is not null)
                        .Select(Clone)
                        .ToArray();
                    _state = ClientLeaderboardState.Ready;
                    _lastError = null;
                    return true;

                case MessageReceivedEvent { Message: ErrorMessage error }
                    when _state == ClientLeaderboardState.Loading
                        && error.Code == ProtocolErrorCodes.LeaderboardUnavailable:
                    SetError("Top-Scores are temporarily unavailable.");
                    return true;

                case ConnectionStateChangedEvent
                {
                    State: NetworkConnectionState.Disconnected
                        or NetworkConnectionState.ConnectionError,
                }:
                    SetError("The server connection was closed.");
                    return true;

                default:
                    return false;
            }
        }
    }

    private void SetError(string message)
    {
        _state = ClientLeaderboardState.Error;
        _lastError = message;
    }

    private static LeaderboardEntryDto Clone(LeaderboardEntryDto entry)
    {
        return entry with { };
    }
}
