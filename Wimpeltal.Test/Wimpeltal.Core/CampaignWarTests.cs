using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class CampaignWarTests
{
    static readonly string[] WarKeys = ["Captured", "CastleTaken", "Castles", "Strongholds"];

    [TestMethod]
    public void ConquestsGrowWithTheCampaign()
    {
        for (int level = 0; level < GameInfo.GetMissionCount(); ++level)
        {
            string expected = level switch { < 5 => "", < 9 => "Captured", < 24 => "CastleTaken", _ => "Castles,Strongholds" };
            var goals = GameInfo.MissionGoals(level);
            Assert.AreEqual(expected, string.Join(',', goals.Select(g => g.Key).Where(WarKeys.Contains)), $"Mission {level + 1}");
            Assert.IsFalse(GameInfo.MissionGoals(level, war: false).Any(g => WarKeys.Contains(g.Key)));
            if (level >= 5) Assert.IsFalse(goals.Any(g => g.Key == "Posts"));
            if (level >= 24) Assert.AreEqual(GameInfo.GetMission((uint)level).PlayerCount - 1, goals.Single(g => g.Key == "Castles").Target);
        }
    }

    static Game Start(int number)
    {
        var info = GameInfo.GetMission((uint)number - 1);
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        var human = game.GetPlayer(0);
        Assert.IsTrue(game.BuildCastle(game.Map.Geometry.First(p => game.CanBuildCastle(p, human)), human));
        game.SetSpeed(10);
        for (int i = 0; i < 400000 && !game.Players.Skip(1).All(p => Posts(game, p).Any()); ++i) game.Update();
        Assert.IsTrue(game.Players.Skip(1).All(p => Posts(game, p).Any()), "Every rival holds a post.");
        return game;
    }

    static Building[] Posts(Game game, Player owner) => game.GetPlayerBuildings(owner)
        .Where(b => b.IsMilitary(false) && b.IsDone && !b.IsBurning && b.KnightCount > 0).ToArray();

    static MissionGoal Goal(Game game, string key) => game.MissionGoals().Single(g => g.Key == key);

    static Game Reload(Game game)
    {
        using var stream = new MemoryStream();
        GameSave.Write(stream, game);
        stream.Position = 0;
        return HeadlessGame.Load(stream);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void GrudgeSurvivesSaving()
    {
        var game = Start(10);
        try
        {
            var rival = game.GetPlayer(1);
            Assert.AreEqual(PlayerFace.Sollok, rival.Face);
            uint time = game.GameTime;
            var post = Posts(game, rival).First();
            game.OccupyEnemyBuilding(post, 0);
            Assert.IsTrue(time > 0);
            Assert.AreEqual((post.Position, time), (rival.Persona.LostPost, rival.Persona.LostAt));

            var loaded = Reload(game);
            try
            {
                var memory = loaded.GetPlayer(1).Persona;
                Assert.AreEqual((post.Position, time), (memory.LostPost, memory.LostAt));
                Assert.AreEqual(game.GameTime, loaded.GameTime);
                Assert.AreEqual(0u, loaded.GetBuildingAtPosition(post.Position).Player);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void PeacefulBuildingGetsTwoDifferentLettersWithoutRevealingTheMap()
    {
        var game = Start(5);
        try
        {
            var human = game.GetPlayer(0);
            for (int n = 0; n < 400000 && game.GameTime < 45 * 60; ++n) game.Update();
            Assert.IsTrue(game.GameTime >= 45 * 60);
            Assert.AreEqual(2u, human.Persona.LetterCount);
            Assert.AreNotEqual(0u, human.Persona.Greeting);
            Assert.AreNotEqual(0u, human.Persona.Outpost);
            int index = 0;
            while (human.HasAnyNotification)
            {
                var letter = human.PopNotification();
                if (letter.NotificationType != Notification.Type.RivalLetter) continue;
                Assert.AreEqual(1u, letter.Data);
                Assert.IsFalse(letter.HasLocation);
                Assert.AreEqual(index++ == 0 ? RivalLetters.Occasion.Greeting : RivalLetters.Occasion.Outpost,
                    letter.LetterOccasion);
            }
            Assert.AreEqual(2, index);
            var loaded = Reload(game);
            try
            {
                var history = loaded.GetPlayer(0).Persona;
                Assert.AreEqual((human.Persona.Greeting, human.Persona.Outpost), (history.Greeting, history.Outpost));
                for (int n = 0; n < 400000 && loaded.GameTime < 60 * 60; ++n) loaded.Update();
                Assert.IsTrue(loaded.GameTime >= 60 * 60);
                Assert.AreEqual(2u, history.LetterCount);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void ReadingAndSavingDoNotResetTheRivalsLetterBudget()
    {
        var game = Start(5);
        try
        {
            var rival = game.GetPlayer(1);
            var human = game.GetPlayer(0);
            var post = Posts(game, rival).First();
            game.OccupyEnemyBuilding(post, human.Index);
            Assert.IsTrue(human.HasNotificationOfType(Notification.Type.RivalLetter));
            while (human.HasAnyNotification) human.PopNotification();
            Assert.AreEqual(1u, human.Persona.LetterCount);

            var loaded = Reload(game);
            try
            {
                var recipient = loaded.GetPlayer(0);
                var history = recipient.Persona;
                Assert.AreEqual((game.GameTime, 1u, human.Persona.LetterVariants),
                    (history.LastLetter, history.LetterCount, history.LetterVariants));
                RivalLetters.Capture(recipient, loaded.GetPlayer(1), post.Position);
                Assert.IsFalse(recipient.HasNotificationOfType(Notification.Type.RivalLetter));
                Assert.AreEqual(1u, history.LetterCount);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void CapturedPostAndCastleCountOnceAndSurviveSaving()
    {
        foreach (var (number, key) in new[] { (6, "Captured"), (10, "CastleTaken") })
        {
            var game = Start(number);
            try
            {
                var rival = game.GetPlayer(1);
                Assert.AreEqual(0u, Goal(game, key).Current);
                game.OccupyEnemyBuilding(Posts(game, rival)[0], 0);
                Assert.AreEqual(key == "Captured" ? 1u : 0u, Goal(game, key).Current);
                if (key == "CastleTaken")
                {
                    game.OccupyEnemyBuilding(game.StandingCastle(rival), 0);
                    Assert.AreEqual(1u, Goal(game, key).Current);
                }
                var loaded = Reload(game);
                try { CollectionAssert.AreEqual(game.MissionGoals(), loaded.MissionGoals()); }
                finally { loaded.Close(); }
            }
            finally { game.Close(); }
        }
    }

    [TestMethod]
    public void LastMissionsNeedEveryCastleAndEveryGarrison()
    {
        var game = Start(25);
        try
        {
            var rivals = game.Players.Skip(1).ToArray();
            uint total = (uint)rivals.Sum(p => Posts(game, p).Length);
            Assert.AreEqual((0u, total), (Goal(game, "Strongholds").Current, Goal(game, "Strongholds").Target));
            foreach (var rival in rivals) game.OccupyEnemyBuilding(game.StandingCastle(rival), 0);
            Assert.AreEqual((uint)rivals.Length, Goal(game, "Castles").Current);
            // The fallen castles do not end the mission while garrisons are left.
            for (int i = 0; i < 2000; ++i) game.Update();
            Assert.AreEqual(-1, game.WinningPlayer);
            uint taken = 0;
            while (rivals.SelectMany(p => Posts(game, p)).FirstOrDefault() is { } post)
            {
                Assert.IsTrue(Goal(game, "Strongholds").Current < Goal(game, "Strongholds").Target);
                game.OccupyEnemyBuilding(post, 0);
                Assert.AreEqual(++taken, game.MissionGoals().Single(g => g.Key == "Strongholds").Current);
            }
            var goal = Goal(game, "Strongholds");
            Assert.AreEqual(goal.Target, goal.Current);
            var loaded = Reload(game);
            try { CollectionAssert.AreEqual(game.MissionGoals(), loaded.MissionGoals()); }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void TheLastKnightHoldsThePostWhileHeFightsAtTheDoor()
    {
        var game = Start(25);
        try
        {
            var rivals = game.Players.Skip(1).ToArray();
            foreach (var rival in rivals) game.OccupyEnemyBuilding(game.StandingCastle(rival), 0);
            while (rivals.SelectMany(p => Posts(game, p)).Skip(1).FirstOrDefault() is { } post) game.OccupyEnemyBuilding(post, 0);
            var last = rivals.SelectMany(p => Posts(game, p)).Single();
            while (last.KnightCount > 1) last.CallDefenderOut();
            var before = Goal(game, "Strongholds");
            Assert.AreEqual(before.Target - 1, before.Current);
            // An attacker at the door has called the only defender out.
            uint door = game.Map.MoveDownRight(last.Position);
            var knight = game.GetPlayerSerfs(game.GetPlayer(0)).First(s => s.SerfType is >= Serf.Type.Knight0 and <= Serf.Type.Knight4);
            game.Map.SetSerfIndex(door, (int)knight.Index);
            typeof(Serf).GetProperty(nameof(Serf.SerfState)).SetValue(knight, Serf.State.KnightPrepareAttacking);
            typeof(Serf).GetProperty(nameof(Serf.Position)).SetValue(knight, door);
            last.CallDefenderOut();
            game.Map.SetSerfIndex(door, (int)knight.Index);
            Assert.IsTrue(game.GetPlayer(last.Player).FightingAtGate(last.Position));
            Assert.AreEqual(0u, last.KnightCount);
            Assert.AreEqual(before, Goal(game, "Strongholds"));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void EveryMissionMapHoldsEnoughOre()
    {
        for (int number = 6; number <= GameInfo.GetMissionCount(); ++number)
        {
            var info = GameInfo.GetMission((uint)number - 1);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            try
            {
                var map = game.Map;
                long Ore(Map.Minerals kind) => map.Geometry.Where(p => map.GetResourceType(p) == kind).Sum(p => map.GetResourceAmount(p));
                long Need(params string[] keys) => game.MissionGoals().Where(g => keys.Contains(g.Key)).Sum(g => g.Target);
                long gold = Ore(Map.Minerals.Gold), iron = Ore(Map.Minerals.Iron), coal = Ore(Map.Minerals.Coal);
                System.Console.WriteLine($"{number}: gold {gold}/{Need("GoldBar")} iron {iron}/{Need("Steel", "Sword", "Shield", "IronOre")} coal {coal} players {info.PlayerCount}");
                Assert.IsTrue(gold >= 2 * Need("GoldBar") * info.PlayerCount, $"Gold in mission {number}");
                Assert.IsTrue(iron >= 2 * Need("Steel", "Sword", "Shield", "IronOre") * info.PlayerCount, $"Iron in mission {number}");
            }
            finally { game.Close(); }
        }
    }

    [TestMethod]
    public void OnlyABurningEnemyPostMakesRoomForANewOne()
    {
        var game = Start(6);
        try
        {
            var human = game.GetPlayer(0);
            var rival = game.GetPlayer(1);
            var post = Posts(game, rival)[0];
            uint near = game.Map.MoveRight(game.Map.MoveRight(post.Position));
            Assert.IsFalse(game.CanBuildMilitary(near, human));
            game.DemolishBuilding(post.Position, rival);
            Assert.IsTrue(post.IsBurning);
            Assert.IsTrue(game.CanBuildMilitary(near, human));
            Assert.IsFalse(game.CanBuildMilitary(near, rival), "The owner still waits for the fire to end.");
            game.BurnSiteRules = false;
            Assert.IsFalse(game.CanBuildMilitary(near, human), "Running online games keep their rule.");
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(3, true)]
    [DataRow(4, false)]
    [DataRow(5, true)]
    [DataRow(6, true)]
    [DataRow(7, true)]
    [DataRow(8, true)]
    [DataRow(12, true)]
    [DataRow(13, false)]
    public void NewPrinciplesArriveByLetterAfterFiveMinutes(int number, bool expected)
    {
        var info = GameInfo.GetMission((uint)number - 1);
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        try
        {
            var human = game.GetPlayer(0);
            Assert.IsTrue(game.BuildCastle(game.Map.Geometry.First(p => game.CanBuildCastle(p, human)), human));
            const Notification.Type lesson = Notification.Type.MissionLesson;
            // Bridges are needed at once, their letter comes with the castle.
            Assert.AreEqual(number == 7, human.HasNotificationOfType(lesson));
            while (game.GameTime < 299) game.Update();
            Assert.AreEqual(number == 7, human.HasNotificationOfType(lesson));
            if (System.Environment.GetEnvironmentVariable("WIMPELTAL_LESSON_DIR") is { } dir)
            {
                using var scene = File.Create(Path.Combine(dir, $"Lesson{number}.save"));
                GameSave.Write(scene, game);
            }
            while (game.GameTime < 310) game.Update();
            Assert.AreEqual(expected ? 1 : 0, human.PendingMessages(t => t == lesson));
            var loaded = Reload(game);
            try { Assert.AreEqual(expected, loaded.GetPlayer(0).HasNotificationOfType(lesson)); }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }
}
