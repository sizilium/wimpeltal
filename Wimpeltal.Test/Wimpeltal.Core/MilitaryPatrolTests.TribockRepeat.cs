using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockAttackedWhileParkedKeepsAvailableOrders()
    {
        var s = new Scenario();
        try
        {
            var t = SiegeAlarmCrew(s);
            var post = s.AddTower(38, 24, 6, owner: s.Invader);
            s.Map.SetOwner(post.Position, 1);
            for (int zone = 0; zone < 4; ++zone) s.Invader.SetKnightOccupation(zone, 0x41);
            Assert.IsTrue(t.Attack(1, 1));
            s.Advance(90, () => t.Fighting);
            Assert.IsTrue(t.Fighting);
            var tree = s.Map.MoveLeft(t.Position);
            s.Map.SetObject(tree, Map.Object.Tree0, -1);
            Assert.IsTrue(t.ShowTreeOrders && t.TreesInReach().Contains(tree));
            Assert.IsFalse(t.CanOrderTrees);
            Assert.IsFalse(s.Game.SiegeOrder(s.Defender, 17, t.Index, tree));
            Assert.IsFalse(t.Deploy());
            Assert.IsFalse(t.StartRoute(s.Map.Position(32,24)));
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 5, t.Index, 3));
            if (System.Environment.GetEnvironmentVariable("WIMPELTAL_TRIBOCK_ALERT") is { Length: > 0 } path)
            {
                s.Game.SetSpeed(1);
                using var save = new System.IO.MemoryStream();
                GameSave.Write(save, s.Game);
                System.IO.File.WriteAllBytes(path, save.ToArray());
            }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(0)] // old room
    [DataRow(1)] // stop just before release
    [DataRow(2)] // stop with the rock in flight
    [DataRow(3)] // stop while waiting for ammunition
    [DataRow(4)] // reload and continue
    public void TribockRepeatsOnlyTheOriginalOrder(int mode)
    {
        var s = new Scenario();
        Game saved = null;
        try
        {
            var t = SiegeAlarmCrew(s);
            var target = s.AddTower(38, 24, 1, Building.Type.Fortress, s.Invader);
            s.Map.SetOwner(target.Position, s.Invader.Index);
            s.Game.RulesV63 = mode != 0;
            t.Phase = SiegePhase.Ready;
            t.Stones = 1;
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 3, t.Index, target.Position));
            t.Update(2700, false);
            t.Update(23, false);
            Assert.AreEqual(mode != 0, t.CanStop);
            if (mode == 1)
            {
                Assert.IsTrue(t.Stop());
                Assert.AreEqual(1, t.Stones);
                Assert.AreEqual(0, s.Game.SiegeShots.Count);
                Assert.AreEqual(Global.INVALID_MAPPOS, t.Target);
                return;
            }
            t.Update(1, false);
            Assert.AreEqual(0, t.Stones);
            Assert.AreEqual(1, s.Game.SiegeShots.Count);
            if (mode == 2) Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 4, t.Index, 0));
            s.Advance(10);
            Assert.AreEqual(1, target.SiegeDamage);
            Assert.AreEqual(SiegePhase.Ready, t.Phase);
            Assert.AreEqual(mode >= 3, t.CanStop);
            if (mode == 3) Assert.IsTrue(t.Stop());
            if (mode != 4)
            {
                t.Stones = 2;
                s.Advance(80);
                Assert.AreEqual(1, target.SiegeDamage);
                Assert.AreEqual(Global.INVALID_MAPPOS, t.Target);
                return;
            }

            saved = ReloadGame(s.Game);
            t = saved.Tribocks.Single();
            Assert.AreEqual(target.Position, t.Target);
            Assert.IsTrue(t.WaitingToFire && t.CanStop);
            Assert.IsFalse(saved.SiegeOrder(saved.GetPlayer(t.Owner), 7, t.Index, 0));
            t.Stones = 5;
            saved.Resume();
            saved.SetSpeed(10);
            var fortress = saved.GetBuilding(target.Index);
            for (int i = 0; i < 1500 && !fortress.IsBurning; i++) saved.Update();
            Assert.IsTrue(fortress.IsBurning);
            Assert.AreEqual(6 - fortress.SiegeLimit, t.Stones);
            Assert.AreEqual(Global.INVALID_MAPPOS, t.Target);
            Assert.IsFalse(t.CanStop);
        }
        finally
        {
            saved?.Close();
            s.Game.Close();
        }
    }
}
