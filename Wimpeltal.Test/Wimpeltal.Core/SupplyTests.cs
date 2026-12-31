using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Resource.Type.Lumber, 0)]
    [DataRow((int)Resource.Type.Steel, 1)]
    public void FirstBowyerInputGetsOnePickupTurn(int kind, int slot)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var shop = scene.PlaceReady(28, 24, Building.Type.Bowyer);
            var other = scene.PlaceReady(32, 24, slot == 0 ? Building.Type.Sawmill : Building.Type.WeaponSmith);
            int Bonus(Building b) => game.SupplyBonus(scene.Defender.Index, (Resource.Type)kind, b.FlagIndex);
            game.RulesV46 = false;
            Assert.AreEqual(0, Bonus(shop));
            game.RulesV46 = true;
            Assert.AreEqual(4, Bonus(shop));
            Assert.AreEqual(0, Bonus(other));
            shop.SetInitialResourcesInStock(slot, 1);
            Assert.AreEqual(0, Bonus(shop));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void EmergencyProgramCancelsBothBowyerPickupBonuses()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var shop = scene.PlaceReady(28, 24, Building.Type.Bowyer);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Plank, 0);
            scene.Advance(310, () => scene.Defender.EmergencyProgramActive);
            Assert.IsTrue(scene.Defender.EmergencyProgramActive);
            Assert.AreEqual(0, game.SupplyBonus(scene.Defender.Index, Resource.Type.Lumber, shop.FlagIndex));
            Assert.AreEqual(0, game.SupplyBonus(scene.Defender.Index, Resource.Type.Steel, shop.FlagIndex));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BeerSlidersDecideWhoIsServedFirst()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var inn = scene.PlaceReady(28, 24, Building.Type.Tavern);
            var post = scene.AddTower(36, 24, 1);
            post.StockInit(1, Resource.Type.GoldBar, 4);
            post.RequestedSerfReached(game.GetSerf(post.FirstKnight));
            var owner = scene.Defender;
            (int inn, int post) Demand(uint tavern, uint military)
            {
                owner.BeerTavern = tavern;
                owner.BeerMilitary = military;
                inn.Update(game.Tick);
                post.Update(game.Tick);
                return (inn.GetMaxPriorityForResource(Resource.Type.Beer, 16), post.GetMaxPriorityForResource(Resource.Type.Beer, 16));
            }
            // The default leaves the first round to the inn, as before.
            var normal = Demand(65500, 26200);
            Assert.IsTrue(normal.inn > normal.post && normal.post > 0);
            var soldiers = Demand(13100, 65500);
            Assert.IsTrue(soldiers.post > soldiers.inn && soldiers.inn > 0);
            Assert.IsTrue(Demand(0, 65500).inn <= 0);
            Assert.IsTrue(Demand(65500, 0).post <= 0);
            Assert.IsFalse(post.AddRequestedResource(Resource.Type.Beer, false));

            owner.BeerTavern = 6550;
            owner.BeerMilitary = 32750;
            game = ReloadGame(game);
            Assert.AreEqual(6550u, game.GetPlayer(owner.Index).BeerTavern);
            Assert.AreEqual(32750u, game.GetPlayer(owner.Index).BeerMilitary);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SlidersCountOnTheRoadUntilTheFirstUnitArrives()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var inn = scene.PlaceReady(28, 24, Building.Type.Tavern);
            var owner = scene.Defender;
            int Bonus(Resource.Type type = Resource.Type.Beer) => game.SupplyBonus(owner.Index, type, inn.FlagIndex);
            owner.BeerTavern = 65500;
            Assert.AreEqual(8, Bonus());
            owner.BeerTavern = 32750;
            Assert.AreEqual(4, Bonus());
            Assert.AreEqual(0, Bonus(Resource.Type.Bread));
            Assert.AreEqual(0, Bonus(Resource.Type.Plank));
            Assert.AreEqual(0, game.SupplyBonus(owner.Index + 1, Resource.Type.Beer, inn.FlagIndex));
            inn.SetInitialResourcesInStock(0, 1);
            Assert.AreEqual(0, Bonus());
            inn.SetInitialResourcesInStock(0, 0);
            Assert.AreEqual(4, Bonus());
            game.SupplyRules = false;
            Assert.AreEqual(0, Bonus());
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.CoalMine)]
    [DataRow((int)Building.Type.GoldMine)]
    public void HungryMineGoesFirstOnTheRoad(int kind)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var mine = scene.PlaceReady(28, 24, (Building.Type)kind);
            var owner = scene.Defender;
            owner.FoodCoalmine = owner.FoodGoldmine = 65500;
            foreach (var food in new[] { Resource.Type.Fish, Resource.Type.Meat, Resource.Type.Bread })
                Assert.AreEqual(8, game.SupplyBonus(owner.Index, food, mine.FlagIndex));
            owner.FoodCoalmine = owner.FoodGoldmine = 0;
            Assert.AreEqual(0, game.SupplyBonus(owner.Index, Resource.Type.Fish, mine.FlagIndex));
            owner.FoodCoalmine = owner.FoodGoldmine = 65500;
            mine.SetInitialResourcesInStock(0, 1);
            Assert.AreEqual(0, game.SupplyBonus(owner.Index, Resource.Type.Fish, mine.FlagIndex));
        }
        finally { game.Close(); }
    }
}
