using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Large rocks with nine stones and the richer stone of online rule 61.
[TestClass, DoNotParallelize]
public class RockTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ALargeRockIsARockWithNineStones()
    {
        for (int left = 9; left > 0; left--)
        {
            var rock = (Map.Object)((int)Map.Object.Stone7 - left + 1);
            Assert.IsTrue(Map.IsRock(rock));
            Assert.AreEqual(left == 9, rock == Map.Object.LargeRock);
            Assert.AreEqual(left, Map.StonesLeft(rock));
            Assert.AreEqual(rock, Map.PlayableObject(rock));
            Assert.AreEqual(Map.Space.Impassable, Map.MapSpaceFromObject[(int)rock]);
        }
        foreach (var other in new[] { Map.Object.None, Map.Object.LargeRock - 1, Map.Object.Sandstone0, Map.Object.Stone })
        {
            Assert.IsFalse(Map.IsRock(other));
            Assert.AreEqual(0, Map.StonesLeft(other));
        }
    }

    // Prints the table before / after. Only rocks and the amounts of stone may differ.
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(3u, 60)]
    [DataRow(4u, 40)]
    [DataRow(5u, 24)]
    [DataRow(6u, 10)]
    [DataRow(7u, 6)]
    public void NewMapsHoldSlightlyMoreStone(uint size, int samples)
    {
        var seeds = new Random("4835227678513462");
        long[] old = new long[5], now = new long[5];
        long oldSites = 0, newSites = 0;
        int richer = 0;
        for (int i = 0; i < samples; i++)
        {
            var seed = new Random(seeds.Next(), seeds.Next(), seeds.Next());
            GameInfo Info() => new(new Random(seed), false) { MapSize = size };
            var before = Info().Instantiate(null, null, new Random(seed), richStone: false);
            var after = Info().Instantiate(null, null, new Random(seed));
            try
            {
                var (a, b) = (before.Map, after.Map);
                foreach (uint p in a.Geometry)
                {
                    Assert.AreEqual(a.GetHeight(p), b.GetHeight(p));
                    Assert.AreEqual(a.TypeUp(p), b.TypeUp(p));
                    Assert.AreEqual(a.TypeDown(p), b.TypeDown(p));
                    Assert.AreEqual(a.GetResourceType(p), b.GetResourceType(p));
                    var (was, rock) = (a.GetObject(p), b.GetObject(p));
                    if (was == rock) { }
                    else if (was == Map.Object.Stone0) Assert.AreEqual(Map.Object.LargeRock, rock);
                    else
                    {
                        Assert.AreEqual(Map.Object.None, was);
                        Assert.IsTrue(Map.IsRock(rock));
                        for (int d = 0; d < 6; d++)
                        {
                            uint next = b.Move(p, (Direction)d);
                            Assert.IsFalse(b.IsInWater(next));
                            Assert.AreNotEqual(Map.Space.Impassable, Map.MapSpaceFromObject[(int)b.GetObject(next)]);
                        }
                    }
                    uint ore = a.GetResourceAmount(p), more = b.GetResourceAmount(p) - ore;
                    if (a.GetResourceType(p) != Map.Minerals.Stone) Assert.AreEqual(0u, more);
                    else Assert.IsTrue(more <= 1 + 3 * ore / 20 && ore + more <= 31, $"{ore} + {more}");
                    Count(old, a, p);
                    Count(now, b, p);
                    if (before.CanBuildCastle(p, before.GetPlayer(0))) oldSites++;
                    if (after.CanBuildCastle(p, after.GetPlayer(0))) newSites++;
                }
                CollectionAssert.AreEqual(a.FishChannel.ToArray(), b.FishChannel.ToArray());
                if (b.Geometry.Sum(p => Map.StonesLeft(b.GetObject(p))) > a.Geometry.Sum(p => Map.StonesLeft(a.GetObject(p)))) richer++;
            }
            finally { before.Close(); after.Close(); }
        }
        string Row(string name, int i) => $"{name} {(double)old[i] / samples:0.0} -> {(double)now[i] / samples:0.0}" +
            (old[i] > 0 ? $" (+{100.0 * (now[i] - old[i]) / old[i]:0.0} %)" : "");
        Console.WriteLine($"size {size}, {samples} maps, average per map: {Row("rocks", 0)}, {Row("large", 1)}, " +
            $"{Row("stones", 2)}, {Row("ore tiles", 3)}, {Row("stone in mountains", 4)}, " +
            $"castle sites {(double)oldSites / samples:0} -> {(double)newSites / samples:0}");
        Assert.AreEqual(0, old[1]);
        Assert.AreEqual(old[3], now[3]);
        Assert.IsGreaterThan(samples * 9 / 10, richer);
        Within(1.10, 1.15, now[0], old[0]);
        Within(1.10, 1.20, now[2], old[2]);
        Within(1.10, 1.20, now[4], old[4]);
        Within(.95, 1, newSites, oldSites);
        Within(.05, .10, now[1], now[0]);

        static void Within(double low, double high, long value, long of) =>
            Assert.IsTrue(value >= low * of && value <= high * of, $"{value} / {of}");
        static void Count(long[] sum, Map map, uint p)
        {
            int left = Map.StonesLeft(map.GetObject(p));
            if (left > 0) sum[0]++;
            if (left == 9) sum[1]++;
            sum[2] += left;
            if (map.GetResourceType(p) != Map.Minerals.Stone) return;
            sum[3]++;
            sum[4] += map.GetResourceAmount(p);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow("8667715887436237")]
    [DataRow("1111111111111111")]
    [DataRow("7711223344556688")]
    public void RuleSixtyOneMatchesNewFreeMapsAndRepeats(string seed)
    {
        ulong Online(int rule)
        {
            var game = OnlineMatch.Create(0, seed, null, null, mapSize: 4, ruleset: rule).Game;
            try { return MissionDataTests.MapHash(game.Map); }
            finally { game.Close(); }
        }
        ulong Free(bool rich, bool square = false)
        {
            var info = new GameInfo(new Random(seed), aiPlayersOnly: false) { MapSize = 4 };
            var game = info.Instantiate(null, null, new Random(seed), richStone: rich, squareMap: square);
            try { return MissionDataTests.MapHash(game.Map); }
            finally { game.Close(); }
        }
        Assert.AreEqual(Online(61), Online(61));
        Assert.AreEqual(Free(true), Online(61));
        Assert.AreEqual(Free(false), Online(60));
        Assert.AreNotEqual(Online(60), Online(61));
        Assert.AreEqual(Free(true, square: true), Online(72));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void LargeRocksSurviveSaving()
    {
        var seed = new Random("8667715887436237");
        var game = new GameInfo(seed, false) { MapSize = 4 }.Instantiate(null, null, new Random(seed));
        try
        {
            Assert.IsTrue(game.Map.Geometry.Any(p => game.Map.GetObject(p) == Map.Object.LargeRock));
            using var stream = new MemoryStream();
            GameSave.Write(stream, game);
            stream.Position = 0;
            var loaded = HeadlessGame.Load(stream);
            try { Assert.AreEqual(MissionDataTests.MapHash(game.Map), MissionDataTests.MapHash(loaded.Map)); }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }
}

public partial class MilitaryPatrolTests
{
    // The whole rock, one stone at a time, across a saved game in the middle.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AQuarryTakesNineStonesFromALargeRock()
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            var hut = s.PlaceReady(28, 24, Building.Type.Stonecutter);
            s.LinkToCastle(hut);
            uint rock = s.Map.Position(31, 25);
            s.Map.SetObject(rock, Map.Object.LargeRock, -1);
            uint Stones(Game g) => g.GetResourceAmountInInventories(g.GetPlayer(s.Defender.Index), Resource.Type.Stone);
            uint start = Stones(game);
            var seen = new List<Map.Object> { Map.Object.LargeRock };
            for (int i = 0; i < 400_000 && (seen[^1] != Map.Object.None || Stones(game) < start + 9); i++)
            {
                game.Update();
                var now = game.Map.GetObject(rock);
                if (now == seen[^1]) continue;
                seen.Add(now);
                if (seen.Count != 5) continue;
                using var stream = new MemoryStream();
                GameSave.Write(stream, game);
                stream.Position = 0;
                game.Close();
                game = HeadlessGame.Load(stream);
                game.SetSpeed(10);
                Assert.AreEqual(now, game.Map.GetObject(rock));
            }
            CollectionAssert.AreEqual(new[] { Map.Object.LargeRock, Map.Object.Stone0, Map.Object.Stone1, Map.Object.Stone2,
                Map.Object.Stone3, Map.Object.Stone4, Map.Object.Stone5, Map.Object.Stone6, Map.Object.Stone7, Map.Object.None }, seen);
            Assert.AreEqual(start + 9, Stones(game));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(9)]
    [DataRow(8)]
    public void AdvisorAndTutorialFindALoneRock(int stones)
    {
        var kind = (Map.Object)((int)Map.Object.Stone7 - stones + 1);
        var s = new Scenario();
        try
        {
            s.Castle.Inventory.SetCountOf(Resource.Type.Plank, 20);
            s.Castle.Inventory.SetCountOf(Resource.Type.Stone, 20);
            uint rock = s.Map.Position(26, 22);
            s.Map.SetObject(rock, kind, -1);
            var hint = Advice(s).Single(h => h.Key == "stonecutter");
            Assert.IsLessThanOrEqualTo(8, s.Map.Distance(hint.Position, rock));
            Assert.AreEqual(0, s.Game.TutorialStone(s.Defender).State);
            s.Map.SetObject(rock, Map.Object.None, -1);
            s.Map.SetObject(s.Map.Position(46, 24), kind, -1);
            Assert.AreEqual(1, s.Game.TutorialStone(s.Defender).State);
        }
        finally { s.Game.Close(); }
    }
}
