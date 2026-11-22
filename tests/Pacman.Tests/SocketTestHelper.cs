using System.Net;
using System.Net.Sockets;

namespace Pacman.Tests;

internal static class SocketTestHelper
{
    public static async Task<(Socket Client, Socket Server)> CreateConnectedSocketsAsync(
        CancellationToken cancellationToken)
    {
        using var listener = new Socket(
            AddressFamily.InterNetwork,
            SocketType.Stream,
            ProtocolType.Tcp);

        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);

        var client = new Socket(
            AddressFamily.InterNetwork,
            SocketType.Stream,
            ProtocolType.Tcp);

        try
        {
            ValueTask<Socket> accept = listener.AcceptAsync(cancellationToken);
            await client.ConnectAsync((IPEndPoint)listener.LocalEndPoint!, cancellationToken);
            Socket server = await accept;
            return (client, server);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public static async Task SendAllAsync(
        Socket socket,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken)
    {
        int sentBytes = 0;

        while (sentBytes < data.Length)
        {
            int sent = await socket.SendAsync(
                data[sentBytes..],
                SocketFlags.None,
                cancellationToken);

            if (sent == 0)
            {
                throw new IOException("Socket closed before all test data was sent.");
            }

            sentBytes += sent;
        }
    }
}
