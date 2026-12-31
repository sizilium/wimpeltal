using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AssetBuffer = Wimpeltal.Data.Buffer;

namespace Wimpeltal.Test.Core;

[TestClass]
public class AssetBufferTests
{
    [TestMethod]
    public unsafe void AssetBufferViewsKeepTheirStorageAcrossCompactingCollections()
    {
        using var original = new AssetBuffer(new byte[] { 9, 8, 7, 6 });
        using var view = original.GetSubBuffer(1, 2);
        var address = (nint)view.Data;

        original.Dispose();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

        Assert.AreEqual(address, (nint)view.Data);
        Assert.AreEqual((byte)8, view.PeekByte());
        Assert.AreEqual((byte)7, view.PeekByte(1));
    }
}
