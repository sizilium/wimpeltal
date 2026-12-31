using Wimpeltal.AIStates;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    // Balancing rules for AI attacks (package B2, 2.3.77). Measurements: umsetzung-2.3.77\balancing\runde-*.
    [TestClass]
    public class AIAttackBalanceTests
    {
        // Round 1 doubled the chance per attack check; the first attack minute must stay where it was.
        [TestMethod]
        [DataRow(PlayerFace.LadyAmalie, 10, 60)]
        [DataRow(PlayerFace.KingRolph, 18, 56)]
        [DataRow(PlayerFace.HomenDoublehorn, 18, 48)]
        [DataRow(PlayerFace.Sollok, 18, 40)]
        public void AttackChanceIsDoubledButTheGateMinuteIsUnchanged(PlayerFace face, int percent, int gateMinute)
        {
            var ai = CreateAI(face, 40);
            Assert.AreEqual(percent, AIStateIdle.AttackChancePercent(ai));
            Assert.AreEqual(gateMinute, AIStateIdle.AttackGateMinute(ai));
        }

        internal static AI CreateAI(PlayerFace face, uint intelligence)
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map);
            var player = game.InsertPlayer(0, 0, 0);
            game.InsertPlayer(1, 0, 0);
            return new AI(player, PlayerInfo.Create(0, face, intelligence, 40));
        }
    }
}
