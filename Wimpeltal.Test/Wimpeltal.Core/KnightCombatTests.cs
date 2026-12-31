using System;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class KnightCombatTests
    {
        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow((int)Serf.State.KnightAttackingDefeat, 0)]
        [DataRow((int)Serf.State.KnightDefending, DuelPose.Strike)]
        [DataRow((int)Serf.State.KnightAttackingDefeatFree, DuelPose.Strike)]
        [DataRow((int)Serf.State.KnightDefendingFree, DuelPose.Strike)]
        public void LastHitLaunchesBackwardThenBouncesAndFadesOnTheGround(int state, int impact)
        {
            var previous = DuelPose.Knockback(Serf.KnightDeathCounter, (Serf.State)state);
            for (int elapsed = 0; elapsed <= Serf.KnightDeathCounter; elapsed++)
            {
                int remaining = Serf.KnightDeathCounter - elapsed;
                var pose = DuelPose.Knockback(remaining, (Serf.State)state);
                int t = elapsed - impact;
                Assert.IsTrue(pose.Frame - previous.Frame is 0 or 1);
                Assert.IsTrue(pose.Back >= previous.Back && pose.Lift >= 0);
                Assert.IsTrue(pose.Opacity >= 0 && pose.Opacity <= previous.Opacity);
                if (t < 0) Assert.AreEqual((0,0f,0f,1f),pose);
                if (t == 0)
                {
                    Assert.AreEqual((1,0f,0f,1f),pose);
                    if (impact > 0) Assert.AreEqual(DuelPose.Contact, DuelPose.Finish(remaining));
                }
                if (t == DuelPose.Flight / 2) Assert.AreEqual(9f,pose.Lift);
                if (t == DuelPose.Flight) Assert.AreEqual((11,16f,0f,1f),pose);
                if (t == DuelPose.Flight + 6) Assert.AreEqual(1.25f,pose.Lift);
                if (pose.Opacity < 1) Assert.AreEqual(0f,pose.Lift);
                previous = pose;
            }
            Assert.AreEqual((15,19f,0f,0f),previous);
            Assert.AreEqual(DuelPose.Frames - 1,DuelPose.Finish(112));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ApproachExchangeAndRecoveryShareFootPositions()
        {
            foreach (int side in new[] { -1, 1 })
            {
                int x = 0;
                for (int remaining = 191; remaining >= 0; --remaining)
                {
                    var pose = DuelPose.Approach(side, remaining, 191);
                    Assert.IsTrue((pose.X - x) * side is 0 or 1);
                    x = pose.X;
                }
                Assert.AreEqual(side * DuelPose.Distance(0,0), x);
                foreach (int duration in new[] { 256, 320, 384, 448, 512, 768, 1024 })
                {
                    Assert.AreEqual(0, DuelPose.DefenderStep(side > 0, duration - 1, duration));
                    Assert.AreEqual(-x, DuelPose.DefenderStep(side > 0, 0, duration));
                }
                for (int variant = 0; variant < 2*DuelPose.Techniques; ++variant)
                for (int phase = 0; phase < DuelPose.Frames; ++phase)
                {
                    int next = side * (int)Math.Round(DuelPose.Distance(phase, variant));
                    Assert.IsTrue(Math.Abs(next - x) <= 2);
                    x = next;
                }
                for (int remaining = 112; remaining >= 0; --remaining)
                {
                    var pose = DuelPose.Approach(side, remaining, 112, retreat: true);
                    Assert.IsTrue((x - pose.X) * side is 0 or 1);
                    x = pose.X;
                }
                Assert.AreEqual(0, x);
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void BothKnightsShareTheBindAndTradeInitiativeWithoutChangingContactTime()
        {
            var styles = new System.Collections.Generic.HashSet<int>();
            foreach (bool arena in new[] { false, true })
            for (int move = 0; move < 20; move++)
            {
                int duration = arena ? Serf.ArenaSparringMoveTicks : 73 + (move % 4) * 8;
                int variant = -1, last = -1, hits = 0;
                for (int tick = 0; tick < duration; tick++)
                {
                    uint now = (uint)(arena ? move * duration + tick : 700 + 89*move + tick);
                    int counter = arena ? tick : duration - tick - 1;
                    var a = DuelPose.Exchange(now,counter,false,arena);
                    var b = DuelPose.Exchange(now,counter,true,arena);
                    if (variant < 0) variant = a.Variant;
                    Assert.AreEqual(variant,a.Variant);
                    Assert.AreEqual(DuelPose.Techniques,Math.Abs(a.Variant-b.Variant));
                    Assert.AreEqual(a.Phase,b.Phase);
                    Assert.IsTrue(a.Phase-last is 0 or 1);
                    if (a.Phase == DuelPose.Contact && last < a.Phase)
                    {
                        hits++;
                        if (arena) Assert.AreEqual(duration/2,tick);
                        else Assert.AreEqual(35,counter);
                        Assert.AreEqual(18 * IWorkerPart.Scale,
                            DuelPose.Distance(a.Phase,a.Variant)+DuelPose.Distance(b.Phase,b.Variant),.001f);
                    }
                    last = a.Phase;
                }
                Assert.AreEqual(1,hits);
                Assert.AreEqual(DuelPose.Frames-1,last);
                styles.Add(variant);
            }
            Assert.AreEqual(DuelPose.Techniques*2,styles.Count);
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void BothEdgesMeetAtTheSparkEvenDuringALeap()
        {
            for (int variant=0; variant<DuelPose.Techniques; variant++)
            for (int phase=0; phase<DuelPose.Frames; phase++)
            {
                var a = DuelChoreography.At(variant,phase);
                var b = DuelChoreography.At(variant+DuelPose.Techniques,phase);
                foreach (var f in new[] {a,b})
                {
                    Assert.IsTrue(Math.Pow(f.TipX-f.HandX,2)+Math.Pow(f.TipY-f.HandY,2) is >= 71 and <= 91);
                    Assert.IsTrue(Math.Abs(f.TipX) < DuelChoreography.Width/2);
                    Assert.IsTrue(f.TipY+DuelChoreography.Sole is >= 0 and < DuelChoreography.Height);
                }
                if (phase != DuelPose.Contact && phase != DuelPose.Contact+1) continue;
                float Crossing(int v, DuelFrame f)
                {
                    float d = DuelPose.Distance(phase,v) / IWorkerPart.Scale;
                    float t = (d - f.HandX) / (f.TipX - f.HandX);
                    Assert.IsTrue(t is > 0 and < 1);
                    return f.HandY - f.Lift + t*(f.TipY - f.HandY);
                }
                Assert.AreEqual(Crossing(variant,a), Crossing(variant+DuelPose.Techniques,b), .001f);
            }
        }

        // Exhaust the engine's 16-bit roll instead of sampling a handful of lucky duels.
        static int Victories(uint attacker, uint defender, int bias = 0)
        {
            int won = 0;
            for (int i = 0; i <= ushort.MaxValue; ++i)
                if (Serf.AttackerWins(attacker, defender, (ushort)i, bias))
                    ++won;
            return won;
        }

        [TestMethod]
        public void AIDuelBiasIsSymmetricCappedAndNeutralForHumansAndOldGames()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map);
            try
            {
                var human = game.InsertPlayer(0, 0, 0);
                var ai = game.InsertPlayer(1, 0, 0);
                human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                ai.InitView(PlayerInfo.PlayerColors[1], PlayerFace.Kallina);
                uint a = Serf.CombatWeight(Serf.Type.Knight1, 4096, false, 0);
                uint d = Serf.CombatWeight(Serf.Type.Knight0, 4096, true, 0);
                int normal = Victories(a, d);
                Assert.AreEqual(36409, normal);
                for (uint level = 0; level <= 40; ++level)
                {
                    human.SetAIIntelligence(level);
                    ai.SetAIIntelligence(level);
                    Assert.AreEqual(0, human.CombatBias);
                    int delta = ((int)level - 20) * 65536 / 1000;
                    Assert.AreEqual(normal + delta, Victories(a, d, ai.CombatBias));
                    Assert.AreEqual(normal - delta, Victories(a, d, -ai.CombatBias));
                }
                Assert.AreEqual(normal + 1310, Victories(a, d, 40));
                Assert.AreEqual(normal - 1310, Victories(a, d, -40));
                game.RulesV27 = false;
                Assert.AreEqual(0, ai.CombatBias);
            }
            finally { game.Close(); }
        }

        [TestMethod]
        public void RankAdjustmentIsSmallAndLeavesMoraleUseful()
        {
            foreach (uint morale in new uint[] { 1024, 4096, 8192 })
            {
                uint recruit = Serf.CombatWeight(Serf.Type.Knight0, 4096, false, 0);
                int last = 0;
                for (var rank = Serf.Type.Knight0; rank <= Serf.Type.Knight4; rank++)
                {
                    int oldWins = Victories(Serf.CombatWeight(rank, morale, false, 0, 5), recruit);
                    int wins = Victories(Serf.CombatWeight(rank, morale, false, 0), recruit);
                    Assert.IsTrue(wins > last);
                    Assert.IsTrue(rank == Serf.Type.Knight0 ? wins == oldWins : wins > oldWins && wins - oldWins < 1100);
                    last = wins;
                }
            }
            uint azubi = Serf.CombatWeight(Serf.Type.Knight0, 4096, false, 0);
            Assert.AreEqual(53400, Victories(Serf.CombatWeight(Serf.Type.Knight4, 4096, false, 0, 4), azubi));
            Assert.AreEqual(53978, Victories(Serf.CombatWeight(Serf.Type.Knight4, 4096, false, 0, 5), azubi));
            Assert.AreEqual(54722, Victories(Serf.CombatWeight(Serf.Type.Knight4, 4096, false, 0), azubi));
            Assert.IsTrue(Serf.CombatWeight(Serf.Type.Knight0, 8192, false, 0) >
                Serf.CombatWeight(Serf.Type.Knight1, 1024, false, 0));
        }

        [TestMethod]
        public void EveryRankMattersWithoutGuaranteeingVictory()
        {
            uint basic = Serf.CombatWeight(Serf.Type.Knight0, 4096, false, 0);
            uint previous = basic;
            for (var rank = Serf.Type.Knight0; rank <= Serf.Type.Knight4; rank++)
            {
                uint power = Serf.CombatWeight(rank, 4096, false, 0);
                Assert.AreEqual(32768, Victories(power, power));
                if (rank != Serf.Type.Knight0)
                {
                    int wins = Victories(power, previous);
                    Assert.IsTrue(wins > 38000 && wins < 40000);
                    Assert.AreEqual(65536, wins + Victories(previous, power), 1);
                }
                previous = power;
            }
            Assert.IsTrue(Victories(previous, basic) is > 52000 and < 55000);
        }

        [TestMethod]
        public void MoraleHomeAndElevationAreBoundedIndependentBonuses()
        {
            uint normal = Serf.CombatWeight(Serf.Type.Knight0, 4096, false, 0);
            uint home = Serf.CombatWeight(Serf.Type.Knight0, 4096, true, 0);
            uint hill = Serf.CombatWeight(Serf.Type.Knight0, 4096, false, 4);
            Assert.IsTrue(Victories(home, normal) is > 35000 and < 36500);
            Assert.IsTrue(Victories(hill, normal) is > 34000 and < 35000);
            Assert.AreEqual(hill, Serf.CombatWeight(Serf.Type.Knight0, 4096, false, 12));
            Assert.IsTrue(Serf.CombatWeight(Serf.Type.Knight0, 1024, true, 0) < home);
            Assert.IsTrue(Serf.CombatWeight(Serf.Type.Knight0, 1024, false, 0) < normal);
            uint low = Serf.CombatWeight(Serf.Type.Knight0, 0, false, 0);
            uint high = Serf.CombatWeight(Serf.Type.Knight4, uint.MaxValue, true, 4);
            Assert.IsTrue(Victories(low, high) > 0);
            Assert.IsTrue(Victories(high, low) < 65536);
        }
    }
}
