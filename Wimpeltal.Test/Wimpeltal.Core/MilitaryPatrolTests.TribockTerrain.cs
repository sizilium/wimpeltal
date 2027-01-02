using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockDrivesOutAsSoonAsTheTreeIsFelled()
    {
        var s = new Scenario();
        try
        {
            var cart = EngineInField(s, 0, 31, 0);
            var map = s.Map;
            var exit = map.MoveRight(cart.Position);
            var goal = map.MoveRight(exit);
            foreach (var d in DirectionCycleCW.CreateDefault())
                if (d != Direction.Right) map.SetObject(map.Move(cart.Position, d), Map.Object.Stone0, -1);
            foreach (var tree in new[] { Map.Object.Tree0, Map.Object.Pine0, Map.Object.FelledTree3, Map.Object.FelledPine3 })
            {
                map.SetObject(exit, tree, -1);
                Assert.IsNull(cart.Path(goal), tree.ToString());
            }
            foreach (var stump in new[] { Map.Object.Stub, Map.Object.FelledTree4, Map.Object.FelledPine4 })
            {
                map.SetObject(exit, stump, -1);
                s.Game.RulesV63 = false;
                Assert.IsNull(cart.Path(goal));
                s.Game.RulesV63 = true;
                Assert.IsTrue(cart.CanStand(exit));
                CollectionAssert.AreEqual(new[] { exit, goal }, cart.Path(goal));
            }
            Assert.IsTrue(cart.StartRoute(goal));
            map.SetObject(exit, Map.Object.Stub, -1);
            cart.Update(cart.TravelTicks, false);
            Assert.AreEqual(exit, cart.Position);
            cart.Update(cart.TravelTicks, false);
            Assert.AreEqual(goal, cart.Position);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockTerrainAvoidsEvenSmallRocksAndReroutesAtNewOnes()
    {
        var s = new Scenario();
        try
        {
            var t = EngineInField(s, 0, 31, 0);
            var rock = s.Map.MoveRight(t.Position);
            var goal = s.Map.MoveRight(rock);
            foreach (var obj in new[] { Map.Object.Stone, Map.Object.Sandstone3, Map.Object.Stone0,
                Map.Object.Stone7, Map.Object.Sandstone0, Map.Object.Sandstone1, Map.Object.WaterStone0 })
            {
                s.Map.SetObject(rock, obj, -1);
                Assert.IsFalse(t.CanStand(rock), obj.ToString());
                Assert.IsFalse(t.Path(goal).Contains(rock), obj.ToString());
            }
            s.Map.SetObject(rock, Map.Object.None, -1);
            Assert.IsTrue(t.StartRoute(goal));
            Assert.AreEqual(rock, t.To);
            s.Map.SetObject(rock, Map.Object.Stone, -1);
            t.Update(t.TravelTicks, false);
            Assert.AreNotEqual(rock, t.Position);
            Assert.AreNotEqual(rock, t.To);
            s.Advance(65, () => t.Phase == SiegePhase.Idle);
            Assert.AreEqual(goal, t.Position);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockTerrainChoosesTheFasterDetourAndKeepsShoreSpeed()
    {
        var s = new Scenario((map, tiles) =>
        {
            tiles[map.Position(33,25)].TypeDown = Map.Terrain.Desert0;
            tiles[map.Position(31,25)].TypeDown = Map.Terrain.Grass0;
            tiles[map.Position(31,24)].TypeUp = Map.Terrain.Grass0;
        });
        try
        {
            var map = s.Map;
            var t = EngineInField(s, 0, 31, 0);
            var sand = map.Position(33,25);
            Assert.AreEqual(768, t.StepTicks(t.Position, map.MoveRight(t.Position), Direction.Right));
            Assert.AreEqual(3840, t.StepTicks(sand, map.MoveRight(sand), Direction.Right));
            Assert.AreEqual(3840, t.StepTicks(map.MoveRight(sand), sand, Direction.Left));
            var goal = map.Position(36,25);
            var path = t.Path(goal);
            Assert.AreEqual(6, path.Count);
            Assert.IsTrue(t.StartRoute(goal));
            CollectionAssert.AreEqual(path, t.Route);
            foreach (var tile in path)
            {
                Assert.AreEqual(tile, t.To);
                // A fifth faster than the 768 of the route.
                Assert.AreEqual(640, t.TravelTicks);
                t.Update(t.TravelTicks, false);
            }
            Assert.AreEqual(goal, t.Position);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockTerrainSteepDesertStepKeepsItsTimeAcrossSave()
    {
        var s = new Scenario((map, tiles) =>
        {
            for (uint x = 34; x <= 40; ++x)
                for (uint y = 22; y <= 28; ++y)
                {
                    var tile = tiles[map.Position(x,y)];
                    tile.TypeDown = Map.Terrain.Desert2;
                    tile.TypeUp = Map.Terrain.Desert1;
                }
            tiles[map.Position(38,25)].Height += 3;
        });
        try
        {
            var t = EngineInField(s, 0, 37, 0);
            foreach (var d in DirectionCycleCW.CreateDefault())
            {
                uint next = s.Map.Move(t.Position, d);
                Assert.AreEqual(d == Direction.Right ? 5880 : 3840, t.StepTicks(t.Position, next, d));
            }
            uint goal = s.Map.MoveRight(t.Position);
            Assert.IsTrue(t.StartRoute(goal));
            Assert.AreEqual(4900, t.TravelTicks);
            t.Update(4131, false);
            var game = ReloadGame(s.Game);
            try
            {
                var copy = game.Tribocks.Single();
                Assert.AreEqual((4900, 4131), (copy.TravelTicks, copy.Elapsed));
                Assert.AreEqual(t.DrivePose(), copy.DrivePose());
                copy.Update(768, false);
                Assert.AreEqual(SiegePhase.Moving, copy.Phase);
                copy.Update(1, false);
                Assert.AreEqual(goal, copy.Position);
                Assert.AreEqual(SiegePhase.Idle, copy.Phase);
            }
            finally { game.Close(); }
        }
        finally { s.Game.Close(); }
    }
}
