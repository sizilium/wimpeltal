using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static Game FanGame(uint skill, bool enabled)
    {
        var seed = new Wimpeltal.Random(Scenario.Seed);
        var fan = PlayerInfo.Create(0, PlayerFace.KingRolph, skill, 40);
        fan.SelectedCharacter = PlayerFace.TribockFan;
        var info = new GameInfo(seed, 3, [fan, PlayerInfo.Create(1, PlayerFace.HomenDoublehorn, 40, 40)])
            { CustomTribock = enabled };
        return info.Instantiate(null, null, seed);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(16, 1, true)]
    [DataRow(26, 2, true)]
    [DataRow(40, 3, true)]
    [DataRow(40, 3, false)]
    public void TribockFanSavesStrategySeparatelyFromPortrait(int skill, int stocks, bool enabled)
    {
        var game = FanGame((uint)skill, enabled);
        try
        {
            game.SetSpeed(10);
            while (game.GameTime < 150) game.Update();
            var copy = ReloadGame(game);
            try
            {
                var lord = copy.GetPlayer(0);
                Assert.AreEqual(PlayerFace.KingRolph, lord.Face);
                Assert.AreEqual(PlayerFace.TribockFan, lord.StrategyFace);
                Assert.AreEqual(enabled, lord.AI.SiegePlanner);
                Assert.AreEqual(stocks, lord.AI.SiegeStocks);
                Assert.AreEqual(enabled ? 1 : 0, lord.AI.ConstructionMaterialFocus);
                Assert.AreEqual(1, lord.AI.MilitarySkill);
                Assert.AreEqual(1, lord.AI.Aggressivity);
            }
            finally { copy.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void TribockFanBuildsEconomyBeforeOrderingSeveralEngines()
    {
        var game = FanGame(40, true);
        try
        {
            var lord = game.GetPlayer(0);
            game.SetSpeed(10);
            while (game.GameTime < 2400 && !game.Tribocks.Any(t => t.Owner == 0)) game.Update();
            Assert.IsTrue(game.Tribocks.Any(t => t.Owner == 0));
            Assert.IsTrue(lord.GetCompletedBuildingCount(Building.Type.Lumberjack) > 0);
            Assert.IsTrue(lord.GetCompletedBuildingCount(Building.Type.Sawmill) > 0);
            Assert.IsTrue(lord.GetCompletedBuildingCount(Building.Type.Stonecutter) > 0);
            while (game.GameTime < 6400 && game.WinningPlayer < 0 &&
                (!game.Depots.Any(d => d.Owner == 0) || game.Tribocks.Count(t => t.Owner == 0 && !t.Burning) < 2))
                game.Update();
            Assert.IsTrue(lord.GetCompletedBuildingCount(Building.Type.Fortress) >= 2);
            Assert.IsTrue(game.Depots.Any(d => d.Owner == 0 && d.Enabled));
            Assert.IsTrue(game.Tribocks.Count(t => t.Owner == 0 && !t.Burning) >= 2);
        }
        finally { game.Close(); }
    }
}
