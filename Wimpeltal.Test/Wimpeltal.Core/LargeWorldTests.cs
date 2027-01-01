using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Shortcuts for large worlds have to give what the plain way gives.
[TestClass]
public class LargeWorldTests
{
    static Game Load(int format)
    {
        using var file = typeof(LargeWorldTests).Assembly.GetManifestResourceStream($"format-{format}.save.gz");
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        var save = new MemoryStream();
        zip.CopyTo(save);
        save.Position = 0;
        return HeadlessGame.Load(save);
    }

    static uint Sample(Game game, uint pos)
    {
        var map = game.Map;
        int shade = 8 + (int)map.GetHeight(map.MoveRight(pos)) - (int)map.GetHeight(map.MoveDown(pos));
        int thing = map.GetObject(pos) switch
        {
            Map.Object.Flag => 255,
            >= Map.Object.SmallBuilding and <= Map.Object.Castle =>
                (byte)(game.GetBuildingAtPosition(pos)?.BuildingType ?? Building.Type.None),
            >= Map.Object.Tree0 and <= Map.Object.Palm3 => 254,
            _ => 0
        };
        return (uint)map.TypeUp(pos) | (uint)Math.Clamp(shade, 0, 15) << 4 |
            (map.HasOwner(pos) ? map.GetOwner(pos) + 1 : 0) << 8 | map.Paths(pos) << 16 | (uint)thing << 24;
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(12)]
    public void TheOverviewReadsEveryTile(int format)
    {
        var game = Load(format);
        var map = game.Map;
        int width = (int)map.Columns;
        var row = new uint[width];
        // The anchor lies anywhere, so a row may begin in the middle of the map.
        foreach (uint start in Enumerable.Range(0, (int)map.Rows).Select(r => map.PositionAdd(0, 7 * r + 3, r)))
        {
            map.ReadOverview(game, start, row);
            uint pos = start;
            foreach (uint value in row)
            {
                Assert.AreEqual(Sample(game, pos), value, $"tile {pos}");
                pos = map.MoveRight(pos);
            }
            Assert.IsFalse(map.ReadOverview(game, start, row), "nothing has changed");
            row[width / 2] ^= 1u << 8;
            Assert.IsTrue(map.ReadOverview(game, start, row), "one tile has changed");
        }
        game.Close();
    }

    [TestMethod]
    [DataRow(1, true)]
    [DataRow(12, true)]
    [DataRow(12, false)]
    public void TheRouteSearchKnowsTheSameSteps(int format, bool newRules)
    {
        var game = Load(format);
        game.RulesV63 = game.RulesV71 = newRules;
        var map = game.Map;
        uint flag = map.Geometry.First(map.HasFlag);
        uint open = map.Geometry.First(p => game.WagonGround(p, null));
        var wagon = new Tribock(game, 1, 0, open);
        game.Tribocks.Add(new Tribock(game, 0, 0, map.Geometry.Last(p => game.WagonGround(p, null))));
        game.Tribocks.Add(wagon);
        var ways = WagonGroundCache.For(map);
        int allowed = 0, walls = 0;
        foreach (bool ignoreWagons in new[] { false, true })
        {
            using var unchanged = ways.Keep();
            foreach (uint from in map.Geometry)
                for (var d = Direction.Right; d <= Direction.Up; ++d)
                {
                    uint to = map.Move(from, d);
                    bool step = game.WagonStep(from, to, d, wagon, ignoreWagons);
                    Assert.AreEqual(step, game.WagonStep(from, to, d, wagon, ignoreWagons, ways), $"{from} {d}");
                    if (step) allowed++;
                    if ((ways.Ground(game, to) & WagonGroundCache.BesideWalls) != 0) walls++;
                }
        }
        Assert.IsTrue(allowed > 1000 && walls > 10 && flag < map.TileCount);

        // What was learned does not outlive the search.
        uint rock = map.Geometry.First(p => game.WagonGround(p, null) && map.GetObject(p) == Map.Object.None);
        using (ways.Keep()) Assert.AreNotEqual(WagonGroundCache.Blocked, ways.Ground(game, rock));
        map.SetObject(rock, Map.Object.Stone0, 0);
        using (ways.Keep()) Assert.AreEqual(WagonGroundCache.Blocked, ways.Ground(game, rock));
        game.Close();
    }

    // The search as it was in 2.4.10. Equal steps must be taken in the same order.
    static bool PlainSurveyStep(Map map, uint start, uint goal, bool avoidTraffic, out Direction step, HashSet<uint> unreachable)
    {
        step = Direction.None;
        if (unreachable?.Contains(start) == true) return false;
        if (start == goal) return true;
        var costs = new Dictionary<uint, int> { [start] = 0 };
        var open = new PriorityQueue<(uint Position, Direction First, int Cost), (int Total, int Remaining)>();
        open.Enqueue((start, Direction.None, 0), (0, 0));
        while (open.TryDequeue(out var node, out _))
        {
            if (node.Position == goal)
            {
                step = node.First;
                return true;
            }
            if (node.Cost > costs[node.Position]) continue;
            for (var direction = Direction.Right; direction <= Direction.Up; ++direction)
            {
                uint next = map.Move(node.Position, direction);
                int cost = node.Cost + 1;
                if ((costs.TryGetValue(next, out int known) && known <= cost) ||
                    (avoidTraffic && map.HasSerf(next) && next != goal) ||
                    !Serf.CanPatrolStand(map, next) || map.RoadSegmentInWater(node.Position, direction)) continue;
                int remaining = map.Distance(next, goal);
                costs[next] = cost;
                open.Enqueue((next, node.Cost == 0 ? direction : node.First, cost), (cost + remaining, remaining));
            }
        }
        unreachable?.UnionWith(costs.Keys);
        return false;
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(12)]
    public void GeologistsWalkTheSameWay(int format)
    {
        var game = Load(format);
        var map = game.Map;
        var random = new System.Random(7);
        var people = map.Geometry.Where(p => map.HasSerf(p)).ToArray();
        // Spots closed in by rocks, as the tip of a mountain often is.
        var closed = new List<uint>();
        for (uint p = 500; p < map.TileCount && closed.Count < 12; p += 977)
        {
            if (!Serf.CanPatrolStand(map, p) || map.HasBuilding(p) || map.Paths(p) != 0) continue;
            closed.Add(p);
            for (var d = Direction.Right; d <= Direction.Up; ++d)
                if (map.Paths(map.Move(p, d)) == 0 && map.GetObject(map.Move(p, d)) is not (>= Map.Object.Flag and <= Map.Object.Castle))
                    map.SetObject(map.Move(p, d), Map.Object.Stone0, 0);
        }
        var plainIsland = new HashSet<uint>();
        var island = new HashSet<uint>();
        int found = 0, none = 0;
        for (int i = 0; i < 500; ++i)
        {
            uint start = people[random.Next(people.Length)];
            uint goal = i % 4 == 0 ? closed[random.Next(closed.Count)] : map.PositionAdd(start, random.Next(-30, 31), random.Next(-30, 31));
            bool avoid = (i & 1) != 0, shared = i % 5 == 0;
            bool expected = PlainSurveyStep(map, start, goal, avoid, out var way, shared ? plainIsland : null);
            Assert.AreEqual(expected, Serf.TrySurveyStep(map, start, goal, avoid, out var step, shared ? island : null), $"{start} {goal}");
            Assert.AreEqual(way, step, $"{start} {goal}");
            if (expected) found++; else none++;
        }
        Assert.IsTrue(island.SetEquals(plainIsland));
        Assert.IsTrue(found > 100 && none > 50, $"{found} {none}");
        game.Close();
    }

    [TestMethod]
    public void UnusualNumbersStillTakeTheGeneralParser()
    {
        Assert.AreEqual(-7, new SaveReaderTextValue("-7").ReadInt());
        Assert.AreEqual(7, new SaveReaderTextValue(" 7 ").ReadInt());
        Assert.AreEqual(int.MaxValue, new SaveReaderTextValue("2147483647").ReadInt());
        Assert.AreEqual(uint.MaxValue, new SaveReaderTextValue("4294967295").ReadUInt());
        Assert.AreEqual(999999999u, new SaveReaderTextValue("999999999").ReadUInt());
        foreach (string bad in new[] { "", "x", "1:", "1/", "9999999999", "٣" })
        {
            bool failed = false;
            try { new SaveReaderTextValue(bad).ReadInt(); } catch (Exception e) when (e is FormatException or OverflowException) { failed = true; }
            Assert.IsTrue(failed, bad);
        }
    }
}
