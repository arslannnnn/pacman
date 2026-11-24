using System.Globalization;
using System.Net;
using Pacman.Shared;

namespace Pacman.Server;

public sealed record ServerOptions(
    IPAddress Address,
    int Port,
    string DatabasePath = "data/pacman.db")
{
    public static ServerOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        IPAddress address = IPAddress.Parse(ProtocolConstants.DefaultServerAddress);
        int port = ProtocolConstants.DefaultServerPort;
        string databasePath = "data/pacman.db";

        for (int index = 0; index < args.Length; index++)
        {
            string argument = args[index];

            if (argument == "--address")
            {
                address = ParseAddress(ReadValue(args, ref index, argument));
            }
            else if (argument.StartsWith("--address=", StringComparison.Ordinal))
            {
                address = ParseAddress(argument["--address=".Length..]);
            }
            else if (argument == "--port")
            {
                port = ParsePort(ReadValue(args, ref index, argument));
            }
            else if (argument.StartsWith("--port=", StringComparison.Ordinal))
            {
                port = ParsePort(argument["--port=".Length..]);
            }
            else if (argument == "--database")
            {
                databasePath = ParseDatabasePath(ReadValue(args, ref index, argument));
            }
            else if (argument.StartsWith("--database=", StringComparison.Ordinal))
            {
                databasePath = ParseDatabasePath(argument["--database=".Length..]);
            }
            else
            {
                throw new ArgumentException($"Неизвестный аргумент сервера: {argument}");
            }
        }

        return new ServerOptions(address, port, databasePath);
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

    private static IPAddress ParseAddress(string value)
    {
        if (!IPAddress.TryParse(value, out IPAddress? address))
        {
            throw new ArgumentException($"Некорректный IP-адрес: {value}");
        }

        return address;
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

    private static string ParseDatabasePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Путь к базе данных не может быть пустым.");
        }

        return value;
    }
}
