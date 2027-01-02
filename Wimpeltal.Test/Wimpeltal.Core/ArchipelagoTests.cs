using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Rule 73: a world of several islands in one sea.
[TestClass]
public class ArchipelagoTests
{
    static string Seed(int n)
    {
        var random = new System.Random(7000 + n);
        return string.Concat(Enumerable.Range(0, 16).Select(_ => (char)('1' + random.Next(8))));
    }

    static Game Create(string seed, uint size, int players)
    {
        PlayerFace[] faces = [PlayerFace.LadyAmalie, PlayerFace.KumpyOnefinger, PlayerFace.Balduin, PlayerFace.Frollin];
        var roster = Enumerable.Range(0, players).Select(i => new PlayerInfo(faces[i % 4], PlayerInfo.PlayerColors[i % PlayerInfo.PlayerColors.Length], 40, 40)).ToArray();
        var random = new Random(seed);
        return new GameInfo(random, size, roster) { Archipelago = true }.Instantiate(null, null, random);
    }

    static (Map Map, ClassicMissionMapGenerator Generator) World(string seed, uint size, int homes, IslandDeposit? special = null)
    {
        var map = new Map(new MapGeometry(size, true, true, archipelago: true), null);
        var generator = new ClassicMissionMapGenerator(map, new Random(seed));
        generator.Init(LandscapeParameters.Classic with { Homes = homes, Special = special });
        generator.Generate();
        map.InitTiles(generator);
        return (map, generator);
    }

    // Fields of water between neighbouring islands.
    static int[,] Gaps(Map map)
    {
        int count = map.Isles.Count;
        var gaps = new int[count, count];
        for (int a = 0; a < count; a++) for (int b = 0; b < count; b++) gaps[a, b] = a == b ? 0 : 999;
        var owner = new int[map.TileCount];
        var far = new int[map.TileCount];
        var open = new Queue<uint>();
        foreach (uint p in map.Geometry)
            if (map.IsReef(p)) owner[p] = -1;
            else if (map.IsleAt(p) >= 0) { owner[p] = map.IsleAt(p) + 1; open.Enqueue(p); }
        while (open.TryDequeue(out uint p))
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (owner[next] == 0) { owner[next] = owner[p]; far[next] = far[p] + 1; open.Enqueue(next); }
                else if (owner[next] > 0 && owner[next] != owner[p])
                {
                    int a = owner[p] - 1, b = owner[next] - 1, water = far[p] + far[next];
                    if (water < gaps[a, b]) gaps[a, b] = gaps[b, a] = water;
                }
            }
        return gaps;
    }

    static int Beaches(Map map, Isle isle)
    {
        var left = isle.Tiles.Where(map.IsBeach).ToHashSet();
        int found = 0;
        while (left.Count > 0)
        {
            var open = new Queue<uint>([left.First()]);
            left.Remove(open.Peek());
            int size = 0;
            while (open.TryDequeue(out uint p))
            {
                size++;
                for (int d = 0; d < 6; d++)
                    if (left.Remove(map.Move(p, (Direction)d))) open.Enqueue(map.Move(p, (Direction)d));
            }
            // A long shore counts as several landing places.
            if (size >= 5) found += 1 + size / 24;
        }
        return found;
    }

    [TestMethod]
    [DataRow(3u), DataRow(4u), DataRow(5u), DataRow(6u), DataRow(7u)]
    public void WorldsAreFairAndOpen(uint size)
    {
        // The full check of 200 seeds per size runs with ISLES=200.
        int worlds = int.TryParse(Environment.GetEnvironmentVariable("ISLES"), out int n) ? n : 12;
        string folder = Environment.GetEnvironmentVariable("ISLE_PICTURES");
        var faults = new System.Collections.Concurrent.ConcurrentBag<string>();
        var nearest = new System.Collections.Concurrent.ConcurrentBag<int>();
        var notes = new System.Collections.Concurrent.ConcurrentBag<(int, string)>();
        double worstLand = 0, worstOre = 0, slowest = 0;
        object gate = new();
        System.Threading.Tasks.Parallel.For(0, worlds, new() { MaxDegreeOfParallelism = 6 }, i =>
        {
            int homes = size >= 7 && i % 4 == 3 ? 8 : size == 6 && i % 4 == 3 ? 6 : 2 + i % 3;
            string name = $"{size} #{i} {Seed(i)} {homes}";
            void Check(bool right, string text) { if (!right) faults.Add($"{name}: {text}"); }

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var (_, generator) = World(Seed(i), size, homes);
            double took = watch.Elapsed.TotalMilliseconds;
            // No more than four realms in a game without partners.
            var game = Create(Seed(i), size, Math.Min(homes, 4));
            var map = homes > 4 ? World(Seed(i), size, homes).Map : game.Map;
            uint[] sites = homes > 4 ? generator.HomeSites : game.HomeSites;
            var isles = map.Isles;
            if (folder != null && i < 12) Draw(map, sites, Path.Combine(folder, $"{size}-{i}-{homes}.ppm"));
            Check(sites.Length == homes && generator.IsleKinds.Length == isles.Count, $"{generator.IsleKinds.Length} drawn, {isles.Count} found, {sites.Length} homes");
            var own = sites.Select(map.IsleAt).ToArray();
            Check(own.Distinct().Count() == homes && !own.Contains(-1), "a home island of one's own");
            foreach (uint p in map.Geometry)
            {
                int column = map.Geometry.ScreenColumn(p), row = (int)map.PositionRow(p);
                if (Math.Min(Math.Min(column, (int)map.Columns - 1 - column) * 32, Math.Min(row, (int)map.Rows - 1 - row) * 20) <= 4 * 32 && !map.IsSea(p)) { Check(false, "land at the seam"); break; }
                if (map.IsSea(p) && map.GetObject(p) != Map.Object.None) { Check(false, "something in the sea"); break; }
            }
            for (int d = 0; d < 3; d++)
                Check(map.Geometry.All(p => Math.Abs((int)map.GetHeight(p) - (int)map.GetHeight(map.Move(p, (Direction)d))) <= 4), "steep");
            if (own.Contains(-1)) return;

            // Equal shares.
            (int Low, int High) Range(Func<int, int> of) { var v = own.Select(of).ToArray(); return (v.Min(), v.Max()); }
            var (small, large) = Range(k => isles[k].Tiles.Length);
            double landGap = (double)large / small - 1, oreGap = 0;
            Check(landGap <= .03, $"land {small}-{large}");
            var text = new System.Text.StringBuilder($"{name} {took:0} ms, {isles.Count} isles, home {small}-{large}");
            foreach (var mineral in new[] { Map.Minerals.Coal, Map.Minerals.Iron, Map.Minerals.Stone, Map.Minerals.Gold })
            {
                int Sum(int k) => isles[k].Tiles.Where(p => map.GetResourceType(p) == mineral).Sum(p => (int)map.GetResourceAmount(p));
                var (low, high) = Range(Sum);
                oreGap = Math.Max(oreGap, (double)high / Math.Max(1, low) - 1);
                text.Append($", {mineral} {low}-{high}/{Enumerable.Range(0, isles.Count).Where(k => !own.Contains(k)).Sum(Sum)}");
                Check(low > 0 && high <= 1.03 * low + 1, $"{mineral} {low}-{high}");
            }
            bool Tree(uint p) => map.GetObject(p) is >= Map.Object.Tree0 and <= Map.Object.Pine7;
            var (few, many) = Range(k => isles[k].Tiles.Count(Tree));
            Check(few >= .85 * many, $"trees {few}-{many}");
            var (lowRock, highRock) = Range(k => isles[k].Tiles.Count(p => Map.IsRock(map.GetObject(p))));
            Check(highRock - lowRock <= 4 && lowRock >= 12, $"rocks {lowRock}-{highRock}");
            text.Append($", trees {few}-{many}, rocks {lowRock}-{highRock}");

            // Every island can be reached, entered and settled.
            var gaps = Gaps(map);
            int straits = 0, close = 0;
            for (int a = 0; a < isles.Count; a++)
            {
                int beaches = Beaches(map, isles[a]);
                Check(beaches >= 2, $"isle {a} ({generator.IsleKinds[a]}) has {beaches} beaches");
                nearest.Add(Enumerable.Range(0, isles.Count).Where(b => b != a).Min(b => gaps[a, b]));
                for (int b = a + 1; b < isles.Count; b++)
                    if (gaps[a, b] < 5) close++;
                    else if (gaps[a, b] <= 8) straits++;
            }
            Check(close == 0, $"{close} gaps under 5");
            Check(straits is >= 1 and <= ClassicMapGenerator.MostStraits, $"{straits} straits");
            // Ships pass every reef on both sides, and nobody builds there.
            foreach (uint p in map.Geometry.Where(map.IsReef))
            {
                Check(Enumerable.Range(0, 61).All(k => map.PositionAddSpirally(p, (uint)k) is var q && (map.IsSea(q) || map.IsReef(q))), "a reef at the shore");
                Check(map.GetObject(p) == Map.Object.None, "something on a reef");
            }
            // The way to the next free island is about as long for everybody.
            var (near, distant) = Range(k => Enumerable.Range(0, isles.Count).Where(b => !own.Contains(b)).Min(b => gaps[k, b]));
            Check(distant - near <= 8, $"next free island {near}-{distant}");
            text.Append($", straits {straits}, next {near}-{distant}");

            if (homes <= 4)
            {
                var (tight, wide) = Range(k => isles[k].Tiles.Count(game.CanBuildLarge));
                // Four homes on the smallest world: single hills weigh more there.
                Check(tight >= (size == 3 ? .7 : .8) * wide, $"large plots {tight}-{wide}");
                text.Append($", plots {tight}-{wide}");
                for (int seat = 0; seat < homes; seat++)
                {
                    uint site = game.HomeSite(game.GetPlayer((uint)seat));
                    Check(site != Global.INVALID_MAPPOS && map.Distance(site, sites[seat]) <= 4, $"castle of seat {seat}");
                    if (site == Global.INVALID_MAPPOS) continue;
                    int wood = 0, stone = 0;
                    for (uint k = 7; k < 217; k++)
                    {
                        uint p = map.PositionAddSpirally(site, k);
                        if (Tree(p)) wood++;
                        if (Map.IsRock(map.GetObject(p))) stone++;
                    }
                    Check(wood >= 10 && stone >= 4, $"seat {seat} begins with {wood} trees, {stone} rocks");
                }
                var first = map.Geometry.First(map.IsOpenSea);
                var reached = new HashSet<uint> { first };
                var open = new Queue<uint>(reached);
                while (open.TryDequeue(out uint p))
                    for (int d = 0; d < 6; d++)
                    {
                        uint next = map.Move(p, (Direction)d);
                        if (!map.IsEdge(next) && map.IsOpenSea(next) && reached.Add(next)) open.Enqueue(next);
                    }
                for (int a = 0; a < isles.Count; a++)
                    Check(isles[a].Tiles.Any(p => game.HarbourWater(p) is var w && w != Global.INVALID_MAPPOS && reached.Contains(w)),
                        $"isle {a} ({generator.IsleKinds[a]}) no harbour with a way to the sea");
            }
            if (i < 12) notes.Add((i, text.ToString()));
            lock (gate) { worstLand = Math.Max(worstLand, landGap); worstOre = Math.Max(worstOre, oreGap); slowest = Math.Max(slowest, took); }
            game.Close();
        });
        var sorted = nearest.Order().ToArray();
        string summary = $"size {size}: {worlds} worlds, {faults.Count} faults, land apart {100 * worstLand:0.0} %, ore {100 * worstOre:0.0} %, slowest {slowest:0} ms, nearest island 10/50/90 % {sorted[sorted.Length / 10]}/{sorted[sorted.Length / 2]}/{sorted[sorted.Length * 9 / 10]} max {sorted[^1]}, in 10-20 {100 * sorted.Count(g => g is >= 10 and <= 20) / sorted.Length} %";
        string log = string.Join("\n", notes.OrderBy(t => t.Item1).Select(t => t.Item2).Append(summary));
        Console.WriteLine(log);
        if (Environment.GetEnvironmentVariable("ISLE_LOG") is { } file) File.WriteAllText($"{file}{size}.log", log + "\n" + string.Join("\n", faults.Order()) + "\n");
        Assert.AreEqual("", string.Join("\n", faults.Order().Take(20)), $"{faults.Count} faults");
    }

    static void Draw(Map map, uint[] sites, string file)
    {
        using var stream = File.Create(file);
        int wide = (int)map.Columns * 8, high = (int)map.Rows * 5;
        var picture = new byte[3 * wide * high];
        for (int y = 0; y < high; y++)
            for (int x = 0; x < wide; x++)
            {
                int row = y / 5, column = (x + row % 2 * 4) / 8;
                uint p = map.WrappedPosition(column + row / 2, row);
                int h = (int)map.GetHeight(p), light = 6 * (h - (int)map.GetHeight(map.MoveLeft(p)) + h - (int)map.GetHeight(map.MoveUp(p)));
                (int r, int g, int b) = map.IsInWater(p) ? map.IsSea(p) ? map.IsOpenSea(p) ? (24, 88, 142) : (64, 156, 184) : (110, 200, 236) : map.TypeUp(p) switch
                {
                    >= Map.Terrain.Snow0 => (232, 236, 242),
                    >= Map.Terrain.Tundra0 => (126, 122, 120),
                    _ => map.IsBeach(p) ? (226, 200, 130) : (118, 158, 66)
                };
                if (!map.IsInWater(p)) (r, g, b) = (r + light, g + light, b + light);
                var ore = map.GetResourceType(p);
                if (x % 8 is 3 or 4 && y % 5 is 2 or 3 && ore != Map.Minerals.None && map.GetResourceAmount(p) > 0 && map.TypeUp(p) >= Map.Terrain.Tundra0)
                    (r, g, b) = ore switch { Map.Minerals.Coal => (20, 20, 20), Map.Minerals.Iron => (190, 70, 50), Map.Minerals.Gold => (255, 205, 30), _ => (235, 235, 225) };
                var obj = map.GetObject(p);
                if (obj is >= Map.Object.Tree0 and <= Map.Object.Pine7 && x % 8 is > 1 and < 7) (r, g, b) = (34, 84, 34);
                else if (Map.IsRock(obj) && x % 8 is > 1 and < 6) (r, g, b) = (200, 200, 200);
                if (sites.Any(home => map.Distance(home, p) <= 1)) (r, g, b) = (214, 40, 40);
                int at = 3 * (y * wide + x);
                (picture[at], picture[at + 1], picture[at + 2]) = ((byte)Math.Clamp(r, 0, 255), (byte)Math.Clamp(g, 0, 255), (byte)Math.Clamp(b, 0, 255));
            }
        stream.Write(System.Text.Encoding.ASCII.GetBytes($"P6 {wide} {high} 255\n"));
        stream.Write(picture);
    }

    [TestMethod]
    public void TheSameSeedMakesTheSameWorld()
    {
        foreach (uint size in new uint[] { 3, 5, 7 })
        {
            Assert.AreEqual(Hash(), Hash());

            uint Hash()
            {
                var map = World(Seed(1), size, 3).Map;
                uint hash = 2166136261;
                foreach (uint p in map.Geometry)
                    foreach (uint v in new[] { map.GetHeight(p), (uint)map.GetObject(p), (uint)map.TypeUp(p), (uint)map.TypeDown(p), (uint)map.GetResourceType(p), (uint)map.GetResourceAmount(p) })
                        hash = unchecked((hash ^ v) * 16777619);
                return hash;
            }
        }
    }

    [TestMethod]
    public void AMissionPutsOneDepositOnOneFreeIsland()
    {
        for (int n = 0; n < 12; n++)
        {
            var (map, generator) = World(Seed(n), 4, 2, new IslandDeposit(n % 5, Map.Minerals.Gold, 7, 3));
            var gold = map.Geometry.Where(p => map.GetResourceType(p) == Map.Minerals.Gold && map.GetResourceAmount(p) > 0).ToArray();
            Assert.AreEqual(7, gold.Length);
            Assert.AreEqual(21, gold.Sum(p => map.GetResourceAmount(p)));
            int isle = map.IsleAt(gold[0]);
            Assert.IsTrue(gold.All(p => map.IsleAt(p) == isle));
            Assert.IsFalse(generator.HomeSites.Any(p => map.IsleAt(p) == isle));
        }
    }

    [TestMethod]
    public void AWorldOfIslandsSurvivesSaving()
    {
        var game = Create(Seed(2), 3, 3);
        for (int i = 0; i < 20000; i++) game.Update();
        Assert.IsTrue(game.Players.All(p => p.HasCastle));
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        string text = System.Text.Encoding.ASCII.GetString(save.ToArray());
        if (Environment.GetEnvironmentVariable("ISLE_SAVE") is { } file) File.WriteAllText(file, text, System.Text.Encoding.ASCII);
        var loaded = HeadlessGame.Load(new MemoryStream(save.ToArray()));
        Assert.AreEqual(game.Map.Geometry, loaded.Map.Geometry);
        CollectionAssert.AreEqual(game.HomeSites, loaded.HomeSites);
        CollectionAssert.AreEqual(game.Map.Isles.Select(i => i.Tiles.Length).ToArray(), loaded.Map.Isles.Select(i => i.Tiles.Length).ToArray());
        for (int i = 0; i < 3000; i++) loaded.Update();
        loaded.Close();
        game.Close();
        foreach (string broken in new[] { text.Replace("map.homes = ", "map.homes = 999999999,"), text.Replace("save_format = 13", "save_format = 12"),
            text.Replace("  map.island = 1\r\n", "").Replace("  map.island = 1\n", "") })
        {
            Assert.AreNotEqual(text, broken);
            using var reader = new StreamReader(new MemoryStream(System.Text.Encoding.ASCII.GetBytes(broken)));
            Assert.ThrowsExactly<InvalidDataException>(() => SaveFormat.Read(reader, true));
        }
    }

    [TestMethod]
    public void OtherWorldsKeepTheirShape()
    {
        Assert.IsFalse(new MapGeometry(4, true, true).Archipelago);
        Assert.AreNotEqual(new MapGeometry(4, true, true), new MapGeometry(4, true, true, true));
        Assert.IsTrue(new MapGeometry(4, true, false, true).Island);
        var island = new Map(new MapGeometry(4, true, true), null);
        Assert.AreEqual((96u, 144u), (island.Columns, island.Rows));
    }
}
