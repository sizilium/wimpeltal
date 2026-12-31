using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class AutomaticRecruitmentTests
{
    static Game Settlement(PlayerFace face, uint intelligence = 20, uint supplies = 10, bool legacy = false)
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map, new global::Wimpeltal.Random("8667715887436237"));
        game.Map.AddChangeHandler(game);
        game.CreateBuilding(0);
        game.CreateFlag(0);
        game.CreateSerf(0);
        if (legacy) game.RulesV44 = false;
        var player = game.InsertPlayer(0, intelligence, supplies);
        player.InitView(PlayerInfo.PlayerColors[0], face);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(24, 24), player));
        player.SetCastleKnightsWanted(1);
        game.SetSpeed(10);
        return game;
    }

    [TestMethod]
    [DataRow(0u, 5u, 5u)]
    [DataRow(10u, 15u, 15u)]
    [DataRow(11u, 16u, 17u)]
    [DataRow(20u, 30u, 30u)]
    [DataRow(30u, 50u, 50u)]
    [DataRow(40u, 100u, 100u)]
    public void CastleRecruitsHalfOfStartingSets(uint supplies, uint knights, uint spare)
    {
        foreach (var face in new[] { PlayerFace.You, PlayerFace.KingRolph })
        {
            var game = Settlement(face, supplies: supplies);
            try
            {
                var player = game.GetPlayer(0);
                var stock = game.GetInventory(player.CastleInventoryIndex);
                Assert.AreEqual(knights, player.TotalKnightCount);
                Assert.AreEqual(knights, player.GetSerfCount(Serf.Type.Knight0));
                Assert.AreEqual(spare, stock.GetCountOf(Resource.Type.Sword));
                Assert.AreEqual(spare, stock.GetCountOf(Resource.Type.Shield));
            }
            finally { game.Close(); }
        }
    }

    [TestMethod]
    public void OnlyGoldenFieldsAreHarvestable()
    {
        foreach (var crop in System.Enum.GetValues<Map.Object>())
            Assert.AreEqual(crop is Map.Object.Field2 or Map.Object.Field3 or Map.Object.Field4 or Map.Object.Field5,
                Map.IsRipeField(crop), crop.ToString());
    }

    [TestMethod]
    public void AttackAnnouncesFirstDispatchEvenAtZeroAndDoesNotExtendCooldown()
    {
        var game = Settlement(PlayerFace.You);
        try
        {
            var player = game.GetPlayer(0);
            while (player.HasAnyNotification) player.PopNotification();
            player.WarnOfAttack(player.CastlePosition, 1);
            Assert.AreEqual(Notification.Type.UnderAttack, player.PopNotification().NotificationType);
            while (game.GameTime < 40) game.Update();
            player.WarnOfAttack(player.CastlePosition, 1);
            Assert.IsFalse(player.HasNotificationOfType(Notification.Type.UnderAttack));
            while (game.GameTime < 46) game.Update();
            player.WarnOfAttack(player.CastlePosition, 1);
            Assert.IsTrue(player.HasNotificationOfType(Notification.Type.UnderAttack));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SiegeScoreOnlyFollowsOurCastleAndOutlastsTheLetter()
    {
        var game = Settlement(PlayerFace.You);
        try
        {
            var player = game.GetPlayer(0);
            player.AddNotification(Notification.Type.UnderAttack, game.Map.Position(30, 30), 1);
            Assert.IsFalse(player.CastleUnderSiege);
            player.AddNotification(Notification.Type.UnderAttack, player.CastlePosition, 1);
            while (player.HasAnyNotification) player.PopNotification();
            Assert.IsTrue(player.CastleUnderSiege);
            while (game.GameTime < 16) game.Update();
            player.ResetUnderAttackNotificationTime(player.CastlePosition);
            while (game.GameTime < 23) game.Update();
            Assert.IsTrue(player.CastleUnderSiege);
            while (game.GameTime < 37) game.Update();
            Assert.IsFalse(player.CastleUnderSiege);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void DiscardOnlyOldestVisibleMessage()
    {
        var game = Settlement(PlayerFace.You);
        try
        {
            var player = game.GetPlayer(0);
            while (player.HasAnyNotification) player.PopNotification();
            player.AddNotification(Notification.Type.EmergencyNeutral, 100, 0);
            player.AddNotification(Notification.Type.EmergencyActive, 101, 0);
            player.AddNotification(Notification.Type.EmergencyActive, 102, 0);
            Assert.IsTrue(player.DiscardMessage(type => type == Notification.Type.EmergencyActive));
            Assert.AreEqual(1, player.PendingMessages(_ => true));
            Assert.AreEqual(102u, player.PeekNotification().Position);
            Assert.IsTrue(player.DiscardMessage(_ => true));
            Assert.IsFalse(player.DiscardMessage(_ => true));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(PlayerFace.You, 0, 8)]
    [DataRow(PlayerFace.You, 40, 8)]
    [DataRow(PlayerFace.KingRolph, 0, 10)]
    [DataRow(PlayerFace.KingRolph, 20, 8)]
    [DataRow(PlayerFace.KingRolph, 40, 6)]
    public void OnlyKnightTrainingDependsOnDifficultyAndItsClockSurvivesReload(PlayerFace face, int skill, int seconds)
    {
        var game = Settlement(face, (uint)skill);
        try
        {
            var player = game.GetPlayer(0);
            Assert.AreEqual(15u, player.TotalKnightCount);
            Assert.AreEqual(0u, player.GetSerfCount(Serf.Type.Generic));
            Assert.AreEqual(0u, player.GetSerfCount(Serf.Type.Miner));
            if (player.IsAI) player.AI = new AI(player, player.GetPlayerInfo());
            else Assert.IsTrue(player.RecruitOrder(2)); // measure the base interval without the three-minute pause
            while (game.GameTime < seconds - 1) game.Update();
            Assert.AreEqual(15u, player.TotalKnightCount);
            using var buffer = new MemoryStream();
            GameSave.Write(buffer, game);
            Assert.IsFalse(Encoding.ASCII.GetString(buffer.ToArray()).Contains("reproduction"));
            game.Close();
            buffer.Position = 0;
            game = GameSave.Load(buffer);
            game.SetSpeed(10);
            player = game.GetPlayer(0);
            while (game.GameTime < seconds) game.Update();
            Assert.AreEqual(16u, player.TotalKnightCount);
            while (game.GameTime < 2 * seconds) game.Update();
            Assert.AreEqual(17u, player.TotalKnightCount);
            Assert.AreEqual(0u, player.GetSerfCount(Serf.Type.Generic));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void TrainingRotatesBetweenStocksWithoutMultiplyingTheRate()
    {
        var game = Settlement(PlayerFace.You);
        try
        {
            var player = game.GetPlayer(0);
            Assert.IsTrue(player.RecruitOrder(2));
            var other = game.CreateInventory(123);
            other.Player = player.Index;
            other.SetCountOf(Resource.Type.Shield, 2);
            other.SetCountOf(Resource.Type.Sword, 2);
            while (game.GameTime < 16) game.Update();
            Assert.AreEqual(17u, player.TotalKnightCount);
            Assert.AreEqual(1u, other.TrainingSets);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(PlayerFace.You)]
    [DataRow(PlayerFace.KingRolph)]
    public void TrainingUsesOnlyLocalEquipmentAndKeepsCivilianWorkers(PlayerFace face)
    {
        var game = Settlement(face);
        try
        {
            var player = game.GetPlayer(0);
            var stock = game.GetInventory(player.CastleInventoryIndex);
            stock.SetCountOf(Resource.Type.Shield, 0);
            var other = game.CreateInventory(123);
            other.Player = player.Index;
            other.SetCountOf(Resource.Type.Shield, 10);
            Assert.AreEqual(0u, player.KnightEquipmentSets());
            var original = player.TotalKnightCount;
            var swords = stock.GetCountOf(Resource.Type.Sword);
            stock.TrainKnightIfPossible();
            Assert.AreEqual(original, player.TotalKnightCount);
            Assert.AreEqual(swords, stock.GetCountOf(Resource.Type.Sword));
            stock.SetCountOf(Resource.Type.Shield, 10);
            stock.SerfMode = Inventory.Mode.Stop;
            stock.TrainKnightIfPossible();
            Assert.AreEqual(original, player.TotalKnightCount);
            stock.SerfMode = Inventory.Mode.In;
            const uint available = 10;
            for (int i = 0; i < available; ++i)
                Assert.IsTrue(stock.TrainKnightIfPossible());
            Assert.IsFalse(stock.TrainKnightIfPossible());
            Assert.AreEqual(0u, stock.AvailableWorkerCount);
            Assert.AreEqual(original + available, player.TotalKnightCount);
            Assert.AreEqual(swords - available, stock.GetCountOf(Resource.Type.Sword));
            Assert.AreEqual(10u - available, stock.GetCountOf(Resource.Type.Shield));
            Assert.AreEqual(10u, other.GetCountOf(Resource.Type.Shield));
        }
        finally { game.Close(); }
    }

    // Rule 40: fifteen seconds for each guard, four before.
    [TestMethod]
    [DataRow(true, 13)]
    [DataRow(false, 2)]
    public void CastleGuardsAssembleOneAtATimeAcrossReload(bool rules, int waiting)
    {
        var game = Settlement(PlayerFace.You);
        try
        {
            var player = game.GetPlayer(0);
            while (game.GameTime < 60) game.Update();
            Assert.AreEqual(1u, player.CastleKnights);
            game.RulesV40 = rules;
            player.IncreaseCastleKnightsWanted();
            player.IncreaseCastleKnightsWanted();
            while (game.GameTime < 60 + waiting) game.Update();
            Assert.AreEqual(1u, player.CastleKnights);
            using var buffer = new MemoryStream();
            GameSave.Write(buffer, game);
            game.Close();
            buffer.Position = 0;
            game = GameSave.Load(buffer);
            player = game.GetPlayer(0);
            game.SetSpeed(10);
            while (game.GameTime < 63 + waiting) game.Update();
            Assert.AreEqual(2u, player.CastleKnights);
            player.DecreaseCastleKnightsWanted();
            while (game.GameTime < 80 + waiting) game.Update();
            Assert.AreEqual(2u, player.CastleKnights);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void CastleRetriesAfterEquipmentShortageAndDiscardsLegacyPhantomRequests()
    {
        var game = Settlement(PlayerFace.You, legacy: true);
        try
        {
            var player = game.GetPlayer(0);
            Assert.AreEqual(3u, player.TotalKnightCount);
            var stock = game.GetInventory(player.CastleInventoryIndex);
            stock.SetCountOf(Resource.Type.Shield, 0);
            player.SetCastleKnightsWanted(4);
            while (game.GameTime < 85) game.Update();
            Assert.AreEqual(3u, player.CastleKnights);
            Assert.AreEqual(0, (int)player.CastleKnightsRequested);

            // Older versions saved one request even when no knight could leave.
            player.IncreaseCastleKnightsRequested();
            using var buffer = new MemoryStream();
            GameSave.Write(buffer, game);
            game.Close();
            buffer.Position = 0;
            game = GameSave.Load(buffer);
            player = game.GetPlayer(0);
            Assert.AreEqual(0, (int)player.CastleKnightsRequested);
            game.GetInventory(player.CastleInventoryIndex).SetCountOf(Resource.Type.Shield, 1);
            game.SetSpeed(10);
            while (game.GameTime < 110) game.Update();
            Assert.AreEqual(4u, player.CastleKnights);
            Assert.AreEqual(0, (int)player.CastleKnightsRequested);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void PendingCastleGuardSurvivesReloadAndLocalRecruitmentUntilArrival()
    {
        var game = Settlement(PlayerFace.You);
        try
        {
            var player = game.GetPlayer(0);
            var stock = game.GetInventory(player.CastleInventoryIndex);
            player.SetCastleKnightsWanted(3);
            var guard = stock.CallOutSerf(Serf.Type.Knight0);
            Assert.IsNotNull(guard);
            guard.GoOutFromInventory(stock.Index, stock.Flag, -1);
            player.IncreaseCastleKnightsRequested();
            using var buffer = new MemoryStream();
            GameSave.Write(buffer, game);
            game.Close();
            buffer.Position = 0;
            game = GameSave.Load(buffer);
            player = game.GetPlayer(0);
            Assert.AreEqual(1, (int)player.CastleKnightsRequested);
            game.SetSpeed(10);
            while (game.GameTime < 85) game.Update();
            Assert.AreEqual(3u, player.CastleKnights);
            Assert.AreEqual(0, (int)player.CastleKnightsRequested);
            Assert.AreEqual(Serf.State.DefendingCastle, game.GetSerf(guard.Index).SerfState);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void LegacyPopulationSettingsCannotDisableTrainingAfterDelivery()
    {
        var game = Settlement(PlayerFace.You);
        try
        {
            var player = game.GetPlayer(0);
            Assert.IsTrue(player.RecruitOrder(2)); // saves before the pace selector have no recruiting field
            var stock = game.GetInventory(player.CastleInventoryIndex);
            stock.SetCountOf(Resource.Type.Shield, 0);
            var original = player.TotalKnightCount;
            while (game.GameTime < 30) game.Update();
            Assert.AreEqual(original, player.TotalKnightCount);
            using var buffer = new MemoryStream();
            GameSave.Write(buffer, game);
            var text = Encoding.ASCII.GetString(buffer.ToArray());
            Assert.IsFalse(text.Contains("serf_to_knight"));
            Assert.IsFalse(text.Contains("recruiting ="));
            Assert.IsTrue(text.Contains("[player 0]"));
            text = text.Replace("[player 0]", "[player 0]\nreproduction_reset=0\nreproduction_counter=-1\nserf_to_knight_rate=0\nserf_to_knight_counter=0\nknights_to_spawn=0");
            game.Close();
            using var old = new MemoryStream(Encoding.ASCII.GetBytes(text));
            game = GameSave.Load(old);
            player = game.GetPlayer(0);
            Assert.AreEqual(2u, player.Recruiting);
            stock = game.GetInventory(player.CastleInventoryIndex);
            var swords = stock.GetCountOf(Resource.Type.Sword);
            stock.SetCountOf(Resource.Type.Shield, 10);
            game.Update();
            Assert.AreEqual(original, player.TotalKnightCount, "A paused game must not recruit.");
            game.SetSpeed(10);
            while (game.GameTime < 38) game.Update();
            Assert.IsTrue(player.TotalKnightCount > original, "Training must resume after delivery.");
            var afterDelivery = player.TotalKnightCount;
            while (game.GameTime < 90) game.Update();
            Assert.IsTrue(player.TotalKnightCount > afterDelivery);
            Assert.AreEqual(0u, stock.AvailableWorkerCount);
            var trained = player.TotalKnightCount - original;
            Assert.AreEqual(swords - trained, stock.GetCountOf(Resource.Type.Sword));
            Assert.AreEqual(10u - trained, stock.GetCountOf(Resource.Type.Shield));
        }
        finally { game.Close(); }
    }
}
