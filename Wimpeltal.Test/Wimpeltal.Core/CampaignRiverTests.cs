using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class CampaignRiverTests
{
    [TestMethod]
    [DataRow(7)]
    [DataRow(15)]
    [DataRow(23)]
    public void SavedPreRiverCampaignKeepsItsOwnGoals(int number)
    {
        var info = LegacyCampaign.GetMission((uint)(number - 1));
        var game = info.Instantiate(null, null, new Random(info.RandomBase), rivers: false);
        game.LoadObjectives(3);
        try
        {
            using var stream = new MemoryStream();
            GameSave.Write(stream, game);
            stream.Position = 0;
            var loaded = HeadlessGame.Load(stream);
            try
            {
                Assert.IsEmpty(loaded.MissionRiver);
                CollectionAssert.AreEqual(GameInfo.Project(number - 1).Goals(), loaded.MissionGoals());
                Assert.AreEqual(MissionDataTests.MapHash(game.Map), MissionDataTests.MapHash(loaded.Map));
                if (number == 23)
                {
                    Assert.AreEqual(68u, loaded.MissionGoals().Single(g => g.Key == "Fish").Target);
                    Assert.AreEqual(42u, GameInfo.MissionGoals(22).Single(g => g.Key == "Fish").Target);
                }
                else Assert.AreNotEqual(GameInfo.GetMissionText((uint)(number - 1), MissionText.Briefing),
                    loaded.CampaignText(MissionText.Briefing));
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(4u)]
    [DataRow(6u)]
    public void EarlierFestivalSavesKeepTheShortCourse(uint revision)
    {
        var info = LegacyCampaign.GetMission(6);
        var game = new Game(null, null, new Random(info.RandomBase));
        try
        {
            var old = new CampaignRiver(58, 56, "1122333333");
            Assert.IsTrue(game.Init(info.MapSize, new Random(info.RandomBase), course: old));
            game.SetGameType((int)Game.GameType.Mission, 6);
            game.LoadObjectives(revision);
            game.InsertPlayer(0, 40, 20).InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            save.Position = 0;
            var restored = HeadlessGame.Load(save);
            try
            {
                CollectionAssert.AreEqual(old.Trace(restored.Map), restored.MissionRiver);
                CollectionAssert.AreEqual(GameInfo.MissionGoals(6, war: revision == 6), restored.MissionGoals());
                Assert.AreEqual(MissionDataTests.MapHash(game.Map), MissionDataTests.MapHash(restored.Map));
            }
            finally { restored.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void FestivalNeedsACompletedBridgeAndLosesItOnDemolition()
    {
        var info = GameInfo.GetMission(6);
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        try
        {
            var player = game.GetPlayer(0);
            // As soon as the settlement reaches the river, whose bank begins beyond the first fields.
            uint castle = game.Map.Geometry.Where(p => game.CanBuildCastle(p, player))
                .OrderBy(p => game.MissionRiver.Min(w => game.Map.Distance(p, w))).ThenBy(p => p).First();
            Assert.IsTrue(game.BuildCastle(castle, player));
            if (Environment.GetEnvironmentVariable("WIMPELTAL_BRIDGE_SCENES") is { } folder)
                Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder, "festival.save"), game));
            uint Progress(Game g) => g.MissionGoals().Single(goal => goal.Key == "RiverBridge").Current;
            foreach (uint water in game.MissionRiver)
            for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
            {
                uint bank = game.Map.Move(water, dir);
                if (!game.BridgeSite(bank, dir.Reverse(), player, out var end, out _)) continue;
                var road = game.FindApproach(bank, player);
                if (!game.BuildApproach(road, dir.Reverse(), end, player)) continue;
                Assert.AreEqual(0u, Progress(game));
                game.SetSpeed(10);
                for (int i = 0; i < 5000 && !game.Bridges.Single().Finished; ++i) game.Update();
                Assert.AreEqual(1u, Progress(game));
                using var stream = new MemoryStream();
                GameSave.Write(stream, game);
                stream.Position = 0;
                var loaded = HeadlessGame.Load(stream);
                try
                {
                    Assert.AreEqual(1u, Progress(loaded));
                    Assert.IsTrue(loaded.DemolishBridge(bank, dir.Reverse(), loaded.GetPlayer(0)));
                    Assert.AreEqual(0u, Progress(loaded));
                }
                finally { loaded.Close(); }
                return;
            }
            Assert.Fail("No bridge reachable from the starting area.");
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void MissionRiversAreNavigable()
    {
        for (uint n = 1; n <= GameInfo.GetMissionCount(); ++n)
        {
            var info = GameInfo.GetMission(n - 1);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            try
            {
                var map = game.Map;
                var river = game.MissionRiver;
                Assert.AreEqual(n is 7 or 11 or 13 or 15 or 17 or 21 or 23 or 24 or 27 or 29 or 31, river.Length > 0, $"Mission {n}");
                if (river.Length == 0) continue;
                Assert.AreEqual(river.Length, river.Distinct().Count(), $"Mission {n}");
                Assert.IsTrue(river.All(p => map.IsInWater(p)), $"Mission {n}");
                if (n == 7)
                {
                    Assert.AreEqual((int)map.Rows, river.Select(map.PositionRow).Distinct().Count());
                    Assert.IsTrue(river.Zip(river.Skip(1), (a,b) => map.Distance(a,b)).All(d => d == 1));
                    Assert.AreEqual(1, (int)map.Distance(river[^1], river[0]));
                }
                using var stream = new MemoryStream();
                GameSave.Write(stream, game);
                stream.Position = 0;
                var restored = HeadlessGame.Load(stream);
                try
                {
                    CollectionAssert.AreEqual(river, restored.MissionRiver);
                    CollectionAssert.AreEqual(game.MissionGoals(), restored.MissionGoals());
                    Assert.AreEqual(MissionDataTests.MapHash(map), MissionDataTests.MapHash(restored.Map));
                }
                finally { restored.Close(); }
                foreach (uint p in map.Geometry) map.SetOwner(p, 0);
                int sites = 0;
                foreach (uint water in river)
                for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
                {
                    uint bank = map.Move(water, dir);
                    if (game.BridgeSite(bank, dir.Reverse(), game.GetPlayer(0), out _, out _)) sites++;
                }
                Assert.IsTrue(sites >= 2, $"Mission {n}");
                Console.WriteLine($"{n} {river.Length} {sites}");
            }
            finally { game.Close(); }
        }
    }
}
