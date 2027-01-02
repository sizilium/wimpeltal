using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

// Rule 75: the computer player mans the islands it has settled.
public partial class SeaStrategyTests
{
    static int MenOver(Game game, uint owner) => Houses(game, owner).Where(b => game.Map.IsleAt(b.Position) != Home(game, owner))
        .Sum(b => b.BuildingType == Works.Harbour ? game.MenReady(b, 0) : b.IsMilitary(false) ? (int)b.KnightCount : 0);

    [TestMethod]
    public void TheSecondIslandIsSuppliedWithMen()
    {
        var game = World(Seed);
        Run(game, 120, () => Colony(game, 0) != null);
        var shore = Colony(game, 0);
        Assert.IsNotNull(shore);
        Run(game, 20, () => game.SeaPlaceOf(shore.Index).Garrison[0] > 0);
        Assert.IsTrue(game.SeaPlaceOf(shore.Index).Garrison[0] > 0, "nobody is wanted over there");
        int before = MenOver(game, 0);
        Run(game, 40, () => MenOver(game, 0) > before + 1);
        Assert.IsTrue(MenOver(game, 0) > before + 1, $"{before} stays {MenOver(game, 0)}");
        game.Close();
    }

    // Only on request: the same worlds under two rules.
    [TestMethod]
    public void CompareShores()
    {
        if (Environment.GetEnvironmentVariable("SHORES") == null) return;
        string[] seeds = [Seed, "1111222233334444", "8667715887436237", "1234567812345678", "5413236713783156", "2222333344445555"];
        var jobs = seeds.SelectMany(s => new[] { (s, 74), (s, 75) }).ToArray();
        var lines = new string[jobs.Length];
        Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = 10 }, i =>
        {
            var (seed, rules) = jobs[i];
            var game = World(seed, rules: rules);
            Run(game, 150);
            lines[i] = $"{seed} {rules} " + string.Join(" | ", new uint[] { 0, 1 }.Select(p => $"land {game.GetPlayer(p).LandArea} knights {game.GetPlayer(p).TotalKnightCount} over {MenOver(game, p)} posts {Houses(game, p).Count(b => b.IsMilitary(false) && game.Map.IsleAt(b.Position) != Home(game, p))} ships {game.Ships.Count(s => s.Owner == p && s.Built)}"));
            game.Close();
        });
        System.IO.File.WriteAllLines(Environment.GetEnvironmentVariable("SHORES"), lines);
    }
}
