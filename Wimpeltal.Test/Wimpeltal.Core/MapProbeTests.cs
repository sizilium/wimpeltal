using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Measurement script of package M1 (not a check): writes map hashes and landscape
// statistics to a file. Opt-in: set WIMPELTAL_PROBE_OUTPUT=<file> (and optionally
// WIMPELTAL_PROBE_VARIANTS="water,mountain,roughness;...") and run
//   dotnet test ... --filter "FullyQualifiedName~MapProbeTests"
// Without the variable the test returns at once and counts as passed, so the
// default run shows no skipped probe. The hash is MissionDataTests.MapHash.
[TestClass]
public class MapProbeTests
{
    [TestMethod, TestCategory("MapProbe")]
    public void ProbeRunsOnlyWhenRequested()
    {
        string output = Environment.GetEnvironmentVariable("WIMPELTAL_PROBE_OUTPUT");
        if (string.IsNullOrWhiteSpace(output))
            return;
        Probe(output);
    }

    internal static void Probe(string output)
    {
        static ulong Hash(Map map) => MissionDataTests.MapHash(map);
        using var w = File.CreateText(output);
        foreach (var seed in new[] { "8667715887436237", "2831713285431227", "1234567812345678" })
            foreach (uint size in new uint[] { 3, 4, 5 })
            {
                var game = new Game(null, null, new Random(seed));
                game.Init(size, new Random(seed));
                w.WriteLine($"free {seed} {size} {Hash(game.Map):X16}");
                game.Close();
            }
        for (uint i = 0; i < GameInfo.GetMissionCount(); ++i)
        {
            var info = GameInfo.GetMission(i);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            w.WriteLine($"mission {i + 1} {Hash(game.Map):X16}");
            game.Close();
        }
        string variants = Environment.GetEnvironmentVariable("WIMPELTAL_PROBE_VARIANTS");
        if (string.IsNullOrWhiteSpace(variants)) return;
        foreach (string variant in variants.Split(';'))
        {
            var v = variant.Split(',').Select(int.Parse).ToArray();
            var parameters = new LandscapeParameters((uint)v[0], (uint)v[1], v[2]);
            var rows = new List<double[]>();
            for (uint i = 0; i < GameInfo.GetMissionCount(); ++i)
            {
                var info = LegacyCampaign.GetMission(i);
                info.Landscape = parameters;
                var game = info.Instantiate(null, null, new Random(info.RandomBase));
                try { rows.Add(Stats(game)); }
                finally { game.Close(); }
            }
            string Col(int c) => $"{rows.Min(r => r[c]):0.##}/{rows.Average(r => r[c]):0.##}/{rows.Max(r => r[c]):0.##}";
            w.WriteLine($"variant {variant}: water% {Col(0)} mountain% {Col(1)} desert% {Col(2)} trees {Col(3)} rocks {Col(4)} " +
                $"castleSites {Col(5)} near {Col(6)} mineralTypes {Col(7)} mainland% {Col(8)} slope {Col(9)}");
            for (int i = 0; i < rows.Count; ++i)
                w.WriteLine("  m" + (i + 1) + " " + string.Join(" ", rows[i].Select(x => x.ToString("0.##"))));
        }
    }

    static double[] Stats(Game game)
    {
        var map = game.Map;
        var human = game.GetPlayer(0);
        double n = map.Geometry.TileCount;
        int water = 0, mountain = 0, desert = 0, trees = 0, rocks = 0, sites = 0;
        double slope = 0;
        foreach (uint p in map.Geometry)
        {
            var t = map.TypeUp(p);
            if (t <= Map.Terrain.Water3) water++;
            else if (t >= Map.Terrain.Tundra0) mountain++;
            else if (t >= Map.Terrain.Desert0) desert++;
            var o = map.GetObject(p);
            if (o is >= Map.Object.Tree0 and <= Map.Object.Pine7) trees++;
            if (Map.IsRock(o)) rocks++;
            if (game.CanBuildCastle(p, human)) sites++;
            slope += Math.Abs((int)map.GetHeight(p) - (int)map.GetHeight(map.MoveRight(p)));
        }
        int near = Enumerable.Range(0, 37).Count(i => game.CanBuildCastle(map.PositionAddSpirally(game.MissionSite(human), (uint)i), human));
        int types = map.Geometry.Where(p => map.GetResourceType(p) != Map.Minerals.None && map.GetResourceAmount(p) > 0)
            .Select(map.GetResourceType).Distinct().Count();
        // Largest walkable component, share of all land tiles.
        var seen = new HashSet<uint>();
        int land = 0, best = 0;
        foreach (uint p in map.Geometry)
        {
            if (map.IsInWater(p) || Map.MapSpaceFromObject[(int)map.GetObject(p)] > Map.Space.Semipassable) continue;
            land++;
            if (!seen.Add(p)) continue;
            int size = 0;
            var queue = new Queue<uint>(); queue.Enqueue(p);
            while (queue.TryDequeue(out uint q))
            {
                size++;
                foreach (var d in DirectionCycleCW.CreateDefault())
                {
                    uint next = map.Move(q, d);
                    if (!map.IsInWater(next) && Map.MapSpaceFromObject[(int)map.GetObject(next)] <= Map.Space.Semipassable && seen.Add(next))
                        queue.Enqueue(next);
                }
            }
            best = Math.Max(best, size);
        }
        return [100 * water / n, 100 * mountain / n, 100 * desert / n, trees, rocks, sites, near, types, 100.0 * best / land, slope / n];
    }
}
