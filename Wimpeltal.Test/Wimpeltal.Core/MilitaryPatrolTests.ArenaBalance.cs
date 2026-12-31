using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArenaDurationFollowsHigherRankInEitherOrder()
    {
        var scene = new Scenario();
        try
        {
            var arena = scene.PlaceReady(34, 24, Building.Type.TrainingArena);
            uint[] seconds = [11, 14, 18, 23];
            foreach (bool modern in new[] { false, true })
            {
                scene.Game.BalanceRulesV6 = modern;
                for (int a = 0; a < 4; ++a)
                    for (int b = 0; b < 4; ++b)
                        Assert.AreEqual(modern ? seconds[Math.Max(a, b)] : 11u,
                            arena.ArenaDuelSeconds((Serf.Type)((int)Serf.Type.Knight0 + a),
                                (Serf.Type)((int)Serf.Type.Knight0 + b)));
            }
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void EverySecondLoserRisesTooFromRule56()
    {
        static (int Duels, int Promotions) Measure(bool current)
        {
            var scene = new Scenario();
            try
            {
                scene.Game.RulesV56 = current;
                scene.AddCastleGarrison(1);
                var a = scene.AddTower(30, 24, 4);
                var arena = scene.PlaceReady(34, 24, Building.Type.TrainingArena);
                var b = scene.AddTower(38, 24, 4);
                scene.LinkBuildings(scene.Castle, a);
                scene.LinkBuildings(a, arena);
                scene.LinkBuildings(arena, b);
                var stats = AIMatchStats.Enable(scene.Game).For(scene.Defender.Index);
                int duels = 0, before = 0;
                bool active = false;
                uint end = scene.Game.GameTime + 5 * 3600;
                while (scene.Game.GameTime < end)
                {
                    scene.Game.Update();
                    // Fresh recruits keep the pairs coming without end.
                    if (active && !arena.ArenaDuelActive)
                    {
                        ++duels;
                        int risen = stats.ArenaPromotions - before;
                        before = stats.ArenaPromotions;
                        Assert.IsTrue(risen == 1 || current && risen == 2, $"{risen} promotions in one duel");
                    }
                    active = arena.ArenaDuelActive;
                    foreach (var knight in scene.Game.GetPlayerSerfs(scene.Defender)
                                 .Where(k => k.SerfState == Serf.State.DefendingTower))
                        knight.SerfType = Serf.Type.Knight0;
                }
                return (duels, stats.ArenaPromotions);
            }
            finally { scene.Game.Close(); }
        }

        var previous = Measure(false);
        var now = Measure(true);
        Console.WriteLine($"Before {previous}, now {now}");
        Assert.AreEqual(previous.Duels, previous.Promotions);
        Assert.IsTrue(now.Duels >= 60, $"{now.Duels} duels");
        double perDuel = (double)now.Promotions / now.Duels;
        Assert.IsTrue(perDuel is > 1.3 and < 1.7, $"{perDuel:0.00} promotions per duel");
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void ArenaAcceleratesTrainingOverThirtyGameMinutes()
    {
        // Disable all ranks in the control to keep road lengths, flags and terrain identical.
        static int Measure(bool train, bool modern)
        {
            var scene = new Scenario();
            try { return Run(scene, train, modern); }
            finally { scene.Game.Close(); }
        }

        static int Run(Scenario scene, bool train, bool modern)
        {
            scene.Game.BalanceRulesV6 = modern;
            scene.AddCastleGarrison(1);
            var a = scene.AddTower(30, 24, 4);
            var arena = scene.PlaceReady(34, 24, Building.Type.TrainingArena);
            var b = scene.AddTower(38, 24, 4);
            scene.LinkBuildings(scene.Castle, a);
            scene.LinkBuildings(a, arena);
            scene.LinkBuildings(arena, b);
            if (!train) Assert.IsTrue(arena.SetArenaRanks(0));
            var group = scene.Game.GetPlayerSerfs(scene.Defender)
                .Where(k => k.SerfState == Serf.State.DefendingTower).ToArray();
            Assert.AreEqual(8, group.Length);
            Assert.IsTrue(group.All(k => k.SerfType == Serf.Type.Knight0));
            var stats = AIMatchStats.Enable(scene.Game).For(scene.Defender.Index);
            int promotions = 0;
            for (int minutes = 5; minutes <= 30; minutes += 5)
            {
                scene.Advance(300);
                Assert.IsTrue(group.All(k => k.IsKnight));
                promotions = group.Sum(k => k.SerfType - Serf.Type.Knight0);
                Console.WriteLine($"Arena={train}, v6={modern}, min={minutes}, arena promotions={stats.ArenaPromotions}, " +
                    $"all promotions={promotions}, ranks={string.Join(",", group.Select(k => k.SerfType - Serf.Type.Knight0 + 1))}");
                Assert.IsTrue(stats.ArenaPromotions <= promotions);
            }
            Assert.AreEqual(train, stats.ArenaPromotions > 0);
            return promotions;
        }

        var passive = Measure(false, true);
        var previous = Measure(true, false);
        var active = Measure(true, true);
        Assert.IsTrue(previous > passive && active > passive, $"Previous {previous}, arena {active}, passive {passive}");
    }
}
