using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.IO;
using System.Linq;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class MissionGoalTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(5u)]
    [DataRow(8u)]
    public void TwoTowersCanBeBuiltInTheStartingTerritory(uint index)
    {
        // Old mission 6 required towers on its classic map.
        var game = index == 5 ? CreateClassic(index) : Create(index);
        try
        {
            if (index == 5) game.LoadObjectives(2);
            var map = game.Map;
            var blue = game.GetPlayer(0);
            uint castle = index == 5 ? NearOrigin(game) : game.MissionSite(blue);
            Assert.IsTrue(game.BuildCastle(castle, blue));
            for (int i = 0; i < 2; i++)
            {
                var sites = map.Geometry.Where(p => game.CanBuildBuilding(p, Building.Type.Tower, blue))
                    .OrderBy(p => map.Distance(castle, p)).ToArray();
                Assert.IsTrue(sites.Length > 0);
                uint site = sites.First();
                System.Console.WriteLine($"Mission {index+1} sites {sites.Length}, castle {castle}, tower {site}");
                Assert.IsTrue(game.BuildBuilding(site, Building.Type.Tower, blue));
                var road = Pathfinder.FindShortestPath(map, map.MoveDownRight(site), map.MoveDownRight(castle), landOnly: true);
                Assert.IsTrue(road.Valid && game.BuildRoad(road, blue));
            }
            game.SetSpeed(10);
            for (int n = 0; n < 15000 && game.GameTime < 1800; ++n)
            {
                game.Update();
                if (n % 100 == 0 && game.MissionGoals().Single(g => g.Key == "Towers").Current == 2) break;
            }
            System.Console.WriteLine($"Mission {index+1} time {game.GameTime}");
            Assert.AreEqual(2u, game.MissionGoals().Single(g => g.Key == "Towers").Current);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void EarlierSavedCampaignKeepsConquestAndOrdinaryOvens()
    {
        var game = Create(10);
        game.LoadObjectives(2);
        Game loaded = null;
        try
        {
            Assert.IsFalse(game.HasMissionGoals);
            game.SetGameType((int)Game.GameType.Mission, 2);
            using var save = new MemoryStream();
            GameSave.Write(save, game); // no mission_goals marker, like earlier releases
            save.Position = 0;
            loaded = HeadlessGame.Load(save);
            Assert.AreEqual(2, loaded.MissionLevel);
            Assert.IsFalse(loaded.HasMissionGoals);
            Assert.IsFalse(loaded.IsMissionLandmark(0, Building.Type.Baker));
            foreach (int level in new[] { 2, 7 })
            {
                loaded.SetGameType((int)Game.GameType.Mission, level);
                loaded.StartMissionGoals();
                var special = level == 2 ? Building.Type.Baker : Building.Type.SteelSmelter;
                // Mission 8 has a founded landmark; a second smelter is an ordinary one.
                Assert.AreEqual(level == 2, loaded.IsMissionLandmark(0, special));
                Assert.AreEqual(level == 7, loaded.CanFoundMonument(0, special));
                Assert.IsFalse(loaded.IsMissionLandmark(1, special));
                Assert.IsFalse(loaded.IsMissionLandmark(0, Building.Type.Brewery));
            }
        }
        finally { loaded?.Close(); game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ReachableMineSitesForEachProductionChain()
    {
        foreach (uint index in new uint[] { 4, 7, 8, 9 })
        {
            var game = Create(index);
            try
            {
                var map = game.Map;
                uint start = game.MissionSite(game.GetPlayer(0));
                var queue = new System.Collections.Generic.Queue<uint>();
                var reached = new System.Collections.Generic.HashSet<uint> { start };
                queue.Enqueue(start);
                while (queue.TryDequeue(out var tile))
                {
                    foreach (var direction in DirectionCycleCW.CreateDefault())
                    {
                        uint next = map.Move(tile, direction);
                        if (!map.IsInWater(next) && Map.MapSpaceFromObject[(int)map.GetObject(next)] <= Map.Space.Semipassable &&
                            reached.Add(next)) queue.Enqueue(next);
                    }
                }
                foreach (var ore in new[] { Map.Minerals.Coal, index == 8 ? Map.Minerals.Gold : Map.Minerals.Iron })
                {
                    long supply = reached.Where(p => map.GetResourceType(p) == ore && game.CanBuildMine(p) &&
                        map.GetObject(p) == Map.Object.None && reached.Contains(map.MoveDownRight(p)))
                        .Sum(p => (long)map.GetResourceAmount(p));
                    System.Console.WriteLine($"Mission {index + 1}: {ore} {supply}");
                    Assert.IsTrue(supply >= 16, $"Mission {index + 1}: {ore} {supply}");
                }
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FishAtTheSecondMissionLake()
    {
        var game = Create(1);
        try
        {
            var map = game.Map;
            var player = game.GetPlayer(0);
            int Fish(uint p) => Enumerable.Range(1, 64).Select(i => map.PositionAddSpirally(p, (uint)i))
                .Where(map.IsInWater).Sum(tile => (int)map.GetResourceFish(tile));
            uint castle = game.MissionSite(player);
            Assert.IsTrue(game.BuildCastle(castle, player));
            uint site = map.Geometry.Where(p => game.CanBuildBuilding(p, Building.Type.Fisher, player))
                .OrderByDescending(Fish).First();
            Assert.IsTrue(Fish(site) > 0, $"Site {site}, castle {castle}");
            var fisher = game.PlaceBuilding(site, Building.Type.Fisher, player);
            var road = Pathfinder.FindShortestPath(map, map.MoveDownRight(site), map.MoveDownRight(castle));
            Assert.IsTrue(road.Valid && game.BuildRoad(road, player));
            game.SetSpeed(10);
            var path = System.Environment.GetEnvironmentVariable("WIMPELTAL_FISHER_SAVE");
            for (int n = 0; n < 30000 && game.GameTime < 3600; ++n)
            {
                game.Update();
                if (!string.IsNullOrEmpty(path) && fisher.RecentCatches >= 2 && !File.Exists(path))
                {
                    using var fixture = File.Create(path);
                    GameSave.Write(fixture, game);
                    path = null;
                    System.Console.WriteLine($"Fisher {map.PositionColumn(site)}, {map.PositionRow(site)}");
                }
                if (n % 100 == 0 && game.MissionGoals()[0].Current >= 4) break;
            }
            Assert.IsTrue(fisher.RecentCatches > 0);
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            save.Position = 0;
            var restored = HeadlessGame.Load(save);
            try
            {
                Assert.AreEqual(fisher.RecentCatches, restored.GetBuildingAtPosition(site).RecentCatches);
            }
            finally { restored.Close(); }
            System.Console.WriteLine($"Recent {fisher.RecentCatches}, fish {game.MissionGoals()[0].Current}, time {game.GameTime}s, castle {castle}, site {site}");
            Assert.AreEqual(4u, game.MissionGoals()[0].Current, $"Time {game.GameTime}s, fish {Fish(site)}, worker {fisher.AssignedWorker?.SerfState}");
        }
        finally { game.Close(); }
    }
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(2u, true)]
    [DataRow(3u, true)]
    [DataRow(6u, true)]
    [DataRow(2u, false)]
    [DataRow(3u, false)]
    [DataRow(6u, false)]
    public void MissionStartPreservesBordersAndGivesEqualConnectedWorkshops(uint index, bool classic)
    {
        uint[] borders = null;
        // Objectives without workshops only exist on the classic maps.
        foreach (bool legacy in classic ? [true, false] : new[] { false })
        {
            var game = classic ? CreateClassic(index) : Create(index);
            try
            {
                if (legacy) game.StartMissionGoals(true);
                var player = game.GetPlayer(0);
                uint castle = classic ? NearOrigin(game) : game.MissionSite(player);
                Assert.IsTrue(game.BuildCastle(castle, player));
                for (int i = 0; i < 5000 && game.Players.Any(p => !p.HasCastle); ++i) game.Update();
                var owners = game.Map.Geometry.Select(p => (uint)game.Map.GetOwner(p)).ToArray();
                if (legacy) borders = owners;
                else if (classic) CollectionAssert.AreEqual(borders, owners);
                var type = index == 2 ? Building.Type.Mill : Building.Type.Forester;
                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (var owner in game.Players)
                    {
                        Assert.IsTrue(owner.HasCastle);
                        var workshops = game.GetPlayerBuildings(owner).Where(b => b.Index != 0 && b.BuildingType != Building.Type.Castle).ToArray();
                        Assert.AreEqual(legacy || index == 6 ? 0 : 1, workshops.Length, $"Player {owner.Index} pass {pass} legacy {legacy} {string.Join(",", workshops.Select(b=>b.BuildingType))}");
                        foreach (var workshop in workshops)
                        {
                            Assert.IsTrue(workshop.IsDone && workshop.BuildingType == type);
                            Assert.AreNotEqual(0, game.GetFlagForBuildingAtPosition(workshop.Position).LandPaths);
                        }
                    }
                    Assert.AreEqual(GameInfo.MissionGoals((int)index, legacy)[0].Target, game.MissionGoals()[0].Target);
                    using var save = new MemoryStream();
                    GameSave.Write(save, game);
                    save.Position = 0;
                    game.Close();
                    game = HeadlessGame.Load(save);
                }
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SeenObjectivesSuppressReminderAfterReload()
    {
        var game = Create(4);
        try
        {
            var state = (GameState)typeof(Game).GetField("state",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(game);
            state.GameTime = 5399;
            game.MissionReminderHandled = true;
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            save.Position = 0;
            game.Close();
            game = HeadlessGame.Load(save);
            Assert.IsTrue(game.MissionReminderHandled);
            game.SetSpeed(10);
            for (int i = 0; i < 15; i++) game.Update();
            Assert.IsTrue(game.GameTime >= 5400);
            Assert.IsFalse(game.GetPlayer(0).HasNotificationOfType(Notification.Type.MissionReminder));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(0u, 1)]
    [DataRow(10u, 10)]
    public void ReminderAtNinetyMinutes(uint mission, int speed)
    {
        var game = Create(mission);
        try
        {
            var state = (GameState)typeof(Game).GetField("state",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(game);
            state.GameTime = 5399;
            game.SetSpeed((byte)speed);
            var human = game.GetPlayer(0);
            const Notification.Type reminder = Notification.Type.MissionReminder;
            if (mission == 0 && System.Environment.GetEnvironmentVariable("WIMPELTAL_END_DIR") is { } dir)
            {
                Directory.CreateDirectory(dir);
                using var output = File.Create(Path.Combine(dir, "Reminder.save"));
                GameSave.Write(output, game);
            }
            while (game.GameTime < 5400)
            {
                Assert.IsFalse(human.HasNotificationOfType(reminder));
                game.Update();
            }
            for (int i = 0; i < 60; i++) game.Update();
            Assert.AreEqual(1, human.PendingMessages(t => t == reminder));
            Assert.IsFalse(UI.Interface.MessageEnabled(reminder, Option.MessagesImportant));
            Assert.IsTrue(UI.Interface.MessageEnabled(reminder, Option.MessagesImportant | Option.MessagesFew));
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            // A filtered reminder must not ring, increment the badge or resurface later.
            Assert.AreEqual(Notification.Type.None, human.CollectNewMessages(
                t => UI.Interface.MessageEnabled(t, Option.MessagesImportant)));
            Assert.IsFalse(human.HasNotificationOfType(reminder));
            Assert.AreEqual(0, human.PendingMessages(t => UI.Interface.MessageEnabled(t,
                Option.MessagesImportant | Option.MessagesFew)));
            save.Position = 0;
            var loaded = HeadlessGame.Load(save);
            try
            {
                var player = loaded.GetPlayer(0);
                Assert.AreEqual(1, player.PendingMessages(t => t == reminder));
                string letter = UI.NotificationBox.MissionLetter(loaded);
                Assert.IsFalse(string.IsNullOrWhiteSpace(letter));
                foreach (var goal in loaded.MissionGoals())
                    StringAssert.Contains(letter, $"{goal.Current}/{goal.Target}");
                Assert.IsTrue(player.DiscardMessage(t => t == reminder));
                loaded.SetSpeed(10);
                for (int i = 0; i < 60; i++) loaded.Update();
                Assert.IsFalse(player.HasNotificationOfType(reminder));
                using var after = new MemoryStream();
                GameSave.Write(after, loaded);
                after.Position = 0;
                var resumed = HeadlessGame.Load(after);
                try { Assert.IsFalse(resumed.GetPlayer(0).HasNotificationOfType(reminder)); }
                finally { resumed.Close(); }
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(Game.GameType.OnePlayer)]
    [DataRow(Game.GameType.TwoPlayers)]
    [DataRow(Game.GameType.Tutorial)]
    public void NoMissionReminderOutsideCampaign(Game.GameType mode)
    {
        var game = Create(10);
        try
        {
            game.SetGameType((int)mode, 0);
            var state = (GameState)typeof(Game).GetField("state",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(game);
            state.GameTime = 5399;
            game.SetSpeed(10);
            for (int i = 0; i < 15; i++) game.Update();
            Assert.IsTrue(game.GameTime >= 5400);
            Assert.IsFalse(game.GetPlayer(0).HasNotificationOfType(Notification.Type.MissionReminder));
        }
        finally { game.Close(); }
    }

    static Game CreateClassic(uint index)
    {
        var info = LegacyCampaign.GetMission(index);
        return info.Instantiate(null, null, new Random(info.RandomBase));
    }

    static uint NearOrigin(Game game) => Enumerable.Range(0, 37).Select(i => game.Map.PositionAddSpirally(0, (uint)i))
        .First(p => game.CanBuildCastle(p, game.GetPlayer(0)));

    static Game Create(uint index)
    {
        var info = GameInfo.GetMission(index);
        return info.Instantiate(null, null, new Random(info.RandomBase));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AttackOrderRanksAndSaveRoundTrip()
    {
        var game = Create(0);
        try
        {
            var blue = game.GetPlayer(0);
            Assert.AreEqual(AttackOrder.Middle, blue.AttackPriority);
            foreach (var (order, ranks) in new[] {
                (AttackOrder.Middle, "32415"), (AttackOrder.Strongest, "54321"), (AttackOrder.Weakest, "12345")
            })
            {
                blue.AttackPriority = order;
                Assert.AreEqual(ranks, string.Concat(Enumerable.Range(1,5)
                    .OrderBy(i => blue.AttackPreference((Serf.Type)((int)Serf.Type.Knight0 + i - 1)))));
                using var stream = new MemoryStream();
                GameSave.Write(stream, game);
                stream.Position = 0;
                var loaded = HeadlessGame.Load(stream);
                try { Assert.AreEqual(order, loaded.GetPlayer(0).AttackPriority); }
                finally { loaded.Close(); }
            }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ProductionSurvivesHistoryRolloverAndReload()
    {
        var game = Create(0);
        Game loaded = null;
        try
        {
            var blue = game.GetPlayer(0);
            blue.IncreaseResourceCount(Resource.Type.Plank);
            game.GetPlayer(1).IncreaseResourceCount(Resource.Type.Plank);
            blue.UpdateStats((int)Resource.Type.Plank, 0);
            blue.UpdateStats((int)Resource.Type.Plank, 0);
            using var stream = new MemoryStream();
            GameSave.Write(stream, game);
            stream.Position = 0;
            loaded = HeadlessGame.Load(stream);
            Assert.AreEqual(1u, loaded.MissionGoals().Single(g => g.Key == "Plank").Current);
        }
        finally { loaded?.Close(); game.Close(); }
    }
}

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void MissionGoalWinsOnceWithoutDestroyingTheRival()
    {
        for (int level = 0; level < 31; ++level)
        {
            var scene = new Scenario();
            var game = scene.Game;
            try
            {
                game.SetGameType((int)Game.GameType.Mission, level);
                Assert.IsTrue(game.BuildCastle(game.Map.Position(54, 54), scene.Invader));
                game.StartMissionGoals();
                // Saves from before the conquest orders keep their peaceful goals.
                if (level >= GameInfo.FirstWarLevel) game.LoadObjectives(3);
                var goals = game.MissionGoals();
                Assert.IsTrue(goals.Length >= 2 && goals.All(g => g.Current == 0));
                var last = goals.First(g => System.Enum.TryParse<Resource.Type>(g.Key, out _) && g.Key != "Food");
                uint step = 0;
                if (game.Project is { } project)
                {
                    int index = 0;
                    foreach (var plan in project.Monuments())
                    {
                        uint x = (uint)(24 + 4 * index);
                        var monument = plan.Type is Building.Type.Tower or Building.Type.Fortress
                            ? scene.AddTower(x, 32, 1, plan.Type) : scene.PlaceReady(x, 32, plan.Type);
                        Assert.IsTrue(monument.IsMonument);
                        Assert.AreEqual(1u, game.MissionGoals()[index].Current);
                        Assert.AreEqual(0u, game.MissionGoals(scene.Invader.Index)[index].Current);
                        index++;
                    }
                    if (level == 30)
                    {
                        using var save = new MemoryStream();
                        GameSave.Write(save, game);
                        save.Position = 0;
                        var loaded = HeadlessGame.Load(save);
                        try
                        {
                            Assert.AreEqual(5, loaded.MissionGoals().Count(g => g.Key.StartsWith("Monument") && g.Current == 1));
                            Assert.AreEqual(0, loaded.MissionGoals(scene.Invader.Index).Count(g => g.Current > 0));
                        }
                        finally { loaded.Close(); }
                    }
                    if (level is 4 or 30 && System.Environment.GetEnvironmentVariable("WIMPELTAL_END_DIR") is { } dir)
                    {
                        Directory.CreateDirectory(dir);
                        using var file = File.Create(Path.Combine(dir, $"Landmark{level + 1}.save"));
                        GameSave.Write(file, game);
                    }
                }
                foreach (var goal in goals)
                {
                    if (game.Project?.Find(goal.Key) != null) continue;
                    if (Game.RequiredBuilding(goal.Key) is { } type)
                    {
                        for (uint i = 0; i < goal.Target; i++)
                            scene.PlaceReady(28 + 4 * step++, 36, type);
                        continue;
                    }
                    switch (goal.Key)
                    {
                        case "Towers" when goals.Any(g => g.Key == "Posts"): break;
                        case "Towers":
                        case "Posts":
                            for (uint i = 0; i < goal.Target; i++)
                                scene.AddTower(28 + i % 5 * 4, 24 + i / 5 * 4, 1);
                            break;
                        default:
                            var goods = goal.Key == "Food" ? Resource.Type.Fish : System.Enum.Parse<Resource.Type>(goal.Key);
                            for (int i = 0; i < goal.Target - (goal == last ? 1 : 0); i++)
                                scene.Defender.IncreaseResourceCount(goods);
                            break;
                    }
                }
                scene.Advance(2);
                Assert.AreEqual(-1, game.WinningPlayer, $"Mission {level + 1}");
                scene.Defender.IncreaseResourceCount(System.Enum.Parse<Resource.Type>(last.Key));
                scene.Advance(2);
                Assert.AreEqual(0, game.WinningPlayer, $"Mission {level + 1}");
                Assert.IsTrue(game.IsGameEndPending);
                game.ClearGameEndPending();
                scene.Advance(2);
                Assert.IsFalse(game.IsGameEndPending);
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CatchHistoryIsLocalAndExpiresAfterFiveGameMinutes()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var hut = scene.PlaceReady(28, 24, Building.Type.Fisher);
            var neighbour = scene.PlaceReady(32, 24, Building.Type.Fisher);
            game.SetSpeed(10);
            hut.RecordCatch();
            uint start = game.GameTime;
            while (game.GameTime < start + 60) game.Update();
            hut.RecordCatch();
            Assert.AreEqual(0, neighbour.RecentCatches);
            var loaded = ReloadGame(game);
            try
            {
                var restored = loaded.GetBuildingAtPosition(hut.Position);
                Assert.AreEqual(2, restored.RecentCatches);
                loaded.SetSpeed(10);
                while (loaded.GameTime < start + 300) loaded.Update();
                Assert.AreEqual(1, restored.RecentCatches);
                while (loaded.GameTime < start + 360) loaded.Update();
                Assert.AreEqual(0, restored.RecentCatches);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void MissionGoalTavernRealProductionWinsAfterReload()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            game.SetGameType((int)Game.GameType.Mission, 6);
            game.LoadObjectives(2); // previous tavern campaign
            var brewery = scene.PlaceReady(28, 24, Building.Type.Brewery);
            var tavern = scene.PlaceReady(32, 24, Building.Type.Tavern);
            var bakery = scene.PlaceReady(36, 24, Building.Type.Baker);
            scene.LinkToCastle(brewery);
            scene.LinkBuildings(brewery, tavern);
            scene.LinkBuildings(tavern, bakery);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Wheat, 16);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 24);
            scene.Advance(600, () => game.MissionGoals().Single(g => g.Key == "Beer").Current >= 2);
            Assert.IsTrue(game.MissionGoals().Single(g => g.Key == "Beer").Current >= 2);
            var loaded = ReloadGame(game);
            try
            {
                CollectionAssert.AreEqual(game.MissionGoals(), loaded.MissionGoals());
                loaded.SetSpeed(10);
                for (int n = 0; n < 45000 && loaded.WinningPlayer < 0; n++) loaded.Update();
                Assert.AreEqual(0, loaded.WinningPlayer, string.Join(", ", loaded.MissionGoals().Select(g => g.ToString())));
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }
}
