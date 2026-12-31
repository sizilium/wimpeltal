using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class NoToolEconomyTests
{
    [TestMethod]
    public void SuppliesRoundFractionalAmountsOnceAndPreserveExactValues()
    {
        var game = HeadlessGame.Create("8667715887436237");
        try
        {
            var stock = game.CreateInventory(123);
            stock.ApplySuppliesPreset(5);
            Assert.AreEqual(16u, stock.GetCountOf(Resource.Type.Plank));
            Assert.AreEqual(20u, stock.GetCountOf(Resource.Type.Sword));
            Assert.AreEqual(1u, stock.GetCountOf(Resource.Type.Pig));
            stock.ApplySuppliesPreset(15);
            Assert.AreEqual(33u, stock.GetCountOf(Resource.Type.Plank));
            stock.ApplySuppliesPreset(40);
            Assert.AreEqual(200u, stock.GetCountOf(Resource.Type.Plank));
            Assert.AreEqual(100u, stock.GetCountOf(Resource.Type.Stone));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SailorsAndOtherCivilianJobsNeedOnlyAReserveWorkerButKnightsNeedEquipment()
    {
        var game = HeadlessGame.Create("8667715887436237");
        try
        {
            var inventory = game.CreateInventory(123);
            inventory.Player = 0;
            foreach (uint supplies in new uint[] { 0, 5, 10, 20, 35, 40 })
            {
                inventory.ApplySuppliesPreset(supplies);
                Assert.AreEqual(0u, inventory.GetCountOf(Resource.Type.Boat));
                for (var tool = Resource.Type.Shovel; tool <= Resource.Type.Pincer; tool++)
                    Assert.AreEqual(0u, inventory.GetCountOf(tool));
            }
            for (var item = Resource.Type.Fish; item <= Resource.Type.Shield; item++)
                inventory.SetCountOf(item, 0);

            foreach (var job in new[] { Serf.Type.Digger, Serf.Type.Builder, Serf.Type.Lumberjack,
                Serf.Type.Sawmiller, Serf.Type.Stonecutter, Serf.Type.Miner, Serf.Type.Fisher,
                Serf.Type.Butcher, Serf.Type.Farmer, Serf.Type.WeaponSmith, Serf.Type.Geologist })
            {
                var worker = inventory.SpawnSerfGeneric();
                Assert.AreEqual(1u, inventory.SerfPotentialCount(job));
                Assert.IsTrue(inventory.SpecializeSerf(worker, job), job.ToString());
                Assert.AreEqual(0u, inventory.AvailableWorkerCount);
            }
            var reserve = inventory.SpawnSerfGeneric();
            Assert.IsFalse(inventory.SpecializeSerf(reserve, Serf.Type.Toolmaker));
            Assert.IsFalse(inventory.SpecializeSerf(reserve, Serf.Type.BoatBuilder));
            Assert.AreEqual(1u, inventory.SerfPotentialCount(Serf.Type.Sailor));
            inventory.PushResource(Resource.Type.Boat);
            Assert.AreEqual(0u, inventory.GetCountOf(Resource.Type.Boat));
            Assert.IsTrue(inventory.SpecializeSerf(reserve, Serf.Type.Sailor));
            Assert.AreEqual(0u, inventory.GetCountOf(Resource.Type.Boat));
            reserve = inventory.SpawnSerfGeneric();
            inventory.PushResource(Resource.Type.Sword);
            Assert.IsFalse(inventory.PromoteSerfToKnight(reserve));
            inventory.PushResource(Resource.Type.Shield);
            Assert.IsTrue(inventory.PromoteSerfToKnight(reserve));
            Assert.AreEqual(0u, inventory.GetCountOf(Resource.Type.Sword));
            Assert.AreEqual(0u, inventory.GetCountOf(Resource.Type.Shield));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void WaterRouteRecruitsASailorFromTheReserveWithoutBoatStock()
    {
        var terrain = new Map(new MapGeometry(3), null);
        var generator = new FlatGrassMapGenerator(terrain);
        var tiles = generator.GetLandscape();
        for (uint x = 20; x < 24; ++x)
        for (uint y = 14; y <= 19; ++y)
        {
            var tile = tiles[terrain.Position(x, y)];
            tile.TypeUp = tile.TypeDown = Map.Terrain.Water0;
        }
        terrain.InitTiles(generator);
        var game = new Game(terrain);
        try
        {
            var map = game.Map;
            var player = game.InsertPlayer(0, 0, 10);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.CreateBuilding(0);
            game.CreateFlag(0);
            game.CreateSerf(0);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
            var inventory = game.GetPlayerInventories(player).Single();
            var castle = game.GetFlag(inventory.Flag);
            var near = map.Position(20, 17);
            var far = map.Position(24, 17);
            Assert.IsTrue(game.BuildFlag(near, player));
            Assert.IsTrue(game.BuildFlag(far, player));
            Connect(castle.Position, near);
            Connect(near, far);
            var dock = game.GetFlagAtPosition(near);
            Assert.IsTrue(dock.IsWaterPath(Direction.Right));
            Assert.IsFalse(inventory.HasSerf(Serf.Type.Sailor));
            Assert.AreEqual(0u, inventory.GetCountOf(Resource.Type.Boat));
            bool walking = false, rowing = false, loaded = false;
            void Step()
            {
                var sailor = game.Serfs.FirstOrDefault(s => s.SerfType == Serf.Type.Sailor);
                if (sailor == null || sailor.Animation is < 0 or >= 81 || sailor.Counter < 20 ||
                    sailor.SerfState is not (Serf.State.Walking or Serf.State.Transporting))
                {
                    game.Update();
                    return;
                }
                var state = sailor.SerfState;
                int before = sailor.Counter;
                var tick = game.Tick;
                game.Update();
                int delta = (ushort)(game.Tick - tick);
                if (delta == 0 || state != sailor.SerfState || before <= (5 * delta + 1) / 2) return;
                bool afloat = state == Serf.State.Transporting;
                Assert.AreEqual(afloat ? (5 * delta + (tick & 1)) / 2 : delta, before - sailor.Counter);
                walking |= !afloat;
                rowing |= afloat && sailor.GetDelivery() == 0;
                loaded |= afloat && sailor.GetDelivery() == (int)Resource.Type.Stone + 1;
            }
            for (int i = 0; i < 5000 && dock.FreeTransporterCount(Direction.Right) == 0; ++i)
                Step();
            Assert.IsTrue(dock.FreeTransporterCount(Direction.Right) > 0);
            Assert.IsTrue(game.Serfs.Any(s => s.SerfType == Serf.Type.Sailor));
            Assert.AreEqual(0u, inventory.GetCountOf(Resource.Type.Boat));

            uint initialStone = inventory.GetCountOf(Resource.Type.Stone);
            Assert.IsTrue(game.GetFlagAtPosition(far).DropResource(Resource.Type.Stone, castle.Index));
            for (int i = 0; i < 5000 && inventory.GetCountOf(Resource.Type.Stone) == initialStone; ++i)
                Step();
            Assert.AreEqual(initialStone + 1, inventory.GetCountOf(Resource.Type.Stone));

            Assert.IsTrue(walking, "No approach on land");
            Assert.IsTrue(rowing, "No empty crossing");
            Assert.IsTrue(loaded, "No stone cargo");

            // Branch off the same route for a direct delivery to a waterfront site.
            using (var delivery = new MemoryStream())
            {
                GameSave.Write(delivery, game);
                delivery.Position = 0;
                var branch = HeadlessGame.Load(delivery);
                try
                {
                    Assert.IsTrue(branch.BuildBuilding(branch.Map.MoveUpLeft(near), Building.Type.Lumberjack, branch.GetPlayer(0)));
                    Assert.IsTrue(branch.GetFlagAtPosition(far).DropResource(Resource.Type.Plank, dock.Index));
                if (Environment.GetEnvironmentVariable("WIMPELTAL_PIER_SAVE") is { } pierPath)
                    Assert.IsTrue(GameStore.Instance.Save(pierPath, branch));
                    bool outbound = false, returning = false;
                    var driver = branch.Serfs.Single(s => s.SerfType == Serf.Type.Sailor);
                    for (int i = 0; i < 5000; ++i)
                    {
                        branch.Update();
                        if (driver.SerfState != Serf.State.Delivering)
                        {
                            if (returning) break;
                            continue;
                        }
                        Assert.AreEqual(near, driver.Position);
                        Assert.AreEqual((int)Direction.Right, driver.WalkingDirection);
                        if (!outbound)
                        {
                            using var snapshot = new MemoryStream();
                            GameSave.Write(snapshot, branch);
                            snapshot.Position = 0;
                            var reloaded = HeadlessGame.Load(snapshot);
                            try
                            {
                                var same = reloaded.Serfs.Single(s => s.SerfType == Serf.Type.Sailor);
                                Assert.AreEqual(Serf.State.Delivering, same.SerfState);
                                Assert.AreEqual(driver.Position, same.Position);
                                Assert.AreEqual(driver.WalkingDirection, same.WalkingDirection);
                            }
                            finally { reloaded.Close(); }
                        }
                        outbound |= driver.WalkingWaitCounter == 0;
                        returning |= driver.WalkingWaitCounter != 0;
                    }
                    Assert.IsTrue(outbound && returning);
                    Assert.AreNotEqual(Serf.State.Delivering, driver.SerfState);
                }
                finally { branch.Close(); }
            }

            // A worker assigned beyond the water must board the same boat.
            // No land route exists, even after restoring a crossing.
            for (uint x = 24; x <= 27; ++x) map.SetOwner(map.Position(x, 17), player.Index);
            var island = map.Position(27, 17);
            Assert.IsTrue(game.BuildFlag(island, player));
            Connect(far, island);
            bool aboard = false, queued = false;
            for (int i = 0; i < 5000 && game.GetFlagAtPosition(far).FreeTransporterCount(Direction.Right) == 0; ++i)
            {
                game.Update();
                if (!queued && game.Serfs.Any(s => s.WaitingForFerry))
                {
                    queued = true;
                    if (System.Environment.GetEnvironmentVariable("WIMPELTAL_QUEUE_SAVE") is { } queuePath)
                        Assert.IsTrue(GameStore.Instance.Save(queuePath, game));
                    AssertArrivalAfterReload();
                }
                if (aboard || !game.Serfs.Any(s => s.SerfType == Serf.Type.Transporter &&
                    s.SerfState == Serf.State.Walking && map.IsInWater(s.Position))) continue;
                aboard = true;
                var ferry = game.Serfs.Single(s => s.Passenger != null);
                if (System.Environment.GetEnvironmentVariable("WIMPELTAL_PASSENGER_SAVE") is { } passengerPath)
                    Assert.IsTrue(GameStore.Instance.Save(passengerPath, game));
                Assert.AreEqual(0, ferry.GetDelivery());
                Assert.AreEqual(Serf.Type.Transporter, ferry.Passenger.SerfType);
                Assert.IsFalse(game.CanDemolishRoad(map.Position(22, 17), player));
                AssertArrivalAfterReload();
                AssertCrossingLostWithItsShore(ferry.Passenger.Index, false);
                AssertCrossingLostWithItsShore(ferry.Passenger.Index, true);
            }
            Assert.IsTrue(queued, "Nobody reached the ferry queue");
            Assert.IsTrue(aboard, "No passenger crossing");
            Assert.AreEqual(1u, game.GetFlagAtPosition(far).FreeTransporterCount(Direction.Right));
            Assert.IsTrue(game.CanDemolishRoad(map.Position(22, 17), player));

            void AssertArrivalAfterReload()
            {
                using var save = new MemoryStream();
                GameSave.Write(save, game);
                save.Position = 0;
                var restored = HeadlessGame.Load(save);
                try
                {
                    for (int j = 0; j < 5000 && restored.GetFlagAtPosition(far).FreeTransporterCount(Direction.Right) == 0; ++j)
                        restored.Update();
                    Assert.AreEqual(1u, restored.GetFlagAtPosition(far).FreeTransporterCount(Direction.Right));
                }
                finally { restored.Close(); }
            }

            // Conquest removes an occupied crossing without asking CanDemolishRoad.
            void AssertCrossingLostWithItsShore(uint passenger, bool rules)
            {
                using var save = new MemoryStream();
                GameSave.Write(save, game);
                save.Position = 0;
                var lost = HeadlessGame.Load(save);
                try
                {
                    lost.TransportRulesV9 = rules;
                    // Next to the bank he can still step out, so wait for the open water.
                    for (int j = 0; j < 400 && lost.GetSerf(passenger).Position != map.Position(22, 17); ++j) lost.Update();
                    Assert.AreEqual(map.Position(22, 17), lost.GetSerf(passenger).Position);
                    Assert.IsTrue(lost.Map.IsInWater(lost.GetSerf(passenger).Position));
                    typeof(Game).GetMethod("DemolishRoad", System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance, [typeof(uint)]).Invoke(lost, [map.Position(22, 17)]);
                    for (int j = 0; j < 4000; ++j) lost.Update();
                    var rider = lost.GetSerf(passenger);
                    Assert.AreEqual(!rules, rider != null && lost.Map.IsInWater(rider.Position));
                }
                finally { lost.Close(); }
            }

            void Connect(uint start, uint end)
            {
                var road = new Road();
                road.Start(start);
                for (var pos = start; pos != end; pos = map.MoveRight(pos))
                    road.Extend(map, Direction.Right);
                Assert.IsTrue(game.BuildRoad(road, player));
            }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void PriorityStepsSkipRetiredGoodsWithoutChangingOtherRanks()
    {
        var game = HeadlessGame.Create("8667715887436237");
        try
        {
            var player = game.GetPlayer(0);
            var ranks = player.GetFlagPriorities();
            var pig = ranks[Resource.Type.Pig];
            var shield = ranks[Resource.Type.Shield];
            player.MoveTransportItemPriority(true, false, ranks, Resource.Type.Pig);
            Assert.AreEqual(shield, ranks[Resource.Type.Pig]);
            Assert.AreEqual(pig, ranks[Resource.Type.Shield]);
            player.MoveTransportItemPriority(false, true, ranks, Resource.Type.Pig);
            Assert.AreEqual(1, (int)ranks[Resource.Type.Pig]);
            CollectionAssert.AreEqual(Enumerable.Range(1, Global.NUM_RESOURCE_TYPES).ToArray(),
                Enumerable.Range(0, Global.NUM_RESOURCE_TYPES).Select(i => (int)ranks[i]).OrderBy(i => i).ToArray());
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OldSaveRetiresWorkshopAndWorkerAndPreservesOtherDeliveries(bool shipyard)
    {
        var workshop = shipyard ? Building.Type.Boatbuilder : Building.Type.ToolMaker;
        var job = shipyard ? Serf.Type.BoatBuilder : Serf.Type.Toolmaker;
        var retired = shipyard ? Resource.Type.Boat : Resource.Type.Pick;
        var game = HeadlessGame.Create("8667715887436237");
        try
        {
            for (int i = 0; i < 2000 && !game.Inventories.Any(); ++i) game.Update();
            var inventory = game.Inventories.First();
            var player = game.GetPlayer(inventory.Player);
            var flag = game.GetFlag(inventory.Flag);
            var site = game.Map.Geometry.First(pos => game.CanBuildBuilding(pos, Building.Type.Sawmill, player));
            Assert.IsFalse(game.CanBuildBuilding(site, workshop, player));
            Assert.IsNull(game.PlaceBuilding(site, workshop, player));
            var building = game.PlaceBuilding(site, Building.Type.Sawmill, player);
            var worker = inventory.SpawnSerfGeneric();
            worker.SerfType = job;
            inventory.GetAllResources()[retired] = 5;
            inventory.AddToQueue(Resource.Type.Fish, 0);
            inventory.AddToQueue(Resource.Type.Plank, 0);
            Assert.IsFalse(flag.DropResource(retired, 0));
            Assert.IsTrue(flag.DropResource(Resource.Type.Fish, 0));
            Assert.IsTrue(flag.DropResource(Resource.Type.Stone, 0));
            using var saved = new MemoryStream();
            GameSave.Write(saved, game);
            string text = Encoding.ASCII.GetString(saved.ToArray());
            void Patch(string section, string key, int value)
            {
                string pattern = @"(\[" + Regex.Escape(section) + @"\][^\[]*?\s" + Regex.Escape(key) + @"\s*=\s*)\d+";
                Assert.IsTrue(Regex.IsMatch(text, pattern), section + " " + key);
                text = Regex.Replace(text, pattern, m => m.Groups[1].Value + value);
            }
            Patch($"building {building.Index}", "type", (int)workshop);
            Patch($"inventory {inventory.Index}", "queue.type", (int)retired);
            Patch($"flag {flag.Index}", "slot.type", (int)retired);
            using var legacy = new MemoryStream(Encoding.ASCII.GetBytes(text));
            var loaded = HeadlessGame.Load(legacy);
            try
            {
                var stock = loaded.GetInventory(inventory.Index);
                Assert.AreEqual(0u, stock.GetCountOf(retired));
                Assert.AreEqual(Resource.Type.Plank, stock.GetQueuedResources().Single().Resource);
                Assert.AreEqual(Resource.Type.None, loaded.GetFlag(flag.Index).GetResourceAtSlot(0));
                Assert.AreEqual(Resource.Type.Stone, loaded.GetFlag(flag.Index).GetResourceAtSlot(1));
                Assert.IsFalse(loaded.Map.HasBuilding(site));
                Assert.AreEqual(Serf.Type.Generic, loaded.GetSerf(worker.Index).SerfType);
                Assert.AreEqual(Serf.State.IdleInStock, loaded.GetSerf(worker.Index).SerfState);
                Assert.AreEqual(0u, loaded.GetPlayer(player.Index).GetSerfCount(job));
                using var migrated = new MemoryStream();
                GameSave.Write(migrated, loaded);
                migrated.Position = 0;
                var replay = HeadlessGame.Load(migrated);
                try
                {
                    for (int i = 0; i < 1000; i++) replay.Update();
                    Assert.IsFalse(replay.Serfs.Any(s => s.SerfType == job));
                    Assert.IsFalse(replay.Buildings.Any(b => b.BuildingType == workshop));
                }
                finally { replay.Close(); }
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }
}
