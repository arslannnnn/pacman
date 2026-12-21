using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Pacman.GameLogic;
using Pacman.Shared;

namespace Pacman.Server;

public sealed class PacmanTcpServer : IAsyncDisposable
{
    private const int ListenBacklog = 128;
    private const int MaxClientNameLength = 64;

    public static TimeSpan DefaultHandshakeTimeout { get; } = TimeSpan.FromSeconds(5);

    public static TimeSpan DefaultIdleTimeout { get; } = TimeSpan.FromSeconds(60);

    private readonly IPAddress _address;
    private readonly int _port;
    private readonly TimeSpan _handshakeTimeout;
    private readonly TimeSpan _idleTimeout;
    private readonly Action<string>? _log;
    private readonly GameSessionCoordinator _coordinator;
    private readonly ConcurrentDictionary<Guid, ClientConnection> _connections = new();
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    private Socket? _listener;
    private CancellationTokenSource? _serverCancellation;
    private Task? _acceptLoop;
    private Task? _tickLoop;
    private Task? _snapshotLoop;
    private IPEndPoint? _localEndPoint;

    public PacmanTcpServer(
        IPAddress address,
        int port,
        Action<string>? log = null,
        MatchManager? matchManager = null,
        TimeSpan? handshakeTimeout = null,
        TimeSpan? idleTimeout = null,
        IMatchResultRepository? resultRepository = null,
        LeaderboardRepository? leaderboardRepository = null,
        AchievementRepository? achievementRepository = null)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (port is < 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), "Port must be in the range 0..65535.");
        }

        TimeSpan configuredHandshakeTimeout = handshakeTimeout ?? DefaultHandshakeTimeout;
        TimeSpan configuredIdleTimeout = idleTimeout ?? DefaultIdleTimeout;

        ValidateTimeout(configuredHandshakeTimeout, nameof(handshakeTimeout));
        ValidateTimeout(configuredIdleTimeout, nameof(idleTimeout));

        _address = address;
        _port = port;
        _handshakeTimeout = configuredHandshakeTimeout;
        _idleTimeout = configuredIdleTimeout;
        _log = log;
        _coordinator = new GameSessionCoordinator(
            matchManager,
            log: log,
            resultRepository: resultRepository,
            leaderboardRepository: leaderboardRepository,
            achievementRepository: achievementRepository);
    }

    public IPEndPoint? LocalEndPoint => _localEndPoint;

    public int ActiveConnectionCount => _connections.Count;

    public bool IsRunning => _listener is not null;

    public MatchManager MatchManager => _coordinator.MatchManager;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _lifecycleLock.WaitAsync(cancellationToken);

        try
        {
            if (_listener is not null)
            {
                throw new InvalidOperationException("Server is already running.");
            }

            var listener = new Socket(_address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);

            try
            {
                listener.Bind(new IPEndPoint(_address, _port));
                listener.Listen(ListenBacklog);
            }
            catch
            {
                listener.Dispose();
                throw;
            }

            _serverCancellation = new CancellationTokenSource();
            _listener = listener;
            _localEndPoint = (IPEndPoint)listener.LocalEndPoint!;
            _acceptLoop = AcceptConnectionsAsync(listener, _serverCancellation.Token);
            _tickLoop = RunTickLoopAsync(_serverCancellation.Token);
            _snapshotLoop = RunSnapshotLoopAsync(_serverCancellation.Token);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken);

        try
        {
            if (_listener is null)
            {
                return;
            }

            Socket listener = _listener;
            CancellationTokenSource serverCancellation = _serverCancellation!;
            Task acceptLoop = _acceptLoop!;
            Task tickLoop = _tickLoop!;
            Task snapshotLoop = _snapshotLoop!;

            _listener = null;
            _serverCancellation = null;
            _acceptLoop = null;
            _tickLoop = null;
            _snapshotLoop = null;

            serverCancellation.Cancel();
            listener.Dispose();

            // Once shutdown has started, complete cleanup even if the caller's token
            // is cancelled so that no active socket is left behind.
            await acceptLoop;

            ClientConnection[] activeConnections = _connections.Values.ToArray();

            foreach (ClientConnection connection in activeConnections)
            {
                connection.Close();
            }

            await Task.WhenAll(activeConnections.Select(connection => connection.ProcessingTask));

            await Task.WhenAll(tickLoop, snapshotLoop);

            serverCancellation.Dispose();
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
    }

    private async Task AcceptConnectionsAsync(Socket listener, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                Socket socket = await listener.AcceptAsync(cancellationToken);

                if (cancellationToken.IsCancellationRequested)
                {
                    socket.Dispose();
                    break;
                }

                var connection = new ClientConnection(Guid.NewGuid(), socket);
                _connections[connection.Id] = connection;
                connection.ProcessingTask = ProcessClientAsync(connection, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (SocketException exception)
            {
                _log?.Invoke($"Ошибка при приёме подключения: {exception.SocketErrorCode}.");

                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private async Task ProcessClientAsync(
        ClientConnection connection,
        CancellationToken cancellationToken)
    {
        try
        {
            ProtocolMessage? firstMessage;

            using (var handshakeCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                handshakeCancellation.CancelAfter(_handshakeTimeout);

                try
                {
                    firstMessage = await connection.Transport.ReceiveAsync(
                        handshakeCancellation.Token);
                }
                catch (OperationCanceledException) when (
                    handshakeCancellation.IsCancellationRequested
                    && !cancellationToken.IsCancellationRequested)
                {
                    _log?.Invoke(
                        $"Соединение {connection.Id} не завершило hello за {_handshakeTimeout}.");
                    return;
                }
            }

            if (firstMessage is null)
            {
                return;
            }

            if (firstMessage is not HelloMessage hello)
            {
                await connection.Transport.SendAsync(
                    new ErrorMessage(
                        ProtocolErrorCodes.ExpectedHello,
                        "The first message must be 'hello'."),
                    cancellationToken);
                return;
            }

            if (hello.ProtocolVersion != ProtocolConstants.CurrentVersion)
            {
                await connection.Transport.SendAsync(
                    new ErrorMessage(
                        ProtocolErrorCodes.IncompatibleProtocolVersion,
                        $"Server requires protocol version {ProtocolConstants.CurrentVersion}."),
                    cancellationToken);
                return;
            }

            if (string.IsNullOrWhiteSpace(hello.ClientName)
                || hello.ClientName.Length > MaxClientNameLength)
            {
                await connection.Transport.SendAsync(
                    new ErrorMessage(
                        ProtocolErrorCodes.InvalidClientName,
                        $"Client name must contain 1..{MaxClientNameLength} characters."),
                    cancellationToken);
                return;
            }

            connection.ClientName = hello.ClientName;
            connection.IsHandshakeComplete = true;
            // A registered session can immediately receive lobby broadcasts.
            await connection.Transport.SendAsync(
                new WelcomeMessage(ProtocolConstants.CurrentVersion, connection.Id),
                cancellationToken);

            _coordinator.RegisterConnection(
                connection.Id,
                connection.Transport,
                connection.Close,
                hello.ClientName);

            while (!cancellationToken.IsCancellationRequested)
            {
                ProtocolMessage? message;

                using (var idleCancellation =
                    CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    idleCancellation.CancelAfter(_idleTimeout);

                    try
                    {
                        message = await connection.Transport.ReceiveAsync(
                            idleCancellation.Token);
                    }
                    catch (OperationCanceledException) when (
                        idleCancellation.IsCancellationRequested
                        && !cancellationToken.IsCancellationRequested)
                    {
                        _log?.Invoke(
                            $"Соединение {connection.Id} не проявляло входящей активности {_idleTimeout}.");
                        return;
                    }
                }

                if (message is null)
                {
                    return;
                }

                if (message is PingMessage ping)
                {
                    await connection.Transport.SendAsync(
                        new PongMessage(ping.RequestId),
                        cancellationToken);
                }
                else
                {
                    await _coordinator.HandleMessageAsync(
                        connection.Id,
                        message,
                        cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _log?.Invoke($"Соединение {connection.Id} остановлено вместе с сервером.");
        }
        catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
        {
            _log?.Invoke($"Сокет соединения {connection.Id} закрыт при остановке сервера.");
        }
        catch (ProtocolException exception)
        {
            _log?.Invoke($"Ошибка протокола у соединения {connection.Id}: {exception.Message}");
            await TrySendProtocolErrorAsync(connection, cancellationToken);
        }
        catch (EndOfStreamException exception)
        {
            _log?.Invoke($"Неполный кадр от соединения {connection.Id}: {exception.Message}");
        }
        catch (SocketException exception)
        {
            _log?.Invoke($"Соединение {connection.Id} закрыто с ошибкой {exception.SocketErrorCode}.");
        }
        catch (IOException exception)
        {
            _log?.Invoke($"Ошибка ввода-вывода соединения {connection.Id}: {exception.Message}");
        }
        finally
        {
            await _coordinator.DisconnectAsync(connection.Id);
            _connections.TryRemove(connection.Id, out _);
            connection.Dispose();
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

    private async Task RunTickLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(GameEngine.TickDuration);

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                _coordinator.TickAll();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _log?.Invoke("Игровой цикл остановлен.");
        }
    }

    private async Task RunSnapshotLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await _coordinator.PublishSnapshotsAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _log?.Invoke("Рассылка игровых снимков остановлена.");
        }
    }

    private async Task TrySendProtocolErrorAsync(
        ClientConnection connection,
        CancellationToken cancellationToken)
    {
        try
        {
            await connection.Transport.SendAsync(
                new ErrorMessage(
                    ProtocolErrorCodes.InvalidMessage,
                    "The received frame or JSON message is invalid."),
                cancellationToken);
        }
        catch (Exception exception) when (
            exception is SocketException
                or IOException
                or ObjectDisposedException
                or OperationCanceledException)
        {
            _log?.Invoke(
                $"Не удалось отправить ошибку протокола соединению {connection.Id}: {exception.Message}");
        }
    }

    private sealed class ClientConnection : IDisposable
    {
        private int _closed;

        public ClientConnection(Guid id, Socket socket)
        {
            Id = id;
            Socket = socket;
            Transport = new SocketMessageTransport(socket);
        }

        public Guid Id { get; }

        public Socket Socket { get; }

        public SocketMessageTransport Transport { get; }

        public Task ProcessingTask { get; set; } = Task.CompletedTask;

        public string? ClientName { get; set; }

        public bool IsHandshakeComplete { get; set; }

        public void Close()
        {
            if (Interlocked.Exchange(ref _closed, 1) == 0)
            {
                Socket.Close();
            }
        }

        public void Dispose()
        {
            Close();
            Transport.Dispose();
            Socket.Dispose();
        }
    }
}
