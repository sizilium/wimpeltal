using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class AIStoneSupplyTests
{
    [TestMethod, TestCategory("MissionEconomy")]
    [DataRow(1)]
    [DataRow(3)] // Control with a working local quarry before the fix.
    [DataRow(16)]
    [DataRow(18)]
    [DataRow(20)]
    public void FirstRivalProducesStoneInTheOpeningHalfHour(int number)
    {
        // Keep the original 2.3.59 supplies so campaign balancing cannot mask a site search failure.
        var info = GameInfo.GetMission((uint)number - 1);
        info.GetPlayer(0).SetCharacter(PlayerFace.KingRolph);
        info.GetPlayer(0).Supplies = (uint)(40 - (number - 1) / 2);
        foreach (var rival in info.Players.Skip(1)) rival.Supplies = (uint)number + 9;
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        try
        {
            var map = game.Map;
            var blue = game.GetPlayer(0);
            var player = game.GetPlayer(1);
            var start = Enumerable.Range(0, 37).Select(i => map.PositionAddSpirally(0, (uint)i))
                .First(pos => game.CanBuildCastle(pos, blue));
            Assert.IsTrue(game.BuildCastle(start, blue));
            for (int n = 0; n < 90000 && game.GameTime < 1800; n++)
                game.Update();
            Assert.AreEqual(1800u, game.GameTime);
            Assert.IsTrue(player.HasCastle);
            Assert.IsTrue(Game.HistorySum(player, Resource.Type.Stone) > 0,
                $"Mission {number}, {player.Face} produced no stone in 30 minutes.");
        }
        finally { game.Close(); }
    }
}
