using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class BoatCargoTests
{
    sealed class Crossing : IDisposable
    {
        public readonly Game Game;
        public readonly Player Player;
        public readonly Flag Castle, Near, Far;
        public readonly Serf Boat;
        public uint Middle => Game.Map.Position(22, 17);

        public Crossing()
        {
            var map = new Map(new MapGeometry(3), null);
            var generator = new FlatGrassMapGenerator(map);
            var tiles = generator.GetLandscape();
            for (uint x = 20; x < 24; x++)
            for (uint y = 14; y <= 19; y++)
                tiles[map.Position(x, y)].TypeUp = tiles[map.Position(x, y)].TypeDown = Map.Terrain.Water0;
            map.InitTiles(generator);
            Game = new Game(map);
            Player = Game.InsertPlayer(0, 0, 10);
            Player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            Game.CreateBuilding(0);
            Game.CreateFlag(0);
            Game.CreateSerf(0);
            Game.InitKnights();
            Assert.IsTrue(Game.BuildCastle(map.Position(16, 16), Player));
            Castle = Game.GetFlag(Game.GetPlayerInventories(Player).Single().Flag);
            Assert.IsTrue(Game.BuildFlag(map.Position(20, 17), Player));
            Assert.IsTrue(Game.BuildFlag(map.Position(24, 17), Player));
            Near = Game.GetFlagAtPosition(map.Position(20, 17));
            Far = Game.GetFlagAtPosition(map.Position(24, 17));
            Connect(Castle, Near);
            Connect(Near, Far);
            Assert.IsTrue(Near.IsWaterPath(Direction.Right));
            Until(Game, () => Near.CanFerry(Direction.Right));
            Boat = Game.Serfs.Single(s => s.SerfType == Serf.Type.Sailor);
        }

        public void Connect(Flag from, Flag to)
        {
            var road = new Road();
            road.Start(from.Position);
            for (uint p = from.Position; p != to.Position; p = Game.Map.MoveRight(p))
                road.Extend(Game.Map, Direction.Right);
            Assert.IsTrue(Game.BuildRoad(road, Player));
        }

        public void Load(Resource.Type good, Resource.Type other, uint? first = null, uint? second = null)
        {
            Assert.IsTrue(Far.DropResource(good, first ?? Castle.Index));
            if (other != Resource.Type.None) Assert.IsTrue(Far.DropResource(other, second ?? Castle.Index));
            Until(Game, () => Boat.Position == Middle && Boat.SerfState == Serf.State.Transporting &&
                Boat.TransportedResource != Resource.Type.None);
            Assert.IsNull(Boat.Passenger);
        }

        public void Dispose() => Game.Close();
    }

    static void Until(Game game, Func<bool> done)
    {
        for (int n = 0; n < 10000 && !done(); n++) game.Update();
        Assert.IsTrue(done());
    }

    static Game Reload(Game game)
    {
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        save.Position = 0;
        var copy = HeadlessGame.Load(save);
        copy.SetSpeed(game.GameSpeed);
        return copy;
    }

    [TestMethod, DataRow(Resource.Type.Beer), DataRow(Resource.Type.Wheat)]
    public void PairCrossesWaterAndReachesTheStoreAfterReload(Resource.Type good)
    {
        using var s = new Crossing();
        var stock = s.Castle.Building.Inventory;
        uint before = stock.GetCountOf(good);
        s.Load(good, good);
        Assert.IsTrue(s.Boat.CarriesPair);
        Assert.AreEqual(s.Castle.Index, s.Boat.WalkingDestination);
        Assert.AreEqual(s.Castle.Index, s.Boat.SecondDestination);
        Assert.AreEqual(0, s.Far.ResourceCount);
        if (Environment.GetEnvironmentVariable("WIMPELTAL_BOAT_PAIR") is { } folder)
        {
            Directory.CreateDirectory(folder);
            Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder, good + ".save"), s.Game));
        }
        var copy = Reload(s.Game);
        try
        {
            var boat = copy.GetSerf(s.Boat.Index);
            Assert.IsTrue(boat.CarriesPair);
            Assert.AreEqual(good, boat.SecondGood);
            Assert.AreEqual(s.Castle.Index, boat.SecondDestination);
            foreach (var game in new[] { s.Game, copy })
            {
                var store = game.GetInventory(stock.Index);
                Until(game, () => store.GetCountOf(good) >= before + 2);
                Assert.AreEqual(before + 2, store.GetCountOf(good));
                Assert.AreEqual(0u, game.GetSerf(s.Boat.Index).SecondLoad);
            }
        }
        finally { copy.Close(); }
    }

    [TestMethod]
    [DataRow(Resource.Type.Wheat, Resource.Type.Wheat, false)]
    [DataRow(Resource.Type.Beer, Resource.Type.Beer, false)]
    [DataRow(Resource.Type.Beer, Resource.Type.None, true)]
    [DataRow(Resource.Type.Wheat, Resource.Type.Beer, true)]
    [DataRow(Resource.Type.Stone, Resource.Type.Stone, true)]
    public void OldRulesSingleItemsAndMixedLoadsStaySingle(Resource.Type first, Resource.Type second, bool current)
    {
        using var s = new Crossing();
        s.Game.RulesV50 = current;
        s.Load(first, second);
        Assert.AreEqual(0u, s.Boat.SecondLoad);
        Assert.AreEqual(second == Resource.Type.None ? 0 : 1, s.Far.ResourceCount);
    }

    [TestMethod, DataRow(false, false), DataRow(false, true), DataRow(true, false), DataRow(true, true)]
    public void FerrySeparatesOrdersAndCancelsBothIfTheCrossingIsLost(bool localOnly, bool lost)
    {
        using var s = new Crossing();
        var mill = s.Game.PlaceBuilding(s.Game.Map.MoveUpLeft(s.Near.Position), Building.Type.Mill, s.Player);
        while (!mill.IsDone) mill.BuildProgress();
        mill.SerfRequestGranted(); // A miller already on his way cannot consume the first delivery immediately.
        mill.StockInit(0, Resource.Type.Wheat, 8);
        Assert.IsTrue(mill.AddRequestedResource(Resource.Type.Wheat, false));
        if (localOnly) Assert.IsTrue(mill.AddRequestedResource(Resource.Type.Wheat, false));
        var stock = s.Castle.Building.Inventory;
        // Keep the castle from dispatching its own wheat to the same mill.
        stock.GetAllResources()[Resource.Type.Wheat] = 0;
        uint first = localOnly ? s.Near.Index : s.Castle.Index;
        s.Load(Resource.Type.Wheat, Resource.Type.Wheat, first, s.Near.Index);
        Assert.IsTrue(s.Boat.CarriesPair);
        Assert.AreEqual(s.Near.Index, s.Boat.WalkingDestination);
        Assert.AreEqual(first, s.Boat.SecondDestination);
        if (lost)
        {
            Assert.IsTrue(s.Game.DemolishRoad(s.Middle, s.Player));
            Assert.AreEqual(Serf.State.LostSailor, s.Boat.SerfState);
            Assert.AreEqual(0u, s.Boat.SecondLoad);
            Assert.AreEqual(0u, mill.GetRequestedInStock(0));
            Assert.AreEqual(0u, mill.GetResourceCountInStock(0));
            return;
        }
        Until(s.Game, () => s.Boat.SerfState == Serf.State.Delivering);
        var copy = Reload(s.Game);
        try
        {
            foreach (var game in new[] { s.Game, copy })
            {
                var stop = game.GetBuilding(mill.Index);
                var boat = game.GetSerf(s.Boat.Index);
                Assert.AreEqual(Serf.State.Delivering, boat.SerfState);
                Assert.AreEqual(first, boat.SecondDestination);
                Until(game, () => stop.GetResourceCountInStock(0) != 0);
                Assert.AreEqual(localOnly ? 2u : 1u, stop.GetResourceCountInStock(0));
                Assert.AreEqual(0u, stop.GetRequestedInStock(0));
                Assert.AreEqual(0u, boat.SecondLoad);
                if (localOnly) continue;
                Assert.AreEqual(s.Castle.Index, boat.WalkingDestination);
                Until(game, () => game.GetInventory(stock.Index).GetCountOf(Resource.Type.Wheat) == 1);
            }
        }
        finally { copy.Close(); }
    }

    [TestMethod]
    public void APassengerHasTheBoatToHimselfEvenWithPairedFreightWaiting()
    {
        using var s = new Crossing();
        var map = s.Game.Map;
        for (uint x = 24; x <= 27; x++) map.SetOwner(map.Position(x, 17), s.Player.Index);
        Assert.IsTrue(s.Game.BuildFlag(map.Position(27, 17), s.Player));
        var island = s.Game.GetFlagAtPosition(map.Position(27, 17));
        s.Connect(s.Far, island);
        Until(s.Game, () => s.Near.HasPassenger(Direction.Right));
        Assert.IsTrue(s.Near.DropResource(Resource.Type.Beer, island.Index));
        Assert.IsTrue(s.Near.DropResource(Resource.Type.Beer, island.Index));
        Until(s.Game, () => s.Game.Serfs.Any(b => b.Passenger != null));
        var ferry = s.Game.Serfs.Single(b => b.Passenger != null);
        Assert.AreEqual(Resource.Type.None, ferry.TransportedResource);
        Assert.AreEqual(0u, ferry.SecondLoad);
        Assert.IsFalse(s.Game.CanDemolishRoad(s.Middle, s.Player));
        Until(s.Game, () => s.Far.FreeTransporterCount(Direction.Right) > 0);
    }

    [TestMethod]
    public void FullLandingKeepsSecondDestinationWhenSwappingForReturnCargo()
    {
        using var s = new Crossing();
        var stock = s.Castle.Building.Inventory;
        uint before = stock.GetCountOf(Resource.Type.Beer);
        s.Load(Resource.Type.Beer, Resource.Type.Beer);
        Assert.IsTrue(s.Boat.CarriesPair);
        for (int i = 0; i < 8; i++) Assert.IsTrue(s.Near.DropResource(Resource.Type.Stone, s.Far.Index));
        Until(s.Game, () => s.Boat.TransportedResource == Resource.Type.Stone);
        Assert.AreEqual(Resource.Type.Beer, s.Boat.SecondGood);
        Assert.AreEqual(s.Castle.Index, s.Boat.SecondDestination);
        var copy = Reload(s.Game);
        try
        {
            var boat = copy.GetSerf(s.Boat.Index);
            Assert.AreEqual(Resource.Type.Stone, boat.TransportedResource);
            Assert.AreEqual(Resource.Type.Beer, boat.SecondGood);
            Assert.AreEqual(s.Castle.Index, boat.SecondDestination);
            foreach (var game in new[] { s.Game, copy })
            {
                var store = game.GetInventory(stock.Index);
                Until(game, () => store.GetCountOf(Resource.Type.Beer) >= before + 2);
                Assert.AreEqual(before + 2, store.GetCountOf(Resource.Type.Beer));
                Assert.AreEqual(0u, game.GetSerf(s.Boat.Index).SecondLoad);
            }
        }
        finally { copy.Close(); }
    }
}
