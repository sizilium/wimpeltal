using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Wimpeltal.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class SavegameCompatibilityTests
    {
        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void LegacyPositionRemindersAreDiscardedWithoutLosingOtherMessages()
        {
            using var folder = new TemporaryFolder();
            string path = Path.Combine(folder.Path, "legacy-reminders.save");
            var game = HeadlessGame.Create("8667715887436237");
            Assert.IsTrue(GameStore.Instance.Save(path, game));
            game.Close();
            string save = File.ReadAllText(path).Replace("[player 0]",
                "[player 0]\n  timers = 1,123,999,456\n  messages = 5,123,0,4,222,0,5,456,0");
            File.WriteAllText(path, save);
            var loaded = HeadlessGame.Load(path);
            try
            {
                var player = loaded.GetPlayer(0);
                Assert.AreEqual(Notification.Type.MineEmpty, player.PopNotification().NotificationType);
                for (int i = 0; i < 10; i++) loaded.Update();
                Assert.IsFalse(player.HasAnyNotification);
                Assert.IsTrue(GameStore.Instance.Save(path, loaded));
                Assert.IsFalse(File.ReadAllText(path).Contains("timers ="));
            }
            finally
            {
                loaded.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void LoadClearsMissingAndReusedSerfIndicesFromMapOccupancy()
        {
            using var folder = new TemporaryFolder();
            var game = HeadlessGame.Create("8667715887436237");
            var map = game.Map;
            uint occupied = map.Position(11, 10);
            uint missing = map.Position(12, 10);
            uint reused = map.Position(13, 10);
            var worker = game.CreateSerf();
            worker.Player = 0;
            worker.SerfType = Serf.Type.Generic;
            worker.Position = occupied;
            map.SetSerfIndex(occupied, (int)worker.Index);
            map.SetSerfIndex(missing, 62000);
            map.SetSerfIndex(reused, (int)worker.Index);
            string path = Path.Combine(folder.Path, "occupancy.save");
            Assert.IsTrue(GameStore.Instance.Save(path, game));

            var loaded = HeadlessGame.Load(path);

            Assert.AreEqual(worker.Index, loaded.Map.GetSerfIndex(occupied));
            Assert.IsFalse(loaded.Map.HasSerf(missing));
            Assert.IsFalse(loaded.Map.HasSerf(reused));
        }

        [TestMethod]
        public void LegacyArchiveLoadsPlayerAndMapFromTheirOwnBlocks()
        {
            const int mapSize = 3;
            const int headerSize = 250;
            const int playerSize = 8628;
            var geometry = new MapGeometry(mapSize);
            using var folder = new TemporaryFolder();
            var archive = new byte[160];
            Encoding.ASCII.GetBytes("Mission", archive.AsSpan(32));
            archive[47] = 1;
            File.WriteAllBytes(Path.Combine(folder.Path, "ARCHIV.DS"), archive);

            var save = new byte[headerSize + 4 * playerSize + 8 * geometry.Columns * geometry.Rows];
            save[190] = mapSize;
            save[headerSize + 130] = 0x40;
            save[headerSize + 2 * playerSize + 128] = 2;
            save[headerSize + 2 * playerSize + 130] = 0xC0;
            save[headerSize + 4 * playerSize + 1] = 7;
            save[headerSize + 4 * playerSize + 2] = 0x55;
            string savePath = Path.Combine(folder.Path, "SAVE2.DS");
            File.WriteAllBytes(savePath, save);

            using var source = new MemoryStream(save);
            var fromStream = GameSave.Load(source, legacyAmiga: true);
            try
            {
                Assert.IsTrue(source.CanRead);
                Assert.IsTrue(fromStream.IsPaused);
                Assert.AreEqual(2, fromStream.PlayerCount);
                Assert.AreEqual(7u, (uint)fromStream.Map.GetHeight(fromStream.Map.Position(0, 0)));
            }
            finally
            {
                fromStream.Close();
            }

            source.Position = 0;
            var detected = GameSave.Load(source);
            try { Assert.AreEqual(2, detected.PlayerCount); }
            finally { detected.Close(); }

            var store = new DirectoryGameStore(folder.Path);
            var entry = store.GetSavedGames().Single();
            Assert.AreEqual("Mission", entry.Name);
            Assert.AreEqual(savePath, entry.Path);
            var manager = new GameManager(store);
            Viewer viewer = null;
            Assert.IsTrue(manager.LoadGame(entry.Path, null, null, ref viewer));
            try
            {
                var game = manager.GetCurrentGame();
                Assert.AreEqual(2, game.PlayerCount);
                Assert.IsNotNull(game.GetPlayer(0));
                Assert.IsNull(game.GetPlayer(1));
                Assert.AreEqual(2u, game.GetPlayer(2).Index);
                Assert.AreEqual(7u, (uint)game.Map.GetHeight(game.Map.Position(0, 0)));

                string existingPath = Path.Combine(folder.Path, "SAVE2.save");
                File.WriteAllText(existingPath, "existing save");
                Assert.IsTrue(manager.SaveCurrentGame(UI.PopupBox.GetSaveTarget(folder.Path, entry, entry.Name)));
                string convertedPath = Path.Combine(folder.Path, "SAVE2-2.save");
                Assert.AreEqual(convertedPath, manager.GetCurrentGameSaveFile());
                CollectionAssert.AreEqual(save, File.ReadAllBytes(savePath));
                Assert.AreEqual("existing save", File.ReadAllText(existingPath));

                using (File.Open(existingPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Assert.IsFalse(manager.SaveCurrentGame(existingPath));
                    Assert.AreEqual(convertedPath, manager.GetCurrentGameSaveFile());
                }

                Assert.IsTrue(manager.SaveCurrentGame());
                Assert.IsFalse(File.Exists(Path.Combine(folder.Path, "SAVE2-3.save")));
                Assert.IsTrue(manager.LoadGame(convertedPath, null, null, ref viewer));
                Assert.AreEqual(2, manager.GetCurrentGame().PlayerCount);
                Assert.AreEqual(2u, manager.GetCurrentGame().GetPlayer(2).Index);
                Assert.IsNotNull(manager.GetCurrentGame().GetPlayer(2).AI);
            }
            finally
            {
                manager.CloseGame();
            }
        }

        [TestMethod]
        public void SaveDialogKeepsDotsAndResolvesSelectedFilesByTheirActualPath()
        {
            using var folder = new TemporaryFolder();
            string target = Path.Combine(folder.Path, "Winter.v2.save");
            Assert.AreEqual(target, UI.PopupBox.GetSaveTarget(folder.Path, null, "Winter.v2"));
            Assert.AreEqual(target, UI.PopupBox.GetSaveTarget(folder.Path, null, "Winter.v2.save"));
            Assert.IsNull(UI.PopupBox.GetSaveTarget(folder.Path, null, "  "));
            Assert.IsNull(UI.PopupBox.GetSaveTarget(folder.Path, null, ".save"));

            var repeatedExtension = new GameStore.SaveInfo { Name = "Winter.save", Path = Path.Combine(folder.Path, "Winter.save.save") };
            Assert.AreEqual(repeatedExtension.Path, UI.PopupBox.GetSaveTarget(folder.Path, repeatedExtension, repeatedExtension.Name));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public async Task PendingSaveOnlyChangesTheCurrentGameAfterCommit()
        {
            using var folder = new TemporaryFolder();
            var store = new DeferredGameStore(folder.Path);
            var manager = new GameManager(store);
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("8667715887436237")));
            try
            {
                string a = Path.Combine(folder.Path, "A.save");
                string b = Path.Combine(folder.Path, "B.save");
                var initial = manager.SaveCurrentGameAsync(a);
                Assert.IsTrue(manager.NeedSave());
                Assert.IsNull(manager.GetCurrentGameSaveFile());
                store.Commit.SetResult(true);
                Assert.IsTrue(await initial);
                Assert.IsTrue(manager.CanLeaveAfterSave);
                Assert.AreEqual(a, manager.GetCurrentGameSaveFile());
                Assert.IsFalse(manager.NeedSave());

                var failed = manager.SaveCurrentGameAsync(b);
                Assert.AreEqual(a, manager.GetCurrentGameSaveFile());
                store.Commit.SetResult(false);
                Assert.IsFalse(await failed);
                Assert.IsFalse(manager.CanLeaveAfterSave);
                var retry = manager.SaveCurrentGameAsync();
                Assert.AreEqual(a, store.Target);
                store.Commit.SetResult(true);
                Assert.IsTrue(await retry);
                Assert.IsTrue(manager.CanLeaveAfterSave);
                manager.ContinuePlaying();
                Assert.IsFalse(manager.CanLeaveAfterSave);
                var interrupted = manager.SaveCurrentGameAsync();
                manager.ContinuePlaying();
                store.Commit.SetResult(true);
                Assert.IsTrue(await interrupted);
                Assert.IsFalse(manager.CanLeaveAfterSave);

                var late = manager.SaveCurrentGameAsync(b);
                Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("2831713285431227")));
                store.Commit.SetResult(true);
                Assert.IsFalse(await late);
                Assert.IsFalse(manager.CanLeaveAfterSave);
                Assert.IsTrue(manager.NeedSave());
                Assert.IsNull(manager.GetCurrentGameSaveFile());
            }
            finally
            {
                manager.CloseGame();
            }
        }

        sealed class DeferredGameStore(string folder) : GameStore(folder), IAsyncSaveStore
        {
            public TaskCompletionSource<bool> Commit { get; private set; }
            public Task<bool> LastPersistence => Commit.Task;
            public string Target { get; private set; }
            public override bool Save(string path, Game game, bool overwrite = true)
            {
                Target = path;
                Commit = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                return true;
            }
        }

        [TestMethod]
        public void QuickSaveClearsTheReminderOnlyAfterSuccessfulWrite()
        {
            using var folder = new TemporaryFolder();
            string target = Path.Combine(folder.Path, "saves");
            File.WriteAllText(target, "prevents directory creation");
            var store = new DirectoryGameStore(folder.Path);
            store.UseSaveTarget(target);
            var manager = new GameManager(store);
            Assert.IsTrue(manager.StartMultiplayerGame(HeadlessGame.Create("8667715887436237")));
            try
            {
                Assert.IsTrue(manager.NeedSave());
                Assert.IsFalse(manager.QuickSaveCurrentGame());
                Assert.IsTrue(manager.NeedSave());
                File.Delete(target);
                Assert.IsTrue(manager.QuickSaveCurrentGame());
                Assert.IsFalse(manager.NeedSave());
                Assert.IsNull(manager.GetCurrentGameSaveFile());
                Assert.AreEqual(1, Directory.GetFiles(target, "quicksave-*.save").Length);
            }
            finally
            {
                manager.CloseGame();
            }
        }

        [TestMethod]
        public void BinaryImportCountsGoldAcrossProductionAndTransportAndIndexesIdleKnights()
        {
            using var folder = new TemporaryFolder();
            const int mapSize = 3;
            var geometry = new MapGeometry(mapSize);
            var header = new byte[250 + 4 * 8628 + 8 * geometry.Columns * geometry.Rows];
            header[190] = mapSize;
            header[250 + 130] = 0x40;
            const int mapStart = 250 + 4 * 8628;
            int firstRowResources = mapStart + 4 * (int)geometry.Columns;
            header[firstRowResources] = ((byte)Map.Minerals.Gold << 5) | 7;
            const byte right = 1 << (int)Direction.Right;
            const byte left = 1 << (int)Direction.Left;
            header[mapStart + 4 * 5] = right;
            header[mapStart + 4 * 5 + 3] = (byte)Map.Object.Flag;
            header[firstRowResources + 4 * 5] = 1;
            header[mapStart + 4 * 6] = left | right;
            header[mapStart + 4 * 7] = left;
            header[mapStart + 4 * 7 + 3] = (byte)Map.Object.Flag;
            header[firstRowResources + 4 * 7] = 2;
            var goldOre = (byte)((int)Resource.Type.GoldOre + 1);
            var goldBar = (byte)((int)Resource.Type.GoldBar + 1);
            using var data = new MemoryStream();
            data.Position = header.Length;

            static byte[] SerfRecord(Serf.Type type, Serf.State state, byte field11 = 0, byte field13 = 0, byte field15 = 0)
            {
                var record = new byte[16];
                record[0] = (byte)((int)type << 2);
                record[10] = (byte)state;
                record[11] = field11;
                record[13] = field13;
                record[15] = field15;
                return record;
            }

            void AddRecords(int countOffset, int size, params byte[][] records)
            {
                header[countOffset] = (byte)records.Length;
                var bitmap = new byte[4];
                for (int i = 0; i < records.Length; ++i)
                    if (records[i] != null)
                        bitmap[i / 8] |= (byte)(128 >> (i % 8));
                data.Write(bitmap);
                foreach (var record in records)
                    data.Write(record ?? new byte[size]);
            }

            AddRecords(94, 16, null, SerfRecord(Serf.Type.Knight1, Serf.State.IdleInStock),
                SerfRecord(Serf.Type.Transporter, Serf.State.Transporting, goldOre),
                SerfRecord(Serf.Type.TransporterInventory, Serf.State.MoveResourceOut, goldBar, field15: (byte)Serf.State.DropResourceOut),
                SerfRecord(Serf.Type.Miner, Serf.State.Mining, 8, goldOre),
                SerfRecord(Serf.Type.Smelter, Serf.State.Smelting, 1, 1),
                SerfRecord(Serf.Type.Smelter, Serf.State.Smelting, 0, 1));
            var flag = new byte[70];
            flag[3] = flag[4] = right;
            flag[12] = goldOre;
            flag[13] = goldBar;
            flag[36 + 4 * (int)Direction.Right] = 2 * 70;
            var otherFlag = new byte[70];
            otherFlag[3] = otherFlag[4] = left;
            otherFlag[36 + 4 * (int)Direction.Left] = 70;
            AddRecords(90, 70, null, flag, otherFlag);
            var smelter = new byte[18];
            smelter[4] = (byte)((int)Building.Type.GoldSmelter << 2);
            smelter[9] = 3 << 4;
            AddRecords(92, 18, null, smelter);
            var inventory = new byte[120];
            inventory[6 + 2 * (int)Resource.Type.GoldOre] = 5;
            inventory[6 + 2 * (int)Resource.Type.GoldBar] = 6;
            inventory[58] = goldBar;
            inventory[59] = goldOre;
            AddRecords(174, 120, inventory);
            data.Position = 0;
            data.Write(header);
            var path = Path.Combine(folder.Path, "SAVE0.DS");
            File.WriteAllBytes(path, data.ToArray());

            var game = HeadlessGame.Load(path);
            try
            {
                // 7 underground, 4 with serfs, 2 on a flag, 3 in the smelter, 11 stored, 2 queued.
                Assert.AreEqual(29u, game.GoldTotal);
                Assert.AreEqual(1, game.GetKnightCountInInventories(game.GetPlayer(0)));
                var road = game.GetFlag(1).GetRoad(Direction.Right);
                Assert.AreSame(road, game.GetFlag(2).GetRoad(Direction.Left));
                Assert.AreEqual(2u, road.Length);
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        public void BoundedReaderUsesRelativeOffsetsAndKeepsTheParentPosition()
        {
            using var source = new MemoryStream(new byte[] { 11, 22, 33, 44 });
            source.Position = 2;
            using var window = new SubStream(source, 2);
            Assert.AreEqual(33, window.ReadByte());
            Assert.AreEqual(2L, source.Position);
            Assert.AreEqual(1L, window.Seek(-1, SeekOrigin.End));
            Assert.AreEqual(44, window.ReadByte());
            Assert.AreEqual(-1, window.ReadByte());
        }

        [TestMethod]
        public void AFailedOverwritePreservesTheExistingFile()
        {
            using var folder = new TemporaryFolder();
            string path = Path.Combine(folder.Path, "current.save");
            const string oldContents = "previous save";
            File.WriteAllText(path, oldContents);
            var config = new ConfigFile();
            config.SetValue("game 0", "tick", "42");

            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.IsFalse(config.Save(path));
                Assert.AreEqual(oldContents, File.ReadAllText(path));
            }
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(folder.Path));
            Assert.IsTrue(config.Save(path));
            StringAssert.Contains(File.ReadAllText(path), "tick = 42");
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void PreviousProfileIsReadableButNewSavesTakePriority()
        {
            using var current = new TemporaryFolder();
            using var previous = new TemporaryFolder();
            var store = new DirectoryGameStore(current.Path, previous.Path);
            string old = Path.Combine(previous.Path, "Old.save");
            string updated = Path.Combine(current.Path, "Old.save");
            File.WriteAllText(old, "old");
            File.WriteAllText(Path.Combine(previous.Path, "Shared.save"), "old");
            File.WriteAllText(Path.Combine(current.Path, "shared.save"), "new");
            File.WriteAllBytes(Path.Combine(previous.Path, "ARCHIV.DS"), Encoding.ASCII.GetBytes("Imported".PadRight(15) + (char)1));
            var saves = store.GetSavedGames();
            Assert.AreEqual(3, saves.Count);
            Assert.AreEqual(old, saves.Single(s => s.Name == "Old").Path);
            Assert.AreEqual(Path.Combine(current.Path, "shared.save"), saves.Single(s => s.Name == "shared").Path);
            Assert.AreEqual(Path.Combine(current.Path, "SAVE0.DS"), store.SaveTarget(saves.Single(s => s.Name == "Imported").Path));
            Assert.AreEqual(updated, store.SaveTarget(old));
            File.WriteAllText(updated, "new");
            Assert.AreEqual(updated, store.GetSavedGames().Single(s => s.Name == "Old").Path);
            Assert.AreEqual("old", File.ReadAllText(old));
        }

        sealed class DirectoryGameStore : GameStore
        {
            public DirectoryGameStore(string path, params string[] previous) : base(path, previous) { }
            public void UseSaveTarget(string path) => FolderPath = path;
        }

        sealed class TemporaryFolder : System.IDisposable
        {
            public string Path { get; } = Directory.CreateTempSubdirectory("wimpeltal-save-test-").FullName;

            public void Dispose() => Directory.Delete(Path, recursive: true);
        }
    }
}
