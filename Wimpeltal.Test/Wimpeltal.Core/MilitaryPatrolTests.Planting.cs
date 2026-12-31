using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ForesterDigsOnceAndSetsTheActualTreeDownAtTheSameSpot()
    {
        var scene = new Scenario();
        try
        {
            var home = scene.PlaceReady(33, 24, Building.Type.Forester);
            scene.LinkToCastle(home);
            scene.Advance(600, () => home.AssignedWorker?.SerfState == Serf.State.Planting);
            var worker = home.AssignedWorker;
            Assert.IsNotNull(worker);
            Assert.AreEqual(Serf.State.Planting, worker.SerfState);
            Assert.AreEqual(121, worker.Animation);
            var tile = worker.Position;
            var map = scene.Map;
            if (Environment.GetEnvironmentVariable("WIMPELTAL_PLANTING") is { } path)
            {
                int dy = map.DistanceY(scene.Castle.Position, tile);
                int dx = map.DistanceX(scene.Castle.Position, tile) - (dy >> 1);
                Assert.IsTrue(GameStore.Instance.Save(path, scene.Game));
                File.WriteAllText(Path.ChangeExtension(path, "txt"), $"{dx + 32} {dy + 32}");
            }
            int previous = -1;
            float last = 4;
            int strikes = 0;
            for (int i = 0; i < 50 && worker.SerfState == Serf.State.Planting; i++)
            {
                var frame = PlantingPose.Frame(worker.Animation, worker.Counter);
                Assert.AreEqual(tile, worker.Position);
                Assert.IsTrue(frame >= previous && frame <= previous + 1);
                if (frame == PlantingPose.Strike && previous != frame) ++strikes;
                previous = frame;
                if (frame < 16) Assert.AreEqual(Map.Object.None, map.GetObject(tile));
                else
                {
                    Assert.IsTrue(map.GetObject(tile) is Map.Object.NewPine or Map.Object.NewTree);
                    var lift = PlantingPose.Lift(worker.Counter);
                    Assert.IsTrue(lift >= 0 && lift <= last);
                    last = lift;
                }
                scene.Game.Update();
            }
            Assert.AreEqual(23, previous);
            Assert.AreEqual(1, strikes);
            Assert.AreEqual(0f, last);
            Assert.AreNotEqual(Serf.State.Planting, worker.SerfState);
            var feet = new System.Numerics.Vector2(PlantingPose.FootX(122, 0), 0);
            Assert.AreEqual(feet, TreeBypass.For(scene.Game, worker, Direction.None).Arrival);
        }
        finally { scene.Game.Close(); }
    }
}
