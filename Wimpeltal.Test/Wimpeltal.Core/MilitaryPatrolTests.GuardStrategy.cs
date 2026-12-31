using System;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    // A clever computer player and a manned enemy wagon west of its castle.
    static Tribock WagonBeforeAi(Scenario s, int guards, Serf.Type rank = Serf.Type.Knight2)
    {
        s.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KumpyOnefinger);
        s.Defender.SetAIIntelligence(40);
        Assert.AreEqual(40, s.Defender.AISkill);
        var wagon = EngineInField(s, 1, 30, guards);
        var board = typeof(Serf).GetMethods(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)
            .First(m => m.Name == "SetState");
        for (int i = 0; i < guards; i++)
        {
            var knight = s.Game.CreateSerf();
            knight.Player = 1;
            knight.Position = wagon.Position;
            knight.SerfType = rank;
            s.Game.AddKnight(knight);
            var order = new SiegeOrder(knight, wagon, 0) { Goal = wagon.Position };
            knight.SiegeTask = order;
            board.Invoke(knight, [Serf.State.TribockGuard, .. board.GetParameters().Skip(1).Select(p => p.DefaultValue)]);
            wagon.Attach(order);
        }
        Assert.AreEqual(guards, wagon.Guards);
        wagon.Phase = SiegePhase.Ready;
        return wagon;
    }

    static int Sortie(Game game) => game.Serfs.Count(k => k.IsKnight && k.Player == 0 && k.SiegeTask is { Engine: not null });

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CleverAiGathersEnoughKnightsBeforeItMeetsAWagon()
    {
        var s = new Scenario();
        try
        {
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 2);
            foreach (var knight in s.Game.Serfs)
                if (knight.IsKnight) knight.SerfType = Serf.Type.Knight0;
            var wagon = WagonBeforeAi(s, 6, Serf.Type.Knight4);
            // A few recruits would only be fed to six veterans.
            s.Advance(40);
            Assert.AreEqual(0, Sortie(s.Game));
            AddSiegeReserve(s, 20);
            s.Advance(40, () => Sortie(s.Game) != 0);
            Assert.IsTrue(Sortie(s.Game) >= 12, $"{Sortie(s.Game)} knights sent");
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CleverAiMeetsAWagonBeforeItIsDeployed()
    {
        foreach (bool current in new[] { true, false })
        {
            var s = new Scenario();
            try
            {
                s.Game.RulesV61 = current;
                s.AddCastleGarrison(1);
                AddSiegeReserve(s, 8);
                var wagon = WagonBeforeAi(s, 2);
                wagon.Phase = SiegePhase.Idle;
                s.Advance(30, () => Sortie(s.Game) != 0);
                Assert.AreEqual(current, Sortie(s.Game) != 0);
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ReactionToAWagonSurvivesSavingAndLoading()
    {
        var s = new Scenario();
        try
        {
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 8);
            WagonBeforeAi(s, 3);
            s.Defender.AI = new AI(s.Defender, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 20));
            s.Game.SetSpeed(1);
            for (int i = 0; i < 100; i++) s.Game.Update();
            var copy = ReloadGame(s.Game);
            try
            {
                copy.SetSpeed(1);
                for (int i = 0; i < 3000; i++)
                {
                    s.Game.Update();
                    copy.Update();
                    Assert.AreEqual(Sortie(s.Game), Sortie(copy), $"tick {i}");
                }
                Assert.AreEqual(s.Game.Tribocks.Count(t => t.Burning), copy.Tribocks.Count(t => t.Burning));
            }
            finally { copy.Close(); }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PostsNearAWagonCallForAFullGarrison()
    {
        var s = new Scenario();
        try
        {
            var near = s.AddTower(34, 24, 1);
            var far = s.AddTower(24, 48, 1);
            var wagon = WagonBeforeAi(s, 2);
            Assert.IsTrue(GuardStrategy.CallsToArms(s.Defender, near));
            Assert.IsFalse(GuardStrategy.CallsToArms(s.Defender, far));
            s.Defender.SetAIIntelligence(19);
            Assert.IsFalse(GuardStrategy.CallsToArms(s.Defender, near), "weak players stay weak");
            s.Defender.SetAIIntelligence(40);
            s.Game.RulesV61 = false;
            Assert.IsFalse(GuardStrategy.CallsToArms(s.Defender, near));
            s.Game.RulesV61 = true;
            wagon.Ignite(0);
            Assert.IsFalse(GuardStrategy.CallsToArms(s.Defender, near));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CleverAiKeepsAReserveInsteadOfAnotherPost()
    {
        var s = new Scenario();
        try
        {
            s.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KumpyOnefinger);
            s.Defender.SetAIIntelligence(40);
            for (uint i = 0; i < 8; i++)
                s.AddTower(30 + 5 * (i % 4), 34 + 5 * (i / 4), 1, Building.Type.Hut).ThreatLevel = Building.Front;
            Assert.IsFalse(GuardStrategy.CanSparePost(s.Defender, 0));
            GuardStrategy.ManPosts(s.Defender, true, false);
            Assert.AreEqual(0u, s.Defender.GetKnightOccupation(Building.Front));

            s.Game.RulesV61 = false;
            Assert.IsTrue(GuardStrategy.CanSparePost(s.Defender, 0));
            s.Game.RulesV61 = true;

            AddSiegeReserve(s, 24);
            // The test helper does not count its recruits.
            for (int i = 0; i < 24; i++) s.Defender.IncreaseSerfCount(Serf.Type.Knight2);
            Assert.IsTrue(GuardStrategy.CanSparePost(s.Defender, 0));
            GuardStrategy.ManPosts(s.Defender, true, false);
            Assert.IsTrue(s.Defender.GetKnightOccupation(Building.Front) >= 0x20);
        }
        finally { s.Game.Close(); }
    }
}
