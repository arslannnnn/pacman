using Pacman.Client;

namespace Pacman.Tests;

public sealed class WaitingRoomViewModelTests
{
    private static readonly Guid RoomId = Guid.Parse("12345678-1111-2222-3333-444444444444");

    [Theory]
    [InlineData("waiting", true)]
    [InlineData("WAITING", true)]
    [InlineData("running", false)]
    [InlineData("finished", false)]
    [InlineData(null, false)]
    public void ScreenFollowsServerRoomStatus(string? status, bool visible)
    {
        var model = WaitingRoomViewModel.Build(NetworkConnectionState.Connected,
            RoomId, status, false, LobbyPendingAction.None, null);
        Assert.Equal(visible, model is not null);
    }

    [Theory]
    [InlineData(NetworkConnectionState.Disconnected)]
    [InlineData(NetworkConnectionState.Connecting)]
    [InlineData(NetworkConnectionState.ConnectionError)]
    public void ConnectionFailureCannotLeaveStaleWaitingScreen(NetworkConnectionState state)
    {
        Assert.Null(WaitingRoomViewModel.Build(state, RoomId, "waiting", false, LobbyPendingAction.None, null));
    }

    [Fact]
    public void MissingRoomOrFinalResultHidesWaitingScreen()
    {
        Assert.Null(WaitingRoomViewModel.Build(NetworkConnectionState.Connected, null, "waiting", false, LobbyPendingAction.None, null));
        Assert.Null(WaitingRoomViewModel.Build(NetworkConnectionState.Connected, RoomId, "waiting", true, LobbyPendingAction.None, null));
    }

    [Fact]
    public void RoomCodeMatchesLobbyAndDoesNotInventCountdown()
    {
        var model = Assert.IsType<WaitingRoomViewModel>(WaitingRoomViewModel.Build(
            NetworkConnectionState.Connected, RoomId, "waiting", false, LobbyPendingAction.None, "  "));
        Assert.Equal("12345678", model.RoomCode);
        Assert.Equal("Waiting for player two", model.Title);
        Assert.Contains("automatically", model.Detail);
        Assert.Null(model.Error);
    }

    [Fact]
    public void LeavingRemainsVisibleUntilServerConfirmsAndErrorsArePreserved()
    {
        var model = Assert.IsType<WaitingRoomViewModel>(WaitingRoomViewModel.Build(
            NetworkConnectionState.Connected, RoomId, "waiting", false, LobbyPendingAction.LeaveRoom, "Could not leave room."));
        Assert.Equal("Leaving room...", model.Title);
        Assert.Contains("server", model.Detail);
        Assert.Equal("Could not leave room.", model.Error);
    }
}
