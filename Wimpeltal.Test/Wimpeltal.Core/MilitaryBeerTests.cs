using System.Linq;
using Wimpeltal.AIStates;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Hut, 2)]
    [DataRow((int)Building.Type.Tower, 4)]
    [DataRow((int)Building.Type.Fortress, 8)]
    public void MilitaryBeerFillsOnlyMissingGoldAndExpiresOnce(int type, int capacity)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var site = scene.AddTower(36, 24, 1, (Building.Type)type);
            site.StockInit(1, Resource.Type.GoldBar, (uint)capacity);
            site.RequestedSerfReached(game.GetSerf(site.FirstKnight));
            site.Update(game.Tick);
            var owner = scene.Defender;
            game.AddGoldTotal(40);
            owner.UpdateKnightMorale();
            uint initial = owner.KnightMorale;
            Assert.IsTrue(site.GetMaxPriorityForResource(Resource.Type.Beer, 16) >= 16);
            Assert.IsTrue(site.AddRequestedResource(Resource.Type.Beer, false));
            site.CancelTransportedResource(Resource.Type.Beer);
            Assert.AreEqual(0u, site.GetRequested(Resource.Type.Beer));
            for (int i = 0; i < capacity; i++)
            {
                Assert.IsTrue(site.AddRequestedResource(Resource.Type.Beer, false));
                Assert.IsTrue(site.RequestedResourceDelivered(Resource.Type.Beer));
            }
            Assert.IsFalse(site.AddRequestedResource(Resource.Type.Beer, false));
            owner.UpdateKnightMorale();
            Assert.AreEqual(0u, owner.GoldDeposited);
            Assert.AreEqual(capacity, site.MilitaryGoldCapacity);
            Assert.IsTrue(owner.KnightMorale > initial);
            Assert.IsTrue(site.AddRequestedResource(Resource.Type.GoldBar, false));
            Assert.IsTrue(site.RequestedResourceDelivered(Resource.Type.GoldBar));
            Assert.AreEqual(capacity, site.EffectiveMilitaryGold);
            uint end = game.GameTime + 900;
            while (game.GameTime < end - 20) game.Update();
            game = ReloadGame(game);
            site = game.GetBuilding(site.Index);
            Assert.AreEqual(end - game.GameTime, site.MilitaryBeerSeconds);
            while (game.GameTime <= end) game.Update();
            Assert.AreEqual(capacity - 1, site.MilitaryBeerCount);
            Assert.AreEqual(1u, site.MilitaryGoldCount());
            Assert.AreEqual(capacity, site.EffectiveMilitaryGold);
            while (game.GameTime <= end + 900) game.Update();
            Assert.AreEqual(capacity - 2, site.MilitaryBeerCount);
            Assert.AreEqual(capacity - 1, site.EffectiveMilitaryGold);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, 2)]
    [DataRow(false, 1)]
    public void MilitaryBrewingDeliversToOccupiedPostWhenGoldIsAbsent(bool balanced, int output)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var owner = scene.Defender;
            owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Frollin);
            owner.SetAIIntelligence(40);
            game.BalanceRulesV5 = balanced;
            var brewery = scene.PlaceReady(28, 24, Building.Type.Brewery);
            var tower = scene.AddTower(32, 24, 1);
            tower.StockInit(1, Resource.Type.GoldBar, 4);
            tower.RequestedSerfReached(game.GetSerf(tower.FirstKnight));
            scene.LinkToCastle(brewery);
            scene.LinkBuildings(brewery, tower);
            scene.PlaceReady(36, 24, Building.Type.Farm);
            var inv = scene.Castle.Inventory;
            inv.SetCountOf(Resource.Type.GoldBar, 0);
            inv.SetCountOf(Resource.Type.Wheat, 1);
            inv.SetCountOf(Resource.Type.Fish, 12);
            game.AddGoldTotal(1000);
            owner.RefreshKnightMorale();
            uint before = owner.KnightMorale;
            var stats = AIMatchStats.Enable(game);
            scene.Advance(800, () => tower.MilitaryBeerCount == output);
            Assert.IsTrue(tower.MilitaryBeerCount > 0);
            Assert.AreEqual(output, tower.MilitaryBeerCount);
            Assert.AreEqual(output, (int)stats.Players[owner.Index].Production["Beer"]);
            Assert.IsTrue(tower.MilitaryBeerSeconds is > 480u and <= 900u);
            owner.RefreshKnightMorale();
            Assert.IsTrue(owner.KnightMorale > before);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void PostsAskingTogetherAllGetTheStrongestKnights(bool current)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            game.RulesV39 = current;
            for (int i = 0; i < 4; i++) scene.Defender.SetKnightOccupation(i, 0);
            var posts = new[] { 28u, 31u, 34u, 37u }.Select(x => scene.AddTower(x, 24, 1)).ToArray();
            var previous = scene.Castle;
            foreach (var post in posts) { scene.LinkBuildings(previous, post); previous = post; }
            var stock = scene.Castle.Inventory;
            var reserve = new System.Collections.Generic.List<Serf>();
            for (int i = 0; i < 20; i++)
            {
                var knight = game.CreateSerf();
                knight.Player = scene.Defender.Index;
                knight.SerfType = (Serf.Type)((int)Serf.Type.Knight0 + i % 5);
                knight.Position = scene.Castle.Position;
                game.AddKnight(knight);
                scene.Defender.IncreaseSerfCount(knight.SerfType);
                knight.StayIdleInStock(stock.Index);
                stock.SerfIdleInStock(knight);
                reserve.Add(knight);
            }
            scene.Defender.SetKnightOccupations(0x11, 0x11, 0x11);
            foreach (var post in posts) post.Update(game.Tick);
            var sent = reserve.Where(k => k.SerfState != Serf.State.IdleInStock).Select(k => (int)k.SerfType - (int)Serf.Type.Knight0).ToArray();
            Assert.AreEqual(4, sent.Length);
            Assert.AreEqual(current ? 16 : 10, sent.Sum(), string.Join(",", sent));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BrewingPaceMatchesHowLongBeerLasts()
    {
        int old = Brewed(false), now = Brewed(true);
        System.Console.WriteLine($"beer in 60 minutes: {old} before, {now} now");
        // Twelve places in the garrison and ten guests of the inn drink from one brewery,
        // before with 7.5 jugs per place and hour, now with 4.
        Assert.IsTrue(old >= 12 * 7.5 + 10 * 2 && now >= 12 * 4 + 10 * 2, $"{old} {now}");
        Assert.IsTrue(now * 3 < old * 2, $"{old} {now}");

        static int Brewed(bool current)
        {
            var scene = new Scenario();
            var game = scene.Game;
            try
            {
                game.RulesV39 = current;
                var brewery = scene.PlaceReady(28, 24, Building.Type.Brewery);
                scene.LinkToCastle(brewery);
                scene.Castle.Inventory.SetCountOf(Resource.Type.Wheat, 0);
                scene.Castle.Inventory.SetCountOf(Resource.Type.Beer, 0);
                scene.Advance(200, () => brewery.AssignedWorker?.SerfState == Serf.State.Baking);
                scene.Castle.Inventory.SetCountOf(Resource.Type.Wheat, 400);
                scene.Advance(300);
                var stats = AIMatchStats.Enable(game);
                scene.Advance(3600);
                return (int)stats.Players[scene.Defender.Index].Production["Beer"];
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void MilitaryBrewingCanUseOtherMealsButPreservesTheFoodReserve()
    {
        var scene = new Scenario();
        try
        {
            var owner = scene.Defender;
            owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Frollin);
            owner.SetAIIntelligence(40);
            scene.Game.AddGoldTotal(1000);
            owner.RefreshKnightMorale();
            scene.PlaceReady(30, 24, Building.Type.Farm);
            var inv = scene.Castle.Inventory;
            inv.SetCountOf(Resource.Type.Wheat, 1);
            inv.SetCountOf(Resource.Type.Bread, 0);
            inv.SetCountOf(Resource.Type.Meat, 0);
            inv.SetCountOf(Resource.Type.Fish, 5);
            Assert.IsFalse(owner.CanSpareBrewingGrain());
            inv.SetCountOf(Resource.Type.Fish, 6);
            Assert.IsTrue(owner.CanSpareBrewingGrain());
            scene.Game.StrategicAI = false;
            Assert.IsFalse(owner.CanSpareBrewingGrain());
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void MilitaryBrewingReservesGrainForFoodAndLimitsAdvanceOrders()
    {
        var scene = new Scenario();
        try
        {
            var owner = scene.Defender;
            owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Frollin);
            owner.SetAIIntelligence(40);
            scene.Game.AddGoldTotal(1000);
            owner.RefreshKnightMorale();
            scene.PlaceReady(28, 24, Building.Type.Farm);
            var mill = scene.PlaceReady(32, 24, Building.Type.Mill);
            scene.PlaceReady(36, 24, Building.Type.Baker);
            var brewery = scene.PlaceReady(40, 24, Building.Type.Brewery);
            foreach (var building in new[] { mill, brewery })
            {
                building.StockInit(0, Resource.Type.Wheat, 8);
                building.SetPriorityInStock(0, 255);
            }
            var inv = scene.Castle.Inventory;
            foreach (var food in new[] { Resource.Type.Bread, Resource.Type.Meat, Resource.Type.Flour, Resource.Type.Wheat })
                inv.SetCountOf(food, 0);
            inv.SetCountOf(Resource.Type.Fish, 3);
            int Priority(Building b) => b.GetMaxPriorityForResource(Resource.Type.Wheat);
            Assert.AreEqual(255, Priority(mill));
            Assert.AreEqual(-1, Priority(brewery));
            inv.SetCountOf(Resource.Type.Wheat, 1);
            scene.Game.BalanceRulesV5 = false;
            Assert.AreEqual(255, Priority(mill));
            Assert.AreEqual(-1, Priority(brewery));
            scene.Game.BalanceRulesV5 = true;
            Assert.AreEqual(204, Priority(mill));
            Assert.AreEqual(255, Priority(brewery));
            Assert.IsTrue(brewery.AddRequestedResource(Resource.Type.Wheat, false));
            brewery.SetPriorityInStock(0, 96);
            Assert.AreEqual(-1, Priority(brewery));
            Assert.IsTrue(Priority(mill) > 0);
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AIBreweryWaitsForSurplusAndBuildsOnlyOnePair()
    {
        var scene = new Scenario();
        try
        {
            var inv = scene.Castle.Inventory;
            Building.Type Plan(int level = 35, uint seconds = 2400) =>
                AIStateCheckNeededBuilding.OptionalBeerBuilding(scene.Game, scene.Defender, level, seconds);
            foreach (var resource in new[] { Resource.Type.Plank, Resource.Type.Stone, Resource.Type.Wheat })
                inv.SetCountOf(resource, 24);
            inv.SetCountOf(Resource.Type.Bread, 0);
            scene.PlaceReady(30, 24, Building.Type.Farm);
            scene.PlaceReady(34, 24, Building.Type.Mill);
            scene.PlaceReady(38, 24, Building.Type.Baker);
            Assert.AreEqual(Building.Type.None, Plan());
            inv.SetCountOf(Resource.Type.Bread, 12);
            Assert.AreEqual(Building.Type.None, Plan(20));
            Assert.AreEqual(Building.Type.None, Plan(seconds: 900));
            Assert.AreEqual(Building.Type.Brewery, Plan());
            scene.PlaceReady(42, 24, Building.Type.Brewery);
            Assert.AreEqual(Building.Type.Tavern, Plan());
            inv.SetCountOf(Resource.Type.Wheat, 0);
            Assert.AreEqual(Building.Type.None, Plan());
            inv.SetCountOf(Resource.Type.Wheat, 24);
            scene.PlaceReady(46, 24, Building.Type.Tavern);
            Assert.AreEqual(Building.Type.None, Plan());
        }
        finally { scene.Game.Close(); }
    }
}
