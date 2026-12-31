using System.Linq;
using System;
using Wimpeltal.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class PopupGoodsTests
{
    [TestMethod]
    public void PriorityMenuPreservesGoodsAndOrderAcrossRetiredSlots()
    {
        const int count = (int)Resource.Type.MaxValueWithoutFoodGroup + 1;
        var priorities = Enumerable.Range(0, count)
            .Select(i => (byte)(1 + (i * 7) % count)).ToArray();
        var expected = Enumerable.Range(0, priorities.Length).Select(i => (Resource.Type)i)
            .Where(Resource.Goods.IsAvailable).OrderByDescending(type => priorities[(int)type]).ToArray();
        var actual = PopupBox.GoodsByPriority(priorities).ToArray();

        CollectionAssert.AreEqual(expected, actual);
        Assert.HasCount(17, actual);
        CollectionAssert.DoesNotContain(actual, Resource.Type.Boat);
        CollectionAssert.Contains(actual, Resource.Type.Sword);
        CollectionAssert.Contains(actual, Resource.Type.Shield);
        CollectionAssert.Contains(actual, Resource.Type.Beer);
        CollectionAssert.DoesNotContain(actual, Resource.Type.GroupFood);
    }
}

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowAnnexTracksActualDeliveriesUntilCompletion()
    {
        var scene = new Scenario();
        try
        {
            var tower = scene.AddTower(28, 24, 1, guards: 1);
            scene.LinkToCastle(tower);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Plank, 28);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Stone, 16);
            Assert.IsTrue(tower.TryBuildBowTower());
            Assert.AreEqual((2, 1), (tower.MissingBowPlanks, tower.MissingBowStones));
            Assert.AreEqual((1, 1), (tower.IncomingBowPlanks, tower.IncomingBowStones));
            scene.Advance(420, () => tower.MissingBowPlanks + tower.MissingBowStones == 0);
            Assert.AreEqual((0, 0), (tower.MissingBowPlanks, tower.MissingBowStones));
            scene.Advance(480, () => tower.BowCapacity > 0);
            Assert.AreEqual(1, tower.BowCapacity);
            Assert.AreEqual((0, 0), (tower.IncomingBowPlanks, tower.IncomingBowStones));
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowyerOnlyOrdersSteelAfterStarterArrows()
    {
        var scene = new Scenario();
        try
        {
            var bowyer = scene.PlaceReady(28, 24, Building.Type.Bowyer);
            scene.LinkToCastle(bowyer);
            var store = scene.Castle.Inventory;
            store.SetCountOf(Resource.Type.Lumber, 0);
            store.SetCountOf(Resource.Type.Steel, 0);
            Assert.IsFalse(bowyer.WantsBowWood || bowyer.WantsBowSteel);
            scene.Advance(300, () => bowyer.WantsBowWood);
            Assert.IsTrue(bowyer.WantsBowWood);
            Assert.IsFalse(bowyer.WantsBowSteel);
            store.SetCountOf(Resource.Type.ArrowBundle, 3);
            scene.Advance(20, () => bowyer.WantsBowSteel);
            Assert.IsTrue(bowyer.WantsBowWood && bowyer.WantsBowSteel);
            store.SetCountOf(Resource.Type.Bow, 4);
            scene.Advance(20);
            Assert.IsTrue(bowyer.WantsBowWood && bowyer.WantsBowSteel);
            store.PushResource(Resource.Type.Bow);
            scene.Advance(20, () => !bowyer.WantsBowWood);
            Assert.IsFalse(bowyer.WantsBowWood || bowyer.WantsBowSteel);
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TavernMenuSeparatesBookedSeatsFromGuestsAndCountsOnlyDeliveredBeer()
    {
        var scene = new Scenario();
        try
        {
            var tavern = scene.PlaceReady(28, 24, Building.Type.Tavern);
            var bakery = scene.PlaceReady(32, 24, Building.Type.Baker);
            scene.LinkToCastle(tavern);
            scene.LinkBuildings(tavern, bakery);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 0);
            tavern.SetInitialResourcesInStock(0, 4);
            var food = PopupBox.ProductionLevels(scene.Defender, true);
            Assert.AreEqual(-1, food[^2]);
            Assert.AreEqual(50, food[^1]);
            Assert.AreEqual(-1, PopupBox.ProductionLevels(scene.Invader, true)[^1]);
            scene.Advance(600, () => tavern.TavernReservationCount == 1);
            var arrival = PopupBox.TavernData(tavern);
            CollectionAssert.AreEqual(new[] { 7, 28, 0, 0, Building.TavernSeats, 1, (int)Serf.TavernBonusDuration, 4 }, arrival);
            scene.Advance(120, () => tavern.TavernGuestCount == 1);
            var seated = PopupBox.TavernData(tavern);
            Assert.HasCount(10, seated);
            Assert.AreEqual(1, seated[3]);
            Assert.AreEqual(0, seated[5]);
            Assert.AreEqual(3, seated[7]);
            Assert.AreEqual(16, Math.Abs(seated[8]));
            Assert.AreEqual((int)bakery.AssignedWorker.TavernStaySeconds, seated[9]);
            scene.Advance(Serf.TavernStayDuration + 2);
            var departed = PopupBox.TavernData(tavern);
            Assert.HasCount(8, departed);
            Assert.AreEqual(0, departed[3]);
            Assert.AreEqual(3, departed[7]);
        }
        finally { scene.Game.Close(); }
    }
}
