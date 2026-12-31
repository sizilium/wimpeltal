using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class EmergencyFuelTests
{
    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void ConnectedSmelterOrdersOnlyOneBatchOfWoodWhenEnabled(bool planks, bool ai)
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        game.CreateBuilding(0);
        game.CreateFlag(0);
        game.CreateSerf(0);
        var player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(32, 32), player));
        var inventory = game.GetPlayerInventories(player).Single();
        inventory.SetCountOf(Resource.Type.Coal, 0);
        inventory.SetCountOf(Resource.Type.IronOre, 1);
        var source = planks ? Resource.Type.Plank : Resource.Type.Lumber;
        inventory.SetCountOf(Resource.Type.Lumber, planks ? 0u : 6u);
        inventory.SetCountOf(Resource.Type.Plank, planks ? 7u : 3u);
        inventory.SetCountOf(Resource.Type.Steel, 0);
        var b = game.PlaceBuilding(map.Position(36, 32), Building.Type.SteelSmelter, player);
        while (!b.IsDone) b.BuildProgress();
        var road = new Road();
        var from = game.GetFlag(inventory.Flag).Position;
        road.Start(from);
        for (var pos = from; pos != game.GetFlag(b.FlagIndex).Position; pos = map.MoveRight(pos))
            road.Extend(map, Direction.Right);
        Assert.IsTrue(game.BuildRoad(road, player));
        while (game.GameTime < 150) game.Update();
        Assert.AreEqual(planks ? 7u : 6u, inventory.GetCountOf(source));
        Assert.AreEqual(1u, b.GetResourceCountInStock(1));
        if (!ai && !planks && Environment.GetEnvironmentVariable("WIMPELTAL_FUEL_SAVE") is string save)
            Assert.IsTrue(GameStore.Instance.Save(save, game));
        if (ai)
        {
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
            inventory.SetCountOf(Resource.Type.Plank, planks ? 16u : 12u);
            Assert.IsTrue(player.CanSpareFuel(source));
            Assert.AreEqual(planks, player.CanSpareFuel(Resource.Type.Plank));
            // Coal in a disconnected warehouse must not block this smelter.
            var isolated = game.CreateInventory(123);
            isolated.Player = player.Index;
            isolated.SetCountOf(Resource.Type.Coal, 1);
            b.Update(game.Tick);
            Assert.IsTrue(b.WoodFuel);
            isolated.SetCountOf(Resource.Type.Coal, 0);
        }
        else Assert.IsTrue(b.SetWoodFuel(true));
        while (game.GameTime < 590) game.Update();
        Assert.AreEqual(planks ? (ai ? 12u : 3u) : 2u, inventory.GetCountOf(source));
        Assert.AreEqual(1u, player.RecentProduction(Resource.Type.Steel));
        if (ai)
        {
            inventory.SetCountOf(Resource.Type.Coal, 10);
            while (game.GameTime < 650) game.Update();
            Assert.IsFalse(b.WoodFuel);
        }
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void BackupFuelNeedsFourDeliveredGoodsAndPrefersCoal()
    {
        foreach (var kind in new[] { Building.Type.SteelSmelter, Building.Type.GoldSmelter, Building.Type.WeaponSmith })
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map);
            game.CreateBuilding(0);
            game.CreateFlag(0);
            game.CreateSerf(0);
            var player = game.InsertPlayer(0, 0, 10);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
            var b = game.PlaceBuilding(map.Position(20, 16), kind, player);
            Assert.IsFalse(b.SetWoodFuel(true));
            while (!b.IsDone) b.BuildProgress();
            b.StockInit(0, Resource.Type.Coal, 8);
            b.StockInit(1, kind == Building.Type.GoldSmelter ? Resource.Type.GoldOre :
                kind == Building.Type.SteelSmelter ? Resource.Type.IronOre : Resource.Type.Steel, 8);
            b.SetInitialResourcesInStock(1, 2);
            Assert.IsFalse(b.WoodFuel);
            Assert.IsTrue(b.SetWoodFuel(true));
            foreach (var good in new[] {Resource.Type.Plank, Resource.Type.Plank, Resource.Type.Lumber, Resource.Type.Lumber})
                Assert.IsTrue(b.AddRequestedResource(good, true));
            Assert.IsFalse(b.AddRequestedResource(Resource.Type.Plank, true));
            b.CancelTransportedResource(Resource.Type.Plank);
            Assert.IsTrue(b.AddRequestedResource(Resource.Type.Plank, false));
            Assert.IsTrue(b.RequestedResourceDelivered(Resource.Type.Lumber));
            Assert.IsTrue(b.RequestedResourceDelivered(Resource.Type.Lumber));
            Assert.IsFalse(b.UseResourcesInStocks());
            Assert.AreEqual(2u, b.GetResourceCountInStock(1));
            Assert.IsTrue(b.SetWoodFuel(false));
            Assert.IsTrue(b.RequestedResourceDelivered(Resource.Type.Plank));
            Assert.IsFalse(b.UseResourcesInStocks());
            Assert.IsTrue(b.SetWoodFuel(true));
            b.SetInitialResourcesInStock(0, 1);
            Assert.IsTrue(b.UseResourcesInStocks());
            Assert.AreEqual(0u, b.GetResourceCountInStock(0));
            string path = Path.Combine(Path.GetTempPath(), $"fuel-{Guid.NewGuid():N}.save");
            try
            {
                Assert.IsTrue(GameStore.Instance.Save(path, game));
                var loaded = HeadlessGame.Load(path);
                b = loaded.GetBuilding(b.Index);
                Assert.IsTrue(b.WoodFuel);
                Assert.AreEqual(2u, b.GetResourceCountInStock(2));
                Assert.AreEqual(1u, b.GetResourceCountInStock(3));
                Assert.IsFalse(b.UseResourcesInStocks());
                Assert.IsTrue(b.RequestedResourceDelivered(Resource.Type.Plank));
                Assert.IsTrue(b.UseResourcesInStocks());
                for (int i = 0; i < 4; i++) Assert.AreEqual(0u, b.GetResourceCountInStock(i));
                Assert.IsFalse(b.UseResourcesInStocks());
            }
            finally { File.Delete(path); }
        }
    }
}
