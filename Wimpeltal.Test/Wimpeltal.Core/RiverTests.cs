using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class RiverTests
{
    [TestMethod]
    public void FreeMapRiverChoicePreservesExistingCoursesAndFishWhenLoaded()
    {
        int samples = int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_RIVER_CHOICE_RUNS"), out int n) && n > 0 ? n : 4;
        for (uint size = 3; size <= 7; ++size)
        {
            var seeds = new Random("4835227678513462");
            int dry = 0, few = 0, many = 0, singles = 0;
            // Enough small maps to measure one dry map in a hundred.
            int runs = size == 3 ? samples * 32 : samples;
            for (int i = 0; i < runs; ++i)
            {
                var seed = new Random(seeds.Next(), seeds.Next(), seeds.Next());
                var info = new GameInfo(seed, false) { MapSize = size };
                Assert.AreEqual(RiverAmount.Few, info.Rivers);
                var normal = info.Instantiate(null, null, new Random(seed));
                info.Rivers = RiverAmount.None;
                var original = info.Instantiate(null, null, new Random(seed));
                info.Rivers = RiverAmount.Many;
                var rich = info.Instantiate(null, null, new Random(seed));
                try
                {
                    Assert.IsTrue(original.Map.HasFishHabitat && original.Map.FishChannel.IsEmpty);
                    // Many now selects longer valleys independently. Check the two
                    // layouts independently, including deterministic generation below.
                    Assert.IsTrue(rich.Map.FishChannel.ToArray().All(p => rich.Map.IsInWater(p)));
                    if (normal.Map.FishChannel.IsEmpty)
                        Assert.AreEqual(MissionDataTests.MapHash(original.Map), MissionDataTests.MapHash(normal.Map));
                    if (i == 0)
                    {
                        CheckReload(rich);
                        if (size == 3) CheckReload(original);
                        var repeat = info.Instantiate(null, null, new Random(seed));
                        try { Assert.AreEqual(MissionDataTests.MapHash(rich.Map), MissionDataTests.MapHash(repeat.Map)); }
                        finally { repeat.Close(); }
                    }
                    int before = Courses(normal, original.Map), after = Courses(rich, rich.Map);
                    if (after == 0) dry++;
                    if (after == 1) singles++;
                    few += before;
                    many += after;
                    Assert.IsTrue(after <= ClassicMapGenerator.RiverLimit(size, RiverAmount.Many));

                    int Courses(Game game, Map lakes)
                    {
                        var remaining = game.Map.FishChannel.ToArray().ToHashSet();
                        int count = 0;
                        while (remaining.Count > 0)
                        {
                            var course = CheckRiver(game.Map, lakes, remaining);
                            Assert.IsTrue(course.Count >= 16);
                            if (game == rich) CheckCrossing(game, course, seed.ToString());
                            remaining.ExceptWith(course);
                            count++;
                        }
                        return count;
                    }
                }
                finally { original.Close(); normal.Close(); rich.Close(); }
            }
            Console.WriteLine($"Size {size}, {runs} seeds: few {few}, many {many} (dry {dry}, single {singles}).");
            Assert.IsTrue(many >= 2 * few && dry * 100 <= runs);
        }
    }

    [TestMethod]
    public void Rule59FindsLongerValleysAndRetainsNavigableWater()
    {
        var seeds = new Random("4835227678513462");
        int runs = int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_VALLEY_RUNS"), out int n) && n > 0 ? n : 4;
        foreach (var amount in new[] { RiverAmount.Few, RiverAmount.Many })
        {
            int[] lengths = new int[2], courses = new int[2], lakes = new int[2];
            for (uint size = 3; size <= 7; size++)
            for (int i = 0; i < runs; ++i)
            {
                var seed = new Random(seeds.Next(), seeds.Next(), seeds.Next());
                var info = new GameInfo(seed, false) { MapSize = size, Rivers = amount };
                for (int v = 0; v < 2; v++)
                {
                    var game = info.Instantiate(null, null, new Random(seed), longValleys: v == 1);
                    try
                    {
                        var map = game.Map;
                        var water = map.FishChannel.ToArray().ToHashSet();
                        Assert.AreEqual(map.FishChannel.Length, water.Count);
                        lengths[v] += water.Count;
                        while (water.Count > 0)
                        {
                            water.ExceptWith(CheckRiver(map, map, water));
                            courses[v]++;
                        }
                        var wet = map.Geometry.Where(map.IsInWater).ToHashSet();
                        var open = new Queue<uint>();
                        while (wet.Count > 0)
                        {
                            lakes[v]++;
                            open.Enqueue(wet.First());
                            while (open.TryDequeue(out uint p))
                                if (wet.Remove(p))
                                    for (int d = 0; d < 6; d++) open.Enqueue(map.Move(p, (Direction)d));
                        }
                    }
                    finally { game.Close(); }
                }
            }
            Console.WriteLine($"{amount}, {5*runs} maps, cells {lengths[0]} -> {lengths[1]}, courses {courses[0]} -> {courses[1]}, water bodies {lakes[0]} -> {lakes[1]}");
            Assert.IsTrue((long)lengths[1] * courses[0] > (long)lengths[0] * courses[1]);
            if (amount == RiverAmount.Many) Assert.IsTrue(lakes[1] < lakes[0]);
        }
    }

    [TestMethod]
    public void ManyRiversCanReachAPoolOnALakelessSeed()
    {
        var seed = new Random("5717341643462327");
        var info = new GameInfo(seed, false) { Rivers = RiverAmount.None };
        var dry = info.Instantiate(null, null, new Random(seed));
        info.Rivers = RiverAmount.Many;
        var rich = info.Instantiate(null, null, new Random(seed));
        try
        {
            Assert.IsFalse(dry.Map.Geometry.Any(dry.Map.IsInWater));
            Assert.IsTrue(rich.Map.FishChannel.Length >= 16);
            Assert.IsTrue(rich.Map.Geometry.Count(rich.Map.IsInWater) >= rich.Map.FishChannel.Length + 6);
            Assert.IsTrue(rich.Map.Geometry.Any(p => rich.CanBuildCastle(p, rich.GetPlayer(0))));
            foreach (uint p in rich.Map.Geometry)
                Assert.AreEqual(dry.Map.GetResourceType(p), rich.Map.GetResourceType(p));
            CheckReload(rich);
        }
        finally { dry.Close(); rich.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OnlyNewFreeMapsGainRiversAndSavesKeepTheirActualTerrain()
    {
        const string seed = "2576638844855422";
        var free = new GameInfo(new Random(seed), false);
        ulong classic = RoundTrip(free, false);
        ulong legacy = RoundTrip(free, true, false);
        ulong river = RoundTrip(free, true);
        Assert.AreNotEqual(classic, river);
        Assert.AreEqual(river, RoundTrip(free, true));
        foreach (int rules in new[] { 1, 27, 28 })
        {
            var match = OnlineMatch.Create(0, seed, null, null, ruleset: rules);
            try { Assert.AreEqual(rules < 28 ? classic : legacy, MissionDataTests.MapHash(match.Game.Map)); }
            finally { match.Game.Close(); }
        }
        foreach (var preset in new[] { GameInfo.GetMission(0), GameInfo.GetTutorial(0), GameInfo.GetIntroduction() })
        {
            preset.Rivers = RiverAmount.Many;
            Assert.AreEqual(RoundTrip(preset, false), RoundTrip(preset, true));
        }
        var mission = GameInfo.GetMission(6);
        ulong fixedRiver = RoundTrip(mission, true);
        mission.Rivers = RiverAmount.None;
        Assert.AreEqual(fixedRiver, RoundTrip(mission, true));

        static ulong RoundTrip(GameInfo info, bool rivers, bool longRivers = true)
        {
            var game = info.Instantiate(null, null, new Random(info.RandomBase), rivers: rivers, fisheries: false, longRivers: longRivers, richStone: false, squareMap: false);
            try
            {
                ulong hash = MissionDataTests.MapHash(game.Map);
                using var stream = new MemoryStream();
                GameSave.Write(stream, game);
                stream.Position = 0;
                var loaded = HeadlessGame.Load(stream);
                try { Assert.AreEqual(hash, MissionDataTests.MapHash(loaded.Map)); }
                finally { loaded.Close(); }
                return hash;
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleOnGeneratedRiverCanSupplyCrossingOverWaterRoute()
    {
        const string seed = "2576638844855422";
        var game = OnlineMatch.Create(0, seed, null, null, mapSize: 4, ruleset: 28).Game;
        try
        {
            var map = game.Map;
            var player = game.GetPlayer(0);
            Assert.IsTrue(game.BuildCastle(map.Position(81, 19), player));
            uint bank = map.Position(84, 21), other = map.Position(84, 23);
            Assert.IsTrue(game.BuildFlag(bank, player));
            Assert.IsFalse(game.CanBuildBridge(bank, Direction.Down, player, out _));
            var road = new Road();
            road.Start(map.Position(82, 20));
            road.Extend(map, Direction.DownRight);
            road.Extend(map, Direction.Right);
            Assert.IsTrue(game.BuildRoad(road, player));
            uint dock = map.Position(82, 23);
            Assert.IsTrue(game.BuildFlag(dock, player));
            Assert.IsTrue(game.BuildFlag(map.Position(86, 23), player));
            var route = new Road();
            route.Start(dock);
            route.Extend(map, Direction.Up);
            for (int i = 0; i < 4; i++) route.Extend(map, Direction.Right);
            route.Extend(map, Direction.Down);
            Assert.IsTrue(game.BuildRoad(route, player, true));
            Assert.IsTrue(game.CanBuildBridge(bank, Direction.Down, player, out uint end));
            Assert.AreEqual(other, end);
            Assert.IsTrue(game.BuildBridge(bank, Direction.Down, player));
            Assert.IsTrue(game.GetFlagAtPosition(dock).IsWaterPath(Direction.Up));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SomeFreeWorldsGainNavigableWater()
    {
        var seeds = new Random("4835227678513462");
        int selected = 0, previous = 0, large = 0, huge = 0;
        int[] expanded = new int[8];
        for (int i = 0; i < 8192; ++i)
        {
            var seed = new Random(seeds.Next(), seeds.Next(), seeds.Next());
            for (uint size = 3; size <= 7; ++size)
            {
                var before = ClassicMapGenerator.RiverRandom(seed, size);
                var after = ClassicMapGenerator.RiverRandom(seed, size, true);
                if (before != null) Assert.AreEqual(before.ToString(), after?.ToString());
                if (after != null) expanded[size]++;
            }
            var oldStream = ClassicMapGenerator.RiverRandom(seed, 0);
            var newStream = ClassicMapGenerator.RiverRandom(seed, 3);
            if (ClassicMapGenerator.RiverRandom(seed, 5) != null) large++;
            if (ClassicMapGenerator.RiverRandom(seed, 7) != null) huge++;
            if (newStream != null) selected++;
            if (oldStream == null) continue;
            previous++;
            Assert.IsNotNull(newStream);
            Assert.AreEqual(oldStream.ToString(), newStream.ToString());
        }
        Console.WriteLine($"Of 8192 seeds: previous {previous}, small {selected}, large {large}, huge {huge}.");
        Assert.IsTrue(large is > 5200 and < 5700);
        Assert.IsTrue(huge is > 5900 and < 6400);
        Assert.IsTrue(previous is > 2500 and < 2950);
        Assert.IsTrue(selected is > 3900 and < 4300);
        Assert.IsTrue(expanded[3] is > 5200 and < 5700 && expanded[3] == expanded[4]);
        Assert.IsTrue(expanded[5] is > 6600 and < 7100 && expanded[5] == expanded[6]);
        Assert.IsTrue(expanded[7] is > 7300 and < 7700);
        if (int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_RIVER_RUNS"), out int samples) && samples > 0)
            for (uint size = 3; size <= 7; size++) Sample(size, samples);
        else { Sample(3, 32); Sample(5, 8); Sample(7, 8); }
    }

    static void Sample(uint size, int samples)
    {
        int attempts = 0, rivers = 0, oldSites = 0, newSites = 0, total = 0, cells = 0, oldMaps = 0, oldTotal = 0, oldCells = 0;
        int[] counts = new int[5];
        var seeds = new Random("4835227678513462");
        for (int i = 0; i < samples; ++i)
        {
            var seed = new Random(seeds.Next(), seeds.Next(), seeds.Next());
            bool attempt = ClassicMapGenerator.RiverRandom(seed, size, true) != null;
            if (attempt) attempts++;
            if (size > 3 && !attempt) continue;
            var info = new GameInfo(seed, false) { MapSize = size };
            if (ClassicMapGenerator.RiverRandom(seed, size) != null)
            {
                var old = info.Instantiate(null, null, new Random(seed), terrainV41: false, squareMap: false);
                try
                {
                    if (old.Map.FishChannel.Length > 0) oldMaps++;
                    var remaining = old.Map.FishChannel.ToArray().ToHashSet();
                    oldCells += remaining.Count;
                    while (remaining.Count > 0)
                    {
                        remaining.ExceptWith(CheckRiver(old.Map, old.Map, remaining));
                        oldTotal++;
                    }
                }
                finally { old.Close(); }
            }
            var game = info.Instantiate(null, null, new Random(seed), fisheries: false, richStone: false, squareMap: false);
            var classic = info.Instantiate(null, null, new Random(seed), rivers: false);
            try
            {
                var map = game.Map;
                var water = new HashSet<uint>();
                int wood = 0, sites = 0, originalSites = 0;
                foreach (uint p in map.Geometry)
                {
                    if (map.GetObject(p) == Map.Object.Cross)
                        for (uint j = 1; j < 91; ++j)
                            Assert.AreNotEqual(Map.Object.Cross, map.GetObject(map.PositionAddSpirally(p,j)));
                    if (classic.CanBuildCastle(p, classic.GetPlayer(0))) originalSites++;
                    if (game.CanBuildCastle(p, game.GetPlayer(0))) sites++;
                    if (classic.Map.GetObject(p) is >= Map.Object.Tree0 and <= Map.Object.Pine7) wood++;
                    if (map.GetObject(p) is >= Map.Object.Tree0 and <= Map.Object.Pine7) wood--;
                    Assert.AreEqual(classic.Map.GetResourceType(p), map.GetResourceType(p));
                    if (classic.Map.GetObject(p) is >= Map.Object.Stone0 and <= Map.Object.Stone7)
                        Assert.AreEqual(classic.Map.GetObject(p), map.GetObject(p));
                    if (map.GetHeight(p) != classic.Map.GetHeight(p))
                        for (int d = 0; d < 6; d++)
                            Assert.IsTrue(Math.Abs((int)map.GetHeight(p) - map.GetHeight(map.Move(p, (Direction)d))) <= 4);
                    if (map.IsInWater(p) && !classic.Map.IsInWater(p))
                    {
                        Assert.AreEqual(0u, map.GetHeight(p));
                        Assert.AreEqual(Map.Object.None, map.GetObject(p));
                        Assert.IsTrue(map.GetResourceFish(p) <= 7);
                        water.Add(p);
                    }
                    else Assert.AreEqual(classic.Map.GetResourceAmount(p), map.GetResourceAmount(p));
                }
                Assert.AreEqual(0, wood);
                if (water.Count == 0) continue;
                Assert.IsTrue(attempt);
                Assert.IsTrue(sites > 0);
                oldSites += originalSites;
                newSites += sites;
                Assert.IsTrue(water.Count >= 16);
                Assert.IsTrue(water.Any(p => map.GetResourceFish(p) > 0));
                int courses = 0;
                while (water.Count > 0)
                {
                    var course = CheckRiver(map, classic.Map, water);
                    Assert.IsTrue(course.Count >= 16);
                    CheckCrossing(game, course, seed.ToString());
                    cells += course.Count;
                    total++;
                    water.ExceptWith(course);
                    courses++;
                }
                Assert.IsTrue(courses <= (size == 7 ? 4 : size >= 5 ? 2 : 1));
                if (counts[courses]++ == 0) CheckSave(info, seed, classic.Map, courses);
                rivers++;
            }
            finally { classic.Close(); game.Close(); }
        }
        Console.WriteLine($"Size {size}: {samples} seeds, {attempts} attempts, river maps {oldMaps} -> {rivers}, courses {string.Join(",",counts)}, cells {oldCells}/{oldTotal} -> {cells}/{total}, castle sites {oldSites} -> {newSites}.");
        Assert.IsTrue(rivers > 0 && rivers <= attempts);
        if (samples >= 32) Assert.IsTrue(rivers >= oldMaps && cells * oldTotal > oldCells * total);
    }

    static void CheckSave(GameInfo info, Random seed, Map classic, int courses)
    {
        var game = info.Instantiate(null, null, new Random(seed), squareMap: false);
        try
        {
            // The reshaped lakeshore can also submerge a tile outside the
            // channel. Only the recorded course has the one-fish limit.
            var river = game.Map.FishChannel.ToArray();
            Assert.IsTrue(river.Length >= 16 * courses && river.Length <= ClassicMapGenerator.RiverCells(game.Map.Size) * courses);
            Assert.IsTrue(river.All(p => !classic.IsInWater(p)));
            var remaining = river.ToHashSet();
            Assert.AreEqual(river.Length, remaining.Count);
            for (int i = 0; i < courses; i++)
            {
                var course = CheckRiver(game.Map, classic, remaining);
                Assert.IsTrue(course.Count >= 16);
                remaining.ExceptWith(course);
                bool stocked = course.Any(p => Enumerable.Range(0,6).Any(d =>
                    game.Map.FishCapacity(game.Map.Move(p, (Direction)d)) > 1));
                Assert.IsTrue(course.All(p => game.Map.FishCapacity(p) == (stocked ? 1 : 0)));
            }
            Assert.AreEqual(0, remaining.Count);
            Console.WriteLine($"{courses} rivers {seed}: {river.Length} cells.");
            int humans = game.Map.Size == 7 ? 4 : 2;
            bool coop = game.Map.Size > 5;
            var online = OnlineMatch.Create(0, seed.ToString(), null, null, humans, coop ? humans : 0,
                (int)game.Map.Size, ruleset: 61, coop: coop);
            Assert.IsNotNull(online);
            try { Assert.AreEqual(MissionDataTests.MapHash(game.Map), MissionDataTests.MapHash(online.Game.Map)); }
            finally { online.Game.Close(); }
            CheckReload(game);
        }
        finally { game.Close(); }
    }

    static void CheckReload(Game game)
    {
        using var stream = new MemoryStream();
        GameSave.Write(stream, game);
        stream.Position = 0;
        var loaded = HeadlessGame.Load(stream);
        try
        {
            Assert.AreEqual(MissionDataTests.MapHash(game.Map), MissionDataTests.MapHash(loaded.Map));
            Assert.IsTrue(loaded.Map.HasFishHabitat);
            CollectionAssert.AreEqual(game.Map.FishChannel.ToArray(), loaded.Map.FishChannel.ToArray());
            foreach (uint p in game.Map.Geometry)
                Assert.AreEqual(game.Map.FishCapacity(p), loaded.Map.FishCapacity(p));
            foreach (uint p in game.Map.FishChannel)
            {
                Assert.IsTrue(game.Map.FishCapacity(p) is 0 or 1);
                Assert.AreEqual(game.Map.GetResourceFish(p), loaded.Map.GetResourceFish(p));
            }
        }
        finally { loaded.Close(); }
    }

    static HashSet<uint> CheckRiver(Map map, Map old, HashSet<uint> water)
    {
        var visited = new HashSet<uint>();
        var queue = new Queue<uint>();
        bool lake = false;
        queue.Enqueue(water.First());
        while (queue.TryDequeue(out uint p))
        {
            if (!visited.Add(p)) continue;
            for (int d = 0; d < 6; d++)
            {
                uint q = map.Move(p, (Direction)d);
                if (!map.RoadSegmentInWater(p, (Direction)d)) continue;
                if (water.Contains(q)) queue.Enqueue(q);
                else if (old.IsInWater(q) && map.GetObject(q) == Map.Object.None) lake = true;
            }
        }
        Assert.IsTrue(lake);
        return visited;
    }

    static bool HasDryDetour(Map map, uint start, uint end, HashSet<uint> water)
    {
        var visited = new HashSet<uint>();
        var queue = new Queue<uint>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out uint p))
        {
            if (p == end) return true;
            if (!visited.Add(p)) continue;
            for (int d = 0; d < 6; d++)
            {
                uint q = map.Move(p, (Direction)d);
                if (map.GetObject(q) != Map.Object.None || map.IsInWater(q) ||
                    map.RoadSegmentInWater(p, (Direction)d)) continue;
                for (uint i = 1; i < 19; i++)
                    if (water.Contains(map.PositionAddSpirally(q, i)))
                    {
                        queue.Enqueue(q);
                        break;
                    }
            }
        }
        return false;
    }

    static void CheckCrossing(Game game, HashSet<uint> water, string seed)
    {
        var map = game.Map;
        var player = game.GetPlayer(0);
        foreach (uint p in map.Geometry) map.SetOwner(p, player.Index);
        foreach (uint p in water)
        for (var along = Direction.Right; along <= Direction.Down; ++along)
        {
            var across = along.Turn(2);
            uint near = map.Move(p, across), far = map.Move(p, across.Reverse());
            uint a = map.Move(p, along), b = map.Move(p, along.Reverse());
            uint c = map.Move(a, along), d = map.Move(b, along.Reverse());
            if (!water.Contains(a) || !water.Contains(b) || !water.Contains(c) || !water.Contains(d)) continue;
            uint first = map.Move(d, across), last = map.Move(c, across);
            if (!game.CanBuildFlag(near, player) || !game.CanBuildFlag(far, player) ||
                !game.CanBuildFlag(first, player) || !game.CanBuildFlag(last, player)) continue;
            Assert.IsTrue(map.RoadSegmentInWater(near, across.Reverse()));
            Assert.IsTrue(map.RoadSegmentInWater(far, across));
            if (!HasDryDetour(map, near, far, water)) continue;
            Assert.IsTrue(game.BuildFlag(first, player));
            Assert.IsTrue(game.BuildFlag(last, player));
            var route = new Road();
            route.Start(first);
            route.Extend(map, across.Reverse());
            for (int i = 0; i < 4; i++) route.Extend(map, along);
            route.Extend(map, across);
            Assert.IsTrue(game.BuildRoad(route, player, true), seed);
            Assert.IsTrue(game.CanBuildFlag(near, player) && game.CanBuildFlag(far, player));
            return;
        }
        Assert.Fail($"No crossing on {seed}");
    }
}
