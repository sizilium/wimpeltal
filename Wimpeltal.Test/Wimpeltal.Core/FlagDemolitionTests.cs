using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Linq;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class FlagDemolitionTests
{
    readonly Game game;
    readonly Player player;
    readonly Building site;
    readonly Flag flag;

    public FlagDemolitionTests()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        game = new Game(map);
        player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
        site = game.PlaceBuilding(map.Position(20, 16), Building.Type.Lumberjack, player);
        flag = game.GetFlag(site.FlagIndex);
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public void DeliveryDoesNotCountUntilTheBuilderUsesThePlank(bool used, bool modern)
    {
        game.RulesV48 = modern;
        var request = FlagDemolition.ForBuilding(site, player);
        Assert.IsTrue(site.AddRequestedResource(Resource.Type.Plank, false));
        Assert.IsTrue(site.RequestedResourceDelivered(Resource.Type.Plank));
        if (used) Assert.IsTrue(site.TryConsumeConstructionMaterial());
        Assert.IsTrue(request.Confirm(player));
        Assert.AreEqual(used || !modern, site.IsBurning);
        Assert.AreEqual(used || !modern, game.GetBuildingAtPosition(site.Position) != null);
        Assert.AreEqual(0u, player.GetIncompleteBuildingCount(site.BuildingType));
        if (modern && !used)
        {
            Assert.IsFalse(game.Map.HasPath(site.Position, Direction.DownRight));
            Assert.IsTrue(game.CanBuildBuilding(site.Position, site.BuildingType, player));
        }
    }

    [TestMethod]
    public void LevellingAnEmptyLargeSiteConsumesNoMaterial()
    {
        var large = game.PlaceBuilding(game.Map.Position(16, 20), Building.Type.Farm, player);
        Assert.IsTrue(large.IsLeveling);
        large.DoneLeveling();
        Assert.IsTrue(game.DemolishBuilding(large.Position, player));
        Assert.IsFalse(large.IsBurning);
        Assert.IsNull(game.GetBuildingAtPosition(large.Position));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ImmediateDemolitionRecallsTheDiggerFromTheNeighbouringTile(bool modern)
    {
        game.RulesV48 = modern;
        var map = game.Map;
        uint plot = map.Position(16, 20), slope = map.MoveRight(plot);
        for (uint tile = 0; tile < 7; ++tile) map.SetHeight(map.PositionAddSpirally(plot, tile), 1);
        map.SetHeight(slope, 2);
        var farm = game.PlaceBuilding(plot, Building.Type.Farm, player);
        var road = new Road();
        road.Start(map.MoveDownRight(plot));
        for (int i = 0; i < 4; ++i) road.Extend(map, Direction.Up);
        Assert.IsTrue(game.BuildRoad(road, player));
        for (int i = 0; i < 10000; ++i)
        {
            game.Update();
            if (game.GetSerfAtPosition(slope) is not { SerfState: Serf.State.Digging } digger) continue;
            Assert.AreSame(farm, digger.GetBuilding());
            Assert.IsTrue(FlagDemolition.ForBuilding(farm, player).Confirm(player));
            Assert.AreEqual(modern ? Serf.State.Lost : Serf.State.Digging, digger.SerfState);
            if (modern) Assert.IsTrue(game.BuildBuilding(plot, Building.Type.Lumberjack, player));
            for (int tick = 0; tick < 600; ++tick) game.Update();
            Assert.AreEqual(modern ? 2u : 1u, map.GetHeight(slope));
            return;
        }
        Assert.Fail("The digger never reached the slope.");
    }

    Flag Connect(Direction direction)
    {
        var road = new Road();
        road.Start(flag.Position);
        int length = direction == Direction.Left ? 4 : 2;
        for (int i = 0; i < length; i++) road.Extend(game.Map, direction);
        if (!game.Map.HasFlag(road.EndPosition)) Assert.IsTrue(game.BuildFlag(road.EndPosition, player));
        Assert.IsTrue(game.BuildRoad(road, player));
        return game.GetFlagAtPosition(road.EndPosition);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void IsolatedFlagGoesWithItsBuildingOnlyOnce(bool finished)
    {
        if (finished) while (!site.IsDone) site.BuildProgress();
        var request = FlagDemolition.ForBuilding(site, player);
        Assert.AreSame(flag, request.Flag);
        Assert.AreEqual(FlagDemolition.Effect.Remove, request.Action);
        Assert.IsFalse(site.IsBurning);
        Assert.AreSame(flag, game.GetFlagAtPosition(flag.Position));
        Assert.IsTrue(request.Confirm(player));
        Assert.AreEqual(finished, site.IsBurning);
        Assert.AreEqual(finished, game.GetBuildingAtPosition(site.Position) != null);
        Assert.IsNull(game.GetFlagAtPosition(flag.Position));
        Assert.AreEqual(0u, game.Map.Paths(flag.Position));
        Assert.IsFalse(request.Confirm(player));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SingleRoadKeepsItsTerminalFlag(bool finished)
    {
        if (finished) while (!site.IsDone) site.BuildProgress();
        var castle = Connect(Direction.Left);
        var road = flag.GetRoad(Direction.Left);
        var fromFlag = FlagDemolition.Prepare(flag, player);
        var fromBuilding = FlagDemolition.ForBuilding(site, player);
        Assert.AreEqual(FlagDemolition.Effect.Keep, fromBuilding.Action);
        Assert.AreEqual(fromBuilding.Action, fromFlag.Action);
        Assert.IsTrue((finished ? fromBuilding : fromFlag).Execute(player));
        Assert.AreEqual(finished, site.IsBurning);
        Assert.IsFalse(flag.HasBuilding);
        for (int i = 0; i < 2500; ++i) game.Update();
        Assert.AreSame(flag, game.GetFlagAtPosition(flag.Position));
        Assert.AreSame(castle, flag.GetOtherEndFlag(Direction.Left));
        Assert.AreSame(flag, castle.GetOtherEndFlag(Direction.Right));
        Assert.AreSame(road, flag.GetRoad(Direction.Left));
        Assert.AreEqual((uint)Direction.Left.ToPathConnectionFlag(), game.Map.Paths(flag.Position));
        for (uint x = 18; x <= 20; x++)
            Assert.AreEqual((uint)(Direction.Left.ToPathConnectionFlag() | Direction.Right.ToPathConnectionFlag()),
                game.Map.Paths(game.Map.Position(x, 17)));
    }

    [TestMethod]
    public void HistoricalAccessRoadOrderStillStopsAtTheNextFlag()
    {
        var castle = Connect(Direction.Left);
        Assert.IsNull(FlagDemolition.Prepare(castle, player));
        var request = FlagDemolition.Prepare(flag, player, legacyCommand: true);
        Assert.AreEqual(2u, (uint)request.Action);
        Assert.IsTrue(request.Confirm(player));
        Assert.IsNull(game.GetFlagAtPosition(flag.Position));
        Assert.AreSame(castle, game.GetFlagAtPosition(castle.Position));
        Assert.IsFalse(castle.HasPath(Direction.Right));
        Assert.IsTrue(castle.HasBuilding);
        for (uint x = 18; x <= 21; x++)
            Assert.AreEqual(0u, game.Map.Paths(game.Map.Position(x, 17)));
        for (int i = 0; i < 2500; ++i) game.Update();
    }

    [TestMethod]
    public void AThroughRoadRemainsConnected()
    {
        var left = Connect(Direction.Left);
        var right = Connect(Direction.Right);
        var request = FlagDemolition.ForBuilding(site, player);
        Assert.AreEqual(FlagDemolition.Effect.Merge, request.Action);
        Assert.IsTrue(request.Confirm(player));
        Assert.IsNull(game.GetFlagAtPosition(flag.Position));
        Assert.AreSame(right, left.GetOtherEndFlag(Direction.Right));
        Assert.AreSame(left, right.GetOtherEndFlag(Direction.Left));
        Assert.AreEqual(6u, left.GetRoad(Direction.Right).Length);
    }

    [TestMethod]
    public void ANewCarrierDuringConfirmationCannotOverflowTheMergedRoadCount()
    {
        var left = Connect(Direction.Left);
        var right = Connect(Direction.Right);
        // Simulate the two road counters at the four-bit storage boundary.
        left.SetRoadTransporters(Direction.Right, 8);
        flag.SetRoadTransporters(Direction.Left, 8);
        right.SetRoadTransporters(Direction.Left, 7);
        flag.SetRoadTransporters(Direction.Right, 7);
        var request = FlagDemolition.Prepare(flag, player);
        Assert.AreEqual(FlagDemolition.Effect.Merge, request.Action);

        right.SetRoadTransporters(Direction.Left, 8);
        Assert.AreEqual(FlagDemolition.Effect.Keep, FlagDemolition.Prepare(flag, player).Action);
        flag.SetRoadTransporters(Direction.Right, 8);
        Assert.IsTrue(request.Confirm(player));
        Assert.IsFalse(site.IsBurning);
        Assert.IsNull(game.GetBuildingAtPosition(site.Position));
        Assert.AreSame(flag, game.GetFlagAtPosition(flag.Position));
        Assert.AreSame(flag, left.GetOtherEndFlag(Direction.Right));
        Assert.AreSame(flag, right.GetOtherEndFlag(Direction.Left));
        Assert.AreEqual(8u, flag.FreeTransporterCount(Direction.Left));
        Assert.AreEqual(8u, flag.FreeTransporterCount(Direction.Right));
    }

    [TestMethod]
    public void ABranchKeepsAllRoadsAndItsFlag()
    {
        var left = Connect(Direction.Left);
        var right = Connect(Direction.Right);
        var down = Connect(Direction.Down);
        var request = FlagDemolition.Prepare(flag, player);
        Assert.AreEqual(FlagDemolition.Effect.Keep, request.Action);
        Assert.IsTrue(request.Confirm(player));
        Assert.IsFalse(flag.HasBuilding);
        Assert.AreSame(flag, game.GetFlagAtPosition(flag.Position));
        Assert.AreSame(left, flag.GetOtherEndFlag(Direction.Left));
        Assert.AreSame(right, flag.GetOtherEndFlag(Direction.Right));
        Assert.AreSame(down, flag.GetOtherEndFlag(Direction.Down));
    }

    [TestMethod]
    public void ADeliveryDuringConfirmationProtectsGoodsAndRoad()
    {
        var left = Connect(Direction.Left);
        Connect(Direction.Right);
        var request = FlagDemolition.Prepare(flag, player);
        Assert.AreEqual(FlagDemolition.Effect.Merge, request.Action);
        Assert.IsTrue(flag.DropResource(Resource.Type.Plank, 0));
        Assert.AreEqual(FlagDemolition.Effect.Keep, FlagDemolition.Prepare(flag, player).Action);
        Assert.IsTrue(request.Confirm(player));
        Assert.AreSame(flag, game.GetFlagAtPosition(flag.Position));
        Assert.AreEqual(1, flag.ResourceCount);
        Assert.AreSame(left, flag.GetOtherEndFlag(Direction.Left));
    }

    [TestMethod]
    public void CarrierAlreadyOnTheRoadKeepsTheLoadAndCanContinue()
    {
        var left = Connect(Direction.Left);
        Connect(Direction.Right);
        var road = flag.GetRoad(Direction.Left);
        for (int i = 0; i < 6000; ++i)
        {
            game.Update();
            var loaded = game.GetPlayerSerfs(player).FirstOrDefault(serf =>
                serf.SerfState == Serf.State.Transporting && serf.TransportedResource != Resource.Type.None &&
                !game.Map.HasFlag(serf.Position) && road.HasPosition(game.Map, serf.Position));
            if (loaded == null) continue;
            var cargo = loaded.TransportedResource;
            var request = FlagDemolition.Prepare(flag, player);
            Assert.AreEqual(FlagDemolition.Effect.Keep, request.Action);
            Assert.IsTrue(request.Confirm(player));
            Assert.AreSame(left, flag.GetOtherEndFlag(Direction.Left));
            Assert.AreEqual(cargo, loaded.TransportedResource);
            for (int j = 0; j < 2500; ++j) game.Update();
            return;
        }
        Assert.Fail("No construction material was carried to the site.");
    }

    [TestMethod]
    public void RebuiltRoadIsNotCoveredByTheOldConfirmation()
    {
        var left = Connect(Direction.Left);
        Connect(Direction.Right);
        var request = FlagDemolition.Prepare(flag, player);
        Assert.AreEqual(FlagDemolition.Effect.Merge, request.Action);
        Assert.IsTrue(game.DemolishRoad(game.Map.MoveLeft(flag.Position), player));
        Assert.AreSame(left, Connect(Direction.Left));
        Assert.IsTrue(request.Confirm(player));
        Assert.AreSame(left, flag.GetOtherEndFlag(Direction.Left));
        Assert.AreSame(flag, game.GetFlagAtPosition(flag.Position));
    }

    [TestMethod]
    public void RoadThroughForeignLandIsNotMerged()
    {
        var left = Connect(Direction.Left);
        Connect(Direction.Right);
        var request = FlagDemolition.Prepare(flag, player);
        Assert.AreEqual(FlagDemolition.Effect.Merge, request.Action);
        game.Map.SetOwner(game.Map.Position(19, 17), 1);
        Assert.IsTrue(request.Confirm(player));
        Assert.AreSame(left, flag.GetOtherEndFlag(Direction.Left));
        Assert.AreSame(flag, game.GetFlagAtPosition(flag.Position));
    }

    [TestMethod]
    public void LostOwnershipInvalidatesConfirmation()
    {
        var request = FlagDemolition.Prepare(flag, player);
        flag.Player = 1;
        Assert.IsFalse(request.Confirm(player));
        Assert.IsFalse(site.IsBurning);
        Assert.IsNull(FlagDemolition.Prepare(flag, player));
        Assert.AreSame(flag, game.GetFlagAtPosition(flag.Position));
    }

    [TestMethod]
    public void LegacyBuildingOnlyCommandLeavesTheFlag()
    {
        Assert.IsTrue(game.DemolishBuilding(site.Position, player));
        Assert.AreSame(flag, game.GetFlagAtPosition(flag.Position));
        Assert.IsFalse(flag.HasBuilding);
    }
}
