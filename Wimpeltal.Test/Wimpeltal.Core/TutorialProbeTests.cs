using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Measurement for B9 (2.3.77): can tutorial chapters 2 to 6 be finished, and how long does a
// computer player on blue need? Opt-in (WIMPELTAL_TUTORIAL_PROBE=1), prints one line per minute
// step. The computer player is a stand-in for a person and only shows that the goal is reachable.
// A measurement, not a check: without the variable the test returns at once and counts as
// passed, so the default run shows no skipped probe. Run it with
//   WIMPELTAL_TUTORIAL_PROBE=1 dotnet test ... --filter "FullyQualifiedName~TutorialProbeTests"
[TestClass, DoNotParallelize]
public class TutorialProbeTests
{
    [TestMethod, TestCategory("TutorialProbe")]
    public void ProbeRunsOnlyWhenRequested()
    {
        if (Environment.GetEnvironmentVariable("WIMPELTAL_TUTORIAL_PROBE") != "1")
            return;
        MeasureTutorialChapters();
    }

    internal static void MeasureTutorialChapters()
    {
        int limit = int.Parse(Environment.GetEnvironmentVariable("WIMPELTAL_TUTORIAL_MINUTES") ?? "120");
        for (uint index = 1; index < GameInfo.GetTutorialCount(); ++index)
        {
            var info = GameInfo.GetTutorial(index);
            info.GetPlayer(0).SetCharacter(PlayerFace.KingRolph);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            try
            {
                var blue = game.GetPlayer(0);
                string Goal() => game.TutorialLevel switch
                {
                    2 => $"stone {Game.HistorySum(blue, Resource.Type.Stone)} planks {Game.HistorySum(blue, Resource.Type.Plank)}",
                    3 => $"fish {Game.HistorySum(blue, Resource.Type.Fish)} meat {Game.HistorySum(blue, Resource.Type.Meat)} bread {Game.HistorySum(blue, Resource.Type.Bread)}",
                    4 => $"steel {Game.HistorySum(blue, Resource.Type.Steel)} gold {Game.HistorySum(blue, Resource.Type.GoldBar)}",
                    5 => $"swords {Game.HistorySum(blue, Resource.Type.Sword)} shields {Game.HistorySum(blue, Resource.Type.Shield)}",
                    _ => $"enemy land {game.GetPlayer(1)?.LandArea}"
                };
                string Stock() => string.Join(" ", new[] { Resource.Type.Steel, Resource.Type.Coal, Resource.Type.IronOre, Resource.Type.GoldOre, Resource.Type.Sword, Resource.Type.Shield }
                    .Select(type => $"{type}={game.GetResourceAmountInInventories(blue, type)}"));
                Console.WriteLine($"Tutorial {index + 1} start: {Stock()}");
                for (int minute = 5; minute <= limit && game.WinningPlayer < 0; minute += 5)
                {
                    for (int n = 0; n < 200000 && game.GameTime < 60 * minute && game.WinningPlayer < 0; ++n)
                        game.Update();
                    Console.WriteLine($"Tutorial {index + 1} {game.GameTime / 60} min: {Goal()}; buildings {game.GetPlayerBuildings(blue).Count(b => b.IsDone)}; winner {game.WinningPlayer}");
                }
                Console.WriteLine($"Tutorial {index + 1} result: {(game.WinningPlayer == 0 ? $"finished after {game.GameTime / 60} min" : "not finished")}");
            }
            finally { game.Close(); }
        }
    }
}
