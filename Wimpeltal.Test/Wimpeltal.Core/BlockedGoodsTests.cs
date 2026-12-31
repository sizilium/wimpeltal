using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Rule 38: a store refuses single goods.
public partial class WarehouseRoutingTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BlockedGoodGoesToTheNextStoreAndWaitsWithoutOne()
    {
        var far = AddFlag(1, 8, 14);
        var origin = AddFlag(2, 14, 14);
        var near = AddFlag(3, 16, 14);
        var junction = AddFlag(4, 10, 14);
        Connect(far, junction, Direction.Right);
        Connect(junction, origin, Direction.Right);
        Connect(origin, near, Direction.Right);
        var stores = new[] { far, near }.Select(flag =>
        {
            FinishWarehouse(flag);
            flag.SetHasInventory();
            flag.SetAcceptsResources(true);
            return flag.Building.Inventory;
        }).ToArray();
        Staff([far, junction, origin, near]);

        Assert.AreEqual((int)near.Index, origin.FindNearestInventoryForResource(Resource.Type.Coal));
        Assert.IsTrue(stores[1].Block(Resource.Type.Coal, true));
        Assert.AreEqual((int)far.Index, origin.FindNearestInventoryForResource(Resource.Type.Coal));
        Assert.AreEqual((int)near.Index, origin.FindNearestInventoryForResource(Resource.Type.Stone));
        Assert.IsTrue(stores[0].Block(Resource.Type.Coal, true));
        Assert.AreEqual(-1, origin.FindNearestInventoryForResource(Resource.Type.Coal));
        Assert.IsTrue(stores[1].Block(Resource.Type.Coal, false));
        Assert.AreEqual((int)near.Index, origin.FindNearestInventoryForResource(Resource.Type.Coal));
        Assert.IsFalse(stores[1].Block(Resource.Type.GroupFood, true) || stores[1].Block(Resource.Type.None, true));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void GoodOnItsWayTurnsToAnotherStoreWhenItIsBlocked()
    {
        var far = AddFlag(1, 8, 14);
        var origin = AddFlag(2, 14, 14);
        var near = AddFlag(3, 18, 14);
        Connect(far, origin, Direction.Right);
        Connect(origin, near, Direction.Right);
        foreach (var flag in new[] { far, near })
        {
            FinishWarehouse(flag);
            flag.SetHasInventory();
            flag.SetAcceptsResources(true);
        }
        Staff([far, origin, near]);
        Assert.IsTrue(near.Building.Inventory.Block(Resource.Type.Coal, true));
        Assert.IsTrue(origin.DropResource(Resource.Type.Coal, near.Index));
        for (int i = 0; i < 4; i++) origin.Update();
        Assert.IsTrue(origin.IsScheduled(Direction.Left));
        Assert.IsFalse(origin.IsScheduled(Direction.Right));
    }
}

[TestClass]
public class BlockedGoodsMatchTests
{
    static OnlineMatch Match(int seat, int ruleset) => OnlineMatch.Create(seat, "8667715887436237", null, null, 2, 0, 3, ruleset: ruleset);

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OnlyTheOwnerBlocksAndEveryoneSeesTheSame()
    {
        var host = Match(0, 38);
        var guest = Match(1, 38);
        foreach (var match in new[] { host, guest })
        {
            foreach (uint seat in new uint[] { 0, 1 })
            {
                var spot = Enumerable.Range(0, (int)match.Game.Map.TileCount).Select(p => (uint)p)
                    .First(p => match.Game.CanBuildCastle(p, match.Game.GetPlayer(seat)));
                Assert.IsTrue(match.Game.BuildCastle(spot, match.Game.GetPlayer(seat)));
            }
            var store = match.Game.Inventories.First(i => i.Player == 0);
            string before = match.Checksum();
            Assert.IsFalse(match.Apply(1, [34, store.Index, (uint)Resource.Type.Coal, 1]));
            Assert.IsFalse(match.Apply(0, [34, store.Index, (uint)Resource.Type.GroupFood, 1]));
            Assert.IsFalse(match.Apply(0, [34, store.Index, 40, 1]) || match.Apply(0, [34, store.Index, 12, 2]));
            Assert.IsTrue(match.Apply(0, [34, store.Index, (uint)Resource.Type.Coal, 1]));
            Assert.IsTrue(match.Apply(0, [34, store.Index, (uint)Resource.Type.ArrowBundle, 1]));
            Assert.IsTrue(store.Blocks(Resource.Type.Coal) && store.Blocks(Resource.Type.ArrowBundle) && !store.Blocks(Resource.Type.Stone));
            Assert.AreNotEqual(before, match.Checksum());
        }
        Assert.AreEqual(host.Checksum(), guest.Checksum());

        var late = Match(1, 38);
        Assert.IsTrue(MatchSnapshot.Restore(late, MatchSnapshot.Write(host)));
        Assert.AreEqual(host.Game.Inventories.First(i => i.Player == 0).Blocked, late.Game.Inventories.First(i => i.Player == 0).Blocked);
        Assert.AreEqual(host.Checksum(), late.Checksum());

        var old = Match(0, 37);
        Assert.IsFalse(old.Game.StoreRules || old.Apply(0, [34, 1, (uint)Resource.Type.Coal, 1]));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SaveKeepsTheBlockedGoods()
    {
        var inventories = Match(0, 38).Game.Inventories;
        var store = inventories.GetOrInsert(1);
        Assert.IsFalse(Save(store).GetSections("inventory").Single().HasValue("blocked"));
        store.Block(Resource.Type.Lumber, true);
        store.Block(Resource.Type.Bow, true);
        var copy = inventories.GetOrInsert(2);
        copy.ReadFrom(Save(store).GetSections("inventory").Single());
        Assert.AreEqual(store.Blocked, copy.Blocked);
        Assert.IsTrue(copy.Blocks(Resource.Type.Lumber) && copy.Blocks(Resource.Type.Bow) && !copy.Blocks(Resource.Type.Stone));
    }

    static SaveReaderTextFile Save(Inventory store)
    {
        using var bytes = new System.IO.MemoryStream();
        using (var text = new System.IO.StreamWriter(bytes, leaveOpen: true))
        {
            var section = new SaveWriterTextSection("inventory", 1);
            store.WriteTo(section);
            Assert.IsTrue(section.Write(text));
        }
        bytes.Position = 0;
        using var reader = new System.IO.StreamReader(bytes);
        return new SaveReaderTextFile(reader);
    }
}
