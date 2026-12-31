using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Wimpeltal.Localization;
using Wimpeltal.Render;
using Wimpeltal.UI;
using System.Collections;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    [DoNotParallelize]
    public class LanguageTextTests
    {
        string directory;
        string snapshot;
        CultureInfo originalResourceCulture;
        CultureInfo originalCulture;
        CultureInfo originalUICulture;

        [TestInitialize]
        public void SaveSettings()
        {
            directory = Path.Combine(Path.GetTempPath(), "wimpeltal-language-" + Guid.NewGuid());
            Directory.CreateDirectory(directory);
            snapshot = Path.Combine(directory, "original.cfg");
            originalResourceCulture = Strings.Culture;
            originalCulture = CultureInfo.CurrentCulture;
            originalUICulture = CultureInfo.CurrentUICulture;
            Assert.IsTrue(UserConfig.Save(snapshot));
        }

        [TestCleanup]
        public void RestoreSettings()
        {
            Assert.IsTrue(UserConfig.Load(snapshot));
            Strings.Culture = originalResourceCulture;
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUICulture;
            Directory.Delete(directory, true);
        }

        [TestMethod]
        [DataRow("Siedler")]
        [DataRow("freeserf")]
        public void OldServerAndLogDefaultsChangeWithoutOverwritingCustomSettings(string previous)
        {
            string path = Path.Combine(directory, "migration.cfg");
            File.WriteAllText(path, $"[logging]\nlog_file = {previous}.log\n[multiplayer]\nserver_name = {previous}\n");
            Assert.IsTrue(UserConfig.Load(path));
            Assert.AreEqual("Wimpeltal", UserConfig.Multiplayer.ServerName);
            Assert.AreEqual("Wimpeltal.log", UserConfig.Logging.LogFileName);
            File.WriteAllText(path, "[logging]\nlog_file = custom.log\n[multiplayer]\nserver_name = Waldburg\n");
            Assert.IsTrue(UserConfig.Load(path));
            Assert.AreEqual("Waldburg", UserConfig.Multiplayer.ServerName);
            Assert.AreEqual("custom.log", UserConfig.Logging.LogFileName);
        }

        [TestMethod]
        [DataRow("it", "Nuova partita", "Italiano")]
        [DataRow("fr", "Nouvelle partie", "Français")]
        [DataRow("es", "Nueva partida", "Español")]
        [DataRow("nl", "Nieuw spel", "Nederlands")]
        public void LocalizedMenus_UseSupportedGlyphsAndFitDialogs(string language, string title, string name)
        {
            UserConfig.Game.Language = language;
            Assert.AreEqual(title, Strings.Setup_NewGame);
            Assert.AreEqual(name, LanguageSettings.DisplayName);
            var localized = Strings.ResourceManager.GetResourceSet(Strings.Culture, true, false);
            Assert.IsNotNull(localized);
            foreach (DictionaryEntry entry in localized)
            {
                string key = (string)entry.Key;
                if (key.Split('_')[0] is not ("Popup" or "Vote" or "Notification" or "Setup"))
                    continue;
                string value = string.Format(Strings.Culture, (string)entry.Value, 1, 40, 4, 4);
                foreach (char glyph in value.Where(c => c != '?' && !char.IsWhiteSpace(c)))
                    Assert.AreNotEqual(42u, TextRenderer.MapCharacterToSpriteIndex(checked((byte)glyph)), $"{key}: {glyph}");
                if (key.StartsWith("Notification_", StringComparison.Ordinal))
                    Assert.AreEqual(value, string.Join(" ", NotificationBox.WrapMessage(value)), key);
                if (key.StartsWith("Vote_Question_", StringComparison.Ordinal))
                {
                    string question = string.Format(Strings.Culture, (string)entry.Value,
                        string.Format(Strings.Culture, Strings.Vote_PlayerName, 4), 40);
                    Assert.AreEqual(question, string.Join(" ", VoteBox.WrapMessage(question)), key);
                }
                if (key.StartsWith("Popup_Messages", StringComparison.Ordinal) && key != "Popup_Messages")
                    Assert.IsLessThanOrEqualTo(5, value.Length, key);
                int rows = key switch
                {
                    "Popup_CarrierSpeed" or "Popup_CarrierAdvanced" or "Popup_CarrierTraining" or
                    "Popup_ArenaWaiting" or "Popup_ArenaTravelling" or "Popup_ArenaDuel" => 3,
                    "Popup_CarrierHelperInfo" => 5,
                    "Popup_CarrierNoResidence" => 6,
                    _ => 0
                };
                if (rows > 0)
                    Assert.AreEqual(value, string.Join(" ", PopupBox.GetParagraphLayout(value, 8, 36, rows, key)
                        .Select(line => line.Text)), key);
            }
        }

        [TestMethod]
        [DataRow("system")]
        [DataRow("en")]
        [DataRow("de")]
        [DataRow("it")]
        [DataRow("fr")]
        [DataRow("es")]
        [DataRow("nl")]
        [DataRow("pt")]
        [DataRow("pl")]
        [DataRow("tr")]
        [DataRow("sv")]
        [DataRow("zh")]
        [DataRow("hi")]
        [DataRow("ar")]
        public void Language_RoundTripsThroughConfig(string language)
        {
            string filename = Path.Combine(directory, "user.cfg");
            Assert.IsTrue(UserConfig.SaveLanguage(language, filename));
            var config = new ConfigFile();
            Assert.IsTrue(config.Load(filename));
            Assert.AreEqual(language, config.Value("game", "language", ""));

            UserConfig.Game.Language = LanguageSettings.Next(language);
            Assert.IsTrue(UserConfig.Load(filename));
            Assert.AreEqual(language, UserConfig.Game.Language);
            Assert.AreEqual(language == "system" ? LanguageSettings.SystemCulture.Name : language, Strings.Culture.Name);
        }

        [TestMethod]
        public void ExistingConfigWithoutLanguage_UsesSystemDefault()
        {
            string filename = Path.Combine(directory, "legacy.cfg");
            File.WriteAllText(filename, "[game]\noptions = 0\n");
            UserConfig.Game.Language = "de";
            Assert.IsTrue(UserConfig.Load(filename));
            Assert.AreEqual("system", UserConfig.Game.Language);
            Assert.AreEqual(LanguageSettings.SystemCulture, Strings.Culture);
        }

        [TestMethod]
        public void MissingConfig_CreatesPersistedSystemDefault()
        {
            string filename = Path.Combine(directory, "new.cfg");
            UserConfig.Game.Language = "de";
            Assert.IsFalse(UserConfig.Load(filename));
            Assert.AreEqual("system", UserConfig.Game.Language);
            Assert.IsTrue(File.Exists(filename));
            Assert.IsTrue(UserConfig.Load(filename));
            Assert.AreEqual("system", UserConfig.Game.Language);
        }

        [TestMethod]
        [DataRow("unknown")]
        [DataRow("de-DE")]
        [DataRow("")]
        public void UnsupportedConfigLanguage_UsesLoggedSystemFallback(string language)
        {
            string filename = Path.Combine(directory, "invalid.cfg");
            File.WriteAllText(filename, "[game]\nlanguage = " + language + "\n");
            UserConfig.Game.Language = "de";
            Assert.IsTrue(UserConfig.Load(filename));
            Assert.AreEqual("system", UserConfig.Game.Language);
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("xx")]
        public void InvalidProgrammaticPreference_IsRejected(string language)
        {
            UserConfig.Game.Language = "en";
            Assert.ThrowsExactly<ArgumentException>(() => UserConfig.Game.Language = language);
            Assert.AreEqual("en", UserConfig.Game.Language);
        }

        [TestMethod]
        public void SaveFailure_RestoresPreviousLanguage()
        {
            UserConfig.Game.Language = "en";
            Assert.IsFalse(UserConfig.SaveLanguage("de", directory));
            Assert.AreEqual("en", UserConfig.Game.Language);
            Assert.AreEqual("New game", Strings.Setup_NewGame);
        }

        [TestMethod]
        public async Task ExplicitLanguage_OverridesCultureOnExistingAndNewThreads()
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            UserConfig.Game.Language = "en";
            Assert.AreEqual("New game", Strings.Setup_NewGame);
            Assert.AreEqual("New game", await Task.Run(() => Strings.Setup_NewGame));

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            UserConfig.Game.Language = "de";
            Assert.AreEqual("Neues Spiel", Strings.Setup_NewGame);
            Assert.AreEqual("Neues Spiel", await Task.Run(() => Strings.Setup_NewGame));
            Assert.AreEqual("Ihre Siedlung wird angegriffen", Strings.Notification_UnderAttack);
            Assert.AreEqual("fr-FR", CultureInfo.CurrentCulture.Name);
        }

        [TestMethod]
        public void SwitchingLanguage_RefreshesResourcesAndRestoresSystemChoice()
        {
            UserConfig.Game.Language = "en";
            int revision = LanguageSettings.Revision;
            UserConfig.Game.Language = "de";
            Assert.IsGreaterThan(revision, LanguageSettings.Revision);
            Assert.AreEqual("Sprache", Strings.Popup_Language);
            Assert.AreEqual("Deutsch", LanguageSettings.DisplayName);

            UserConfig.Game.Language = "en";
            Assert.AreEqual("Language", Strings.Popup_Language);
            Assert.AreEqual("English", LanguageSettings.DisplayName);
            UserConfig.Game.Language = "system";
            Assert.AreEqual(LanguageSettings.SystemCulture, Strings.Culture);

            revision = LanguageSettings.Revision;
            UserConfig.Game.Language = "system";
            Assert.AreEqual(revision, LanguageSettings.Revision);
        }

        [TestMethod]
        [DataRow("system", "en")]
        [DataRow("en", "de")]
        [DataRow("de", "it")]
        [DataRow("it", "fr")]
        [DataRow("fr", "es")]
        [DataRow("es", "nl")]
        [DataRow("nl", "pt")]
        [DataRow("pt", "pl")]
        [DataRow("pl", "tr")]
        [DataRow("tr", "sv")]
        [DataRow("sv", "zh")]
        [DataRow("zh", "hi")]
        [DataRow("hi", "ar")]
        [DataRow("ar", "system")]
        public void Selector_CyclesAllSupportedPreferences(string current, string next)
        {
            Assert.AreEqual(next, LanguageSettings.Next(current));
            Assert.AreEqual(current, LanguageSettings.Previous(next));
        }

        [TestMethod]
        public void Selector_RejectsUnsupportedPreferencesInBothDirections()
        {
            Assert.ThrowsExactly<ArgumentException>(() => LanguageSettings.Next("xx"));
            Assert.ThrowsExactly<ArgumentException>(() => LanguageSettings.Previous("xx"));
        }

        [TestMethod]
        [DataRow("en")]
        [DataRow("de")]
        [DataRow("it")]
        [DataRow("fr")]
        [DataRow("es")]
        [DataRow("nl")]
        [DataRow("system")]
        public void SelectorLabels_FitBeforeTheButton(string language)
        {
            UserConfig.Game.Language = language;
            Assert.IsTrue(16 + Strings.Popup_Language.Length * 8 <= 136);
            Assert.IsTrue(16 + LanguageSettings.DisplayName.Length * 8 <= 96);
        }
    }
}
