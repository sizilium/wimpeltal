using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SetupCharacterIsIndependentFromPortraitAndSurvivesReload()
    {
        var seed = new Wimpeltal.Random("8667715887436237");
        var first = PlayerInfo.Create(1, PlayerFace.LadyAmalie, 20, 12);
        var second = PlayerInfo.Create(2, PlayerFace.HomenDoublehorn, 40, 35);
        var info = new GameInfo(seed, 3, [PlayerInfo.Create(0, PlayerFace.You, 40, 20), first, second]);
        Assert.IsFalse(info.SelectOpponent(0, PlayerFace.Balduin));
        Assert.IsFalse(info.SelectOpponent(3, PlayerFace.None));
        Assert.IsFalse(info.SelectOpponent(1, PlayerFace.Friend));
        Assert.IsTrue(info.SelectOpponent(1, PlayerFace.None));
        Assert.IsTrue(info.SelectOpponent(2, PlayerFace.None));
        Assert.IsTrue(info.SelectOpponent(1, PlayerFace.HomenDoublehorn));
        Assert.IsTrue(info.SelectOpponent(2, PlayerFace.HomenDoublehorn));
        Assert.AreEqual(PlayerFace.LadyAmalie, first.Face);
        Assert.AreEqual(PlayerFace.HomenDoublehorn, second.Face);
        Assert.AreEqual(first.Strategy, second.Strategy);
        Assert.IsTrue(info.SelectOpponent(2, PlayerFace.None));
        first.SetCharacter(PlayerFace.Frollin);
        second.SetCharacter(PlayerFace.Balduin);
        Assert.AreEqual(PlayerFace.HomenDoublehorn, first.Strategy);
        Assert.AreEqual(PlayerFace.None, second.Strategy);
        Assert.AreEqual(12u, first.Supplies);
        Assert.AreEqual(40u, second.Intelligence);
        var game = info.CopyCustomSetup().Instantiate(null, null, new Wimpeltal.Random(seed));
        try
        {
            for (int run = 0; run < 2; run++)
            {
                var named = game.GetPlayer(1);
                var general = game.GetPlayer(2);
                Assert.AreEqual(PlayerFace.HomenDoublehorn, named.StrategyFace);
                Assert.AreEqual(PlayerFace.Frollin, named.Face);
                Assert.AreEqual(PlayerFace.Balduin, general.Face);
                Assert.AreEqual(PlayerFace.None, general.StrategyFace);
                Assert.AreEqual(30, RivalStrategy.AttackChance(general, 30));
                Assert.AreEqual(40, RivalStrategy.AttackChance(named, 30));
                Assert.AreEqual(1, general.AI.MilitarySkill);
                Assert.AreEqual(1, general.AI.Aggressivity);
                if (run == 0)
                {
                    var loaded = ReloadGame(game);
                    game.Close();
                    game = loaded;
                }
            }
        }
        finally { game.Close(); }
    }
}
