using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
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
            Assert.AreEqual(fairShare ? 3 : 9, first);
            Assert.AreEqual(fairShare ? 3 : 0, second);
            Assert.AreEqual(game.RulesV54 ? 3u : fairShare ? 2u : 0u, store.GetCountOf(Resource.Type.Bow));
            Assert.AreEqual(fairShare && !game.RulesV54 ? 1u : 0u, bowyer.GetResourceCountInStock(1));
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
