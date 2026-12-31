using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(52, 0)]
    [DataRow(53, 2)]
    [DataRow(54, 5)]
    public void BowStockAfterGalleryIsSharedAndRestored(int rule, int expected)
    {
        var s = new Scenario();
        s.Game.RulesV53 = rule >= 53;
        s.Game.RulesV54 = rule >= 54;
        ArmCastle(s, 3);
        var first = s.PlaceReady(28, 24, Building.Type.Bowyer);
        var second = s.PlaceReady(32, 24, Building.Type.Bowyer);
        s.LinkToCastle(first);
        s.LinkBuildings(first, second);
        var stock = s.Castle.Inventory;
        stock.SetCountOf(Good.Lumber, 20);
        stock.SetCountOf(Good.Steel, 12);
        stock.SetCountOf(Good.ArrowBundle, 6);
        s.Advance(1200);
        Assert.AreEqual((uint)expected, stock.GetCountOf(Good.Bow));
        if (expected > 0)
        {
            stock.PopResource(Good.Bow);
            stock.Block(Good.Bow, true);
            s.Advance(450);
            Assert.AreEqual((uint)expected - 1, stock.GetCountOf(Good.Bow));
            stock.Block(Good.ArrowBundle, true);
            stock.Block(Good.Bow, false);
            s.Advance(500);
            Assert.AreEqual((uint)expected, stock.GetCountOf(Good.Bow));
            Assert.AreEqual(0, first.BowProduct + second.BowProduct + first.BowStock + second.BowStock);
        }
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SharedBowReserveStaysInTheWarehouse()
    {
        var s = new Scenario();
        var depot = s.PlaceReady(28, 24, Building.Type.Stock);
        var shop = s.PlaceReady(32, 24, Building.Type.Bowyer);
        s.LinkToCastle(depot);
        s.LinkBuildings(depot, shop);
        depot.Update(s.Game.Tick);
        var home = s.Castle.Inventory;
        home.SetCountOf(Good.Bow, 5);
        home.SetCountOf(Good.ArrowBundle, 6);
        home.SetCountOf(Good.Lumber, 20);
        home.SetCountOf(Good.Steel, 12);
        Assert.IsTrue(s.Game.SetGoodMode(home, Good.Bow, 2));
        Assert.IsTrue(s.Game.SetGoodMode(home, Good.ArrowBundle, 2));
        s.Advance(400, () => depot.FreightCount(Good.Bow) > 0);
        Assert.AreEqual(1, depot.FreightCount(Good.Bow));
        s.Advance(400);
        Assert.AreEqual(2u, depot.Inventory.GetCountOf(Good.Bow));
        Assert.AreEqual(3u, depot.Inventory.GetCountOf(Good.ArrowBundle));
        s.Advance(800, () => s.Castle.FreightCount(Good.Bow) > 0 || shop.BowProduct != 0);
        Assert.AreEqual(0, s.Castle.FreightCount(Good.Bow) + shop.BowProduct);
        Assert.AreEqual(3u, home.GetCountOf(Good.Bow));
        Assert.AreEqual(2u, depot.Inventory.GetCountOf(Good.Bow));
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(2, 3)]
    [DataRow(7, 0)]
    public void BowStockMovesExistingBowsAndSendsNewOnesStraightToCastle(int stored, int produced)
    {
        var s = new Scenario();
        var depot = s.PlaceReady(28, 24, Building.Type.Stock);
        var first = s.PlaceReady(32, 24, Building.Type.Bowyer);
        var second = s.PlaceReady(36, 24, Building.Type.Bowyer);
        s.LinkToCastle(depot);
        s.LinkBuildings(depot, first);
        s.LinkBuildings(first, second);
        depot.Update(s.Game.Tick);
        depot.Inventory.SetCountOf(Good.Bow, (uint)stored);
        var stock = s.Castle.Inventory;
        stock.SetCountOf(Good.Lumber, 20);
        stock.SetCountOf(Good.Steel, 12);
        stock.SetCountOf(Good.ArrowBundle, 3);
        s.Advance(400, () => s.Castle.FreightCount(Good.Bow) > 0);
        Assert.IsGreaterThan(0, s.Castle.FreightCount(Good.Bow));
        var game = ReloadGame(s.Game);
        s.Game.Close();
        game.SetSpeed(10);
        var home = game.GetBuilding(s.Castle.Index);
        var near = game.GetBuilding(depot.Index);
        uint end = game.GameTime + 1200;
        while (game.GameTime < end)
        {
            game.Update();
            Assert.AreEqual(0, near.FreightCount(Good.Bow));
            Assert.IsLessThanOrEqualTo(5, (int)home.Inventory.GetCountOf(Good.Bow) + home.FreightCount(Good.Bow));
        }
        Assert.AreEqual(5u, home.Inventory.GetCountOf(Good.Bow));
        Assert.AreEqual((uint)(stored + produced - 5), near.Inventory.GetCountOf(Good.Bow));
        Assert.AreEqual((uint)(12 - produced - 2 * Building.BowSteelReserve), home.Inventory.GetCountOf(Good.Steel));
        game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowStockReachesReserveFromOtherStoreWithoutGallery()
    {
        var s = new Scenario();
        var depot = s.PlaceReady(30, 24, Building.Type.Stock);
        s.LinkToCastle(depot);
        depot.Update(s.Game.Tick);
        var supply = depot.Inventory;
        supply.SetCountOf(Good.Bow, 2);
        supply.SetCountOf(Good.ArrowBundle, 2);
        var castle = s.Castle.Inventory;
        castle.Block(Good.Bow, true);
        s.Defender.SetBowReserveTarget(1);
        s.Advance(300);
        Assert.AreEqual(0, s.Defender.BowReserveCount);
        Assert.AreEqual(2u, supply.GetCountOf(Good.Bow));
        castle.Block(Good.Bow, false);
        s.Advance(600);
        Assert.AreEqual(1, s.Defender.BowReserveCount);
        Assert.AreEqual(1u, supply.GetCountOf(Good.Bow));
        Assert.AreEqual(1u, supply.GetCountOf(Good.ArrowBundle));
        Assert.AreEqual(0u, castle.GetCountOf(Good.Bow) + castle.GetCountOf(Good.ArrowBundle));
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowStockTrainsReserveAndRestocksFromScratch()
    {
        var s = new Scenario();
        var shop = s.PlaceReady(28, 24, Building.Type.Bowyer);
        s.LinkToCastle(shop);
        var stock = s.Castle.Inventory;
        stock.SetCountOf(Good.Lumber, 22);
        stock.SetCountOf(Good.Steel, 10);
        s.Defender.SetBowReserveTarget(2);
        s.Advance(1700);
        Assert.AreEqual(2, s.Defender.BowReserveCount);
        Assert.AreEqual(5u, stock.GetCountOf(Good.Bow));
        Assert.AreEqual(3u, stock.GetCountOf(Good.ArrowBundle));
        Assert.AreEqual(0, shop.BowProduct);
        s.Game.Close();
    }
}
