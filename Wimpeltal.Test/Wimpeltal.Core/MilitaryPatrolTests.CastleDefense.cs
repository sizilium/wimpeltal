using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BorderGuardBudgetKeepsExpansionReserve()
    {
        Assert.AreEqual(1u, AIStrategy.CastleWatch(2, 1600, false));
        Assert.AreEqual(2u, AIStrategy.CastleWatch(4, 1600, false));
        Assert.AreEqual(3u, AIStrategy.CastleWatch(10, 1600, false));
        Assert.AreEqual(5u, AIStrategy.CastleWatch(50, 1600, false));
        Assert.AreEqual(8u, AIStrategy.CastleWatch(50, 1600, true));
        Assert.AreEqual(4u, AIStrategy.CastleWatch(50, 900, false));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(40, true, true)]
    [DataRow(29, true, false)]
    [DataRow(40, false, false)]
    public void CastleReactsToApproachWithoutEmptyingTheGate(int skill, bool modern, bool protect)
    {
        var scene = new Scenario();
        try
        {
            scene.AddCastleGarrison(2);
            var owner = scene.Defender;
            var castle = scene.Castle;
            owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Frollin);
            owner.SetAIIntelligence((uint)skill);
            scene.Game.BalanceRulesV7 = modern;
            Assert.AreEqual(protect, owner.UsesCastleStrategy);
            scene.AddAttacker(castle, scene.Move(castle.Position, Direction.Left, 5), wait: true);
            scene.Advance(3, () => castle.DefensivePatrolActive);
            Assert.IsTrue(castle.DefensivePatrolActive);
            if (protect)
            {
                Assert.IsTrue(owner.CastleKnightsWanted > 2);
                Assert.AreEqual(2u, owner.CastleKnights, "No immediate new guard");
                scene.Advance(12, () => castle.HasActiveDefensivePatrol);
                Assert.IsTrue(castle.HasActiveDefensivePatrol);
                Assert.IsTrue(owner.CastleKnights >= 2);
                owner.SetCastleKnightsWanted(1);
                scene.Advance(2);
                Assert.IsTrue(owner.CastleKnights >= 2, "Patrol members are not gate guards");
            }
            else Assert.AreEqual(2u, owner.CastleKnightsWanted);
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PatrolAndGateChooseDifferentRanksWithoutChangingIdentity()
    {
        var scene = new Scenario();
        try
        {
            scene.AddCastleGarrison(3);
            var owner = scene.Defender;
            owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Frollin);
            owner.SetAIIntelligence(40);
            var first = scene.Game.GetSerf(scene.Castle.FirstKnight);
            var middle = scene.Game.GetSerf(first.NextKnight);
            var last = scene.Game.GetSerf(middle.NextKnight);
            middle.SerfType = Serf.Type.Knight0;
            last.SerfType = Serf.Type.Knight2;
            Assert.AreSame(middle, scene.Castle.CallDefenderOut(patrol: true));
            Assert.AreSame(first, scene.Castle.CallDefenderOut());
            Assert.AreEqual(last.Index, scene.Castle.FirstKnight);
            Assert.AreEqual(0u, last.NextKnight);
            Assert.AreEqual(Serf.Type.Knight2, last.SerfType);
            Assert.AreEqual(1u, owner.CastleKnights);
        }
        finally { scene.Game.Close(); }
    }
}
