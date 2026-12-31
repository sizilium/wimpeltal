using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    /// <summary>A3: rolling quick save and the save list summary.</summary>
    [TestClass]
    public class SaveListTests
    {
        sealed class FolderStore : GameStore
        {
            public FolderStore(string path) : base(path) { }
        }

        sealed class TemporaryFolder : IDisposable
        {
            public string Path { get; } = Directory.CreateTempSubdirectory("wimpeltal-savelist-test-").FullName;
            public void Dispose() => Directory.Delete(Path, recursive: true);
        }

        [TestMethod]
        public void RepeatedQuickSavesOfOneSessionReplaceOneFile()
        {
            using var folder = new TemporaryFolder();
            // A quick save of an earlier session must never be replaced.
            string earlier = System.IO.Path.Combine(folder.Path, "quicksave-01-01-20-10-00-00.save");
            File.WriteAllText(earlier, "earlier session");
            var manager = new GameManager(new FolderStore(folder.Path));
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("8667715887436237")));
            try
            {
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                string first = manager.GetCurrentQuickSaveFile();
                Assert.IsNotNull(first);
                Assert.AreNotEqual(earlier, first);
                manager.GetCurrentGame().Update();
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                Assert.IsTrue(manager.SaveCurrentGame());
                Assert.AreEqual(first, manager.GetCurrentQuickSaveFile());
                var quick = Directory.GetFiles(folder.Path, "quicksave-*.save").OrderBy(p => p).ToArray();
                Assert.AreEqual(2, quick.Length, string.Join(", ", quick));
                Assert.AreEqual("earlier session", File.ReadAllText(earlier));
                Assert.IsNull(manager.GetCurrentGameSaveFile());
                Assert.AreNotEqual(GameStore.SaveSummary.Unknown, GameStore.ReadSummary(first));
            }
            finally
            {
                manager.CloseGame();
            }
            Assert.IsNull(manager.GetCurrentQuickSaveFile());
        }

        [TestMethod]
        public void ANewSessionStartsItsOwnQuickSave()
        {
            using var folder = new TemporaryFolder();
            var manager = new GameManager(new FolderStore(folder.Path));
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("8667715887436237")));
            Assert.IsTrue(manager.QuickSaveCurrentGame());
            string first = manager.GetCurrentQuickSaveFile();
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("8667715887436237")));
            try
            {
                Assert.IsNull(manager.GetCurrentQuickSaveFile());
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                Assert.AreNotEqual(first, manager.GetCurrentQuickSaveFile());
                Assert.AreEqual(2, Directory.GetFiles(folder.Path, "quicksave-*.save").Length);
            }
            finally
            {
                manager.CloseGame();
            }
        }

        // R1: if the rolling file cannot be replaced, the quick save falls back to a
        // new file instead of failing for the rest of the session, and the file that
        // could not be replaced stays as it is.
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void AQuickSaveThatCannotReplaceItsRollingFileWritesANewOne(bool garbage)
        {
            using var folder = new TemporaryFolder();
            var store = new FolderStore(folder.Path);
            var manager = new GameManager(store);
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("8667715887436237")));
            try
            {
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                string rolling = manager.GetCurrentQuickSaveFile();
                byte[] kept;
                if (garbage)
                {
                    // Fails SaveFormat.Read in EnsureCanReplace.
                    File.WriteAllText(rolling, "[game 0]\n  broken");
                }
                else
                {
                    // A slot that failed to load stays protected even with valid content.
                    byte[] valid = File.ReadAllBytes(rolling);
                    File.WriteAllText(rolling, "garbage");
                    Assert.IsFalse(store.Load(rolling, () => new Game(null, null), out _));
                    File.WriteAllBytes(rolling, valid);
                }
                kept = File.ReadAllBytes(rolling);

                manager.GetCurrentGame().Update();
                Assert.IsTrue(manager.QuickSaveCurrentGame(), "The quick save falls back to a new file.");
                string fresh = manager.GetCurrentQuickSaveFile();
                Assert.AreNotEqual(rolling, fresh);
                CollectionAssert.AreEqual(kept, File.ReadAllBytes(rolling), "The old file is untouched.");
                Assert.AreNotEqual(GameStore.SaveSummary.Unknown, GameStore.ReadSummary(fresh));

                // The next quick save rolls on the new file.
                manager.GetCurrentGame().Update();
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                Assert.AreEqual(fresh, manager.GetCurrentQuickSaveFile());
                Assert.AreEqual(2, Directory.GetFiles(folder.Path, "quicksave-*.save").Length);
            }
            finally
            {
                manager.CloseGame();
            }
        }

        // The browser store reports "changed in another tab" only when the write
        // commits (LastPersistence), after Save accepted it.
        sealed class CommitStore : GameStore, IAsyncSaveStore
        {
            public CommitStore(string path) : base(path) { }
            public Task<bool> LastPersistence { get; private set; } = Task.FromResult(true);
            public TaskCompletionSource<bool> Pending;
            public string Refuse;

            public override bool Save(string path, Game game, bool overwrite = true)
            {
                if (path == Refuse)
                {
                    Pending = new TaskCompletionSource<bool>();
                    LastPersistence = Pending.Task;
                    return true;
                }
                bool saved = base.Save(path, game, overwrite);
                LastPersistence = Task.FromResult(saved);
                return saved;
            }
        }

        [TestMethod]
        public void ARollingSaveRefusedAtCommitFallsBackToANewFile()
        {
            using var folder = new TemporaryFolder();
            var store = new CommitStore(folder.Path);
            var manager = new GameManager(store);
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("8667715887436237")));
            try
            {
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                string rolling = manager.GetCurrentQuickSaveFile();
                store.Refuse = rolling;
                var save = manager.SaveCurrentGameAsync(quick: true);
                Assert.IsFalse(save.IsCompleted, "Waits for the commit.");
                store.Pending.SetResult(false);
                Assert.IsTrue(save.GetAwaiter().GetResult(), "Falls back to a new file.");
                Assert.AreNotEqual(rolling, manager.GetCurrentQuickSaveFile());
                Assert.IsTrue(File.Exists(manager.GetCurrentQuickSaveFile()));
            }
            finally
            {
                manager.CloseGame();
            }
        }

        // A named save is never replaced by a quick save, even if the player gave it
        // the name of the rolling file.
        [TestMethod]
        public void ANamedSaveOverTheRollingFileIsNotReplacedByTheNextQuickSave()
        {
            using var folder = new TemporaryFolder();
            var manager = new GameManager(new FolderStore(folder.Path));
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("8667715887436237")));
            try
            {
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                string rolling = manager.GetCurrentQuickSaveFile();
                string named = System.IO.Path.Combine(folder.Path, "Anna.save");
                manager.GetCurrentGame().Update();
                Assert.IsTrue(manager.SaveCurrentGame(named));
                manager.GetCurrentGame().Update();
                Assert.IsTrue(manager.SaveCurrentGame(rolling), "The player saves under the rolling name.");
                byte[] chosen = File.ReadAllBytes(rolling);
                byte[] namedBytes = File.ReadAllBytes(named);

                manager.GetCurrentGame().Update();
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                Assert.AreNotEqual(rolling, manager.GetCurrentQuickSaveFile());
                Assert.AreNotEqual(named, manager.GetCurrentQuickSaveFile());
                CollectionAssert.AreEqual(chosen, File.ReadAllBytes(rolling));
                CollectionAssert.AreEqual(namedBytes, File.ReadAllBytes(named));
            }
            finally
            {
                manager.CloseGame();
            }
        }

        // After loading a different game the next quick save is a new file: neither
        // the rolling file of the previous game nor the file just loaded.
        [TestMethod]
        public void AfterLoadingAnotherGameTheNextQuickSaveIsANewFile()
        {
            using var folder = new TemporaryFolder();
            var manager = new GameManager(new FolderStore(folder.Path));
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("2831713285431227")));
            string other = System.IO.Path.Combine(folder.Path, "other.save");
            Assert.IsTrue(manager.SaveCurrentGame(other));
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("8667715887436237")));
            try
            {
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                string rolling = manager.GetCurrentQuickSaveFile();
                byte[] rollingBytes = File.ReadAllBytes(rolling);
                byte[] otherBytes = File.ReadAllBytes(other);

                Viewer viewer = null;
                Assert.IsTrue(manager.LoadGame(other, null, null, ref viewer));
                Assert.IsNull(manager.GetCurrentQuickSaveFile());
                manager.GetCurrentGame().Update();
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                string next = manager.GetCurrentQuickSaveFile();
                Assert.AreNotEqual(rolling, next);
                Assert.AreNotEqual(other, next);
                CollectionAssert.AreEqual(rollingBytes, File.ReadAllBytes(rolling));
                CollectionAssert.AreEqual(otherBytes, File.ReadAllBytes(other));
                Assert.AreEqual(other, manager.GetCurrentGameSaveFile());
            }
            finally
            {
                manager.CloseGame();
            }
        }

        [TestMethod]
        public void SummaryReadsTheHeadOfEveryPublishedFormat()
        {
            foreach (int format in new[] { 0, 1, 2 })
            {
                using var file = typeof(SaveListTests).Assembly.GetManifestResourceStream($"format-{format}.save.gz");
                using var stream = new GZipStream(file, CompressionMode.Decompress);
                using var reader = new StreamReader(stream);
                var buffer = new char[4096];
                var head = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
                var summary = GameStore.ParseSummary(head);
                Assert.AreEqual((int)Game.GameType.OnePlayer, summary.GameType, $"format {format}");
                Assert.AreEqual(0, summary.MissionLevel);
                Assert.AreEqual(new[] { 360L, 420L, 0L }[format], summary.GameSeconds, $"format {format}");
            }
        }

        [TestMethod]
        public void SummaryOfMissionsOldTextAndUnreadableFiles()
        {
            var mission = GameStore.ParseSummary("[game 0]\n  save_format = 2\n  game_type = 0\n  tutorial_level = 0\n  mission_level = 4\n  game_time = 3725\n[player 0]\n  game_time = 9\n");
            Assert.AreEqual(new GameStore.SaveSummary(0, 4, 0, 3725), mission);
            // Older saves have no game type of their own: free game, no time.
            Assert.AreEqual(new GameStore.SaveSummary(2, 0, 0, -1), GameStore.ParseSummary("[game 0]\r\n  map.size = 3\r\n  game_type = 0\r\n"));
            Assert.AreEqual(GameStore.SaveSummary.Unknown, GameStore.ParseSummary("\0\u0001binary"));
            Assert.AreEqual(GameStore.SaveSummary.Unknown, GameStore.ParseSummary(""));
            Assert.AreEqual(GameStore.SaveSummary.Unknown, GameStore.ReadSummary(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "missing-" + Guid.NewGuid() + ".save")));
        }
    }
}
