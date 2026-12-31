using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class CameraProjectionTests
    {
        [TestMethod]
        [DataRow(3u, 1440, new[] { -1024, 1024 })]
        [DataRow(4u, 1440, new[] { -1024 })]
        [DataRow(3u, 1080, new int[0])]
        [DataRow(5u, 1440, new int[0])]
        public void CameraIncludesOnlyTheMapCopiesThatCanReachTheViewport(uint size, int height, int[] horizontalOffsets)
        {
            var map = new Map(new MapGeometry(size), null);
            var coordinates = new CoordinateSpace(map, null);
            var repeats = coordinates.GetMapRepeatOffsets(new Size(1920, height));

            CollectionAssert.AreEqual(horizontalOffsets, repeats.Select(offset => offset.X).ToArray());
            Assert.IsTrue(repeats.All(offset => offset.Y == map.Rows * 20));

            var original = coordinates.TileSpaceToMapSpace(map.Position(12, 5));
            foreach (var offset in repeats)
            {
                var repeat = coordinates.ViewSpaceToMapSpace(original.X + offset.X, original.Y + offset.Y);
                Assert.AreEqual(original, repeat);
            }
        }
    }
}
