using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class AIStrategyTests
{
    [TestMethod]
    public void AverageOpponentSkillClimbsToTheMaximumAndStaysThere()
    {
        double last = 0;
        for (uint n = 0; n < GameInfo.GetMissionCount(); n++)
        {
            var info = GameInfo.GetMission(n);
            double total = 0;
            for (uint i = 1; i < info.PlayerCount; i++)
            {
                uint skill = info.GetPlayer(i).Intelligence;
                Assert.IsTrue(skill <= 40);
                total += skill;
            }
            double mean = total / (info.PlayerCount - 1);
            if (last == 40) Assert.AreEqual(40d, mean, $"Mission {n + 1}");
            else Assert.IsTrue(mean > last, $"Mission {n + 1}");
            last = mean;
        }
        Assert.AreEqual(40d, last);
    }

    [TestMethod]
    public void SkillIncreasesPlanningAndLegacyGamesOptOut()
    {
        var game = new Game(new Map(new MapGeometry(3), null));
        try
        {
            int previous = -1;
            for (uint skill = 0; skill <= 40; skill++)
            {
                int value = AIStrategy.Effort(game, skill);
                Assert.IsTrue(value > previous);
                previous = value;
            }
            Assert.AreEqual(100, AIStrategy.Scale(previous, 100));
            game.StrategicAI = false;
            Assert.AreEqual(0, AIStrategy.Effort(game, 40));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void PlanningDistinguishesProductionBottlenecks()
    {
        Assert.AreEqual(Building.Type.None, AIStrategy.Bottleneck(0, 1, 1, 1));
        Assert.AreEqual(Building.Type.None, AIStrategy.Bottleneck(1600, 22, 0, 10));
        Assert.AreEqual(Building.Type.Lumberjack, AIStrategy.Bottleneck(1600, 6, 2, 10));
        Assert.AreEqual(Building.Type.Sawmill, AIStrategy.Bottleneck(1600, 6, 12, 10));
        Assert.AreEqual(Building.Type.Stonecutter, AIStrategy.Bottleneck(1600, 6, 12, 1));
    }

    [TestMethod]
    public void WeakMoraleNeedsBetterOddsExceptAtCriticalTargets()
    {
        Assert.IsFalse(AIStrategy.WorthRisk(1600, 1024, 5, 3, 4));
        Assert.IsTrue(AIStrategy.WorthRisk(1600, 1024, 5, 3, 40));
        Assert.IsTrue(AIStrategy.WorthRisk(1600, 1800, 5, 3, 4));
        Assert.IsTrue(AIStrategy.WorthRisk(1600, 1024, 9, 3, 4));
        Assert.IsTrue(AIStrategy.WorthRisk(1600, 1024, 3, 0, 4));
    }

    [TestMethod]
    public void SortieLimitAndActiveFightsConstrainAttractiveTargets()
    {
        Assert.AreEqual(int.MinValue, AIStrategy.TargetScore(20, 5, 6, true, 5, true, false));
        Assert.AreEqual(int.MinValue, AIStrategy.TargetScore(2, 0, 6, true, 5, true, false));
        Assert.AreEqual(16, AIStrategy.SortieLimit(10, 12, true));
        Assert.AreEqual(20, AIStrategy.SortieLimit(10, 19, true));
        Assert.AreEqual(5, AIStrategy.SortieLimit(10, 1, false));
        int normal = AIStrategy.TargetScore(6, 2, 6, false, 20, false, false);
        Assert.IsTrue(AIStrategy.TargetScore(6, 2, 6, true, 20, false, false) > normal);
        Assert.IsTrue(AIStrategy.TargetScore(6, 2, 6, false, 10, false, false) > normal);
        Assert.IsTrue(AIStrategy.TargetScore(6, 2, 6, false, 20, false, true) < normal);
    }
}
