using System;
using System.Numerics;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class FlagPickupPoseTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OpenHandoverStopsBeforeLoweringAndTurnsBeforeWalkingBack()
    {
        var last = OpenDeliveryPose.At(1, false);
        Assert.AreEqual(1f, last.Walk, .0001f);
        int resting = 0;
        for (int i = 99; i >= 0; i--)
        {
            var pose = OpenDeliveryPose.At(i / 100f, false);
            Assert.IsTrue(pose.Walk <= last.Walk && pose.Lift <= last.Lift && pose.Opacity <= last.Opacity);
            if (pose.Lift < 1) Assert.AreEqual(0f, pose.Walk);
            if (pose.Opacity < 1) Assert.AreEqual(0f, pose.Lift);
            if (pose.Lift == 0 && pose.Opacity == 1) resting++;
            last = pose;
        }
        Assert.IsTrue(resting >= 6);
        Assert.AreEqual(0f, last.Opacity);
        Assert.AreEqual(0f, OpenDeliveryPose.At(.32f, true).Walk);
        Assert.AreEqual(1f, OpenDeliveryPose.At(1, true).Walk, .0001f);
    }

    [TestMethod]
    public void ShoulderGoodsStayAtTheSameAnchorUntilTheHandTakesOver()
    {
        var indices = new System.Collections.Generic.HashSet<uint>();
        foreach (var good in new[] { Resource.Type.Lumber, Resource.Type.Plank, Resource.Type.Steel })
        for (int d = 0; d < 6; d++)
        {
            Assert.IsTrue(FlagPickupPose.OnShoulder(good));
            int contact = Serf.PickupContactCounter;
            Assert.AreEqual(-1, FlagPickupPose.LiftPhase(contact + 1));
            int previous = -1;
            for (int tick = 0; tick < Serf.PickupLiftTicks; ++tick)
            {
                int phase = FlagPickupPose.LiftPhase(contact - tick);
                if (phase == previous) continue;
                Assert.AreEqual(++previous, phase);
                Assert.IsTrue(indices.Add(FlagPickupPose.LiftIndex((int)good, d, phase)));
            }
            Assert.AreEqual(FlagPickupPose.LiftSteps - 1, previous);
            Assert.AreEqual(FlagPickupPose.LiftSteps, FlagPickupPose.LiftPhase(contact - Serf.PickupLiftTicks));
        }
    }

    [TestMethod]
    public void WalkToEachRealSlotAroundTheWaitingSerfAndRetraceSteps()
    {
        foreach (var shape in new[] { default, new RoadCurve(2, 0, 1, 0) { StartInset = new(-1, 2) }, new RoadCurve(0, 14, 2, 0) })
        for (int d = 0; d < 6; ++d)
        for (int rise = -4; rise <= 4; ++rise)
        for (int slot = 0; slot < 8; ++slot)
        {
            var direction = (Direction)d;
            // A flag beside a wide facade stands on the outside of the bow.
            var curve = shape with { End = shape.End * Math.Sign(FlagPickupPose.FlagCentre(direction, rise).X) };
            var flag = FlagPickupPose.FlagCentre(direction, rise) + curve.Offset(1);
            var good = flag + RenderFlag.ResourceOffset(slot);
            var previous = curve.Offset(0);
            for (int tick = 0; tick <= Serf.FlagPickupDuration; ++tick)
            {
                int remaining = Serf.FlagPickupDuration - tick;
                var pose = FlagPickupPose.At(direction, rise, slot, remaining, curve);
                Assert.IsTrue(Vector2.Distance(pose.Feet, flag) >= 8.99f);
                Assert.IsTrue(Vector2.Distance(previous, pose.Feet) < .4f);
                Assert.AreEqual(WorkerTurn.Heading(pose.Facing, false), pose.Frame / 8);
                if (remaining >= Serf.PickupWalkTicks && remaining <= Serf.PickupContactCounter)
                {
                    var reach = good - pose.Feet;
                    Assert.IsTrue(Math.Abs(reach.X) <= 5.01f && reach.X * pose.Facing.X > 0);
                    Assert.AreEqual(-2.5f, reach.Y, .01f);
                    var offset = RenderFlag.ResourceOffset(slot);
                    var oldReach = new Vector2(Math.Max(4, 9 - Math.Abs(offset.X)), 4);
                    Assert.IsTrue(reach.Length() < oldReach.Length() - .75f);
                    if (remaining == Serf.PickupContactCounter)
                    {
                        foreach (bool log in new[] { true, false })
                        {
                            const float scale = IWorkerPart.Scale;
                            var grip = new Vector2(Math.Sign(pose.Facing.X) * (log ? 3.2f : 6), -4) * scale;
                            var centre = good + new Vector2(0, 5 - (log ? 8 : 6) * scale);
                            var held = pose.Feet + grip + pose.TransferOffset(slot, log, 0);
                            Assert.IsTrue(Vector2.Distance(centre, held) < .001f);
                            Assert.AreEqual(Vector2.Zero, pose.TransferOffset(slot, log, FlagPickupPose.LiftSteps));
                        }
                    }
                }
                if (tick <= Serf.PickupWalkTicks)
                    Assert.AreEqual(pose.Feet, FlagPickupPose.At(direction, rise, slot, tick, curve).Feet);
                previous = pose.Feet;
            }
            Assert.IsTrue(Vector2.Distance(previous, curve.Offset(0)) < .01f);
        }
    }
}
