using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleTandemAllowsRoadPickupDuringThePass()
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            var store = s.Castle.Inventory;
            var flag = game.GetFlag(store.Flag);
            var depot = s.PlaceReady(27, 24, Building.Type.Stock);
            s.LinkToCastle(depot);
            s.Advance(120);
            Assert.IsTrue(flag.HasTransporter(Direction.Right));
            var good = Resource.Type.GoldOre;
            store.SetCountOf(good, 5);
            int queued = 0;
            bool pickup = false;
            bool pickedUp = false;
            s.Advance(500, () =>
            {
                while (queued < 5 && !store.IsQueueFull())
                {
                    store.AddToQueue(good, depot.FlagIndex);
                    queued++;
                }
                var road = game.GetSerfAtPosition(s.Map.MoveRight(flag.Position));
                if (store.GateTrip >= 2 && road?.FlagPickupDirection == Direction.Left)
                {
                    Assert.AreNotEqual(road.Index, s.Map.GetSerfIndex(flag.Position));
                    pickup |= game.GetSerfAtPosition(flag.Position)?.SerfState == Serf.State.LeavingBuilding;
                    pickedUp |= road.TransportedResource == good;
                }
                return depot.Inventory?.GetCountOf(good) == 5;
            });
            Assert.AreEqual(5u, depot.Inventory.GetCountOf(good));
            Assert.AreEqual(0u, store.GetCountOf(good));
            Assert.IsTrue(pickup);
            Assert.IsTrue(pickedUp);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleTandemResumesInTheMiddleOfAPass()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var store = scene.Castle.Inventory;
            store.SetCountOf(Resource.Type.Stone, 3);
            store.AddToQueue(Resource.Type.Stone, 0);
            store.AddToQueue(Resource.Type.Stone, 0);
            scene.Advance(120, () => store.GateTrip == 2);
            Assert.AreEqual(2u, store.GateTrip);
            store.AddToQueue(Resource.Type.Stone, 0);
            using var memory = new System.IO.MemoryStream();
            GameSave.Write(memory, game);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_TANDEM") is { Length: > 0 } file)
                System.IO.File.WriteAllBytes(file, memory.ToArray());
            memory.Position = 0;
            var loaded = HeadlessGame.Load(memory);
            try
            {
                loaded.Resume();
                loaded.SetSpeed(10);
                var copy = loaded.GetInventory(store.Index);
                Assert.AreEqual(store.GatePorter, copy.GatePorter);
                Assert.AreEqual(store.GateTrip, copy.GateTrip);
                for (int i = 0; i < 1000 && (store.GateTrip != 0 || copy.GateTrip != 0); ++i)
                {
                    game.Update();
                    loaded.Update();
                    Assert.AreEqual(store.GateTrip, copy.GateTrip);
                    Assert.AreEqual(game.GetFlag(store.Flag).ResourceCount, loaded.GetFlag(copy.Flag).ResourceCount);
                }
                Assert.AreEqual(3, loaded.GetFlag(copy.Flag).ResourceCount);
                Assert.AreEqual(0u, copy.GateTrip);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(63)]
    [DataRow(64)]
    public void CastleTandemSnapshotKeepsBothWalkers(int rule)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, Scenario.Seed, null, null, ruleset: rule);
        var host = Create(0);
        var guest = Create(1);
        try
        {
            Assert.IsTrue(host.Apply(0, [1, host.Sites[0]]));
            var home = host.Game.GetBuildingAtPosition(host.Sites[0]);
            for (int i = 0; i < 2500 && !home.IsDone; ++i) host.Advance(1);
            Assert.IsTrue(home.IsDone);
            var store = home.Inventory;
            store.AddToQueue(Resource.Type.Stone, 0);
            store.AddToQueue(Resource.Type.Plank, 0);
            for (int i = 0; i < 2500 && host.Game.GetFlag(store.Flag).ResourceCount < 1; ++i) host.Advance(1);
            host.Advance(1);
            Assert.AreEqual(rule == 64 ? 2u : 0u, store.GateTrip);
            Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(host)));
            Assert.AreEqual(store.GateTrip, guest.Game.GetInventory(store.Index).GateTrip);
            host.Advance(800);
            guest.Advance(800);
            Assert.AreEqual(host.Checksum(), guest.Checksum());
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void CastleTandemYieldsToTheLastSlotOrAnOutgoingWorker(bool outgoing)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var store = scene.Castle.Inventory;
            var flag = game.GetFlag(store.Flag);
            store.SetCountOf(Resource.Type.Plank, 50);
            store.SetCountOf(Resource.Type.Stone, 50);
            store.AddToQueue(Resource.Type.Plank, 0);
            store.AddToQueue(Resource.Type.Stone, 0);
            scene.Advance(100, () => flag.ResourceCount == 1);
            Assert.AreEqual(1u, store.GateTrip);
            if (outgoing)
                Assert.IsNotNull(store.CallCivilian(Serf.Type.Transporter));
            else
                while (flag.DropResource(Resource.Type.Coal, 0)) { }
            game.Update();
            Assert.AreEqual(0u, store.GateTrip);
            Assert.IsTrue(store.HasResourceInQueue());
            Assert.IsFalse(game.Map.HasSerf(flag.Position));
            if (outgoing) store.SerfAway();
            else
            {
                var item = Resource.Type.None;
                uint destination = 0;
                Assert.IsTrue(flag.PickUpResource(1, ref item, ref destination));
            }
            scene.Advance(100, () => flag.GetResourceAtSlot(1) == Resource.Type.Stone);
            Assert.AreEqual(Resource.Type.Stone, flag.GetResourceAtSlot(1));
            Assert.IsFalse(store.HasResourceInQueue());
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleTandemCarriesFiveGoodsInThreeRounds()
    {
        uint Deliver(bool current)
        {
            var scene = new Scenario();
            var game = scene.Game;
            try
            {
                game.RulesV64 = current;
                var store = scene.Castle.Inventory;
                var flag = game.GetFlag(scene.Castle.FlagIndex);
                var goods = new[] { Resource.Type.Plank, Resource.Type.Stone, Resource.Type.Steel,
                    Resource.Type.Wheat, Resource.Type.Coal, Resource.Type.Fish };
                foreach (var good in goods) store.SetCountOf(good, 50);
                var trips = new List<uint>();
                var carriers = new List<uint>();
                uint start = game.GameTime, fifth = 0;
                int queued = 0;
                var delivered = new List<Resource.Type>();
                scene.Advance(900, () =>
                {
                    while (queued < goods.Length && !store.IsQueueFull()) store.AddToQueue(goods[queued++], 0);
                    if (flag.ResourceCount > 0)
                    {
                        var resource = Resource.Type.None;
                        uint destination = 0;
                        Assert.IsTrue(flag.PickUpResource(0, ref resource, ref destination));
                        delivered.Add(resource);
                        if (delivered.Count == 5) fifth = game.GameTime - start;
                    }
                    var outside = game.GetSerfAtPosition(flag.Position);
                    if (outside is { SerfState: Serf.State.LeavingBuilding } && trips.Count == delivered.Count)
                    {
                        trips.Add(store.GateTrip);
                        carriers.Add(outside.Index);
                        if (store.GateTrip >= 2)
                        {
                            var returning = game.GetSerfAtPosition(scene.Castle.Position);
                            Assert.AreEqual(Serf.State.EnteringBuilding, returning?.SerfState);
                            Assert.AreNotEqual(outside.Index, returning.Index);
                        }
                    }
                    return delivered.Count == goods.Length && !game.Map.HasSerf(flag.Position) && !game.Map.HasSerf(scene.Castle.Position);
                });
                Console.WriteLine($"Rule {(current ? 64 : 63)}: {fifth}s, trips {string.Join(",", trips)}, porters {string.Join(",", carriers)}");
                CollectionAssert.AreEqual(goods, delivered);
                Assert.IsFalse(store.HasResourceInQueue());
                Assert.AreEqual(0u, store.GetSerfQueueLength());
                Assert.AreEqual(0u, store.GateTrip);
                Assert.AreEqual(0u, store.GatePorter);
                Assert.AreEqual(1, game.Serfs.Count(s => s.SerfType == Serf.Type.TransporterInventory));
                if (current)
                {
                    CollectionAssert.AreEqual(new uint[] {1,2,3,4,5,0}, trips);
                    Assert.AreEqual(2, carriers.Distinct().Count());
                    CollectionAssert.AreEqual(new[] {carriers[0], carriers[1], carriers[0], carriers[1], carriers[0], carriers[0]}, carriers);
                }
                else Assert.AreEqual(1, carriers.Distinct().Count());
                return fifth;
            }
            finally { game.Close(); }
        }
        Assert.IsLessThan(Deliver(false), Deliver(true));
    }
}
