using System.Net.Sockets;
using System.Threading.Channels;
using Pacman.Shared;

namespace Pacman.Client;

public sealed class PacmanNetworkClient : IAsyncDisposable
{
    private readonly PacmanNetworkClientOptions _options;
    private readonly Channel<PacmanNetworkEvent> _events;
    private readonly CancellationTokenSource _lifetimeCancellation = new();
    private readonly TaskCompletionSource _connectFinished = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _sync = new();

    private Socket? _socket;
    private SocketMessageTransport? _transport;
    private Task? _receiveLoop;
    private NetworkConnectionState _state = NetworkConnectionState.Disconnected;
    private Guid? _connectionId;
    private int _connectStarted;
    private int _disposeStarted;

    public PacmanNetworkClient(PacmanNetworkClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _events = Channel.CreateBounded<PacmanNetworkEvent>(new BoundedChannelOptions(
            options.EventQueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false,
        });
    }

    public NetworkConnectionState State
    {
        get
        {
            lock (_sync)
            {
                return _state;
            }
        }
    }

    public Guid? ConnectionId
    {
        get
        {
            lock (_sync)
            {
                return _connectionId;
            }
        }
    }

    public string ServerAddress => $"{_options.Host}:{_options.Port}";

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposeStarted) != 0, this);

        if (Interlocked.CompareExchange(ref _connectStarted, 1, 0) != 0)
        {
            throw new InvalidOperationException(
                "This network client has already started a connection attempt.");
        }

        SetState(NetworkConnectionState.Connecting);

        try
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            StoreSocket(socket);

            using (var connectCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _lifetimeCancellation.Token))
            {
                connectCancellation.CancelAfter(_options.ConnectTimeout);

                try
                {
                    await socket.ConnectAsync(
                        _options.Host,
                        _options.Port,
                        connectCancellation.Token);
                }
                catch (OperationCanceledException) when (
                    !cancellationToken.IsCancellationRequested
                    && !_lifetimeCancellation.IsCancellationRequested)
                {
                    throw new TimeoutException(
                        $"Connection to {ServerAddress} timed out.");
                }
            }

            var transport = new SocketMessageTransport(socket);
            StoreTransport(transport);
            ProtocolMessage? handshakeResponse;

            using (var handshakeCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _lifetimeCancellation.Token))
            {
                handshakeCancellation.CancelAfter(_options.HandshakeTimeout);

                try
                {
                    await transport.SendAsync(
                        new HelloMessage(
                            ProtocolConstants.CurrentVersion,
                            _options.ClientName),
                        handshakeCancellation.Token);
                    handshakeResponse = await transport.ReceiveAsync(
                        handshakeCancellation.Token);
                }
                catch (OperationCanceledException) when (
                    !cancellationToken.IsCancellationRequested
                    && !_lifetimeCancellation.IsCancellationRequested)
                {
                    throw new TimeoutException(
                        $"Server {ServerAddress} did not complete the handshake in time.");
                }
            }

            WelcomeMessage welcome = ValidateHandshakeResponse(handshakeResponse);

            lock (_sync)
            {
                _connectionId = welcome.ConnectionId;
            }

            SetState(NetworkConnectionState.Connected);
            Task receiveLoop = ReceiveMessagesAsync(
                transport,
                _lifetimeCancellation.Token);

            lock (_sync)
            {
                _receiveLoop = receiveLoop;
            }
        }
        catch (OperationCanceledException) when (
            cancellationToken.IsCancellationRequested
            || _lifetimeCancellation.IsCancellationRequested)
        {
            CloseConnection();
            SetState(NetworkConnectionState.Disconnected);
            throw;
        }
        catch (ObjectDisposedException) when (_lifetimeCancellation.IsCancellationRequested)
        {
            CloseConnection();
            SetState(NetworkConnectionState.Disconnected);
            throw new OperationCanceledException(_lifetimeCancellation.Token);
        }
        catch (SocketException) when (_lifetimeCancellation.IsCancellationRequested)
        {
            CloseConnection();
            SetState(NetworkConnectionState.Disconnected);
            throw new OperationCanceledException(_lifetimeCancellation.Token);
        }
        catch (Exception exception) when (
            exception is SocketException
                or IOException
                or ProtocolException
                or PacmanConnectionException
                or TimeoutException)
        {
            CloseConnection();
            SetState(NetworkConnectionState.ConnectionError, GetSafeErrorMessage(exception));
            throw;
        }
        finally
        {
            _connectFinished.TrySetResult();
        }
    }

    public async ValueTask SendAsync(
        ProtocolMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposeStarted) != 0, this);
        SocketMessageTransport transport;

        lock (_sync)
        {
            if (_state != NetworkConnectionState.Connected || _transport is null)
            {
                throw new InvalidOperationException("The network client is not connected.");
            }

            transport = _transport;
        }

        using var sendCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _lifetimeCancellation.Token);
        await transport.SendAsync(message, sendCancellation.Token);
    }

    public bool TryReadEvent(out PacmanNetworkEvent? networkEvent)
    {
        return _events.Reader.TryRead(out networkEvent);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
        {
            return;
        }

        _lifetimeCancellation.Cancel();
        CloseConnection();

        if (Volatile.Read(ref _connectStarted) != 0)
        {
            await _connectFinished.Task;
        }

        Task? receiveLoop;

        lock (_sync)
        {
            receiveLoop = _receiveLoop;
        }

        if (receiveLoop is not null)
        {
            await receiveLoop;
        }

        CloseConnection();
        SetState(NetworkConnectionState.Disconnected);
        _events.Writer.TryComplete();
        _lifetimeCancellation.Dispose();
    }

    private async Task ReceiveMessagesAsync(
        SocketMessageTransport transport,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                ProtocolMessage? message = await transport.ReceiveAsync(cancellationToken);

                if (message is null)
                {
                    SetState(
                        NetworkConnectionState.Disconnected,
                        "The server closed the connection.");
                    return;
                }

                PublishEvent(new MessageReceivedEvent(message));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (
            exception is SocketException
                or IOException
                or ProtocolException
                or ObjectDisposedException)
        {
            SetState(NetworkConnectionState.ConnectionError, GetSafeErrorMessage(exception));
        }
        finally
        {
            CloseConnection();
        }
    }

    private WelcomeMessage ValidateHandshakeResponse(ProtocolMessage? response)
    {
        if (response is null)
        {
            throw new PacmanConnectionException(
                "The server closed the connection before sending welcome.");
        }

        if (response is ErrorMessage error)
        {
            throw new PacmanConnectionException(
                $"Server rejected the connection: {error.Message}",
                error.Code);
        }

        if (response is not WelcomeMessage welcome)
        {
            throw new PacmanConnectionException(
                $"Expected welcome, but received '{response.Type}'.");
        }

        if (welcome.ProtocolVersion != ProtocolConstants.CurrentVersion)
        {
            throw new PacmanConnectionException(
                $"Server protocol version {welcome.ProtocolVersion} is incompatible with client version "
                + $"{ProtocolConstants.CurrentVersion}.",
                ProtocolErrorCodes.IncompatibleProtocolVersion);
        }

        return welcome;
    }

    private void StoreSocket(Socket socket)
    {
        lock (_sync)
        {
            if (_disposeStarted != 0)
            {
                socket.Dispose();
                throw new ObjectDisposedException(nameof(PacmanNetworkClient));
            }

            _socket = socket;
        }
    }

    private void StoreTransport(SocketMessageTransport transport)
    {
        lock (_sync)
        {
            if (_disposeStarted != 0)
            {
                transport.Dispose();
                throw new ObjectDisposedException(nameof(PacmanNetworkClient));
            }

            _transport = transport;
        }
    }

    private void CloseConnection()
    {
        Socket? socket;
        SocketMessageTransport? transport;

        lock (_sync)
        {
            socket = _socket;
            transport = _transport;
            _socket = null;
            _transport = null;
        }

        socket?.Close();
        transport?.Dispose();
        socket?.Dispose();
    }

    private void SetState(NetworkConnectionState state, string? detail = null)
    {
        bool changed;

        lock (_sync)
        {
            changed = _state != state || detail is not null;
            _state = state;
        }

        if (changed)
        {
            PublishEvent(new ConnectionStateChangedEvent(state, detail));
        }
    }

    private void PublishEvent(PacmanNetworkEvent networkEvent)
    {
        _events.Writer.TryWrite(networkEvent);
    }

    private static string GetSafeErrorMessage(Exception exception)
    {
        return exception switch
        {
            TimeoutException => exception.Message,
            PacmanConnectionException => exception.Message,
            ProtocolException => "The server sent an invalid protocol message.",
            _ => "Could not communicate with the server.",
        };
    }
}
