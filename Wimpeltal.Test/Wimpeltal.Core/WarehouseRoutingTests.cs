using System.Globalization;
using Wimpeltal.Network;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public partial class WarehouseRoutingTests
    {
        Map map;
        Game game;
        Player player;

        [TestInitialize]
        public void Initialize()
        {
            map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            for (uint x = 5; x < 24; x++)
                for (uint y = 10; y < 22; y++)
                    map.SetOwner(map.Position(x, y), 0);

            game = new Game(map);
            map = game.Map;
            player = game.Players.GetOrInsert(0);
            game.CreateFlag(0);
            game.CreateBuilding(0);
            game.CreateSerf(0);
        }

        [TestMethod]
        [DataRow(true, false)]
        [DataRow(true, true)]
        [DataRow(false, false)]
        public void OpeningWarehouseRechecksCargoButKeepsBuildingDeliveries(bool servicedNewRoad, bool equalDistance)
        {
            var junction = AddFlag(2, 12, 14);
            var oldStock = equalDistance ? junction : AddFlag(1, 8, 14);
            var origin = AddFlag(3, 16, 14);
            var newStock = AddFlag(4, 16, 18);
            var workshop = AddFlag(5, 20, 14);
            var isolated = AddFlag(6, 8, 20);
            if (!equalDistance)
                Connect(oldStock, junction, Direction.Right);
            Connect(junction, origin, Direction.Right);
            Connect(origin, workshop, Direction.Right);
            Connect(origin, newStock, Direction.Down, servicedNewRoad);
            FinishWarehouse(oldStock);
            oldStock.SetHasInventory();
            oldStock.SetAcceptsResources(true);
            oldStock.Update();
            junction.Update();
            origin.Update();
            workshop.Update();
            if (servicedNewRoad)
                newStock.Update();

            var site = game.PlaceBuilding(map.MoveUpLeft(workshop.Position), Building.Type.Sawmill, player);
            Assert.IsNotNull(site);
            Assert.IsTrue(site.AddRequestedResource(Resource.Type.Plank, false));
            Assert.IsTrue(origin.DropResource(Resource.Type.Sword, oldStock.Index));
            Assert.IsTrue(origin.DropResource(Resource.Type.Plank, workshop.Index));
            Assert.IsTrue(isolated.DropResource(Resource.Type.Shield, oldStock.Index));
            origin.Update();
            Assert.IsTrue(origin.IsScheduled(Direction.Left));
            Assert.IsTrue(origin.IsScheduled(Direction.Right));

            var cargo = AddCarrier(1, map.MoveLeft(origin.Position), Serf.State.Transporting,
                ("state.res", (int)Resource.Type.Shield), ("state.dest", (int)oldStock.Index),
                ("state.dir", (int)Direction.Left), ("state.dir1", 0), ("state.wait_counter", 0));
            var delivery = AddCarrier(2, map.MoveLeft(map.MoveLeft(origin.Position)), Serf.State.Transporting,
                ("state.res", (int)Resource.Type.Plank), ("state.dest", (int)workshop.Index),
                ("state.dir", (int)Direction.Left), ("state.dir1", 0), ("state.wait_counter", 0));

            var warehouse = FinishWarehouse(newStock);
            Assert.IsFalse(newStock.AcceptsResources(), "The finished warehouse still needs its worker.");
            site.SetPriorityInStock(0, 255);
            Assert.IsTrue(origin.DropResource(Resource.Type.Plank, 0));

            var worker = AddCarrier(3, warehouse.Position, Serf.State.EnteringBuilding,
                ("state.field_b", 0), ("state.slope_len", 0));
            worker.Update();
            Assert.IsTrue(newStock.AcceptsResources(), $"Worker is {worker.SerfState}/{worker.SerfType}; flag {warehouse.FlagIndex}, expected {newStock.Index}.");

            uint warehouseDestination = servicedNewRoad ? newStock.Index : oldStock.Index;
            Assert.AreEqual(warehouseDestination, origin.GetResourceDestinationAtSlot(0));
            Assert.AreEqual(warehouseDestination, cargo.WalkingDestination);
            Assert.AreEqual(workshop.Index, origin.GetResourceDestinationAtSlot(1));
            Assert.AreEqual(workshop.Index, delivery.WalkingDestination);
            Assert.AreEqual(1u, site.GetRequested(Resource.Type.Plank));
            Assert.AreEqual(0u, origin.GetResourceDestinationAtSlot(2));
            Assert.AreEqual(oldStock.Index, isolated.GetResourceDestinationAtSlot(0));
            Assert.AreEqual(!servicedNewRoad, origin.IsScheduled(Direction.Left));
            Assert.AreEqual(1u, origin.ScheduledSlot(Direction.Right));

            origin.Update();
            Assert.AreEqual(workshop.Index, origin.GetResourceDestinationAtSlot(2));
            Assert.AreEqual(2u, site.GetRequested(Resource.Type.Plank));
            Assert.AreEqual(servicedNewRoad, origin.IsScheduled(Direction.Down));
            if (servicedNewRoad)
            {
                Assert.AreEqual(0u, origin.ScheduledSlot(Direction.Down));

                var inventory = warehouse.Inventory;
                inventory.ResourceMode = Inventory.Mode.Stop;
                inventory.SerfMode = Inventory.Mode.Stop;
                var action = UserActionData.CreateSetInventoryModeUserAction(1, game, inventory);
                Assert.AreEqual(ResponseType.Ok, action.ApplyToGame(game, player.Index));
                Assert.IsFalse(newStock.AcceptsResources());
                Assert.IsFalse(newStock.AcceptsSerfs());
                Assert.AreEqual(0u, origin.GetResourceDestinationAtSlot(0));
                Assert.IsFalse(origin.IsScheduled(Direction.Down));
                Assert.AreEqual(workshop.Index, origin.GetResourceDestinationAtSlot(1));
                Assert.AreEqual(2u, site.GetRequested(Resource.Type.Plank));

                origin.Update();
                Assert.AreEqual(oldStock.Index, origin.GetResourceDestinationAtSlot(0));
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow((int)Serf.State.Transporting)]
        [DataRow((int)Serf.State.Delivering)]
        public void LegacyToolDeliveryIsDiscardedWithoutRemovingTheRoadCarrier(int state)
        {
            var start = AddFlag(1, 10, 14);
            var end = AddFlag(2, 14, 14);
            Connect(start, end, Direction.Right);
            var carrier = AddCarrier(1, start.Position, (Serf.State)state,
                ("animation", 93), ("state.res", (int)Resource.Type.Axe), ("state.dest", (int)start.Index),
                ("state.dir", (int)Direction.Right), ("state.dir1", 0), ("state.wait_counter", 0));
            carrier.DiscardLegacyCargo();
            Assert.AreEqual(Resource.Type.None, carrier.GetHeldResource(out uint destination));
            Assert.AreEqual(0u, destination);
            Assert.AreEqual((Serf.State)state, carrier.SerfState);
            Assert.AreEqual(1u, start.FreeTransporterCount(Direction.Right));
        }

        [TestMethod]
        [DataRow((int)Inventory.Mode.Stop)]
        [DataRow((int)Inventory.Mode.Out)]
        public void ClosingWarehouseDuringDeliveryKeepsGoldAndRoadCarrier(int mode)
        {
            var start = AddFlag(1, 10, 14);
            var end = AddFlag(2, 14, 14);
            Connect(start, end, Direction.Right);
            var closed = FinishWarehouse(start);
            var open = FinishWarehouse(end);
            foreach (var flag in new[] { start, end })
            {
                flag.SetHasInventory();
                flag.SetAcceptsResources(true);
            }
            var carrier = AddCarrier(1, start.Position, Serf.State.Delivering,
                ("animation", 93), ("state.res", (int)Resource.Type.GoldBar), ("state.dest", (int)start.Index),
                ("state.dir", (int)Direction.Right), ("state.dir1", 0), ("state.wait_counter", 0));

            game.SetInventoryResourceMode(closed.Inventory, (Inventory.Mode)mode);
            game.SetSpeed(8);
            for (int i = 0; i < 2000 && open.Inventory.GetCountOf(Resource.Type.GoldBar) == 0; i++)
                game.Update();

            Assert.AreEqual(1u, open.Inventory.GetCountOf(Resource.Type.GoldBar));
            Assert.AreEqual(0u, closed.Inventory.GetCountOf(Resource.Type.GoldBar));
            Assert.AreEqual(Serf.State.Delivering, carrier.SerfState);
            Assert.AreEqual(1u, start.FreeTransporterCount(Direction.Right));
            Assert.AreEqual(1u, end.FreeTransporterCount(Direction.Left));
        }

        [TestMethod]
        [DataRow((int)Inventory.Mode.Stop)]
        [DataRow((int)Inventory.Mode.Out)]
        public void WarehouseWorkerArrivesWithPersonnelEntryClosed(int mode)
        {
            var start = AddFlag(1, 10, 14);
            var end = AddFlag(2, 14, 14);
            Connect(start, end, Direction.Right);
            var source = FinishWarehouse(start);
            var target = FinishWarehouse(end);
            start.SetHasInventory();
            start.SetAcceptsSerfs(true);
            var worker = source.Inventory.SpawnSerfGeneric();
            Assert.IsNotNull(worker);
            Assert.IsTrue(source.Inventory.SpecializeSerf(worker, Serf.Type.Transporter));

            target.Update(game.Tick);
            Assert.IsTrue(target.SerfRequested);
            Assert.AreEqual(end.Index, worker.LeaveInventoryDestination);
            game.SetInventorySerfMode(target.Inventory, Inventory.Mode.In);
            game.SetInventoryResourceMode(target.Inventory, Inventory.Mode.In);
            Assert.IsFalse(end.AcceptsSerfs());
            Assert.IsFalse(end.AcceptsResources());
            game.SetInventorySerfMode(target.Inventory, (Inventory.Mode)mode);
            Assert.AreEqual(end.Index, worker.LeaveInventoryDestination);

            game.SetSpeed(8);
            for (int i = 0; i < 2000 && !end.HasInventory(); i++)
                game.Update();

            Assert.IsTrue(end.HasInventory());
            Assert.IsTrue(end.AcceptsResources());
            Assert.IsFalse(end.AcceptsSerfs());
            Assert.AreEqual(Serf.Type.TransporterInventory, worker.SerfType);
            Assert.AreEqual(target.Position, worker.Position);
            Assert.IsFalse(target.SerfRequested);
        }

        [TestMethod]
        public void UnstaffedWarehouseRetriesAnOrphanedWorkerRequest()
        {
            var start = AddFlag(1, 10, 14);
            var end = AddFlag(2, 14, 14);
            Connect(start, end, Direction.Right);
            var source = FinishWarehouse(start);
            var target = FinishWarehouse(end);
            start.SetHasInventory();
            target.SerfRequestGranted();
            game.SetSpeed(8);
            for (int i = 0; i < 3100 && target.SerfRequested; i++)
                game.Update();
            Assert.IsFalse(target.SerfRequested);

            var worker = source.Inventory.SpawnSerfGeneric();
            target.Update(game.Tick);
            Assert.IsTrue(target.SerfRequested);
            Assert.AreEqual(end.Index, worker.LeaveInventoryDestination);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void WorkingCarrierStartsDeliveryBeforeDownstreamRoadIsStaffed(bool alreadyAssigned)
        {
            var start = AddFlag(1, 10, 14);
            var junction = AddFlag(2, 14, 14);
            var end = AddFlag(3, 18, 14);
            Connect(start, junction, Direction.Right);
            Connect(junction, end, Direction.Right, serviced: false);
            FinishWarehouse(end);
            end.SetHasInventory();
            end.SetAcceptsResources(true);
            Assert.IsTrue(start.DropResource(Resource.Type.GoldBar, alreadyAssigned ? end.Index : 0));
            var carrier = AddCarrier(1, start.Position, Serf.State.Transporting,
                ("state.res", -1), ("state.dest", 0), ("state.dir", (int)Direction.Right),
                ("state.dir1", 0), ("state.wait_counter", 0));

            game.SetSpeed(8);
            // The warehouse can be assigned on the first tick for an unassigned item.
            for (int i = 0; i < 1000 && start.GetResourceAtSlot(0) != Resource.Type.None; ++i)
                game.Update();

            Assert.AreEqual(Resource.Type.None, start.GetResourceAtSlot(0));
            Assert.AreEqual(end.Index, carrier.WalkingDestination);
            Assert.IsFalse(junction.HasTransporter(Direction.Right));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void WorkerStaysInStockWhenDestinationFlagDisappearsBeforeDeparture()
        {
            var start = AddFlag(1, 10, 14);
            var end = AddFlag(2, 14, 14);
            Connect(start, end, Direction.Right);
            var source = FinishWarehouse(start);
            var target = FinishWarehouse(end);
            start.SetHasInventory();
            var worker = source.Inventory.SpawnSerfGeneric();
            target.Update(game.Tick);
            Assert.AreEqual(Serf.State.ReadyToLeaveInventory, worker.SerfState);
            Assert.AreEqual(end.Index, worker.LeaveInventoryDestination);
            Assert.AreEqual(1u, source.Inventory.GetSerfQueueLength());

            game.DeleteFlag(end);
            worker.Update();

            Assert.AreEqual(Serf.State.IdleInStock, worker.SerfState);
            Assert.AreEqual(source.Inventory.Index, worker.IdleInStockInventoryIndex);
            Assert.AreEqual(0u, source.Inventory.GetSerfQueueLength());
            Assert.AreEqual(source.Position, worker.Position);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void WorkerEscapesWhenDepartureInventoryHasDisappeared()
        {
            var start = AddFlag(1, 10, 14);
            var end = AddFlag(2, 14, 14);
            Connect(start, end, Direction.Right);
            var source = FinishWarehouse(start);
            var target = FinishWarehouse(end);
            start.SetHasInventory();
            var worker = source.Inventory.SpawnSerfGeneric();
            target.Update(game.Tick);
            Assert.AreEqual(Serf.State.ReadyToLeaveInventory, worker.SerfState);
            Assert.IsTrue(target.SerfRequested);

            game.DeleteInventory(source.Inventory);
            worker.Update();

            Assert.AreEqual(Serf.State.EscapeBuilding, worker.SerfState);
            Assert.IsFalse(target.SerfRequested);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(-1)]
        [DataRow((int)Direction.Right)]
        public void TravellingWorkerDropsAnAssignmentToAMissingFlag(int mode)
        {
            var flag = AddFlag(1, 10, 14);
            var worker = AddCarrier(1, flag.Position, Serf.State.Walking,
                ("state.res", -1), ("state.dest", 62000),
                ("state.dir", (int)Direction.Left), ("state.dir1", mode), ("state.wait_counter", 0));

            game.SetSpeed(8);
            game.Update();

            Assert.AreEqual(0u, worker.WalkingDestination);
            Assert.AreEqual(Serf.State.Walking, worker.SerfState);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void DemolishingARoadIgnoresAnOrphanedOccupant()
        {
            var start = AddFlag(1, 10, 14);
            var end = AddFlag(2, 14, 14);
            Connect(start, end, Direction.Right);
            uint tile = map.MoveRight(start.Position);
            map.SetSerfIndex(tile, 62000);

            Assert.IsTrue(game.DemolishRoad(tile, player));
            Assert.IsFalse(start.HasPath(Direction.Right));
            Assert.IsFalse(end.HasPath(Direction.Left));
            Assert.IsFalse(map.HasSerf(tile));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ReleasingAllWorkersCountsEachDepartureOnce()
        {
            var flag = AddFlag(1, 10, 14);
            var stock = FinishWarehouse(flag);
            var inventory = stock.Inventory;
            var first = inventory.SpawnSerfGeneric();
            var second = inventory.SpawnSerfGeneric();
            inventory.SerfMode = Inventory.Mode.Out;
            game.SetSpeed(8);

            game.Update();
            Assert.AreEqual(Serf.State.ReadyToLeaveInventory, first.SerfState);
            Assert.AreEqual(Serf.State.ReadyToLeaveInventory, second.SerfState);
            Assert.AreEqual(2u, inventory.GetSerfQueueLength());
            Assert.AreEqual(0u, inventory.AvailableWorkerCount);

            for (int i = 0; i < 1000 && inventory.GetSerfQueueLength() != 0; ++i)
                game.Update();

            Assert.AreEqual(0u, inventory.GetSerfQueueLength());
            Assert.AreNotEqual(Serf.State.ReadyToLeaveInventory, first.SerfState);
            Assert.AreNotEqual(Serf.State.ReadyToLeaveInventory, second.SerfState);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow((int)Building.Type.WeaponSmith, (int)Serf.Type.WeaponSmith)]
        [DataRow((int)Building.Type.Baker, (int)Serf.Type.Baker)]
        [DataRow((int)Building.Type.SteelSmelter, (int)Serf.Type.Smelter)]
        public void EmptyWarehouseDispatchesCivilianOnlyAfterRoadConnection(int buildingType, int profession)
        {
            var entrance = AddFlag(1, 10, 14);
            var workshop = AddFlag(2, 15, 14);
            var stock = FinishWarehouse(entrance);
            var keeper = AddCarrier(1, stock.Position, Serf.State.EnteringBuilding,
                ("state.field_b", 0), ("state.slope_len", 0));
            keeper.Update();
            Assert.IsTrue(entrance.HasInventory());
            var building = game.PlaceBuilding(map.MoveUpLeft(workshop.Position), (Building.Type)buildingType, player);
            for (int i = 0; i < 1500 && !building.IsDone; i++)
                building.BuildProgress();
            Assert.IsTrue(building.IsDone);
            building.Update(game.Tick);
            Assert.IsFalse(building.SerfRequested);
            Assert.AreEqual(0u, player.GetSerfCount((Serf.Type)profession));

            Connect(entrance, workshop, Direction.Right, false);
            game.SetSpeed(8);
            for (int i = 0; i < 1500 && building.AssignedWorker == null; ++i)
                game.Update();

            Assert.AreEqual((Serf.Type)profession, building.AssignedWorker?.SerfType);
            Assert.AreEqual(1u, player.GetSerfCount((Serf.Type)profession));
            Assert.AreEqual(0u, stock.Inventory.AvailableWorkerCount);
            Assert.AreEqual(0u, player.GetSerfCount(Serf.Type.Generic));
            Assert.AreEqual(0u, stock.Inventory.GetCountOf(Resource.Type.Sword));
            Assert.AreEqual(0u, stock.Inventory.GetCountOf(Resource.Type.Shield));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(true)]
        [DataRow(false)]
        public void SimultaneousOrdersReuseUncachedSmithsAndReserveWorkers(bool specialists)
        {
            var entrance = AddFlag(1, 10, 14);
            var first = AddFlag(2, 15, 14);
            var second = AddFlag(3, 20, 14);
            var inventory = FinishWarehouse(entrance).Inventory;
            entrance.SetHasInventory();
            entrance.SetAcceptsSerfs(true);
            Connect(entrance, first, Direction.Right);
            Connect(first, second, Direction.Right);
            foreach (var flag in new[] { first, second })
                Assert.IsNotNull(game.PlaceBuilding(map.MoveUpLeft(flag.Position), Building.Type.WeaponSmith, player));

            var a = inventory.SpawnSerfGeneric();
            var b = inventory.SpawnSerfGeneric();
            if (specialists)
            {
                Assert.IsTrue(inventory.SpecializeSerf(a, Serf.Type.WeaponSmith));
                Assert.IsTrue(inventory.CallInternal(a)); // Free the single cached slot.
                Assert.IsTrue(inventory.SpecializeSerf(b, Serf.Type.WeaponSmith));
                inventory.SerfIdleInStock(a);
                inventory.SpawnSerfGeneric(); // Must remain available when both smiths are idle.
            }

            Assert.IsTrue(game.SendSerfToFlag(first, Serf.Type.WeaponSmith));
            Assert.IsFalse(inventory.HasSerf(specialists ? Serf.Type.WeaponSmith : Serf.Type.Generic));
            Assert.IsTrue(game.SendSerfToFlag(second, Serf.Type.WeaponSmith));
            Assert.AreEqual(first.Index, a.LeaveInventoryDestination);
            Assert.AreEqual(second.Index, b.LeaveInventoryDestination);
            Assert.AreEqual(2u, player.GetSerfCount(Serf.Type.WeaponSmith));
            Assert.AreEqual(specialists ? 1u : 0u, inventory.AvailableWorkerCount);
            Assert.AreEqual(2u, inventory.GetSerfQueueLength());
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(true)]
        [DataRow(false)]
        public void EmptyLocalWarehouseDoesNotDuplicateAnIdleSpecialist(bool cached)
        {
            var far = AddFlag(1, 10, 14);
            var near = AddFlag(2, 15, 14);
            var workshop = AddFlag(3, 20, 14);
            var remote = FinishWarehouse(far).Inventory;
            var local = FinishWarehouse(near).Inventory;
            foreach (var flag in new[] { near, far })
            {
                flag.SetHasInventory();
                flag.SetAcceptsSerfs(true);
            }
            Connect(far, near, Direction.Right);
            Connect(near, workshop, Direction.Right);
            Assert.IsNotNull(game.PlaceBuilding(map.MoveUpLeft(workshop.Position), Building.Type.WeaponSmith, player));
            var smith = remote.SpawnSerfGeneric();
            Assert.IsTrue(remote.SpecializeSerf(smith, Serf.Type.WeaponSmith));
            if (!cached) Assert.IsTrue(remote.CallInternal(smith));

            Assert.IsTrue(game.SendSerfToFlag(workshop, Serf.Type.WeaponSmith));
            Assert.AreEqual(workshop.Index, smith.LeaveInventoryDestination);
            Assert.AreEqual(0u, local.GetSerfQueueLength());
            Assert.AreEqual(1u, player.GetSerfCount(Serf.Type.WeaponSmith));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void EmptyWarehouseCannotSupplyRecruitsOrTransferFreeWorkers()
        {
            var entrance = AddFlag(1, 10, 14);
            var post = AddFlag(2, 15, 14);
            var inventory = FinishWarehouse(entrance).Inventory;
            entrance.SetHasInventory();
            entrance.SetAcceptsSerfs(true);
            Connect(entrance, post, Direction.Right);
            Assert.IsNotNull(game.PlaceBuilding(map.MoveUpLeft(post.Position), Building.Type.Hut, player));
            inventory.SetCountOf(Resource.Type.Sword, 1);
            inventory.SetCountOf(Resource.Type.Shield, 1);
            Assert.IsFalse(game.SendSerfToFlag(post, Serf.Type.None));
            Assert.IsFalse(game.SendSerfToFlag(post, Serf.Type.Generic));
            Assert.IsNull(inventory.CallCivilian(Serf.Type.Knight0));
            Assert.AreEqual(0u, player.TotalKnightCount);
            Assert.AreEqual(0u, inventory.AvailableWorkerCount);
            Assert.AreEqual(1u, inventory.GetCountOf(Resource.Type.Sword));
            Assert.AreEqual(1u, inventory.GetCountOf(Resource.Type.Shield));
        }

        Building FinishWarehouse(Flag entrance)
        {
            var position = map.MoveUpLeft(entrance.Position);
            var stock = game.PlaceBuilding(position, Building.Type.Stock, player);
            Assert.IsNotNull(stock);
            for (int i = 0; i < 1500 && !stock.IsDone; i++)
                stock.BuildProgress();
            Assert.IsTrue(stock.IsDone);
            stock.Update(game.Tick);
            Assert.IsNotNull(stock.Inventory);
            return stock;
        }

        Flag AddFlag(int index, uint x, uint y)
        {
            var flag = game.CreateFlag(index);
            flag.Player = player.Index;
            flag.Position = map.Position(x, y);
            map.SetObject(flag.Position, Map.Object.Flag, index);
            return flag;
        }

        void Connect(Flag from, Flag to, Direction direction, bool serviced = true)
        {
            var road = new Road();
            road.Start(from.Position);
            for (uint tile = from.Position; tile != to.Position; tile = map.Move(tile, direction))
            {
                road.Extend(map, direction);
                map.AddPath(tile, direction);
                map.AddPath(map.Move(tile, direction), direction.Reverse());
            }

            from.LinkWithFlag(to, false, direction.Reverse(), direction, road);
            if (serviced)
            {
                from.CompleteSerfRequest(direction);
                to.CompleteSerfRequest(direction.Reverse());
            }
        }

        Serf AddCarrier(int index, uint pos, Serf.State state, params (string Key, int Value)[] fields)
        {
            var serf = game.CreateSerf(index);
            var section = $"serf {index}";
            var data = new ConfigFile();
            data.SetValue(section, "pos", $"{map.PositionColumn(pos)},{map.PositionRow(pos)}");
            Set("owner", 0);
            Set("type", (int)Serf.Type.Transporter);
            Set("state", (int)state);
            Set("animation", 4);
            Set("counter", 0);
            Set("state.tick", 0);
            foreach (var (key, value) in fields)
                Set(key, value);
            serf.ReadFrom(new SaveReaderTextSection(data, section));
            map.SetSerfIndex(pos, index);
            return serf;

            void Set(string key, int value) => data.SetValue(section, key, value.ToString(CultureInfo.InvariantCulture));
        }
    }
}
