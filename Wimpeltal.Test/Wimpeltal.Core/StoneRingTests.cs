using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class StoneRingTests
{
    static Game Start()
    {
        var info = GameInfo.GetMission(GameInfo.StoneRingLevel);
        return info.Instantiate(null, null, new Random(info.RandomBase));
    }

    static Game Reload(Game game)
    {
        using var stream = new MemoryStream();
        GameSave.Write(stream, game);
        stream.Position = 0;
        var loaded = HeadlessGame.Load(stream);
        loaded.Resume();
        return loaded;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OldFinaleAndSideLessonKeepTheirIdentity()
    {
        Assert.AreEqual(32, GameInfo.StepMission(31, 1));
        Assert.AreEqual(32, GameInfo.StepMission(32, 1));
        Assert.AreEqual(31, GameInfo.StepMission(32, -1));
        Assert.AreEqual(GameInfo.TribockMission, GameInfo.StepMission(13, -1));
        Assert.IsFalse(GameInfo.IsMission(33));
        var previous = GameInfo.GetMission(30);
        var game = previous.Instantiate(null, null, new Random(previous.RandomBase));
        try
        {
            var loaded = Reload(game);
            try
            {
                Assert.AreEqual(30, loaded.MissionLevel);
                Assert.AreEqual(5, loaded.Project.Monuments().Count());
                CollectionAssert.AreEqual(game.MissionGoals(), loaded.MissionGoals());
                CollectionAssert.AreEqual(game.MissionRiver, loaded.MissionRiver);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SiegeStrategyAndTheLastGarrisonSurviveReload()
    {
        var game = Start();
        try
        {
            var human = game.GetPlayer(0);
            var enemy = game.GetPlayer(1);
            Assert.IsFalse(human.IsAI);
            Assert.IsTrue(human.HasCastle && enemy.HasCastle);
            Assert.IsTrue(game.TrebuchetUnlocked);
            Assert.IsEmpty(game.MissionRiver);
            Assert.AreEqual(22, game.Map.Distance(human.CastlePosition, enemy.CastlePosition));
            foreach (var player in game.Players)
            {
                Assert.IsTrue(game.GetResourceAmountInInventories(player, Resource.Type.Stone) >= 60);
                Assert.IsTrue(game.Map.Geometry.Count(p => game.Map.Distance(player.CastlePosition, p) <= 6 &&
                    game.Map.GetObject(p) is >= Map.Object.Stone0 and <= Map.Object.Stone7) >= 5);
            }
            Assert.IsNull(game.Project);
            Assert.IsTrue(game.MissionGoals() is [{ Key: "Castles", Target: 1 }, { Key: "Strongholds" }]);
            game.SetSpeed(10);
            static Building Post(Game g) => g.GetPlayerBuildings(g.GetPlayer(1))
                .FirstOrDefault(b => b.IsDone && b.IsMilitary(false) && !b.IsBurning && b.KnightCount > 0);
            for (int i = 0; i < 80000 && Post(game) == null; ++i) game.Update();
            Assert.IsNotNull(Post(game));
            var loaded = Reload(game);
            try
            {
                var rival = loaded.GetPlayer(1);
                Assert.AreEqual(PlayerFace.Frollin, rival.Face);
                Assert.AreEqual(PlayerFace.TribockFan, rival.AI.Character);
                Assert.IsTrue(rival.AI.EarlySiegeMission);
                CollectionAssert.AreEqual(game.MissionGoals(), loaded.MissionGoals());
                loaded.OccupyEnemyBuilding(loaded.StandingCastle(rival), 0);
                for (int i = 0; i < 200; ++i) loaded.Update();
                Assert.AreEqual(-1, loaded.WinningPlayer);
                Assert.IsTrue(loaded.MissionGoals() is [{ Current: 1 }, { Current: 0 }]);
                while (Post(loaded) is { } post) loaded.OccupyEnemyBuilding(post, 0);
                if (Environment.GetEnvironmentVariable("WIMPELTAL_RING_END") is { Length: > 0 } folder)
                {
                    Directory.CreateDirectory(folder);
                    using var file = File.Create(Path.Combine(folder, "Victory.save"));
                    GameSave.Write(file, loaded);
                }
                for (int i = 0; i < 200 && loaded.WinningPlayer < 0; ++i) loaded.Update();
                Assert.AreEqual(0, loaded.WinningPlayer);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("MissionSweep")]
    public void UnopposedSiegeReachesTheCastle()
    {
        var game = Start();
        try
        {
            var report = Environment.GetEnvironmentVariable("WIMPELTAL_RING");
            var p = game.GetPlayer(1);
            game.SetSpeed(10);
            using var log = string.IsNullOrWhiteSpace(report) ? null : File.CreateText(report);
            for (int minute = 0; minute <= 135; ++minute)
            {
                for (int i = 0; i < 6000 && game.GameTime < minute * 60 && game.WinningPlayer < 0; ++i)
                    game.Update();
                if (log != null)
                {
                    string positions = string.Join(", ", game.Tribocks.Select(t =>
                        $"{t.Index} {t.Phase} ({game.Map.PositionColumn(t.Position)},{game.Map.PositionRow(t.Position)}) {t.Stones}"));
                    log.WriteLine($"{minute} stone={game.GetResourceAmountInInventories(p, Resource.Type.Stone)} firstShot={game.FirstTribockShots[1]} winner={game.WinningPlayer} {positions}");
                }
                if (game.WinningPlayer >= 0) break;
            }
            Assert.IsTrue(game.FirstTribockShots[1] > 0);
            Assert.AreEqual(1, game.WinningPlayer);
        }
        finally { game.Close(); }
    }
}
