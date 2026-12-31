using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Rule 39: shorter ways instead of fewer roads, no way back out of a jam, and the order of pickups.
public partial class WarehouseRoutingTests
{
    // One long road over the top, or two short ones along the bottom with a flag between them.
    (Flag Start, Flag Middle, Flag End) LongAndShortWay()
    {
        var start = AddFlag(1, 8, 16);
        var middle = AddFlag(2, 11, 16);
        var end = AddFlag(3, 14, 16);
        Connect(start, middle, Direction.Right);
        Connect(middle, end, Direction.Right);
        var road = new Road();
        road.Start(start.Position);
        foreach (var step in new[] { Direction.UpLeft, Direction.UpLeft, Direction.UpLeft }.Concat(Enumerable.Repeat(Direction.Right, 9))
            .Concat([Direction.Down, Direction.Down, Direction.Down]))
        {
            uint tile = road.EndPosition;
            road.Extend(map, step);
            map.AddPath(tile, step);
            map.AddPath(road.EndPosition, step.Reverse());
        }
        Assert.AreEqual(end.Position, road.EndPosition);
        start.LinkWithFlag(end, false, road.Last.Reverse(), Direction.UpLeft, road);
        start.CompleteSerfRequest(Direction.UpLeft);
        end.CompleteSerfRequest(road.Last.Reverse());
        Staff([start, middle, end]);
        return (start, middle, end);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void GoodTakesTheShorterWayEvenOverMoreRoads(bool rules)
    {
        game.RulesV39 = rules;
        var (start, _, end) = LongAndShortWay();
        FinishWarehouse(end);
        end.SetHasInventory();
        end.SetAcceptsResources(true);
        Assert.IsTrue(start.DropResource(Resource.Type.GoldBar, end.Index));
        start.Update();
        Assert.AreEqual(rules, start.IsScheduled(Direction.Right));
        Assert.AreEqual(!rules, start.IsScheduled(Direction.UpLeft));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void GoodsUseTheLongerWayOnceTheShortOneIsCrowded()
    {
        var (start, _, end) = LongAndShortWay();
        FinishWarehouse(end);
        end.SetHasInventory();
        end.SetAcceptsResources(true);
        for (int i = 0; i < 8; i++)
        {
            Assert.IsTrue(start.DropResource(Resource.Type.GoldBar, end.Index));
            start.Update();
        }
        Assert.IsTrue(start.IsScheduled(Direction.Right));
        Assert.IsTrue(start.IsScheduled(Direction.UpLeft));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void WalkerTakesTheShorterWay(bool rules)
    {
        game.RulesV39 = rules;
        var (start, middle, end) = LongAndShortWay();
        var walker = AddCarrier(9, start.Position, Serf.State.Walking,
            ("state.dest", (int)end.Index), ("state.dir", 0), ("state.dir1", -2), ("state.res", 0), ("state.wait_counter", 0));
        game.SetSpeed(2);
        bool overTheMiddle = false;
        for (int i = 0; i < 2500 && walker.Position != end.Position; i++)
        {
            game.Update();
            overTheMiddle |= walker.Position == middle.Position;
        }
        Assert.AreEqual(end.Position, walker.Position);
        Assert.AreEqual(rules, overTheMiddle);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void GoodWaitsLongerForASlotWhenThereIsOnlyOneRoad()
    {
        var start = AddFlag(1, 10, 14);
        var full = AddFlag(2, 14, 14);
        var end = AddFlag(3, 18, 14);
        Connect(start, full, Direction.Right);
        Connect(full, end, Direction.Right);
        FinishWarehouse(end);
        end.SetHasInventory();
        end.SetAcceptsResources(true);
        for (int i = 0; i < 8; i++) Assert.IsTrue(full.DropResource(Resource.Type.Stone, end.Index));
        var carrier = AddCarrier(1, map.MoveRight(start.Position), Serf.State.Transporting,
            ("state.res", (int)Resource.Type.GoldBar), ("state.dest", (int)end.Index), ("state.dir", (int)Direction.Left),
            ("state.dir1", 0), ("state.wait_counter", 0));
        game.SetSpeed(2);
        int Wait()
        {
            int updates = 0;
            for (; updates < 60000 && start.ResourceCount == 0; ++updates) game.Update();
            return updates;
        }
        int patient = Wait();
        Assert.IsTrue(patient is > 4000 and < 60000, $"{patient} updates: long, but not for ever.");
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void EmptyCarrierTurnsRoundForAGoodBehindHim(bool rules)
    {
        game.RulesV39 = rules;
        var start = AddFlag(1, 6, 14);
        var end = AddFlag(2, 16, 14);
        Connect(start, end, Direction.Right);
        FinishWarehouse(end);
        end.SetHasInventory();
        end.SetAcceptsResources(true);
        Staff([start, end]);
        // On his way to the far end, a third of the road done.
        var carrier = AddCarrier(1, map.Position(9, 14), Serf.State.Transporting,
            ("state.res", (int)Resource.Type.None), ("state.dest", 0), ("state.dir", (int)Direction.Left),
            ("state.dir1", 0), ("state.wait_counter", 0));
        Assert.IsTrue(start.DropResource(Resource.Type.GoldBar, end.Index));
        start.Update();
        Assert.IsTrue(start.IsScheduled(Direction.Right));
        game.SetSpeed(2);
        uint farthest = 9;
        for (int i = 0; i < 3000 && carrier.GetHeldResource(out _) == Resource.Type.None; i++)
        {
            game.Update();
            farthest = System.Math.Max(farthest, map.PositionColumn(carrier.Position));
        }
        Assert.AreEqual(Resource.Type.GoldBar, carrier.GetHeldResource(out _));
        Assert.AreEqual(rules, farthest <= 10);
    }

    // Rule 52. Six steps straight on, or eight round the bottom.
    (Flag Start, Flag End, Direction Back) StraightAndRound(bool boat = false)
    {
        var start = AddFlag(1, 8, 16);
        var end = AddFlag(2, 14, 16);
        Connect(start, end, Direction.Right);
        var road = new Road();
        road.Start(start.Position);
        foreach (var step in new[] { Direction.Down }.Concat(Enumerable.Repeat(Direction.Right, 6)).Append(Direction.Up))
        {
            uint tile = road.EndPosition;
            road.Extend(map, step);
            map.AddPath(tile, step);
            map.AddPath(road.EndPosition, step.Reverse());
        }
        Assert.AreEqual(end.Position, road.EndPosition);
        var back = road.Last.Reverse();
        start.LinkWithFlag(end, boat, back, Direction.Down, road);
        start.CompleteSerfRequest(Direction.Down);
        end.CompleteSerfRequest(back);
        Staff([start, end]);
        FinishWarehouse(end);
        end.SetHasInventory();
        end.SetAcceptsResources(true);
        return (start, end, back);
    }

    Serf TrainedCarrierRoundTheBottom(Flag start, Flag end)
    {
        var home = AddFlag(5, 18, 19);
        var house = game.PlaceBuilding(map.MoveUpLeft(home.Position), Building.Type.Residence, player);
        for (int i = 0; i < 1500 && !house.IsDone; i++) house.BuildProgress();
        house.TrainingCarrier = 101;
        var worker = AddCarrier(101, map.MoveDown(start.Position), Serf.State.Transporting,
            ("state.res", (int)Resource.Type.None), ("state.dest", 0), ("state.dir", (int)Direction.Right),
            ("state.dir1", 0), ("state.wait_counter", 0), ("carrier.training_stage", (int)CarrierStage.Trained),
            ("carrier.house", (int)house.Index), ("carrier.road_flag", (int)start.Index),
            ("carrier.road_end", (int)end.Index), ("carrier.road_direction", (int)Direction.Down),
            ("carrier.walk_remainder", 0));
        Assert.IsTrue(worker.IsAdvancedCarrier);
        return worker;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void GoodPrefersTheRoadOfAnAdvancedCarrier(bool rules)
    {
        game.RulesV52 = rules;
        var (start, end, _) = StraightAndRound();
        var worker = TrainedCarrierRoundTheBottom(start, end);
        Assert.IsTrue(start.DropResource(Resource.Type.GoldBar, end.Index));
        start.Update();
        Assert.AreEqual(rules, start.IsScheduled(Direction.Down));
        Assert.AreEqual(!rules, start.IsScheduled(Direction.Right));

        // Without his house he is an ordinary carrier again, and the straight road wins.
        if (!rules) return;
        game.GetBuilding(worker.Game.Buildings.Single(b => b.BuildingType == Building.Type.Residence).Index).TrainingCarrier = 0;
        Assert.IsTrue(start.DropResource(Resource.Type.Stone, end.Index));
        start.Update();
        Assert.IsTrue(start.IsScheduled(Direction.Right));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void GoodPrefersTheFasterBoat(bool rules)
    {
        game.RulesV52 = rules;
        var (start, end, _) = StraightAndRound(boat: true);
        Assert.IsTrue(start.IsWaterPath(Direction.Down));
        Assert.IsTrue(start.DropResource(Resource.Type.GoldBar, end.Index));
        start.Update();
        Assert.AreEqual(rules, start.IsScheduled(Direction.Down));
        Assert.AreEqual(!rules, start.IsScheduled(Direction.Right));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ACrowdOnTheFastRoadStillSharesTheOtherOne()
    {
        var (start, end, _) = StraightAndRound();
        TrainedCarrierRoundTheBottom(start, end);
        for (int i = 0; i < 4; i++)
        {
            Assert.IsTrue(start.DropResource(Resource.Type.GoldBar, end.Index));
            start.Update();
        }
        Assert.IsTrue(start.IsScheduled(Direction.Down));
        Assert.IsTrue(start.IsScheduled(Direction.Right));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SeveralCarriersOnOneRoadCountOnAverage()
    {
        var (start, end, back) = StraightAndRound();
        TrainedCarrierRoundTheBottom(start, end);
        int Cost(Flag flag, Direction road) => RoadCosts.OfRoad(flag, road, goods: true) - RoadCosts.HandOver;
        int plain = Cost(start, Direction.Down);
        game.FastRoads.Refresh(game);
        Assert.AreEqual((plain * 5 + 7) / 8, Cost(start, Direction.Down));
        Assert.AreEqual(Cost(start, Direction.Down), Cost(end, back));
        start.SetRoadTransporters(Direction.Down, 2);
        Assert.AreEqual((plain * 13 + 15) / 16, Cost(start, Direction.Down));
        Assert.AreEqual(plain, RoadCosts.OfRoad(start, Direction.Down, goods: false), "Walkers keep their own pace.");
    }

    // Goods that arrive in an hour of play when a new one is set down now and then or all the time.
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false, 90)]
    [DataRow(false, 40)]
    [DataRow(false, 15)]
    [DataRow(true, 90)]
    [DataRow(true, 40)]
    [DataRow(true, 15)]
    public void FastRoadsDoNotCostThroughput(bool boat, int seconds)
    {
        (int Goods, double Time) Run(bool rules)
        {
            Initialize();
            game.RulesV52 = rules;
            var (start, end, _) = StraightAndRound(boat);
            if (boat)
                AddCarrier(101, map.MoveDown(start.Position), Serf.State.Transporting, ("type", (int)Serf.Type.Sailor),
                    ("state.res", (int)Resource.Type.None), ("state.dest", 0), ("state.dir", (int)Direction.Right),
                    ("state.dir1", 0), ("state.wait_counter", 0));
            else TrainedCarrierRoundTheBottom(start, end);
            AddCarrier(102, map.MoveRight(start.Position), Serf.State.Transporting,
                ("state.res", (int)Resource.Type.None), ("state.dest", 0), ("state.dir", (int)Direction.Right),
                ("state.dir1", 0), ("state.wait_counter", 0));
            game.SetSpeed(2);
            var store = end.Building.Inventory;
            uint before = store.GetCountOf(Resource.Type.GoldBar);
            int set = 0; long lying = 0;
            for (int i = 0; i < 90000; i++)
            {
                if (i % (25 * seconds) == 0 && start.DropResource(Resource.Type.GoldBar, end.Index)) set++;
                game.Update();
                lying += set - (store.GetCountOf(Resource.Type.GoldBar) - before);
            }
            int got = (int)(store.GetCountOf(Resource.Type.GoldBar) - before);
            return (got, lying / 25.0 / Math.Max(1, got));
        }
        var old = Run(false);
        var now = Run(true);
        Console.WriteLine($"{(boat ? "boat" : "advanced carrier")}, one good every {seconds} s: {old.Goods} goods in {old.Time:0.0} s before, {now.Goods} in {now.Time:0.0} s now");
        Assert.IsTrue(now.Goods >= old.Goods * 0.98, $"{old} {now}");
        Assert.IsTrue(now.Time <= old.Time * 1.02, $"{old} {now}");
    }
}
