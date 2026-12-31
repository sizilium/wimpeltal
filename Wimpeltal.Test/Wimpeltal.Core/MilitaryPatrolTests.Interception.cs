using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static Serf WaitingTraveller(Scenario s, uint tile, Player owner, Serf.Type type)
    {
        var traveller = s.Game.CreateSerf();
        string section = $"serf {traveller.Index}";
        var data = new ConfigFile();
        void Set(string key, long value) => data.SetValue(section, key, FormattableString.Invariant($"{value}"));
        data.SetValue(section, "pos", $"{s.Map.PositionColumn(tile)},{s.Map.PositionRow(tile)}");
        Set("owner", owner.Index);
        Set("type", (int)type);
        Set("animation", 82);
        Set("counter", int.MaxValue);
        Set("state.tick", s.Game.Tick);
        Set("state", (int)Serf.State.Walking);
        Set("state.res", (int)Resource.Type.None);
        Set("state.dir", (int)Direction.Left);
        Set("state.dir1", -2);
        Set("state.dest", 0);
        Set("state.wait_counter", 0);
        traveller.ReadFrom(new SaveReaderTextSection(data, section));
        s.Map.SetSerfIndex(tile, (int)traveller.Index);
        if (traveller.IsKnight) s.Game.AddKnight(traveller);
        return traveller;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, 8, true)]
    [DataRow(true, 10, true)]
    [DataRow(true, 11, false)]
    [DataRow(false, 8, false)]
    public void PatrolInterceptionRespectsBoundaryTeamsAndOldRules(bool modern, int range, bool intercept)
    {
        var s = new Scenario(coop: true);
        try
        {
            s.Game.RulesV58 = modern;
            var post = s.AddTower(36, 24, 2);
            s.LinkToCastle(post);
            var ally = WaitingTraveller(s, s.Map.Position(39, 25), s.Game.GetPlayer(1), Serf.Type.Knight1);
            var worker = WaitingTraveller(s, s.Map.Position(40, 25), s.Invader, Serf.Type.Generic);
            var enemy = WaitingTraveller(s, s.Map.Position((uint)(36 + range), 25), s.Invader, Serf.Type.Knight0);
            Assert.IsTrue(post.TrySendPatrol(s.Defender));
            s.Advance(100, () => enemy.SerfState != Serf.State.Walking);
            Assert.AreEqual(Serf.State.Walking, ally.SerfState);
            Assert.AreEqual(Serf.State.Walking, worker.SerfState);
            Assert.AreEqual(intercept ? Serf.State.KnightEngageAttackingFree : Serf.State.Walking, enemy.SerfState);
            if (!intercept) return;
            var guard = s.Game.Serfs.Single(k => k.PatrolHome == post.Index);
            Assert.AreEqual(Serf.State.KnightEngageDefendingFree, guard.SerfState);
            Assert.AreEqual(1, s.Map.Distance(guard.Position, enemy.Position));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void PatrolInterceptionOfAColumnHeadedForAnotherRealm(bool modern)
    {
        var s = new Scenario();
        try
        {
            s.Game.RulesV58 = modern;
            var neighbour = s.Game.InsertPlayer(2, 0, 0);
            neighbour.InitView(PlayerInfo.PlayerColors[2], PlayerFace.You);
            s.Game.InitKnights();
            var post = s.AddTower(36, 24, 2);
            var distant = s.AddTower(50, 24, 1, Building.Type.Hut, neighbour);
            var enemy = s.AddAttacker(distant, s.Map.Position(44, 25), wait: true);
            Assert.IsTrue(post.TrySendPatrol(s.Defender));
            s.Advance(90, () => enemy.SerfState != Serf.State.KnightFreeWalking);
            Assert.AreEqual(modern ? Serf.State.KnightEngageAttackingFree : Serf.State.KnightFreeWalking, enemy.SerfState);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PatrolInterceptionReturnsSurvivorToCastleAfterSavingDuringApproach()
    {
        var s = new Scenario();
        try
        {
            var post = s.AddTower(36, 24, 2);
            s.LinkToCastle(post);
            foreach (var k in s.Game.Serfs.Where(k => k.SerfState == Serf.State.DefendingTower))
                k.SerfType = Serf.Type.Knight4;
            var enemy = WaitingTraveller(s, s.Map.Position(44, 25), s.Invader, Serf.Type.Knight0);
            Assert.IsTrue(post.TrySendPatrol(s.Defender));
            s.Advance(90, () => enemy.SerfState == Serf.State.KnightEngageAttackingFree);
            var guard = s.Game.Serfs.Single(k => k.PatrolHome == post.Index);
            Assert.AreEqual(Serf.State.KnightEngageDefendingFree, guard.SerfState);
            var copy = ReloadGame(s.Game);
            try
            {
                foreach (var game in new[] {s.Game, copy})
                {
                    game.SetSpeed(10);
                    var survivor = game.GetSerf(guard.Index);
                    uint end = game.GameTime + 280;
                    while (game.GameTime < end && survivor.SerfState != Serf.State.IdleInStock)
                        game.Update();
                    Assert.IsTrue(survivor.IsKnight);
                    Assert.AreEqual(Serf.State.IdleInStock, survivor.SerfState);
                    Assert.AreEqual(0u, survivor.PatrolHome);
                    Assert.AreEqual(s.Castle.Inventory.Index, survivor.IdleInStockInventoryIndex);
                }
                Assert.AreEqual(s.Game.GameTime, copy.GameTime);
            }
            finally { copy.Close(); }
        }
        finally { s.Game.Close(); }
    }
}
