using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class SharedGoodsTests
{
    static Building Warehouse(Game game, Inventory castle, Direction direction, bool connect = true)
    {
        var player = game.GetPlayer(castle.Player);
        var road = new Road();
        road.Start(game.GetFlag(castle.Flag).Position);
        for (int i = 0; i < 5; i++) road.Extend(game.Map, direction);
        var site = game.PlaceBuilding(game.Map.MoveUpLeft(road.EndPosition), Building.Type.Stock, player);
        Assert.IsNotNull(site);
        // The uninitialised inventory index may still point to the castle (slot zero).
        Assert.IsFalse(site.HasInventory());
        for (int i = 0; i < 1500 && !site.IsDone; i++) site.BuildProgress();
        Assert.IsTrue(site.IsDone);
        site.Update(game.Tick);
        Assert.IsTrue(site.HasInventory());
        Assert.AreEqual(site.Index, site.Inventory.Building);
        if (connect) Assert.IsTrue(game.BuildRoad(road, player));
        return site;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CarriersSplitStockAndRespectChangesAfterReload(bool fromWarehouse)
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        var player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.CreateBuilding(0);
        game.CreateFlag(0);
        game.CreateSerf(0);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(16,16), player));
        var home = game.Inventories.Single();
        Assert.IsFalse(game.SetGoodMode(home, Good.Coal, 2));
        var east = Warehouse(game, home, Direction.Right).Inventory;
        var origin = fromWarehouse ? east : home;
        Assert.IsTrue(game.SetGoodMode(origin, Good.Coal, 2));
        Assert.AreEqual(fromWarehouse, east.Shares(Good.Coal));
        Assert.AreEqual(!fromWarehouse, home.Shares(Good.Coal));
        home.SetCountOf(Good.Coal, 12);
        for (int i = 0; i < 12000; i++) game.Update();
        if (!fromWarehouse && System.Environment.GetEnvironmentVariable("WIMPELTAL_SHARE_SAVE") is string path)
        {
            using var fixture = File.Create(path);
            GameSave.Write(fixture, game);
        }
        Assert.AreEqual(6u, east.GetCountOf(Good.Coal));
        Assert.AreEqual(6u, home.GetCountOf(Good.Coal));
        var south = Warehouse(game, home, Direction.Down).Inventory;
        Assert.IsTrue(game.SetGoodMode(south, Good.Coal, 1));
        for (int i = 0; i < 5000; i++) game.Update();
        Assert.AreEqual(0u, south.GetCountOf(Good.Coal));
        Assert.IsTrue(game.SetGoodMode(south, Good.Coal, 0));
        for (int i = 0; i < 5000 && home.GetCountOf(Good.Coal) == 6; i++) game.Update();
        Assert.AreEqual(5u, home.GetCountOf(Good.Coal));
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        save.Position = 0;
        var copy = HeadlessGame.Load(save);
        copy.SetSpeed(game.GameSpeed);
        Assert.AreEqual(home.Shared, copy.GetInventory(home.Index).Shared);
        Assert.AreEqual(east.Shared, copy.GetInventory(east.Index).Shared);
        for (int i = 0; i < 15000; i++) copy.Update();
        foreach (var store in copy.Inventories) Assert.AreEqual(4u, store.GetCountOf(Good.Coal));
        var castle = copy.GetInventory(home.Index);
        Assert.IsTrue(copy.SetGoodMode(castle, Good.Coal, 1));
        Assert.AreEqual(0u, castle.Shared);
        Assert.IsTrue(castle.Blocks(Good.Coal));
        if (!fromWarehouse) return;
        var first = copy.GetInventory(east.Index);
        var second = copy.GetInventory(south.Index);
        Assert.IsTrue(first.Shares(Good.Coal));
        Assert.IsTrue(copy.SetGoodMode(second, Good.Coal, 2));
        first.SetCountOf(Good.Coal, 10);
        for (int i = 0; i < 12000; i++) copy.Update();
        Assert.AreEqual(4u, castle.GetCountOf(Good.Coal));
        Assert.AreEqual(7u, first.GetCountOf(Good.Coal));
        Assert.AreEqual(7u, second.GetCountOf(Good.Coal));
        Assert.IsTrue(copy.SetGoodMode(first, Good.Coal, 0));
        Assert.IsFalse(first.Shares(Good.Coal));
        Assert.IsTrue(second.Shares(Good.Coal));
    }

    [TestMethod]
    public void ShareNeedsOwnedStoreAndNewRulesAndSurvivesJoin()
    {
        static OnlineMatch Match(int seat, int rule) =>
            OnlineMatch.Create(seat, "8667715887436237", null, null, 2, 0, 3, ruleset: rule);
        foreach (int rule in new[] { 55, 56, 57 })
        {
            var host = Match(0, rule);
            var game = host.Game;
            var player = game.GetPlayer(0);
            var spot = Enumerable.Range(0, (int)game.Map.TileCount).Select(p => (uint)p)
                .First(p => game.CanBuildCastle(p, player));
            Assert.IsTrue(game.BuildCastle(spot, player));
            var home = game.Inventories.Single();
            var stock = Warehouse(game, home, Direction.Right, false).Inventory;
            Assert.IsFalse(host.Apply(1, [34, home.Index, (uint)Good.Beer, 2]));
            Assert.IsFalse(host.Apply(1, [34, stock.Index, (uint)Good.Beer, 2]));
            Assert.AreEqual(rule >= 57, host.Apply(0, [34, stock.Index, (uint)Good.Beer, 2]));
            Assert.AreEqual(rule >= 56, host.Apply(0, [34, home.Index, (uint)Good.Beer, 2]));
            var guest = Match(1, rule);
            Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(host)));
            Assert.AreEqual(home.Shared, guest.Game.GetInventory(home.Index).Shared);
            Assert.AreEqual(stock.Shared, guest.Game.GetInventory(stock.Index).Shared);
            Assert.AreEqual(host.Checksum(),guest.Checksum());
        }
    }
}
