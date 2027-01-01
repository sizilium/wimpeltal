using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static void EquipReserve(Scenario s, int recruits)
    {
        var stock = s.Castle.Inventory;
        stock.SetCountOf(Good.Bow, (uint)recruits);
        stock.SetCountOf(Good.ArrowBundle, (uint)recruits + (uint)s.Castle.BowCapacity);
        s.Defender.SetBowReserveTarget(recruits);
        s.Advance((uint)recruits * 130, () => s.Defender.BowReserveCount == recruits);
        Assert.AreEqual(recruits, s.Defender.BowReserveCount);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowReserveTrainingCanBeCancelledAndResumed()
    {
        var s = new Scenario();
        var p = s.Defender;
        var stock = s.Castle.Inventory;
        Assert.AreEqual(0, p.BowReserveTarget);
        Assert.AreEqual(2, p.BowReserveLimit);
        Assert.AreEqual(0, s.Invader.BowReserveLimit);
        s.Game.RulesV53 = false;
        p.SetBowReserveTarget(2);
        Assert.AreEqual(0, p.BowReserveTarget);
        s.Game.RulesV53 = true;
        s.Game.SetGameType((int)Game.GameType.Mission, 4);
        p.SetBowReserveTarget(2);
        Assert.AreEqual(0, p.BowReserveTarget);
        s.Game.SetGameType((int)Game.GameType.OnePlayer, 0);
        p.SetBowReserveTarget(25);
        Assert.AreEqual(2, p.BowReserveTarget);
        stock.PushResource(Good.Bow);
        s.Advance(120);
        Assert.IsFalse(p.BowReserveTraining);
        stock.PushResource(Good.ArrowBundle);
        stock.SpawnSerfGeneric();
        uint idle = stock.AvailableWorkerCount;
        for (int i = 0; i < 3; i++)
        {
            p.SetBowReserveTarget(1);
            s.Advance(20, () => p.BowReserveTraining);
            Assert.IsTrue(p.BowReserveTraining);
            Assert.AreEqual(0u, stock.GetCountOf(Good.Bow) + stock.GetCountOf(Good.ArrowBundle));
            p.SetBowReserveTarget(0);
            Assert.IsFalse(p.BowReserveTraining);
            Assert.AreEqual(idle, stock.AvailableWorkerCount);
            Assert.AreEqual(1u, stock.GetCountOf(Good.Bow));
            Assert.AreEqual(1u, stock.GetCountOf(Good.ArrowBundle));
        }
        p.SetBowReserveTarget(1);
        s.Advance(10, () => p.BowReserveTraining);
        uint start = s.Game.GameTime;
        s.Advance(35);
        var resumed = ReloadGame(s.Game);
        resumed.SetSpeed(10);
        foreach (var game in new[] { s.Game, resumed })
        {
            var owner = game.GetPlayer(0);
            Assert.IsTrue(owner.BowReserveTraining);
            Assert.AreEqual(0, owner.BowReserveMissing);
            while (game.GameTime < start + 120 && owner.BowReserveCount == 0) game.Update();
            Assert.AreEqual(start + 90, game.GameTime);
            Assert.AreEqual(1, owner.BowReserveCount);
            Assert.AreEqual(idle - 1, game.StandingCastle(owner).Inventory.AvailableWorkerCount);
            Assert.IsFalse(owner.BowReserveTraining);
            owner.SetBowReserveTarget(0);
            Assert.AreEqual(1, owner.BowReserveCount);
            game.Close();
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void CastleArcheryPracticeTrainsReserveAndWatchWithoutCombat(bool current)
    {
        var s = new Scenario();
        try
        {
            s.Game.RulesV69 = current;
            s.AddCastleGarrison(3);
            ArmCastle(s, 4);
            EquipReserve(s, 3);
            s.Defender.SetBowReserveTarget(0);
            uint bundles = s.Castle.Inventory.GetCountOf(Good.ArrowBundle);
            s.Advance(24 * 60);
            int[] ranks = new int[3];
            s.Castle.CountArchersHere(ranks);
            CollectionAssert.AreEqual(current ? new[] { 0, 7, 0 } : new[] { 7, 0, 0 }, ranks);
            s.Advance(24 * 60);
            int[] reserve = new int[3];
            s.Defender.CountReserve(reserve);
            CollectionAssert.AreEqual(current ? new[] { 0, 0, 3 } : new[] { 3, 0, 0 }, reserve);
            Assert.IsTrue(s.Castle.AllArchers.All(a => a.Rank == (current ? 1 : 0)));
            s.Advance(24 * 60);
            int[] final = new int[3];
            s.Castle.CountArchersHere(final);
            CollectionAssert.AreEqual(current ? new[] { 0, 0, 7 } : new[] { 7, 0, 0 }, final);
            Assert.IsTrue(s.Castle.AllArchers.All(a => a.Ammo == 6));
            Assert.AreEqual(bundles, s.Castle.Inventory.GetCountOf(Good.ArrowBundle));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleArcheryPracticeFollowsTheReplacementToTheFront()
    {
        var s = new Scenario();
        try
        {
            var post = Watch(s, s.Castle, 30, Building.Front, default);
            s.Castle.Inventory.SetCountOf(Good.ArrowBundle, 20);
            s.Castle.Inventory.SetCountOf(Good.Bow, 1);
            s.Defender.SetBowReserveTarget(1);
            s.Advance(240, () => s.Defender.BowReserveCount == 1);
            Assert.AreEqual(1, s.Defender.BowReserveCount);
            s.Defender.SetBowReserveTarget(0);
            s.Advance(16 * 60);
            Assert.AreEqual(0, post.Archers.Single().Rank);
            Assert.AreEqual(1, s.Defender.returnedBows.Single().Rank(s.Game));
            Assert.IsTrue(s.Defender.SwapArchers());
            s.Advance(180, () => post.Archers.Single().Rank == 1);
            Assert.AreEqual(1, post.Archers.Single().Rank);
            Assert.AreEqual(6, post.Archers.Single().Ammo);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleArcheryPracticeKeepsPartialProgressAndSpentArrowsOnReload()
    {
        var s = new Scenario();
        Game resumed = null;
        try
        {
            s.Defender.ReturnGuard(new(2, 3));
            s.Defender.ReturnGuard(default);
            s.Advance(479 - s.Game.GameTime);
            resumed = ReloadGame(s.Game);
            resumed.SetSpeed(10);
            foreach (var game in new[] { s.Game, resumed })
            {
                while (game.GameTime < 481) game.Update();
                var p = game.GetPlayer(0);
                Assert.AreEqual(new BowKit(4, 3), p.DrawReserve());
                Assert.AreEqual(new BowKit(2, 0), p.DrawReserve());
            }
        }
        finally { resumed?.Close(); s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowReserveCastleShowsWatchAndReserveSeparately()
    {
        var s = new Scenario();
        var p = s.Defender;
        s.AddCastleGarrison(3);
        ArmCastle(s, 4);
        Assert.AreEqual(6, p.BowReserveLimit);
        EquipReserve(s, 3);
        Assert.AreEqual(4, s.Castle.ArcherCount);
        int[] ranks = new int[3];
        s.Castle.CountArchersHere(ranks);
        Assert.AreEqual(7, ranks[0]);
        if (Environment.GetEnvironmentVariable("WIMPELTAL_BOW_RESERVE") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
        s.Castle.ReceiveFireArrow(0);
        s.Advance(3);
        Assert.AreEqual(0, s.Castle.ArcherCount);
        Assert.AreEqual(3, p.BowReserveCount);
        Assert.AreEqual(2, p.BowReserveTarget);
        s.Castle.BurnUp();
        Assert.AreEqual(0, p.BowReserveCount + p.BowReserveTarget + p.BowReserveLimit);
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowReserveFerryResumesAfterLoad()
    {
        var s = new Scenario((map, tiles) =>
        {
            for (uint x = 28; x < 32; x++)
                for (uint y = 22; y <= 27; y++)
                    tiles[map.Position(x, y)].TypeUp = tiles[map.Position(x, y)].TypeDown = Map.Terrain.Water0;
        });
        EquipReserve(s, 1);
        var player = s.Defender;
        var map = s.Map;
        for (uint x = 25; x <= 35; x++) map.SetOwner(map.Position(x, 25), player.Index);
        var tower = s.AddTower(34, 24, 1, guards: 1);
        tower.ThreatLevel = Building.Front;
        s.Castle.Inventory.SetCountOf(Good.Plank, 20);
        s.Castle.Inventory.SetCountOf(Good.Stone, 10);
        Assert.IsTrue(s.Game.BuildFlag(map.Position(28, 25), player));
        Assert.IsTrue(s.Game.BuildFlag(map.Position(32, 25), player));
        foreach (var (start, end) in new[] { (25u, 28u), (28u, 32u), (32u, 35u) })
        {
            var road = new Road();
            road.Start(map.Position(start, 25));
            for (uint x = start; x < end; x++) road.Extend(map, Direction.Right);
            Assert.IsTrue(s.Game.BuildRoad(road, player));
        }
        Assert.IsTrue(tower.TryBuildBowTower());
        s.Advance(1200, () => s.Game.Serfs.Any(x => x.Passenger?.BowReinforcement == true));
        Assert.IsTrue(s.Game.Serfs.Any(x => x.Passenger?.BowReinforcement == true));
        var game = ReloadGame(s.Game);
        game.SetSpeed(10);
        s.Game.Close();
        uint endTime = game.GameTime + 100;
        tower = game.GetBuilding(tower.Index);
        while (game.GameTime < endTime && tower.ArcherCount == 0) game.Update();
        Assert.AreEqual(1, tower.ArcherCount);
        Assert.AreEqual(0, game.GetPlayer(player.Index).BowReserveCount);
        Assert.IsFalse(game.Serfs.Any(x => x.BowReinforcement));
        game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowReserveAIWaitsForCrewsAndRaisesTheTargetWithSkill()
    {
        var s = new Scenario();
        var player = s.Defender;
        s.AddCastleGarrison(6);
        s.PlaceReady(28, 24, Building.Type.Bowyer);
        s.PlaceReady(32, 24, Building.Type.Sawmill);
        s.PlaceReady(36, 24, Building.Type.Lumberjack);
        s.PlaceReady(40, 24, Building.Type.Stonecutter);
        s.Advance(910);
        ArmCastle(s, 3);
        s.Advance(1);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Frollin);
        foreach (var (skill, target) in new[] { (19u, 0), (20u, 1), (29u, 1), (30u, 2) })
        {
            player.SetAIIntelligence(skill);
            s.Game.PlanArchery(player);
            Assert.AreEqual(target, player.BowReserveTarget);
        }
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow("arrive")]
    [DataRow("demolish")]
    [DataRow("road")]
    [DataRow("stand-down")]
    [DataRow("capture")]
    public void BowReserveMarchAndReplacement(string action)
    {
        var s = new Scenario();
        var p = s.Defender;
        EquipReserve(s, 1);
        var tower = s.AddTower(30, 24, 1, guards: 1);
        tower.ThreatLevel = Building.Front;
        s.Castle.Inventory.SetCountOf(Good.Plank, 20);
        s.Castle.Inventory.SetCountOf(Good.Stone, 10);
        s.LinkToCastle(tower);
        Assert.IsTrue(tower.TryBuildBowTower());
        Assert.AreEqual(2, p.BowReserveLimit);
        s.Advance(900, () => s.Game.Serfs.Any(x => x.BowReinforcement && x.SerfState == Serf.State.Walking));
        Assert.AreEqual(3, p.BowReserveLimit);
        Assert.AreEqual(0, p.BowReserveCount);
        Assert.AreEqual(0, tower.ArcherCount);
        int[] ranks = new int[3];
        s.Castle.CountArchersHere(ranks);
        tower.CountArchersHere(ranks);
        Assert.AreEqual(0, ranks[0]);
        s.Castle.CountArchers(ranks);
        tower.CountArchers(ranks);
        Assert.AreEqual(1, ranks[0]);
        if (action == "arrive" && Environment.GetEnvironmentVariable("WIMPELTAL_BOW_RESERVE") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(System.IO.Path.ChangeExtension(path, "march.save"), s.Game));
        var game = ReloadGame(s.Game);
        s.Game.Close();
        game.SetSpeed(10);
        var castle = game.GetBuilding(s.Castle.Index);
        tower = game.GetBuilding(tower.Index);
        p = game.GetPlayer(0);
        Assert.AreEqual(1, game.Serfs.Count(x => x.BowReinforcement));
        if (action is "arrive" or "stand-down")
        {
            castle.Inventory.PushResource(Good.Bow);
            castle.Inventory.PushResource(Good.ArrowBundle);
        }
        if (action == "demolish")
        {
            p.SetBowReserveTarget(3);
            tower.BurnUp();
            Assert.AreEqual(2, p.BowReserveTarget);
        }
        if (action == "road")
            Assert.IsTrue(game.DemolishRoad(game.Map.MoveLeft(game.GetFlag(tower.FlagIndex).Position), p));
        if (action == "stand-down")
        {
            uint timeout = game.GameTime + 10;
            while (!p.BowReserveTraining && game.GameTime < timeout) game.Update();
            Assert.IsTrue(p.BowReserveTraining);
            tower.ThreatLevel = Building.Interior;
            p.SetKnightOccupation(Building.Interior, 0);
            Assert.IsFalse(tower.BowGuardEnabled);
        }
        if (action == "capture")
        {
            tower.Player = 1;
            Assert.AreEqual(2, p.BowReserveLimit);
        }
        uint start = game.GameTime;
        while (game.GameTime < start + 180 && p.BowReserveCount == 0)
        {
            game.Update();
            if (action == "arrive" && game.GameTime == start + 80)
                Assert.AreEqual(1, tower.ArcherCount);
        }
        Assert.AreEqual(1, p.BowReserveCount);
        Assert.AreEqual(action == "arrive" ? 1 : 0, tower.ArcherCount);
        Assert.IsFalse(game.Serfs.Any(x => x.BowReinforcement));
        if (action == "stand-down")
        {
            Assert.IsFalse(p.BowReserveTraining);
            Assert.AreEqual(1u, castle.Inventory.GetCountOf(Good.Bow));
            Assert.AreEqual(1u, castle.Inventory.GetCountOf(Good.ArrowBundle));
        }
        game.Close();
    }
}
