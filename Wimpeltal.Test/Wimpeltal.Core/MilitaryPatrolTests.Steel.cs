using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(68, (int)Building.Type.WeaponSmith, 2)]
    [DataRow(68, (int)Building.Type.Bowyer, 2)]
    [DataRow(67, (int)Building.Type.WeaponSmith, 2)]
    [DataRow(65, (int)Building.Type.WeaponSmith, 1)]
    [DataRow(67, (int)Building.Type.Bowyer, 1)]
    public void PriorityYardTakesOnlyItsMissingSteelAtTheWarehouse(int rule, int workshop, int bars)
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            game.RulesV66 = rule >= 66;
            game.RulesV68 = rule >= 68;
            var store = s.Castle.Inventory;
            store.SetCountOf(Resource.Type.Steel, 0);
            var shop = s.PlaceReady(28, 24, (Building.Type)workshop);
            s.LinkToCastle(shop);
            uint foot = s.Map.Position(25, 28);
            var road = new Road();
            road.Start(game.GetFlag(s.Castle.FlagIndex).Position);
            for (int i = 0; i < 3; ++i) road.Extend(s.Map, Direction.Down);
            Assert.IsTrue(game.BuildFlag(foot, s.Defender) && game.BuildRoad(road, s.Defender));
            s.Advance(500);
            var bank = game.GetFlagAtPosition(foot);
            var yard = new SiegeWork(s.Defender.Index, foot, 0, 0, 2) { Priority = true };
            game.Tribocks.Add(new Tribock(game, 71, s.Defender.Index, s.Map.MoveUpLeft(foot)) { Works = yard });
            store.SetCountOf(Resource.Type.Steel, 2);
            s.Advance(30, () => store.GetCountOf(Resource.Type.Steel) == 0);
            Assert.AreEqual(bars, Bridge.Incoming(game, bank, Resource.Type.Steel));
            Assert.AreEqual((uint)(2 - bars), shop.GetRequestedInStock(1));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void PromotedYardGetsTheLastSteelAheadOfANearerYardAndBowyer(bool fromFlag)
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            var store = s.Castle.Inventory;
            store.SetCountOf(Resource.Type.Steel, 0);
            var shop = s.PlaceReady(28, 24, Building.Type.Bowyer);
            s.LinkToCastle(shop);
            var source = game.GetFlag(s.Castle.FlagIndex);
            var foot = source.Position;
            Flag Extend(Direction direction)
            {
                var road = new Road();
                road.Start(foot);
                for (int i = 0; i < 3; ++i)
                {
                    road.Extend(s.Map, direction);
                    foot = s.Map.Move(foot, direction);
                    s.Map.SetOwner(foot, s.Defender.Index);
                }
                Assert.IsTrue(game.BuildFlag(foot, s.Defender) && game.BuildRoad(road, s.Defender));
                return game.GetFlagAtPosition(foot);
            }
            var near = Extend(Direction.Down);
            var far = Extend(Direction.Right);
            s.Advance(500);
            foreach (var bank in new[] { near, far })
            {
                var yard = new SiegeWork(s.Defender.Index, bank.Position, 0, 0, 2) { Priority = bank == far };
                game.Tribocks.Add(new Tribock(game, 70 + bank.Index, s.Defender.Index, s.Map.MoveUpLeft(bank.Position)) { Works = yard });
            }
            if (fromFlag)
            {
                Assert.IsTrue(source.DropResource(Resource.Type.Steel, 0));
                source.Update();
            }
            else
            {
                store.PushResource(Resource.Type.Steel);
                s.Advance(30, () => store.GetCountOf(Resource.Type.Steel) == 0);
            }
            Assert.AreEqual(1, Bridge.Incoming(game, far, Resource.Type.Steel));
            Assert.AreEqual(0, Bridge.Incoming(game, near, Resource.Type.Steel));
            Assert.AreEqual(0u, shop.GetRequestedInStock(1));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(68, true, true, false, 2)]
    [DataRow(68, true, true, true, 1)]
    [DataRow(68, false, true, false, 2)]
    [DataRow(68, true, false, false, 0)]
    [DataRow(67, true, true, false, 2)]
    [DataRow(67, true, true, true, 1)]
    [DataRow(65, true, true, false, 0)]
    [DataRow(67, false, true, false, 0)]
    [DataRow(67, true, false, false, 0)]
    public void OnlyMissingSteelBypassesTheSmithForAPriorityYard(int rule, bool priority, bool connected, bool queued, int bars)
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            game.RulesV66 = rule >= 66;
            game.RulesV68 = rule >= 68;
            s.Castle.Inventory.SetCountOf(Resource.Type.Steel, 0);
            var mill = s.PlaceReady(28, 24, Building.Type.SteelSmelter);
            var smith = s.PlaceReady(32, 24, Building.Type.WeaponSmith);
            s.LinkToCastle(mill);
            s.LinkBuildings(mill, smith);
            var road = new Road();
            uint foot = game.GetFlag(smith.FlagIndex).Position;
            road.Start(foot);
            for (int i = 0; i < 3; ++i)
            {
                foot = s.Map.MoveRight(foot);
                s.Map.SetOwner(foot, s.Defender.Index);
                road.Extend(s.Map, Direction.Right);
            }
            Assert.IsTrue(game.BuildFlag(foot, s.Defender));
            if (connected) Assert.IsTrue(game.BuildRoad(road, s.Defender));
            s.Advance(500);
            s.Map.SetOwner(s.Map.MoveUpLeft(foot), s.Defender.Index);
            var yard = new SiegeWork(s.Defender.Index, foot, 6, 0, 2) { Priority = priority };
            game.Tribocks.Add(new Tribock(game, 71, s.Defender.Index, s.Map.MoveUpLeft(foot)) { Works = yard });
            var source = game.GetFlag(mill.FlagIndex);
            var bank = game.GetFlagAtPosition(foot);
            if (queued)
            {
                s.Castle.Inventory.PushResource(Resource.Type.Steel);
                s.Castle.Inventory.AddToQueue(Resource.Type.Steel, bank.Index);
            }
            for (int i = 0; i < 3; i++) Assert.IsTrue(source.DropResource(Resource.Type.Steel, 0));
            source.Update();
            Assert.AreEqual(bars + (queued ? 1 : 0), Bridge.Incoming(game, bank, Resource.Type.Steel));
            Assert.AreEqual((uint)(3 - bars), smith.GetRequestedInStock(1));
            if (bars > 0)
            {
                s.Advance(700, () => yard.Steel == 0);
                Assert.AreEqual(0, yard.Steel);
            }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(68, true)]
    [DataRow(68, false)]
    [DataRow(54, true)]
    [DataRow(54, false)]
    [DataRow(46, true)]
    [DataRow(46, false)]
    [DataRow(45, true)]
    [DataRow(45, false)]
    [DataRow(42, true)]
    [DataRow(42, false)]
    public void ScarceSteelReachesBothSmithsAndTheDistantBowyer(int rule, bool smelt)
    {
        var scene = new Scenario();
        var game = scene.Game;
        bool fairShare = rule >= 43;
        game.RulesV43 = fairShare;
        game.RulesV46 = rule >= 46;
        game.RulesV54 = rule >= 54;
        game.RulesV68 = rule >= 68;
        try
        {
            var store = scene.Castle.Inventory;
            store.SetCountOf(Resource.Type.Steel, 0);
            store.SetCountOf(Resource.Type.IronOre, 0);
            store.SetCountOf(Resource.Type.Coal, 40);
            store.SetCountOf(Resource.Type.Lumber, 10);
            var source = smelt ? scene.PlaceReady(28, 24, Building.Type.SteelSmelter) : scene.Castle;
            if (smelt) scene.LinkToCastle(source);
            var near = scene.PlaceReady(32, 24, Building.Type.WeaponSmith);
            var far = scene.PlaceReady(40, 24, Building.Type.WeaponSmith);
            var bowyer = scene.PlaceReady(44, 24, Building.Type.Bowyer);
            scene.LinkBuildings(source, near);
            scene.LinkBuildings(near, far);
            scene.LinkBuildings(far, bowyer);
            scene.Advance(500);
            // The bowyer may be returning from carrying arrows to the flag.
            Assert.IsTrue(near.HasSerf && far.HasSerf && bowyer.HasSerf);
            // Enough time between bars for a smith to use each delivery immediately.
            if (smelt) store.SetCountOf(Resource.Type.IronOre, 9);
            // Count finished swords at each smith. A shield follows without another bar.
            int first = 0, second = 0;
            bool nearShield = false, farShield = false;
            for (int i = 0; i < 9; i++)
            {
                if (!smelt) store.PushResource(Resource.Type.Steel);
                scene.Advance(300, () =>
                {
                    if (near.FreeShieldPossible && !nearShield) first++;
                    if (far.FreeShieldPossible && !farShield) second++;
                    nearShield = near.FreeShieldPossible;
                    farShield = far.FreeShieldPossible;
                    return false;
                });
            }
            if (smelt) Assert.AreEqual(9u, scene.Defender.RecentProduction(Resource.Type.Steel));
            if (rule >= 68)
            {
                uint bows = store.GetCountOf(Resource.Type.Bow);
                Assert.IsTrue(first > 0 && second > 0 && bows > 0);
                Assert.AreEqual(9, first + second + (int)bows);
                return;
            }
            Assert.AreEqual(fairShare ? 3 : 9, first);
            Assert.AreEqual(fairShare ? 3 : 0, second);
            Assert.AreEqual(game.RulesV54 ? 3u : fairShare ? 2u : 0u, store.GetCountOf(Resource.Type.Bow));
            Assert.AreEqual(fairShare && !game.RulesV54 ? 1u : 0u, bowyer.GetResourceCountInStock(1));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SteelDrawFavorsBowyerWithoutStarvingSmithOrReorderingReplay()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var shop = scene.PlaceReady(28, 24, Building.Type.Bowyer);
            var smith = scene.PlaceReady(32, 24, Building.Type.WeaponSmith);
            var shopFlag = game.GetFlag(shop.FlagIndex);
            var smithFlag = game.GetFlag(smith.FlagIndex);
            const Resource.Type steel = Resource.Type.Steel;
            int wins = 0;
            for (int i = 0; i < 12000; ++i)
            {
                game.RandomInt();
                bool won = shop.WinsResourceBid(steel, 128, 128, smithFlag);
                if (won) ++wins;
                Assert.AreNotEqual(won, smith.WinsResourceBid(steel, 128, 128, shopFlag));
                Assert.AreEqual(won, shop.WinsResourceBid(steel, 128, 128, smithFlag));
                Assert.IsTrue(smith.WinsResourceBid(steel, 130, 128, shopFlag));
                Assert.IsFalse(shop.WinsResourceBid(steel, 127, 128, smithFlag));
            }
            System.Console.WriteLine($"Bowyer won {wins} of 12000 equal steel bids.");
            Assert.IsTrue(wins is > 7700 and < 8300);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SteelAtOneFlagCountsPreviousOrdersInTheSameTick()
    {
        var scene = new Scenario();
        try
        {
            scene.Castle.Inventory.SetCountOf(Resource.Type.Steel, 0);
            var shop = scene.PlaceReady(28, 24, Building.Type.Bowyer);
            var smith = scene.PlaceReady(32, 24, Building.Type.WeaponSmith);
            scene.LinkToCastle(shop);
            scene.LinkBuildings(shop, smith);
            scene.Advance(400);
            var flag = scene.Game.GetFlag(scene.Castle.FlagIndex);
            for (int i = 0; i < 6; i++)
                Assert.IsTrue(flag.DropResource(Resource.Type.Steel, 0));
            flag.Update();
            Assert.AreEqual(2u, shop.GetRequestedInStock(1));
            Assert.AreEqual(4u, smith.GetRequestedInStock(1));
            Assert.AreEqual(0, shop.GetMaxPriorityForResource(Resource.Type.Steel));
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void NextSteelDeliveryStillGoesToTheWaitingWorkshopAfterReload(bool preferBowyer, bool fromFlag)
    {
        var scene = new Scenario();
        scene.Game.RulesV46 = preferBowyer;
        scene.Game.RulesV68 = false; // Legacy ties were settled by rule 46.
        Game resumed = null;
        try
        {
            var store = scene.Castle.Inventory;
            store.SetCountOf(Resource.Type.Steel, 0);
            store.SetCountOf(Resource.Type.Coal, 5);
            var smith = scene.PlaceReady(28, 24, Building.Type.WeaponSmith);
            var shop = scene.PlaceReady(32, 24, Building.Type.Bowyer);
            scene.LinkToCastle(smith);
            scene.LinkBuildings(smith, shop);
            scene.Advance(400);
            if (fromFlag) Assert.IsTrue(scene.Game.GetFlag(scene.Castle.FlagIndex).DropResource(Resource.Type.Steel, 0));
            else store.PushResource(Resource.Type.Steel);
            var first = preferBowyer ? shop : smith;
            var waiting = preferBowyer ? smith : shop;
            scene.Advance(60, () => first.GetRequestedInStock(1) > 0);
            Assert.AreEqual(1u, first.GetRequestedInStock(1));
            scene.Advance(300);
            Assert.AreEqual(preferBowyer ? 0u : 1u, scene.Defender.RecentProduction(Resource.Type.Sword));
            Assert.IsGreaterThan(first.SteelPriority, waiting.SteelPriority);

            resumed = ReloadGame(scene.Game);
            resumed.SetSpeed(10);
            var next = resumed.GetBuilding(waiting.Index);
            Assert.AreEqual(waiting.SteelPriority, next.SteelPriority);
            resumed.GetBuilding(scene.Castle.Index).Inventory.PushResource(Resource.Type.Steel);
            uint end = resumed.GameTime + 60;
            while (resumed.GameTime < end && next.GetRequestedInStock(1) == 0) resumed.Update();
            Assert.AreEqual(1u, next.GetRequestedInStock(1));
        }
        finally
        {
            resumed?.Close();
            scene.Game.Close();
        }
    }
}
