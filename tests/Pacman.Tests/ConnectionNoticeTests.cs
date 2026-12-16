using Pacman.Client;

namespace Pacman.Tests;

public sealed class ConnectionNoticeTests
{
    private const string Address = "127.0.0.1:5000";

    [Theory]
    [InlineData(NetworkConnectionState.Connected)]
    [InlineData(NetworkConnectionState.Connecting)]
    public void HealthyOrConnectingStatesHideStaleError(NetworkConnectionState state) =>
        Assert.Null(ConnectionNoticeViewModel.Build(state, "The server closed the connection.", Address));

    [Theory]
    [InlineData("Connection to 127.0.0.1:5000 timed out.", "CONNECTION TIMED OUT")]
    [InlineData("Server 127.0.0.1:5000 did not complete the handshake in time.", "SERVER RESPONSE TIMED OUT")]
    [InlineData("Server protocol version 2 is incompatible with client version 1.", "VERSION MISMATCH")]
    [InlineData("The server sent an invalid protocol message.", "INVALID SERVER RESPONSE")]
    [InlineData("Expected welcome, but received 'ping'.", "INVALID SERVER RESPONSE")]
    [InlineData("The server closed the connection before sending welcome.", "CONNECTION CLOSED")]
    [InlineData("The client event queue is full; the connection was closed safely.", "CONNECTION INTERRUPTED")]
    public void KnownClientErrorsHaveSpecificExplanation(string detail, string title)
    {
        var notice = ConnectionNoticeViewModel.Build(NetworkConnectionState.ConnectionError, detail, Address)!;
        Assert.Equal(title, notice.Title);
        Assert.False(string.IsNullOrWhiteSpace(notice.Detail));
        Assert.False(string.IsNullOrWhiteSpace(notice.Hint));
        Assert.Contains("restart the client", ConnectionNoticeViewModel.RestartHint);
    }

    [Fact]
    public void RejectionDoesNotExposeArbitraryServerText()
    {
        const string privateDetail = "internal database path C:/private/data.db";
        var notice = ConnectionNoticeViewModel.Build(NetworkConnectionState.ConnectionError,
            "Server rejected the connection: " + privateDetail, Address)!;
        Assert.Equal("CONNECTION REJECTED", notice.Title);
        Assert.DoesNotContain(privateDetail, notice.ToString());
        Assert.Contains("player name", notice.Hint);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Could not communicate with the server.")]
    [InlineData("Unexpected exception at C:/private/data.db")]
    public void UnknownErrorsUseGenericGuidanceWithoutInventingCause(string? detail)
    {
        var notice = ConnectionNoticeViewModel.Build(NetworkConnectionState.ConnectionError, detail, Address)!;
        Assert.Equal("CONNECTION FAILED", notice.Title);
        Assert.DoesNotContain("private", notice.ToString());
        Assert.Contains("address", notice.Hint);
        Assert.DoesNotContain("refused", notice.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("The server closed the connection.")]
    public void DisconnectionHasRecoveryGuidance(string? detail)
    {
        var notice = ConnectionNoticeViewModel.Build(NetworkConnectionState.Disconnected, detail, Address)!;
        Assert.Equal("CONNECTION CLOSED", notice.Title);
        Assert.Contains("server is still running", notice.Hint);
    }

    [Theory]
    [InlineData(640)]
    [InlineData(800)]
    [InlineData(1280)]
    public void PanelFitsBetweenPlayerDetailsAndRoomList(int width)
    {
        var layout = ConnectionNoticeLayout.Create(width)!;
        Assert.True(layout.Panel.X >= 0 && layout.Panel.X + layout.Panel.Width <= width);
        Assert.True(layout.Panel.Y > 120 + UiStyle.BodySize);
        Assert.True(layout.Panel.Y + layout.Panel.Height < 320);
        Assert.True(layout.TextX > layout.Panel.X);
        Assert.True(layout.TextX + layout.TextWidth < layout.Panel.X + layout.Panel.Width);
        Assert.True(layout.TitleY + UiStyle.SmallSize < layout.DetailY);
        Assert.True(layout.DetailY + UiStyle.CaptionSize < layout.HintY);
        Assert.True(layout.HintY + UiStyle.CaptionSize < layout.RestartY);
        Assert.True(layout.RestartY + UiStyle.CaptionSize < layout.Panel.Y + layout.Panel.Height);
    }
}
