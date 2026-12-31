using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;

namespace Wimpeltal.Test.Core
{
    /// <summary>
    /// Feature 6 of review 2.3.76: gentle mail for beginner mistakes, decided in Core
    /// from the game state, with the real engine.
    /// </summary>
    [TestClass]
    public class BeginnerHintsTests
    {
        const string Seed = "8667715887436237";
        // On the maps of rule 61 PlaceUnconnected runs into an old carrier fault with Seed
        // ("Path has no other end flag", about one seed in eight, before rule 61 too).
        const string TakeoverSeed = "7711223344556688";

        static int Count(Player player, Notification.Type type) => player.PendingMessages(t => t == type);

        [TestMethod]
        public void ASiteWithoutRoadGetsOneHintAfterFourMinutes()
        {
            var (game, player, _) = CreateRoadSettlement();
            var site = game.PlaceBuilding(game.Map.Position(20, 16), Building.Type.Lumberjack, player);
            Assert.IsNotNull(site);

            Advance(game, BeginnerHints.PersistSeconds - 20);
            Assert.AreEqual(0, Count(player, Notification.Type.HintNoRoad), "Not before the mistake has lasted.");

            Advance(game, 30);
            Assert.AreEqual(1, Count(player, Notification.Type.HintNoRoad));
            Assert.IsTrue(Interface.MessageEnabled(Notification.Type.HintNoRoad, Option.Default),
                "The default message filter shows the hint.");
            Assert.IsFalse(Interface.MessageEnabled(Notification.Type.HintNoRoad,
                Option.MessagesImportant | Option.MessagesFew), "\"Few messages\" hides it like other minor mail.");

            // Reading the letter does not bring it back: at most once per game.
            while (player.HasAnyNotification) player.PopNotification();
            Advance(game, 3 * BeginnerHints.GapSeconds);
            Assert.AreEqual(0, Count(player, Notification.Type.HintNoRoad));
        }

        [TestMethod]
        public void AConnectedSiteAndAnAiGetNoHint()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            var site = game.PlaceBuilding(game.Map.Position(20, 16), Building.Type.Lumberjack, player);
            Connect(game, player, game.GetFlag(inventory.Flag).Position, site);
            Advance(game, BeginnerHints.PersistSeconds + 60);
            Assert.IsFalse(BeginnerHints.Kinds.Any(kind => Count(player, kind) != 0));

            var (aiGame, ai, _) = CreateRoadSettlement(PlayerFace.Balduin);
            Assert.IsTrue(ai.IsAI);
            ai.AI = null; // the AI itself would connect the site
            Assert.IsNotNull(aiGame.PlaceBuilding(aiGame.Map.Position(20, 16), Building.Type.Lumberjack, ai));
            Advance(aiGame, BeginnerHints.PersistSeconds + 60);
            Assert.IsFalse(BeginnerHints.Kinds.Any(kind => Count(ai, kind) != 0), "Never for AI players.");
        }

        // R3-Core item 2: hint mail goes only to the person at this screen (BeginnerHints.Check:
        // player != watched). Two people on one map, each with a building site without a road.
        // The mutant that drops "player != watched" left the suite green before.
        [TestMethod]
        public void OnlyThePersonWhoWatchesGetsHintMail()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map);
            game.CreateBuilding(0);
            game.CreateFlag(0);
            game.CreateSerf(0);
            var blue = game.InsertPlayer(0, 0, 10);
            var red = game.InsertPlayer(1, 0, 10);
            blue.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            red.InitView(PlayerInfo.PlayerColors[1], PlayerFace.YouRed);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(game.Map.Position(16, 16), blue));
            Assert.IsTrue(game.BuildCastle(game.Map.Position(36, 16), red));
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(20, 12), Building.Type.Lumberjack, blue));
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(40, 12), Building.Type.Lumberjack, red));
            Assert.IsTrue(BeginnerHints.Find(game, red).Any(m => m.Kind == Notification.Type.HintNoRoad), "Red makes the same mistake.");

            BeginnerHints.Watch(game, blue);
            Advance(game, BeginnerHints.PersistSeconds + 10);
            Assert.AreEqual(1, Count(blue, Notification.Type.HintNoRoad), "Blue watches and gets the letter.");
            Assert.AreEqual(0, Count(red, Notification.Type.HintNoRoad), "Red is not at this screen.");

            // Control: red's mistake is reported once red is the one who watches.
            BeginnerHints.Watch(game, red);
            Advance(game, BeginnerHints.PersistSeconds + 10);
            Assert.AreEqual(1, Count(red, Notification.Type.HintNoRoad));
            Assert.IsTrue(game.GameTime < BeginnerHints.FirstSeconds, "Still in the time with hints.");
        }

        // Headless matches and engine tests have no viewer: no hint mail at all.
        [TestMethod]
        public void AGameNobodyWatchesGetsNoHints()
        {
            var (game, player, _) = CreateRoadSettlement();
            BeginnerHints.Watch(game, null);
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(20, 16), Building.Type.Lumberjack, player));
            Advance(game, BeginnerHints.PersistSeconds + 60);
            Assert.IsFalse(player.HasAnyNotification);
        }

        [TestMethod]
        public void AMilitaryBuildingKnightsCannotReachGetsTheMilitaryHint()
        {
            var (game, player, _) = CreateRoadSettlement();
            var hut = game.PlaceBuilding(game.Map.Position(21, 16), Building.Type.Hut, player);
            Assert.IsNotNull(hut);
            Advance(game, BeginnerHints.PersistSeconds + 10);
            Assert.AreEqual(1, Count(player, Notification.Type.HintUnreachableMilitary));
            Assert.AreEqual(0, Count(player, Notification.Type.HintNoRoad));
            var letter = player.PeekNotification();
            Assert.AreEqual(hut.Position, letter.Position, "The letter points to the building.");
            Assert.IsTrue(letter.HasLocation);
        }

        [TestMethod]
        public void TwoMistakesComeAtLeastFiveMinutesApart()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(20, 16), Building.Type.Lumberjack, player));
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(16, 12), Building.Type.Stonecutter, player));
            var hut = game.PlaceBuilding(game.Map.Position(12, 20), Building.Type.Hut, player);
            Assert.IsNotNull(hut);

            Advance(game, BeginnerHints.PersistSeconds + 10);
            Assert.AreEqual(1, Count(player, Notification.Type.HintNoRoad), "One letter for two sites.");
            Assert.AreEqual(0, Count(player, Notification.Type.HintUnreachableMilitary), "Rate limit.");

            Advance(game, BeginnerHints.GapSeconds);
            Assert.AreEqual(1, Count(player, Notification.Type.HintNoRoad));
            Assert.AreEqual(1, Count(player, Notification.Type.HintUnreachableMilitary));
        }

        [TestMethod]
        public void AWoodcutterWithoutTreesAndForesterGetsTheForesterHint()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            var jack = BuildFinished(game, player, 20, 16, Building.Type.Lumberjack);
            Connect(game, player, game.GetFlag(inventory.Flag).Position, jack);
            Assert.AreEqual(0, BeginnerHints.CountTrees(game.Map, jack.Position), "Flat test map without trees.");
            Advance(game, BeginnerHints.PersistSeconds + 10);
            Assert.AreEqual(1, Count(player, Notification.Type.HintNoForester));

            // A planned forester is enough: no hint for the second woodcutter of another realm.
            var (other, owner, stock) = CreateRoadSettlement();
            var second = BuildFinished(other, owner, 20, 16, Building.Type.Lumberjack);
            Connect(other, owner, other.GetFlag(stock.Flag).Position, second);
            Assert.IsNotNull(other.PlaceBuilding(other.Map.Position(16, 12), Building.Type.Forester, owner));
            Assert.IsFalse(BeginnerHints.Find(other, owner).Any(e => e.Kind == Notification.Type.HintNoForester));
        }

        [TestMethod]
        public void PicketStopsBeforeTurningAndReturnsToTheMine()
        {
            var previous = Render.RenderSerf.MinerPicket(255);
            int turns = 0;
            Assert.AreEqual(-1f, previous.X);
            for (int tick = 1; tick <= 256; ++tick)
            {
                var current = Render.RenderSerf.MinerPicket((255 - tick) & 255);
                Assert.IsTrue(current.Phase is >= 0 and < 8);
                Assert.IsTrue(current.X is >= -8 and <= 6);
                Assert.IsTrue(Math.Abs(current.X - previous.X) < .15f);
                if (current.Left != previous.Left)
                {
                    Assert.AreEqual(0, previous.Cycle);
                    Assert.AreEqual(previous.X, current.X);
                    turns++;
                }
                else if (current.X != previous.X)
                    Assert.AreEqual(current.Left, current.X < previous.X);
                previous = current;
            }
            Assert.AreEqual(2, turns);
            Assert.AreEqual(Render.RenderSerf.MinerPicket(255), previous);
        }

        [TestMethod]
        public void HungryMinerWaitsWithSignUntilFoodArrives()
        {
            // The miner rolls for hunger on each trip. Make the sequence
            // repeatable without forcing the state or bypassing the delivery.
            var (game, player, inventory) = CreateRoadSettlement(seed: new Random(Seed));
            foreach (var food in new[] { Resource.Type.Fish, Resource.Type.Meat, Resource.Type.Bread })
                inventory.SetCountOf(food, 0);
            var mine = BuildFinished(game, player, 20, 16, Building.Type.CoalMine);
            Connect(game, player, game.GetFlag(inventory.Flag).Position, mine);
            Serf WaitingMiner() => game.Serfs.FirstOrDefault(worker =>
                worker.Position == mine.Position && worker.SerfState == Serf.State.Mining &&
                worker.MiningSubstate == 1 && worker.Animation == 98);
            Advance(game, 3600, () => WaitingMiner() != null);
            var miner = WaitingMiner();
            Assert.IsNotNull(miner);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_MINER_SCENE") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, game));
            Advance(game, 15);
            Assert.AreSame(miner, WaitingMiner());
            inventory.SetCountOf(Resource.Type.Bread, 3);
            Advance(game, 600, () => miner.MiningSubstate == 3 && miner.Animation == 125);
            Assert.IsNull(WaitingMiner());
            Assert.AreEqual(125, (int)miner.Animation);
        }

        [TestMethod]
        public void MinePauseSuspendsWorkAndFoodOrdersUntilResume()
        {
            var (game, player, inventory) = CreateRoadSettlement(seed: new Random(Seed));
            foreach (var food in new[] { Resource.Type.Fish, Resource.Type.Meat, Resource.Type.Bread })
                inventory.SetCountOf(food, 0);
            var mine = BuildFinished(game, player, 20, 16, Building.Type.CoalMine);
            Connect(game, player, game.GetFlag(inventory.Flag).Position, mine);
            Advance(game, 1800, () => mine.AssignedWorker?.MiningSubstate == 1);
            var miner = mine.AssignedWorker;
            Assert.IsNotNull(miner);
            Assert.IsTrue(mine.SetMinePaused(true));
            int counter = miner.Counter;
            inventory.SetCountOf(Resource.Type.Bread, 3);
            Advance(game, 200);
            Assert.AreEqual(counter, miner.Counter);
            Assert.AreEqual(0, (int)mine.GetRequestedInStock(0));
            Assert.AreEqual(0, (int)mine.GetResourceCountInStock(0));
            Assert.AreEqual(-1, mine.GetMaxPriorityForResource(Resource.Type.GroupFood));
            Assert.IsTrue(mine.SetMinePaused(false));
            Advance(game, 600, () => miner.MiningSubstate == 3);
            Assert.AreEqual(3, (int)miner.MiningSubstate);
            Assert.IsTrue(mine.SetMinePaused(true));
            counter = miner.Counter;
            var progress = mine.Progress;
            var foodStock = mine.GetResourceCountInStock(0) + mine.GetRequestedInStock(0);
            Advance(game, 240);
            Assert.AreEqual(counter, miner.Counter);
            Assert.AreEqual(progress, mine.Progress);
            Assert.AreEqual(foodStock, mine.GetResourceCountInStock(0) + mine.GetRequestedInStock(0));
        }

        [TestMethod]
        public void AMineWithoutFoodGetsTheFoodHint()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            foreach (var food in new[] { Resource.Type.Fish, Resource.Type.Meat, Resource.Type.Bread })
                inventory.SetCountOf(food, 0);
            var mine = BuildFinished(game, player, 20, 16, Building.Type.CoalMine);
            Connect(game, player, game.GetFlag(inventory.Flag).Position, mine);
            Advance(game, 300, () => mine.HasSerf);
            Assert.IsTrue(mine.HasSerf, "The miner arrived.");
            Assert.AreEqual(0u, mine.GetResourceCountInStock(0));
            Advance(game, BeginnerHints.PersistSeconds + 10);
            Assert.AreEqual(1, Count(player, Notification.Type.HintMineFood));
            Assert.AreEqual(mine.Position, player.PeekNotification().Position);
            Assert.AreEqual(1u, player.PeekNotification().Data, "The letter draws a coal mine (StoneMine + 1).");
        }

        // R2 (item 3): the classic letter draws Decoration.Mine as StoneMine + Data and
        // Decoration.Building as hut/tower/fortress for Data 0/1/2 (NotificationBox),
        // the same values MineEmpty and KnightOccupied send. Before R2 every hint sent
        // 0: a coal, iron or gold mine showed a stone mine, a tower or fortress a hut.
        [TestMethod]
        [DataRow((int)Building.Type.StoneMine, 0u)]
        [DataRow((int)Building.Type.CoalMine, 1u)]
        [DataRow((int)Building.Type.IronMine, 2u)]
        [DataRow((int)Building.Type.GoldMine, 3u)]
        [DataRow((int)Building.Type.Hut, 0u)]
        [DataRow((int)Building.Type.Tower, 1u)]
        [DataRow((int)Building.Type.Fortress, 2u)]
        [DataRow((int)Building.Type.Lumberjack, 0u)]
        public void TheHintLetterCarriesThePictureOfItsBuilding(int kind, uint data)
        {
            var type = (Building.Type)kind;
            var (game, player, inventory) = CreateRoadSettlement();
            var building = game.PlaceBuilding(game.Map.Position(21, 16), type, player);
            Assert.IsNotNull(building, type.ToString());
            Assert.AreEqual(data, BeginnerHints.LetterData(building), type.ToString());
        }

        [TestMethod]
        [DataRow((int)Building.Type.Tower, 1u)]
        [DataRow((int)Building.Type.Fortress, 2u)]
        public void TheMilitaryHintLetterShowsTheRightBuilding(int kind, uint data)
        {
            var (game, player, _) = CreateRoadSettlement();
            var site = game.PlaceBuilding(game.Map.Position(21, 16), (Building.Type)kind, player);
            Assert.IsNotNull(site);
            Advance(game, BeginnerHints.PersistSeconds + 10);
            var letter = player.PeekNotification();
            Assert.AreEqual(Notification.Type.HintUnreachableMilitary, letter.NotificationType);
            Assert.AreEqual(data, letter.Data);
        }

        [TestMethod]
        public void TutorialsGetNoHints()
        {
            var (game, player, _) = CreateRoadSettlement();
            game.SetGameType((int)Game.GameType.Tutorial, 2);
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(20, 16), Building.Type.Lumberjack, player));
            Advance(game, BeginnerHints.PersistSeconds + 60);
            Assert.IsFalse(BeginnerHints.Kinds.Any(kind => Count(player, kind) != 0));
        }

        [TestMethod]
        // Lead decision 2.3.77 (I1): hints are never saved, so a 2.3.76 reader never
        // meets a letter it has no view for. This replaces "an unread hint survives
        // saving": after loading, a persisting mistake brings its hint at most once more.
        public void AnUnreadHintIsNotSavedAndComesAtMostOnceMoreAfterLoading()
        {
            var (game, player, _) = CreateRoadSettlement();
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(20, 16), Building.Type.Lumberjack, player));
            Advance(game, BeginnerHints.PersistSeconds + 10);
            Assert.AreEqual(1, Count(player, Notification.Type.HintNoRoad));
            Advance(game, BeginnerHints.PersistSeconds + BeginnerHints.GapSeconds);
            Assert.AreEqual(1, Count(player, Notification.Type.HintNoRoad), "Not twice while the first is unread.");

            using var save = new MemoryStream();
            GameSave.Write(save, game);
            save.Position = 0;
            var loaded = HeadlessGame.Load(save);
            try
            {
                var human = loaded.GetPlayer(0);
                BeginnerHints.Watch(loaded, human);
                Assert.IsFalse(human.HasAnyNotification, "The unread hint is not saved.");
                Advance(loaded, BeginnerHints.PersistSeconds - 20);
                Assert.AreEqual(0, Count(human, Notification.Type.HintNoRoad), "No hint right after loading.");
                Advance(loaded, 30);
                Assert.AreEqual(1, Count(human, Notification.Type.HintNoRoad), "The mistake persists: one repeat.");
                while (human.HasAnyNotification) human.PopNotification();
                Advance(loaded, 3 * BeginnerHints.GapSeconds);
                Assert.IsFalse(human.HasAnyNotification, "At most one repeat per hint after loading.");
            }
            finally { loaded.Close(); }
        }

        // Several mistakes still open when the game is saved: after loading their
        // hints come one by one, never as a burst.
        [TestMethod]
        public void HintsAfterLoadingComeOneByOne()
        {
            var (game, player, _) = CreateRoadSettlement();
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(20, 16), Building.Type.Lumberjack, player));
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(12, 20), Building.Type.Hut, player));
            Advance(game, BeginnerHints.PersistSeconds + BeginnerHints.GapSeconds + 10);
            Assert.AreEqual(2, BeginnerHints.Kinds.Sum(kind => Count(player, kind)), "Both hints before saving.");

            using var save = new MemoryStream();
            GameSave.Write(save, game);
            save.Position = 0;
            var loaded = HeadlessGame.Load(save);
            try
            {
                var human = loaded.GetPlayer(0);
                BeginnerHints.Watch(loaded, human);
                int most = 0, previous = 0;
                uint last = 0, smallestGap = uint.MaxValue;
                for (uint end = loaded.GameTime + BeginnerHints.PersistSeconds + 3 * BeginnerHints.GapSeconds; loaded.GameTime < end;)
                {
                    Advance(loaded, 1);
                    int count = BeginnerHints.Kinds.Sum(kind => Count(human, kind));
                    if (count > previous)
                    {
                        Assert.AreEqual(previous + 1, count, "One hint at a time.");
                        if (last != 0) smallestGap = Math.Min(smallestGap, loaded.GameTime - last);
                        last = loaded.GameTime;
                    }
                    previous = count;
                    most = Math.Max(most, count);
                }
                Assert.AreEqual(2, most, "Each persisting mistake once more.");
                Assert.IsGreaterThanOrEqualTo(BeginnerHints.GapSeconds, smallestGap);
            }
            finally { loaded.Close(); }
        }

        // The checks read the game only: a game where they run very often stays
        // identical to one without extra checks (same seed, same saved bytes).
        [TestMethod, TestCategory("HeadlessSmoke")]
        public void CheckingDoesNotChangeTheGame()
        {
            int found = 0;
            byte[] Run(bool extraChecks)
            {
                var game = HeadlessGame.Create(TakeoverSeed, playerCount: 2);
                try
                {
                    // The AI founds the castle and starts building, then a person takes
                    // over with an unconnected site, so the checks have work to do.
                    Advance(game, 600);
                    var human = game.GetPlayer(0);
                    Assert.IsTrue(human.HasCastle);
                    human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                    human.AI = null;
                    BeginnerHints.Watch(game, human);
                    Assert.IsNotNull(PlaceUnconnected(game, human, Building.Type.Lumberjack));
                    for (int updates = 0; game.GameTime < 1200 && updates < 60_000; ++updates)
                    {
                        game.Update();
                        if (extraChecks)
                            found += BeginnerHints.Find(game, human).Count;
                    }
                    using var save = new MemoryStream();
                    GameSave.Write(save, game);
                    return save.ToArray();
                }
                finally { game.Close(); }
            }

            CollectionAssert.AreEqual(Run(false), Run(true));
            Assert.IsTrue(found > 0, "The extra checks found mistakes, so they really ran.");
        }

        // "Hint.save" for the browser: an unconnected site whose hint was sent (hints
        // are not saved, so it comes once more after loading) plus an unconnected hut
        // whose own hint follows one gap later.
        [TestMethod]
        public void HintSaveForTheBrowserHasOpenMistakes()
        {
            var game = HeadlessGame.Create(TakeoverSeed, playerCount: 2);
            try
            {
                Advance(game, 600);
                var human = game.GetPlayer(0);
                human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                human.AI = null;
                while (human.HasAnyNotification) human.PopNotification();
                BeginnerHints.Watch(game, human);
                var site = PlaceUnconnected(game, human, Building.Type.Lumberjack);
                Assert.IsNotNull(site);
                Advance(game, BeginnerHints.PersistSeconds + 10);
                Assert.IsTrue(human.HasNotificationOfType(Notification.Type.HintNoRoad));
                Assert.IsNotNull(PlaceUnconnected(game, human, Building.Type.Hut));
                Advance(game, 5);
                var folder = Environment.GetEnvironmentVariable("WIMPELTAL_END_DIR");
                if (folder != null)
                    Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder, "Hint.save"), game));
            }
            finally { game.Close(); }
        }

        // A free spot near the castle, away from roads: the first one PlaceBuilding accepts
        // whose flag is not on the road network yet.
        static Building PlaceUnconnected(Game game, Player player, Building.Type type)
        {
            var map = game.Map;
            uint column = map.PositionColumn(player.CastlePosition), row = map.PositionRow(player.CastlePosition);
            for (int radius = 4; radius <= 9; radius++)
                for (int dy = -radius; dy <= radius; dy++)
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                        var pos = map.Position((uint)(column + dx) & map.ColumnMask, (uint)(row + dy) & map.RowMask);
                        var building = game.PlaceBuilding(pos, type, player);
                        if (building == null) continue;
                        if (BeginnerHints.Find(game, player).Any(m => m.Building == building)) return building;
                        game.DemolishBuilding(building.Position, player);
                    }
            return null;
        }

        [TestMethod]
        public void EveryHintHasAViewAndFitsTheNativeLetterInAllLanguages()
        {
            string language = UserConfig.Game.Language;
            var culture = Wimpeltal.Localization.Strings.Culture;
            try
            {
                foreach (var code in new[] { "en", "de", "fr", "it", "es", "nl" })
                {
                    UserConfig.Game.Language = code;
                    foreach (var kind in BeginnerHints.Kinds)
                    {
                        string text = NotificationBox.GetView(kind).Text;
                        Assert.IsFalse(string.IsNullOrWhiteSpace(text), $"{code} {kind}");
                        Assert.AreEqual(text, string.Join(" ", NotificationBox.WrapMessage(text)), $"{code} {kind}");
                        foreach (char glyph in text.Where(c => !char.IsWhiteSpace(c)))
                            Assert.AreNotEqual(42u, Render.TextRenderer.MapCharacterToSpriteIndex(checked((byte)glyph)),
                                $"{code} {kind}: {glyph}");
                    }
                }
            }
            finally
            {
                UserConfig.Game.Language = language;
                Wimpeltal.Localization.Strings.Culture = culture; // "system" alone would pin the culture
            }
        }

        // The four rows NotificationTextTests.ExpectedViews needs for the new types
        // (that file is not part of this package), checked here with its assertions.
        public static IEnumerable<object[]> HintViews =>
        [
            [Notification.Type.HintNoRoad, Decoration.MapObject, Render.RenderBuilding.MapBuildingFrameSprite[(int)Building.Type.Stock],
                "A building has no road to your castle. Connect its flag."],
            [Notification.Type.HintMineFood, Decoration.Mine, 0u, "Your miners have no food. Fish, meat or bread keep mines working."],
            [Notification.Type.HintUnreachableMilitary, Decoration.Building, 0u,
                "Knights cannot reach a military building. Connect its flag by road."],
            [Notification.Type.HintNoForester, Decoration.MapObject, Render.RenderBuilding.MapBuildingSprite[(int)Building.Type.Forester],
                "Trees near your woodcutter run out. A forester plants new ones."]
        ];

        [TestMethod]
        [DynamicData(nameof(HintViews))]
        public void HintViewsMatchTheRowsForTheNotificationTable(Notification.Type type, object decoration, uint icon, string expected)
        {
            var culture = System.Globalization.CultureInfo.CurrentUICulture;
            var resources = Wimpeltal.Localization.Strings.Culture;
            try
            {
                System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en");
                Wimpeltal.Localization.Strings.Culture = null;
                var view = NotificationBox.GetView(type);
                Assert.AreEqual(type, view.Type);
                Assert.AreEqual((Decoration)decoration, view.Decoration);
                Assert.AreEqual(icon, view.Icon);
                Assert.AreEqual(expected.Replace('\n', ' '), view.Text);
                var lines = NotificationBox.WrapMessage(view.Text);
                Assert.IsLessThanOrEqualTo(5, lines.Length);
                Assert.IsTrue(lines.All(line => line.Length <= MessageText.Columns));
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentUICulture = culture;
                Wimpeltal.Localization.Strings.Culture = resources;
            }
        }

        static (Game Game, Player Player, Inventory Inventory) CreateRoadSettlement(PlayerFace face = PlayerFace.You, Random seed = null)
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map, seed);
            game.CreateBuilding(0);
            game.CreateFlag(0);
            game.CreateSerf(0);
            var player = game.InsertPlayer(0, 0, 10);
            player.InitView(PlayerInfo.PlayerColors[0], face);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(game.Map.Position(16, 16), player));
            var inventory = game.GetPlayerInventories(player).Single();
            BeginnerHints.Watch(game, player); // as Interface.SetPlayer does for the viewer
            return (game, player, inventory);
        }

        static Building BuildFinished(Game game, Player player, uint column, uint row, Building.Type type)
        {
            var building = game.PlaceBuilding(game.Map.Position(column, row), type, player);
            Assert.IsNotNull(building, type.ToString());
            while (!building.IsDone)
                building.BuildProgress();
            return building;
        }

        // A straight road to the right from a flag to the flag of the building.
        static void Connect(Game game, Player player, uint start, Building building)
        {
            var map = game.Map;
            var road = new Road();
            road.Start(start);
            for (var pos = start; pos != game.GetFlag(building.FlagIndex).Position; pos = map.MoveRight(pos))
                road.Extend(map, Direction.Right);
            Assert.IsTrue(game.BuildRoad(road, player));
        }

        static void Advance(Game game, uint seconds, Func<bool> done = null)
        {
            uint end = game.GameTime + seconds;
            for (int updates = 0; game.GameTime < end && done?.Invoke() != true && updates < 200_000; ++updates)
                game.Update();
        }
    }
}
