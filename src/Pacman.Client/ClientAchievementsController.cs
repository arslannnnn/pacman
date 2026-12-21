using System.Net.Sockets;
using Pacman.Shared;

namespace Pacman.Client;

public interface IClientAchievementsSender
{
    NetworkConnectionState State { get; }
    ValueTask SendAsync(ProtocolMessage message, CancellationToken cancellationToken = default);
}

public enum ClientAchievementsState { Loading, Ready, Error }

public sealed record AchievementsViewModel(
    ClientAchievementsState State, IReadOnlyList<AchievementEntryDto> Entries, string? Error = null);

public sealed class ClientAchievementsController(IClientAchievementsSender sender)
{
    private readonly object _sync = new();
    private AchievementsViewModel _model = new(ClientAchievementsState.Ready, []);

    public AchievementsViewModel Model
    {
        get { lock (_sync) return _model; }
    }

    // Only UI actions change visibility. An outstanding request survives closing the screen.
    public bool IsOpen { get; private set; }

    public Task<bool> OpenAsync(Guid? roomId, bool lobbyActionPending)
    {
        if (roomId is not null || lobbyActionPending || IsOpen)
            return Task.FromResult(false);

        IsOpen = true;
        return RefreshAsync();
    }

    public void Close() => IsOpen = false;

    public async Task<bool> RefreshAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (!IsOpen || _model.State == ClientAchievementsState.Loading)
                return false;

            if (sender.State != NetworkConnectionState.Connected)
            {
                SetError("Connect to the server to view achievements.");
                return false;
            }

            _model = new(ClientAchievementsState.Loading, []);
        }

        try
        {
            await sender.SendAsync(new GetAchievementsMessage(), cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is SocketException or IOException
            or ProtocolException or PacmanConnectionException or InvalidOperationException
            or OperationCanceledException or TimeoutException)
        {
            lock (_sync)
            {
                if (_model.State == ClientAchievementsState.Loading)
                    SetError("Could not request achievements.");
            }
            return false;
        }
    }

    public void HandleEvent(PacmanNetworkEvent? networkEvent)
    {
        lock (_sync)
        {
            if (networkEvent is ConnectionStateChangedEvent
                { State: NetworkConnectionState.Disconnected or NetworkConnectionState.ConnectionError })
            {
                SetError("The server connection was closed.");
                return;
            }

            if (_model.State != ClientAchievementsState.Loading)
                return;

            switch (networkEvent)
            {
                case MessageReceivedEvent { Message: AchievementsMessage response }:
                    if (response.Entries is not { Length: 5 } entries ||
                        entries.Any(e => e is null || e.Target <= 0 || e.Current < 0
                            || string.IsNullOrWhiteSpace(e.Title) || string.IsNullOrWhiteSpace(e.Description)))
                    {
                        SetError("Invalid achievements response.");
                        return;
                    }
                    _model = new(ClientAchievementsState.Ready, Array.AsReadOnly(entries.ToArray()));
                    break;
                case MessageReceivedEvent { Message: ErrorMessage { Code: ProtocolErrorCodes.AchievementsUnavailable } }:
                    SetError("Achievements are temporarily unavailable.");
                    break;
            }
        }
    }

    private void SetError(string message) => _model = new(ClientAchievementsState.Error, [], message);
}
