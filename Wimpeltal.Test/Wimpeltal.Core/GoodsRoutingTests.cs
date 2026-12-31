using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Goods that move without getting anywhere, or lie beside the workshop that waits for them.
public partial class WarehouseRoutingTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, 8)]
    [DataRow(false, 8)]
    [DataRow(true, 4)]
    [DataRow(true, 5)]
    [DataRow(true, 6)]
    [DataRow(true, 7)]
    public void NearbyWarehouseCoversJammedMillWithoutDoubleOrdering(bool current, int requested)
    {
        game.RulesV47 = current;
        var jam = AddFlag(1, 8, 14);
        var middle = AddFlag(2, 12, 14);
        var entrance = AddFlag(3, 16, 14);
        var store = AddFlag(4, 20, 14);
        Connect(jam, middle, Direction.Right);
        Connect(middle, entrance, Direction.Right);
        Connect(entrance, store, Direction.Right);
        var warehouse = FinishWarehouse(store);
        var stock = warehouse.Inventory;
        store.SetHasInventory();
        store.SetAcceptsResources(true);
        Staff([jam, middle, entrance, store]);
        var mill = ReadyMill(entrance, 0, (uint)requested);
        stock.SetCountOf(Resource.Type.Lumber, 16);
        for (int i = 0; i < 8; i++)
            Assert.IsTrue(jam.DropResource(i < requested ? Resource.Type.Lumber : Resource.Type.Stone,
                i < requested ? entrance.Index : store.Index));
        game.SetSpeed(2);
        for (int i = 0; i < 325; i++) game.Update();
        int covered = current ? 1 : 0;
        // A spare shelf takes another real delivery. A full book of
        // orders transfers an existing one from the jam to the store.
        int extra = requested < 8 ? covered : 0;
        Assert.AreEqual(covered, stock.GetQueuedResources().Count(g => g.Destination == entrance.Index && g.Resource == Resource.Type.Lumber));
        Assert.AreEqual((uint)(16 - covered), stock.GetCountOf(Resource.Type.Lumber));
        Assert.AreEqual((uint)(requested + extra), mill.GetRequestedInStock(0));
        Assert.AreEqual(requested + extra - covered, Enumerable.Range(0, 8).Count(i => jam.GetResourceDestinationAtSlot(i) == entrance.Index));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void WarehouseNeverRecallsLoadsAtEitherDoor()
    {
        var entrance = AddFlag(1, 10, 14);
        var store = AddFlag(2, 14, 14);
        Connect(entrance, store, Direction.Right);
        foreach (var flag in new[] { entrance, store })
            for (int i = 0; i < 8; i++) Assert.IsTrue(flag.DropResource(Resource.Type.Lumber, entrance.Index));
        Assert.IsFalse(entrance.CoverDelayedOrder(Resource.Type.Lumber, 0, store));
    }

    Building ReadyMill(Flag flag, uint available, uint requested)
    {
        var mill = game.PlaceBuilding(map.MoveUpLeft(flag.Position), Building.Type.Sawmill, player);
        Assert.IsNotNull(mill);
        for (int i = 0; i < 1500 && !mill.IsDone; i++) mill.BuildProgress();
        var worker = AddCarrier(40 + (int)flag.Index, mill.Position, Serf.State.Sawing, ("state.mode", 0));
        worker.SerfType = Serf.Type.Sawmiller;
        mill.RequestedSerfReached(worker);
        mill.StockInit(0, Resource.Type.Lumber, 8);
        mill.SetInitialResourcesInStock(0, available);
        for (int i = 0; i < requested; i++) Assert.IsTrue(mill.AddRequestedResource(Resource.Type.Lumber, true));
        Demand(mill);
        return mill;
    }

    // The first update tells a flag which of its roads have a carrier.
    static void Staff(Flag[] flags) { foreach (var flag in flags) flag.Update(); }

    static void Demand(Building mill)
    {
        uint total = mill.GetResourceCountInStock(0) + mill.GetRequestedInStock(0);
        mill.SetPriorityInStock(0, total < 8 ? 0xffu >> (int)total : 0);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void LoadedCarrierWaitsBesideAFullFlag(bool rules)
    {
        game.SupplyRules = rules;
        var start = AddFlag(1, 10, 14);
        var full = AddFlag(2, 14, 14);
        var end = AddFlag(3, 18, 14);
        Connect(start, full, Direction.Right);
        Connect(full, end, Direction.Right);
        FinishWarehouse(end);
        end.SetHasInventory();
        end.SetAcceptsResources(true);
        for (int i = 0; i < 8; i++) Assert.IsTrue(full.DropResource(Resource.Type.Stone, end.Index));
        var carrier = AddCarrier(1, map.MoveRight(start.Position), Serf.State.Transporting,
            ("state.res", (int)Resource.Type.GoldBar), ("state.dest", (int)end.Index), ("state.dir", (int)Direction.Left),
            ("state.dir1", 0), ("state.wait_counter", 0));

        game.SetSpeed(2);
        bool wentBack = false;
        // Nobody carries the stones on: the flag stays full.
        for (int i = 0; i < 900; i++)
        {
            game.Update();
            wentBack |= start.ResourceCount > 0;
        }
        Assert.AreEqual(!rules, wentBack);
        if (!rules) return;
        Assert.AreEqual(Resource.Type.GoldBar, carrier.GetHeldResource(out _));
        Assert.AreEqual(map.MoveLeft(full.Position), carrier.Position);

        // One place gets free, and the good moves on at once.
        var taken = Resource.Type.None;
        uint target = 0;
        Assert.IsTrue(full.PickUpResource(3, ref taken, ref target));
        for (int i = 0; i < 300 && full.HasEmptySlot(); i++) game.Update();
        Assert.AreEqual(Resource.Type.GoldBar, full.GetResourceAtSlot(3));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void NearbyTrunkTakesTheOrderOfAFarOne(bool rules)
    {
        game.SupplyRules = rules;
        var flags = Enumerable.Range(0, 6).Select(i => AddFlag(i + 1, (uint)(i < 5 ? 6 + 3 * i : 18), i < 5 ? 14u : 18u)).ToArray();
        for (int i = 0; i < 4; i++) Connect(flags[i], flags[i + 1], Direction.Right);
        Connect(flags[4], flags[5], Direction.Down);
        FinishWarehouse(flags[5]);
        flags[5].SetHasInventory();
        flags[5].SetAcceptsResources(true);
        Staff(flags);
        // An empty mill whose eight trunks all lie at the far end of the road.
        var mill = ReadyMill(flags[4], 0, 8);
        for (int i = 0; i < 8; i++) Assert.IsTrue(flags[0].DropResource(Resource.Type.Lumber, flags[4].Index));
        flags[0].Update();

        Assert.IsTrue(flags[3].DropResource(Resource.Type.Lumber, 0));
        flags[3].Update();
        Assert.AreEqual(rules ? flags[4].Index : flags[5].Index, flags[3].GetResourceDestinationAtSlot(0));
        Assert.AreEqual(8u, mill.GetRequestedInStock(0));
        int far = Enumerable.Range(0, 8).Count(i => flags[0].GetResourceDestinationAtSlot(i) == flags[4].Index);
        Assert.AreEqual(rules ? 7 : 8, far);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void TrunksFillTheBowyerBeforeTheSawmill(bool rules)
    {
        game.RulesV40 = rules;
        var flags = Enumerable.Range(0, 3).Select(i => AddFlag(i + 1, (uint)(8 + 4 * i), 14)).ToArray();
        for (int i = 0; i < 2; i++) Connect(flags[i], flags[i + 1], Direction.Right);
        Staff(flags);
        var mill = ReadyMill(flags[1], 0, 0);
        var shop = game.PlaceBuilding(map.MoveUpLeft(flags[2].Position), Building.Type.Bowyer, player);
        for (int i = 0; i < 1500 && !shop.IsDone; i++) shop.BuildProgress();
        var worker = AddCarrier(60, shop.Position, Serf.State.MakingWeapon, ("state.mode", 0));
        worker.SerfType = Serf.Type.WeaponSmith;
        shop.RequestedSerfReached(worker);
        shop.StockInit(0, Resource.Type.Lumber, 8);
        shop.StockInit(1, Resource.Type.Steel, 8);
        Assert.IsTrue(shop.CanWorkBowyer);
        Assert.IsFalse(player.EmergencyProgramActive);

        var targets = new System.Collections.Generic.List<uint>();
        for (int i = 0; i < 6; i++)
        {
            mill.Update(game.Tick);
            shop.Update(game.Tick);
            Assert.IsTrue(flags[0].DropResource(Resource.Type.Lumber, 0));
            flags[0].Update();
            targets.Add(flags[0].GetResourceDestinationAtSlot(i));
        }
        uint m = flags[1].Index, b = flags[2].Index;
        if (rules) CollectionAssert.AreEqual(new[] { b, b, b, m, m, m }, targets);
        else Assert.AreEqual(m, targets[0]);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TrunkForTheStoreStopsAtAMillThatNeedsItNow()
    {
        var flags = Enumerable.Range(0, 4).Select(i => AddFlag(i + 1, (uint)(8 + 4 * i), 14)).ToArray();
        for (int i = 0; i < 3; i++) Connect(flags[i], flags[i + 1], Direction.Right);
        FinishWarehouse(flags[3]);
        flags[3].SetHasInventory();
        flags[3].SetAcceptsResources(true);
        Staff(flags);
        var mill = ReadyMill(flags[2], 0, 0);
        Assert.IsTrue(flags[1].DropResource(Resource.Type.Lumber, flags[3].Index));
        flags[1].Update();
        Assert.AreEqual(flags[2].Index, flags[1].GetResourceDestinationAtSlot(0));
        Assert.AreEqual(1u, mill.GetRequestedInStock(0));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TrunkForTheStoreNeverTurnsRound()
    {
        var flags = Enumerable.Range(0, 4).Select(i => AddFlag(i + 1, (uint)(8 + 4 * i), 14)).ToArray();
        for (int i = 0; i < 3; i++) Connect(flags[i], flags[i + 1], Direction.Right);
        FinishWarehouse(flags[2]);
        flags[2].SetHasInventory();
        flags[2].SetAcceptsResources(true);
        Staff(flags);
        // The hungry mill lies behind the store: the store sends for it itself.
        var mill = ReadyMill(flags[3], 0, 0);
        Assert.IsTrue(flags[1].DropResource(Resource.Type.Lumber, flags[2].Index));
        flags[1].Update();
        Assert.AreEqual(flags[2].Index, flags[1].GetResourceDestinationAtSlot(0));
        Assert.AreEqual(0u, mill.GetRequestedInStock(0));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void TrunkBesideAMillIsNotSentToAnotherOne(bool rules)
    {
        game.SupplyRules = rules;
        var flags = Enumerable.Range(0, 5).Select(i => AddFlag(i + 1, (uint)(6 + 4 * i), 14)).ToArray();
        for (int i = 0; i < 4; i++) Connect(flags[i], flags[i + 1], Direction.Right);
        Staff(flags);
        var near = ReadyMill(flags[0], 2, 0);
        var far = ReadyMill(flags[4], 1, 0);
        Assert.IsTrue(flags[1].DropResource(Resource.Type.Lumber, 0));
        flags[1].Update();
        Assert.AreEqual((rules ? near : far).FlagIndex, flags[1].GetResourceDestinationAtSlot(0));

        // A mill far away that is really short is still served.
        near.SetInitialResourcesInStock(0, 6);
        Demand(near);
        far.SetInitialResourcesInStock(0, 1);
        Demand(far);
        Assert.IsTrue(flags[1].DropResource(Resource.Type.Lumber, 0));
        flags[1].Update();
        Assert.AreEqual(far.FlagIndex, flags[1].GetResourceDestinationAtSlot(1));
    }
}
