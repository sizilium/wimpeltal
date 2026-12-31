using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

public partial class WarehouseRoutingTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TreeBypassFollowsTheSameArcInBothDirections()
    {
        var tree = map.Position(0, 0);
        map.SetObject(tree, Map.Object.Tree0, -1);
        foreach (var direction in DirectionCycleCW.CreateDefault())
        foreach (bool forest in new[] { false, true })
        {
            var next = map.Move(tree, direction);
            map.SetObject(next, forest ? Map.Object.Pine7 : Map.Object.None, -1);
            for (int rise = -4; rise <= 4; ++rise)
            {
                var delta = default(RoadCurve).WalkTangent(direction, 0, rise);
                var outbound = new TreeBypass(TreeBypass.Anchor(game, next), TreeBypass.Anchor(game, tree));
                var inbound = new TreeBypass(outbound.Departure, outbound.Arrival);
                for (int frame = 0; frame <= 128; frame++)
                {
                    float t = frame / 128f;
                    var a = outbound.At(1 - t, delta);
                    var b = inbound.At(t, -delta);
                    var feet = t * delta + a.Offset;
                    Assert.IsTrue(feet.Length() >= PassingGround.TrunkRadius, $"{direction} {rise} {t} {feet}");
                    if (forest) Assert.IsTrue(Vector2.Distance(feet, delta) >= PassingGround.TrunkRadius);
                    Assert.IsTrue(Vector2.Distance(a.Offset, b.Offset) < .001f);
                    Assert.IsTrue((a.Tangent + b.Tangent).Length() < .001f);
                    if (frame is > 0 and < 128)
                    {
                        var slope = (outbound.At(1 - t - .001f, delta).Offset
                            - outbound.At(1 - t + .001f, delta).Offset) / .002f;
                        Assert.IsTrue(Vector2.Distance(slope, a.Tangent) < .01f);
                    }
                }
            }
            map.SetObject(next, Map.Object.None, -1);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TreeBypassKeepsTheSameFeetWhenTurningOrWaiting()
    {
        int index = 0;
        foreach (var state in new[] { Serf.State.FreeWalking, Serf.State.KnightFreeWalking, Serf.State.StoneCutterFreeWalking })
        {
            var tree = map.Position((uint)(index * 4), 0);
            var next = map.MoveUp(tree);
            map.SetObject(tree, Map.Object.Palm3, -1);
            map.SetObject(next, Map.Object.Pine7, -1);
            var arriving = AddCarrier(++index, tree, state, ("state.dist1", 0), ("state.dist2", -1),
                ("state.neg_dist", -1), ("state.neg_dist2", 1), ("state.flags", 0));
            var leaving = AddCarrier(++index, next, state, ("state.dist1", 0), ("state.dist2", 0),
                ("state.neg_dist", -1), ("state.neg_dist2", 1), ("state.flags", 8));
            var wait = TreeBypass.For(game, arriving, Direction.None).Arrival;
            Assert.IsTrue(wait.Length() >= PassingGround.TrunkRadius);
            var d1 = default(RoadCurve).WalkTangent(Direction.Right, 0, 0);
            var d2 = default(RoadCurve).WalkTangent(Direction.Up, 0, 0);
            var end = TreeBypass.For(game, arriving, Direction.Right).At(0, d1);
            var start = TreeBypass.For(game, leaving, Direction.Up).At(1, d2);
            Assert.AreEqual(wait, end.Offset);
            Assert.AreEqual(wait, start.Offset);
            Assert.AreEqual(d1 + end.Tangent, d2 + start.Tangent);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TreeBypassOnlyExemptsTheLumberjacksOwnTarget()
    {
        var tree = map.Position(0, 0);
        var target = map.MoveRight(tree);
        map.SetObject(tree, Map.Object.Tree0, -1);
        map.SetObject(target, Map.Object.Pine7, -1);
        var worker = AddCarrier(1, map.MoveLeft(tree), Serf.State.FreeWalking,
            ("type", (int)Serf.Type.Lumberjack), ("animation", 82), ("state.dist1", 2), ("state.dist2", 0),
            ("state.neg_dist", -2), ("state.neg_dist2", 0), ("state.flags", 0));
        game.SetSpeed(5);
        game.Update();
        Assert.AreEqual(tree, worker.Position);
        var first = TreeBypass.For(game, worker, Direction.Right);
        Assert.IsTrue(first.Arrival.Length() >= PassingGround.TrunkRadius);
        for (int i = 0; i < 100 && worker.Position == tree; ++i) game.Update();
        Assert.AreEqual(target, worker.Position);
        var final = TreeBypass.For(game, worker, Direction.Right);
        Assert.AreEqual(first.Arrival, final.Departure);
        Assert.AreEqual(Vector2.Zero, final.Arrival);
        for (int i = 0; i < 100 && worker.SerfState == Serf.State.FreeWalking; ++i) game.Update();
        Assert.AreEqual(Serf.State.Logging, worker.SerfState);
        foreach (var obj in new[] { Map.Object.NewPine, Map.Object.NewTree, Map.Object.FelledTree4, Map.Object.Stub })
        {
            map.SetObject(tree, obj, -1);
            Assert.AreEqual(Vector2.Zero, TreeBypass.Anchor(game, tree));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TreeBypassAlsoCoversTheShortenedQuarryStep()
    {
        var tree = map.Position(0, 0);
        map.SetObject(tree, Map.Object.Tree0, -1);
        var anchor = TreeBypass.Anchor(game, tree);
        foreach (var direction in DirectionCycleCW.CreateDefault())
        for (int rise = -4; rise <= 4; ++rise)
        {
            var delta = default(RoadCurve).WalkTangent(direction, 0, rise) + WorkApproach.RockFoot(direction.Reverse());
            for (int i = 0; i <= 128; ++i)
            {
                float t = i / 128f;
                var approach = TreeBypass.Quarry(anchor, false, 1 - t, delta);
                var departure = TreeBypass.Quarry(anchor, true, t, -delta);
                Assert.AreEqual(approach.Offset, departure.Offset);
                Assert.AreEqual(approach.Tangent, -departure.Tangent);
                Assert.IsTrue((delta * t + approach.Offset).Length() >= PassingGround.TrunkRadius);
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TreeBypassStaysOnTheDrySideOfTheShore()
    {
        var tree = map.Position(0, 0);
        foreach (var water in DirectionCycleCW.CreateDefault())
        {
            var generator = new FlatGrassMapGenerator(map);
            var tiles = generator.GetLandscape();
            switch (water)
            {
                case Direction.Right: tiles[tree].TypeDown = Map.Terrain.Water2; break;
                case Direction.DownRight: tiles[tree].TypeUp = Map.Terrain.Water2; break;
                case Direction.Down: tiles[map.MoveLeft(tree)].TypeDown = Map.Terrain.Water2; break;
                case Direction.Left: tiles[map.MoveUpLeft(tree)].TypeUp = Map.Terrain.Water2; break;
                case Direction.UpLeft: tiles[map.MoveUpLeft(tree)].TypeDown = Map.Terrain.Water2; break;
                case Direction.Up: tiles[map.MoveUp(tree)].TypeUp = Map.Terrain.Water2; break;
            }
            map.InitTiles(generator);
            map.SetObject(tree, Map.Object.Tree0, -1);
            var ground = new PassingGround(game, tree, default);
            var arc = new TreeBypass(default, TreeBypass.Anchor(game, tree));
            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                var delta = default(RoadCurve).WalkTangent(direction, 0, 0);
                for (int i = 0; i <= 64; ++i)
                {
                    float t = i / 64f;
                    var feet = delta * t + arc.At(1 - t, delta).Offset;
                    Assert.IsTrue(ground.Allows(feet), $"{water} {direction} {t} {feet}");
                }
            }
        }
    }
}
