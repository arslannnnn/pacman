using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class CharacterRenderDataTests
{
    private static readonly Guid PlayerOneId =
        Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid PlayerTwoId =
        Guid.Parse("20000000-0000-0000-0000-000000000002");

    [Fact]
    public void PlayerCenterMatchesGridCellCenter()
    {
        GameStateDto state = CreateState(
            players: [CreatePlayer(PlayerOneId, 2, 1, "right")]);

        MazeRenderData data = Prepare(state, new MazeViewport(0, 0, 500, 500));
        PlayerRenderData player = Assert.Single(data.Players);
        MazeRectangle cell = data.Layout.GetCellBounds(2, 1);

        AssertClose(cell.X + (cell.Width / 2f), player.Body.CenterX);
        AssertClose(cell.Y + (cell.Height / 2f), player.Body.CenterY);
        Assert.Equal("right", player.Direction);
    }

    [Fact]
    public void DifferentPlayerIdsReceiveStableColors()
    {
        GameStateDto state = CreateState(players:
        [
            CreatePlayer(PlayerOneId, 1, 1),
            CreatePlayer(PlayerTwoId, 3, 3),
        ]);

        Dictionary<Guid, GameEntityColor> colors = Prepare(state).Players
            .ToDictionary(player => player.PlayerId, player => player.Color);

        Assert.Equal(GameEntityColor.PlayerOneYellow, colors[PlayerOneId]);
        Assert.Equal(GameEntityColor.PlayerTwoSkyBlue, colors[PlayerTwoId]);
    }

    [Fact]
    public void PlayerPlacementDoesNotDependOnDtoOrder()
    {
        NetworkPlayerDto first = CreatePlayer(PlayerOneId, 1, 2);
        NetworkPlayerDto second = CreatePlayer(PlayerTwoId, 3, 4);
        MazeRenderData original = Prepare(CreateState(players: [first, second]));
        MazeRenderData reversed = Prepare(CreateState(players: [second, first]));

        Dictionary<Guid, PlayerRenderData> originalById = original.Players
            .ToDictionary(player => player.PlayerId);
        Dictionary<Guid, PlayerRenderData> reversedById = reversed.Players
            .ToDictionary(player => player.PlayerId);

        Assert.Equal(originalById[PlayerOneId], reversedById[PlayerOneId]);
        Assert.Equal(originalById[PlayerTwoId], reversedById[PlayerTwoId]);
    }

    [Fact]
    public void GhostColorsFollowStableGhostIds()
    {
        GameStateDto state = CreateState(ghosts:
        [
            CreateGhost(3, 3, 3),
            CreateGhost(1, 1, 1),
            CreateGhost(2, 2, 2),
        ]);

        Dictionary<int, GameEntityColor> colors = Prepare(state).Ghosts
            .ToDictionary(ghost => ghost.GhostId, ghost => ghost.Color);

        Assert.Equal(GameEntityColor.GhostRed, colors[1]);
        Assert.Equal(GameEntityColor.GhostPink, colors[2]);
        Assert.Equal(GameEntityColor.GhostOrange, colors[3]);
    }

    [Fact]
    public void GhostCenterMatchesGridCellCenter()
    {
        GameStateDto state = CreateState(ghosts: [CreateGhost(1, 4, 2)]);

        MazeRenderData data = Prepare(state, new MazeViewport(10, 20, 500, 400));
        GhostRenderData ghost = Assert.Single(data.Ghosts);
        MazeRectangle cell = data.Layout.GetCellBounds(4, 2);

        AssertClose(cell.X + (cell.Width / 2f), ghost.Body.CenterX);
        AssertClose(cell.Y + (cell.Height / 2f), ghost.Body.CenterY);
    }

    [Fact]
    public void CharacterSizesScaleWithCellSize()
    {
        GameStateDto state = CreateState(
            players: [CreatePlayer(PlayerOneId, 1, 1)],
            ghosts: [CreateGhost(1, 2, 2)]);

        MazeRenderData small = Prepare(state, new MazeViewport(0, 0, 250, 250));
        MazeRenderData large = Prepare(state, new MazeViewport(0, 0, 500, 500));

        AssertClose(small.Layout.CellSize * 2, large.Layout.CellSize);
        AssertClose(small.Players[0].Body.Radius * 2, large.Players[0].Body.Radius);
        AssertClose(small.Ghosts[0].Body.Radius * 2, large.Ghosts[0].Body.Radius);
    }

    [Fact]
    public void CharacterCoordinatesFollowChangedMapDimensions()
    {
        GameStateDto state = CreateState(
            width: 8,
            height: 12,
            players: [CreatePlayer(PlayerOneId, 3, 5)],
            ghosts: [CreateGhost(1, 6, 10)]);

        MazeRenderData data = Prepare(state, new MazeViewport(20, 30, 400, 600));
        MazeRectangle playerCell = data.Layout.GetCellBounds(3, 5);
        MazeRectangle ghostCell = data.Layout.GetCellBounds(6, 10);

        AssertClose(playerCell.X + (playerCell.Width / 2f), data.Players[0].Body.CenterX);
        AssertClose(playerCell.Y + (playerCell.Height / 2f), data.Players[0].Body.CenterY);
        AssertClose(ghostCell.X + (ghostCell.Width / 2f), data.Ghosts[0].Body.CenterX);
        AssertClose(ghostCell.Y + (ghostCell.Height / 2f), data.Ghosts[0].Body.CenterY);
    }

    [Fact]
    public void PlayerWithoutLivesIsNotPreparedForRendering()
    {
        GameStateDto state = CreateState(players:
        [
            CreatePlayer(PlayerOneId, 1, 1, lives: 0, isEliminated: true),
            CreatePlayer(PlayerTwoId, 3, 3),
        ]);

        PlayerRenderData activePlayer = Assert.Single(Prepare(state).Players);

        Assert.Equal(PlayerTwoId, activePlayer.PlayerId);
    }

    [Fact]
    public void NewServerStateProducesUpdatedPlayerPosition()
    {
        GameStateDto firstState = CreateState(
            players: [CreatePlayer(PlayerOneId, 1, 1)]);
        GameStateDto nextState = firstState with
        {
            SnapshotNumber = 2,
            Players = [CreatePlayer(PlayerOneId, 3, 1)],
        };

        PlayerRenderData first = Assert.Single(Prepare(firstState).Players);
        PlayerRenderData next = Assert.Single(Prepare(nextState).Players);

        Assert.NotEqual(first.Body.CenterX, next.Body.CenterX);
        AssertClose(next.Body.CenterY, first.Body.CenterY);
    }

    [Fact]
    public void PreparingRenderDataDoesNotModifyInputDto()
    {
        GridPointDto playerPosition = new(1, 2);
        GridPointDto ghostPosition = new(3, 4);
        NetworkPlayerDto player = new(PlayerOneId, playerPosition, "up", 40, 2, false);
        NetworkGhostDto ghost = new(1, ghostPosition, "left");
        NetworkPlayerDto[] players = [player];
        NetworkGhostDto[] ghosts = [ghost];
        GameStateDto state = CreateState(players: players, ghosts: ghosts);

        _ = Prepare(state);

        Assert.Same(players, state.Players);
        Assert.Same(ghosts, state.Ghosts);
        Assert.Same(player, state.Players[0]);
        Assert.Same(playerPosition, state.Players[0].Position);
        Assert.Equal(40, state.Players[0].Score);
        Assert.Same(ghost, state.Ghosts[0]);
        Assert.Same(ghostPosition, state.Ghosts[0].Position);
    }

    [Fact]
    public void MultipleGhostsMayShareOneCell()
    {
        GameStateDto state = CreateState(ghosts:
        [
            CreateGhost(1, 2, 2),
            CreateGhost(2, 2, 2),
            CreateGhost(3, 2, 2),
        ]);

        GhostRenderData[] ghosts = Prepare(state).Ghosts;

        Assert.Equal(3, ghosts.Length);
        Assert.All(ghosts, ghost => AssertClose(ghosts[0].Body.CenterX, ghost.Body.CenterX));
        Assert.All(ghosts, ghost => AssertClose(ghosts[0].Body.CenterY, ghost.Body.CenterY));
    }

    [Fact]
    public void InvalidCharacterCoordinatesAreIgnoredSafely()
    {
        NetworkPlayerDto invalidPlayer = CreatePlayer(PlayerOneId, -1, 2);
        NetworkGhostDto invalidGhost = CreateGhost(1, 99, 99);
        GameStateDto state = CreateState(
            players: [null!, invalidPlayer],
            ghosts: [invalidGhost, null!]);

        MazeRenderData data = Prepare(state);

        Assert.Empty(data.Players);
        Assert.Empty(data.Ghosts);
    }

    private static MazeRenderData Prepare(
        GameStateDto state,
        MazeViewport? viewport = null)
    {
        return Assert.IsType<MazeRenderData>(MazeLayoutCalculator.Prepare(
            state,
            viewport ?? new MazeViewport(0, 0, 500, 500)));
    }

    private static GameStateDto CreateState(
        int width = 5,
        int height = 5,
        NetworkPlayerDto[]? players = null,
        NetworkGhostDto[]? ghosts = null)
    {
        return new GameStateDto(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "running",
            1,
            width,
            height,
            [],
            players ?? [],
            ghosts ?? [],
            [],
            60_000,
            null);
    }

    private static NetworkPlayerDto CreatePlayer(
        Guid playerId,
        int x,
        int y,
        string direction = "none",
        int lives = 3,
        bool isEliminated = false)
    {
        return new NetworkPlayerDto(
            playerId,
            new GridPointDto(x, y),
            direction,
            0,
            lives,
            isEliminated);
    }

    private static NetworkGhostDto CreateGhost(int ghostId, int x, int y)
    {
        return new NetworkGhostDto(ghostId, new GridPointDto(x, y), "none");
    }

    private static void AssertClose(float expected, float actual)
    {
        Assert.InRange(actual, expected - 0.001f, expected + 0.001f);
    }
}
