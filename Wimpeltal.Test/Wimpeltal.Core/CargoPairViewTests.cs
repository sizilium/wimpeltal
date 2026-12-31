using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class WarehouseRoutingTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(Resource.Type.Beer, "WIMPELTAL_BEER_PAIR")]
    [DataRow(Resource.Type.Wheat, "WIMPELTAL_WHEAT_PAIR")]
    public void CargoPairLeavesTheOccupiedFlagAtContactAndArrivesTogether(Resource.Type good, string variable)
    {
        // Centre browser replays on the road and keep the two ends in view.
        var castle = map.Position(15, 11);
        for (uint i = 0; i < 7; ++i) map.DeleteOwner(map.PositionAddSpirally(castle, i));
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(castle, player));
        var end = AddFlag(11, 12, 14);
        var source = AddFlag(12, 17, 14);
        var other = AddFlag(13, 20, 14);
        Connect(end, source, Direction.Right);
        Connect(source, other, Direction.Right);
        var inventory = FinishWarehouse(end).Inventory;
        end.SetHasInventory();
        end.SetAcceptsResources(true);
        var house = game.PlaceBuilding(map.MoveUpLeft(other.Position), Building.Type.Residence, player);
        Assert.IsNotNull(house);
        for (int i = 0; i < 32 && !house.IsDone; i++) house.BuildProgress();
        house.TrainingCarrier = 101;
        var worker = AddCarrier(101, map.MoveLeft(source.Position), Serf.State.Transporting,
            ("state.res", (int)Resource.Type.None), ("state.dest", 0), ("state.dir", (int)Direction.Left),
            ("state.dir1", 0), ("state.wait_counter", 0), ("carrier.training_stage", (int)CarrierStage.Trained),
            ("carrier.house", (int)house.Index), ("carrier.road_flag", (int)source.Index),
            ("carrier.road_end", (int)end.Index), ("carrier.road_direction", (int)Direction.Left),
            ("carrier.walk_remainder", 0));
        Assert.IsTrue(worker.IsAdvancedCarrier);
        var waiting = RoadWorker(102, source.Position, -6, 4000);
        end.Update();
        source.Update();
        other.Update();
        Assert.IsTrue(source.DropResource(good, end.Index));
        Assert.IsTrue(source.DropResource(good, end.Index));
        source.Update();
        game.SetSpeed(2);
        game.Update();
        Assert.AreEqual(Direction.Right, worker.FlagPickupDirection);
        if (Environment.GetEnvironmentVariable(variable) is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path, game));
        for (int i = 0; i < 300 && worker.Counter > Serf.PickupContactCounter; ++i)
        {
            Assert.IsFalse(worker.CarriesPair);
            Assert.AreEqual(2, source.ResourceCount);
            game.Update();
        }
        Assert.IsTrue(worker.CarriesPair);
        Assert.AreEqual(0, source.ResourceCount);
        Assert.IsTrue(worker.SecondPickupSlot >= 0 && worker.SecondPickupSlot != worker.FlagPickupSlot);
        using (var buffer = new System.IO.MemoryStream())
        {
            GameSave.Write(buffer, game);
            buffer.Position = 0;
            var copy = HeadlessGame.Load(buffer);
            try
            {
                var lifted = copy.GetSerf(worker.Index);
                Assert.AreEqual(worker.FlagPickupSlot, lifted.FlagPickupSlot);
                Assert.AreEqual(worker.SecondPickupSlot, lifted.SecondPickupSlot);
                Assert.AreEqual(good, lifted.SecondGood);
            }
            finally { copy.Close(); }
        }
        Assert.AreEqual(waiting.Index, map.GetSerfIndex(source.Position));
        for (int i = 0; i < 600 && worker.SerfState != Serf.State.Delivering; ++i)
        {
            Assert.IsTrue(worker.CarriesPair);
            game.Update();
        }
        Assert.AreEqual(Serf.State.Delivering, worker.SerfState);
        Assert.IsTrue(worker.CarriesPair);
        for (int i = 0; i < 200 && worker.CarriesPair; ++i) game.Update();
        Assert.AreEqual(2u, inventory.GetCountOf(good));
        Assert.IsFalse(worker.CarriesPair);
        Assert.AreEqual(Resource.Type.None, worker.TransportedResource);
        game.Close();
    }
}
