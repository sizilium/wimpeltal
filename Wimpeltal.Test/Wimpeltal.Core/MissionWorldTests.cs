using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class MissionWorldTests
{
    public static IEnumerable<object[]> Levels => Enumerable.Range(0, (int)GameInfo.GetMissionCount()).Select(n => new object[] { n });

    static Game Start(int level)
    {
        var info = GameInfo.GetMission((uint)level);
        return info.Instantiate(null, null, new Random(info.RandomBase));
    }

    static Game Reload(Game game)
    {
        using var stream = new MemoryStream();
        GameSave.Write(stream, game);
        stream.Position = 0;
        return HeadlessGame.Load(stream);
    }

    static bool Walkable(Map map, uint p) =>
        !map.IsInWater(p) && Map.MapSpaceFromObject[(int)map.GetObject(p)] <= Map.Space.Semipassable;

    static HashSet<uint> Land(Map map, uint start)
    {
        var reached = new HashSet<uint> { start };
        var queue = new Queue<uint>(reached);
        while (queue.TryDequeue(out uint p))
            for (var d = Direction.Right; d <= Direction.Up; ++d)
                if (map.Move(p, d) is var next && Walkable(map, next) && reached.Add(next)) queue.Enqueue(next);
        return reached;
    }

    [TestMethod, DynamicData(nameof(Levels))]
    public void WorldIsSquareDeterministicAndSurvivesSaving(int level)
    {
        string label = $"Mission {level + 1}";
        var world = MissionWorld.For(level);
        var game = Start(level);
        var again = Start(level);
        try
        {
            var map = game.Map;
            Assert.IsTrue(map.Geometry.Square, label);
            Assert.AreEqual(world.Island, map.Island, label);
            Assert.AreEqual(world.Size, GameInfo.GetMission((uint)level).MapSize, label);
            double aspect = map.Columns * 32.0 / (map.Rows * 20);
            Assert.IsTrue(aspect is >= .9 and <= 1.1, $"{label}: {aspect:0.000}");
            ulong hash = MissionDataTests.MapHash(map);
            Assert.AreEqual(hash, MissionDataTests.MapHash(again.Map), label);
            var loaded = Reload(game);
            try
            {
                Assert.AreEqual(hash, MissionDataTests.MapHash(loaded.Map), label);
                CollectionAssert.AreEqual(game.MissionRiver, loaded.MissionRiver, label);
                CollectionAssert.AreEqual(game.MissionGoals(), loaded.MissionGoals(), label);
                foreach (var player in game.Players)
                    Assert.AreEqual(game.MissionSite(player), loaded.MissionSite(loaded.GetPlayer(player.Index)), label);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); again.Close(); }
    }

    [TestMethod, DynamicData(nameof(Levels))]
    public void EveryRealmCanSettleAndBeReached(int level)
    {
        var world = MissionWorld.For(level);
        var game = Start(level);
        try
        {
            var map = game.Map;
            Assert.AreEqual(game.Players.Count(), world.Starts.Length, $"Mission {level + 1}");
            var sites = world.Starts.Select((at, n) => world.Founded
                ? game.GetPlayer((uint)n).CastlePosition : game.MissionSite(game.GetPlayer((uint)n))).ToArray();
            // A founded castle blocks its own tile, its flag stands on open ground.
            var land = Land(map, map.MoveDownRight(sites[0]));
            var goals = game.MissionGoals();
            for (int n = 0; n < sites.Length; n++)
            {
                string label = $"Mission {level + 1}, player {n}";
                uint home = sites[n];
                Assert.AreNotEqual(Global.INVALID_MAPPOS, home, label);
                Assert.IsTrue(map.Distance(home, world.Tile(map, world.Starts[n])) <= 2, label);
                if (!world.Founded) Assert.IsTrue(game.CanBuildCastle(home, game.GetPlayer((uint)n)), label);
                Assert.IsTrue(land.Contains(map.MoveDownRight(home)), label);
                for (int other = 0; other < n; other++)
                    Assert.IsTrue(map.Distance(home, sites[other]) >= 24, label);

                int large = 0, trees = 0, rocks = 0, fish = 0;
                var ore = new Dictionary<Map.Minerals, int>();
                foreach (uint p in map.Geometry)
                {
                    int distance = map.Distance(home, p);
                    if (distance > ClassicMapGenerator.OreReach) continue;
                    var thing = map.GetObject(p);
                    if (distance <= 10 && thing is >= Map.Object.Tree0 and <= Map.Object.Pine7) trees++;
                    if (distance <= 10 && Map.IsRock(thing)) rocks++;
                    if (distance <= 12 && game.CanBuildLarge(p)) large++;
                    if (map.IsInWater(p)) fish += (int)map.GetResourceFish(p);
                    else if (map.GetResourceType(p) != Map.Minerals.None)
                        ore[map.GetResourceType(p)] = ore.GetValueOrDefault(map.GetResourceType(p)) + (int)map.GetResourceAmount(p);
                }
                Assert.IsTrue(large >= 120, $"{label}: {large} large sites");
                Assert.IsTrue(trees >= 24, $"{label}: {trees} trees");
                Assert.IsTrue(rocks >= 7, $"{label}: {rocks} rocks");
                Assert.IsTrue(fish >= 20, $"{label}: {fish} fish");
                foreach (var (mineral, least) in new[] { (Map.Minerals.Coal, 200), (Map.Minerals.Iron, 130), (Map.Minerals.Gold, 90), (Map.Minerals.Stone, 50) })
                    Assert.IsTrue(ore.GetValueOrDefault(mineral) >= least, $"{label}: {mineral} {ore.GetValueOrDefault(mineral)}");
                if (n > 0) continue;
                // What the goals ask for lies within reach of the first settlement.
                long Need(params string[] keys) => goals.Where(g => keys.Contains(g.Key)).Sum(g => (long)g.Target);
                Assert.IsTrue(ore[Map.Minerals.Gold] >= 2 * Need("GoldBar"), label);
                Assert.IsTrue(ore[Map.Minerals.Iron] >= 2 * Need("Steel", "Sword", "Shield", "IronOre"), label);
            }
        }
        finally { game.Close(); }
    }

    [TestMethod, DynamicData(nameof(Levels))]
    public void TheEdgeOfTheMapDoesNotShow(int level)
    {
        var world = MissionWorld.For(level);
        var game = Start(level);
        try
        {
            var map = game.Map;
            if (world.Island)
            {
                // Open sea all around.
                foreach (uint p in map.Geometry)
                    if (map.PositionRow(p) is var row && (row < 3 || row >= map.Rows - 3) || map.Geometry.ScreenColumn(p) < 2)
                        Assert.IsTrue(map.IsInWater(p), $"Mission {level + 1} at {p}");
                Assert.AreEqual(0, IslandTests.LakesAtTheSea(map, game.MissionRiver ?? []), $"Mission {level + 1}: lake at the sea");
                // Calm water meets the surf only where a river ends.
                var river = (game.MissionRiver ?? []).ToHashSet();
                foreach (uint p in map.Geometry)
                    if (map.IsInWater(p) && !map.IsSea(p) && !river.Contains(p))
                        for (var d = Direction.Right; d <= Direction.Up; ++d)
                            Assert.IsTrue(!map.IsSea(map.Move(p, d)) || river.Any(r => map.Distance(p, r) <= 3), $"Mission {level + 1}: nook at {p}");
                return;
            }
            // The ground is no steeper across the seam than anywhere else.
            double Step(Func<uint, bool> at, Direction way) =>
                map.Geometry.Where(at).Average(p => Math.Abs((int)map.GetHeight(p) - (int)map.GetHeight(map.Move(p, way))));
            double across = Step(p => map.PositionRow(p) == map.Rows - 1, Direction.Down);
            double rows = Enumerable.Range(0, (int)map.Rows - 1).Max(r => Step(p => map.PositionRow(p) == r, Direction.Down));
            double side = Step(p => map.Geometry.ScreenColumn(p) == map.Columns - 1, Direction.Right);
            double columns = Enumerable.Range(0, (int)map.Columns - 1).Max(c => Step(p => map.Geometry.ScreenColumn(p) == c, Direction.Right));
            Assert.IsTrue(across <= rows, $"Mission {level + 1}: {across:0.00} of {rows:0.00}");
            Assert.IsTrue(side <= columns, $"Mission {level + 1}: {side:0.00} of {columns:0.00}");
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void TheWorldsOfferVariety()
    {
        var worlds = Enumerable.Range(0, (int)GameInfo.GetMissionCount()).Select(MissionWorld.For).ToArray();
        Assert.AreEqual(9, worlds.Count(w => w.Island));
        Assert.AreEqual(worlds.Length, worlds.Select(w => w.Seed).Distinct().Count());
        Assert.IsTrue(worlds.Take(4).All(w => w.Size == 3));
        Assert.IsFalse(worlds.Zip(worlds.Skip(1), (a, b) => a.Island && b.Island).Any(both => both));
        // The goals with a river find one.
        foreach (int level in new[] { 6, 14, 22 })
            Assert.IsTrue(worlds[level].Features.Any(f => f.Kind == FeatureKind.River), $"Mission {level + 1}");
        Assert.IsNull(MissionWorld.For((int)GameInfo.TribockLevel));
    }

    [TestMethod]
    public void TheBorderRiverOffersGuardPosts()
    {
        var game = Start(14);
        try
        {
            var map = game.Map;
            var player = game.GetPlayer(0);
            uint home = game.MissionSite(player);
            Assert.IsTrue(game.BuildCastle(home, player));
            foreach (uint p in map.Geometry) map.SetOwner(p, 0);
            int posts = game.MissionRiver.SelectMany(w => Enumerable.Range(1, 18).Select(i => map.PositionAddSpirally(w, (uint)i)))
                .Distinct().Count(p => map.Distance(home, p) <= 30 && game.CanBuildBuilding(p, Building.Type.Hut, player));
            Assert.IsTrue(posts >= 20, $"{posts} posts");
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(22)]
    [DataRow(30)]
    public void RivalsFoundAtTheirPlannedSites(int level)
    {
        var game = Start(level);
        try
        {
            var planned = game.Players.Select(game.MissionSite).ToArray();
            Assert.IsTrue(game.BuildCastle(planned[0], game.GetPlayer(0)));
            for (int i = 0; i < 20000 && game.Players.Any(p => !p.HasCastle); ++i) game.Update();
            foreach (var rival in game.Players.Skip(1))
                Assert.IsTrue(game.Map.Distance(planned[rival.Index], rival.CastlePosition) <= 2, $"Mission {level + 1}, player {rival.Index}");
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void AHumanMayTakeTheSiteOfARival()
    {
        var game = Start(1);
        try
        {
            uint taken = game.MissionSite(game.GetPlayer(1));
            Assert.IsTrue(game.BuildCastle(taken, game.GetPlayer(0)));
            for (int i = 0; i < 20000 && !game.GetPlayer(1).HasCastle; ++i) game.Update();
            Assert.IsTrue(game.GetPlayer(1).HasCastle);
            Assert.IsTrue(game.Map.Distance(taken, game.GetPlayer(1).CastlePosition) >= 16);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(1u, 0)]
    [DataRow(3u, 14)]
    [DataRow(7u, 6)]
    [DataRow(7u, 30)]
    public void SavesFromEarlierCampaignsKeepTheirClassicWorld(uint revision, int level)
    {
        var info = LegacyCampaign.GetMission((uint)level);
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        try
        {
            game.LoadObjectives(revision);
            var loaded = Reload(game);
            try
            {
                Assert.IsFalse(loaded.Map.Geometry.Square || loaded.Map.Island);
                Assert.AreEqual(level, loaded.MissionLevel);
                Assert.AreEqual(MissionDataTests.MapHash(game.Map), MissionDataTests.MapHash(loaded.Map));
                CollectionAssert.AreEqual(game.MissionRiver, loaded.MissionRiver);
                CollectionAssert.AreEqual(game.MissionGoals(), loaded.MissionGoals());
                Assert.AreEqual(Global.INVALID_MAPPOS, loaded.MissionSite(loaded.GetPlayer(0)));
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }
}
