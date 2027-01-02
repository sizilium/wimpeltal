using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Rule 73: uneven ground on the worlds of islands and an even start for every realm.
[TestClass]
public class ReliefTests
{
    static string SourceFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(Path.GetDirectoryName(path));

    static ulong Print(Game game)
    {
        ulong hash = 14695981039346656037UL;
        var map = game.Map;
        foreach (uint p in map.Geometry)
        {
            Add(map.GetHeight(p)); Add((uint)map.TypeUp(p)); Add((uint)map.TypeDown(p)); Add((uint)map.GetObject(p));
            Add((uint)map.GetResourceType(p));
            Add(map.IsInWater(p) ? (uint)map.GetResourceFish(p) : (uint)map.GetResourceAmount(p));
        }
        foreach (uint p in game.HomeSites) Add(p);
        return hash;

        void Add(uint value)
        {
            for (int i = 0; i < 4; i++, value >>= 8) hash = unchecked((hash ^ (value & 255)) * 1099511628211UL);
        }
    }

    // The prints were taken before the relief was drawn. An online match is played
    // again from its first order, so its world must never change.
    [TestMethod]
    public void WorldsOfOlderRulesStayAsTheyWere()
    {
        var faults = new List<string>();
        foreach (string line in File.ReadAllLines(Path.Combine(SourceFolder(), "Fixtures", "maps-72.txt")))
        {
            string[] part = line.Split(' ');
            if (part[0] is "mission" or "tutorial")
            {
                uint number = uint.Parse(part[1]);
                var info = part[0] == "mission" ? GameInfo.GetMission(number) : GameInfo.GetTutorial(number);
                // Without its hills a mission has the world it had before rule 73.
                if (info.World != null) info.World = info.World with { Hilly = 0 };
                var game = info.Instantiate(null, null);
                if (Print(game).ToString("x16") != part[2]) faults.Add(line);
                game.Close();
                continue;
            }
            var match = OnlineMatch.Create(0, part[2], null, null, mapSize: int.Parse(part[1]), ruleset: int.Parse(part[0]),
                rivers: int.Parse(part[3]), humans: 2, ai: 2, island: part[4] == "1");
            if (Print(match.Game).ToString("x16") != part[5] || string.Join(',', match.Sites) != part[6]) faults.Add(line);
            match.Game.Close();
        }
        Assert.AreEqual("", string.Join("\n", faults));
    }

    // Hills move the meadows up and down and nothing else: what a goal needs stays where it was.
    [TestMethod]
    public void HillsOfAMissionOnlyMoveMeadows()
    {
        for (uint n = 0; n < 32; n++)
        {
            var info = GameInfo.GetMission(n);
            var hilly = info.Instantiate(null, null);
            info = GameInfo.GetMission(n);
            info.World = info.World with { Hilly = 0 };
            var plain = info.Instantiate(null, null);
            var (a, b) = (hilly.Map, plain.Map);
            int steep = 0, before = 0;
            foreach (uint p in a.Geometry)
            {
                string label = $"Mission {n + 1} at {p}";
                Assert.AreEqual((b.TypeUp(p), b.TypeDown(p), b.GetObject(p), b.GetResourceType(p)), (a.TypeUp(p), a.TypeDown(p), a.GetObject(p), a.GetResourceType(p)), label);
                Assert.AreEqual(b.IsInWater(p) ? b.GetResourceFish(p) : b.GetResourceAmount(p), a.IsInWater(p) ? a.GetResourceFish(p) : a.GetResourceAmount(p), label);
                bool meadow = b.TypeUp(p) == Map.Terrain.Grass1 && b.TypeDown(p) == Map.Terrain.Grass1;
                if (a.GetHeight(p) != b.GetHeight(p)) Assert.IsTrue(meadow, label);
                for (var d = Direction.Right; d <= Direction.Down; d++)
                {
                    int rise = Math.Abs((int)a.GetHeight(p) - (int)a.GetHeight(a.Move(p, d))), was = Math.Abs((int)b.GetHeight(p) - (int)b.GetHeight(b.Move(p, d)));
                    steep = Math.Max(steep, rise);
                    before = Math.Max(before, was);
                }
            }
            Assert.IsTrue(steep <= Math.Max(4, before), $"Mission {n + 1}: a step of {steep}");
            hilly.Close();
            plain.Close();
        }
    }

    // The campaign is played on the same worlds by everyone.
    [TestMethod]
    public void MissionsKeepTheirHills()
    {
        string now = string.Join("\n", Enumerable.Range(0, 32).Select(n =>
        {
            var game = GameInfo.GetMission((uint)n).Instantiate(null, null);
            string print = Print(game).ToString("x16");
            game.Close();
            return $"mission {n} {print}";
        }));
        string file = Path.Combine(SourceFolder(), "Fixtures", "missions-73.txt");
        Assert.AreEqual(string.Join("\n", File.ReadAllLines(file)), now);
    }

    static string Seed(int n)
    {
        var random = new System.Random(9300 + n);
        return string.Concat(Enumerable.Range(0, 16).Select(_ => (char)('1' + random.Next(8))));
    }

    static OnlineMatch Create(int n, int size, bool island = true, bool archipelago = true) =>
        OnlineMatch.Create(0, Seed(n), null, null, humans: 2 + n % 3, mapSize: size, ruleset: 73, rivers: n % 3, island: island, archipelago: archipelago);

    // About as many large plots as in the classic landscape (14 % of the land), in
    // groups instead of one wide plain, and hills on the small islands too.
    [TestMethod]
    [DataRow(3), DataRow(4), DataRow(5), DataRow(7)]
    public void LargeHousesFindRoomInGroups(int size)
    {
        double land = 0, large = 0;
        int widest = 0;
        for (int n = 0; n < 8; n++)
        {
            var game = Create(n, size).Game;
            var map = game.Map;
            var plots = new HashSet<uint>();
            foreach (var isle in map.Isles)
            {
                land += isle.Tiles.Length;
                plots.UnionWith(isle.Tiles.Where(p => game.CanBuildCastle(p, game.GetPlayer(0))));
                int steep = isle.Tiles.Count(p => Math.Abs((int)map.GetHeight(p) - (int)map.GetHeight(map.MoveRight(p))) >= 2);
                Assert.IsTrue(steep > .2 * isle.Tiles.Length, $"{n}: an island of {isle.Tiles.Length} fields is flat");
            }
            large += plots.Count;
            while (plots.Count > 0)
            {
                var open = new Queue<uint>([plots.First()]);
                plots.Remove(open.Peek());
                int piece = 0;
                while (open.TryDequeue(out uint p))
                {
                    piece++;
                    for (int d = 0; d < 6; d++)
                        if (plots.Remove(map.Move(p, (Direction)d))) open.Enqueue(map.Move(p, (Direction)d));
                }
                widest = Math.Max(widest, piece);
            }
            game.Close();
        }
        Assert.IsTrue(large / land is > .10 and < .18, $"{100 * large / land:0.0} % large plots");
        Assert.IsTrue(widest < 480, $"{widest} plots in one piece");
    }

    // Nobody begins with two or three places for a large house.
    [TestMethod]
    [DataRow(false, false), DataRow(true, false), DataRow(true, true)]
    public void EveryRealmBeginsWithRoom(bool island, bool archipelago)
    {
        for (int size = 3; size <= 7; size++)
            for (int n = 0; n < 8; n++)
            {
                var match = Create(n, size, island, archipelago);
                foreach (uint site in match.Sites)
                {
                    int room = StartSite.Room(match.Game, site, match.Game.GetPlayer(0));
                    Assert.IsTrue(room >= 8, $"{size} {Seed(n)}: {room} plots around {site}");
                }
                match.Game.Close();
            }
    }

    // The coast that ships need, see Quay.cs, Founding.cs and Landing.cs.
    [TestMethod]
    [DataRow(3), DataRow(5), DataRow(7)]
    public void CoastsHaveRoomForHarboursAndLandings(int size)
    {
        for (int n = 0; n < 6; n++)
        {
            var game = Create(n, size).Game;
            var map = game.Map;
            var homes = game.HomeSites.Select(map.IsleAt).ToHashSet();
            for (int k = 0; k < map.Isles.Count; k++)
            {
                var tiles = map.Isles[k].Tiles;
                string name = $"{size} {Seed(n)} isle {k}";
                if (homes.Contains(k))
                {
                    var harbours = tiles.Where(p => Free(p) && game.CanBuildSeaHouse(p, Building.Type.Harbour, null)).ToArray();
                    Assert.IsTrue(harbours.Length >= 6, $"{name}: {harbours.Length} harbours");
                    Assert.IsTrue(harbours.Any(a => harbours.Any(b => map.Distance(a, b) >= 14)), $"{name}: one stretch of coast only");
                    int yards = tiles.Count(p => Free(p) && game.CanBuildSeaHouse(p, Building.Type.Shipyard, null));
                    Assert.IsTrue(yards >= 3, $"{name}: {yards} yards");
                }
                else
                {
                    var places = tiles.Where(p => game.PlanFounding(p, game.GetPlayer(0)) != null).ToArray();
                    Assert.IsTrue(places.Any(a => places.Any(b => map.Distance(a, b) >= 5)), $"{name}: {places.Length} places for a colony");
                }
                // The way from the nearest beach.
                var steps = tiles.Where(map.IsBeach).ToDictionary(p => p, _ => 0);
                var open = new Queue<uint>(steps.Keys);
                while (open.TryDequeue(out uint p))
                    for (int d = 0; d < 6; d++)
                    {
                        uint next = map.Move(p, (Direction)d);
                        if (map.IsleAt(next) == k && steps.TryAdd(next, steps[p] + 1)) open.Enqueue(next);
                    }
                Assert.IsTrue(steps.Count >= tiles.Length && steps.Values.Max() <= 24, $"{name}: far from every beach");
            }
            game.Close();

            bool Free(uint p) => Map.MapSpaceFromObject[(int)map.GetObject(p)] == Map.Space.Open &&
                Map.MapSpaceFromObject[(int)map.GetObject(map.MoveDownRight(p))] == Map.Space.Open;
        }
    }
}
