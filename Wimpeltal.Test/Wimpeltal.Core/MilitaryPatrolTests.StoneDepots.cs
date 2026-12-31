using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    // A second road with its own carrier ends at a depot below the wagon.
    static StoneDepot SecondDepot(Scenario s, int stones)
    {
        uint pos = s.Map.Position(35, 29);
        var road = new Road();
        road.Start(s.Map.Position(25, 25));
        for (int i = 0; i < 4; i++) road.Extend(s.Map, Direction.Down);
        while (road.EndPosition != pos)
            road.Extend(s.Map, DirectionCycleCW.CreateDefault()
                .OrderBy(d => s.Map.Distance(s.Map.Move(road.EndPosition, d), pos)).First());
        Assert.IsTrue(s.Game.BuildFlag(pos, s.Defender), "Second flag");
        Assert.IsTrue(s.Game.BuildRoad(road, s.Defender), "Second road");
        s.Advance(200);
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 11, pos, 0), "Second depot");
        var depot = s.Game.Depots.Single(d => d.Position == pos);
        depot.Stones = stones;
        return depot;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void StoneRunSeveralDepotsLoadOneWagonTogether(bool current)
    {
        var (s, wagon, first) = StoneRunScene();
        try
        {
            wagon.CancelLoading();
            var second = SecondDepot(s, 6);
            s.Game.RulesV61 = current;
            first.Stones = 6;
            wagon.Stones = 0;
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 6, wagon.Index, 0));
            uint begin = s.Game.GameTime;
            bool together = false;
            s.Advance(900, () =>
            {
                together |= s.Game.Serfs.Where(w => w.StoneRun?.Loaded == true).Select(w => w.StoneRun.Origin).Distinct().Count() == 2;
                Assert.IsTrue(wagon.Stones <= 6);
                return wagon.Stones == 6 && !s.Game.HasStoneRuns;
            });
            Console.WriteLine($"Loaded in {s.Game.GameTime - begin} s, {first.Stones}+{second.Stones} left");
            Assert.AreEqual(6, wagon.Stones, StoneRunStatus(s.Game));
            Assert.AreEqual(6, first.Stones + second.Stones, "No stone is lost or doubled.");
            Assert.AreEqual(current, together);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void StoneRunNextDepotTakesOverWhenTheFirstIsGone()
    {
        var (s, wagon, first) = StoneRunScene();
        try
        {
            wagon.CancelLoading();
            var second = SecondDepot(s, 6);
            wagon.Stones = 0;
            wagon.LoadFlag = first.Position;
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 12, first.Position, 0));
            s.Advance(900, () => wagon.Stones == 6 && !s.Game.HasStoneRuns);
            Assert.AreEqual(6, wagon.Stones, StoneRunStatus(s.Game));
            Assert.IsTrue(second.Stones <= 1, $"{second.Stones}");
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void StoneRunStandingWagonLoadsWithoutAnOrder(bool current)
    {
        var (s, wagon, depot) = StoneRunScene();
        try
        {
            wagon.CancelLoading();
            s.Game.RulesV61 = current;
            s.Advance(400, () => wagon.Stones == 6 && !s.Game.HasStoneRuns);
            Assert.AreEqual(current ? 6 : 0, wagon.Stones, StoneRunStatus(s.Game));
            if (!current) return;
            // One shot later it fills up again.
            --wagon.Stones;
            depot.Stones = 1;
            s.Advance(200, () => wagon.Stones == 6);
            Assert.AreEqual(6, wagon.Stones);
        }
        finally { s.Game.Close(); }
    }

    // Only one tile next to the wagon can be walked on.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void StoneRunSingleAccessNeverJams()
    {
        var (s, wagon, _) = StoneRunScene(true);
        try
        {
            foreach (var d in DirectionCycleCW.CreateDefault())
                if (d != Direction.Left) s.Map.SetObject(s.Map.Move(wagon.Position, d), Map.Object.Stone0, 0);
            s.Advance(1500, () => wagon.Stones == 6 && !s.Game.HasStoneRuns);
            Assert.AreEqual(6, wagon.Stones, StoneRunStatus(s.Game));
            Assert.IsFalse(s.Game.HasStoneRuns, StoneRunStatus(s.Game));
        }
        finally { s.Game.Close(); }
    }
}
