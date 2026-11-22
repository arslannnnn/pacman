using Pacman.Server;

try
{
    ServerOptions options = ServerOptions.Parse(args);
    await using var server = new PacmanTcpServer(options.Address, options.Port, Console.WriteLine);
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
        "Использование: dotnet run --project src/Pacman.Server -- [--address 127.0.0.1] [--port 5000]");
    return 1;
}
