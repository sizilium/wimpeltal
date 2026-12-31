using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleCountsOnlyTheKnightsAndArchersInside()
    {
        var scene = new Scenario();
        try
        {
            var game = scene.Game;
            var guard = scene.AddCastleGarrison(3);
            var post = scene.AddTower(36, 24, 1, Building.Type.Hut);
            int Inside()
            {
                var ranks = new int[5];
                scene.Castle.CountKnightsHere(ranks);
                return ranks.Sum();
            }
            int idle = game.Serfs.Count(s => s.IsKnight && s.Player == 0 && s.SerfState == Serf.State.IdleInStock);
            int realm = game.Serfs.Count(s => s.IsKnight && s.Player == 0);
            Assert.AreEqual((int)scene.Defender.CastleKnights + idle, Inside());
            Assert.IsTrue(Inside() >= guard.Length && Inside() < realm);

            ArmCastle(scene, 2);
            var here = new int[3];
            scene.Castle.CountArchersHere(here);
            Assert.AreEqual(2, here.Sum());
            // An archer following a knight has left the castle.
            var knight = game.Serfs.First(s => s.IsKnight && s.Player == 0 && s.SerfState == Serf.State.DefendingHut);
            Assert.IsTrue(scene.Castle.AllArchers[0].Follow(knight));
            scene.Advance(1);
            here = new int[3];
            scene.Castle.CountArchersHere(here);
            Assert.AreEqual(scene.Castle.AllArchers.Count(a => a.AtHome), here.Sum());
        }
        finally { scene.Game.Close(); }
    }
}
