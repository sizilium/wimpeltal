using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;

namespace Wimpeltal.Test.Core
{
    /// <summary>
    /// 2.3.77, package I1: beginner hints (notification types 23 to 26) never reach a
    /// save. A 2.3.76 build has no letter for them and would crash when such mail is
    /// opened (<see cref="NotificationBox.GetView"/>), and the save format stays 2, so
    /// it could not know. Reading drops hints and unknown IDs, so a save written by the
    /// morning build of 2026-12-15 (which stored unread hints) loads safely too.
    /// </summary>
    [TestClass]
    public class HintMailSaveTests
    {
        const string Seed = "8667715887436237";

        // The letters a 2.3.76 NotificationBox has a view for.
        static readonly int[] OldReaderTypes = [0, 1, 2, 3, 4, 6, 7, 8, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22];

        static (Game Game, Player Human) Start()
        {
            var game = HeadlessGame.Create(Seed, playerCount: 2);
            for (int updates = 0; game.GameTime < 300 && updates < 30_000; ++updates)
                game.Update();
            var human = game.GetPlayer(0);
            Assert.IsTrue(human.HasCastle);
            human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            human.AI = null;
            return (game, human);
        }

        static byte[] Save(Game game)
        {
            using var stream = new MemoryStream();
            GameSave.Write(stream, game);
            return stream.ToArray();
        }

        static string PlayerSection(string text, int index)
        {
            int start = text.IndexOf($"[player {index}]", StringComparison.Ordinal);
            Assert.IsGreaterThanOrEqualTo(0, start);
            int end = text.IndexOf("\n[", start + 1, StringComparison.Ordinal);
            return end < 0 ? text[start..] : text[start..end];
        }

        static int[] MessageTypes(string section)
        {
            var match = Regex.Match(section, @"^  messages = ([0-9,]*)\r?$", RegexOptions.Multiline);
            if (!match.Success) return [];
            var values = match.Groups[1].Value.Split(',').Select(int.Parse).ToArray();
            return values.Where((_, i) => i % 3 == 0).ToArray();
        }

        static void AddAllHints(Player human)
        {
            foreach (var kind in BeginnerHints.Kinds)
                human.AddNotification(kind, human.CastlePosition, 0);
        }

        [TestMethod]
        public void AnUnreadHintLeavesTheSaveByteForByteUnchanged()
        {
            var (game, human) = Start();
            try
            {
                // No new mail: the hint must not set the "new mail" flag either.
                human.CollectNewMessages(_ => true);
                while (human.HasAnyNotification) human.PopNotification();
                var without = Save(game);
                AddAllHints(human);
                Assert.IsTrue(human.HasNotifications, "The hints are real, unread letters in the game.");
                CollectionAssert.AreEqual(without, Save(game), "Only the hints differ, and they are not written.");

                // Unread ordinary mail before and after the hints keeps its order and flag.
                human.AddNotification(Notification.Type.NewStock, human.CastlePosition, 0);
                AddAllHints(human);
                human.AddNotification(Notification.Type.FoundGold, human.CastlePosition, 0);
                var mixed = Save(game);
                var text = Encoding.ASCII.GetString(mixed);
                var section = PlayerSection(text, 0);
                CollectionAssert.AreEqual(new[] { (int)Notification.Type.NewStock, (int)Notification.Type.FoundGold },
                    MessageTypes(section));
                Assert.AreNotEqual(0, int.Parse(Regex.Match(section, @"flags = (\d+)").Groups[1].Value) & 0x08,
                    "Unread ordinary mail still sets the new-mail flag.");
            }
            finally { game.Close(); }
        }

        // Every letter type the current build writes is one a 2.3.76 reader can show.
        [TestMethod]
        public void EveryWrittenLetterTypeIsKnownTo2376()
        {
            foreach (Notification.Type type in Enum.GetValues<Notification.Type>())
                Assert.AreEqual(Array.IndexOf(OldReaderTypes, (int)type) >= 0, Notification.IsStored(type), type.ToString());

            var (game, human) = Start();
            try
            {
                foreach (Notification.Type type in Enum.GetValues<Notification.Type>())
                    human.AddNotification(type, human.CastlePosition, 0);
                foreach (var player in game.Players)
                    foreach (int type in MessageTypes(PlayerSection(Encoding.ASCII.GetString(Save(game)), (int)player.Index)))
                        Assert.IsTrue(Array.IndexOf(OldReaderTypes, type) >= 0, $"player {player.Index} type {type}");
                Assert.AreEqual(OldReaderTypes.Length,
                    MessageTypes(PlayerSection(Encoding.ASCII.GetString(Save(game)), 0)).Distinct().Count());
            }
            finally { game.Close(); }
        }

        // A save of the morning build (unread hints stored) or of any future build with
        // a newer letter type: those letters are dropped, the others stay in order.
        [TestMethod]
        public void HintsAndUnknownLettersInASaveAreDroppedOnLoad()
        {
            var (game, human) = Start();
            Game loaded = null;
            try
            {
                while (human.HasAnyNotification) human.PopNotification();
                human.AddNotification(Notification.Type.NewStock, human.CastlePosition, 0);
                human.AddNotification(Notification.Type.FoundCoal, human.CastlePosition, 0);
                var text = Encoding.ASCII.GetString(Save(game));
                var section = PlayerSection(text, 0);
                var line = Regex.Match(section, @"^  messages = ([0-9,]*)", RegexOptions.Multiline);
                Assert.IsTrue(line.Success);
                uint at = human.CastlePosition;
                var original = line.Groups[1].Value.Split(',');
                string injected = $"  messages = 23,{at},0,{string.Join(",", original.Take(3))},9,{at},0,26,{at},0," +
                    $"{string.Join(",", original.Skip(3))},99,{at},0,5,{at},0,24,{at},0";
                var patched = text.Replace(section, section.Replace(line.Value, injected));
                Assert.AreNotEqual(text, patched);

                loaded = HeadlessGame.Load(new MemoryStream(Encoding.ASCII.GetBytes(patched)));
                var player = loaded.GetPlayer(0);
                var kinds = Enumerable.Range(0, 2).Select(_ => player.PopNotification().NotificationType).ToArray();
                CollectionAssert.AreEqual(new[] { Notification.Type.NewStock, Notification.Type.FoundCoal }, kinds);
                Assert.IsFalse(player.HasAnyNotification);
                Assert.IsTrue(player.HasNotifications);
            }
            finally
            {
                loaded?.Close();
                game.Close();
            }
        }

        // The three historic fixtures still load, and saving them again writes only
        // letters a 2.3.76 reader knows.
        [TestMethod]
        [DataRow("format-0.save.gz")]
        [DataRow("format-1.save.gz")]
        [DataRow("format-2.save.gz")]
        public void HistoricFixturesStillLoadAndResaveOnlyKnownLetters(string name)
        {
            using var file = typeof(HintMailSaveTests).Assembly.GetManifestResourceStream(name);
            Assert.IsNotNull(file, name);
            using var gzip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress);
            using var copy = new MemoryStream();
            gzip.CopyTo(copy);
            copy.Position = 0;
            var game = HeadlessGame.Load(copy);
            try
            {
                var text = Encoding.ASCII.GetString(Save(game));
                foreach (var player in game.Players)
                    foreach (int type in MessageTypes(PlayerSection(text, (int)player.Index)))
                        Assert.IsTrue(Array.IndexOf(OldReaderTypes, type) >= 0, $"{name} player {player.Index} type {type}");
            }
            finally { game.Close(); }
        }
    }
}
