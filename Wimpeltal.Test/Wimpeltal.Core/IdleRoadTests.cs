using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize, TestCategory("HeadlessSmoke")]
public class IdleRoadTests
{
    [TestMethod]
    [DataRow(13, (int)Building.Type.None)]
    [DataRow(13, (int)Building.Type.Hut)]
    [DataRow(13, (int)Building.Type.Sawmill)]
    [DataRow(13, (int)Building.Type.Stock)]
    [DataRow(12, (int)Building.Type.Sawmill)]
    public void OnlyTheBuildingRushNeedsAdditionalPorters(int ruleset, int kind)
    {
        var match = OnlineMatch.Create(1, "8667715887436237", null, null, 2, 0, 4, ruleset: ruleset);
        var game = match.Game;
        var player = game.GetPlayer(1);
        try
        {
            // One bent six-step road. Use only regular online orders, including
            // the empty flag control and the delivery of actual building goods.
            const uint castle = 85, site = 595;
            uint source = game.Map.MoveDownRight(castle);
            uint end = game.Map.MoveDownRight(site);
            var type = (Building.Type)kind;
            Assert.IsTrue(match.Apply(1, [1, castle]));
            Assert.IsTrue(match.Apply(1, type == Building.Type.None ? [3, end] : [2, site, (uint)kind]));
            Assert.IsTrue(match.Apply(1, [4, source, 0, 3, 2, 2, 2, 2, 3]));
            var flag = game.GetFlagAtPosition(source);
            var other = game.GetFlagAtPosition(end);
            int maxBacklog = 0, maxCarriers = 0, lastDelivery = 0, lastWalking = 0;
            for (int i = 0; i < 45000; i += 20)
            {
                match.Advance(20);
                int count = (int)flag.FreeTransporterCount(Direction.Left);
                Assert.AreEqual((uint)count, other.FreeTransporterCount(Direction.Right));
                if (maxCarriers > 0) Assert.IsTrue(count > 0, "The road lost its last porter.");
                int backlog = flag.GetRoadBacklog(Direction.Left);
                maxBacklog = Math.Max(maxBacklog, backlog);
                maxCarriers = Math.Max(maxCarriers, count);
                foreach (var s in game.GetPlayerSerfs(player))
                {
                    if (s.SerfType != Serf.Type.Transporter) continue;
                    if (s.SerfState == Serf.State.Delivering && s.GetDelivery() > 0) lastDelivery = match.Tick;
                    if (s.SerfState == Serf.State.Transporting) lastWalking = match.Tick;
                }
            }
            Console.WriteLine($"Rule {ruleset}, {type}: peak queue {maxBacklog}, peak staff {maxCarriers}, " +
                $"last delivery {lastDelivery}, last transport step {lastWalking}.");
            if (type != Building.Type.None)
            {
                Assert.IsTrue(game.GetBuildingAtPosition(site).IsDone);
                Assert.IsTrue(lastDelivery > 0);
            }
            else Assert.AreEqual(0, lastDelivery);
            bool rush = type is Building.Type.Sawmill or Building.Type.Stock;
            Assert.AreEqual(rush, maxBacklog >= Serf.OverloadedRoadBacklog);
            Assert.AreEqual(rush ? 3 : 1, maxCarriers);
            Assert.AreEqual(1u, flag.FreeTransporterCount(Direction.Left));
            Assert.AreEqual(1, game.GetPlayerSerfs(player).Count(s => s.SerfState == Serf.State.IdleOnPath));
            // One normal journey to the other end fits in 25 seconds. Rule
            // 12 still spends over a minute checking both ends repeatedly.
            if (ruleset == 12) Assert.IsTrue(lastWalking - lastDelivery > 3000);
            else Assert.IsTrue(lastWalking - lastDelivery < 1250);
        }
        finally { game.Close(); }
    }
}

public partial class WarehouseRoutingTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OppositePickupKeepsHelperUntilTheWorkDisappears()
    {
        var home = AddFlag(1, 8, 14);
        var stop = AddFlag(2, 14, 14);
        Connect(home, stop, Direction.Right);
        FinishWarehouse(home);
        home.SetHasInventory();
        home.SetAcceptsSerfs(true);
        home.SetAcceptsResources(true);
        home.CompleteSerfRequest(Direction.Right);
        stop.CompleteSerfRequest(Direction.Left);
        var helper = RoadWorker(1, map.MoveLeft(stop.Position), (int)Direction.Left);
        RoadWorker(2, map.MoveRight(home.Position), (int)Direction.Right, 350);
        home.Update();
        stop.Update();
        Assert.IsTrue(home.DropResource(Resource.Type.Plank, stop.Index));
        home.Update();
        Assert.IsTrue(home.IsScheduled(Direction.Right));
        game.Update();
        Assert.AreEqual(2u, home.FreeTransporterCount(Direction.Right));
        Assert.AreEqual(2u, stop.FreeTransporterCount(Direction.Left));
        Assert.IsTrue(helper.WalkingWaitCounter >= 0);
        // Withdraw the last shipment before either porter gets there.
        var resource = Resource.Type.None;
        uint destination = 0;
        Assert.IsTrue(home.PickUpResource(home.ScheduledSlot(Direction.Right), ref resource, ref destination));
        Assert.AreEqual(Resource.Type.Plank, resource);
        home.PrioritizePickup(Direction.Right, player, pickedUp: true);
        for (int i = 0; i < 1200; ++i) game.Update();
        Assert.AreEqual(1u, home.FreeTransporterCount(Direction.Right));
        Assert.AreEqual(1u, stop.FreeTransporterCount(Direction.Left));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void RetiringPorterWaitsForLoadedColleagueThenReturnsExactlyOnce()
    {
        var home = AddFlag(1, 8, 14);
        var stop = AddFlag(2, 14, 14);
        Connect(home, stop, Direction.Right);
        var warehouse = FinishWarehouse(home).Inventory;
        home.SetHasInventory();
        home.SetAcceptsSerfs(true);
        home.SetAcceptsResources(true);
        home.CompleteSerfRequest(Direction.Right);
        stop.CompleteSerfRequest(Direction.Left);
        uint near = map.MoveLeft(stop.Position);
        var helper = RoadWorker(1, near, (int)Direction.Left);
        var loaded = RoadWorker(2, map.MoveLeft(near), (int)Direction.Left, 300, Resource.Type.Stone);
        uint stones = warehouse.GetCountOf(Resource.Type.Stone);
        game.Update();
        Assert.AreEqual(-1, helper.WalkingWaitCounter);
        Assert.AreEqual(near, helper.Position);
        Assert.AreEqual(helper.Index, map.GetSerfIndex(near));
        Assert.AreEqual(Resource.Type.Stone, loaded.TransportedResource);
        game.ReconcileRoadAssignments();
        bool returned = false;
        for (int i = 0; i < 5500; ++i)
        {
            game.Update();
            Assert.AreEqual(1u, home.FreeTransporterCount(Direction.Right));
            Assert.AreEqual(1u, stop.FreeTransporterCount(Direction.Left));
            returned |= helper.SerfState == Serf.State.Walking && helper.Position == home.Position;
        }
        Assert.IsTrue(returned);
        Assert.AreEqual(stones + 1, warehouse.GetCountOf(Resource.Type.Stone));
        Assert.AreEqual(Serf.State.IdleOnPath, loaded.SerfState);
    }
}
