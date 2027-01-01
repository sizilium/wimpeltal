using System;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass]
public class TerrainLightingTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AlpineRidgesReceiveMoreDirectionalLightThanGrass()
    {
        float Sample(Map.Terrain terrain, uint west, uint east)
        {
            var map = new Map(new MapGeometry(3), null);
            var generator = new FlatGrassMapGenerator(map);
            foreach (var tile in generator.GetLandscape())
            {
                tile.TypeUp = tile.TypeDown = terrain;
                tile.Height = 4;
            }
            map.InitTiles(generator);
            uint peak = map.Position(0, 0);
            map.SetHeight(map.MoveLeft(peak), west);
            map.SetHeight(map.MoveRight(peak), east);
            var light = new TerrainLighting(map).Plane(peak, map.MoveDown(peak), 0, 20, 20);
            return light.X + 16 * light.Y;
        }

        Assert.AreEqual(1f, Sample(Map.Terrain.Snow1, 4, 4), .0001f);
        Assert.IsTrue(Sample(Map.Terrain.Tundra1, 1, 7) > Sample(Map.Terrain.Grass1, 1, 7) + .02f);
        Assert.IsTrue(Sample(Map.Terrain.Snow1, 7, 1) < Sample(Map.Terrain.Grass1, 7, 1) - .05f);
        // Slopes in the meadow have to be seen as well.
        Assert.AreEqual(1f, Sample(Map.Terrain.Grass1, 4, 4), .0001f);
        Assert.IsTrue(Sample(Map.Terrain.Grass1, 1, 7) > 1.1f);
        Assert.IsTrue(Sample(Map.Terrain.Grass1, 7, 1) < .82f);
    }

    // The shader rounds the border between two surfaces from these numbers.
    // If the two faces at an edge disagreed, every triangle would show again.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FacesAtAnEdgeCarryTheSameSurroundings()
    {
        var map = new Map(new MapGeometry(3), null);
        var generator = new FlatGrassMapGenerator(map);
        var kinds = new[] { Map.Terrain.Grass1, Map.Terrain.Desert1, Map.Terrain.Tundra1, Map.Terrain.Snow1, Map.Terrain.Water1 };
        int next = 7;
        foreach (var tile in generator.GetLandscape())
        {
            tile.TypeUp = kinds[(next = next * 31 % 997) % 5];
            tile.TypeDown = kinds[(next = next * 31 % 997) % 5];
        }
        map.InitTiles(generator);
        var lighting = new TerrainLighting(map);
        for (uint left = 0; left < map.Geometry.TileCount; ++left)
        {
            // The two faces that share the edge from `left` to its right neighbour.
            uint right = map.MoveRight(left), top = map.MoveUp(left), bottom = map.MoveDownRight(left);
            var above = map.TypeDown(top);
            var below = map.TypeUp(left);
            var up = lighting.Surfaces(top, left, above, above, above, below);
            var down = lighting.Surfaces(bottom, left, below, below, below, above);
            uint upCorners = (uint)up.Corners, downCorners = (uint)down.Corners;
            uint upEdges = (uint)up.Edges, downEdges = (uint)down.Edges;
            Assert.AreEqual(upCorners >> 12, downCorners >> 12);
            Assert.AreEqual(upEdges & 4095, downEdges & 4095);
            Assert.AreEqual(lighting.Surfaces(right, left, above, above, above, above).Corners % 4096, upEdges & 4095);
            // Water has its own shader; land keeps its surface up to the bank.
            bool wetAbove = above <= Map.Terrain.Water3, wetBelow = below <= Map.Terrain.Water3;
            uint upOwn = upEdges >> 12 & 7, downOwn = downEdges >> 12 & 7;
            if (!wetAbove) Assert.AreEqual(wetBelow ? upOwn : downOwn, upEdges >> 21);
            if (!wetBelow) Assert.AreEqual(wetAbove ? downOwn : upOwn, downEdges >> 21);
            // Exact as a float, otherwise the codes would arrive damaged.
            foreach (float code in new[] { up.Corners, up.Edges, down.Corners, down.Edges }) Assert.IsTrue(code < 1 << 24);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Map.Terrain.Grass1)]
    [DataRow((int)Map.Terrain.Tundra2)]
    [DataRow((int)Map.Terrain.Snow0)]
    public void SharedSlopeEdgeKeepsTheSameLightingAcrossAllMaskShapes(int biome)
    {
        var terrain = (Map.Terrain)biome;
        var map = new Map(new MapGeometry(3), null);
        var generator = new FlatGrassMapGenerator(map);
        foreach (var tile in generator.GetLandscape()) tile.TypeUp = tile.TypeDown = terrain;
        map.InitTiles(generator);
        var lighting = new TerrainLighting(map);
        uint right = map.Position(0, 0), left = map.MoveLeft(right);
        uint top = map.MoveUp(left), bottom = map.MoveDownRight(left);
        Assert.AreEqual(Vector3.UnitX, lighting.Plane(top, left, 0, 20, 20));

        // Make both faces span the wrapped map boundary. Vary the common
        // edge over all 61 allowed masks, including the shortest projection.
        map.SetHeight(top, 4);
        map.SetHeight(bottom, 4);
        for (int l = -4; l <= 4; ++l)
        for (int r = -4; r <= 4; ++r)
        {
            if (Math.Abs(l - r) > 4) continue;
            map.SetHeight(left, (uint)(4 + l));
            map.SetHeight(right, (uint)(4 + r));
            lighting.Clear();
            var up = lighting.Plane(top, left, 0, 20 - 4 * l, 20 - 4 * r);
            int offset = 20 + 4 * Math.Max(l, r);
            var down = lighting.Plane(bottom, left, offset, -20 - 4 * l, -20 - 4 * r);
            for (int x = 0; x <= 32; ++x)
            {
                float y = 20 - 4 * l + (l - r) * x / 8f;
                float a = Vector3.Dot(up, new(1, x, y));
                float b = Vector3.Dot(down, new(1, x, y - 40 + offset));
                Assert.AreEqual(a, b, 1e-5f);
            }
            if (l == 0 && r == 0)
            {
                Assert.IsTrue(Vector3.Dot(up, new(1, 0, 20)) > 1);
                Assert.IsTrue(Vector3.Dot(up, new(1, 32, 20)) < 1);
            }
        }
    }
}
