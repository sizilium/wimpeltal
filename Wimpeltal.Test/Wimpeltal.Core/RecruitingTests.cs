using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static void Equip(Scenario s, uint sets)
    {
        s.Castle.Inventory.SetCountOf(Resource.Type.Sword, sets);
        s.Castle.Inventory.SetCountOf(Resource.Type.Shield, sets);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(0u, 0u, 0u)]
    [DataRow(1u, 1u, 3u)]
    [DataRow(2u, 9u, 9u)]
    public void RecruitingPaceDecidesHowFastEquipmentIsUsed(uint pace, uint least, uint most)
    {
        var s = new Scenario();
        Assert.AreEqual(1u, s.Defender.Recruiting);
        Assert.IsTrue(s.Defender.RecruitOrder(pace));
        Equip(s, 10);
        // Even at full pace the last set waits for a minute.
        s.Advance(300, () => pace == 2 && s.Defender.RecruitingPause > 0);
        uint used = 10 - s.Defender.KnightEquipmentSets();
        Assert.IsTrue(used >= least && used <= most, $"{used} sets used");
        var copy = ReloadGame(s.Game);
        Assert.AreEqual(pace, copy.GetPlayer(0).Recruiting);
        Assert.AreEqual(s.Defender.RecruitingPause, copy.GetPlayer(0).RecruitingPause);
        copy.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PlayerRecruitsByHandWhileTheAutomaticIsOff()
    {
        var s = new Scenario();
        s.Defender.RecruitOrder(0);
        Equip(s, 5);
        var before = s.Defender.TotalKnightCount;
        Assert.IsTrue(s.Defender.RecruitOrder(3));
        Assert.AreEqual(before + 1, s.Defender.TotalKnightCount);
        Assert.AreEqual(4u, s.Defender.KnightEquipmentSets());
        Assert.IsTrue(s.Defender.RecruitOrder(4));
        Assert.AreEqual(before + 5, s.Defender.TotalKnightCount);
        Assert.IsFalse(s.Defender.RecruitOrder(3) || s.Defender.RecruitOrder(4) || s.Defender.RecruitOrder(5));
        s.Game.RulesV39 = false;
        Assert.IsFalse(s.Defender.RecruitOrder(1));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ZonesExchangeTheirKnightsSeparately()
    {
        var s = new Scenario();
        var front = s.AddTower(32,24,1,guards:3);
        var home = s.AddTower(24,32,1,guards:3);
        front.ThreatLevel = Building.Front;
        home.ThreatLevel = Building.Interior;
        s.LinkToCastle(front);
        Assert.IsTrue(s.Defender.SwapKnights(2));
        Assert.IsFalse(s.Defender.SwapKnights(2) || s.Defender.SwapKnights(3), "Once at a time, three zones.");
        Assert.IsTrue(s.Defender.SendsTraineesHome(front));
        Assert.IsFalse(s.Defender.SendsTraineesHome(home));
        front.Update(s.Game.Tick);
        home.Update(s.Game.Tick);
        Assert.AreEqual(3u, front.KnightCount);
        Assert.AreEqual(4u, home.KnightCount);
        var copy = ReloadGame(s.Game);
        CollectionAssert.AreEqual(s.Defender.Swaps.ToArray(), copy.GetPlayer(0).Swaps.ToArray());
        copy.Close();
        s.Advance(60);
        Assert.IsTrue(s.Defender.Swaps.ToArray().All(left => left == 0));
        Assert.IsTrue(s.Defender.SwapKnights(0));
    }

    [TestMethod]
    public void TheCampaignUnlocksOnePrincipleAfterTheOther()
    {
        foreach (int number in new[] { 6, 7, 8, 9, 10, 11, 12 })
        {
            var info = GameInfo.GetMission((uint)number - 1);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            int[] steps = [Game.Lessons.Bridges, Game.Lessons.SitePriority, Game.Lessons.MinePause,
                Game.Lessons.SwapKnights, Game.Lessons.Recruiting, Game.Lessons.BlockGoods];
            Assert.AreEqual(number - 6, steps.Count(game.Unlocked), $"mission {number}");
            // Knights change places first where an enemy castle has to be taken.
            if (number is 9 or 10)
                Assert.AreEqual(number == 10, GameInfo.MissionGoals(number - 1).Any(g => g.Key is "CastleTaken" or "Castles"));
            game.Close();
        }
        Assert.IsTrue(new Scenario().Game.Unlocked(Game.Lessons.BlockGoods), "A free game has everything.");
    }
}
