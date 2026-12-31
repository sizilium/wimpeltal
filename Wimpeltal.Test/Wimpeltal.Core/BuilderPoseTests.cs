using System;
using System.Collections.Generic;
using System.Linq;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class BuilderPoseTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ForestHutsHaveSeparatePaintedFramesAndKeepTheLegacyFrame()
    {
        var lumber = RenderBuilding.FrameIndex(Building.Type.Lumberjack, true);
        var forest = RenderBuilding.FrameIndex(Building.Type.Forester, true);
        Assert.AreNotEqual(lumber, forest);
        foreach (var type in new[] { Building.Type.Lumberjack, Building.Type.Forester })
        {
            Assert.AreEqual(0xbau, RenderBuilding.FrameIndex(type, false));
            Assert.AreNotEqual(0xbau, RenderBuilding.FrameIndex(type, true));
        }
        Assert.AreEqual(0xbau, RenderBuilding.FrameIndex(Building.Type.Hut, true));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FirstHammerStrokeAlreadyHasATieAndWaitingDoesNotRemoveIt()
    {
        foreach (var type in new[] { Building.Type.Hut, Building.Type.Tower, Building.Type.Sawmill, Building.Type.TrainingArena })
        {
            Assert.AreEqual(0, RenderBuilding.ScaffoldFootingRows(type, 0, false));
            Assert.AreEqual(0, RenderBuilding.ScaffoldFootingRows(type, 1, false));
            int rows = RenderBuilding.ScaffoldFootingRows(type, 1, true);
            Assert.IsTrue(rows >= (type == Building.Type.TrainingArena ? 37 : 11));
            Assert.AreEqual(rows, RenderBuilding.ScaffoldFootingRows(type, 2, false));
        }
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void CarriersCycleThroughTenGesturesAndWalkInBothDirections()
    {
        foreach (uint index in new uint[] { 1, 2, 130 })
        {
            var gestures = new HashSet<(int, int)>();
            var directions = new HashSet<bool>();
            for (uint tick = 65500; tick < 65500 + 12 * CarrierRest.SlotTicks; tick++)
            {
                var rest = CarrierRest.At(tick, index);
                if (rest.Gesture == -1)
                    directions.Add(rest.Left);
                else
                {
                    Assert.IsTrue(rest.Gesture is >= 0 and < 10 && rest.Phase is >= 0 and < 8);
                    gestures.Add((rest.Gesture, rest.Phase));
                }
            }
            Assert.AreEqual(80, gestures.Count);
            Assert.AreEqual(2, directions.Count);
        }
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void BuilderVariesStationsAndCompletesEveryHammerArcAtTheSameSpot()
    {
        var routes = new HashSet<int>();
        var heights = new HashSet<int>();
        foreach (int duration in new[] { 512, 640, 768, 1024 })
        foreach (int reach in new[] { 4, 6, 10, 14, 17, 18 })
        for (uint draw = 0; draw < 30; ++draw)
        {
            uint seed = unchecked(draw * 2654435761u);
            var stations = new HashSet<float>();
            var before = default(BuilderPose);
            int impacts = 0, swings = 0;
            for (int remaining = duration - 1; remaining >= 0; --remaining)
            {
                var pose = BuilderPose.At(duration, remaining, seed, reach);
                Assert.IsTrue(Math.Abs(pose.X - before.X) < .6f && Math.Abs(pose.Y - before.Y) < .5f);
                Assert.IsTrue(Math.Abs(pose.X) <= reach);
                if (pose.WalkFrame < 0)
                {
                    if (pose.X != 0) Assert.AreEqual(pose.X > 0, pose.FaceLeft);
                    stations.Add(pose.X);
                    heights.Add(pose.Cycle);
                    Assert.IsTrue(pose.Phase is >= 0 and <= 7 && pose.FrameTicks >= 2);
                    if (before.WalkFrame >= 0 || pose.SwingEnd != before.SwingEnd)
                    {
                        Assert.AreEqual(0, pose.Phase);
                        swings++;
                    }
                    else
                    {
                        Assert.AreEqual(before.X, pose.X);
                        Assert.AreEqual(before.Y, pose.Y);
                        Assert.AreEqual(before.Cycle, pose.Cycle);
                    }
                    int contact = pose.SwingEnd + (8 - OutdoorWorkPose.StrokeContact(pose.Cycle)) * pose.FrameTicks;
                    if (remaining == contact - 1)
                    {
                        Assert.AreEqual(OutdoorWorkPose.StrokeContact(pose.Cycle), pose.Phase);
                        impacts++;
                    }
                }
                else
                {
                    Assert.IsTrue(pose.WalkFrame is >= 0 and < 8 or >= 24 and < 32);
                    if (pose.X != before.X) Assert.AreEqual(pose.X < before.X, pose.WalkFrame >= 24);
                }
                before = pose;
            }
            routes.Add(stations.Count);
            Assert.AreEqual(swings, impacts);
            Assert.IsTrue(impacts >= 5);
            Assert.AreEqual(7, before.Phase);
            Assert.AreEqual(0f, before.X);
            Assert.AreEqual(0f, before.Y);
        }
        Assert.IsTrue(heights.SetEquals([0, 1, 2]));
        Assert.IsTrue(routes.SetEquals([3, 4, 5]));
    }
}

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Lumberjack)]
    [DataRow((int)Building.Type.Sawmill)]
    [DataRow((int)Building.Type.Tower)]
    public void BuilderResumesTheSameSwingAfterLoad(int kind)
    {
        var scene = new Scenario();
        try
        {
            var site = scene.Game.PlaceBuilding(scene.Map.Position(28, 24), (Building.Type)kind, scene.Defender);
            Assert.IsNotNull(site);
            scene.LinkToCastle(site);
            var stock = scene.Castle.Inventory;
            stock.SetCountOf(Resource.Type.Stone, 24);
            stock.SetCountOf(Resource.Type.Plank, 24);
            stock.SetCountOf(Resource.Type.Hammer, 3);
            Serf Builder() => scene.Game.Serfs.FirstOrDefault(s => s.Position == site.Position &&
                s.SerfState == Serf.State.Building && s.Animation is >= 102 and <= 109 && s.Counter >= 0);
            scene.Advance(600, () => Builder() is { } worker && BuilderPose.For(worker, out _).Phase == 3);
            var mason = Builder();
            Assert.IsNotNull(mason);
            var pose = BuilderPose.For(mason, out _);
            Assert.AreEqual(3, pose.Phase);
            scene.Game.SetSpeed(1);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_BUILDER") is { } path)
                Assert.IsTrue(GameStore.Instance.Save($"{path}-{site.BuildingType}.save", scene.Game));
            var copy = ReloadGame(scene.Game);
            try { Assert.AreEqual(pose, BuilderPose.For(copy.GetSerf(mason.Index), out _)); }
            finally { copy.Close(); }
        }
        finally { scene.Game.Close(); }
    }
}
