using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static Building Watch(Scenario scene, Building previous, uint x, byte zone, BowKit kit)
    {
        var tower = scene.AddTower(x, 24, 1, guards: 1);
        tower.ThreatLevel = zone;
        scene.LinkBuildings(previous, tower);
        var stock = scene.Castle.Inventory;
        stock.SetCountOf(Good.Plank, 20);
        stock.SetCountOf(Good.Stone, 10);
        Assert.IsTrue(tower.TryBuildBowTower());
        scene.Game.AutoBowRulesV20 = false;
        scene.Advance(1200, () => tower.BowCapacity != 0);
        Assert.IsTrue(tower.AddArcher(kit));
        scene.Game.AutoBowRulesV20 = true;
        return tower;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowReliefRotatesEveryZoneWithoutVacancies()
    {
        var s = new Scenario();
        var owner = s.Defender;
        owner.SetKnightOccupation(Building.Interior, 0x22);
        var one = Watch(s, s.Castle, 30, Building.Front, new(24, 2));
        var two = Watch(s, one, 36, Building.NearBorder, new(9, 1));
        var three = Watch(s, two, 42, Building.Interior, new(4, 3));
        Assert.IsFalse(owner.SwapArchers());
        s.Castle.Inventory.SetCountOf(Good.ArrowBundle, 20);
        s.Castle.Inventory.SetCountOf(Good.Bow, 1);
        s.Defender.SetBowReserveTarget(1);
        s.Advance(240, () => s.Defender.BowReserveCount == 1);
        Assert.AreEqual(1, s.Defender.BowReserveCount);
        one.ThreatLevel = Building.Front;
        two.ThreatLevel = Building.NearBorder;
        three.ThreatLevel = Building.Interior;
        var posts = new[] { one, two, three };
        Assert.IsTrue(posts.All(b => b.CanChangeWatch));
        var original = posts.Select(b => b.Archers.Single()).ToArray();
        s.Game.RulesV56 = false;
        Assert.IsFalse(owner.SwapArchers());
        s.Game.RulesV56 = true;
        if (Environment.GetEnvironmentVariable("WIMPELTAL_RELIEF_SAVE") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
        Assert.IsTrue(owner.SwapArchers());
        Assert.IsFalse(owner.SwapArchers());
        Assert.IsTrue(owner.Swaps.ToArray().All(left => left == 0));
        Assert.IsTrue(posts.All(p => p.HasBowRelief));
        s.Advance(10, () => owner.BowReserveCount == 0);
        Assert.AreEqual(0, owner.BowReserveCount);
        Assert.AreEqual(0, owner.BowReserveMissing);
        Assert.IsTrue(posts.All(b => original.Contains(b.Archers.Single())));
        var copy = ReloadGame(s.Game);
        try
        {
            copy.SetSpeed(10);
            var p = copy.GetPlayer(0);
            var other = posts.Select(b => copy.GetBuilding(b.Index)).ToArray();
            s.Advance(800, () =>
            {
                copy.Update();
                Assert.IsTrue(posts.All(b => b.ArcherCount == 1));
                Assert.IsTrue(other.All(b => b.ArcherCount == 1));
                return !posts.Any(b => b.HasBowRelief) && owner.BowReserveCount == 1 &&
                    !other.Any(b => b.HasBowRelief) && p.BowReserveCount == 1;
            });
            Assert.IsTrue(posts.All(b => !original.Contains(b.Archers.Single())));
            foreach (var player in new[] { owner, p })
            {
                Assert.AreEqual(1, player.BowReserveCount);
                var kits = player.Game.GetPlayerBuildings(player).SelectMany(b => b.AllArchers)
                    .Select(a => a.Kit).Concat(player.returnedBows).ToArray();
                CollectionAssert.AreEquivalent(new BowKit[] { default, new(24, 2), new(9, 1), new(4, 3) }, kits);
                Assert.IsFalse(player.Game.Serfs.Any(x => x.BowReinforcement));
            }
        }
        finally { copy.Close(); s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ReserveRankUsesSavedSalvosAndMatchRules()
    {
        var s = new Scenario();
        foreach (uint shots in new uint[] { 3, 4, 11, 12 })
            s.Defender.ReturnGuard(new(shots, 0));

        int[] legacy = new int[3];
        s.Game.RulesV57 = false;
        s.Defender.CountReserve(legacy);
        CollectionAssert.AreEqual(new[] { 2, 2, 0 }, legacy);

        var loaded = ReloadGame(s.Game);
        s.Game.Close();
        int[] current = new int[3];
        loaded.GetPlayer(0).CountReserve(current);
        CollectionAssert.AreEqual(new[] { 1, 2, 1 }, current);
        loaded.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowReliefKeepsTheReturningGuardAcrossSaves()
    {
        var s = new Scenario();
        var post = Watch(s, s.Castle, 30, Building.Front, new(24, 3));
        s.Castle.Inventory.SetCountOf(Good.ArrowBundle, 20);
        s.Castle.Inventory.SetCountOf(Good.Bow, 1);
        s.Defender.SetBowReserveTarget(1);
        s.Advance(240, () => s.Defender.BowReserveCount == 1);
        Assert.AreEqual(1, s.Defender.BowReserveCount);
        var p = s.Defender;
        Assert.IsTrue(p.SwapArchers());
        s.Advance(120, () => post.Archers.Single().Rank == 0);
        Assert.AreEqual(0, post.Archers.Single().Rank);
        Assert.AreEqual(new BowKit(24, 3), s.Game.Serfs.Single(a => a.BowRelief).BowEquipment);
        var copy = ReloadGame(s.Game);
        s.Game.Close();
        copy.SetSpeed(10);
        uint end = copy.GameTime + 150;
        while (copy.GameTime < end && copy.GetPlayer(0).BowReserveCount == 0) copy.Update();
        var resumed = ReloadGame(copy);
        copy.Close();
        int[] ranks = new int[3];
        resumed.StandingCastle(resumed.GetPlayer(0)).CountArchersHere(ranks);
        CollectionAssert.AreEqual(new[] { 0, 0, 1 }, ranks);
        Assert.AreEqual(new BowKit(24, 3), resumed.GetPlayer(0).returnedBows.Single());
        resumed.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowReliefZeroCastleWatchLeavesOutpostsAlone()
    {
        var s = new Scenario();
        var p = s.Defender;
        var post = Watch(s, s.Castle, 30, Building.Front, new(9, 1));
        ArmCastle(s, 2);
        Assert.IsTrue(s.Castle.AddArcher(new(24, 2)));
        Assert.IsTrue(p.DecreaseCastleKnightsWanted());
        Assert.AreEqual(0u, p.CastleKnightsWanted);
        Assert.AreEqual(0, s.Castle.ArcherCount);
        Assert.IsFalse(s.Castle.CanTrainBow);
        Assert.IsFalse(s.Castle.AllArchers.Any(a => a.CanShoot(s.Map.MoveRight(s.Castle.Position))));
        s.Advance(5);
        Assert.AreEqual(3, p.BowReserveCount);
        Assert.AreEqual(0, s.Castle.AllArchers.Count);
        Assert.AreEqual(1, post.ArcherCount);
        var copy = ReloadGame(s.Game);
        copy.SetSpeed(10);
        var owner = copy.GetPlayer(0);
        var castle = copy.StandingCastle(owner);
        Assert.IsFalse(castle.BowGuardEnabled);
        Assert.IsTrue(owner.IncreaseCastleKnightsWanted());
        uint end = copy.GameTime + 10;
        while (copy.GameTime < end) copy.Update();
        Assert.AreEqual(3, castle.ArcherCount);
        Assert.AreEqual(0, owner.BowReserveCount);
        Assert.AreEqual(new BowKit(24, 2), castle.Archers[0].Kit);
        copy.RulesV56 = false;
        Assert.IsTrue(owner.DecreaseCastleKnightsWanted());
        Assert.AreEqual(3, castle.ArcherCount);
        copy.Close();
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowReliefWaitsForARealBundleBeforeSendingAnEmptyQuiver()
    {
        var s = new Scenario();
        var p = s.Defender;
        p.ReturnGuard(new(24, 6));
        var stock = s.Castle.Inventory;
        stock.SetCountOf(Good.ArrowBundle, 0);
        s.Advance(60);
        Assert.IsFalse(p.HasArmedReserve);
        stock.PushResource(Good.ArrowBundle);
        s.Advance(1);
        Assert.AreEqual(30, p.ReserveReload);
        Assert.AreEqual(0u, stock.GetCountOf(Good.ArrowBundle));
        var copy = ReloadGame(s.Game);
        s.Game.Close();
        copy.SetSpeed(10);
        var owner = copy.GetPlayer(0);
        uint end = copy.GameTime + 29;
        while (copy.GameTime < end) copy.Update();
        Assert.IsFalse(owner.HasArmedReserve);
        while (copy.GameTime == end) copy.Update();
        Assert.IsTrue(owner.HasArmedReserve);
        Assert.AreEqual(new BowKit(24, 0), owner.DrawReserve());
        copy.Close();
    }

    [TestMethod, DataRow("road"), DataRow("capture"), DataRow("stand-down")]
    public void BowReliefAbortedWhileOnTheRoad(string cause)
    {
        var s = new Scenario();
        var p = s.Defender;
        var tower = Watch(s, s.Castle, 30, Building.Front, default);
        p.ReturnGuard(new(24, 2));
        Assert.IsTrue(p.SwapArchers());
        s.Advance(20, () => s.Game.Serfs.Any(b => b.BowRelief && b.SerfState == Serf.State.Walking));
        Assert.AreEqual(1, p.ReliefsOnRoad);
        if (cause == "road")
            Assert.IsTrue(s.Game.DemolishRoad(s.Map.MoveLeft(s.Game.GetFlag(tower.FlagIndex).Position), p));
        if (cause == "capture") tower.Player = 1;
        if (cause == "stand-down")
        {
            tower.ThreatLevel = Building.Interior;
            p.SetKnightOccupation(Building.Interior, 0);
        }
        s.Advance(250);
        Assert.AreEqual(0, p.ReliefsOnRoad);
        Assert.IsFalse(tower.HasBowRelief);
        Assert.AreEqual(1, p.BowReserveCount);
        Assert.AreEqual(new BowKit(24, 2), p.returnedBows.Single());
        Assert.IsFalse(p.SwapArchers());
        Assert.AreEqual(40, p.BowSwapStatus());
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowReliefComparesBasicTrainingWithCastleReserve()
    {
        var s = new Scenario();
        var tower = s.AddTower(30, 24, 1, guards: 1);
        tower.ThreatLevel = Building.Front;
        s.LinkToCastle(tower);
        var stock = s.Castle.Inventory;
        stock.SetCountOf(Good.Plank, 20);
        stock.SetCountOf(Good.Stone, 10);
        Assert.IsTrue(tower.TryBuildBowTower());
        s.Advance(900, () => tower.BowTrainingSeconds == -1);
        Assert.IsTrue(tower.ReceiveBowGoods(1));
        Assert.IsTrue(tower.ReceiveBowGoods(2));
        s.Advance(100, () => tower.BowTrainingSeconds == 90);
        Assert.AreEqual(90, tower.BowTrainingSeconds);
        uint order = s.Game.GameTime;
        s.Advance(120, () => tower.BowTrainingSeconds == 89);
        Assert.AreEqual(89, tower.BowTrainingSeconds);
        uint beginning = s.Game.GameTime - 1;
        Assert.IsTrue(beginning > order);
        s.Advance(120, () => tower.ArcherCount > 0);
        Assert.AreEqual(90u, s.Game.GameTime - beginning);
        stock.SetCountOf(Good.ArrowBundle, 20);
        stock.SetCountOf(Good.Bow, 1);
        s.Defender.SetBowReserveTarget(1);
        s.Advance(30, () => s.Defender.BowReserveTraining);
        uint reserve = s.Game.GameTime;
        s.Advance(120, () => s.Defender.BowReserveCount == 1);
        Assert.AreEqual(90u, s.Game.GameTime - reserve);
        Console.WriteLine($"Outpost {beginning - order}s walk + 90s training, castle reserve 90s");
        s.Game.Close();
    }
}
