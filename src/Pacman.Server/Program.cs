using Pacman.Server;

try
{
    ServerOptions options = ServerOptions.Parse(args);
    var scoreDatabase = new ScoreDatabase(options.DatabasePath);
    await scoreDatabase.InitializeAsync();
    Console.WriteLine($"SQLite-база Top-Scores готова: {scoreDatabase.DatabasePath}");
    using var resultRepository = new MatchResultRepository(scoreDatabase);
    var leaderboardRepository = new LeaderboardRepository(scoreDatabase);
    await using var server = new PacmanTcpServer(
        options.Address,
        options.Port,
        Console.WriteLine,
        resultRepository: resultRepository,
        leaderboardRepository: leaderboardRepository,
        achievementRepository: new AchievementRepository(scoreDatabase));
    using var shutdown = new CancellationTokenSource();

    ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        shutdown.Cancel();
    };

    Console.CancelKeyPress += cancelHandler;

    try
    {
        await server.StartAsync(shutdown.Token);
        Console.WriteLine($"Pacman.Server готов и слушает {server.LocalEndPoint}.");
        Console.WriteLine("Для остановки нажмите Ctrl+C.");
        await Task.Delay(Timeout.InfiniteTimeSpan, shutdown.Token);
    }
    catch (System.Net.Sockets.SocketException ex)
        when (ex.SocketErrorCode == System.Net.Sockets.SocketError.AddressAlreadyInUse)
    {
        Console.Error.WriteLine($"Порт {options.Port} занят. Выберите другой порт для сервера.");
        return 1;
    }
    catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
    {
        Console.WriteLine("Получен запрос на остановку сервера.");
    }
    finally
    {
        Console.CancelKeyPress -= cancelHandler;
        await server.StopAsync();
    }

    return 0;
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    Console.Error.WriteLine(
        "Использование: dotnet run --project src/Pacman.Server -- "
        + "[--address 127.0.0.1] [--port 5000] [--database data/pacman.db]");
    return 1;
}
catch (ScoreDatabaseException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}
