using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class HeadlessIntegrationTests
    {
        const string Seed = "8667715887436237";

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void AppearanceVariesIndependentlyOfRoleAndConsumesNoSimulationRolls()
        {
            var game = HeadlessGame.Create(Seed);
            var control = HeadlessGame.Create(Seed);
            try
            {
                var workers = Enumerable.Range(1, 1024).Select(i => new Serf(game, (uint)i)).ToArray();
                foreach (var group in workers.GroupBy(serf => serf.Index % 2))
                    Assert.IsTrue(group.Count(serf => serf.IsFemale) is > 190 and < 320);
                Assert.AreEqual(control.RandomInt(), game.RandomInt());
                Assert.AreEqual(control.AIRandomInt(), game.AIRandomInt());

                foreach (bool female in new[] { false, true })
                {
                    var worker = workers.First(serf => serf.IsFemale == female);
                    foreach (var role in new[] { Serf.Type.Transporter, Serf.Type.Builder, Serf.Type.Stonecutter,
                        Serf.Type.Knight0, Serf.Type.Knight4 })
                    {
                        worker.SerfType = role;
                        Assert.AreEqual(female, worker.IsFemale);
                    }
                }
            }
            finally
            {
                game.Close();
                control.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void SeededAiMatchBuildsEconomiesWithoutRenderingAndReplaysTheSameState()
        {
            var first = HeadlessGame.Create(Seed);
            var different = HeadlessGame.Create("2831713285431227");
            var replay = HeadlessGame.Create(Seed);

            try
            {
                Assert.IsNull(first.Map.RenderMap);
                Assert.AreEqual((uint)GameState.DEFAULT_GAME_SPEED, first.GameSpeed);
                Assert.IsTrue(first.Players.All(player => player.IsAI));

                RunTo(first, 300);
                RunTo(different, 600);
                RunTo(replay, 300);
                CollectionAssert.AreEqual(HeadlessGame.GetPlayers(first).ToArray(), HeadlessGame.GetPlayers(replay).ToArray());

                RunTo(first, 600);
                RunTo(replay, 600);
                var players = HeadlessGame.GetPlayers(first);

                Assert.HasCount(2, players);
                Assert.IsTrue(players.All(player => player.HasCastle && player.CastleEstablished &&
                    player.CompletedBuildings > 0 && player.LandArea > 0 && player.Serfs > 0 && player.Knights > 0));
                Assert.AreEqual(-1, first.WinningPlayer);
                Assert.AreEqual(first.ConstTick, replay.ConstTick);
                Assert.AreEqual(Fingerprint(first), Fingerprint(replay), "Identical seeds must produce the same saved state.");
                Assert.AreNotEqual(Fingerprint(first), Fingerprint(different), "Changing the seed must change the simulated state.");
            }
            finally
            {
                replay.Close();
                different.Close();
                first.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void FiveAiPlayersBuildEconomiesOnTheLargestMap()
        {
            var game = HeadlessGame.Create(Seed, mapSize: 10, playerCount: 5);
            try
            {
                Assert.AreEqual(1024u, game.Map.Geometry.Columns);
                Assert.AreEqual(512u, game.Map.Geometry.Rows);
                RunTo(game, 600);
                var players = HeadlessGame.GetPlayers(game);
                Assert.HasCount(5, players);
                Assert.AreEqual(5, players.Select(p => p.Face).Distinct().Count());
                Assert.AreEqual(5, game.Players.Select(p => (p.Color.Red, p.Color.Green, p.Color.Blue)).Distinct().Count());
                foreach (var player in players)
                {
                    Assert.IsTrue(player.HasCastle && player.CastleEstablished && player.LandArea > 0 &&
                        player.Serfs > 0 && player.Knights > 0 && player.CompletedBuildings > 0, player.Face.ToString());
                }
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void FifthPlayerKeepsRoadsAfterReloadAndCanWin()
        {
            var game = HeadlessGame.Create(Seed, mapSize: 4, playerCount: 5);
            Game loaded = null;
            try
            {
                RunTo(game, 600);
                var flags = game.GetPlayerFlags(game.GetPlayer(4)).ToArray();
                Assert.IsTrue(flags.Length > 1);
                using var save = new MemoryStream();
                GameSave.Write(save, game);
                save.Position = 0;
                loaded = HeadlessGame.Load(save);
                CollectionAssert.AreEqual(ConstructionSnapshot(game), ConstructionSnapshot(loaded));
                foreach (var flag in flags)
                {
                    var restored = loaded.GetFlag(flag.Index);
                    Assert.AreEqual(4u, restored.Player);
                    Assert.AreEqual(flag.Paths(), restored.Paths());
                    Assert.AreEqual(4u, loaded.Map.GetOwner(restored.Position));
                }
                RunTo(loaded, 610);
                for (uint index = 0; index < 4; ++index)
                {
                    Assert.AreEqual(-1, loaded.WinningPlayer);
                    var defeated = loaded.GetPlayer(index);
                    Assert.IsTrue(loaded.DemolishBuilding(defeated.CastlePosition, defeated));
                    if (index == 0)
                    {
                        Assert.IsFalse(loaded.IsGameEndPending);
                        RunTo(loaded, 850);
                        Assert.IsFalse(loaded.IsGameEndPending);
                    }
                }
                Assert.AreEqual(4, loaded.WinningPlayer);
            }
            finally
            {
                loaded?.Close();
                game.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void HeadlessRejectsInvalidSeedAndHumanParticipants()
        {
            Assert.ThrowsExactly<ArgumentException>(() => HeadlessGame.Create("not-a-seed"));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HeadlessGame.Create(Seed, mapSize: 2));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HeadlessGame.Create(Seed, mapSize: 11));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HeadlessGame.Create(Seed, playerCount: 6));
            Assert.ThrowsExactly<ArgumentException>(() => HeadlessGame.Create(Seed, 3, new PlayerInfo[6]));
            PlayerInfo[] roster =
            [
                PlayerInfo.Create(0, PlayerFace.You, 40, 40),
                PlayerInfo.Create(1, PlayerFace.KingRolph, 40, 40)
            ];
            Assert.ThrowsExactly<ArgumentException>(() => HeadlessGame.Create(Seed, 3, roster));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void MatchUsesTheEngineCastleVictoryRule()
        {
            var game = HeadlessGame.Create(Seed);
            try
            {
                RunTo(game, 300);
                Assert.IsTrue(HeadlessGame.GetPlayers(game).All(player => player.HasCastle));
                Assert.AreEqual(-1, game.WinningPlayer);

                var defeated = game.GetPlayer(1);
                Assert.IsTrue(game.DemolishBuilding(defeated.CastlePosition, defeated));

                Assert.AreEqual(0, game.WinningPlayer);
                Assert.IsTrue(game.IsGameEndPending);
                var players = HeadlessGame.GetPlayers(game);
                Assert.IsTrue(players[0].HasCastle);
                Assert.IsFalse(players[1].HasCastle);
                Assert.IsTrue(players[1].CastleEstablished);
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow("1111111111111111")]
        [DataRow("2111111111111111")]
        [DataRow("2262327733765824")]
        public void ValidSeedsDoNotProduceConstantSimulationRandomStreams(string seed)
        {
            var game = HeadlessGame.Create(seed);
            try
            {
                Assert.IsTrue(Enumerable.Range(0, 32).Select(_ => game.RandomInt()).Distinct().Count() > 1);
                Assert.IsTrue(Enumerable.Range(0, 32).Select(_ => game.AIRandomInt()).Distinct().Count() > 1);
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void WorkplaceKeepsItsWorkerWhileAwayAndAfterReload()
        {
            var game = HeadlessGame.Create(Seed);
            Game loaded = null;
            try
            {
                RunTo(game, 600);
                var workers = game.Buildings.Where(b => b.AssignedWorker != null).ToArray();
                Assert.IsTrue(workers.Any(workplace => workplace.AssignedWorker.Position != workplace.Position),
                    "The fixture must include a worker away from the building.");
                using var save = new MemoryStream();
                GameSave.Write(save, game);
                save.Position = 0;
                loaded = HeadlessGame.Load(save);
                foreach (var workplace in workers)
                {
                    var worker = workplace.AssignedWorker;
                    var after = loaded.GetBuilding(workplace.Index).AssignedWorker;
                    Assert.IsNotNull(after);
                    Assert.AreEqual(worker.Index, after.Index);
                    Assert.AreEqual(worker.IsFemale, after.IsFemale);
                }
            }
            finally
            {
                loaded?.Close();
                game.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void HeadlessCanContinueAFileSaveWithoutRendering()
        {
            string path = Path.Combine(Path.GetTempPath(), $"wimpeltal-headless-{Guid.NewGuid():N}.save");
            var original = HeadlessGame.Create(Seed);
            Game loaded = null;
            try
            {
                RunTo(original, 180);
                Assert.IsTrue(GameStore.Instance.Save(path, original, overwrite: false));
                var snapshot = ConstructionSnapshot(original);
                var bytes = File.ReadAllBytes(path);
                using var output = new MemoryStream();
                GameSave.Write(output, original);
                Assert.IsTrue(output.CanWrite);
                CollectionAssert.AreEqual(bytes, output.ToArray(), "The stream and desktop writers use the same format.");

                loaded = HeadlessGame.Load(path);
                foreach (var serf in original.Serfs.Where(s => s.Index != 0))
                    Assert.AreEqual(serf.IsFemale, loaded.GetSerf(serf.Index).IsFemale);
                Assert.IsNull(loaded.Map.RenderMap);
                Assert.AreEqual(original.GameTime, loaded.GameTime);
                Assert.AreEqual(original.ConstTick, loaded.ConstTick);
                CollectionAssert.AreEqual(snapshot, ConstructionSnapshot(loaded));

                using var input = new NonSeekableReadStream(output.ToArray());
                var fromStream = HeadlessGame.Load(input);
                try
                {
                    Assert.IsTrue(input.CanRead);
                    Assert.AreEqual(Fingerprint(loaded), Fingerprint(fromStream));
                    RunTo(fromStream, 195);
                    RunTo(loaded, 195);
                    Assert.AreEqual(Fingerprint(loaded), Fingerprint(fromStream));
                }
                finally
                {
                    fromStream.Close();
                }

                CollectionAssert.AreEqual(bytes, File.ReadAllBytes(path));
            }
            finally
            {
                loaded?.Close();
                original.Close();
                File.Delete(path);
            }
        }

        static HeadlessPlayerSnapshot[] ConstructionSnapshot(Game game) =>
            HeadlessGame.GetPlayers(game)
                .Select(player => player with { MilitaryScore = 0, Score = 0 })
                .ToArray();

        static void RunTo(Game game, uint seconds)
        {
            // Bound the integration test even if a future regression prevents time from advancing.
            for (int updates = 0; game.GameTime < seconds && updates < 30_000; ++updates)
                game.Update();
            Assert.AreEqual(seconds, game.GameTime);
        }

        static string Fingerprint(Game game)
        {
            using var stream = new MemoryStream();
            GameSave.Write(stream, game);
            return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
        }

        sealed class NonSeekableReadStream(byte[] bytes) : Stream
        {
            readonly MemoryStream source = new(bytes, writable: false);
            public override bool CanRead => source.CanRead;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override int Read(byte[] buffer, int offset, int count) => source.Read(buffer, offset, count);
            public override void Flush() => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    source.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}
