using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SmelterUpdatesBothPrioritiesWithoutAllocatingPerTick()
    {
        var scene = new Scenario();
        try
        {
            var site = scene.PlaceReady(28, 24, Building.Type.GoldSmelter);
            scene.LinkToCastle(site);
            scene.Advance(300, () => site.AssignedWorker?.SerfState == Serf.State.Smelting);
            Assert.IsTrue(site.HasSerf);
            site.StockInit(0, Resource.Type.Coal, 8);
            site.StockInit(1, Resource.Type.GoldOre, 8);
            site.Update(scene.Game.Tick);
            Assert.AreEqual(96, site.GetMaxPriorityForResource(Resource.Type.Coal));
            Assert.AreEqual(255, site.GetMaxPriorityForResource(Resource.Type.GoldOre));
            site.SetInitialResourcesInStock(0, 1);
            site.SetInitialResourcesInStock(1, 2);
            site.Update(scene.Game.Tick);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; ++i) site.Update(scene.Game.Tick);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(127, site.GetMaxPriorityForResource(Resource.Type.Coal));
            Assert.AreEqual(63, site.GetMaxPriorityForResource(Resource.Type.GoldOre));
            site.SetInitialResourcesInStock(1, 8);
            site.Update(scene.Game.Tick);
            Assert.AreEqual(0, site.GetMaxPriorityForResource(Resource.Type.GoldOre));
            Assert.AreEqual(0L, bytes);
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod]
    public void SmelterWorksAtTheGoldCounter()
    {
        var scene = new Scenario();
        try
        {
            var site = scene.PlaceReady(28, 24, Building.Type.GoldSmelter);
            scene.LinkToCastle(site);
            scene.Advance(300, () => site.AssignedWorker?.SerfState == Serf.State.Smelting);
            site.SetInitialResourcesInStock(0, 4);
            site.SetInitialResourcesInStock(1, 4);
            scene.Advance(40, () => site.IsActive && site.AssignedWorker?.Animation == 129);
            Assert.IsTrue(site.IsActive);
            Assert.AreEqual(129, (int)site.AssignedWorker.Animation);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_SMELTER_SAVE") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, scene.Game));
        }
        finally { scene.Game.Close(); }
    }
}
