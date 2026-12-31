using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class CollectionSnapshotTests
{
    [TestMethod]
    public void NestedUpdatesRetainTheirOwnOrderAndObjectIdentity()
    {
        var flags = new Collection<Flag>(null);
        var last = flags.GetOrInsert(4);
        var first = flags.GetOrInsert(1);
        var old = flags.GetOrInsert(3);
        var outer = flags.Snapshot();
        using var live = flags.GetEnumerator();
        Assert.IsTrue(live.MoveNext());
        Assert.AreSame(first, live.Current);

        flags.Erase(3);
        var replacement = flags.GetOrInsert(3);
        flags.GetOrInsert(2);
        flags.Erase(4);
        var inner = flags.Snapshot();
        Assert.AreSame(old, outer[1]);
        Assert.AreSame(last, outer[2]);
        Assert.AreSame(replacement, inner[2]);
        Assert.AreEqual(2u, inner[1].Index);
        // Live enumeration still skips new indices and removed entries, and
        // resolves a reused index against the current collection.
        Assert.IsTrue(live.MoveNext());
        Assert.AreSame(replacement, live.Current);
        Assert.IsFalse(live.MoveNext());

        flags.ToList().Clear();
        Assert.IsTrue(inner == flags.Snapshot());
        flags.Clear();
        Assert.IsTrue(flags.Snapshot().IsEmpty);
        Assert.AreSame(first, inner[0]);
        Assert.AreSame(flags.Allocate(), flags.Snapshot()[0]);
    }
}
