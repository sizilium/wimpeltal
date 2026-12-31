using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Localization;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class TribockMissionTests
{
    static Game Start()
    {
        var info = GameInfo.GetMission(GameInfo.TribockLevel);
        return info.Instantiate(null, null, new Random(info.RandomBase));
    }

    static void Snapshot(Game game, string name)
    {
        if (Environment.GetEnvironmentVariable("WIMPELTAL_TRIBOCK_LESSON") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        using var save = File.Create(Path.Combine(folder, name + ".save"));
        GameSave.Write(save, game);
    }

    static Game Restore(Game game)
    {
        using var stream = new MemoryStream();
        GameSave.Write(stream, game);
        stream.Position = 0;
        var restored = HeadlessGame.Load(stream);
        restored.Resume();
        return restored;
    }

    [TestMethod]
    public void ExtraLessonKeepsExistingNumbersAndUnlocks()
    {
        const int lesson = GameInfo.TribockMission;
        Assert.AreEqual(lesson, GameInfo.StepMission(12, 1));
        Assert.AreEqual(lesson, GameInfo.StepMission(13, -1));
        Assert.AreEqual(12, GameInfo.StepMission(lesson, -1));
        Assert.AreEqual(13, GameInfo.StepMission(lesson, 1));
        Assert.AreEqual(13, GameInfo.OpensAt(lesson));
        Assert.AreEqual(32u, GameInfo.GetMissionCount());
        var game = Start();
        try
        {
            Assert.IsTrue(game.IsTribockLesson && game.TrebuchetUnlocked);
            for (int level = 0; level < GameInfo.GetMissionCount(); ++level)
            {
                game.SetGameType((int)Game.GameType.Mission, level);
                Assert.IsFalse(game.IsTribockLesson);
                Assert.AreEqual(level >= 12, game.TrebuchetUnlocked);
            }
            game.SetGameType((int)Game.GameType.Tutorial, 0);
            Assert.IsFalse(game.TrebuchetUnlocked);
            game.SetGameType((int)Game.GameType.OnePlayer, 0);
            Assert.IsTrue(game.TrebuchetUnlocked);
            game.RulesV58 = false;
            Assert.IsFalse(game.TrebuchetUnlocked);
            Assert.IsFalse(game.SiegeOrder(game.GetPlayer(0), 0, game.Map.Position(26, 29), 0));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void RealConstructionAndFirstHitWinAcrossTheRiver()
    {
        var game = Start();
        try
        {
            var map = game.Map;
            uint site = map.Position(26, 29), flag = map.Position(27, 30), target = map.Position(36, 37);
            var player = game.GetPlayer(0);
            Assert.IsTrue(game.MissionRiver.Length > 0);
            Assert.IsTrue(game.MissionRiver.Any(p => map.IsInWater(p) && map.Distance(p, site) + map.Distance(p, target) == map.Distance(site, target)));
            Assert.IsFalse(game.GetPlayer(1).AI.CanAttack);
            Assert.AreEqual(1u, player.GetCompletedBuildingCount(Building.Type.Fortress));
            var fortress = game.GetPlayerBuildings(player).Single(b => b.BuildingType == Building.Type.Fortress);
            Assert.IsTrue(game.LandSupply(player, game.GetFlag(fortress.FlagIndex)));
            Assert.IsTrue(game.CanBuildTribock(player, site) && game.CanDepot(player, flag));
            Snapshot(game, "Demo");
            game.RecordTribockHit(1);
            Assert.AreEqual(new MissionGoal("TribockHit", 0, 1), game.MissionGoals().Single());
            Assert.IsTrue(game.SiegeOrder(player, 0, site, 0));
            var wagon = game.Tribocks.Single();
            Assert.IsFalse(game.CanAddTribock(player));
            Assert.AreEqual(TribockAdvice.Yard, TribockAdvice.Stage(game, player));
            for (int i = 0; i < 50000 && (!wagon.Built || wagon.Stones < 1 || wagon.Guards < 2); ++i) game.Update();
            Console.WriteLine($"Completed at {wagon.FinishedAt}, ready at {game.GameTime}, stones {wagon.Stones}, guards {wagon.Guards}");
            Assert.IsTrue(wagon.Built && wagon.Stones >= 1 && wagon.Guards >= 2 && wagon.CanFireAt(target));
            Assert.AreEqual(1, TribockAdvice.Stage(game, player));
            Snapshot(game, "Ready");
            Assert.IsTrue(game.SiegeOrder(player, 3, wagon.Index, target));
            Assert.IsTrue(game.GetPlayer(1).UnderAttackForAdvice());
            for (int i = 0; i < 5000 && game.FirstTribockShots[0] == 0; ++i) game.Update();
            Assert.AreEqual(2, TribockAdvice.Stage(game, player));
            Assert.AreEqual(-1, game.WinningPlayer);
            Assert.AreEqual(0u, game.MissionGoals().Single().Current);
            for (int i = 0; i < 500 && game.WinningPlayer < 0; ++i) game.Update();
            Console.WriteLine($"Released at {game.FirstTribockShots[0]}, won at {game.GameTime}");
            Assert.AreEqual(0, game.WinningPlayer);
            Assert.AreEqual(1, game.GetBuildingAtPosition(target).SiegeDamage);
            Assert.AreEqual(1u, game.MissionGoals().Single().Current);
            Snapshot(game, "Won");
            var loaded = Restore(game);
            try
            {
                Assert.IsTrue(loaded.IsTribockLesson);
                Assert.AreEqual(0, loaded.WinningPlayer);
                Assert.AreEqual(1u, loaded.MissionGoals().Single().Current);
                CollectionAssert.AreEqual(game.MissionRiver, loaded.MissionRiver);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void WarningTracksOnlyTheTrappedYardAndSurvivesReload()
    {
        var game = Start();
        try
        {
            var player = game.GetPlayer(0);
            // The mission's suggested yard can fire straight across the river.
            // For this test put the siege works farther back, beyond firing range.
            var road = new Road();
            road.Start(game.Map.Position(23, 30));
            road.Extend(game.Map, Direction.DownRight);
            for (int i = 0; i < 4; i++) road.Extend(game.Map, Direction.Down);
            road.Extend(game.Map, Direction.Left);
            Assert.IsTrue(game.BuildFlag(road.EndPosition, player) && game.BuildRoad(road, player));
            var site = game.Map.Position(22, 34);
            Assert.IsTrue(game.SiegeOrder(player, 0, site, 0));
            var id = game.Tribocks.Single().Index;
            var clock = game.LocalTribockAdvice;
            Assert.IsNull(clock.Check(game, player, TribockAdvice.Yard, 0));
            foreach (var tile in game.Map.Geometry)
                if (game.Map.Distance(site, tile) == 2 && game.Map.GetObject(tile) == Map.Object.None)
                    game.Map.SetObject(tile, Map.Object.Stone0, -1);
            var warning = clock.Check(game, player, TribockAdvice.Yard, 0);
            Assert.AreEqual("tribockTrapped", warning?.Key);
            Assert.AreEqual(site, warning.Value.Position);
            Assert.AreEqual(id, warning.Value.Subject);
            Assert.IsNull(clock.Check(game, game.GetPlayer(1), TribockAdvice.Yard, 0));
            clock.Warned(id);
            Assert.IsNull(clock.Check(game, player, TribockAdvice.Yard, 0));
            Assert.AreEqual(warning, clock.Check(game, player, TribockAdvice.Yard, 0, id));
            var restored = Restore(game);
            game.Close();
            game = restored;
            player = game.GetPlayer(0);
            clock = game.LocalTribockAdvice;
            Assert.IsNull(clock.Check(game, player, TribockAdvice.Yard, 0));
            Assert.AreEqual(id, game.Tribocks.Single().Index);
            Assert.IsTrue(game.TribockTrapped(game.Tribocks.Single()));
            Assert.IsTrue(game.TrebuchetUnlocked && game.TakesOrders(player));
            Assert.IsFalse(game.IsPaused || player.UnderAttackForAdvice());
            Assert.AreEqual(warning, clock.Check(game, player, TribockAdvice.Yard, 0, id));
            Assert.IsTrue(game.SiegeOrder(player, 8, id, 1));
            Assert.IsNull(clock.Check(game, player, TribockAdvice.Yard, 0, id));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void AdviceWaitsForVisibleTimeAndOnlyDepotRequiresAnActualShot()
    {
        var game = Start();
        try
        {
            var player = game.GetPlayer(0);
            var site = game.Map.Position(26, 29);
            Assert.IsTrue(game.SiegeOrder(player, 0, site, 0));
            for (int i = 0; i < 50000 && !game.Tribocks.Single().Built; ++i) game.Update();
            Assert.AreEqual(1, TribockAdvice.Stage(game, player));
            var clock = game.LocalTribockAdvice;
            game.Pause();
            for (int i = 0; i < 100; ++i) Assert.IsNull(clock.Check(game, player, 1, 500));
            game.Resume();
            for (int i = 0; i < 12; ++i) Assert.IsNull(clock.Check(game, player, 1, 500));
            var loaded = Restore(game);
            game.Close();
            game = loaded;
            player = game.GetPlayer(0);
            clock = game.LocalTribockAdvice;
            for (int i = 0; i < 11; ++i) Assert.IsNull(clock.Check(game, player, 1, 500));
            var cart = game.Tribocks.Single();
            Assert.IsFalse(cart.HasOperators && cart.Stones > 0);
            Assert.AreEqual("tribockTip", clock.Check(game, player, 1, 500)?.Key);
            for (int i = 0; i < 50000 && (cart.Guards < 2 || cart.Stones < 1); ++i) game.Update();
            Assert.AreEqual("tribockTip", clock.Check(game, player, 1, 500)?.Key);
            Assert.IsNull(clock.Check(game, player, 2, 500));
            game.FirstTribockShots[0] = game.GameTime;
            Assert.AreEqual("tribockTip", clock.Check(game, player, 1, 500)?.Key, "An unseen introduction remains available even after firing.");
            Assert.AreEqual(1, game.Depots.RemoveAll(d => d.Owner == 0), "The yard opened a depot at its flag.");
            for (int i = 0; i < 359; ++i) Assert.IsNull(clock.Check(game, player, 2, 500));
            var hint = clock.Check(game, player, 2, 500);
            Assert.AreEqual("depotTip", hint?.Key);
            Assert.AreEqual(game.Map.Position(27, 30), hint.Value.Position);
            Assert.IsTrue(game.SiegeOrder(player, 11, hint.Value.Position, 0));
            Assert.IsNull(clock.Check(game, player, 2, 500));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void AllThirteenLanguagesHaveTheLessonAndTribockAdvice()
    {
        var previous = Strings.Culture;
        try
        {
            foreach (var lang in "de en fr it es nl pt pl tr sv zh hi ar".Split(' '))
            {
                Strings.Culture = CultureInfo.GetCultureInfo(lang);
                var briefing = GameInfo.GetMissionText(GameInfo.TribockLevel, MissionText.Briefing);
                Assert.IsTrue(briefing.Contains("Frollin") && briefing.Length <= MissionDataTests.BriefingLimit, lang);
                Assert.IsTrue(GameInfo.GetMissionText(GameInfo.TribockLevel, MissionText.Subtitle).Length is > 0 and <= MissionDataTests.SubtitleLimit, lang);
                Assert.IsTrue(GameInfo.GetMissionText(GameInfo.TribockLevel, MissionText.Epilogue).Length is > 0 and <= MissionDataTests.EpilogueLimit, lang);
                Assert.IsFalse(string.IsNullOrWhiteSpace(GameInfo.MissionGoalText("TribockHit")), lang);
                foreach (string key in new[] { "Advisor_tribockTip", "Advisor_depotTip", "Advisor_tribockTrapped" })
                    Assert.IsFalse(string.IsNullOrWhiteSpace(Strings.ResourceManager.GetString(key, Strings.Culture)), lang);
            }
        }
        finally { Strings.Culture = previous; }
    }
}
