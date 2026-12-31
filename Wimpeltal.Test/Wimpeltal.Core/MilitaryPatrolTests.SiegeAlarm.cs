using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static Tribock SiegeAlarmCrew(Scenario s)
    {
        s.AddCastleGarrison(1);
        AddSiegeReserve(s, 2);
        var engine = EngineInField(s, 0, 31, 2);
        s.Advance(120, () => engine.Guards == 2);
        Assert.AreEqual(2, engine.Guards);
        engine.Stones = 6;
        while (s.Invader.HasAnyNotification) s.Invader.PopNotification();
        return engine;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockAttackSendsLocatedMailWithoutHornEvenAfterReload()
    {
        var s = new Scenario();
        try
        {
            var wagon = SiegeAlarmCrew(s);
            var tower = s.AddTower(38, 24, 6, owner: s.Invader);
            s.Map.SetOwner(tower.Position, 1);
            for (int zone = 0; zone < 4; ++zone) s.Invader.SetKnightOccupation(zone, 0x41);
            var owner = s.Defender;
            while (owner.HasAnyNotification) owner.PopNotification();
            Assert.IsTrue(wagon.Attack(1, 1));
            Assert.IsTrue(owner.UnderAttackForAdvice());
            Assert.IsTrue(owner.HasNotificationOfType(Notification.Type.TribockUnderAttack));
            Assert.AreEqual(0, owner.PendingMessages(Notification.IsAlarm));
            bool Important(Notification.Type t) => Interface.MessageEnabled(t, Option.MessagesImportant);
            Assert.AreEqual(Notification.Type.TribockUnderAttack, owner.CollectNewMessages(Important));
            Assert.IsFalse(Notification.IsAlarm(Notification.Type.TribockUnderAttack));
            // A second attack on the wagon must not drown out a simultaneous settlement alarm.
            var second = s.Map.Position(35, 25);
            owner.WarnOfAttack(s.Castle.Position, 1);
            owner.WarnOfAttack(second, 1, Notification.Type.TribockUnderAttack);
            Assert.AreEqual(Notification.Type.UnderAttack, owner.CollectNewMessages(Important));
            owner.AddNotification(Notification.Type.UnderSiege, tower.Position, 1);
            Assert.AreEqual(Notification.Type.UnderSiege, owner.CollectNewMessages(Important));
            var reload = ReloadGame(s.Game);
            try
            {
                var inbox = reload.GetPlayer(owner.Index);
                var warning = inbox.PopNotification();
                Assert.AreEqual(Notification.Type.TribockUnderAttack, warning.NotificationType);
                Assert.IsTrue(warning.HasLocation);
                Assert.AreEqual(wagon.Footprint, warning.Position);
                var moved = reload.Tribocks.Single();
                Assert.AreEqual(moved.Index, warning.AttackedEngine);
                moved.Position = reload.Map.MoveRight(moved.Position);
                Assert.AreSame(moved, warning.AttackedTribock(reload, owner.Index));
                Assert.IsNull(warning.AttackedTribock(reload, s.Invader.Index));
                moved.Phase = SiegePhase.Burning;
                Assert.IsNull(warning.AttackedTribock(reload, owner.Index));
                Assert.AreEqual(s.Invader.Index, warning.Data);
                Assert.AreEqual(Notification.Type.UnderAttack, inbox.PopNotification().NotificationType);
                Assert.AreEqual(Notification.Type.TribockUnderAttack, inbox.PopNotification().NotificationType);
                Assert.AreEqual(Notification.Type.UnderSiege, inbox.PopNotification().NotificationType);
            }
            finally { reload.Close(); }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SiegeBatterySendsOnlyOneLetterEvenWhenFirstAlreadyRead()
    {
        var s = new Scenario();
        try
        {
            var first = SiegeAlarmCrew(s);
            var second = new Tribock(s.Game, 2, 0, s.Map.Position(35, 25));
            Assert.AreNotEqual(first.Index, second.Index);
            s.Invader.WarnOfSiege(first);
            Assert.AreEqual(Notification.Type.UnderSiege, s.Invader.PopNotification().NotificationType);
            s.Invader.WarnOfSiege(second);
            Assert.AreEqual(0, s.Invader.PendingMessages(Notification.IsAlarm));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SiegeAlarmIsImportantAndOnlyOncePerDeploymentAcrossSave()
    {
        var s = new Scenario();
        try
        {
            var engine = SiegeAlarmCrew(s);
            var target = s.AddTower(38, 24, 1, owner: s.Invader);
            s.AddTower(39, 28, 1, owner: s.Invader);
            s.Invader.AddNotification(Notification.Type.WinFight, target.Position, 0);
            Assert.IsTrue(engine.Deploy());
            Assert.AreEqual(SiegePhase.Deploying, engine.Phase);
            Assert.AreEqual(Global.INVALID_MAPPOS, engine.Target);
            Assert.AreEqual(Notification.Type.UnderSiege,
                s.Invader.CollectNewMessages(t => Interface.MessageEnabled(t, Option.MessagesImportant)));
            Assert.AreEqual(Notification.Type.WinFight, s.Invader.PopNotification().NotificationType);
            Assert.AreEqual(1, s.Invader.PendingMessages(Notification.IsAlarm));
            var alarm = s.Invader.PopNotification();
            Assert.AreEqual(Notification.Type.UnderSiege, alarm.NotificationType);
            Assert.IsTrue(alarm.HasLocation);
            Assert.AreEqual(engine.Position, alarm.Position);
            Assert.AreEqual(engine.Owner, alarm.Data);
            var reload = ReloadGame(s.Game);
            try
            {
                var gun = reload.Tribocks.Single();
                var red = reload.GetPlayer(1);
                reload.SetSpeed(10);
                for (int tick = 0; tick < 350; tick++) reload.Update();
                Assert.IsTrue(gun.Aim(target.Position));
                Assert.IsTrue(gun.Stop());
                Assert.IsTrue(gun.Aim(target.Position));
                for (int tick = 0; tick < 300; tick++) reload.Update();
                Assert.AreEqual(1, reload.GetBuildingAtPosition(target.Position).SiegeDamage);
                Assert.AreEqual(0, red.PendingMessages(Notification.IsAlarm));
                Assert.IsTrue(reload.SiegeOrder(reload.GetPlayer(0), 4, gun.Index, 0));
                Assert.IsTrue(reload.SiegeOrder(reload.GetPlayer(0), 7, gun.Index, 0));
                for (int tick = 0; tick < 100; tick++) reload.Update();
                Assert.IsTrue(gun.Deploy());
                Assert.AreEqual(0, red.PendingMessages(Notification.IsAlarm));
                Assert.IsTrue(red.UnderAttackForAdvice());
                for (int i = 0; i < 1800 && reload.GameTime < s.Game.GameTime + 300; ++i) reload.Update();
                Assert.IsTrue(reload.GameTime >= s.Game.GameTime + 300);
                red.WarnOfSiege(gun);
                Assert.AreEqual(0, red.PendingMessages(Notification.IsAlarm));
                var reinforcement = new Tribock(reload, 2, 0, reload.Map.Position(35, 25));
                reload.Tribocks.Add(reinforcement);
                red.WarnOfSiege(reinforcement);
                Assert.AreEqual(0, red.PendingMessages(Notification.IsAlarm));
                red.EndSiegeAlert(gun.Index);
                red.WarnOfSiege(gun);
                Assert.AreEqual(0, red.PendingMessages(Notification.IsAlarm));
                red.EndSiegeAlert(reinforcement.Index);
                red.EndSiegeAlert(gun.Index);
                red.WarnOfSiege(gun);
                Assert.AreEqual(1, red.PendingMessages(Notification.IsAlarm));
            }
            finally { reload.Close(); }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(33u, 6)] // too close
    [DataRow(45u, 6)] // too far
    [DataRow(38u, 0)] // no ammunition
    public void SiegeAlarmRequiresAShotInRange(uint x, int stones)
    {
        var s = new Scenario();
        try
        {
            var engine = SiegeAlarmCrew(s);
            s.AddTower(x, 25, 1, owner: s.Invader);
            engine.Stones = stones;
            Assert.IsTrue(engine.Deploy());
            Assert.AreEqual(0, s.Invader.PendingMessages(Notification.IsAlarm));
            Assert.AreEqual(0, s.Defender.PendingMessages(Notification.IsAlarm));
        }
        finally { s.Game.Close(); }
    }
}
