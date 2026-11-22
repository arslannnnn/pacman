using Pacman.Shared;

namespace Pacman.Tests;

public sealed class SocketMessageTransportTests
{
    [Fact]
    public async Task ReceiveAsync_ReassemblesFrameSplitAcrossSeveralReads()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var (client, server) = await SocketTestHelper.CreateConnectedSocketsAsync(timeout.Token);
        using (client)
        using (server)
        using (var transport = new SocketMessageTransport(server))
        {
            var expected = new HelloMessage(ProtocolConstants.CurrentVersion, "fragmented-client");
            byte[] frame = MessageFraming.CreateFrame(ProtocolSerializer.Serialize(expected));
            Task<ProtocolMessage?> receive = transport.ReceiveAsync(timeout.Token).AsTask();

            await SocketTestHelper.SendAllAsync(client, frame.AsMemory(0, 2), timeout.Token);
            await Task.Delay(20, timeout.Token);
            Assert.False(receive.IsCompleted);

            await SocketTestHelper.SendAllAsync(client, frame.AsMemory(2, 5), timeout.Token);
            await Task.Delay(20, timeout.Token);
            Assert.False(receive.IsCompleted);

            await SocketTestHelper.SendAllAsync(client, frame.AsMemory(7), timeout.Token);

            Assert.Equal(expected, await receive);
        }
    }

    [Fact]
    public async Task ReceiveAsync_ReturnsSeveralSequentialMessages()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var (client, server) = await SocketTestHelper.CreateConnectedSocketsAsync(timeout.Token);
        using (client)
        using (server)
        using (var transport = new SocketMessageTransport(server))
        {
            var first = new PingMessage(Guid.NewGuid());
            var second = new PingMessage(Guid.NewGuid());
            byte[] firstFrame = MessageFraming.CreateFrame(ProtocolSerializer.Serialize(first));
            byte[] secondFrame = MessageFraming.CreateFrame(ProtocolSerializer.Serialize(second));
            byte[] combined = new byte[firstFrame.Length + secondFrame.Length];
            firstFrame.CopyTo(combined, 0);
            secondFrame.CopyTo(combined, firstFrame.Length);

            await SocketTestHelper.SendAllAsync(client, combined, timeout.Token);

            Assert.Equal(first, await transport.ReceiveAsync(timeout.Token));
            Assert.Equal(second, await transport.ReceiveAsync(timeout.Token));
        }
    }

    [Fact]
    public async Task ReceiveAsync_RejectsOversizedLengthBeforeReadingBody()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var (client, server) = await SocketTestHelper.CreateConnectedSocketsAsync(timeout.Token);
        using (client)
        using (server)
        using (var transport = new SocketMessageTransport(server))
        {
            uint invalidLength = ProtocolConstants.MaxMessageSize + 1u;
            byte[] prefix =
            [
                (byte)(invalidLength >> 24),
                (byte)(invalidLength >> 16),
                (byte)(invalidLength >> 8),
                (byte)invalidLength,
            ];

            await SocketTestHelper.SendAllAsync(client, prefix, timeout.Token);

            await Assert.ThrowsAsync<ProtocolException>(
                async () => await transport.ReceiveAsync(timeout.Token));
        }
    }

    [Fact]
    public async Task SendAsync_SerializesConcurrentWritesIntoCompleteFrames()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var (client, server) = await SocketTestHelper.CreateConnectedSocketsAsync(timeout.Token);
        using (client)
        using (server)
        using (var sender = new SocketMessageTransport(client))
        using (var receiver = new SocketMessageTransport(server))
        {
            PingMessage[] expected = Enumerable.Range(0, 16)
                .Select(_ => new PingMessage(Guid.NewGuid()))
                .ToArray();

            Task[] sends = expected
                .Select(message => sender.SendAsync(message, timeout.Token).AsTask())
                .ToArray();

            await Task.WhenAll(sends);

            var receivedIds = new HashSet<Guid>();

            for (int index = 0; index < expected.Length; index++)
            {
                PingMessage message = Assert.IsType<PingMessage>(
                    await receiver.ReceiveAsync(timeout.Token));
                receivedIds.Add(message.RequestId);
            }

            Assert.True(expected.Select(message => message.RequestId).ToHashSet().SetEquals(receivedIds));
        }
    }
}
