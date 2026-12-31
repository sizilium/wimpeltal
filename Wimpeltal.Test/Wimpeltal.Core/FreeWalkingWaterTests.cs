using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class WarehouseRoutingTests
{
    // Two land vertices can share a submerged edge. Either of the outer
    // shores remains reachable in two steps, including across the map seam.
    void Inlet(uint start, Direction crossing, bool bothSides = true)
    {
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        void Wet(Direction sector)
        {
            switch (sector)
            {
                case Direction.Right: tiles[start].TypeDown = Map.Terrain.Water2; break;
                case Direction.DownRight: tiles[start].TypeUp = Map.Terrain.Water2; break;
                case Direction.Down: tiles[map.MoveLeft(start)].TypeDown = Map.Terrain.Water2; break;
                case Direction.Left: tiles[map.MoveUpLeft(start)].TypeUp = Map.Terrain.Water2; break;
                case Direction.UpLeft: tiles[map.MoveUpLeft(start)].TypeDown = Map.Terrain.Water2; break;
                case Direction.Up: tiles[map.MoveUp(start)].TypeUp = Map.Terrain.Water2; break;
            }
        }
        Wet(crossing);
        if (bothSides) Wet(crossing.Turn(5));
        map.InitTiles(generator);
        Assert.IsFalse(map.IsInWater(start));
        Assert.IsFalse(map.IsInWater(map.Move(start, crossing)));
        Assert.AreEqual(bothSides, map.RoadSegmentInWater(start, crossing));
    }

    Serf Walker(int id, uint from, uint to, int flags = 0, bool knight = false, int wait = 0) =>
        AddCarrier(id, from, knight ? Serf.State.KnightFreeWalking : Serf.State.FreeWalking,
            ("type", (int)(knight ? Serf.Type.Knight0 : Serf.Type.Lumberjack)),
            ("animation", 82), ("counter", wait), ("state.dist1", map.DistanceX(from, to)),
            ("state.dist2", map.DistanceY(from, to)), ("state.neg_dist", map.DistanceX(to, from)),
            ("state.neg_dist2", map.DistanceY(to, from)), ("state.flags", flags));

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(Direction.Right)]
    [DataRow(Direction.DownRight)]
    [DataRow(Direction.Down)]
    [DataRow(Direction.Left)]
    [DataRow(Direction.UpLeft)]
    [DataRow(Direction.Up)]
    public void FreeWalkerGoesAroundWaterToTheTreeAndBack(Direction crossing)
    {
        var start = map.Position(0, 0);
        var end = map.Move(start, crossing);
        Inlet(start, crossing);
        map.SetObject(end, Map.Object.Tree0, -1);
        var worker = Walker(1, start, end);
        game.SetSpeed(10);
        int moves = 0;
        bool logged = false;
        for (int i = 0; i < 400; ++i)
        {
            uint from = worker.Position;
            game.Update();
            logged |= worker.SerfState == Serf.State.Logging;
            if (worker.Position == from) continue;
            ++moves;
            var direction = (Direction)(worker.Animation / 9 % 6);
            Assert.AreEqual(map.Move(from, direction), worker.Position);
            Assert.IsFalse(map.RoadSegmentInWater(from, direction), $"Wet step {moves}");
            Assert.AreEqual(worker.Index, map.GetSerfIndex(worker.Position));
            if (logged && worker.Position == start) break;
        }
        Assert.IsTrue(logged);
        Assert.AreEqual(start, worker.Position);
        Assert.AreEqual(4, moves);
    }

    // Every corner of the bank is drawn on the dry side, between two waters in the middle.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void KnightsAreDrawnBesideTheWaterline()
    {
        var tile = map.Position(12, 15);
        Assert.AreEqual(default, Wimpeltal.Render.ShorePath.At(game, tile));
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        // Water to the right of the corner.
        tiles[tile].TypeDown = tiles[map.MoveUp(tile)].TypeUp = Map.Terrain.Water2;
        map.InitTiles(generator);
        var offset = Wimpeltal.Render.ShorePath.At(game, tile);
        Assert.IsTrue(offset.X < -4 && System.Math.Abs(offset.Y) < .1f, offset.ToString());
        // And to the left as well.
        tiles[map.MoveLeft(tile)].TypeDown = tiles[map.MoveUpLeft(tile)].TypeUp = Map.Terrain.Water2;
        map.InitTiles(generator);
        Assert.AreEqual(default, Wimpeltal.Render.ShorePath.At(game, tile));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OccupiedOppositeBankDoesNotAllowAKnightToSwapAcrossWater()
    {
        var from = map.Position(12, 15);
        var to = map.MoveRight(from);
        Inlet(from, Direction.Right);
        var knight = Walker(1, from, to, knight: true);
        var waiter = Walker(2, to, from, wait: 200);
        game.Update();
        Assert.AreEqual(to, waiter.Position);
        Assert.AreNotEqual(to, knight.Position);
        Assert.AreNotEqual(from, knight.Position);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BlockedWalkerWaitsForTheShoreToReopenWithoutSwappingAcrossWater()
    {
        var from = map.Position(12, 15);
        var to = map.MoveRight(from);
        Inlet(from, Direction.Right);
        foreach (var d in DirectionCycleCW.CreateDefault())
            if (d != Direction.Right) map.SetObject(map.Move(from, d), Map.Object.Stone0, -1);
        var worker = Walker(1, from, to);
        var waiter = Walker(2, to, from, wait: 2000);
        game.SetSpeed(10);
        game.Update();
        Assert.AreEqual(from, worker.Position);
        Assert.AreEqual(to, waiter.Position);
        Assert.IsFalse(waiter.IsWaitingToMove(Direction.Left));
        var open = map.MoveUp(from);
        map.SetObject(open, Map.Object.None, -1);
        for (int i = 0; i < 100 && worker.Position == from; ++i) game.Update();
        Assert.AreEqual(open, worker.Position);
        Assert.AreEqual(to, waiter.Position);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void StonecutterCanOnlyApproachTheRockOnFoot(bool submerged)
    {
        var from = map.Position(12, 15);
        var rock = map.MoveUpLeft(from);
        Inlet(from, Direction.UpLeft, submerged);
        map.SetObject(rock, Map.Object.Stone0, -1);
        var worker = AddCarrier(1, from, Serf.State.StoneCutterFreeWalking,
            ("type", (int)Serf.Type.Stonecutter), ("animation", 82),
            ("state.dist1", 0), ("state.dist2", 0), ("state.neg_dist", 1),
            ("state.neg_dist2", 0), ("state.flags", 8));
        game.Update();
        Assert.AreEqual(submerged ? from : rock, worker.Position);
        Assert.AreEqual(!submerged, worker.SerfState == Serf.State.StoneCutting);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void FollowingAnObstacleChecksTheEdgeButOldReplaysKeepTheirRoute(bool current)
    {
        var from = map.Position(12, 15);
        var to = map.MoveRight(from);
        Inlet(from, Direction.Right);
        game.LandWalkRulesV10 = current;
        // Following the right edge after an up-left step tries east first.
        var worker = Walker(1, from, to, flags: 1 + (int)Direction.UpLeft);
        game.Update();
        Assert.AreEqual(!current, worker.Position == to);
        Assert.AreNotEqual(from, worker.Position);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AShorelineIsAnOrdinaryLandStep()
    {
        var from = map.Position(12, 15);
        Inlet(from, Direction.Right, bothSides: false);
        var to = map.MoveRight(from);
        var worker = Walker(1, from, to);
        game.Update();
        Assert.AreEqual(to, worker.Position);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void WalkerTakesTheOpenShoreInsteadOfCirclingAnInlet()
    {
        var from = map.Position(12, 15);
        var to = map.MoveRight(from);
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        tiles[from].TypeDown = tiles[map.MoveUp(from)].TypeUp = Map.Terrain.Water2;
        tiles[to].TypeDown = tiles[to].TypeUp = tiles[map.MoveUp(to)].TypeUp = Map.Terrain.Water2;
        map.InitTiles(generator);
        Assert.IsFalse(map.IsInWater(to));
        Assert.IsTrue(map.RoadSegmentInWater(from, Direction.Right));
        var worker = Walker(1, from, to);
        game.SetSpeed(10);
        for (int i = 0; i < 240 && worker.Position != to; ++i)
        {
            var old = worker.Position;
            game.Update();
            if (old != worker.Position)
                Assert.IsFalse(map.RoadSegmentInWater(old, (Direction)(worker.Animation / 9 % 6)));
        }
        Assert.AreEqual(to, worker.Position);
    }
}
