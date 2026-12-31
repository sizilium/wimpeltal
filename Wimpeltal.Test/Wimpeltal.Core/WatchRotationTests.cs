using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void WarningOnActualDeparturePrecedesArrivalAndGroupsTheWave(bool watchtower)
    {
        var s = new Scenario();
        var tower = s.AddTower(32,24,6,Building.Type.Tower,s.Invader);
        s.Map.SetOwner(tower.Position,s.Invader.Index);
        var target = watchtower ? s.AddTower(28,24,2) : s.Castle;
        target.ThreatLevel = Building.Front;
        Assert.IsTrue(s.Invader.PrepareAttack(target.Position, 2));
        Assert.IsFalse(s.Defender.HasNotificationOfType(Notification.Type.UnderAttack));
        int pings = 0;
        s.Defender.MessageArrived = letter =>
        {
            Assert.AreEqual(Notification.Type.UnderAttack, letter.NotificationType);
            Assert.IsTrue(letter.HasLocation);
            Assert.AreEqual(target.Position, letter.Position);
            pings++;
        };
        s.Invader.StartAttack();
        Assert.AreEqual(4u,tower.KnightCount);
        static bool Important(Notification.Type type) => UI.Interface.MessageEnabled(type, Option.MessagesImportant);
        Assert.AreEqual(Notification.Type.UnderAttack, s.Defender.CollectNewMessages(Important));
        Assert.AreEqual(Notification.Type.None, s.Defender.CollectNewMessages(Important));
        Assert.AreEqual(1, pings);
        Assert.AreEqual(1, s.Defender.PendingMessages(type => type == Notification.Type.UnderAttack));
        Assert.AreEqual(target.Position,s.Defender.PeekNotification().Position);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void OnlineAttackMarchesWithTheKnightsStillAtTheirPosts(bool rules)
    {
        var s = new Scenario();
        s.Game.TransportRulesV9 = rules;
        var tower = s.AddTower(32,24,6,Building.Type.Tower,s.Invader);
        s.Map.SetOwner(tower.Position,s.Invader.Index);
        s.Castle.ThreatLevel = Building.Front;
        var match = (OnlineMatch)System.Activator.CreateInstance(typeof(OnlineMatch),
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, [0, s.Game, 2], null);
        int ready = s.Invader.KnightsAvailableForAttack(s.Castle.Position);
        Assert.IsTrue(ready > 0);
        Assert.AreEqual(rules, match.Apply(1, [11, s.Castle.Position, s.Castle.Index, (uint)ready + 1]));
        Assert.AreEqual(rules ? 6u - (uint)ready : 6u, tower.KnightCount);
        Assert.IsFalse(match.Apply(0, [11, s.Castle.Position, s.Castle.Index, 1]));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void PatrolOrderHomeEndsInAnotherStore(bool rules)
    {
        var s = new Scenario();
        s.Game.TransportRulesV9 = rules;
        var store = s.PlaceReady(28,24,Building.Type.Stock);
        store.Update(s.Game.Tick);
        s.Game.GetFlag(store.FlagIndex).SetHasInventory();
        s.Game.GetFlag(store.FlagIndex).SetAcceptsSerfs(true);
        var tower = s.AddTower(32,24,1,guards:3);
        s.LinkBuildings(store,tower);
        var knight = s.Game.GetSerf(tower.FirstKnight);
        s.Defender.CycleKnights();
        tower.Update(s.Game.Tick);
        object state = typeof(Serf).GetField("state", System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance).GetValue(knight);
        var returning = state.GetType().GetProperty("ReturningPatrol");
        s.Advance(15, () => knight.SerfState == Serf.State.Walking);
        returning.SetValue(state, true);
        s.Advance(60, () => knight.SerfState == Serf.State.IdleInStock);
        Assert.AreEqual(Serf.State.IdleInStock, knight.SerfState);
        Assert.AreEqual(!rules, returning.GetValue(state));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void RotationKeepsVeteransAndSendsOnlyTraineesPastTheWarehouseWhenConnected(bool connected)
    {
        var s = new Scenario();
        var store = s.PlaceReady(28,24,Building.Type.Stock);
        store.Update(s.Game.Tick);
        s.Game.GetFlag(store.FlagIndex).SetHasInventory();
        s.Game.GetFlag(store.FlagIndex).SetAcceptsSerfs(true);
        var tower = s.AddTower(32,24,1,guards:3);
        if (connected) s.LinkToCastle(store);
        s.LinkBuildings(store,tower);
        var rookie = s.Game.GetSerf(tower.FirstKnight);
        Assert.AreEqual(Serf.Type.Knight0,rookie.SerfType);
        s.Defender.CycleKnights();
        tower.Update(s.Game.Tick);
        Assert.AreEqual(3u,tower.KnightCount);
        s.Advance(15, () => rookie.SerfState == Serf.State.Walking && rookie.WalkingDestination != 0);
        var destination = connected ? s.Castle : store;
        Assert.AreEqual(destination.FlagIndex,rookie.WalkingDestination);
        s.Advance(60, () => rookie.SerfState == Serf.State.IdleInStock);
        Assert.AreEqual(Serf.State.IdleInStock,rookie.SerfState);
        Assert.AreEqual(destination.Inventory.Index,rookie.IdleInStockInventoryIndex);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void RotationRetainsFullVeteranTower()
    {
        var s = new Scenario();
        var tower = s.AddTower(32,24,0,guards:4);
        s.LinkToCastle(tower);
        s.Defender.CycleKnights();
        tower.Update(s.Game.Tick);
        Assert.AreEqual(4u,tower.KnightCount);
    }

    static Serf StockKnightForRotation(Scenario s, Building home, Serf.Type rank)
    {
        var k = s.Game.CreateSerf();
        k.Player = s.Defender.Index;
        k.Position = home.Position;
        k.SerfType = rank;
        k.StayIdleInStock(home.Inventory.Index);
        home.Inventory.SerfIdleInStock(k);
        s.Game.AddKnight(k);
        return k;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    public void RotationCanRelieveAnEliteCastleGuardOnlyWithCover(bool modern, bool attack)
    {
        var s = new Scenario();
        s.Game.RulesV47 = modern;
        var guard = s.AddCastleGarrison(1).Single();
        var rookie = StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
        var tower = s.AddTower(30, 24, 1);
        s.LinkToCastle(tower);
        if (attack) s.Defender.ResetUnderAttackNotificationTime(s.Castle.Position);
        s.Defender.CycleKnights();
        tower.Update(s.Game.Tick);
        Assert.AreEqual(1u, s.Defender.CastleKnights);
        if (modern && !attack)
        {
            Assert.AreEqual(Serf.State.ReadyToLeaveInventory, guard.SerfState);
            Assert.AreEqual(tower.FlagIndex, guard.LeaveInventoryDestination);
            Assert.AreEqual(rookie.Index, s.Castle.FirstKnight);
            Assert.AreEqual(Serf.State.DefendingCastle, rookie.SerfState);
            s.Advance(60, () => guard.SerfState == Serf.State.DefendingTower);
            Assert.AreEqual(Serf.State.DefendingTower, guard.SerfState);
        }
        else
        {
            Assert.AreEqual(guard.Index, s.Castle.FirstKnight);
            Assert.AreEqual(Serf.State.DefendingCastle, guard.SerfState);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(1)]
    [DataRow(6)]
    public void RotationRelievesTheWholeWatchWithoutAbandoningIt(int target)
    {
        var s = new Scenario();
        s.Advance(1);
        var tower = s.AddTower(28, 24, target);
        s.LinkToCastle(tower);
        s.Defender.SetKnightOccupations(0,0,0);
        if (target == 6) s.Defender.SetKnightOccupations(0x40,0x40,0x40);
        var original = s.Game.GetPlayerSerfs(s.Defender)
            .Where(k => k.SerfState == Serf.State.DefendingTower).ToArray();
        Assert.AreEqual(target, original.Length);
        for (int i=0; i<target; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight3);
        s.Defender.CycleKnights();
        s.Advance(150, () =>
        {
            Assert.IsTrue(tower.KnightCount >= (target == 6 ? 4u : 1u) && tower.KnightCount <= target);
            return false;
        });
        var watch = s.Game.GetPlayerSerfs(s.Defender).Where(k => k.SerfState == Serf.State.DefendingTower).ToArray();
        Assert.AreEqual(target, watch.Length);
        Assert.IsTrue(watch.All(k => k.SerfType >= Serf.Type.Knight3),
            string.Join(", ", watch.Select(k => k.SerfType)));
        Assert.IsTrue(original.All(k => k.SerfState == Serf.State.IdleInStock &&
            k.IdleInStockInventoryIndex == s.Castle.Inventory.Index));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void RotationAcrossAStoreCompletesAfterTheTimerAndReload(bool promoted)
    {
        var s = new Scenario();
        s.Advance(1);
        var store = s.PlaceReady(28,24,Building.Type.Stock);
        store.Update(s.Game.Tick);
        s.Game.GetFlag(store.FlagIndex).SetHasInventory();
        s.Game.GetFlag(store.FlagIndex).SetAcceptsSerfs(true);
        var post = s.AddTower(36,24,1);
        s.LinkToCastle(store);
        s.LinkBuildings(store,post);
        s.Defender.SetLowKnightOccupation();
        var outgoing = post.FirstKnight;
        var incoming = StockKnightForRotation(s, s.Castle, Serf.Type.Knight3).Index;
        s.Defender.CycleKnights();
        s.Advance(50);
        Assert.IsTrue(s.Defender.Swaps.ToArray().All(t => t == 0));
        Assert.AreEqual(outgoing, post.FirstKnight);
        Assert.AreEqual(1, (int)post.ReliefOrders);
        var copy = ReloadGame(s.Game);
        try
        {
            var tower = copy.GetBuilding(post.Index);
            Assert.AreEqual(1, (int)tower.ReliefOrders);
            if (promoted) copy.GetSerf(outgoing).SerfType = Serf.Type.Knight3;
            var returning = promoted ? incoming : outgoing;
            copy.SetSpeed(10);
            uint end = copy.GameTime + 300;
            while (copy.GameTime < end && copy.GetSerf(returning).SerfState != Serf.State.IdleInStock)
            {
                copy.Update();
                Assert.AreEqual(1u, tower.KnightCount);
            }
            Assert.AreEqual(promoted ? outgoing : incoming, tower.FirstKnight);
            Assert.AreEqual(0, (int)tower.ReliefOrders);
            Assert.AreEqual(Serf.State.IdleInStock, copy.GetSerf(returning).SerfState);
            Assert.AreEqual(s.Castle.Inventory.Index, copy.GetSerf(returning).IdleInStockInventoryIndex);
        }
        finally { copy.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void RotationSelectsEliteOverNearbyRecruit()
    {
        var s = new Scenario();
        var store = s.PlaceReady(28,24,Building.Type.Stock);
        store.Update(s.Game.Tick);
        s.Game.GetFlag(store.FlagIndex).SetHasInventory();
        s.Game.GetFlag(store.FlagIndex).SetAcceptsSerfs(true);
        var tower = s.AddTower(32,24,1);
        s.LinkToCastle(store);
        s.LinkBuildings(store,tower);
        var trainee = StockKnightForRotation(s, store, Serf.Type.Knight0);
        var elite = StockKnightForRotation(s, s.Castle, Serf.Type.Knight4);
        s.Defender.CycleKnights();
        tower.Update(s.Game.Tick);
        Assert.AreEqual(Serf.State.IdleInStock,trainee.SerfState);
        Assert.AreEqual(Serf.State.ReadyToLeaveInventory,elite.SerfState);
        Assert.AreEqual(tower.FlagIndex,elite.LeaveInventoryDestination);
    }
}
