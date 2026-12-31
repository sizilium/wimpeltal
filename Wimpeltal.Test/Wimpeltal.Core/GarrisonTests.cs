using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class GarrisonTests
    {
        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void GarrisonZoneTracksTheRetreatingBorderIntoTheInterior()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map);
            map = game.Map;
            var post = game.CreateBuilding(1);
            post.Position = map.Position(16, 16);
            post.Player = 0;
            uint[] checks = [31, 265, 277];
            uint[] expected = [3, 2, 0];
            foreach (var offset in checks)
                map.SetOwner(map.PositionAddSpirally(post.Position, offset), 1);
            for (int i = 0; i < checks.Length; ++i)
            {
                post.UpdateMilitaryFlagState();
                Assert.AreEqual(expected[i], post.ThreatLevel);
                Assert.AreEqual(2 - i, post.GarrisonZone);
                map.SetOwner(map.PositionAddSpirally(post.Position, checks[i]), 0);
            }
            post.UpdateMilitaryFlagState();
            Assert.AreEqual(0u, post.ThreatLevel);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void GarrisonSettingsKeepAllZonesAndBoundTheAttackReserve()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var player = new Game(map).Players.GetOrInsert(0);
            CollectionAssert.AreEqual(new byte[] { 0, 2, 3 }, Building.GarrisonLevels.ToArray());
            player.SetKnightOccupations(0x00, 0x32, 0x43);
            Assert.IsTrue(player.ChangeKnightOccupation(0, true, 1));
            CollectionAssert.AreEqual(new byte[] { 0x10, 0x10, 0x32, 0x43 }, player.GetKnightOccupationPacket());
            Assert.IsTrue(player.ChangeKnightOccupation(3, true, -4));
            Assert.AreEqual(0x33u, player.GetKnightOccupation(3));
            Assert.IsFalse(player.ChangeKnightOccupation(3, false, 1));
            for (int i = 0; i < 5; i++)
                CollectionAssert.AreEqual(Building.NormalGarrisonSizes(i), Player.AttackReserveSizes(i));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void LegacyHinterlandUsesTheInteriorPolicyAfterSavingAgain()
        {
            var game = HeadlessGame.Create("8667715887436237");
            for (int i = 0; i < 6000 && !game.GetPlayer(0).HasCastle; ++i)
                game.Update();
            Assert.IsTrue(game.GetPlayer(0).HasCastle);
            game.GetPlayer(0).SetKnightOccupations(0x11, 0x32, 0x43);
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            game.Close();
            string text = Encoding.ASCII.GetString(save.ToArray());
            const string normal = "knight_occupation = 17,17,50,67";
            StringAssert.Contains(text, normal);
            StringAssert.Contains(text, "military_state = 0");
            using var legacy = new MemoryStream(Encoding.ASCII.GetBytes(
                text.Replace(normal, "knight_occupation = 17,34,50,67")
                    .Replace("military_state = 0", "military_state = 1")));
            var loaded = GameSave.Load(legacy);
            try
            {
                var player = loaded.GetPlayer(0);
                var castle = loaded.GetBuildingAtPosition(player.CastlePosition);
                Assert.AreEqual(0u, castle.ThreatLevel);
                CollectionAssert.AreEqual(new byte[] { 0x11, 0x11, 0x32, 0x43 }, player.GetKnightOccupationPacket());
                using var updated = new MemoryStream();
                GameSave.Write(updated, loaded);
                StringAssert.Contains(Encoding.ASCII.GetString(updated.ToArray()), normal);
            }
            finally
            {
                loaded.Close();
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void AiPresetsKeepTheInteriorSeparateFromTheBorder()
        {
            var player = new Game(new Map(new MapGeometry(3), null)).Players.GetOrInsert(0);
            player.SetLowKnightOccupation();
            CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, player.GetKnightOccupationPacket());
            player.SetMediumKnightOccupation(false);
            CollectionAssert.AreEqual(new byte[] { 0, 0, 0x21, 0x21 }, player.GetKnightOccupationPacket());
            player.SetHighKnightOccupation(true);
            CollectionAssert.AreEqual(new byte[] { 0x20, 0x20, 0x40, 0x40 }, player.GetKnightOccupationPacket());
        }
    }
}
