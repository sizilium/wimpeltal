using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

// Rule 72: new free and online worlds are as high as they are wide.
[TestClass, TestCategory("HeadlessSmoke")]
public class SquareMapTests
{
    const string Seed = "8667715887436237";
    static readonly string[] Seeds = [Seed, "2831713285431227", "1122334455667788", "4572575664615657"];
    static readonly (int X, int Y)[] Steps = [(1, 0), (1, 1), (0, 1), (-1, 0), (-1, -1), (0, -1)];

    static int Mod(int value, int count) => ((value % count) + count) % count;

    [TestMethod]
    [DataRow(3u, 48u, 80u)]
    [DataRow(4u, 64u, 112u)]
    [DataRow(5u, 96u, 160u)]
    [DataRow(6u, 144u, 224u)]
    [DataRow(7u, 192u, 320u)]
    public void EveryStepMatchesPlainColumnsAndRows(uint size, uint columns, uint rows)
    {
        var map = new Map(new MapGeometry(size, square: true), null);
        Assert.AreEqual((columns, rows), (map.Columns, map.Rows));
        Assert.AreEqual(1.0, columns * 32.0 / (rows * 20), .1);
        Assert.AreEqual(1.0, map.TileCount / (double)new MapGeometry(size).TileCount, .13);
        Assert.AreEqual(0u, columns % 16 + rows % 16);
        int c = (int)columns, r = (int)rows;
        var pattern = Enumerable.Range(0, 295).Select(i => map.PositionAddSpirally(0, (uint)i)).ToArray();
        for (uint p = 0; p < map.TileCount; p++)
        {
            int x = (int)map.PositionColumn(p), y = (int)map.PositionRow(p);
            Assert.AreEqual((int)p, y * c + x);
            Assert.AreEqual(p, map.Position((uint)x, (uint)y));
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (next != Mod(y + Steps[d].Y, r) * c + Mod(x + Steps[d].X, c) || map.Move(next, ((Direction)d).Reverse()) != p)
                    Assert.Fail($"{p} {(Direction)d}");
            }
            // Both forms of an offset, also for more than a whole round.
            uint spot = (uint)((p * 7919L + 13) % map.TileCount);
            int dx = (int)map.PositionColumn(spot), dy = (int)map.PositionRow(spot);
            uint sum = (uint)(Mod(y + dy, r) * c + Mod(x + dx, c));
            if (map.PositionAdd(p, spot) != sum || map.PositionAdd(p, dx - 3 * c, dy - 2 * r) != sum ||
                map.PositionAdd(p, dx + 2 * c, dy + 3 * r) != sum || map.WrappedPosition(x - c, y - r) != p)
                Assert.Fail($"{p} + {spot}");
            uint ring = pattern[p % 295];
            Assert.AreEqual(map.PositionAdd(p, ring), map.PositionAddSpirally(p, p % 295));
            // Both seams: never further than half way round, and the same back.
            int distanceX = map.DistanceX(p, spot), distanceY = map.DistanceY(p, spot);
            if (Math.Abs(distanceX) > c / 2 || Math.Abs(distanceY) > r / 2 || map.PositionAdd(p, distanceX, distanceY) != spot ||
                map.Distance(p, spot) != map.Distance(spot, p))
                Assert.Fail($"{p} to {spot}");
        }
        // On 48 columns the outermost ring, 24 steps to either side, meets itself once.
        Assert.AreEqual(size == 3 ? 294 : 295, pattern.Distinct().Count());
        // Code for classic maps may carry an invalid position into a lookup.
        Assert.IsTrue(map.Move(Global.INVALID_MAPPOS, Direction.Right) < map.TileCount);
        Assert.IsTrue(map.PositionAdd(Global.INVALID_MAPPOS, -9, 9) < map.TileCount);
    }

    [TestMethod]
    public void DistanceIsTheShortestWalk()
    {
        var map = new Map(new MapGeometry(3, square: true), null);
        foreach (uint start in new[] { 0u, map.TileCount - 1, map.Position(47, 3), map.Position(20, 79) })
        {
            var steps = new int[map.TileCount];
            Array.Fill(steps, -1);
            steps[start] = 0;
            var open = new Queue<uint>([start]);
            while (open.TryDequeue(out uint p))
                for (int d = 0; d < 6; d++)
                {
                    uint next = map.Move(p, (Direction)d);
                    if (steps[next] >= 0) continue;
                    steps[next] = steps[p] + 1;
                    open.Enqueue(next);
                }
            for (uint p = 0; p < map.TileCount; p++) Assert.AreEqual(steps[p], map.Distance(start, p), $"{start} to {p}");
        }
    }

    [TestMethod]
    public void TheMapSweepReachesEveryTile()
    {
        for (uint size = 3; size <= 7; size++)
        {
            var map = new Map(new MapGeometry(size, square: true), null);
            var seen = new HashSet<uint>();
            uint p = 0;
            for (uint i = 0; i < map.TileCount; i++)
            {
                seen.Add(p);
                p = map.PositionColumn(p) + 23 < map.Columns ? map.MoveRightN(p, 23) : map.MoveDown(map.MoveRightN(p, 23));
            }
            Assert.AreEqual((int)map.TileCount, seen.Count);
            var random = new Random(Seed);
            var rolls = Enumerable.Range(0, 20000).Select(_ => map.GetRandomCoordinate(random)).ToArray();
            Assert.IsTrue(rolls.All(t => t < map.TileCount));
            Assert.IsTrue(rolls.Max(map.PositionColumn) >= map.Columns - 2 && rolls.Max(map.PositionRow) >= map.Rows - 2);
        }
    }

    [TestMethod]
    public void ThePictureJoinsAtBothSeams()
    {
        for (uint size = 3; size <= 7; size++)
            foreach (bool square in new[] { false, true })
            {
                var map = new Map(new MapGeometry(size, square), null);
                var space = new CoordinateSpace(map, null);
                int width = (int)map.Columns * 32, height = (int)map.Rows * 20, skew = (int)map.Rows * 16;
                for (uint p = 0; p < map.TileCount; p += 7)
                {
                    var here = space.TileSpaceToMapSpace(p);
                    Assert.AreEqual(p, space.MapSpaceToTileSpace(here));
                    for (int d = 0; d < 6; d++)
                    {
                        // The neighbour stands one step away on some copy of the map.
                        var there = space.TileSpaceToMapSpace(map.Move(p, (Direction)d));
                        int x = there.X - here.X - (Steps[d].X * 32 - Steps[d].Y * 16), y = there.Y - here.Y - Steps[d].Y * 20;
                        Assert.AreEqual(0, y % height);
                        Assert.AreEqual(0, (x + y / height * skew) % width, $"{size} {square} {p} {(Direction)d}");
                    }
                }
                // A click beside a tile on a seam finds the same neighbour as in the
                // middle of the map, on the map itself and on all copies around it.
                uint middle = map.Position(map.Columns / 2, map.Rows / 2);
                var centre = space.TileSpaceToMapSpace(middle);
                foreach (uint p in new[] { 0u, map.Columns - 1, map.TileCount - 1, map.TileCount - map.Columns, map.Position(3, map.Rows - 1) })
                {
                    var here = space.TileSpaceToMapSpace(p);
                    foreach (var (x, y) in new[] { (0, 0), (5, 3), (-5, 3), (14, -7), (-14, -9), (40, 50), (-70, -50) })
                    {
                        uint near = space.ViewSpaceToTileSpace(centre.X + x, centre.Y + y);
                        uint expected = map.PositionAdd(p, -map.DistanceX(near, middle), -map.DistanceY(near, middle));
                        foreach (var (column, row) in new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) })
                            Assert.AreEqual(expected, space.ViewSpaceToTileSpace(here.X + x + column * width - row * skew, here.Y + y + row * height),
                                $"{size} {square} {p} {x},{y} copy {column},{row}");
                    }
                }
            }
    }

    [TestMethod]
    public void AWideScreenShowsEveryCopyOfANarrowWorld()
    {
        for (uint size = 3; size <= 7; size++)
        {
            var map = new Map(new MapGeometry(size, square: true), null);
            var space = new CoordinateSpace(map, null);
            var screen = new Size(Global.MAX_VIRTUAL_SCREEN_WIDTH, Global.MAX_VIRTUAL_SCREEN_HEIGHT);
            var copies = space.GetMapRepeatOffsets(screen).Append(new Position(0, 0)).ToArray();
            for (int y = 0; y < screen.Height; y += 30)
                for (int x = 0; x < screen.Width; x += 30)
                {
                    var tile = space.TileSpaceToViewSpace(space.ViewSpaceToTileSpace(x, y));
                    Assert.IsTrue(copies.Any(c => Math.Abs(tile.X + c.X - x) <= 48 && Math.Abs(tile.Y + c.Y - y) <= 40), $"{size} {x},{y}");
                }
        }
    }

    [TestMethod]
    public void WorldsHaveLandWaterAndResourcesInEverySize()
    {
        for (uint size = 3; size <= 7; size++)
            foreach (string seed in Seeds)
                foreach (var rivers in new[] { RiverAmount.Few, RiverAmount.Many })
                {
                    var map = new Map(new MapGeometry(size, square: true), null);
                    var generator = new ClassicMissionMapGenerator(map, new Random(seed));
                    generator.Init(LandscapeParameters.Classic with { Rivers = rivers, LongRivers = true, MoreRivers = true,
                        TerrainV41 = true, LongValleys = true, RichStone = true });
                    generator.Generate();
                    map.InitTiles(generator);
                    string name = $"{size} {seed} {rivers}";
                    double land = map.Geometry.Count(p => !map.IsInWater(p)) / (double)map.TileCount;
                    Assert.IsTrue(land is > .6 and < .999, $"{name}: {land:P0} land");
                    if (rivers == RiverAmount.Many) Assert.IsTrue(generator.RiverChannel.Length >= 20, name);
                    Assert.IsTrue(generator.RiverChannel.All(map.IsInWater), name);
                    foreach (var mineral in new[] { Map.Minerals.Coal, Map.Minerals.Iron, Map.Minerals.Gold, Map.Minerals.Stone })
                        Assert.IsTrue(map.Geometry.Any(p => map.GetResourceType(p) == mineral && map.GetResourceAmount(p) > 0), name + mineral);
                    // No cliff at a seam: a step never rises by more than inside the map.
                    foreach (uint p in map.Geometry)
                        for (int d = 0; d < 3; d++)
                            Assert.IsTrue(Math.Abs((int)map.GetHeight(p) - (int)map.GetHeight(map.Move(p, (Direction)d))) <= 4, $"{name} {p}");
                }
    }

    [TestMethod]
    public void RiversMoveTreesAsideAndTakeNoRock()
    {
        static bool Tree(Map.Object o) => o is >= Map.Object.Tree0 and <= Map.Object.Pine7;
        // Without the additional rocks, which are scattered after the river.
        static Map World(uint size, string seed, RiverAmount rivers)
        {
            var map = new Map(new MapGeometry(size, square: true), null);
            var generator = new ClassicMissionMapGenerator(map, new Random(seed));
            generator.Init(LandscapeParameters.Classic with { Rivers = rivers, LongRivers = true, MoreRivers = true,
                TerrainV41 = true, LongValleys = true });
            generator.Generate();
            map.InitTiles(generator);
            return map;
        }
        for (uint size = 3; size <= 7; size++)
            foreach (string seed in Seeds)
            {
                var dry = World(size, seed, RiverAmount.None);
                foreach (var rivers in new[] { RiverAmount.Few, RiverAmount.Many })
                {
                    var map = World(size, seed, rivers);
                    Assert.AreEqual(dry.Geometry.Count(p => Tree(dry.GetObject(p))), map.Geometry.Count(p => Tree(map.GetObject(p))), $"{size} {seed}");
                    foreach (uint p in map.Geometry)
                        if (Map.IsRock(dry.GetObject(p))) Assert.AreEqual(dry.GetObject(p), map.GetObject(p), $"{size} {seed} {rivers} {p}");
                }
            }
    }

    [TestMethod]
    public void LessonsKeepTheClassicShape()
    {
        Assert.IsFalse(OnlineMatch.Create(0, Seed, null, null, ruleset: 71).Game.Map.Geometry.Square);
        Assert.IsTrue(OnlineMatch.Create(0, Seed, null, null, ruleset: 72).Game.Map.Geometry.Square);
        Assert.IsTrue(HeadlessGame.Create(Seed).Map.Geometry.Square);
        Assert.IsTrue(GameInfo.GetMission(0).Instantiate(null, null).Map.Geometry.Square);
        Assert.IsTrue(GameInfo.GetMission(30).Instantiate(null, null).Map.Geometry.Square);
        Assert.IsFalse(GameInfo.GetMission(GameInfo.TribockLevel).Instantiate(null, null).Map.Geometry.Square);
        Assert.IsFalse(GameInfo.GetTutorial(0).Instantiate(null, null).Map.Geometry.Square);
        Assert.AreNotEqual(new MapGeometry(4), new MapGeometry(4, square: true));
        // No square shape exists beyond the sizes that can be chosen.
        Assert.IsFalse(new MapGeometry(10, square: true).Square);
    }

    [TestMethod]
    public void EverySeatFindsACastleSiteFarFromTheOthers()
    {
        foreach (string seed in Seeds)
        {
            for (int size = 3; size <= 7; size++)
            {
                var match = OnlineMatch.Create(0, seed, null, null, humans: 4, mapSize: size, ruleset: 72);
                Spread(match.Game, match.Sites, 20 + 4 * (size - 3), $"{seed} {size}");
                match.Game.Close();
            }
            foreach (int humans in new[] { 2, 3, 4 })
                for (int size = humans == 3 ? 5 : humans + 3; size <= 7; size++)
                {
                    var match = OnlineMatch.Create(0, seed, null, null, humans: humans, ai: humans, mapSize: size, ruleset: 72, coop: true);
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
    public void ASquareWorldSurvivesSavingAndContinuesAlike()
    {
        var game = HeadlessGame.Create(Seed, 4, 3);
        for (int i = 0; i < 20000; i++) game.Update();
        var loaded = Reload(game, out string text);
        StringAssert.Contains(text, "map.square = 1");
        Assert.AreEqual(game.Map.Geometry, loaded.Map.Geometry);
        foreach (uint p in game.Map.Geometry)
        {
            Assert.AreEqual(game.Map.GetHeight(p), loaded.Map.GetHeight(p));
            Assert.AreEqual(game.Map.GetObject(p), loaded.Map.GetObject(p));
            Assert.AreEqual(game.Map.Paths(p), loaded.Map.Paths(p));
            Assert.AreEqual(game.Map.HasOwner(p), loaded.Map.HasOwner(p));
        }
        for (int i = 0; i < 3000; i++) loaded.Update();
        Reload(loaded, out _).Close();
        loaded.Close();
        game.Close();

        // A program that does not know the shape stops at the version. The
        // mark never occurs on a classic map or in an older format.
        StringAssert.Contains(text, "save_format = 13");
        foreach (string broken in new[] { text.Replace("save_format = 13", "save_format = 11"),
            text.Replace("map.square = 1", "map.square = 0"), text.Replace("  map.square = 1\r\n", "").Replace("  map.square = 1\n", "") })
        {
            Assert.AreNotEqual(text, broken);
            using var stream = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(broken));
            using var reader = new StreamReader(stream);
            Assert.ThrowsExactly<InvalidDataException>(() => SaveFormat.Read(reader, true));
        }
        var mission = LegacyCampaign.GetMission(3).Instantiate(null, null);
        Reload(mission, out string classic).Close();
        mission.Close();
        Assert.IsFalse(classic.Contains("map.square"));

        static Game Reload(Game game, out string text)
        {
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            text = System.Text.Encoding.ASCII.GetString(save.ToArray());
            return HeadlessGame.Load(new MemoryStream(save.ToArray()));
        }
    }

    [TestMethod]
    public void ASnapshotOfASquareWorldContinuesAlike()
    {
        OnlineMatch Create(int seat, int rule = 72) => OnlineMatch.Create(seat, Seed, null, null, ai: 2, mapSize: 5, ruleset: rule);
        var host = Create(0);
        foreach (int seat in new[] { 0, 1 }) Assert.IsTrue(host.Apply(seat, [1, host.Sites[seat]]));
        host.Advance(15000);
        var world = MatchSnapshot.Write(host);
        var guest = Create(1);
        Assert.IsTrue(MatchSnapshot.Restore(guest, world));
        host.Advance(5000);
        guest.Advance(5000);
        Assert.AreEqual(host.Checksum(), guest.Checksum());
        var old = Create(1, 71);
        Assert.IsFalse(MatchSnapshot.Restore(old, world));
        foreach (var match in new[] { host, guest, old }) match.Game.Close();
    }

    [TestMethod]
    [DataRow(3u, 3, 90)]
    [DataRow(5u, 5, 60)]
    [DataRow(6u, 4, 45)]
    public void RivalsSettleAndGrowOnSquareWorlds(uint size, int players, int minutes)
    {
        foreach (string seed in Seeds.Take(2))
        {
            var game = HeadlessGame.Create(seed, size, players);
            while (game.GameTime < minutes * 60 && game.WinningPlayer < 0) game.Update();
            string state = $"{size} {seed}: land {string.Join('/', game.Players.Select(p => p.LandArea))}, winner {game.WinningPlayer}";
            Console.WriteLine(state);
            Assert.IsTrue(game.WinningPlayer >= 0 || game.Players.Count(p => p.HasCastle) >= 2, state);
            Assert.IsTrue(game.Players.Max(p => p.LandArea) > 300, state);
            game.Close();
        }
    }
}
