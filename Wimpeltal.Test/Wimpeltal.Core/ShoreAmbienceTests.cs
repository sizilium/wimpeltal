using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Audio;

namespace Wimpeltal.Test.Core;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class ShoreAmbienceTests
{
    [TestMethod]
    public void OnlyConnectedWaterContributesEvenAcrossMapSeams()
    {
        var ambience = new ShoreAmbience();
        foreach (int size in new[] { 23, 24, 23 })
        {
            var map = new Map(new MapGeometry(3), null);
            var generator = new FlatGrassMapGenerator(map);
            var tiles = generator.GetLandscape();
            uint start = map.MoveLeft(map.Position(0, 1));
            for (int i = 0; i < size; i++)
            {
                var tile = tiles[map.PositionAdd(start, i % 6, i / 6)];
                tile.TypeUp = tile.TypeDown = Map.Terrain.Water1;
            }
            // This isolated tile touches the lake at a single vertex.
            var pond = map.MoveUpLeft(start);
            tiles[pond].TypeUp = tiles[pond].TypeDown = Map.Terrain.Water0;
            map.InitTiles(generator);
            Assert.IsFalse(ambience.Audible(map, pond));
            Assert.AreEqual(size == 24, ambience.Audible(map, start));
            Assert.AreEqual(size == 24, ambience.Audible(map, map.MoveRight(start)));
            Assert.IsFalse(ambience.Audible(map, pond));
        }
    }
}
