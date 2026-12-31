using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void VictoryLetterSelectsOnlyTheOwnedPostsFlag()
    {
        var s = new Scenario();
        var post = s.AddTower(36, 24, 1);
        var notice = new Notification { NotificationType = Notification.Type.WinFight, Position = post.Position };
        var flag = s.Game.GetFlag(post.FlagIndex);
        Assert.AreEqual(flag.Position, Interface.MessageCursor(s.Game, s.Defender, notice));
        Assert.AreEqual(post.Position, notice.Position);
        Assert.AreEqual(post.Position, Interface.MessageCursor(s.Game, s.Invader, notice));
        notice.NotificationType = Notification.Type.UnderAttack;
        Assert.AreEqual(post.Position, Interface.MessageCursor(s.Game, s.Defender, notice));
        notice.NotificationType = Notification.Type.WinFight;
        post.Player = s.Invader.Index;
        Assert.AreEqual(post.Position, Interface.MessageCursor(s.Game, s.Defender, notice));
        s.Game.Close();
    }
}

[TestClass, TestCategory("HeadlessSmoke")]
public class LandNotificationTests
{
    static bool Important(Notification.Type type) => Interface.MessageEnabled(type, Option.MessagesImportant);

    [TestMethod]
    public void AllMessageTypesHaveAVisibleLevel()
    {
        foreach (var type in System.Enum.GetValues<Notification.Type>())
            Assert.AreEqual(type != Notification.Type.None, Interface.MessageEnabled(type, Option.Default), type.ToString());
        Assert.IsTrue(Important(Notification.Type.TradeLost));
        Assert.IsTrue(Important(Notification.Type.WinFight));
        Assert.IsFalse(Important(Notification.Type.TradeArrival));
        Assert.IsFalse(Important(Notification.Type.MissionReminder));
    }

    [TestMethod]
    public void IncomingAttackTakesSoundPriorityWithoutReorderingMail()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        try
        {
            var player = game.InsertPlayer(0, 20, 10);
            player.AddNotification(Notification.Type.WinFight, 100, 1);
            player.WarnOfAttack(101, 1);
            Assert.AreEqual(Notification.Type.UnderAttack, player.CollectNewMessages(Important));
            Assert.AreEqual(2, player.PendingMessages(Important));
            Assert.AreEqual(Notification.Type.WinFight, player.PeekNotification().NotificationType);
            player.AddNotification(Notification.Type.LostLandWithFire, 102, 1);
            Assert.AreEqual(Notification.Type.LostLandWithFire, player.CollectNewMessages(Important));
            Assert.AreEqual(100u, player.PopNotification().Position);
            Assert.AreEqual(101u, player.PopNotification().Position);
            Assert.AreEqual(102u, player.PopNotification().Position);
            Assert.IsFalse(player.HasAnyNotification);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SilentBorderChangeBehindUnreadMailDoesNotRepeatNotificationSound()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        try
        {
            var player = game.InsertPlayer(0, 20, 10);
            player.AddNotification(Notification.Type.LostLandWithFire, 100, 1);
            Assert.AreEqual(Notification.Type.LostLandWithFire, player.CollectNewMessages(Important));
            player.AddNotification(Notification.Type.LostLand, 101, 1);
            Assert.AreEqual(Notification.Type.None, player.CollectNewMessages(Important));
            player.AddNotification(Notification.Type.LostLand, 102, 1);
            player.AddNotification(Notification.Type.LostLandWithFire, 103, 1);
            Assert.AreEqual(Notification.Type.LostLandWithFire, player.CollectNewMessages(Important));
            Assert.AreEqual(100u, player.PopNotification().Position);
            Assert.AreEqual(103u, player.PopNotification().Position);
            Assert.IsFalse(player.HasAnyNotification);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ImportantLandLossRequiresANewFireForTheAffectedOwner(bool hasBuilding, bool alreadyBurning)
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map, new global::Wimpeltal.Random("8667715887436237"));
        try
        {
            game.Map.AddChangeHandler(game);
            game.CreateBuilding(0);
            game.CreateFlag(0);
            game.CreateSerf(0);
            var attacker = game.InsertPlayer(0, 20, 10);
            var defender = game.InsertPlayer(1, 20, 10);
            var neighbour = game.InsertPlayer(2, 20, 10);
            attacker.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
            defender.InitView(PlayerInfo.PlayerColors[1], PlayerFace.You);
            neighbour.InitView(PlayerInfo.PlayerColors[2], PlayerFace.KingRolph);
            game.InitKnights();
            uint centre = map.Position(24, 24);
            Assert.IsTrue(game.BuildCastle(centre, attacker));
            var castle = game.GetBuildingAtPosition(centre);
            // Recreate the contested border just before the influence update.
            uint site = map.Position(28, 24);
            game.Map.SetOwner(site, defender.Index);
            defender.IncreaseLandArea();
            game.Map.SetOwner(map.Position(20, 24), neighbour.Index);
            neighbour.IncreaseLandArea();
            var building = hasBuilding ? game.PlaceBuilding(site, Building.Type.Lumberjack, defender) : null;
            if (alreadyBurning)
            {
                // A cancelled, untouched site leaves no existing fire to test.
                Assert.IsTrue(building.AddRequestedResource(Resource.Type.Plank, false));
                Assert.IsTrue(building.RequestedResourceDelivered(Resource.Type.Plank));
                Assert.IsTrue(building.TryConsumeConstructionMaterial());
                Assert.IsTrue(game.DemolishBuilding(site, defender));
                Assert.IsTrue(building.IsBurning);
            }

            game.BuildingCaptured(castle);
            Assert.AreEqual(0u, neighbour.LandArea);
            Assert.AreEqual(0u, defender.LandArea);
            bool newFire = hasBuilding && !alreadyBurning;
            Assert.AreEqual(0, neighbour.PendingMessages(Important));
            Assert.AreEqual(Notification.Type.LostLand, neighbour.PopNotification().NotificationType);
            Assert.AreEqual(newFire ? 1 : 0, defender.PendingMessages(Important));
            Assert.AreEqual(1, defender.PendingMessages(type => Interface.MessageEnabled(type, Option.Default)));
            if (hasBuilding) Assert.IsTrue(building.IsBurning);
            var message = defender.PopNotification();
            Assert.AreEqual(newFire ? Notification.Type.LostLandWithFire : Notification.Type.LostLand, message.NotificationType);
            Assert.AreEqual(newFire ? site : centre, message.Position);
            Assert.IsTrue(message.HasLocation);
            Assert.AreEqual(attacker.Index, message.Data);
            Assert.IsFalse(defender.HasAnyNotification);
        }
        finally { game.Close(); }
    }
}
