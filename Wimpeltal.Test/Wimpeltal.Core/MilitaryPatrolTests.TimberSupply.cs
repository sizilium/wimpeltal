using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void TimberSupplyLeavesBlockedFlagsAndGroundAfterReload(bool blockGround)
    {
        var s = new Scenario();
        Game copy = null;
        try
        {
            var wagon = SiegeAlarmCrew(s);
            uint tree = s.Map.Position(30, 25), near = s.Map.Position(28, 25);
            Assert.IsTrue(s.Game.BuildFlag(near, s.Defender));
            s.Map.SetObject(tree, Map.Object.Tree2, -1);
            Assert.IsTrue(wagon.QueueTree(tree));
            var cutter = wagon.Party.Single(o => o.Timber != null).Knight;
            s.Advance(120, () => cutter.CarryingSiegeLog);
            Assert.AreEqual(near, cutter.SiegeTask.Goal);
            s.AddAttacker(s.Castle, near, wait: true, owner: s.Defender);
            s.AddAttacker(s.Castle, s.Map.MoveDownRight(s.Castle.Position), wait: true, owner: s.Defender);
            s.Advance(90, () => cutter.SiegeTask.Goal != near);
            Assert.AreNotEqual(near, cutter.SiegeTask.Goal);
            if (blockGround)
            {
                Assert.IsTrue(cutter.SiegeTask.Timber.Ground);
                uint spot = cutter.SiegeTask.Goal;
                Assert.AreNotEqual(cutter.Position, spot);
                s.AddAttacker(s.Castle, spot, wait: true, owner: s.Defender);
            }
            copy = ReloadGame(s.Game);
            var loaded = copy.Tribocks.Single();
            copy.Resume();
            copy.SetSpeed(10);
            bool dropped = false;
            for (int i = 0; i < 1200 && loaded.CuttingTrees; i++)
            {
                copy.Update();
                foreach (var log in copy.FadingLogs)
                {
                    Assert.AreNotEqual(tree, log.Position);
                    Assert.AreNotEqual(loaded.Position, log.Position);
                    Assert.IsFalse(copy.Map.HasFlag(log.Position));
                    dropped = true;
                }
            }
            Assert.IsTrue(dropped);
            Assert.IsFalse(loaded.CuttingTrees);
            Assert.AreEqual(2, loaded.Guards);
            Assert.IsTrue(loaded.StartRoute(copy.Map.Position(32, 25)));
        }
        finally { copy?.Close(); s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TimberSupplyBlockedBoardingDoesNotTrapTheWagon()
    {
        var s = new Scenario();
        try
        {
            var wagon = SiegeAlarmCrew(s);
            uint tree = s.Map.Position(33, 25);
            s.Map.SetObject(tree, Map.Object.Tree2, -1);
            Assert.IsTrue(wagon.QueueTree(tree));
            var cutter = wagon.Party.Single(o => o.Timber != null).Knight;
            s.Advance(90, () => cutter.CarryingSiegeLog);
            Assert.IsTrue(cutter.CarryingSiegeLog);
            s.AddAttacker(s.Castle, wagon.Position, wait: true, owner: s.Defender);
            Assert.IsFalse(wagon.StartRoute(s.Map.Position(30, 25)));
            s.Advance(90, () => s.Game.FadingLogs.Count != 0);
            Assert.AreEqual(1, s.Game.FadingLogs.Count);
            s.Advance(90, () => !wagon.CuttingTrees);
            Assert.IsFalse(wagon.CuttingTrees);
            Assert.AreSame(wagon, cutter.SiegeTask.Engine);
            Assert.IsTrue(wagon.StartRoute(s.Map.Position(30, 25)));
            s.Advance(120, () => wagon.Guards == 2);
            Assert.AreEqual(2, wagon.Guards);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TimberSupplyAlsoCarriesLogsAwayInDenseForest()
    {
        var s = new Scenario();
        try
        {
            var wagon = SiegeAlarmCrew(s);
            uint tree = s.Map.Position(33, 25);
            foreach (var tile in TimberOrder.Reachable(s.Map, wagon.Owner, tree).ToArray())
                if (tile != wagon.Position) s.Map.SetObject(tile, Map.Object.Pine0, -1);
            s.Map.SetObject(tree, Map.Object.Tree4, -1);
            Assert.IsTrue(wagon.QueueTree(tree));
            s.Advance(120, () => s.Game.FadingLogs.Count != 0);
            var log = s.Game.FadingLogs.Single();
            Assert.AreNotEqual(tree, log.Position);
            Assert.IsTrue(s.Map.Distance(wagon.Position, log.Position) >= 2);
            Assert.IsTrue(log.Opacity > 0);
            s.Advance(120, () => wagon.Guards == 2 && log.Opacity <= 0);
            Assert.AreEqual(2, wagon.Guards);
            Assert.AreEqual(0f, log.Opacity);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void TimberSupplyFinishesFallenTreeAfterRecallOrDismantling(bool dismantle)
    {
        var s = new Scenario();
        Game copy = null;
        try
        {
            // Use a real serial so the last wagon's return orders survive demolition.
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 2);
            var wagon = StartExitTestYard(s);
            uint yard = wagon.Works.FlagPosition;
            wagon.Phase = SiegePhase.Idle;
            wagon.Works = null;
            s.Advance(120, () => wagon.Guards == 2);
            uint tree = s.Map.Position(29, 25);
            s.Map.SetObject(tree, Map.Object.Pine3, -1);
            Assert.IsTrue(wagon.QueueTree(tree));
            var cutter = wagon.Party.Single(o => o.Timber != null).Knight;
            s.Advance(90, () => cutter.Animation == 118);
            Assert.AreEqual(118, cutter.Animation);
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, dismantle ? 8u : 5u, wagon.Index, 0));
            s.Advance(1);
            if (dismantle) Assert.IsNull(cutter.SiegeTask.Engine);
            else Assert.IsTrue(wagon.CuttingTrees);
            copy = ReloadGame(s.Game);
            var returning = copy.GetSerf(cutter.Index);
            var flag = copy.GetFlagAtPosition(yard);
            copy.Resume();
            copy.SetSpeed(10);
            bool delivered = false;
            for (int i = 0; i < 1200 && returning.SiegeTask != null; ++i)
            {
                copy.Update();
                delivered |= flag.ResourceCount > 0;
            }
            Assert.IsTrue(delivered);
            Assert.IsNull(returning.SiegeTask);
            Assert.AreEqual(0, copy.FadingLogs.Count);
        }
        finally { copy?.Close(); s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void TimberSupplyReroutesWhenClosestFlagIsLostOrFull(bool full)
    {
        var s = new Scenario();
        try
        {
            var wagon = SiegeAlarmCrew(s);
            uint tree = s.Map.Position(30, 25), near = s.Map.Position(28, 25);
            Assert.IsTrue(s.Game.BuildFlag(near, s.Defender));
            var flag = s.Game.GetFlagAtPosition(near);
            s.Map.SetObject(tree, Map.Object.Tree2, -1);
            Assert.IsTrue(wagon.QueueTree(tree));
            var cutter = wagon.Party.Single(o => o.Timber != null).Knight;
            s.Advance(120, () => cutter.CarryingSiegeLog);
            Assert.IsTrue(cutter.CarryingSiegeLog);
            Assert.AreEqual(near, cutter.SiegeTask.Goal);
            if (full)
                while (flag.FreeSlots > 0) Assert.IsTrue(flag.DropResource(Resource.Type.Stone, 0));
            else Assert.IsTrue(s.Game.DemolishFlag(near, s.Defender));
            s.Advance(120, () => cutter.LoweringSiegeLog);
            Assert.IsTrue(cutter.LoweringSiegeLog);
            Assert.AreEqual(s.Game.GetFlag(s.Castle.FlagIndex).Position, cutter.Position);
            s.Advance(120, () => wagon.Guards == 2);
            Assert.AreEqual(2, wagon.Guards);
            Assert.AreEqual(0, s.Game.FadingLogs.Count);
        }
        finally { s.Game.Close(); }
    }
}
