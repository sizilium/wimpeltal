using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static Scenario VictoryScene(VictoryCondition condition)
    {
        var scene = new Scenario();
        scene.Game.CustomVictory = condition;
        Assert.IsTrue(scene.Game.BuildCastle(scene.Map.Position(48, 48), scene.Invader));
        scene.Advance(120, () => scene.Game.StandingCastle(scene.Invader).IsDone);
        Assert.IsTrue(scene.Game.StandingCastle(scene.Invader).IsDone);
        return scene;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CustomVictoryRematchesKeepTheChosenMapAndOpponent()
    {
        var info = new GameInfo(new Wimpeltal.Random(Scenario.Seed), 3,
            [PlayerInfo.Create(0, PlayerFace.You, 40, 20), PlayerInfo.Create(1, PlayerFace.LadyAmalie, 22, 17)])
        { Rivers = RiverAmount.Many, CustomVictory = VictoryCondition.AllMilitary };
        info.GetPlayer(1).SelectedCharacter = PlayerFace.None;
        var preset = info.CopyCustomSetup();
        info.GetPlayer(1).Supplies = 0;
        info.CustomVictory = VictoryCondition.Castle;
        for (int i = 0; i < 2; ++i)
        {
            var again = preset.CopyCustomSetup();
            Assert.AreEqual(Scenario.Seed, again.Seed);
            Assert.AreEqual(3u, again.MapSize);
            Assert.AreEqual(RiverAmount.Many, again.Rivers);
            var game = again.Instantiate(null, null, new Wimpeltal.Random(Scenario.Seed));
            try
            {
                Assert.IsTrue(game.AllMilitaryVictory);
                var rival = game.GetPlayer(1);
                Assert.AreEqual(PlayerFace.LadyAmalie, rival.Face);
                Assert.AreEqual(PlayerFace.None, rival.StrategyFace);
                Assert.AreEqual(22u, rival.GetPlayerInfo().Intelligence);
                Assert.AreEqual(17u, rival.GetPlayerInfo().Supplies);
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CustomVictoryDefaultsToCastleAndKeepsTheChoiceOnReload()
    {
        var info = UI.GameInitBox.NewCustomGame();
        Assert.AreEqual(VictoryCondition.Castle, info.CustomVictory);
        info.CustomVictory = VictoryCondition.AllMilitary;
        var game = info.Instantiate(null, null, new Wimpeltal.Random(Scenario.Seed));
        try
        {
            Assert.IsTrue(game.AllMilitaryVictory);
            var restored = ReloadGame(game);
            try { Assert.IsTrue(restored.AllMilitaryVictory); }
            finally { restored.Close(); }
        }
        finally { game.Close(); }
        var scene = VictoryScene(VictoryCondition.Castle);
        var post = scene.AddTower(31, 24, 1);
        scene.Game.UpdateLandOwnership(post.Position);
        scene.Game.OccupyEnemyBuilding(scene.Castle, scene.Invader.Index);
        Assert.IsFalse(post.IsBurning);
        Assert.IsTrue(scene.Game.IsRealmEliminated(scene.Defender));
        Assert.IsFalse(scene.Game.TakesOrders(scene.Defender));
        Assert.AreEqual(1, scene.Game.WinningPlayer);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Hut, true)]
    [DataRow((int)Building.Type.Tower, false)]
    [DataRow((int)Building.Type.Fortress, true)]
    public void CustomVictoryLastPostSurvivesCastleLossAndReload(int building, bool capture)
    {
        var type = (Building.Type)building;
        var scene = VictoryScene(VictoryCondition.AllMilitary);
        var game = scene.Game;
        var post = scene.AddTower(31, 24, 1, type);
        game.UpdateLandOwnership(post.Position);
        game.OccupyEnemyBuilding(scene.Castle, scene.Invader.Index);
        Assert.IsTrue(scene.Castle.IsBurning);
        Assert.IsFalse(post.IsBurning);
        Assert.IsFalse(game.IsDefeatPending(scene.Defender));
        Assert.IsFalse(game.IsRealmEliminated(scene.Defender));
        Assert.IsTrue(game.TakesOrders(scene.Defender));
        Assert.AreEqual(post.Position, scene.Defender.HomePosition);
        Assert.AreEqual(-1, game.WinningPlayer);
        scene.Advance(190);
        Assert.AreEqual(-1, game.WinningPlayer);
        var restored = ReloadGame(game);
        try
        {
            var defender = restored.GetPlayer(0);
            var last = restored.GetBuildingAtPosition(post.Position);
            Assert.AreEqual(-1, restored.WinningPlayer);
            Assert.IsTrue(restored.AllMilitaryVictory);
            Assert.IsFalse(restored.IsRealmEliminated(defender));
            Assert.IsTrue(restored.TakesOrders(defender));
            Assert.AreEqual(post.Position, defender.HomePosition);
            Assert.AreEqual(40, restored.CaptureValue(restored.GetPlayer(1), last));
            if (capture) restored.OccupyEnemyBuilding(last, 1);
            else Assert.IsTrue(restored.DemolishBuilding(last.Position, defender));
            Assert.IsTrue(restored.IsRealmEliminated(defender));
            Assert.IsFalse(restored.TakesOrders(defender));
            Assert.AreEqual(1, restored.WinningPlayer);
            Assert.IsTrue(restored.IsGameEndPending);
            var decided = ReloadGame(restored);
            try { Assert.AreEqual(1, decided.WinningPlayer); }
            finally { decided.Close(); }
        }
        finally { restored.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void CustomVictoryWaitsForAllFounders(bool all)
    {
        var scene = VictoryScene(all ? VictoryCondition.AllMilitary : VictoryCondition.Castle);
        var game = scene.Game;
        var late = game.InsertPlayer(2, 0, 0);
        late.InitView(PlayerInfo.PlayerColors[2], PlayerFace.You);
        game.InitKnights();
        game.OccupyEnemyBuilding(scene.Castle, scene.Invader.Index);
        Assert.IsFalse(game.IsRealmEliminated(late));
        Assert.IsTrue(game.IsDefeatPending(scene.Defender));
        Assert.AreEqual(-1, game.WinningPlayer);
        Assert.IsTrue(game.BuildCastle(scene.Map.Position(12, 48), late));
        scene.Advance(120);
        Assert.AreEqual(-1, game.WinningPlayer);
        game.OccupyEnemyBuilding(game.StandingCastle(late), scene.Invader.Index);
        Assert.AreEqual(1, game.WinningPlayer);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CustomVictoryCanWinFromTheLastHutAgainstTheLastCastle()
    {
        var scene = VictoryScene(VictoryCondition.AllMilitary);
        var game = scene.Game;
        var hut = scene.AddTower(31, 24, 1, Building.Type.Hut);
        game.UpdateLandOwnership(hut.Position);
        game.OccupyEnemyBuilding(scene.Castle, scene.Invader.Index);
        Assert.AreEqual(-1, game.WinningPlayer);
        game.OccupyEnemyBuilding(game.StandingCastle(scene.Invader), scene.Defender.Index);
        Assert.AreEqual(0, game.WinningPlayer);
        Assert.IsTrue(game.HasWon(scene.Defender));
        Assert.IsTrue(game.IsRealmEliminated(scene.Invader));
        Assert.IsTrue(game.TakesOrders(scene.Defender));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CustomVictoryAppliesToCoopButNotMissions()
    {
        foreach (var info in new[] { GameInfo.GetMission(0), UI.GameInitBox.NewCustomGame() })
        {
            info.CustomVictory = VictoryCondition.AllMilitary;
            var game = info.Instantiate(null, null, new Wimpeltal.Random(Scenario.Seed),
                coop: info.GameType == (int)Game.GameType.OnePlayer);
            try
            {
                if (game.IsCoop) Assert.AreEqual(VictoryCondition.AllMilitary, game.CustomVictory);
                else Assert.IsNull(game.CustomVictory);
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CustomVictoryDoesNotCountConstructionOrUnoccupiedPosts()
    {
        var scene = VictoryScene(VictoryCondition.AllMilitary);
        var game = scene.Game;
        Assert.IsFalse(game.HoldsRealm(scene.PlaceReady(30, 24, Building.Type.Fortress)));
        Assert.IsFalse(game.HoldsRealm(game.PlaceBuilding(scene.Map.Position(35, 24), Building.Type.Hut, scene.Defender)));
        game.OccupyEnemyBuilding(scene.Castle, scene.Invader.Index);
        Assert.AreEqual(1, game.WinningPlayer);
    }
}
