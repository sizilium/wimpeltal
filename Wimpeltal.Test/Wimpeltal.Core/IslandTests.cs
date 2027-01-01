using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

// Rule 72: a free or online world may be an island that ends in the sea.
[TestClass, TestCategory("HeadlessSmoke")]
public class IslandTests
{
    const string Seed = "8667715887436237";
    static readonly string[] Seeds = [Seed, "2831713285431227", "1122334455667788", "4572575664615657", "3141526535874112"];

    static (Map Map, ClassicMissionMapGenerator Generator) World(uint size, string seed, RiverAmount rivers = RiverAmount.Few, bool island = true)
    {
        var map = new Map(new MapGeometry(size, square: true, island), null);
        var generator = new ClassicMissionMapGenerator(map, new Random(seed));
        generator.Init(LandscapeParameters.Classic with { Rivers = rivers, LongRivers = true, MoreRivers = true,
            TerrainV41 = true, LongValleys = true, RichStone = true });
        generator.Generate();
        map.InitTiles(generator);
        return (map, generator);
    }

    static Game Create(string seed, uint size, int players, bool island = true)
    {
        PlayerFace[] faces = [PlayerFace.LadyAmalie, PlayerFace.KumpyOnefinger, PlayerFace.Balduin, PlayerFace.Frollin];
        var roster = faces.Take(players).Select((face, i) => new PlayerInfo(face, PlayerInfo.PlayerColors[i], 40, 40)).ToArray();
        var random = new Random(seed);
        return new GameInfo(random, size, roster) { Island = island }.Instantiate(null, null, random);
    }

    static Game Reload(Game game, out string text)
    {
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        text = System.Text.Encoding.ASCII.GetString(save.ToArray());
        return HeadlessGame.Load(new MemoryStream(save.ToArray()));
    }

    [TestMethod]
    public void EveryIslandEndsInTheSea()
    {
        var near = new List<string>();
        for (uint size = 3; size <= 7; size++)
            foreach (string seed in Seeds)
                foreach (var rivers in new[] { RiverAmount.None, RiverAmount.Few, RiverAmount.Many })
                {
                    var (map, generator) = World(size, seed, rivers);
                    string name = $"{size} {seed} {rivers}";
                    if (Environment.GetEnvironmentVariable("ISLAND_PICTURES") is { } folder) Draw(map, Path.Combine(folder, $"{size}-{seed[..4]}-{rivers}.ppm"));
                    Assert.AreEqual(1.0, map.Columns * 32.0 / (map.Rows * 20), .1);
                    foreach (uint p in map.Geometry)
                    {
                        int column = map.Geometry.ScreenColumn(p), row = (int)map.PositionRow(p);
                        int border = Math.Min(Math.Min(column, (int)map.Columns - 1 - column) * 32,
                            Math.Min(row, (int)map.Rows - 1 - row) * 20);
                        // Sea on all sides, a whole house wide, flat and without any object.
                        if (border <= 5 * 32 && column is >= 6 && column < map.Columns - 6 || border <= 4 * 32)
                        {
                            Assert.IsTrue(map.IsInWater(p) && map.IsSea(p), $"{name} {column},{row}");
                            Assert.AreEqual(0u, map.GetHeight(p), name);
                        }
                        if (map.IsSea(p)) Assert.AreEqual(Map.Object.None, map.GetObject(p), $"{name} {p}");
                        for (int d = 0; d < 3; d++)
                            Assert.IsTrue(Math.Abs((int)map.GetHeight(p) - (int)map.GetHeight(map.Move(p, (Direction)d))) <= 4, $"{name} {p}");
                    }
                    int puddles = LakesAtTheSea(map, generator.RiverChannel);
                    if (puddles > 0) near.Add($"{name}: {puddles}");
                    // One piece of land. Nothing stands where nobody can walk.
                    var dry = map.Geometry.Where(p => !map.IsInWater(p)).ToHashSet();
                    var reached = new HashSet<uint> { dry.First() };
                    var open = new Queue<uint>(reached);
                    while (open.TryDequeue(out uint p))
                        for (int d = 0; d < 6; d++)
                        {
                            uint next = map.Move(p, (Direction)d);
                            if (dry.Contains(next) && !map.RoadSegmentInWater(p, (Direction)d) && reached.Add(next)) open.Enqueue(next);
                        }
                    Assert.IsTrue(dry.Count - reached.Count < 12 || rivers != RiverAmount.None, $"{name}: {dry.Count - reached.Count} apart");
                    // As much land as on an endless map of the same size.
                    var endless = World(size, seed, rivers, island: false).Map;
                    int before = endless.Geometry.Count(p => !endless.IsInWater(p));
                    Console.WriteLine($"{name}: land {dry.Count} ({100 * dry.Count / map.TileCount} %), endless {before}, sea {map.Geometry.Count(map.IsSea)}, apart {dry.Count - reached.Count}, river {generator.RiverChannel.Length}");
                    Assert.IsTrue(dry.Count > .7 * before && dry.Count < 1.3 * before, name);
                    foreach (var mineral in new[] { Map.Minerals.Coal, Map.Minerals.Iron, Map.Minerals.Gold, Map.Minerals.Stone })
                        Assert.IsTrue(map.Geometry.Any(p => map.GetResourceType(p) == mineral && map.GetResourceAmount(p) > 0), name + mineral);
                }
        Assert.AreEqual("", string.Join("\n", near));
    }

    // Lakes within four steps of the sea. A river may run along the shore.
    internal static int LakesAtTheSea(Map map, IEnumerable<uint> channel)
    {
        int count = (int)map.TileCount, found = 0;
        var steps = new int[count];
        var open = new Queue<uint>();
        foreach (uint p in map.Geometry)
            if (map.IsSea(p)) { steps[p] = 1; open.Enqueue(p); }
        while (open.TryDequeue(out uint p))
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (steps[next] == 0) { steps[next] = steps[p] + 1; open.Enqueue(next); }
            }
        var river = channel.ToHashSet();
        var seen = new bool[2 * count];
        for (uint t = 0; t < seen.Length; t++)
        {
            var lake = new List<uint>();
            Visit(t);
            bool joined = false;
            int nearest = int.MaxValue;
            for (int i = 0; i < lake.Count; i++)
            {
                uint tri = lake[i], p = tri / 2;
                joined |= steps[p] == 1 || river.Contains(p);
                nearest = Math.Min(nearest, steps[p]);
                Visit(tri ^ 1);
                Visit(tri % 2 == 0 ? 2 * map.MoveLeft(p) + 1 : 2 * map.MoveRight(p));
                Visit(tri % 2 == 0 ? 2 * map.MoveDown(p) + 1 : 2 * map.MoveUp(p));
            }
            if (!joined && nearest <= 5) found++;

            void Visit(uint tri)
            {
                if (seen[tri] || (tri % 2 == 0 ? map.TypeUp(tri / 2) : map.TypeDown(tri / 2)) > Map.Terrain.Water3) return;
                seen[tri] = true;
                lake.Add(tri);
            }
        }
        return found;
    }

    static void Draw(Map map, string file)
    {
        using var stream = File.Create(file);
        stream.Write(System.Text.Encoding.ASCII.GetBytes($"P6 {map.Columns * 2} {map.Rows} 255\n"));
        for (int y = 0; y < map.Rows; y++)
            for (int x = 0; x < map.Columns * 2; x++)
            {
                uint p = map.WrappedPosition(x / 2 + y / 2, y);
                int h = (int)map.GetHeight(p) * 5;
                (int r, int g, int b) = map.IsSea(p) ? (20, 90, 160) : map.IsInWater(p) ? (90, 190, 240) : map.TypeUp(p) switch
                {
                    >= Map.Terrain.Snow0 => (240, 240, 245),
                    >= Map.Terrain.Tundra0 => (110 + h, 90 + h, 70 + h),
                    >= Map.Terrain.Desert0 => (225, 200, 110),
                    _ => (60 + h, 120 + h, 40 + h)
                };
                var obj = map.GetObject(p);
                if (obj is >= Map.Object.Tree0 and <= Map.Object.Pine7) (r, g, b) = (20, 70, 20);
                else if (Map.IsRock(obj)) (r, g, b) = (190, 190, 190);
                stream.Write([(byte)Math.Min(r, 255), (byte)Math.Min(g, 255), (byte)Math.Min(b, 255)]);
            }
    }

    [TestMethod]
    public void DistancesNeverTakeTheWayOverTheSeam()
    {
        for (uint size = 3; size <= 7; size++)
        {
            var map = new Map(new MapGeometry(size, true, island: true), null);
            var space = new CoordinateSpace(map, null);
            var random = new Random(Seed);
            for (int i = 0; i < 20000; i++)
            {
                uint a = map.GetRandomCoordinate(random), b = map.GetRandomCoordinate(random);
                int x = map.DistanceX(a, b), y = map.DistanceY(a, b);
                var from = space.TileSpaceToMapSpace(a);
                var to = space.TileSpaceToMapSpace(b);
                if (map.PositionAdd(a, x, y) != b || map.Distance(a, b) != map.Distance(b, a) ||
                    map.DistanceX(b, a) != -x || map.DistanceY(b, a) != -y) Assert.Fail($"{size} {a} {b}");
                // The same as on the picture that the player sees. Odd rows of
                // the first column begin half a tile left of it.
                if (map.Geometry.ScreenColumn(a) > 0 && map.Geometry.ScreenColumn(b) > 0)
                    Assert.AreEqual((to.X - from.X, to.Y - from.Y), (32 * x - 16 * y, 20 * y));
            }
            // Whatever a search of up to 32 steps finds over the seam is rejected.
            foreach (uint p in map.Geometry)
                for (int reach = 1; reach < 32; reach += 5)
                    foreach (var (dx, dy) in new[] { (reach, 0), (-reach, 0), (0, reach), (0, -reach), (reach, reach), (-reach, -reach) })
                    {
                        uint q = map.PositionAdd(p, dx, dy);
                        bool crossed = map.DistanceX(p, q) != dx || map.DistanceY(p, q) != dy;
                        if (crossed != map.AcrossTheSea(p, q)) Assert.Fail($"{size} {p} {dx},{dy}");
                    }
        }
    }

    [TestMethod]
    public void NoRoadOrRealmCrossesTheEdge()
    {
        var game = Create(Seed, 3, 2);
        var map = game.Map;
        var player = game.GetPlayer(0);
        // The castle as close to the western shore as possible.
        uint site = map.Geometry.Where(p => game.CanBuildCastle(p, player)).MinBy(p => map.Geometry.ScreenColumn(p));
        Assert.IsTrue(game.BuildCastle(site, player));
        int owned = 0;
        foreach (uint p in map.Geometry)
        {
            if (!map.HasOwner(p)) continue;
            owned++;
            Assert.IsTrue(map.Distance(site, p) <= 16, "land beyond the edge");
        }
        Assert.AreEqual((uint)owned, player.LandArea);
        // Even a realm on both shores gets no crossing for its boats.
        foreach (uint p in map.Geometry) map.SetOwner(p, 0);
        var seen = new HashSet<uint> { map.Geometry.First(p => map.IsSea(p) && !map.IsEdge(p)) };
        var open = new Queue<uint>(seen);
        while (open.TryDequeue(out uint p))
            for (var d = Direction.Right; d <= Direction.Up; d++)
            {
                uint next = map.Move(p, d);
                if (!map.IsRoadSegmentValid(p, d)) continue;
                Assert.AreEqual(1, map.Distance(p, next));
                if (seen.Add(next)) open.Enqueue(next);
            }
        Assert.IsTrue(seen.Count > 500);
        Assert.IsFalse(seen.Any(map.IsEdge));
        game.Close();
    }

    [TestMethod]
    public void EverySeatFindsACastleSiteFarFromTheOthers()
    {
        foreach (string seed in Seeds)
        {
            for (int size = 3; size <= 7; size++)
            {
                var match = OnlineMatch.Create(0, seed, null, null, humans: 4, mapSize: size, ruleset: 72, island: true);
                Assert.IsTrue(match.Game.Map.Island);
                Spread(match.Game, match.Sites, 16 + 4 * (size - 3), $"{seed} {size}");
                match.Game.Close();
            }
            foreach (int humans in new[] { 2, 3, 4 })
                for (int size = humans == 3 ? 5 : humans + 3; size <= 7; size++)
                {
                    var match = OnlineMatch.Create(0, seed, null, null, humans: humans, ai: humans, mapSize: size, ruleset: 72, coop: true, island: true);
                    var sites = Enumerable.Range(0, 2 * humans).Select(i => i < humans ? match.Sites[i] : match.PreferredSite((uint)i)).ToArray();
                    string name = $"coop {seed} {size} {humans}";

                    Spread(match.Game, sites, 12, name);
                    for (int a = 0; a < humans; a++)
                        for (int b = humans; b < 2 * humans; b++)
                            Assert.IsTrue(match.Game.Map.Distance(sites[a], sites[b]) >= 30, $"{name}: {match.Game.Map.Distance(sites[a], sites[b])}");
                    match.Game.Close();
                }
        }

        static void Spread(Game game, uint[] sites, int apart, string name)
        {
            for (int a = 0; a < sites.Length; a++)
            {
                Assert.IsTrue(game.CanBuildCastle(sites[a], game.GetPlayer((uint)a)), name);
                for (int b = 0; b < a; b++)
                    Assert.IsTrue(game.Map.Distance(sites[a], sites[b]) >= apart, $"{name}: {game.Map.Distance(sites[a], sites[b])}");
            }
        }
    }

    [TestMethod]
    public void TheCameraStaysOnThePicture()
    {
        var game = Create(Seed, 4, 3);
        var map = game.Map;
        int columns = (int)map.Columns, rows = (int)map.Rows;
        double width = 32 * columns, height = 20 * rows;
        foreach (uint p in map.Geometry)
        {
            // Scroll positions count whole columns and staggered rows. All of them lead to one picture.
            double x = 32 * (int)map.PositionColumn(p) - 16 * (int)map.PositionRow(p), y = 20 * (int)map.PositionRow(p);
            var here = Wimpeltal.Render.RenderMap.PictureCentre(x, y, columns, rows);
            Assert.AreEqual(map.Geometry.ScreenColumn(p) * 32 - map.PositionRow(p) % 2 * 16, here.X < 0 ? here.X : here.X > width - 20 && map.Geometry.ScreenColumn(p) == 0 ? here.X - width : here.X, .001);
            Assert.AreEqual(here, Wimpeltal.Render.RenderMap.PictureCentre(x - 16 * rows, y + height, columns, rows));
            Assert.AreEqual(here, Wimpeltal.Render.RenderMap.PictureCentre(x + 16 * rows + 3 * width, y - height, columns, rows));
        }
        Assert.AreEqual(400, Wimpeltal.Render.RenderMap.KeepInside(-50, width, 800));
        Assert.AreEqual(width - 400, Wimpeltal.Render.RenderMap.KeepInside(width + 50, width, 800));
        Assert.AreEqual(700, Wimpeltal.Render.RenderMap.KeepInside(700, width, 800));
        Assert.AreEqual(width / 2, Wimpeltal.Render.RenderMap.KeepInside(700, width, width + 1));
        game.Close();
    }

    [TestMethod]
    public void OnlyTheChoiceMakesAnIsland()
    {
        Assert.IsFalse(OnlineMatch.Create(0, Seed, null, null, ruleset: 72).Game.Map.Island);
        Assert.IsTrue(OnlineMatch.Create(0, Seed, null, null, ruleset: 72, island: true).Game.Map.Island);
        // Older rooms do not know the choice.
        var old = OnlineMatch.Create(0, Seed, null, null, ruleset: 71, island: true);
        Assert.IsFalse(old.Game.Map.Island || old.Game.Map.Geometry.Square);
        Assert.IsFalse(HeadlessGame.Create(Seed).Map.Island);
        Assert.IsTrue(GameInfo.GetMission(0).Instantiate(null, null).Map.Island);
        Assert.IsFalse(GameInfo.GetMission(1).Instantiate(null, null).Map.Island);
        Assert.IsFalse(GameInfo.GetTutorial(0).Instantiate(null, null).Map.Island);
        Assert.IsFalse(new MapGeometry(4, square: false, island: true).Island);
        Assert.AreNotEqual(new MapGeometry(4, true), new MapGeometry(4, true, true));
        Assert.IsTrue(new GameInfo(new Random(Seed), 4, [new PlayerInfo(PlayerFace.You, PlayerInfo.PlayerColors[0], 40, 40)]) { Island = true }.CopyCustomSetup().Island);
    }

    [TestMethod]
    public void AnIslandSurvivesSavingAndContinuesAlike()
    {
        var game = Create(Seed, 4, 3);
        for (int i = 0; i < 20000; i++) game.Update();
        var loaded = Reload(game, out string text);
        StringAssert.Contains(text, "map.island = 1");
        if (Environment.GetEnvironmentVariable("ISLAND_SAVE") is { } file) File.WriteAllText(file, text, System.Text.Encoding.ASCII);
        Assert.AreEqual(game.Map.Geometry, loaded.Map.Geometry);
        foreach (uint p in game.Map.Geometry)
            if (game.Map.GetHeight(p) != loaded.Map.GetHeight(p) || game.Map.GetObject(p) != loaded.Map.GetObject(p) ||
                game.Map.HasOwner(p) != loaded.Map.HasOwner(p) || game.Map.IsSea(p) != loaded.Map.IsSea(p)) Assert.Fail($"{p}");
        for (int i = 0; i < 3000; i++) loaded.Update();
        loaded.Close();
        game.Close();
        foreach (string broken in new[] { text.Replace("map.island = 1", "map.island = 0"),
            text.Replace("  map.square = 1\r\n", "").Replace("  map.square = 1\n", ""), text.Replace("save_format = 12", "save_format = 11") })
        {
            Assert.AreNotEqual(text, broken);
            using var reader = new StreamReader(new MemoryStream(System.Text.Encoding.ASCII.GetBytes(broken)));
            Assert.ThrowsExactly<InvalidDataException>(() => SaveFormat.Read(reader, true));
        }
        var endless = Create(Seed, 4, 3, island: false);
        Reload(endless, out string plain).Close();
        Assert.IsFalse(plain.Contains("map.island"));
        endless.Close();
    }

    [TestMethod]
    public void ASnapshotOfAnIslandContinuesAlike()
    {
        OnlineMatch Create(int seat, bool island = true) => OnlineMatch.Create(seat, Seed, null, null, ai: 2, mapSize: 5, ruleset: 72, island: island);
        var host = Create(0);
        foreach (int seat in new[] { 0, 1 }) Assert.IsTrue(host.Apply(seat, [1, host.Sites[seat]]));
        host.Advance(15000);
        var world = MatchSnapshot.Write(host);
        var guest = Create(1);
        Assert.IsTrue(MatchSnapshot.Restore(guest, world));
        host.Advance(5000);
        guest.Advance(5000);
        Assert.AreEqual(host.Checksum(), guest.Checksum());
        var endless = Create(1, island: false);
        Assert.IsFalse(MatchSnapshot.Restore(endless, world));
        foreach (var match in new[] { host, guest, endless }) match.Game.Close();
    }

    [TestMethod]
    [DataRow(3u, 4, 90)]
    [DataRow(5u, 4, 60)]
    public void RivalsSettleAndGrowOnAnIsland(uint size, int players, int minutes)
    {
        foreach (string seed in Seeds.Take(2))
        {
            var game = Create(seed, size, players);
            while (game.GameTime < minutes * 60 && game.WinningPlayer < 0) game.Update();
            string state = $"{size} {seed}: land {string.Join('/', game.Players.Select(p => p.LandArea))}, winner {game.WinningPlayer}";
            Console.WriteLine(state);
            Assert.IsTrue(game.WinningPlayer >= 0 || game.Players.Count(p => p.HasCastle) >= 2, state);
            Assert.IsTrue(game.Players.Max(p => p.LandArea) > 300, state);
            // Nobody ever stood or owned anything at the edge.
            foreach (uint p in game.Map.Geometry)
                if (game.Map.IsEdge(p)) Assert.IsFalse(game.Map.HasSerf(p) || game.Map.Paths(p) != 0, state);
            game.Close();
        }
    }
}
