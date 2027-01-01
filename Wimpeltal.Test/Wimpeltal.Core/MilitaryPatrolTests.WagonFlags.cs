using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Rule 71: a wagon rolls over an empty flag, and people wait until it has passed.
public partial class MilitaryPatrolTests
{
    // A wall with a single gap two steps to the right, and a flag in that gap.
    static (Tribock, Flag, uint End) FlagInTheGap(Scenario s)
    {
        var t = EngineInField(s, 0, 36, 0);
        uint gap = s.Map.PositionAdd(t.Position, 1, 2);
        for (int x = -14; x <= 14; x++)
        {
            uint at = s.Map.PositionAdd(gap, x, 0);
            if (x != 0 && s.Map.GetObject(at) == Map.Object.None) s.Map.SetObject(at, Map.Object.Stone, -1);
        }
        var flag = s.Game.CreateFlag();
        flag.Player = s.Defender.Index;
        flag.Position = gap;
        s.Map.SetObject(gap, Map.Object.Flag, (int)flag.Index);
        return (t, flag, s.Map.PositionAdd(t.Position, 2, 4));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OnlyGoodsAtAFlagStopTheWagon()
    {
        var s = new Scenario();
        try
        {
            var (t, flag, end) = FlagInTheGap(s);
            var marks = new List<(uint Tile, Tribock.BarrierKind Kind)>();
            var direct = new List<uint>();
            Assert.IsTrue(t.SensibleRoute(end, marks) is { Count: 4 } open && open.Contains(flag.Position));
            Assert.IsNull(t.Path(flag.Position), "A flag is no place to stand");

            s.Game.RulesV71 = false;
            marks.Clear();
            Assert.IsNull(t.SensibleRoute(end, marks), "Earlier online rules stay as they were");
            s.Game.RulesV71 = true;
            marks.Clear();

            Assert.IsTrue(flag.DropResource(Resource.Type.Plank, 0));
            marks.Clear();
            Assert.IsNull(t.SensibleRoute(end, marks, direct));
            CollectionAssert.AreEqual(new[] { (flag.Position, Tribock.BarrierKind.Goods) }, marks);
            // Yellow up to the step before the flag.
            marks.Clear();
            Assert.AreEqual(direct.IndexOf(flag.Position), t.Obstacles(t.RouteStart, direct, marks));
            Assert.IsTrue(t.Obstacles(t.RouteStart, direct, marks) > 0);

        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PeopleWaitWhileTheWagonRollsOverTheFlag()
    {
        var s = new Scenario();
        try
        {
            var (t, flag, end) = FlagInTheGap(s);
            uint beside = s.Map.MoveRight(flag.Position);
            Assert.IsFalse(s.Game.WaitsForWagon(beside, flag.Position, true));
            Assert.IsTrue(t.StartRoute(end));
            Assert.IsTrue(s.Game.WaitsForWagon(beside, flag.Position, true), "No new goods in front of the wagon");
            Assert.IsFalse(s.Game.WaitsForWagon(beside, flag.Position, false), "There is still time to pass");
            bool crossed = false;
            for (int i = 0; i < 20000 && t.Phase == SiegePhase.Moving; i++)
            {
                t.Update(2, false);
                if (t.To != flag.Position) continue;
                crossed = true;
                Assert.IsTrue(s.Game.WaitsForWagon(beside, flag.Position, false));
                Assert.IsFalse(s.Game.WaitsForWagon(t.Position, flag.Position, false), "Whoever is in the way may leave");
            }
            Assert.IsTrue(crossed);
            Assert.AreEqual(end, t.Position);
            Assert.IsFalse(s.Game.WaitsForWagon(beside, flag.Position, true));
            Assert.AreEqual(Map.Object.Flag, s.Map.GetObject(flag.Position));
        }
        finally { s.Game.Close(); }
    }

    static void Drive(Tribock t, System.Func<bool> until)
    {
        for (int i = 0; i < 20000 && !until(); i++) t.Update(2, i % 50 == 0);
        Assert.IsTrue(until());
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TheWagonNeverStopsOnAFlag()
    {
        foreach (bool stop in new[] { false, true })
        {
            var s = new Scenario();
            try
            {
                var (t, flag, end) = FlagInTheGap(s);
                t.GuardTarget = 0;
                Assert.IsTrue(t.StartRoute(end));
                Drive(t, () => t.To == flag.Position);
                if (stop) Assert.IsTrue(t.Stop());
                else
                    // The way closes behind the flag while the wagon is rolling onto it.
                    for (int x = -14; x <= 14; x++)
                    {
                        uint at = s.Map.PositionAdd(flag.Position, x, 1);
                        if (s.Map.GetObject(at) == Map.Object.None) s.Map.SetObject(at, Map.Object.Stone, -1);
                    }
                Drive(t, () => t.Phase == SiegePhase.Idle);
                Assert.AreNotEqual(flag.Position, t.Position);
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AFlagBuiltOnTheDestinationStopsTheWagonBeforeIt()
    {
        var s = new Scenario();
        try
        {
            var (t, _, end) = FlagInTheGap(s);
            t.GuardTarget = 0;
            Assert.IsTrue(t.StartRoute(end));
            var late = s.Game.CreateFlag();
            late.Player = s.Defender.Index;
            late.Position = end;
            s.Map.SetObject(end, Map.Object.Flag, (int)late.Index);
            Drive(t, () => t.Phase == SiegePhase.Idle);
            Assert.AreNotEqual(end, t.Position);
            Assert.IsFalse(s.Map.HasFlag(t.Position));
        }
        finally { s.Game.Close(); }
    }

    // Goods that come out of a house while the wagon is on its way do not
    // cancel the order. It goes on when the carriers have fetched them.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TheWagonWaitsForGoodsAheadAndGoesOn()
    {
        foreach (bool fetched in new[] { true, false })
        {
            var s = new Scenario();
            try
            {
                var (t, flag, end) = FlagInTheGap(s);
                t.GuardTarget = 0;
                Assert.IsTrue(t.StartRoute(end));
                Assert.IsTrue(flag.DropResource(Resource.Type.Plank, 0));
                Drive(t, () => t.Phase == SiegePhase.Idle);
                Assert.AreEqual(end, t.Destination, "The order stays");
                Assert.IsFalse(s.Game.WaitsForWagon(s.Map.MoveRight(flag.Position), flag.Position, true), "The carriers may come");
                s.Game.RestoreSiege(s.Game.SiegeData());
                t = s.Game.Tribocks.Single(w => w.Index == t.Index);
                Assert.AreEqual(end, t.Destination);
                if (fetched)
                {
                    flag.RemoveAllResources();
                    var type = Resource.Type.None;
                    uint to = 0;
                    flag.PickUpResource(0, ref type, ref to);
                    Assert.AreEqual(0, flag.ResourceCount);
                    Drive(t, () => t.Position == end && t.Phase == SiegePhase.Idle);
                }
                else Drive(t, () => t.Phase == SiegePhase.Idle && t.Destination == Global.INVALID_MAPPOS);
            }
            finally { s.Game.Close(); }
        }
    }

    // The road goes on working: nobody is stuck for good and nothing is lost.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CarriersGoOnAfterTheWagonHasCrossedTheirRoad()
    {
        var s = new CarrierPromotionTests.Scenario();
        try
        {
            s.AddCarrier(1);
            var map = s.Game.Map;
            var junction = s.RoadStart.GetOtherEndFlag(Direction.Right);
            s.LoadBacklog();
            uint middle = map.MoveRight(map.MoveRight(s.RoadStart.Position));
            uint above = map.PositionAdd(middle, -1, -3), below = map.PositionAdd(middle, 1, 3);
            var t = new Tribock(s.Game, 1, 0, above) { Phase = SiegePhase.Idle, GuardTarget = 0 };
            s.Game.Tribocks.Add(t);
            Assert.IsTrue(t.StartRoute(below), "The road itself is no obstacle");
            bool waited = false;
            for (int i = 0; i < 4000; i++)
            {
                s.Game.Update();
                if (t.Phase == SiegePhase.Idle && t.Position != above) { waited = true; }
            }
            Assert.IsTrue(waited, "The wagon did not arrive");
            Assert.AreEqual(below, t.Position);
            s.RunUntil(() => s.RoadStart.GetRoadBacklog(Direction.Right) == 0, maxUpdates: 20000);
            Assert.IsTrue(junction.ResourceCount > 0);
        }
        finally { s.Game.Close(); }
    }
}
