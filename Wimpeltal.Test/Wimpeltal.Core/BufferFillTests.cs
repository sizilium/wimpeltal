using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Data;

namespace Wimpeltal.Test.Core
{
    // F6 (2.3.77): BufferStream.CreateFromValues used `dynamic` to convert the
    // fill value, which alone pulled Microsoft.CSharp and System.Linq.Expressions
    // into the web package. The expected bytes below were captured from the old
    // `dynamic` implementation (2.3.76) and must stay identical: the typed
    // replacement uses the same explicit numeric conversions (a float is
    // converted to an integer, not reinterpreted).
    [TestClass]
    public class BufferFillTests
    {
        static byte[] Fill<T>(T value, uint count)
        {
            // Buffer.CreateFromValues keeps a read pointer into the stream it replaces
            // (old quirk, unused by the game), so the bytes are read from the stream.
            var stream = BufferStream.CreateFromValues(value, count);
            using var bytes = new System.IO.MemoryStream();
            stream.CopyTo(bytes);
            Assert.AreEqual((long)stream.Size, bytes.Length);
            return bytes.ToArray();
        }

        [TestMethod]
        public void CreateFromValues_ProducesTheBytesOfTheOldDynamicImplementation()
        {
            // byte is the only element type the game uses (GameAssetSource.Decode / Unpack).
            CollectionAssert.AreEqual(new byte[] { 0xA5, 0xA5, 0xA5 }, Fill((byte)0xA5, 3));
            CollectionAssert.AreEqual(new byte[0], Fill((byte)0x11, 0));
            CollectionAssert.AreEqual(new byte[] { 0xFE, 0xFE }, Fill((sbyte)-2, 2));
            CollectionAssert.AreEqual(new byte[] { 0x41, 0x41 }, Fill('A', 2));
            CollectionAssert.AreEqual(new byte[] { 0xFE, 0xFF, 0xFE, 0xFF }, Fill((short)-2, 2));
            CollectionAssert.AreEqual(new byte[] { 0x34, 0x12 }, Fill((ushort)0x1234, 1));
            CollectionAssert.AreEqual(new byte[] { 0xFD, 0xFF, 0xFF, 0xFF }, Fill(-3, 1));
            CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBE, 0xAD, 0xDE, 0xEF, 0xBE, 0xAD, 0xDE }, Fill(0xDEADBEEFu, 2));
            CollectionAssert.AreEqual(new byte[] { 0x03, 0, 0, 0 }, Fill(3.75f, 1));
            CollectionAssert.AreEqual(new byte[] { 0xFB, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF }, Fill(-5L, 1));
            CollectionAssert.AreEqual(new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 }, Fill(0x0102030405060708UL, 1));
            CollectionAssert.AreEqual(new byte[] { 7, 0, 0, 0, 0, 0, 0, 0 }, Fill(7.9, 1));
        }

        [TestMethod]
        public void MutableBufferPush_RepeatsAByteLikeBefore()
        {
            var buffer = new MutableBuffer(Endian.Endianess.Big);
            buffer.Push((byte)0x5A);
            buffer.Push((byte)0x07, 3);
            CollectionAssert.AreEqual(new byte[] { 0x5A, 0x07, 0x07, 0x07 }, buffer.ReinterpretAsArray(buffer.Size));
        }
    }
}
