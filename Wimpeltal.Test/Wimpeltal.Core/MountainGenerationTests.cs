using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class MountainGenerationTests
{
    [TestMethod]
    [DataRow("4572575664615657")]
    [DataRow("3376565762231457")]
    [DataRow("8736817331824118")]
    [DataRow("7761628226124627")]
    [DataRow("6148257461856624")]
    public void PreviouslyGoldlessMapsHaveAUsableGoldMine(string seed)
    {
        var map = new Map(new MapGeometry(3), null);
        var generator = new ClassicMissionMapGenerator(map, new Random(seed));
        generator.Init();
        generator.Generate();
        map.InitTiles(generator);
        var game = new Game(map);
        Assert.IsTrue(map.GetGoldDeposit() > 0);
        foreach (uint p in map.Geometry)
        {
            if (map.GetResourceType(p) == Map.Minerals.Gold && map.GetResourceAmount(p) >= 12 &&
                Map.MapSpaceFromObject[(int)map.GetObject(p)] == Map.Space.Open &&
                Map.MapSpaceFromObject[(int)map.GetObject(map.MoveDownRight(p))] == Map.Space.Open &&
                game.CanBuildMine(p)) return;
        }
        Assert.Fail("No free mine and flag site at the centre of the new gold vein.");
    }

    [TestMethod]
    public void ARangeCanCrossBothMapSeamsWhileACornerContactIsSeparate()
    {
        var map = new Map(new MapGeometry(3), null);
        var generator = Grassland(map);
        var tiles = generator.GetLandscape();
        foreach (uint x in new[] { map.Columns - 2, map.Columns - 1, 0u, 1u })
            foreach (uint y in new[] { map.Rows - 1, 0u, 1u })
            {
                var tile = tiles[map.Position(x, y)];
                tile.TypeUp = Map.Terrain.Tundra2;
                tile.TypeDown = Map.Terrain.Snow0;
            }
        var corner = tiles[map.Position(2, 2)];
        corner.TypeUp = Map.Terrain.Tundra0;
        generator.ConsolidateMountains();
        Assert.AreEqual(Map.Terrain.Grass2, corner.TypeUp);
        Assert.AreEqual(12, tiles.Count(t => t.TypeUp == Map.Terrain.Tundra2 && t.TypeDown == Map.Terrain.Snow0));
    }

    [TestMethod]
    public void AnOreBearingTipKeepsItsMineSiteAndGrowsAroundWaterAndDesert()
    {
        var map = new Map(new MapGeometry(3), null);
        var generator = Grassland(map);
        var tiles = generator.GetLandscape();
        uint peak = map.Position(map.Columns - 1, 12), ore = map.MoveRight(peak);
        tiles[ore].Mineral = Map.Minerals.Iron;
        tiles[ore].ResourceAmount = 12;
        tiles[peak].TypeDown = Map.Terrain.Tundra1;
        tiles[peak].TypeUp = Map.Terrain.Water3;
        tiles[map.MoveLeft(peak)].TypeDown = Map.Terrain.Desert0;
        generator.ConsolidateMountains();
        Assert.AreEqual(Map.Terrain.Water3, tiles[peak].TypeUp);
        Assert.AreEqual(Map.Terrain.Desert0, tiles[map.MoveLeft(peak)].TypeDown);
        Assert.AreEqual(Map.Terrain.Tundra1, tiles[peak].TypeDown);
        Assert.AreEqual(Map.Minerals.Iron, tiles[ore].Mineral);
        Assert.AreEqual(12, tiles[ore].ResourceAmount);
        map.InitTiles(generator);
        Assert.IsTrue(new Game(map).CanBuildMine(ore));
        Assert.AreEqual(24, Areas(map).Single());
    }

    [TestMethod]
    [DataRow("8667715887436237", 3, "59C7414D3D75C51215FFBA6C7A93B8621FCBA4B41C758992A5F5881348EDD4EB")]
    [DataRow("2831713285431227", 4, "F3D850DFBB7FAA46935B538D78CC50F05ACE484053A17E76A3029E7CA019F878")]
    public void ClassicSeedsKeepTheirObjectsHeightsAndDepositsWithoutTinyRanges(string seed, int size, string original)
    {
        var map = new Map(new MapGeometry((uint)size), null);
        var generator = new ClassicMissionMapGenerator(map, new Random(seed));
        generator.Init();
        generator.Generate();
        // Recorded from the classic generator before the terrain cleanup.
        byte[] data = generator.GetLandscape().SelectMany(t =>
            new[] { (byte)t.Height, (byte)t.Object, (byte)t.Mineral, (byte)t.ResourceAmount }).ToArray();
        Assert.AreEqual(original, Convert.ToHexString(SHA256.HashData(data)));
        map.InitTiles(generator);
        var areas = Areas(map).ToArray();
        Assert.IsTrue(areas.Min() >= 24);
        Assert.IsTrue(areas.Max() > 250);
    }

    static ClassicMapGenerator Grassland(Map map)
    {
        var generator = new ClassicMapGenerator(map, new Random(1));
        foreach (var tile in generator.GetLandscape())
            tile.TypeUp = tile.TypeDown = Map.Terrain.Grass1;
        return generator;
    }

    // Measure connected components independently from the generator, using
    // unordered vertex pairs as edges rather than directional lookups.
    static IEnumerable<int> Areas(Map map)
    {
        var edges = new Dictionary<(uint, uint), List<int>>();
        var triangles = new List<(uint, uint)[]>();
        foreach (uint p in map.Geometry)
        {
            if (map.TypeUp(p) >= Map.Terrain.Tundra0) Add(p, map.MoveDownRight(p), map.MoveDown(p));
            if (map.TypeDown(p) >= Map.Terrain.Tundra0) Add(p, map.MoveDownRight(p), map.MoveRight(p));
        }
        var seen = new HashSet<int>();
        var open = new Stack<int>();
        for (int i = 0; i < triangles.Count; i++)
        {
            if (seen.Contains(i)) continue;
            int before = seen.Count;
            open.Push(i);
            while (open.TryPop(out int t))
                if (seen.Add(t))
                    foreach (var edge in triangles[t])
                        foreach (int neighbor in edges[edge]) open.Push(neighbor);
            yield return seen.Count - before;
        }

        void Add(uint a, uint b, uint c)
        {
            static (uint, uint) Edge(uint x, uint y) => x < y ? (x, y) : (y, x);
            var triangle = new[] { Edge(a, b), Edge(b, c), Edge(c, a) };
            foreach (var edge in triangle)
            {
                if (!edges.TryGetValue(edge, out var faces)) edges[edge] = faces = new List<int>();
                faces.Add(triangles.Count);
            }
            triangles.Add(triangle);
        }
    }
}
