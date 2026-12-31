using System;
using System.Collections.Generic;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class OutdoorWorkPoseTests
{
    [TestMethod]
    public void SixLimbsComeOffAtAxeContactAndDoNotReturnBetweenCuts()
    {
        int[] contacts = [4, 5, 3];
        int[] positions = [4, 8, 12, 16, 20, 26];
        for (uint worker = 1; worker <= 3; worker++)
        {
            int previous = 0;
            for (int t = 767; t >= 0; t--)
            {
                var pose = OutdoorWorkPose.At(Serf.State.Logging, 118, 768, t).Value;
                int count = pose.CompletedCuts(worker);
                if (count == previous) continue;
                Assert.AreEqual(previous + 1, count);
                Assert.AreEqual(-1, pose.WalkBody);
                Assert.AreEqual(contacts[((int)worker + previous) % 3], pose.Phase);
                Assert.AreEqual(positions[previous], pose.X + 6);
                previous = count;
            }
            Assert.AreEqual(6, previous);
        }
    }

    [TestMethod]
    public void AxeReachesTheCrownAndReturnsAlongTheShorteningLog()
    {
        var cuts = new List<int>();
        var previous = new OutdoorWorkPose(0, 0);
        foreach (var (animation, duration, tip) in new[] { (116, 1024, 0), (117, 32, 0),
                     (118, 768, 27), (119, 768, 19), (120, 256, 11) })
        {
            for (int t = duration - 1; t >= 0; --t)
            {
                var pose = OutdoorWorkPose.At(Serf.State.Logging, animation, duration, t).Value;
                CheckStep(previous, pose, t);
                Assert.AreEqual(0, pose.Y);
                if (pose.WalkBody < 0)
                {
                    Assert.IsTrue(pose.X + 6 <= tip);
                    if (pose.Phase == 4 && previous.Phase != 4) cuts.Add(pose.X + 6);
                }
                else Assert.IsTrue(pose.WalkBody is >= 0xb00 and < 0xb30);
                previous = pose;
            }
        }
        CollectionAssert.AreEqual(new[] { 0,0,0,0,0,0,0,0, 4,8,12,16,20,26, 19,16,13,10, 8,6 }, cuts);
        Assert.AreEqual(0, previous.X);
        Assert.IsNull(OutdoorWorkPose.At(Serf.State.FreeWalking, 120, 256, 0));
    }

    [TestMethod]
    [DataRow(135, 1472)]
    [DataRow(136, 1984)]
    public void FarmerCoversAllThreeRowsAndLeavesAtTheTileCentre(int animation, int duration)
    {
        var previous = new OutdoorWorkPose(0, 0);
        var stops = new HashSet<(int X, int Y)>();
        for (int t = duration - 1; t >= 0; --t)
        {
            var pose = OutdoorWorkPose.At(Serf.State.Farming, animation, duration, t).Value;
            CheckStep(previous, pose, t);
            if (pose.Phase == 4) stops.Add((pose.X, pose.Y));
            previous = pose;
        }
        foreach (int x in new[] { -13, -8, -3, 2 })
        foreach (int y in new[] { -2, 0, 2 })
            Assert.IsTrue(stops.Contains((x, y)));
        Assert.AreEqual((0, 0), (previous.X, previous.Y));
        Assert.IsNull(OutdoorWorkPose.At(Serf.State.FreeWalking, animation, duration, 0));
    }

    [TestMethod]
    public void WateringFollowsSowingWithThreeCompletePours()
    {
        var previous = new OutdoorWorkPose(0, 0);
        var stops = new HashSet<(int X, int Y)>();
        var frames = new int[24];
        int contacts = 0;
        for (int t = 1471; t >= 0; t--)
        {
            var pose = OutdoorWorkPose.At(Serf.State.Farming, 135, 1472, t, water: true).Value;
            CheckStep(previous, pose, t);
            if (t >= Serf.WateringTicks && pose.Phase == 4) stops.Add((pose.X, pose.Y));
            if (pose.WaterFrame >= 0)
            {
                Assert.IsTrue(t < Serf.WateringTicks);
                frames[pose.WaterFrame]++;
                if (pose.Phase == 2 && previous.Phase != 2) contacts++;
            }
            previous = pose;
        }
        Assert.AreEqual(12, stops.Count);
        Assert.AreEqual(3, contacts);
        for (int i = 1; i < 24; i++) Assert.AreEqual(i < 16 ? 15 : 12, frames[i]);
        Assert.AreEqual((0, 0), (previous.X, previous.Y));
    }

    static void CheckStep(OutdoorWorkPose previous, OutdoorWorkPose pose, int remaining)
    {
        Assert.IsTrue(Math.Abs(previous.X - pose.X) <= 1 && Math.Abs(previous.Y - pose.Y) <= 1);
        if (pose.FrameTicks == 0) return;
        Assert.IsTrue(pose.Phase is >= 0 and <= 7);
        Assert.AreEqual(pose.Phase, 7 - (remaining - pose.SwingEnd) / pose.FrameTicks);
        if (pose.Phase > 0) Assert.AreEqual((previous.X, previous.Y), (pose.X, pose.Y));
    }
}
