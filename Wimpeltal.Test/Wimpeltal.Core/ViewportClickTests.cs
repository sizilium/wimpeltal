using Wimpeltal.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class ViewportClickTests
{
    static (Game Game, Player Local, Player Enemy) CreatePlayers()
    {
        var terrain = new Map(new MapGeometry(3), null);
        terrain.InitTiles(new FlatGrassMapGenerator(terrain));
        var game = new Game(terrain);
        game.CreateFlag(0);
        game.CreateBuilding(0);
        return (game, game.InsertPlayer(0, 0, 0), game.InsertPlayer(1, 0, 0));
    }

    [TestMethod]
    public void MapMessagesIncludeTheCastleButExcludeGlobalRemindersAndMissingLocations()
    {
        foreach (var kind in new[] { Notification.Type.UnderAttack, Notification.Type.NewStock, Notification.Type.MineEmpty,
            Notification.Type.EmergencyActive, Notification.Type.EmergencyNeutral, Notification.Type.PlayerRejoined })
        {
            var message = new Notification { NotificationType = kind, Position = 0 };
            Assert.IsTrue(message.HasLocation);
            message.Position = Global.INVALID_MAPPOS;
            Assert.IsFalse(message.HasLocation);
        }
        Assert.IsFalse(new Notification { NotificationType = Notification.Type.OneHourSinceSave }.HasLocation);
        Assert.IsFalse(new Notification { NotificationType = Notification.Type.CallToMenu }.HasLocation);
    }

    [TestMethod]
    public void PrimaryClickPreparesOnlyOccupiedEnemyFrontPostsAndKeepsOwnMenus()
    {
        var (game, local, enemy) = CreatePlayers();
        var map = game.Map;
        var post = game.PlaceBuilding(map.Position(20, 20), Building.Type.Hut, enemy);
        Assert.AreEqual(PopupBox.Type.OrderedBld, Click(enemy));
        Assert.AreEqual(PopupBox.Type.None, Click(local));
        while (!post.IsDone)
            post.BuildProgress();
        Assert.AreEqual(PopupBox.Type.Defenders, Click(enemy));
        Assert.AreEqual(PopupBox.Type.None, Click(local));
        post.SetOccupied();
        Assert.AreEqual(PopupBox.Type.None, Click(local));
        map.SetOwner(map.PositionAddSpirally(post.Position, 31), local.Index);
        post.UpdateMilitaryFlagState();

        Assert.AreEqual(PopupBox.Type.StartAttack, Click(local));
        Assert.AreEqual((int)post.Index, local.BuildingToAttack);
        Assert.AreEqual(0, local.TotalKnightsAttacking);
        Assert.AreEqual(PopupBox.Type.Defenders, Viewport.BuildingMenu(local, post, Viewer.Access.Spectator, false));
        var mill = game.PlaceBuilding(map.Position(30, 30), Building.Type.Mill, enemy);
        while (!mill.IsDone)
            mill.BuildProgress();
        Assert.AreEqual(PopupBox.Type.None, Viewport.BuildingMenu(local, mill, Viewer.Access.Player, false));
        Assert.AreEqual(PopupBox.Type.BuildingStock, Viewport.BuildingMenu(enemy, mill, Viewer.Access.Player, false));

        PopupBox.Type Click(Player viewer) => Viewport.BuildingMenu(viewer, post, Viewer.Access.Player, false);
    }

    [TestMethod]
    public void WaterRoadShowsACrossAtEmptyShoreButCanDockAtAFlag()
    {
        var (game, player, _) = CreatePlayers();
        var map = game.Map;
        uint middle = map.Position(0, 10), start = map.MoveLeft(middle), bank = map.MoveRight(middle);
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        tiles[middle].TypeUp = tiles[middle].TypeDown = Map.Terrain.Water2;
        uint back = map.MoveUpLeft(middle);
        tiles[back].TypeUp = tiles[back].TypeDown = Map.Terrain.Water2;
        tiles[start].TypeDown = tiles[map.MoveUp(middle)].TypeUp = Map.Terrain.Water2;
        map.InitTiles(generator);
        foreach (var tile in map.Geometry) map.SetOwner(tile, player.Index);
        Assert.IsTrue(map.IsInWater(middle));
        Assert.IsFalse(map.IsInWater(bank));
        Assert.IsTrue(game.BuildFlag(start, player));
        var road = new Road();
        road.Start(start);
        Assert.AreEqual(38u, Interface.RoadDirectionMarker(map, road, Direction.Right, player));
        road.Extend(map, Direction.Right);
        Assert.IsTrue(map.IsRoadSegmentValid(middle, Direction.Right, true));
        Assert.IsFalse(map.IsRoadSegmentValid(middle, Direction.Right));
        Assert.AreEqual(43u, Interface.RoadDirectionMarker(map, road, Direction.Right, player));
        Assert.AreEqual(44u, Interface.RoadDirectionMarker(map, road, Direction.Left, player));
        Assert.IsTrue(game.BuildFlag(bank, player));
        Assert.AreEqual(38u, Interface.RoadDirectionMarker(map, road, Direction.Right, player));
        road.Extend(map, Direction.Right);
        Assert.IsTrue(game.BuildRoad(road, player, true));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ShorelineMarkerRejectsChangingSurfaceMidRoad(bool waterFirst)
    {
        var (game, player, _) = CreatePlayers();
        var map = game.Map;
        uint coast = map.Position(10, 10);
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        tiles[coast].TypeDown = tiles[map.MoveUp(coast)].TypeUp = Map.Terrain.Water2;
        map.InitTiles(generator);
        foreach (var tile in map.Geometry) map.SetOwner(tile, player.Index);
        var direction = waterFirst ? Direction.Left : Direction.Right;
        var road = new Road();
        road.Start(map.Move(coast, direction.Reverse()));
        Assert.IsTrue(game.BuildFlag(road.StartPosition, player));
        Assert.IsTrue(game.BuildFlag(map.Move(coast, direction), player));
        road.Extend(map, direction);
        Assert.IsTrue(map.IsRoadSegmentValid(coast, direction));
        Assert.AreEqual(43u, Interface.RoadDirectionMarker(map, road, direction, player));
        Assert.AreEqual(44u, Interface.RoadDirectionMarker(map, road, direction.Reverse(), player));
        road.Extend(map, direction);
        Assert.IsFalse(game.BuildRoad(road, player, true));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    public void SingleClickCompletesJunctionAndPreservesBothBranches(int traced)
    {
        var (game, local, _) = CreatePlayers();
        var map = game.Map;
        foreach (uint position in map.Geometry) map.SetOwner(position, local.Index);
        uint left = map.Position(8, 10), right = map.Position(14, 10);
        uint start = map.Position(11, 14), end = map.Position(11, 10);
        foreach (var pos in new[] { left, right, start }) Assert.IsTrue(game.BuildFlag(pos, local));
        var trunk = Pathfinder.FindShortestPath(map, left, right, endThere: true);
        Assert.IsTrue(game.BuildRoad(trunk, local));
        var road = new Road();
        road.Start(start);
        for (int i = 0; i < traced; i++) road.Extend(map, Direction.Up);
        Assert.IsNull(Viewport.FindRoadRoute(local, road, map.MoveRight(left)));
        if (traced == 3)
        {
            Assert.IsTrue(map.CanRoadEndOnExistingRoad(road.EndPosition, Direction.Up, local.Index));
            Assert.AreEqual(38u, Interface.RoadDirectionMarker(map, road, Direction.Up, local));
            road.Extend(map, Direction.Up);
        }
        else
        {
            var route = Viewport.FindRoadRoute(local, road, end);
            Assert.AreEqual(4u, route.Length);
            Assert.IsTrue(road.Extend(map, route));
        }
        map.SetOwner(map.MoveDown(end), 1);
        Assert.IsFalse(game.BuildRoad(road, local, true, splitAtEnd: true));
        Assert.IsFalse(map.HasFlag(end));
        Assert.AreSame(trunk, game.GetFlagAtPosition(left).GetRoad(Direction.Right));
        map.SetOwner(map.MoveDown(end), local.Index);
        Assert.IsTrue(game.BuildRoad(road, local, true, splitAtEnd: true));
        var branch = game.GetFlagAtPosition(end);
        Assert.AreEqual(left, branch.GetOtherEndFlag(Direction.Left).Position);
        Assert.AreEqual(right, branch.GetOtherEndFlag(Direction.Right).Position);
        Assert.AreEqual(start, branch.GetOtherEndFlag(Direction.Down).Position);
        Assert.IsFalse(game.BuildRoad(road, local, true, splitAtEnd: true));
    }

    [TestMethod, DataRow(0), DataRow(1)]
    public void DistantFlagUsesTrunkInsteadOfGoingAroundIt(int traced)
    {
        var (game, player, _) = CreatePlayers();
        var map = game.Map;
        foreach (var tile in map.Geometry) map.SetOwner(tile, player.Index);
        uint start = map.Position(17, 17), target = map.Position(14, 7), fork = map.Position(14, 13);
        uint left = map.Position(5, 13), right = map.Position(23, 13);
        foreach (uint tile in new[] { start, target, fork, left, right })
            Assert.IsTrue(game.BuildFlag(tile, player));
        foreach (uint tile in new[] { left, right, target })
            Assert.IsTrue(game.BuildRoad(Pathfinder.FindShortestPath(map, fork, tile, endThere:true), player));

        var road = new Road();
        road.Start(start);
        if (traced != 0) road.Extend(map, Direction.Up);
        var direct = Pathfinder.FindShortestPath(map, road.EndPosition, target, road, endThere:true);
        var branch = Viewport.FindRoadRoute(player, road, target);
        Assert.IsTrue(branch.Valid);
        Assert.IsTrue(branch.Length <= 4 - traced);
        Assert.IsTrue(!direct.Valid || direct.Length > branch.Length + 6);
        Assert.AreEqual((uint)traced, road.Length);
        Assert.IsTrue(game.CanBuildFlag(branch.EndPosition, player));
        Assert.IsTrue(road.Extend(map, branch));
        Assert.IsTrue(game.BuildRoad(road, player, true, splitAtEnd:true));
        Assert.IsNotNull(Pathfinder.FindShortestRoad(map, game.GetFlagAtPosition(start),
            game.GetFlagAtPosition(target), out _));
    }

    [TestMethod]
    public void NearbyUnconnectedTrunkDoesNotReplaceTheSelectedFlag()
    {
        var (game, player, _) = CreatePlayers();
        var map = game.Map;
        foreach (var tile in map.Geometry) map.SetOwner(tile, player.Index);
        uint start = map.Position(12, 14), target = map.Position(12, 9);
        uint left = map.Position(8, 12), right = map.Position(16, 12);
        foreach (uint tile in new[] { start, target, left, right })
            Assert.IsTrue(game.BuildFlag(tile, player));
        Assert.IsTrue(game.BuildRoad(Pathfinder.FindShortestPath(map, left, right, endThere:true), player));
        var road = new Road();
        road.Start(start);
        var route = Viewport.FindRoadRoute(player, road, target);
        Assert.IsTrue(route.Valid);
        Assert.AreEqual(target, route.EndPosition);
        Assert.IsTrue(game.BuildRoad(route, player, true));
    }

    [TestMethod]
    public void RoadClickDoesNotRouteToForeignFlagsOrEmptyGround()
    {
        var (game, local, enemy) = CreatePlayers();
        var map = game.Map;
        foreach (uint position in map.Geometry)
            map.SetOwner(position, local.Index);
        uint start = map.Position(10, 10), target = map.Position(15, 10), foreign = map.Position(15, 14);
        Assert.IsTrue(game.PlaceFlag(start, local));
        Assert.IsTrue(game.PlaceFlag(target, local));
        Assert.IsTrue(game.PlaceFlag(foreign, enemy));
        var road = new Road();
        road.Start(start);
        road.Extend(map, Direction.Right);
        Assert.IsNull(Viewport.FindRoadRoute(local, road, start));
        Assert.IsNull(Viewport.FindRoadRoute(local, road, foreign));
        Assert.IsNull(Viewport.FindRoadRoute(local, road, map.Position(14, 10)));
        var route = Viewport.FindRoadRoute(local, road, target);
        Assert.AreEqual(4u, route.Length);
        Assert.AreEqual(target, route.EndPosition);
        Assert.AreEqual(1u, road.Length);
    }
}
