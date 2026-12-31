using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    /// <summary>
    /// Package M2 (2.3.77): the facts the result page relies on, and the
    /// "Watch.save" fixture for the browser test of the defeat-then-watch path.
    /// </summary>
    [TestClass]
    public class EndOfGameFixtureTests
    {
        const string Seed = "8667715887436237";

        // "Again" for a free game rebuilds the setup from the seed text read
        // before the start; the text must give the same generator back.
        [TestMethod]
        public void ASeedTextGivesTheSameGeneratorBack()
        {
            var info = new GameInfo(new Random(Seed), false);
            var copy = new Random(info.Seed);
            Assert.AreEqual(info.Seed, copy.ToString());
            var a = new Random(info.Seed);
            var b = new Random(copy.ToString());
            for (int i = 0; i < 64; i++)
                Assert.AreEqual(a.Next(), b.Next());
        }

        // Three realms, the human's castle is gone, two rivals fight on: the
        // save brings the defeat notice back once after loading (RealmDefeatTests).
        [TestMethod]
        public void TheHumanCastleFallsWhileTwoRivalsFightOn()
        {
            var game = HeadlessGame.Create(Seed, playerCount: 3);
            Game loaded = null;
            try
            {
                for (int updates = 0; game.GameTime < 600 && updates < 30_000; ++updates)
                    game.Update();
                var human = game.GetPlayer(0);
                human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                human.AI = null;
                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
                Assert.IsTrue(game.IsRealmEliminated(human));
                Assert.IsTrue(game.IsDefeatPending(human));
                Assert.AreEqual(-1, game.WinningPlayer);

                var folder = Environment.GetEnvironmentVariable("WIMPELTAL_END_DIR");
                if (folder != null)
                    Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder, "Watch.save"), game));

                using var save = new MemoryStream();
                GameSave.Write(save, game);
                save.Position = 0;
                loaded = HeadlessGame.Load(save);
                Assert.IsTrue(loaded.IsDefeatPending(loaded.GetPlayer(0)));
                Assert.AreEqual(2, loaded.Players.Count(p => !loaded.IsRealmEliminated(p)));
            }
            finally
            {
                loaded?.Close();
                game.Close();
            }
        }
    }
}
