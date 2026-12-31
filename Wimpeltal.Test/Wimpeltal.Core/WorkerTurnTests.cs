using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class WorkerTurnTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SharpTurnsCatchUpInOneArcWithoutSkippingAnyView()
    {
        int worstDelay = 0;
        foreach (bool fine in new[] { true, false })
        foreach (int fps in new[] { 20, 30, 60 })
        foreach (int degrees in fine ? new[] { 90, 120, 150, 180 } : new[] { 120, 180 })
        {
            int count = fine ? 12 : 6, steps = degrees * count / 360;
            int slowest = 0;
            foreach (int sign in new[] { -1, 1 })
            for (int from = 0; from < count; ++from)
            {
                var turn = new WorkerTurn();
                int last = 0, previousTick = -1, changed = -1;
                int side = degrees == 180 ? 1 : sign;
                for (int frame = 0; frame < fps * 2; ++frame)
                {
                    int target = frame < 5 ? from : from + side * steps;
                    float angle = target * System.MathF.Tau / count;
                    int now = 2 * (50 * frame / fps);
                    // Some frames have several updates, some have none.
                    for (int tick = previousTick < 0 ? 0 : previousTick + 2; tick <= now; tick += 2)
                    {
                        int body = 53, head = 12;
                        uint bank = turn.Apply(ref body, ref head, (65520 + tick) & 65535,
                            new(System.MathF.Cos(angle), System.MathF.Sin(angle)), fine,
                            new((uint)frame, unchecked(int.MaxValue - 100 + frame * 1000 / fps)));
                        int shown = (body - 48) / 8 * (fine ? 2 : 1) + (bank == 0 ? 0 : 1);
                        int current = (side * (shown - from) + count) % count;
                        Assert.AreEqual(5, body & 7);
                        Assert.AreEqual(12 + (body - 48) / 8, head);
                        if (current != last)
                        {
                            Assert.AreEqual(last + 1, current);
                            if (last == 0) Assert.IsTrue(frame <= 6, "Late first turn step");
                            else Assert.IsTrue((frame - changed) * 1000 >= 29 * fps, "Skipped a visible view");
                            changed = frame;
                            last = current;
                        }
                    }
                    previousTick = now;
                    if (last != steps) continue;
                    slowest = System.Math.Max(slowest, (frame - 5) * 1000 / fps);
                    break;
                }
                Assert.AreEqual(steps, last);
            }
            System.Console.WriteLine($"{count} views, {fps} fps, {degrees} degrees: {slowest} ms");
            worstDelay = System.Math.Max(worstDelay, slowest - (fps == 20 ? 260 : 210));
        }
        Assert.AreEqual(0, worstDelay);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TimeSpentInsideDoesNotLeaveAStaleHeadingOnExit()
    {
        foreach (bool hiddenUpdate in new[] { true, false })
        {
            var turn = new WorkerTurn();
            int body = 0, head = 0;
            turn.Apply(ref body, ref head, 0, high: true, renderFrame: new(1, 0));
            body = head = -1;
            if (hiddenUpdate) turn.Apply(ref body, ref head, 56, high: true, renderFrame: new(16, 535));
            body = 24;
            turn.Apply(ref body, ref head, 60, high: true, renderFrame: new(17, 568));
            Assert.AreEqual(24, body);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SharpTurnWaitsForSimulationAndKeepsPaceWhenTheExitChanges()
    {
        var turn = new WorkerTurn();
        int View(int direction, int tick, int ms, uint frame)
        {
            int body = 0, head = 0;
            float angle = direction * System.MathF.PI / 6;
            uint bank = turn.Apply(ref body, ref head, tick, new(System.MathF.Cos(angle), System.MathF.Sin(angle)),
                true, new(frame, ms));
            return body / 8 * 2 + (bank != 0 ? 1 : 0);
        }
        Assert.AreEqual(0, View(0, 0, 0, 0));
        Assert.AreEqual(0, View(0, 6, 60, 1));
        Assert.AreEqual(1, View(4, 12, 120, 2));
        Assert.AreEqual(1, View(4, 14, 140, 3));
        Assert.AreEqual(1, View(4, 14, 1140, 4)); // paused
        Assert.AreEqual(2, View(4, 16, 1160, 5));
        Assert.AreEqual(2, View(5, 24, 1160, 5)); // another update in this frame
        Assert.AreEqual(3, View(5, 28, 1200, 6));
        Assert.AreEqual(4, View(5, 32, 1240, 7));
        Assert.AreEqual(5, View(5, 36, 1280, 8));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SkiffResumesTheMooredHeadingAfterTheDeliveryWalk()
    {
        foreach (bool detailed in new[] { false, true })
        for (var d = Direction.Right; d <= Direction.Up; ++d)
        {
            var turn = new WorkerTurn();
            int body = 8, head = 1;
            turn.Apply(ref body, ref head, 0);
            turn.Reboard(d, 100, new(30, 500));
            for (int i = 0; i <= 12; i++)
            {
                body = 96 + (int)d.Reverse() * 8 + 3;
                head = -1;
                uint bank = turn.Apply(ref body, ref head, 100 + i * 12, default, detailed, new((uint)(30 + i * 2), 500 + i * 33));
                int shown = (body - 96) / 8 * 2 + (bank == 0 ? 0 : 1);
                int advanced = (shown - 2 * (int)d + 12) % 12;
                Assert.AreEqual(System.Math.Min(6, i * (detailed ? 1 : 2)), advanced);
                Assert.AreEqual(3, body % 8);
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FerryQueueUsesDryGroundOnEveryBank()
    {
        foreach (int water in new[] { 3, 7, 15, 31 })
        for (int i = 0; i < 6; i++)
        {
            var map = new Map(new MapGeometry(3), null);
            uint tile = map.Position(0, 0);
            var generator = new FlatGrassMapGenerator(map);
            var tiles = generator.GetLandscape();
            var back = map.MoveUpLeft(tile);
            int wet = (water << i | water >> (6-i)) & 63;
            if ((wet & 1) != 0) tiles[tile].TypeDown = Map.Terrain.Water2;
            if ((wet & 2) != 0) tiles[tile].TypeUp = Map.Terrain.Water2;
            if ((wet & 4) != 0) tiles[map.MoveLeft(tile)].TypeDown = Map.Terrain.Water2;
            if ((wet & 8) != 0) tiles[back].TypeUp = Map.Terrain.Water2;
            if ((wet & 16) != 0) tiles[back].TypeDown = Map.Terrain.Water2;
            if ((wet & 32) != 0) tiles[map.MoveUp(tile)].TypeUp = Map.Terrain.Water2;
            map.InitTiles(generator);
            var game = new Game(map);
            try
            {
                var area = new PassingGround(game, tile, default);
                var points = new System.Numerics.Vector2[water == 31 ? 3 : water == 15 ? 6 : 8];
                for (int j = 0; j < points.Length; ++j)
                {
                    var (x,y) = area.PassengerFeet(j);
                    points[j] = new(x,y);
                    for (int dx = -2; dx <= 2; dx++)
                    for (int dy = -2; dy <= 2; dy++)
                        Assert.IsTrue(area.Allows(new(x+dx,y+dy)), $"bank {i}, place {j}: {x},{y}");
                    Assert.IsTrue(points[j].Length() >= 6);
                    for (int k = 0; k < j; ++k)
                        Assert.IsTrue(System.Numerics.Vector2.Distance(points[k], points[j]) >= 7.5f, $"bank {i}, places {j},{k}");
                }
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void DeliveryHullMeetsBothWaterLegsAndKeepsItsOwnFrame()
    {
        for (int d = 0; d < 6; d++)
        {
            var outwards = (Direction)d;
            var landing = SkiffPose.Landing(outwards);
            var water = default(RoadCurve).WalkTangent(outwards, 0, 0);
            Assert.AreEqual(new System.Numerics.Vector2(System.Math.Sign(water.X) * (water.Y == 0 ? 14 : 7),
                System.Math.Sign(water.Y) * 9), landing);
            Assert.AreEqual(landing, SkiffPose.DockOffset(outwards.Reverse(), 0, true, false));
            Assert.AreEqual(landing, SkiffPose.DockOffset(outwards, 1, false, true));
            Assert.AreEqual(System.Numerics.Vector2.Zero, SkiffPose.DockOffset(outwards, 0, false, true));
            Assert.AreEqual(System.Numerics.Vector2.Zero, SkiffPose.DockOffset(outwards.Reverse(), 1, true, false));
            Assert.AreNotEqual(SkiffPose.Index(d, SkiffPose.RestHull), SkiffPose.Index(d, SkiffPose.Moored));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void HighDetailKeepsEveryAngleInSyncWithTheLoad()
    {
        for (int from = 0; from < 12; from++)
        for (int to = 0; to < 12; to++)
        {
            var turn = new WorkerTurn();
            int shown = from;
            for (int step = -1; step <= 6; step++)
            {
                int target = step < 0 ? from : to;
                float angle = target * System.MathF.PI / 6;
                int body = 51, head = 12;
                uint bank = turn.Apply(ref body, ref head, (65530 + step * 16) & 65535,
                    new(System.MathF.Cos(angle), System.MathF.Sin(angle)), true);
                if (step > 0 && shown != target)
                    shown = (shown + ((target - shown + 12) % 12 <= 6 ? 1 : -1) + 12) % 12;
                Assert.AreEqual(51 + 8 * (shown / 2), body);
                Assert.AreEqual(12 + shown / 2, head);
                Assert.AreEqual(shown % 2 == 0 ? 0u : WorkerTurn.HalfStepOffset, bank);
            }
            Assert.AreEqual(to, shown);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void QuarterTurnsHoldIntermediateViewsInBothDirections()
    {
        foreach (bool fine in new[] { true, false })
        foreach (int sign in new[] { -1, 1 })
        foreach (int fps in new[] { 20, 30, 60 })
        foreach (int speed in new[] { 1, 8 })
        {
            var turn = new WorkerTurn();
            int body = 51, head = 12, last = 0, entered = 0;
            turn.Apply(ref body, ref head, 65520, high: fine, renderFrame: new(0, 0));
            int count = fine ? 12 : 6;
            int end = fine ? 3 : 2;
            for (int frame = 1; frame <= fps; frame++)
            {
                body = 51;
                head = 12;
                uint bank = turn.Apply(ref body, ref head, (65520 + frame * 100 * speed / fps) & 65535,
                    new(0, sign), fine, new((uint)frame, frame * 1000 / fps));
                int facing = (body - 51) / 8 * (fine ? 2 : 1) + (bank == 0 ? 0 : 1);
                int current = (sign * facing + count) % count;
                if (current == last) continue;
                Assert.AreEqual(last + 1, current);
                if (last != 0)
                {
                    Assert.IsTrue(frame - entered >= 2, $"Only {frame-entered} frames at {fps} fps");
                    Assert.IsTrue((frame - entered) * 1000 >= (fine ? 60 : 80) * fps);
                }
                entered = frame;
                last = current;
                if (current == end) break;
            }
            Assert.AreEqual(end, last);
            Assert.IsTrue(entered * 1000 <= 300 * fps);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FastForwardHoldsEachHeadingForTwoPresentedFrames()
    {
        foreach (bool fine in new[] { false, true })
        foreach (int group in new[] { 0, 48, 96, 144 })
        {
            var turn = new WorkerTurn();
            int body = group, head = 18;
            turn.Apply(ref body, ref head, 65520, high: fine, renderFrame: new(0, 0));
            int count = fine ? 12 : 6;
            for (uint frame = 1; frame <= count; ++frame)
            {
                // A slow frame at 8x can contain more than a turn's worth of ticks.
                for (int update = 0; update < 40; ++update)
                {
                    int tick = (65520 + ((int)frame - 1) * 80 + 2 * update) & 65535;
                    body = group + 24 + (update & 7);
                    head = 21;
                    uint bank = turn.Apply(ref body, ref head, tick, high: fine,
                        renderFrame: new(frame, (int)frame * 1000 / (fine ? 60 : 30)));
                    int heading = body % 48 / 8 * (fine ? 2 : 1) + (bank == 0 ? 0 : 1);
                    Assert.AreEqual((int)frame / 2, heading);
                    Assert.AreEqual(group, body / 48 * 48);
                    Assert.AreEqual(update & 7, body & 7);
                    Assert.AreEqual(18 + body % 48 / 8, head);
                }
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BriefNonWalkingPoseDoesNotSkipTheHalfTurn()
    {
        var turn = new WorkerTurn();
        int body = 0, head = 0;
        turn.Apply(ref body, ref head, 0, high: true, renderFrame: new(1, 0));
        body = 248;
        turn.Apply(ref body, ref head, 8, high: true, renderFrame: new(2, 16));
        body = 24;
        Assert.AreEqual(WorkerTurn.HalfStepOffset, turn.Apply(ref body, ref head, 12, high: true, renderFrame: new(3, 33)));
        Assert.AreEqual(0, body);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BrieflyHiddenWorkerKeepsFacingAcrossLongTickGap()
    {
        var turn = new WorkerTurn();
        int body = 0, head = 0;
        turn.Apply(ref body, ref head, 0, high: true, renderFrame: new(20, 0));
        body = head = -1;
        turn.Apply(ref body, ref head, 10, high: true, renderFrame: new(21, 16));
        body = 72;
        head = 21;
        turn.Apply(ref body, ref head, 128, high: true, renderFrame: new(21, 16));
        Assert.AreEqual(48, body);
        Assert.AreEqual(18, head);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void HandLoadFollowsTheTurnWithoutJumpingAcrossTheBack()
    {
        int[] views = [0, 6, 1, 7, 2, 8, 3, 9, 4, 10, 5, 11];
        for (int i = 0; i < views.Length; i++)
        {
            int x = FlagPickupPose.HandX(views[i]);
            // The back view supports the load on the right hip.
            if (i <= 6) Assert.AreEqual(-x, FlagPickupPose.HandX(views[6 - i]));
            Assert.IsTrue(System.Math.Abs(x - FlagPickupPose.HandX(views[(i + 1) % 12])) <= 5);
            Assert.AreEqual(i > 6, FlagPickupPose.IsRear(views[i]));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AllSkiffViewsHaveSeparateSeatsAndKeepTheStrokeThroughTurns()
    {
        var turn = new WorkerTurn();
        var indices = new System.Collections.Generic.HashSet<uint>();
        for (int i = 0; i < 12; i++)
        {
            float angle = i * System.MathF.PI / 6;
            int body = 99, head = -1;
            var motion = new System.Numerics.Vector2(System.MathF.Cos(angle), System.MathF.Sin(angle));
            turn.Apply(ref body, ref head, 4 * i, motion, true);
            body = 99;
            uint bank = turn.Apply(ref body, ref head, 4 * i + 3, motion, true);
            int view = body % 48 / 8 + (bank != 0 ? 6 : 0);
            Assert.AreEqual(i / 2 + (i % 2) * 6, view);
            Assert.AreEqual(3, body & 7);
            var pose = SkiffPose.At(view);
            int dx = pose.HoldX - pose.SeatX, dy = pose.HoldY - pose.SeatY;
            Assert.IsTrue(dx * dx + dy * dy >= 100);
            var bow = pose.CargoSeat(true);
            var aft = pose.CargoSeat(false);
            Assert.AreEqual((pose.HoldX * 2, pose.HoldY * 2), (bow.X + aft.X, bow.Y + aft.Y));
            int sx = bow.X - aft.X, sy = bow.Y - aft.Y;
            Assert.IsTrue(sx * sx + sy * sy >= 52, $"Overlapping loads in view {view}");
            Assert.IsTrue(System.Math.Abs(bow.X) <= 14 && System.Math.Abs(bow.Y) <= 10);
            for (int frame = SkiffPose.Moored; frame < SkiffPose.Strokes; ++frame)
                Assert.IsTrue(indices.Add(SkiffPose.Index(view, frame)));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void EveryRestGestureTurnsWithShieldOnDeparture()
    {
        for (int gesture = 0; gesture < 10; gesture++)
        foreach (bool left in new[] { false, true })
        {
            var rest = new CarrierRest(gesture, 4, left, 0);
            var turn = new WorkerTurn();
            int body = rest.Facing * 8, head = rest.Facing;
            turn.Apply(ref body, ref head, 0, high: true);
            for (int step = 0; step <= 6; ++step)
            {
                int destination = (rest.Facing + 3) % 6;
                body = 48 + destination * 8;
                head = 288 + destination;
                uint bank = turn.Apply(ref body, ref head, 1 + step * 3, high: true);
                Assert.AreEqual((rest.Facing + step / 2) % 6, head - 288);
                Assert.AreEqual((body - 48) / 8, head - 288);
                Assert.AreEqual(step % 2 == 1 ? WorkerTurn.HalfStepOffset : 0u, bank);
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void WalkingDownAnOutsideCurveFacesTheActualPath()
    {
        var road = new RoadCurve(20, 0, -2, 0);
        var tangent = road.WalkTangent(Direction.Down, .5f, 0);
        Assert.IsTrue(tangent.X > 0 && tangent.Y > 0);
        Assert.AreEqual(3, WorkerTurn.Heading(tangent, true));
        Assert.AreEqual(9, WorkerTurn.Heading(-tangent, true));
    }

    [TestMethod]
    public void EveryTurnTakesShortestPathWithCargoAndPreservesFootPhase()
    {
        for (int from = 0; from < 6; from++)
        for (int to = 0; to < 6; to++)
        {
            var turn = new WorkerTurn();
            int body = 48 + from * 8 + 3, head = 12 + from;
            turn.Apply(ref body, ref head, 65528);
            int clockwise = (to - from + 6) % 6;
            int distance = System.Math.Min(clockwise, 6 - clockwise);
            for (int step = 0; step <= 3; step++)
            {
                // Cross the 16-bit tick rollover during the turn.
                int tick = (65530 + 6 * step) & 0xffff;
                body = 48 + to * 8 + step;
                head = 12 + to;
                turn.Apply(ref body, ref head, tick);
                int travel = System.Math.Min(step, distance);
                int shown = (from + (clockwise > 3 ? -travel : travel) + 6) % 6;
                Assert.AreEqual(48 + shown * 8 + step, body);
                Assert.AreEqual(12 + shown, head);
            }
        }
    }

    [TestMethod]
    public void WorkPoseResetsFacingAndFastForwardPreservesIntermediateViews()
    {
        var turn = new WorkerTurn();
        int body = 0, head = 0;
        turn.Apply(ref body, ref head, 0);
        body = 24;
        head = 3;
        turn.Apply(ref body, ref head, 1);
        body = 24;
        head = 3;
        turn.Apply(ref body, ref head, 22);
        Assert.AreEqual(8, body);
        Assert.AreEqual(1, head);

        body = 248;
        head = -1;
        turn.Apply(ref body, ref head, 23);
        Assert.AreEqual(248, body);
        Assert.AreEqual(-1, head);
        body = 96;
        turn.Apply(ref body, ref head, 24);
        Assert.AreEqual(96, body);
        Assert.AreEqual(-1, head);
    }
}
