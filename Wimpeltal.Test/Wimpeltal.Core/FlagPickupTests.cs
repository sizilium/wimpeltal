using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    public partial class WarehouseRoutingTests
    {
        [TestMethod]
        public void FlagPickupInAiTrafficKeepsTheRoadCarrierOnItsOwnTile()
        {
            var simulation = HeadlessGame.Create("8667715887436237");
            try
            {
                int pickups = 0;
                simulation.SetSpeed(8);
                while (simulation.GameTime < 1800)
                {
                    simulation.Update();
                    foreach (var carrier in simulation.Serfs)
                    {
                        if (carrier.FlagPickupDirection == Direction.None ||
                            carrier.Counter != Serf.FlagPickupDuration)
                            continue;
                        ++pickups;
                        uint pos = carrier.Position;
                        Assert.AreEqual(carrier.Index, simulation.Map.GetSerfIndex(pos));
                        Assert.IsFalse(simulation.Map.HasFlag(pos));
                        Assert.IsTrue(simulation.Map.HasFlag(simulation.Map.Move(pos, carrier.FlagPickupDirection)));
                        Assert.AreEqual(Resource.Type.None, carrier.TransportedResource);
                        var flag = simulation.GetFlagAtPosition(simulation.Map.Move(pos, carrier.FlagPickupDirection));
                        Assert.AreNotEqual(Resource.Type.None, flag.GetResourceAtSlot(carrier.FlagPickupSlot));
                    }
                }
                Assert.IsTrue(pickups > 0, $"AI pickups: {pickups}");
                System.Console.WriteLine($"AI pickups: {pickups}");
            }
            finally
            {
                simulation.Close();
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void ShoulderLoadDoesNotDropOnWaitingLoopsOrFullFlags()
        {
            var flag = AddFlag(1, 15, 14);
            var carrier = RoadWorker(1, flag.Position, (int)Direction.Left, 4, Resource.Type.Plank);
            const int held = Render.FlagPickupPose.LiftSteps;
            Assert.AreEqual(1, Render.FlagPickupPose.RoadLiftPhase(carrier));
            while (flag.HasEmptySlot())
                Assert.IsTrue(flag.DropResource(Resource.Type.Stone, 0));
            Assert.AreEqual(held, Render.FlagPickupPose.RoadLiftPhase(carrier));
            for (int d = 0; d < 6; d++)
            {

                foreach (int animation in new[] { 81 + d, 110 + d })
                {
                    int id = 2 + d * 2 + (animation >= 110 ? 1 : 0);
                    var stop = AddFlag(id, (uint)(8 + d * 3), animation < 110 ? 18u : 21u);
                    var waiting = AddCarrier(id, stop.Position,
                        Serf.State.Transporting, ("state.res", (int)Resource.Type.Lumber),
                        ("state.dest", 0), ("state.dir", animation < 110 ? d - 6 : d),
                        ("state.dir1", 0), ("state.wait_counter", -1), ("counter", 2),
                        ("animation", animation));
                    Assert.AreEqual(held, Render.FlagPickupPose.RoadLiftPhase(waiting));
                }
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void ShoulderLoadStaysUpUntilFullFlagAcceptsItOnce()
        {
            var stop = AddFlag(1, 15, 14);
            while (stop.HasEmptySlot())
                Assert.IsTrue(stop.DropResource(Resource.Type.Stone, 0));
            var carrier = RoadWorker(1, stop.Position, (int)Direction.Left, 4, Resource.Type.Steel, -1);
            game.SetSpeed(2);
            int retries = 0;
            for (int tick = 0; tick < 110; tick++)
            {
                int before = carrier.Counter;
                game.Update();
                if (carrier.Counter > before) retries++;
                Assert.AreEqual(Resource.Type.Steel, carrier.TransportedResource);
                Assert.AreEqual(Render.FlagPickupPose.LiftSteps, Render.FlagPickupPose.RoadLiftPhase(carrier));
            }
            Assert.IsTrue(retries >= 3);
            var resource = Resource.Type.None;
            uint destination = 0;
            Assert.IsTrue(stop.PickUpResource(0, ref resource, ref destination));
            for (int tick = 0; tick < 40 && carrier.SerfState == Serf.State.Transporting; tick++)
                game.Update();
            Assert.AreEqual(Serf.State.Walking, carrier.SerfState);
            Assert.AreEqual(Resource.Type.Steel, stop.GetResourceAtSlot(0));
            for (int i = 1; i < Global.FLAG_MAX_RES_COUNT; i++)
                Assert.AreEqual(Resource.Type.Stone, stop.GetResourceAtSlot(i));
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void SurplusCarrierNeverBlocksAFullFlag(bool rules)
        {
            // Goods wait for the road to the right. The surplus carrier arrives from
            // the left and holds the only tile from which the other one can fetch them.
            game.TransportRulesV9 = rules;
            var west = AddFlag(1, 10, 14);
            var full = AddFlag(2, 15, 14);
            var store = AddFlag(3, 20, 14);
            Connect(west, full, Direction.Right);
            Connect(full, store, Direction.Right);
            FinishWarehouse(store);
            store.SetHasInventory();
            store.SetAcceptsResources(true);
            foreach (var flag in new[] { store, full, west }) flag.Update();
            while (full.HasEmptySlot())
                Assert.IsTrue(full.DropResource(Resource.Type.Stone, store.Index));
            full.Update();
            var surplus = RoadWorker(1, full.Position, (int)Direction.Left, 4, Resource.Type.Steel, -1);
            RoadWorker(2, map.Position(17, 14), (int)Direction.Right, 4);
            game.SetSpeed(2);
            int seen = 0, before = Goods();
            for (int tick = 0; tick < 6000; tick++)
            {
                game.Update();
                if (full.HasEmptySlot()) seen++;
            }
            Assert.AreEqual(rules, seen > 0);
            Assert.AreEqual(rules, surplus.TransportedResource == Resource.Type.None);
            if (!rules) Assert.AreEqual(before, Goods());

            int Goods()
            {
                int count = 0;
                for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; i++)
                    if (full.GetResourceAtSlot(i) != Resource.Type.None) count++;
                return count;
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void ShoulderLoadOnlyRisesOnFreshPickup(bool retry)
        {
            var source = AddFlag(1, 15, 14);
            var end = AddFlag(2, 10, 14);
            Connect(end, source, Direction.Right);
            FinishWarehouse(end);
            end.SetHasInventory();
            end.SetAcceptsResources(true);
            end.Update();
            source.Update();
            if (!retry)
            {
                Assert.IsTrue(source.DropResource(Resource.Type.Plank, end.Index));
                source.Update();
                Assert.IsTrue(source.IsScheduled(Direction.Left));
            }
            var carrier = RoadWorker(1, source.Position, (int)Direction.Left - (retry ? 6 : 0),
                resource: retry ? Resource.Type.Plank : Resource.Type.None);
            game.SetSpeed(2);
            game.Update();
            Assert.AreEqual(map.MoveLeft(source.Position), carrier.Position);
            Assert.AreEqual(Resource.Type.Plank, carrier.TransportedResource);
            Assert.AreEqual(!retry, carrier.LiftedAtFlag);
            var initial = Render.FlagPickupPose.RoadLiftPhase(carrier);
            Assert.AreEqual(retry, initial == Render.FlagPickupPose.LiftSteps);
            for (int i = 0; i < 18; i++) game.Update();
            Assert.AreEqual(Render.FlagPickupPose.LiftSteps, Render.FlagPickupPose.RoadLiftPhase(carrier));
        }

        Serf RoadWorker(int index, uint position, int direction, int counter = 0,
            Resource.Type resource = Resource.Type.None, int wait = 0)
            => AddCarrier(index, position, Serf.State.Transporting, ("state.res", (int)resource),
                ("state.dest", 0), ("state.dir", direction), ("state.dir1", 0),
                ("state.wait_counter", wait), ("counter", counter),
                ("animation", direction < 0 ? 87 + direction : 4));

        (Flag Source, Flag End, Serf Worker, Serf Waiting) SetupFlagPickup(bool retry = false,
            Resource.Type cargo = Resource.Type.None, int wait = 0, bool moving = false, bool trained = false)
        {
            var source = AddFlag(1, 15, 14);
            var end = AddFlag(2, 10, 14);
            var other = AddFlag(3, 19, 14);
            Connect(end, source, Direction.Right);
            Connect(source, other, Direction.Right);
            FinishWarehouse(end);
            end.SetHasInventory();
            end.SetAcceptsResources(true);
            end.Update();
            source.Update();
            other.Update();
            Assert.IsTrue(source.DropResource(Resource.Type.Plank, other.Index));
            Assert.IsTrue(source.DropResource(Resource.Type.GoldBar, end.Index));
            source.Update();
            Assert.IsTrue(source.IsScheduled(Direction.Left));
            Assert.AreEqual(1u, source.ScheduledSlot(Direction.Left));
            Serf worker;
            if (trained)
            {
                var house = game.PlaceBuilding(map.MoveUpLeft(other.Position), Building.Type.Residence, player);
                Assert.IsNotNull(house);
                for (int i = 0; i < 32 && !house.IsDone; ++i) house.BuildProgress();
                house.TrainingCarrier = 1;
                worker = AddCarrier(1, map.MoveLeft(source.Position), Serf.State.Transporting,
                    ("state.res", (int)Resource.Type.None), ("state.dest", 0), ("state.dir", (int)Direction.Left),
                    ("state.dir1", 0), ("state.wait_counter", 0), ("carrier.training_stage", (int)CarrierStage.Trained),
                    ("carrier.house", (int)house.Index), ("carrier.road_flag", (int)source.Index),
                    ("carrier.road_end", (int)end.Index), ("carrier.road_direction", (int)Direction.Left),
                    ("carrier.walk_remainder", 0));
                Assert.IsTrue(worker.IsAdvancedCarrier);
            }
            else
                worker = RoadWorker(1, map.MoveLeft(source.Position), retry ? -6 : (int)Direction.Left,
                    resource: cargo, wait: wait);
            var waiting = RoadWorker(2, source.Position, moving ? 0 : -6, 4000);
            game.SetSpeed(8);
            return (source, end, worker, waiting);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(false, false)]
        [DataRow(true, true)]
        public void FlagPickupTurnsOnOwnTileAndDeliversExactlyOnce(bool retry, bool reload)
        {
            var (source, end, carrier, occupant) = SetupFlagPickup(retry);
            var pickup = carrier.Position;
            game.Update();
            Assert.AreEqual(Direction.Right, carrier.FlagPickupDirection);
            Assert.AreEqual(Serf.FlagPickupDuration, carrier.Counter);
            Assert.AreEqual(Resource.Type.None, carrier.TransportedResource);
            Assert.AreEqual(1, carrier.FlagPickupSlot);
            Assert.IsTrue(source.PickupInProgress(Direction.Left));
            Assert.AreEqual(Resource.Type.GoldBar, source.GetResourceAtSlot(1));
            if (reload)
            {
                var path = Path.Combine(Path.GetTempPath(), $"wimpeltal-pickup-{System.Guid.NewGuid():N}.save");
                try
                {
                    Assert.IsTrue(GameStore.Instance.Save(path, game));
                    game = HeadlessGame.Load(path);
                    game.SetSpeed(8);
                    map = game.Map;
                    carrier = game.GetSerf(carrier.Index);
                    source = game.GetFlag(source.Index);
                    end = game.GetFlag(end.Index);
                    occupant = game.GetSerf(occupant.Index);
                    Assert.AreEqual(Direction.Right, carrier.FlagPickupDirection);
                }
                finally
                {
                    File.Delete(path);
                }
            }

            for (int i = 0; i < 80 && carrier.Counter > Serf.PickupContactCounter; i++)
            {
                Assert.IsTrue(source.PickupInProgress(Direction.Left));
                Assert.AreEqual(Resource.Type.None, carrier.TransportedResource);
                Assert.AreEqual(Resource.Type.GoldBar, source.GetResourceAtSlot(1));
                Assert.AreEqual(occupant.Index, map.GetSerfIndex(source.Position));
                game.Update();
            }
            Assert.AreEqual(Serf.PickupContactCounter, carrier.Counter);
            Assert.IsFalse(source.PickupInProgress(Direction.Left));
            Assert.AreEqual(Resource.Type.GoldBar, carrier.TransportedResource);
            Assert.AreEqual(end.Index, carrier.WalkingDestination);
            Assert.AreEqual(Resource.Type.None, source.GetResourceAtSlot(1));
            Assert.AreEqual(Resource.Type.Plank, source.GetResourceAtSlot(0));
            Assert.IsFalse(source.IsScheduled(Direction.Left));
            Assert.IsTrue(source.IsScheduled(Direction.Right));

            int steps = 0;
            while (carrier.Position == pickup && ++steps < 100)
            {
                Assert.AreEqual(occupant.Index, map.GetSerfIndex(source.Position));
                Assert.AreEqual(carrier.Index, map.GetSerfIndex(pickup));
                Assert.AreEqual(Direction.Right, carrier.FlagPickupDirection);
                game.Update();
            }
            Assert.IsTrue(steps > 1 && steps < 100);
            Assert.AreEqual(map.MoveLeft(pickup), carrier.Position);
            Assert.AreEqual(Direction.None, carrier.FlagPickupDirection);
            Assert.AreEqual(0u, map.GetSerfIndex(pickup));
            var stock = end.Building.Inventory;
            for (int i = 0; i < 500 && stock.GetCountOf(Resource.Type.GoldBar) == 0; i++)
            {
                Assert.AreNotEqual(occupant.Position, carrier.Position);
                Assert.AreEqual(carrier.Index, map.GetSerfIndex(carrier.Position));
                game.Update();
            }
            Assert.AreEqual(1u, stock.GetCountOf(Resource.Type.GoldBar));
            Assert.AreEqual(Resource.Type.None, carrier.TransportedResource);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void FlagPickupFollowsBendInsteadOfSwappingWithOpposingWorker()
        {
            var source = AddFlag(1, 15, 14);
            var end = AddFlag(2, 14, 18);
            var road = new Road();
            road.Start(source.Position);
            uint tile = source.Position;
            foreach (var direction in new[] { Direction.Left, Direction.Down, Direction.Down, Direction.Down, Direction.Down })
            {
                road.Extend(map, direction);
                map.AddPath(tile, direction);
                tile = map.Move(tile, direction);
                map.AddPath(tile, direction.Reverse());
            }
            Assert.AreEqual(end.Position, tile);
            source.LinkWithFlag(end, false, Direction.Up, Direction.Left, road);
            source.CompleteSerfRequest(Direction.Left);
            end.CompleteSerfRequest(Direction.Up);
            end.Update();
            source.Update();
            Assert.IsTrue(source.DropResource(Resource.Type.GoldBar, end.Index));
            source.Update();
            var turn = map.MoveLeft(source.Position);
            var worker = RoadWorker(1, turn, (int)Direction.Down);
            var waiting = RoadWorker(2, source.Position, (int)Direction.Left - 6, 4000);
            game.SetSpeed(8);
            game.Update();
            Assert.AreEqual(Direction.Right, worker.FlagPickupDirection);
            Assert.AreEqual(turn, worker.Position);
            Assert.AreEqual(waiting.Index, map.GetSerfIndex(source.Position));
            for (int i = 0; i < 100 && worker.Position == turn; ++i)
                game.Update();
            Assert.AreEqual(map.MoveDown(turn), worker.Position);
            Assert.AreEqual(Resource.Type.GoldBar, worker.TransportedResource);
            Assert.AreEqual(source.Position, waiting.Position);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void FlagPickupAdvancedCarrierCrossesContactWithoutRoundingAwayTicks()
        {
            var (source, _, worker, _) = SetupFlagPickup(trained: true);
            game.Update();
            // The arrival update already left 64 % 5 fractional ticks.
            const int remainder = 8 * 8 % 5;
            for (int i = 1; i <= 19; ++i)
            {
                Assert.AreEqual(Resource.Type.GoldBar, source.GetResourceAtSlot(1));
                Assert.AreEqual(Resource.Type.None, worker.TransportedResource);
                game.Update();
                Assert.AreEqual(Serf.FlagPickupDuration - (remainder + i * 8 * 8) / 5, worker.Counter);
            }
            Assert.AreEqual(Resource.Type.GoldBar, worker.TransportedResource);
            Assert.AreEqual(Resource.Type.None, source.GetResourceAtSlot(1));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void FlagPickupSerializesTwoApproachesToOneWaitingSerf()
        {
            var (source, _, first, occupant) = SetupFlagPickup();
            var second = RoadWorker(3, map.MoveRight(source.Position), (int)Direction.Right);
            game.Update();
            Assert.AreEqual(Direction.Right, first.FlagPickupDirection);
            for (int i = 0; i < 60; ++i)
            {
                Assert.AreEqual(Direction.None, second.FlagPickupDirection);
                Assert.AreEqual(Resource.Type.Plank, source.GetResourceAtSlot(0));
                Assert.AreEqual(occupant.Index, map.GetSerfIndex(source.Position));
                game.Update();
            }
            for (int i = 0; i < 100 && second.TransportedResource == Resource.Type.None; ++i)
                game.Update();
            Assert.AreEqual(Resource.Type.Plank, second.TransportedResource);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void RetiringCarrierAfterContactStillUnloadsAtNextFlag()
        {
            var (_, end, worker, _) = SetupFlagPickup();
            for (int i = 0; i < 32; ++i) game.Update();
            Assert.AreEqual(Resource.Type.GoldBar, worker.TransportedResource);
            worker.RestorePathSerfInfo();
            Assert.AreEqual(Resource.Type.GoldBar, worker.TransportedResource);
            for (int i = 0; i < 300 && worker.SerfState == Serf.State.Transporting; ++i) game.Update();
            Assert.AreEqual(end.Position, worker.Position);
            Assert.AreEqual(Resource.Type.GoldBar, end.GetResourceAtSlot(0));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void FlagPickupChecksReturnTileAgainAfterTheGesture()
        {
            var (source, _, worker, occupant) = SetupFlagPickup();
            game.Update();
            var pickup = worker.Position;
            Assert.AreEqual(Direction.Right, worker.FlagPickupDirection);
            for (int i = 0; i < 80 && worker.Counter > Serf.PickupContactCounter; i++) game.Update();
            Assert.AreEqual(Resource.Type.GoldBar, worker.TransportedResource);
            var blocked = map.MoveLeft(pickup);
            var lateArrival = RoadWorker(3, blocked, (int)Direction.Right, 4000);
            for (int i = 0; i < 36; ++i)
                game.Update();
            Assert.AreEqual(occupant.Index, map.GetSerfIndex(source.Position));
            Assert.AreEqual(worker.Index, map.GetSerfIndex(pickup));
            Assert.AreEqual(lateArrival.Index, map.GetSerfIndex(blocked));
            Assert.AreEqual(Resource.Type.GoldBar, worker.TransportedResource);
            Assert.AreEqual(Direction.None, worker.FlagPickupDirection);
            Assert.AreEqual((int)Direction.Left - 6, worker.WalkingDirection);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void FlagPickupAbortsBeforeContactIfReturnOrAssignmentLost(bool retiring)
        {
            var (source, _, worker, occupant) = SetupFlagPickup();
            game.Update();
            Assert.AreEqual(Direction.Right, worker.FlagPickupDirection);
            if (retiring) worker.SetWalkingWaitCounter(-1);
            else RoadWorker(3, map.MoveLeft(worker.Position), -6, 4000);
            for (int i = 0; i < 80 && worker.Counter > Serf.PickupContactCounter; i++) game.Update();
            Assert.IsFalse(source.PickupInProgress(Direction.Left));
            Assert.AreEqual(Resource.Type.None, worker.TransportedResource);
            Assert.AreEqual(Resource.Type.GoldBar, source.GetResourceAtSlot(1));
            Assert.AreEqual(occupant.Index, map.GetSerfIndex(source.Position));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow("blocked")]
        [DataRow("loaded")]
        [DataRow("retiring")]
        [DataRow("moving")]
        public void FlagPickupNeedsFreeReturnAndEligibleCarrier(string problem)
        {
            var cargo = problem == "loaded" ? Resource.Type.Stone : Resource.Type.None;
            var (source, _, worker, occupant) = SetupFlagPickup(cargo: cargo,
                wait: problem == "retiring" ? -1 : 0, moving: problem == "moving");
            var original = worker.Position;
            if (problem == "blocked")
                RoadWorker(3, map.MoveLeft(original), -6, 4000);
            game.Update();
            Assert.AreEqual(Direction.None, worker.FlagPickupDirection);
            Assert.AreEqual(original, worker.Position);
            Assert.AreEqual(cargo, worker.TransportedResource);
            Assert.AreEqual(occupant.Index, map.GetSerfIndex(source.Position));
            Assert.AreEqual(Resource.Type.GoldBar, source.GetResourceAtSlot(1));
        }
    }
}
