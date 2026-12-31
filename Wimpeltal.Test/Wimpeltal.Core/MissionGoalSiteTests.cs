using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class MissionGoalSiteTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(14)]
    [DataRow(21)]
    [DataRow(31)]
    public void RequiredBuildingCanStartWithoutIdealNeighboursButNeedsALandRoute(int mission)
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        try
        {
            var player = game.InsertPlayer(0, 40, 40);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            game.SetGameType((int)Game.GameType.Mission, mission - 1);
            game.StartMissionGoals();
            Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
            var ai = new AI(player, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 40));
            var type = game.Project.Type;
            Assert.IsTrue(game.CanFoundMonument(player.Index, type));
            Assert.IsFalse(AIStateCheckNeededBuilding.HasTrainingPair(game, player));

            var site = AIStateBuildBuilding.FindMonumentSite(ai, game, player, type, Global.INVALID_MAPPOS, 0);
            Assert.AreNotEqual(Global.INVALID_MAPPOS, site);
            var castle = game.GetFlagForBuildingAtPosition(player.CastlePosition);
            castle.SetAcceptsSerfs(false);
            Assert.AreEqual(Global.INVALID_MAPPOS,
                AIStateBuildBuilding.FindMonumentSite(ai, game, player, type, site, 1));
            castle.SetAcceptsSerfs(true);
            Assert.AreEqual(site, AIStateBuildBuilding.FindMonumentSite(ai, game, player, type, site, 1));
            Assert.IsTrue(game.BuildBuilding(site, type, player));
            Assert.IsTrue(game.GetBuildingAtPosition(site).IsMonument);
            Assert.IsFalse(game.CanFoundMonument(player.Index, type));
        }
        finally { game.Close(); }
    }
}
