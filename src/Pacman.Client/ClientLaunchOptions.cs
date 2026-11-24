using System.Globalization;
using Pacman.Shared;

namespace Pacman.Client;

public sealed record ClientLaunchOptions(string Host, int Port, string ClientName)
{
    public static ClientLaunchOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string host = ProtocolConstants.DefaultServerAddress;
        int port = ProtocolConstants.DefaultServerPort;
        string clientName = "PlayerOne";

        for (int index = 0; index < args.Length; index++)
        {
            string argument = args[index];

            if (argument == "--host")
            {
                host = ReadValue(args, ref index, argument);
            }
            else if (argument.StartsWith("--host=", StringComparison.Ordinal))
            {
                host = argument["--host=".Length..];
            }
            else if (argument == "--port")
            {
                port = ParsePort(ReadValue(args, ref index, argument));
            }
            else if (argument.StartsWith("--port=", StringComparison.Ordinal))
            {
                port = ParsePort(argument["--port=".Length..]);
            }
            else if (argument == "--name")
            {
                clientName = ReadValue(args, ref index, argument);
            }
            else if (argument.StartsWith("--name=", StringComparison.Ordinal))
            {
                clientName = argument["--name=".Length..];
            }
            else
            {
                throw new ArgumentException($"Неизвестный аргумент клиента: {argument}");
            }
        }

        var networkOptions = new PacmanNetworkClientOptions(host, port, clientName);
        networkOptions.Validate();
        return new ClientLaunchOptions(host, port, clientName);
    }

    private static string ReadValue(string[] args, ref int index, string option)
    {
        index++;

        if (index >= args.Length)
        {
            throw new ArgumentException($"Для параметра {option} не указано значение.");
        }

        return args[index];
    }

    private static int ParsePort(string value)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int port)
            || port is < 1 or > 65535)
        {
            throw new ArgumentException($"Порт должен быть целым числом от 1 до 65535: {value}");
        }

        return port;
    }
}
