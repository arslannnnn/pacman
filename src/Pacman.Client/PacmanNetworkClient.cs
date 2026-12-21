using System.Net.Sockets;
using System.Threading.Channels;
using Pacman.Shared;

namespace Pacman.Client;

public sealed class PacmanNetworkClient :
    IClientInputSender,
    IClientLeaderboardSender,
    IClientAchievementsSender,
    IClientChatSender,
    IAsyncDisposable
{
    private readonly PacmanNetworkClientOptions _options;
    private readonly Channel<PacmanNetworkEvent> _criticalEvents;
    private readonly Queue<MessageReceivedEvent> _chatEvents = new();
    private readonly CancellationTokenSource _lifetimeCancellation = new();
    private readonly TaskCompletionSource _connectFinished = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _sendOperationLock = new(1, 1);
    private readonly object _sync = new();

    private Socket? _socket;
    private SocketMessageTransport? _transport;
    private CancellationTokenSource? _connectionCancellation;
    private Task? _receiveLoop;
    private Task? _heartbeatLoop;
    private NetworkConnectionState _state = NetworkConnectionState.Disconnected;
    private Guid? _connectionId;
    private Guid? _pendingHeartbeatRequestId;
    private ConnectionStateChangedEvent? _latestStateEvent;
    private MessageReceivedEvent? _latestGameStateEvent;
    private string? _lastError;
    private int _connectStarted;
    private int _disposeStarted;

    public PacmanNetworkClient(PacmanNetworkClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
        _criticalEvents = Channel.CreateBounded<PacmanNetworkEvent>(new BoundedChannelOptions(
            options.EventQueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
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
                _connectionCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                    _lifetimeCancellation.Token);
            }

            SetState(NetworkConnectionState.Connected);
            CancellationToken connectionToken;

            lock (_sync)
            {
                connectionToken = _connectionCancellation.Token;
            }

            Task receiveLoop = ReceiveMessagesAsync(
                transport,
                connectionToken);
            Task heartbeatLoop = RunHeartbeatAsync(
                transport,
                connectionToken);

            lock (_sync)
            {
                _receiveLoop = receiveLoop;
                _heartbeatLoop = heartbeatLoop;
            }
        }
        catch (OperationCanceledException) when (
            cancellationToken.IsCancellationRequested
            || _lifetimeCancellation.IsCancellationRequested)
        {
            CloseConnectionResources();
            SetState(NetworkConnectionState.Disconnected);
            throw;
        }
        catch (ObjectDisposedException) when (_lifetimeCancellation.IsCancellationRequested)
        {
            CloseConnectionResources();
            SetState(NetworkConnectionState.Disconnected);
            throw new OperationCanceledException(_lifetimeCancellation.Token);
        }
        catch (SocketException) when (_lifetimeCancellation.IsCancellationRequested)
        {
            CloseConnectionResources();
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
            CloseConnectionResources();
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
        await SendCoreAsync(transport, message, sendCancellation.Token);
    }

    public bool TryReadEvent(out PacmanNetworkEvent? networkEvent)
    {
        lock (_sync)
        {
            if (_latestStateEvent is not null)
            {
                networkEvent = _latestStateEvent;
                _latestStateEvent = null;
                return true;
            }
        }

        if (_criticalEvents.Reader.TryRead(out networkEvent))
        {
            return true;
        }

        lock (_sync)
        {
            if (_latestGameStateEvent is not null)
            {
                networkEvent = _latestGameStateEvent;
                _latestGameStateEvent = null;
                return true;
            }

            if (_chatEvents.TryDequeue(out var chat))
            {
                networkEvent = chat;
                return true;
            }
        }

        networkEvent = null;
        return false;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
        {
            return;
        }

        _lifetimeCancellation.Cancel();
        StopConnection();

        if (Volatile.Read(ref _connectStarted) != 0)
        {
            await _connectFinished.Task;
        }

        Task? receiveLoop;
        Task? heartbeatLoop;

        lock (_sync)
        {
            receiveLoop = _receiveLoop;
            heartbeatLoop = _heartbeatLoop;
        }

        await Task.WhenAll(
            receiveLoop ?? Task.CompletedTask,
            heartbeatLoop ?? Task.CompletedTask);

        await _sendOperationLock.WaitAsync(CancellationToken.None);
        _sendOperationLock.Release();
        DisposeConnectionResources();
        SetState(NetworkConnectionState.Disconnected);
        _criticalEvents.Writer.TryComplete();
        _sendOperationLock.Dispose();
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

                if (message is PongMessage pong)
                {
                    AcknowledgeHeartbeat(pong.RequestId);
                }

                if (!PublishEvent(new MessageReceivedEvent(message)))
                {
                    SetState(
                        NetworkConnectionState.ConnectionError,
                        "The client event queue is full; the connection was closed safely.");
                    return;
                }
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
            StopConnection();
        }
    }

    private async Task RunHeartbeatAsync(
        SocketMessageTransport transport,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_options.HeartbeatInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (!TryBeginHeartbeat(out Guid requestId))
                {
                    continue;
                }

                await SendCoreAsync(
                    transport,
                    new PingMessage(requestId),
                    cancellationToken);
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
                or ObjectDisposedException)
        {
            SetState(NetworkConnectionState.ConnectionError, GetSafeErrorMessage(exception));
        }
        finally
        {
            StopConnection();
        }
    }

    private async ValueTask SendCoreAsync(
        SocketMessageTransport transport,
        ProtocolMessage message,
        CancellationToken cancellationToken)
    {
        await _sendOperationLock.WaitAsync(cancellationToken);

        try
        {
            await transport.SendAsync(message, cancellationToken);
        }
        finally
        {
            _sendOperationLock.Release();
        }
    }

    private bool TryBeginHeartbeat(out Guid requestId)
    {
        lock (_sync)
        {
            if (_pendingHeartbeatRequestId is not null
                || _state != NetworkConnectionState.Connected)
            {
                requestId = Guid.Empty;
                return false;
            }

            requestId = Guid.NewGuid();
            _pendingHeartbeatRequestId = requestId;
            return true;
        }
    }

    private void AcknowledgeHeartbeat(Guid requestId)
    {
        lock (_sync)
        {
            if (_pendingHeartbeatRequestId == requestId)
            {
                _pendingHeartbeatRequestId = null;
            }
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

    private void StopConnection()
    {
        Socket? socket;
        CancellationTokenSource? connectionCancellation;

        lock (_sync)
        {
            socket = _socket;
            _socket = null;
            connectionCancellation = _connectionCancellation;
        }

        connectionCancellation?.Cancel();
        socket?.Close();
        socket?.Dispose();
    }

    private void CloseConnectionResources()
    {
        StopConnection();
        DisposeConnectionResources();
    }

    private void DisposeConnectionResources()
    {
        SocketMessageTransport? transport;
        CancellationTokenSource? connectionCancellation;

        lock (_sync)
        {
            transport = _transport;
            connectionCancellation = _connectionCancellation;
            _transport = null;
            _connectionCancellation = null;
            _pendingHeartbeatRequestId = null;
        }

        transport?.Dispose();
        connectionCancellation?.Dispose();
    }

    private void SetState(NetworkConnectionState state, string? detail = null)
    {
        bool changed;

        lock (_sync)
        {
            changed = _state != state || detail is not null;
            _state = state;

            if (state is NetworkConnectionState.Connecting or NetworkConnectionState.Connected)
            {
                _lastError = null;
            }
            else if (detail is not null)
            {
                _lastError = detail;
            }
        }

        if (changed)
        {
            PublishEvent(new ConnectionStateChangedEvent(state, detail));
        }
    }

    private bool PublishEvent(PacmanNetworkEvent networkEvent)
    {
        lock (_sync)
        {
            if (networkEvent is ConnectionStateChangedEvent stateChanged)
            {
                _latestStateEvent = stateChanged;
                _chatEvents.Clear();
                return true;
            }

            if (networkEvent is MessageReceivedEvent received)
            {
                if (ClientChatController.IsChatEvent(received))
                {
                    if (_chatEvents.Count == ClientChatController.HistoryLimit)
                        _chatEvents.Dequeue();
                    _chatEvents.Enqueue(received);
                    return true;
                }

                if (received.Message is RoomCreatedMessage or RoomJoinedMessage or RoomLeftMessage or GameOverMessage)
                    _chatEvents.Clear();
            }

            if (networkEvent is MessageReceivedEvent { Message: GameStateMessage })
            {
                _latestGameStateEvent = (MessageReceivedEvent)networkEvent;
                return true;
            }
        }

        return _criticalEvents.Writer.TryWrite(networkEvent);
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
