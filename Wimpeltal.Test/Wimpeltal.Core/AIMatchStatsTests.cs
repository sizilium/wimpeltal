using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class AIMatchStatsTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ContestedCastleCreditsTheOccupierInsteadOfTheLastAttacker()
    {
        var game = HeadlessGame.Create("8667715887436237", 4, 3);
        try
        {
            var stats = AIMatchStats.Enable(game);
            var defender = game.GetPlayer(2);
            while (!defender.HasCastle && game.GameTime < 300)
                game.Update();
            Assert.IsTrue(defender.HasCastle);
            var castle = game.GetBuildingAtPosition(defender.CastlePosition);
            int bucket = AIMatchStats.StoreBucket(AIMatchStats.CastleStoreKnights(game, castle));
            AIMatchStats.AttackIssued(game, game.GetPlayer(0), castle);
            AIMatchStats.AttackIssued(game, game.GetPlayer(1), castle);
            game.OccupyEnemyBuilding(castle, 0);
            stats.Observe(game);
            stats.Observe(game);
            Assert.AreEqual(1, stats.For(0).CastleConquests);
            Assert.AreEqual(1, stats.For(0).CastleConquestsByStore[bucket]);
            Assert.AreEqual(1, stats.For(0).Conquests);
            Assert.AreEqual(0, stats.For(1).Conquests);
        }
        finally { game.Close(); }
    }
}
