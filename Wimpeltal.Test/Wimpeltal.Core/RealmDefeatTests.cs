using System.Globalization;
using System.IO;
using System.Linq;
using Wimpeltal.Localization;
using Wimpeltal.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    /// <summary>
    /// B1/E1: the human's castle falls while two or more rival castles stand.
    /// The castle victory rule stays as it is; the human learns of the defeat
    /// once and may keep watching or leave.
    /// </summary>
    [TestClass]
    public class RealmDefeatTests
    {
        const string Seed = "8667715887436237";

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void HumanCastleLostWithTwoRivalsLeftIsADefeatShownOnceAlsoAfterLoading()
        {
            var game = CreateWithHuman(3);
            Game loaded = null, reloaded = null;
            try
            {
                var human = game.GetPlayer(0);
                Assert.IsFalse(game.IsRealmEliminated(human));
                Assert.IsFalse(game.IsDefeatPending(human));

                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));

                // The castle rule is unchanged: two castles stand, nobody has won.
                Assert.AreEqual(-1, game.WinningPlayer);
                Assert.IsFalse(game.IsGameEndPending);
                Assert.IsTrue(human.HasCastle, "No new castle can be founded.");
                Assert.IsTrue(game.IsRealmEliminated(human));
                Assert.IsTrue(game.IsDefeatPending(human));
                Assert.IsTrue(game.TakeDefeatPending(human));
                Assert.IsFalse(game.TakeDefeatPending(human), "Exactly once.");

                // The rivals fight on; the notice does not come back while the castle burns down.
                RunFor(game, 240);
                Assert.IsFalse(game.IsDefeatPending(human));
                Assert.IsTrue(game.IsRealmEliminated(human));
                Assert.AreEqual(-1, game.WinningPlayer);

                // A save does not record whether the notice was seen (format 2):
                // a loaded game shows it once more, and only once.
                loaded = Reload(game);
                var loadedHuman = loaded.GetPlayer(0);
                Assert.IsFalse(loadedHuman.IsAI);
                Assert.IsTrue(loaded.IsRealmEliminated(loadedHuman));
                Assert.IsFalse(loaded.IsGameEndPending);
                Assert.IsTrue(loaded.TakeDefeatPending(loadedHuman));
                RunFor(loaded, 60);
                Assert.IsFalse(loaded.IsDefeatPending(loadedHuman));
                Assert.IsFalse(loaded.CanBuildCastle(loadedHuman.CastlePosition, loadedHuman));

                reloaded = Reload(loaded);
                Assert.IsTrue(reloaded.TakeDefeatPending(reloaded.GetPlayer(0)));
                Assert.IsFalse(reloaded.TakeDefeatPending(reloaded.GetPlayer(0)));
            }
            finally
            {
                reloaded?.Close();
                loaded?.Close();
                game.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void PendingDefeatSurvivesASaveBeforeItWasShown()
        {
            var game = CreateWithHuman(3);
            Game loaded = null;
            try
            {
                var human = game.GetPlayer(0);
                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
                Assert.IsTrue(game.IsDefeatPending(human));

                loaded = Reload(game);
                var loadedHuman = loaded.GetPlayer(0);
                Assert.IsTrue(loaded.IsDefeatPending(loadedHuman));
                Assert.IsTrue(loaded.TakeDefeatPending(loadedHuman));
                Assert.IsFalse(loaded.IsDefeatPending(loadedHuman));
            }
            finally
            {
                loaded?.Close();
                game.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void AnAiLosingItsCastleBringsNoDefeatForTheHuman()
        {
            var game = CreateWithHuman(3);
            try
            {
                var human = game.GetPlayer(0);
                var rival = game.GetPlayer(1);
                Assert.IsTrue(game.DemolishBuilding(rival.CastlePosition, rival));

                Assert.IsTrue(game.IsRealmEliminated(rival));
                Assert.IsFalse(game.IsDefeatPending(rival), "AIs get no notice.");
                Assert.IsFalse(game.IsRealmEliminated(human));
                Assert.IsFalse(game.IsDefeatPending(human));
                Assert.AreEqual(-1, game.WinningPlayer);
                RunFor(game, 30);
                Assert.IsFalse(game.IsDefeatPending(human));
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void TwoRealmsKeepTheWinnerResultInsteadOfADefeatNotice()
        {
            var game = CreateWithHuman(2);
            try
            {
                var human = game.GetPlayer(0);
                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));

                Assert.AreEqual(1, game.WinningPlayer);
                Assert.IsTrue(game.IsGameEndPending);
                Assert.IsFalse(game.IsDefeatPending(human), "The result dialog tells the loser.");
                RunFor(game, 30);
                Assert.IsFalse(game.IsDefeatPending(human));
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ALaterWinnerReplacesAnUnshownDefeat()
        {
            var game = CreateWithHuman(3);
            try
            {
                var human = game.GetPlayer(0);
                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
                Assert.IsTrue(game.IsDefeatPending(human));
                var rival = game.GetPlayer(1);
                Assert.IsTrue(game.DemolishBuilding(rival.CastlePosition, rival));

                Assert.AreEqual(2, game.WinningPlayer);
                Assert.IsTrue(game.IsGameEndPending);
                Assert.IsFalse(game.IsDefeatPending(human));
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        public void TheTutorialHasNoDefeat()
        {
            var game = CreateWithHuman(3);
            try
            {
                game.SetGameType((int)Game.GameType.Tutorial, 1);
                var human = game.GetPlayer(0);
                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
                Assert.IsFalse(game.IsRealmEliminated(human));
                Assert.IsFalse(game.IsDefeatPending(human));
                Assert.AreEqual(-1, game.WinningPlayer);
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        [DataRow("en")]
        [DataRow("de")]
        [DataRow("fr")]
        [DataRow("it")]
        [DataRow("es")]
        [DataRow("nl")]
        public void DefeatTextFitsTheResultBoxInEveryLanguage(string language)
        {
            string text = Strings.ResourceManager.GetString("Popup_RealmDefeated", CultureInfo.GetCultureInfo(language));
            Assert.IsNotNull(text);
            if (language != "en")
                Assert.AreNotEqual(Strings.ResourceManager.GetString("Popup_RealmDefeated", CultureInfo.InvariantCulture), text);
            int[] rows = [15, 25, 35, 45, 55];
            var layout = PopupBox.GetCenteredParagraphLayout(text, rows).ToArray();
            Assert.AreEqual(text, string.Join(" ", layout.Select(line => line.Text)));
            foreach (var line in layout)
                Assert.IsLessThanOrEqualTo(136, line.X + line.Text.Length * 8);
        }

        // Item 5: the class of the Spanish "¡" in all six languages, including the
        // German and English texts that LanguageTextTests does not cover.
        [TestMethod]
        [DataRow("en")]
        [DataRow("de")]
        [DataRow("fr")]
        [DataRow("it")]
        [DataRow("es")]
        [DataRow("nl")]
        public void LegacyFontTextsUseOnlyGlyphsTheFontHas(string language)
        {
            var culture = CultureInfo.GetCultureInfo(language);
            var set = Strings.ResourceManager.GetResourceSet(language == "en" ? CultureInfo.InvariantCulture : culture, true, false);
            Assert.IsNotNull(set);
            int checkedTexts = 0;
            foreach (System.Collections.DictionaryEntry entry in set)
            {
                string key = (string)entry.Key;
                if (key.Split('_')[0] is not ("Popup" or "Vote" or "Notification" or "Setup"))
                    continue;
                string value = string.Format(culture, (string)entry.Value, 1, 40, 4, 4);
                foreach (char glyph in value.Where(c => c != '?' && !char.IsWhiteSpace(c)))
                {
                    Assert.IsLessThanOrEqualTo(255, (int)glyph, $"{key}: {glyph}");
                    Assert.AreNotEqual(42u, Render.TextRenderer.MapCharacterToSpriteIndex((byte)glyph), $"{key}: {glyph}");
                }
                ++checkedTexts;
            }
            Assert.IsGreaterThan(50, checkedTexts);
        }

        // R1: IsRealmEliminated is O(1) for a standing castle and keeps a found "out"
        // for the tick. Compared with the scan of 2.3.77 (morning) for every realm at
        // every game second: before founding, while castles burn, after they are gone
        // and after loading a save without them. The reference passes before the
        // change by nature; the test guards that the fast path never changes a result.
        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void FastAnswerEqualsTheScanOfAllBuildingsAtEveryGameSecond()
        {
            static bool Scan(Game g, Player p) =>
                p != null && p.HasCastle && p.IsInGame && g.GameTypeValue != (int)Game.GameType.Tutorial &&
                !g.Buildings.Any(b => b.Player == p.Index && b.BuildingType == Building.Type.Castle && !b.IsBurning);

            int compared = 0, outSeen = 0, burningSeen = 0, foundingSeen = 0;
            void Compare(Game g, string phase)
            {
                foreach (var player in g.Players)
                {
                    bool expected = Scan(g, player);
                    Assert.AreEqual(expected, g.IsRealmEliminated(player), $"{phase} player {player.Index} at {g.GameTime} s");
                    Assert.AreEqual(expected, g.IsRealmEliminated(player), $"{phase} player {player.Index} asked twice");
                    Assert.AreEqual(player.IsAI || !expected, g.TakesOrders(player), $"{phase} orders of {player.Index}");
                    ++compared;
                    if (expected) ++outSeen;
                    if (!player.HasCastle) ++foundingSeen;
                    if (player.HasCastle && player.CastlePosition < g.Map.TileCount && g.GetBuildingAtPosition(player.CastlePosition) is { IsBurning: true })
                        ++burningSeen;
                }
            }
            void Run(Game g, uint seconds, string phase)
            {
                uint end = g.GameTime + seconds;
                Compare(g, phase);
                for (int updates = 0; g.GameTime < end && updates < 60_000; ++updates)
                {
                    uint second = g.GameTime;
                    g.Update();
                    if (g.GameTime != second)
                        Compare(g, phase);
                }
                Assert.AreEqual(end, g.GameTime, phase);
            }

            var game = HeadlessGame.Create(Seed, playerCount: 4);
            Game loaded = null;
            try
            {
                // All realms found their castles during the first minutes, then slot 0
                // becomes the human, as in RealmDefeatTests.CreateWithHuman.
                Run(game, 600, "founding");
                Assert.IsTrue(game.Players.All(p => p.HasCastle));
                var human = game.GetPlayer(0);
                human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                human.AI = null;
                Compare(game, "human");

                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
                var rival = game.GetPlayer(2);
                Assert.IsTrue(game.DemolishBuilding(rival.CastlePosition, rival));
                Run(game, 300, "burning");

                loaded = Reload(game);
                Assert.IsNull(loaded.StandingCastle(loaded.GetPlayer(2)));
                Assert.IsNotNull(loaded.StandingCastle(loaded.GetPlayer(1)));
                Run(loaded, 120, "loaded");
                Assert.IsTrue(loaded.IsRealmEliminated(loaded.GetPlayer(0)));
                Assert.IsTrue(loaded.IsRealmEliminated(loaded.GetPlayer(2)));
                Assert.IsFalse(loaded.IsRealmEliminated(loaded.GetPlayer(1)));
            }
            finally
            {
                loaded?.Close();
                game.Close();
            }

            Assert.IsGreaterThan(0, foundingSeen, "Realms before founding were compared.");
            Assert.IsGreaterThan(0, burningSeen, "Burning castles were compared.");
            Assert.IsGreaterThan(100, outSeen, "Eliminated realms were compared.");
            Assert.IsGreaterThan(3000, compared);
        }

        static Game CreateWithHuman(int players)
        {
            var game = HeadlessGame.Create(Seed, playerCount: players);
            for (int updates = 0; game.GameTime < 600 && updates < 30_000; ++updates)
                game.Update();
            Assert.IsTrue(game.Players.All(player => player.HasCastle &&
                game.GetBuildingAtPosition(player.CastlePosition) is { BuildingType: Building.Type.Castle }));
            // Slot 0 is the human, as in every real game.
            var human = game.GetPlayer(0);
            human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            human.AI = null;
            Assert.IsFalse(human.IsAI);
            return game;
        }

        static void RunFor(Game game, uint seconds)
        {
            uint end = game.GameTime + seconds;
            for (int updates = 0; game.GameTime < end && updates < 30_000; ++updates)
                game.Update();
            Assert.AreEqual(end, game.GameTime);
        }

        static Game Reload(Game game)
        {
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            save.Position = 0;
            return HeadlessGame.Load(save);
        }
    }
}
