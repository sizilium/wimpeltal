using System;
using System.Numerics;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class PassingLaneTests
{
    // Both horizontal and diagonal neighbours are 32 units apart on the ground.
    static float Distance(Vector2 delta) => (delta * new Vector2(1, MathF.Sqrt(1.92f))).Length();
    const float Walk = 32f / Serf.FlatStepTicks;

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void CarrierRunsOutOfTheDuelPausesAndReturnsOnDryGround(bool onBank)
    {
        var map = new Map(new MapGeometry(3), null);
        var terrain = new FlatGrassMapGenerator(map);
        uint tile = map.Position(0, 10);
        if (onBank)
        {
            var tiles = terrain.GetLandscape();
            tiles[tile].TypeDown = tiles[tile].TypeUp = tiles[map.MoveLeft(tile)].TypeDown = Map.Terrain.Water2;
        }
        map.InitTiles(terrain);
        var game = new Game(map);
        try
        {
            var ground = new PassingGround(game, tile, default);
            var flight = new CivilianFlight();
            var fights = new System.Collections.Generic.List<uint> { tile };
            int poses = 0;
            float peak = 0, lift = 0, lean = 0;
            bool braking = false;
            for (uint tick = 0; tick < 125; tick++)
            {
                var previous = flight.Offset;
                flight.Update(game, tile, 3, default, default, fights, tick);
                if (tick == 42)
                {
                    var inStride = flight;
                    flight.Update(game, tile, 3, default, default, fights, tick);
                    Assert.AreEqual(inStride, flight, "Pause must freeze the entire running pose.");
                }
                Assert.IsTrue(ground.Allows(flight.Offset));
                var motion = flight.Offset - previous;
                float speed = Distance(motion);
                if (tick == 0) Assert.IsTrue(speed < Walk);
                if (speed > .001f)
                {
                    Assert.IsTrue(Vector2.Dot(motion, flight.Facing) > 0);
                    if (speed < peak * .7f) braking = true;
                }
                peak = Math.Max(peak, speed);
                lift = Math.Max(lift, flight.Lift);
                lean = Math.Max(lean, Math.Abs(flight.Lean));
                poses |= 1 << (flight.Frame % 8);
            }
            Assert.IsTrue(peak > Walk * 2 && peak < Walk * 2.25f, $"Peak stride {peak}");
            Assert.IsTrue(braking && lift > .8f);
            if (!onBank) Assert.IsTrue(lean > .1f);
            Assert.AreEqual(255, poses);
            Assert.IsTrue(flight.Offset.Length() >= 15);
            Assert.IsTrue(Vector2.Dot(flight.Facing, flight.Offset) < 0);
            var refuge = flight.Offset;
            fights.Clear();
            flight.Update(game, tile, 3, default, default, fights, 124);
            Assert.AreEqual(refuge, flight.Offset);
            for (uint tick = 125; tick < 300; ++tick)
            {
                var previous = flight.Offset;
                flight.Update(game, tile, 3, default, default, fights, tick);
                Assert.IsTrue(Distance(flight.Offset - previous) < Walk * 1.4f);
                Assert.IsTrue(ground.Allows(flight.Offset));
            }
            Assert.IsFalse(flight.Active);
            Assert.AreEqual(Vector2.Zero, flight.Offset);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PassingCarrierSkirtsFightAcrossMapSeamAndRejoinsRoad()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        try
        {
            uint centre = map.Position(0, 10);
            var fights = new System.Collections.Generic.List<uint> { centre };
            var flight = new CivilianFlight();
            var previous = new Vector2(-32, 0);
            for (uint tick = 0; tick <= 2 * Serf.FlatStepTicks; ++tick)
            {
                float x = tick * Walk - 32;
                uint tile = x < 0 ? map.MoveLeft(centre) : centre;
                flight.Update(game, tile, 4, new Vector2(x < 0 ? x + 32 : x, 0), Vector2.UnitX, fights, tick);
                if (Math.Abs(x) < 10) Assert.IsTrue(Math.Abs(flight.Offset.Y) > 11);
                var feet = new Vector2(x, 0) + flight.Offset;
                var motion = feet - previous;
                Assert.IsTrue(Distance(motion) < Walk * 2.25f);
                if (flight.Active && motion.LengthSquared() > .001f)
                    Assert.IsTrue(Vector2.Dot(Vector2.Normalize(motion), Vector2.Normalize(flight.Facing)) > .999f);
                previous = feet;
            }
            Assert.IsFalse(flight.Active);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void LoggingAtRoadsideKeepsTheAxeOnTheTrunk()
    {
        var lanes = new PassingLanes();
        for (int i = -12; i <= 0; i++)
        {
            lanes.Clear();
            lanes.Add(1, 80, 80, PassingLanes.Stationary, postTile: 1);
            lanes.Add(2, 80+i, 80, 4);
            lanes.Resolve((uint)(100+i));
        }
        Assert.AreNotEqual(Vector2.Zero, lanes.Offset(2));
        for (int i = 0; i <= 26; i++)
        {
            lanes.Clear();
            lanes.Add(1, 80, 80, PassingLanes.Stationary, postTile: 1);
            lanes.Add(2, 74+i, 80, PassingLanes.Anchored);
            lanes.Add(3, 74+i, 81, 4);
            lanes.Resolve((uint)(101+i));
            Assert.AreEqual(Vector2.Zero, lanes.Offset(2));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void DiagonalPassFollowsASingleArcAtLargeWorldCoordinates()
    {
        var post = new Vector2(2048,1280);
        for (int d = 0; d < 6; d++)
        for (int slope = -4; slope <= 4; slope++)
        {
            var lanes = new PassingLanes();
            var edge = default(RoadCurve).WalkTangent((Direction)d, 0, slope);
            int duration = Serf.WalkingDuration(slope);
            int range = 2 * (int)(7 * duration / edge.Length());
            Vector2 prior = default;
            float last = 0, length = 0;
            for (int i = -range; i <= range; i += 2)
            {
                lanes.Clear();
                var p = post + edge * i / duration;
                lanes.Add(1,post.X,post.Y,PassingLanes.Stationary,postTile:1);
                lanes.Add(2,p.X,p.Y,d * 9 + 4 + slope);
                lanes.Resolve((uint)(500+i));
                var offset = lanes.Offset(2);
                p += offset;
                if (i > -range) length += Vector2.Distance(p,prior);
                float gap = offset.Length();
                Assert.IsTrue(i <= 0 ? gap >= last - .002f : gap <= last + .002f,
                    $"Extra swing on {d}/{slope}, step {i}: {last} => {gap}");
                last = gap;
                prior = p;
            }
            Assert.IsTrue(length < 31, $"Detour {d}/{slope}: {length}");
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OncomingWalkersShareTheDrySideOfAShore()
    {
        foreach (bool south in new[]{false,true})
        foreach (uint id in new uint[]{1,2})
        {
            var map = new Map(new MapGeometry(3),null);
            var generator = new FlatGrassMapGenerator(map);
            var world = generator.GetLandscape();
            uint tile = map.Position(12,12);
            if (south)
                world[tile].TypeDown = world[tile].TypeUp = world[map.MoveLeft(tile)].TypeDown = Map.Terrain.Water2;
            else
                world[map.MoveUpLeft(tile)].TypeDown = world[map.MoveUpLeft(tile)].TypeUp = world[map.MoveUp(tile)].TypeUp = Map.Terrain.Water2;
            map.InitTiles(generator);
            var game = new Game(map);
            try
            {
                var lanes = new PassingLanes();
                var area = new PassingGround(game,tile,default);
                Vector2 lastP = default, lastQ = default;
                for (int i = -40; i <= 40; i++)
                {
                    lanes.Clear();
                    var p = new Vector2(i*.5f,0);
                    var q = -p;
                    lanes.Add(id,p.X,p.Y,4, destination:tile);
                    lanes.Add(3-id,q.X,q.Y,31, destination:tile);
                    lanes.Resolve((uint)(200 + i*4),game);
                    p += lanes.Offset(id);
                    q += lanes.Offset(3-id);
                    Assert.IsTrue(area.Allows(p) && area.Allows(q), $"Wet feet {i}: {p} {q}");
                    Assert.IsTrue(Vector2.Distance(p,q) > 4.25f, $"Collision {i}: {p} {q}");
                    if (i > -40)
                        Assert.IsTrue(Vector2.Distance(lastP,p)<1.35f && Vector2.Distance(lastQ,q)<1.35f, $"Hop {i}: {p} {q}");
                    lastP = p;
                    lastQ = q;
                }
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void GroundProtectsTrunksButLeavesTheCanopyWalkable()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        try
        {
            map = game.Map;
            uint tile = map.Position(12,12);
            map.SetObject(tile, Map.Object.Tree0, -1);
            map.SetObject(map.MoveRight(tile), Map.Object.Pine0, -1);
            var ground = new PassingGround(game, tile, default);
            Assert.IsFalse(ground.Allows(new(1, -1)));
            Assert.IsFalse(ground.Allows(new(31, 1)));
            Assert.IsTrue(ground.Allows(new(0, -6)));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void WakingCarrierKeepsTheSideChosenByThePasser()
    {
        foreach (int sign in new[] { -1, 1 })
        foreach (int travel in new[] { -1, 1 })
        foreach (uint mover in new uint[] { 1, 2 })
        {
            var lanes = new PassingLanes();
            Vector2 prior = default, lastPost = default;
            for (int i = -30; i <= 20; ++i)
            {
                lanes.Clear();
                var p = new Vector2(i * .5f, 0);
                var q = i < 0 ? new Vector2(0, 3 * sign) : p * travel;
                lanes.Add(mover,p.X,p.Y,4);
                lanes.Add(3-mover,q.X,q.Y,i < 0 ? PassingLanes.Stationary : travel == 1 ? 4 : 31,
                    postTile: i < 0 ? 1u : null);
                lanes.Resolve((uint)(200 + i * 4));
                p += lanes.Offset(mover);
                q += lanes.Offset(3-mover);
                Assert.IsTrue(Vector2.Distance(p,q) > 4.3f, $"Collision {i}: {p} {q}");
                Assert.IsTrue(p.Y * sign <= .01f, $"Reversed at {i}: {p}");
                if (i > -30)
                {
                    Assert.IsTrue(Vector2.Distance(p, prior) < 1.4f, $"Jump {i}: {prior} => {p}");
                    Assert.IsTrue(Vector2.Distance(q, lastPost) < 1.4f, $"Jump {i}: {lastPost} => {q}");
                }
                prior = p;
                lastPost = q;
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CrossingAnotherRoadCannotSteerAlongTheDirectionOfTravel()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        try
        {
            map = game.Map;
            uint tile = map.Position(6,6);
            foreach (var direction in new[] { Direction.DownRight, Direction.Up })
            {
                map.AddPath(tile,direction);
                map.AddPath(map.Move(tile,direction),direction.Reverse());
            }
            foreach (bool rounded in new[] { false,true })
            for (int slope = -4; slope <= 4; slope++)
            {
                game.RoundRoadCorners = rounded;
                Vector2 post = RoadCurve.Corner(game,tile);
                var lanes = new PassingLanes();
                for (int i = -44; i <= 64; i++)
                {
                    lanes.Clear();
                    lanes.Add(1,post.X,post.Y,PassingLanes.Stationary,postTile:tile);
                    var p = new Vector2(i*.5f,-i*slope/16f);
                    lanes.Add(2,p.X,p.Y,4+slope);
                    lanes.Resolve((uint)(200 + 4*i),game);
                    p += lanes.Offset(2);
                    Assert.IsTrue(Vector2.Distance(p, post) >= 4.6f && lanes.Offset(2).Length() < 5, $"Blocked at {i}: {p}");
                }
            }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PausingNextToAnIdlePostDoesNotResetThePass()
    {
        var lanes = new PassingLanes();
        Vector2 prior = default;
        for (int i = -25; i <= 40; ++i)
        {
            float x = (i < 0 ? i : Math.Max(0,i-12)) * .5f;
            lanes.Clear();
            lanes.Add(1,0,0,PassingLanes.Stationary,postTile:1);
            lanes.Add(2,x,0,i is >= 0 and <= 12 ? PassingLanes.Stationary : 4,bend:i<0?1:-1);
            lanes.Resolve((uint)(200 + i*4));
            var p = new Vector2(x,0) + lanes.Offset(2);
            Assert.IsTrue(p.Y >= 0 && p.Length() > 4.6f, $"Pass lost {i}: {p}");
            if (i > -25) Assert.IsTrue(Vector2.Distance(prior,p) < 1.25f);
            prior = p;
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(0,8,0)]
    [DataRow(4,8,-2)]
    [DataRow(0,10,4)]
    [DataRow(4,10,0)]
    public void AdjacentRestingCarriersKeepOneLaneRegardlessOfDrawingOrder(int y, int dx, int dy)
    {
        var lanes = new PassingLanes();
        Vector2 before = default;
        for (int i = -28; i <= 44; ++i)
        {
            lanes.Clear();
            for (int n = 0; n < 2; n++)
            {
                int k = (n + i) & 1;
                lanes.Add((uint)k + 1, k * dx, k == 0 ? y : dy, PassingLanes.Stationary, postTile:(uint)k);
            }
            lanes.Add(3, i * .5f, 0, 4, bend: y != 0 ? 0 : i % 2 == 0 ? 1 : -1);
            lanes.Resolve((uint)(200 + i * 4));
            var p = new Vector2(i * .5f,0) + lanes.Offset(3);
            Assert.IsTrue(Vector2.Distance(p,new(0,y)) >= 4.6f && Vector2.Distance(p,new(dx,dy)) >= 4.6f, $"Overlap at {i}: {p}");
            if (i > -28)
            {
                Assert.IsTrue(Vector2.Distance(before,p) < 1.4f, $"Jump {i}: {before} => {p}");
                Assert.IsTrue(p.Y * before.Y >= 0);
            }
            before = p;
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(0f)]
    [DataRow(2f)]
    [DataRow(-2f)]
    [DataRow(5f)]
    public void SoloPassUsesNearestClearSide(float idle)
    {
        var lanes = new PassingLanes();
        float length = 0;
        Vector2 prior = new(-14, 0);
        for (int i = -28; i <= 28; ++i)
        {
            lanes.Clear();
            lanes.Add(1, 0, idle, PassingLanes.Stationary, postTile: 1);
            lanes.Add(2, i * .5f, 0, 4, Vector2.UnitX, idle == 5 ? 1 : 0);
            lanes.Resolve((uint)(200 + i * 4));
            var foot = new Vector2(i * .5f, 0) + lanes.Offset(2);
            Assert.IsTrue(Vector2.Distance(foot, new(0,idle)) >= 4.35f, $"contact {i} {foot}");
            Assert.IsTrue(Math.Abs(foot.Y) <= 5 - Math.Abs(idle) + .01f, $"detour {i} {foot}");
            Assert.IsTrue(foot.Y * idle <= 0 && foot.X >= prior.X);
            length += Vector2.Distance(prior, foot);
            prior = foot;
        }
        Assert.IsTrue(length < 30.6f, $"length {length}");
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(1, false)]
    [DataRow(-1, false)]
    [DataRow(1, true)]
    [DataRow(-1, true)]
    public void ShorePassUsesDrySideEvenWhenBendSuggestsWater(int sign, bool pair)
    {
        var map = new Map(new MapGeometry(3), null);
        uint tile = map.Position(0, 0);
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        tiles[tile].TypeDown = tiles[tile].TypeUp = tiles[map.MoveLeft(tile)].TypeDown = Map.Terrain.Water2;
        map.InitTiles(generator);
        var game = new Game(map);
        try
        {
            var lanes = new PassingLanes();
            var area = new PassingGround(game, tile, default);
            Assert.IsFalse(area.Allows(new Vector2(4,5)));
            Assert.IsTrue(area.Allows(new Vector2(5,0)));
            for (int i = -28; i <= 28; i++)
            {
                lanes.Clear();
                lanes.Add(1,0,0,PassingLanes.Stationary,postTile:tile);
                lanes.Add(2,sign*i*.5f,0,4,new Vector2(sign,0),sign);
                if (pair) lanes.Add(3,-sign*i*.5f,0,4,new Vector2(-sign,0),-sign);
                lanes.Resolve((uint)(200 + i*4),game);
                var foot = new Vector2(sign*i*.5f,0) + lanes.Offset(2);
                Assert.IsTrue(foot.Y <= 0 && foot.Length() >= 4.35f, $"{i}: {foot}");
                if (pair)
                {
                    var other = new Vector2(-sign*i*.5f,0) + lanes.Offset(3);
                    Assert.IsTrue(other.Y <= 0 && other.Length() >= 4.35f, $"{i}: {other}");
                    Assert.IsTrue(Vector2.Distance(foot, other) >= 4.35f, $"{i}: {foot} vs {other}");
                }
            }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void RestingCarrierKeepsASmallerGapThanAWorkingSerf()
    {
        for (int direction = 0; direction < 6; direction++)
        {
            var lanes = new PassingLanes();
            lanes.Add(1, 0, 0, PassingLanes.Stationary, postTile: 1);
            lanes.Add(2, 0, 0, direction * 9 + 4);
            lanes.Resolve();
            Assert.AreEqual(Vector2.Zero, lanes.Offset(1));
            Assert.IsTrue(lanes.Offset(2).Length() is > 4.6f and < 4.7f, $"Direction {direction}");
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void APostReservationDoesNotReplaceClearanceOnTheNextSegment()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map) { RoundRoadCorners = true };
        map = game.Map;
        uint tile = map.Position(10, 10);
        var next = map.MoveDownRight(tile);
        foreach (var (at, dir) in new[] {(tile, Direction.Left), (tile, Direction.DownRight), (next, Direction.Right)})
        {
            map.AddPath(at, dir);
            map.AddPath(map.Move(at, dir), dir.Reverse());
        }
        var post = RoadCurve.Corner(game, tile);
        for (int delay = 0; delay <= 64; delay++)
        {
            var lanes = new PassingLanes();
            for (int i = Math.Max(-32, delay - 64); i <= Math.Min(64, delay + 20); ++i)
            {
                lanes.Clear();
                lanes.Add(3, post.X, post.Y, PassingLanes.Stationary, postTile: tile);
                Vector2 Walk(uint id, int j, int sign)
                {
                    var edge = j < 0 ? Direction.Left : Direction.DownRight;
                    float t = Math.Abs(j) / 64f;
                    var path = RoadCurve.Between(game, tile, edge);
                    var point = default(RoadCurve).WalkTangent(edge, t, 0) * t + path.Offset(t);
                    var tangent = path.WalkTangent(edge.Reverse(), t, 0) * (j < 0 ? sign : -sign);
                    var direction = (j < 0) == (sign > 0) ? edge.Reverse() : edge;
                    lanes.Add(id, point.X, point.Y, (int)direction * 9 + 4, tangent);
                    return point;
                }
                var a = Walk(1, i, 1);
                var b = Walk(2, delay - i, -1);
                lanes.Resolve((uint)(200 + i * 4), game);
                a += lanes.Offset(1);
                b += lanes.Offset(2);
                Assert.IsTrue(Vector2.Distance(a, b) > 4.1f, $"offset {delay}, step {i}, {a} {b}");
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SecondWaitingPersonBlocksOtherwisePreferredSide()
    {
        var lanes = new PassingLanes();
        for (int i = -28; i <= 28; i++)
        {
            lanes.Clear();
            lanes.Add(1,0,0,PassingLanes.Stationary,postTile:1);
            lanes.Add(2,0,8,PassingLanes.Stationary,postTile:2);
            lanes.Add(3,i*.5f,0,4,Vector2.UnitX,1);
            lanes.Resolve((uint)(200 + i*4));
            var foot = new Vector2(i*.5f,0) + lanes.Offset(3);
            Assert.IsTrue(foot.Y <= 0 && foot.Length() >= 4.35f, $"{i}: {foot}");
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PostOffThePathDoesNotCauseAPass()
    {
        var lanes = new PassingLanes();
        lanes.Add(1, 0, 9, PassingLanes.Stationary, postTile: 1);
        lanes.Add(2, -5, 0, 4, Vector2.UnitX, 1);
        lanes.Resolve(10);
        Assert.AreEqual(Vector2.Zero, lanes.Offset(2));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ThirdWalkerCanFollowAReservedLane()
    {
        foreach (int delay in new[] { 12, 16, 24, 32 })
            foreach (int launch in new[] { -1, 0, 7, 18 })
            {
                var lanes = new PassingLanes();
                var last = new Vector2[5];
                for (int i = -48; i <= 75; ++i)
                {
                    float x = i * .5f;
                    float start = launch >= 0 && i >= launch ? (i - launch) * .25f : 0;
                    Vector2[] feet = [default, new(x, 0), new(-x, 0), new(x - delay * .5f, 0), new(start, 0)];
                    lanes.Clear();
                    lanes.Add(4, start, 0, start > 0 ? 4 : PassingLanes.Stationary, postTile: start > 0 ? null : 1u);
                    for (uint id = 1; id <= 3; id++) lanes.Add(id, feet[id].X, 0, id == 2 ? 31 : 4);
                    lanes.Resolve((uint)(200 + 4 * i));
                    for (uint id = 1; id <= 4; id++)
                    {
                        feet[id] += lanes.Offset(id);
                        if (i > -48) Assert.IsTrue(Vector2.Distance(feet[id], last[id]) <= 1.9f, $"Jump {i} {id} d{delay} t{launch}: {last[id]} {feet[id]}");
                        for (int j = 1; j < id; j++)
                            Assert.IsTrue(Vector2.Distance(feet[id], feet[j]) > 4.15f, $"Overlap {i} {id} {j} d{delay} t{launch}: {feet[id]} {feet[j]}");
                    }
                    last = feet;
                }
            }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void BothDirectionsClearIdlePostAtProjectedCorners(bool pair)
    {
        foreach (bool rounded in new[] { false, true })
            foreach (int turn in new[] { 1, 2, 4, 5 })
                for (int i = 0; i < 6; i++)
                {
                    var map = new Map(new MapGeometry(3), null);
                    map.InitTiles(new FlatGrassMapGenerator(map));
                    var game = new Game(map) { RoundRoadCorners = rounded };
                    map = game.Map;
                    uint tile = map.Position(20, 20);
                    Direction a = (Direction)i, b = a.Turn(turn);
                    foreach (var d in new[] { a, b })
                    {
                        map.AddPath(tile, d);
                        map.AddPath(map.Move(tile, d), d.Reverse());
                    }
                    map.SetHeight(tile, 4);
                    foreach (int slope in new[] { 0, -2, 2, -4, 4 })
                        foreach (int idle in new[] { 0, 1, -1 })
                        {
                            if ((turn == 1 || turn == 5) && Math.Abs(slope) > 2) continue;
                            map.SetHeight(map.Move(tile, a), (uint)(4 + slope));
                            map.SetHeight(map.Move(tile, b), (uint)(4 - slope));
                            var lanes = new PassingLanes();
                            Assert.AreEqual(Vector2.Zero, RenderSerf.IdleFootOffset(map, tile));
                            var post = RoadCurve.Corner(game, tile) + new Vector2(idle, 0);
                            Vector2 prev = default;
                            for (int step = -48; step <= 48; step++)
                            {
                                lanes.Clear();
                                lanes.Add(3, post.X, post.Y, PassingLanes.Stationary, postTile: tile);
                                Vector2 Walk(uint id, int j)
                                {
                                    Direction d = j < 0 ? a : b;
                                    var link = RoadCurve.Between(game, tile, d);
                                    int rise = d == a ? slope : -slope;
                                    float t = Math.Abs(j) / 64f;
                                    var pos = default(RoadCurve).WalkTangent(d, t, rise) * t + link.Offset(t);
                                    var heading = link.WalkTangent(d.Reverse(), t, -rise) * (j < 0 ? 1 : -1);
                                    var direction = j < 0 ? d.Reverse() : d;
                                    lanes.Add(id, pos.X, pos.Y, (int)direction * 9 + 4 + (j < 0 ? -rise : rise), heading);
                                    return pos;
                                }
                                Vector2 x = Walk(1, step), y = pair ? Walk(2, -step) : default;
                                lanes.Resolve((uint)(200 + step * 4), game);
                                x += lanes.Offset(1);
                                y += lanes.Offset(2);
                                string desc = $"{a}/{b} {slope}, idle {idle}, at {step}: {post}, {x}, {y}";
                                if (step > -48) Assert.IsTrue(Vector2.Distance(x, prev) < 1.9f, $"Jump {prev} {desc}");
                                if (!pair)
                                {
                                    prev = x;
                                    Assert.IsTrue(Vector2.Distance(x,post) >= 4.6f, $"Post {desc}");
                                    Assert.IsTrue(lanes.Offset(1).Length() <= 6f, $"Detour {desc}");
                                    continue;
                                }
                                Assert.IsTrue(Vector2.Distance(x, post) > 5.0f && Vector2.Distance(y, post) > 5.0f, $"Post {desc}");
                                Assert.IsTrue(Vector2.Distance(x, y) > 4.3f, $"Pair {desc}");
                                prev = x;
                            }
                        }
                }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OpposingWalkersReserveDifferentSidesOfWaitingCarrier()
    {
        foreach (int sign in new[] { -1, 1 })
            foreach (bool both in new[] { false, true })
                foreach (uint first in new uint[] { 1, 2 })
                {
                    var lanes = new PassingLanes();
                    Vector2 previous = default;
                    for (int i = -32; i <= 32; i++)
                    {
                        lanes.Clear();
                        lanes.Add(3, 0, 0, PassingLanes.Stationary, postTile: 1);
                        Vector2 Path(float x) => new(x, sign * .03f * x * x);
                        void Walk(uint id, float x, int d)
                        {
                            var feet = Path(x);
                            lanes.Add(id, feet.X, feet.Y, d > 0 ? 4 : 31,
                                new Vector2(d, sign * .06f * x * d), d * sign);
                        }
                        float x = i * .5f;
                        if (both && i % 2 == 0) Walk(3 - first, -x, -1);
                        Walk(first, x, 1);
                        if (both && i % 2 != 0) Walk(3 - first, -x, -1);
                        lanes.Resolve((uint)(200 + i * 4));
                        Vector2 a = Path(x) + lanes.Offset(first);
                        Vector2 b = Path(-x) + lanes.Offset(3 - first);
                        Assert.AreEqual(Vector2.Zero, lanes.Offset(3));
                        if (i == 0 && !both) Assert.IsTrue(sign * a.Y > 0, $"Outer lane {a}");
                        if (both)
                        {
                            Assert.IsTrue(Vector2.Distance(a, b) >= 4.35f, $"Overlap {i}: {a}, {b}");
                            Assert.IsTrue(b.Length() > 5.0f, $"B at post {i}: {b}");
                        }
                        Assert.IsTrue(a.Length() > (both ? 5.0f : 4.6f), $"A at post {i}: {a}");
                        if (i > -32)
                            Assert.IsTrue(Vector2.Distance(a, previous) < 1.6f, $"Jump {i}: {previous} to {a}");
                        previous = a;
                    }
                }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FasterFollowerStartsSteeringBeforeTheBootsOverlap()
    {
        var lanes = new PassingLanes();
        for (uint tick = 0; tick <= 8; tick += 4)
        {
            lanes.Clear();
            lanes.Add(1, tick * .25f, 0, 4, Vector2.UnitX, -1);
            lanes.Add(2, 6 + tick * .125f, 0, 4, Vector2.UnitX, -1);
            lanes.Resolve(tick);
            if (tick > 0) Assert.IsTrue(lanes.Offset(1).Y < 0);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BriefStopDoesNotReverseOrRestartAnOvertake()
    {
        foreach (uint id in new uint[] { 1, 2 })
        {
            var lanes = new PassingLanes();
            Vector2 last = default;
            for (int i = -12; i <= 12; ++i)
            {
                lanes.Clear();
                lanes.Add(id, i, 0, 4);
                lanes.Add(3 - id, i * .5f, 0, i is 0 or 1 ? PassingLanes.Stationary : 4);
                lanes.Resolve((uint)(100 + 4 * i));
                var feet = new Vector2(i, 0) + lanes.Offset(id);
                if (i > -12)
                {
                    Assert.IsTrue(feet.X >= last.X && Vector2.Distance(last, feet) <= 1.3f, $"{i}: {last} -> {feet}");
                    Assert.IsTrue(feet.Y * last.Y >= 0);
                }
                last = feet;
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OvertakeDoesNotRestartOnOneFrameOfExtraClearance()
    {
        var lanes = new PassingLanes();
        float last = 0;
        for (uint i = 0; i < 10; ++i)
        {
            lanes.Clear();
            lanes.Add(1, i, 0, 4);
            lanes.Add(2, i + (i == 5 ? 6.5f : 4f), 0, 4);
            lanes.Resolve(100 + i * 4);
            float offset = lanes.Offset(1).Y;
            if (i > 0) Assert.IsTrue(Math.Abs(offset - last) <= .6f, $"{i}: {last} -> {offset}");
            last = offset;
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void InsideOfCurveWinsForEitherIdAndTravelSide()
    {
        foreach (uint follower in new uint[] { 1, 2 })
            foreach (int bend in new[] { -1, 1 })
            {
                var lanes = new PassingLanes();
                for (int i = -4; i <= 4; ++i)
                {
                    lanes.Clear();
                    lanes.Add(follower, i, 0, 4, Vector2.UnitX, bend);
                    lanes.Add(3 - follower, 0, 0, 4, Vector2.UnitX, bend);
                    lanes.Resolve();
                    Assert.IsTrue(lanes.Offset(follower).Y * bend > 0);
                }
            }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void DeliveryAndReturnStayContinuousPastTheBuilderAndOntoAllRoads()
    {
        int[] dx = [32, 16, -16, -32, -16, 16], dy = [0, 20, 20, 0, -20, -20];
        for (int rise = -4; rise <= 4; ++rise)
            for (int direction = 0; direction < 6; ++direction)
                foreach (int station in new[] { -12, 0, 7, 12 })
                {
                    var lanes = new PassingLanes();
                    Vector2? previous = null;
                    for (int step = -64; step <= 192; ++step)
                    {
                        float t = Math.Min(1, Math.Abs(step) / 64f);
                        float road = Math.Max(0, step - 64) / 128f;
                        int x = (int)Math.Round(16 * t + dx[direction] * road);
                        int y = (int)Math.Round((20 + 4 * rise) * t + dy[direction] * road);
                        lanes.Clear();
                        lanes.Add(1, station, 8, -1);
                        lanes.Add(2, x, y, step < 0 ? 93 + rise : step <= 64 ? 13 - rise : direction * 9 + 4);
                        lanes.Resolve((uint)(2 * (step + 64)));
                        var feet = new Vector2(x, y) + lanes.Offset(2);
                        Assert.IsTrue(((feet - new Vector2(station, 8)) / new Vector2(6.8f, 7.35f)).Length() >= .95f,
                            $"Overlap at rise {rise}, road {direction}, builder {station}, step {step}: {feet}");
                        if (previous is { } last)
                            Assert.IsTrue(Vector2.Distance(last, feet) <= 2,
                                $"Rise {rise}, road {direction}, builder {station}, step {step}: {last} to {feet}");
                        previous = feet;
                    }
                }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AStoppedCarrierSettlesAfterPassingAndHoldsStillDuringPause()
    {
        var lanes = new PassingLanes();
        lanes.Add(1, 0, 0, -1);
        lanes.Add(2, 0, 0, 4);
        lanes.Resolve(65534);
        Vector2 before = lanes.Offset(2);
        Assert.IsTrue(before.Length() is > 7.35f and < 7.55f);
        for (uint tick = 65534; tick <= 65574; tick += 2)
        {
            lanes.Clear();
            lanes.Add(2, 0, 0, PassingLanes.Stationary);
            lanes.Resolve(tick);
            Vector2 now = lanes.Offset(2);
            if (tick == 65534) Assert.AreEqual(before, now);
            Assert.IsTrue(Vector2.Distance(before, now) <= 1.501f);
            before = now;
        }
        Assert.AreEqual(Vector2.Zero, before);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OpposingTrafficStaysSeparatedAcrossEverySlopeAndDirection()
    {
        int[] dx = [32, 16, -16, -32, -16, 16], dy = [0, 20, 20, 0, -20, -20];
        var lanes = new PassingLanes();
        for (int direction = 0; direction < 6; direction++)
            for (int slope = -4; slope <= 4; slope++)
                for (int step = -16; step <= 16; step++)
                {
                    int x = dx[direction] * step / 32;
                    int y = (int)Math.Round((dy[direction] - 4 * slope) * step / 32f);
                    lanes.Clear();
                    lanes.Add(2, x, y, direction * 9 + 4 + slope);
                    lanes.Add(1, -x, -y, (direction + 3) % 6 * 9 + 4 - slope);
                    lanes.Resolve();
                    var distance = new Vector2(2 * x, 2 * y) + lanes.Offset(2) - lanes.Offset(1);
                    Assert.IsTrue((distance / new Vector2(4.35f, 4.8f)).Length() >= .999f,
                        $"Direction {direction}, slope {slope}, step {step}");
                    Assert.IsTrue(lanes.Offset(1).Length() <= 3f + .001f);
                    Assert.AreEqual(Vector2.Zero, lanes.Offset(1) + lanes.Offset(2));
                }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FollowingOrSeparatingWithoutOverlapDoesNotStartADetour()
    {
        foreach (var (x, travel) in new[] { (9, 4), (-9, 4), (-10, 31), (-11, -1) })
        {
            var lanes = new PassingLanes();
            lanes.Add(1, 0, 0, 4);
            lanes.Add(2, x, 0, travel);
            lanes.Resolve();
            Assert.AreEqual(Vector2.Zero, lanes.Offset(1));
            Assert.AreEqual(Vector2.Zero, lanes.Offset(2));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void NewDeparturesWaitOnlyForAnOutgoingTravellerAtTheGate()
    {
        // A flat step to the right covers 32 units in 256 ticks.
        Assert.IsTrue(Serf.ClearingFlag(4, Direction.Right, 255));
        Assert.IsTrue(Serf.ClearingFlag(4, Direction.Right, 192));
        Assert.IsFalse(Serf.ClearingFlag(4, Direction.Right, 191));
        Assert.IsFalse(Serf.ClearingFlag(4, Direction.Left, 255));
        Assert.IsFalse(Serf.ClearingFlag(82, Direction.DownRight, 120));
        Assert.IsTrue(Serf.ClearingFlag(13, Direction.DownRight, 191));
        Assert.IsFalse(Serf.ClearingFlag(13, Direction.DownRight, 127));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TurningIntoTheSameDirectionLetsBothWalkersMerge()
    {
        var lanes = new PassingLanes();
        lanes.Add(1, 0, 0, 4);
        lanes.Add(2, 7, 0, 31);
        lanes.Resolve(100);
        Assert.AreNotEqual(Vector2.Zero, lanes.Offset(1));
        for (int i = 1; i <= 12; i++)
        {
            lanes.Clear();
            lanes.Add(1, i, 0, 4);
            lanes.Add(2, i + 7, 0, 4);
            lanes.Resolve((uint)(100 + 2 * i));
        }
        Assert.AreEqual(Vector2.Zero, lanes.Offset(1));
        Assert.AreEqual(Vector2.Zero, lanes.Offset(2));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AOnePixelBobCannotFlipThePassingSide()
    {
        var lanes = new PassingLanes();
        foreach (int y in new[] { -1, -2, -1, -2 })
        {
            lanes.Clear();
            lanes.Add(1, 0, 0, -1);
            lanes.Add(2, 0, y, 4);
            lanes.Resolve();
            Assert.IsTrue(lanes.Offset(2).Y > 0);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AtTheGateOnlyTheMovingCarrierDetours()
    {
        var lanes = new PassingLanes();
        for (int i = -10; i <= 10; i++)
        {
            lanes.Clear();
            lanes.Add(2, i, i, 13);
            lanes.Add(1, 0, 0, -1);
            lanes.Resolve();
            Assert.AreEqual(Vector2.Zero, lanes.Offset(1));
            Assert.IsTrue(lanes.Offset(2).Length() <= 7.551f);
            var distance = new Vector2(i, i) + lanes.Offset(2) - lanes.Offset(1);
            Assert.IsTrue((distance / new Vector2(6.8f, 7.35f)).Length() >= .999f);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PassingDoesNotMoveTheWaitingPersonOrAffectTheNextFrame()
    {
        var lanes = new PassingLanes();
        lanes.Add(1, 4, 5, -1);
        lanes.Add(2, 4, 5, 4);
        lanes.Resolve();
        Assert.AreEqual(Vector2.Zero, lanes.Offset(1));
        Assert.IsTrue(lanes.Offset(2).Y is > 7.35f and < 7.55f);
        lanes.Clear();
        Assert.AreEqual(Vector2.Zero, lanes.Offset(2));
    }
}

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void MillPassDoesNotOscillateAtTheGate()
    {
        var scene = new Scenario();
        try
        {
            var mill = scene.PlaceReady(28, 24, Building.Type.Mill);
            var map = scene.Game.Map;
            var tile = map.MoveDownRight(mill.Position);
            int worst = 0;
            string example = "";
            foreach (int rise in new[] {0, 1, 2})
            foreach (int direction in new[] {-1, 1})
            foreach (int ticks in new[] {1, 3, 6})
            foreach (bool carrier in new[] {false,true})
            for (int y=-6; y<=6; y++)
            {
                var lanes = new PassingLanes();
                map.SetHeight(tile, map.GetHeight(mill.Position) + (uint)rise);
                int flips = 0;
                Vector2 prior = default, velocity = default;
                for (int i = -120; i <= 240; i+=ticks)
                {
                    lanes.Clear();
                    lanes.Add(1, 0, 0, PassingLanes.Stationary, postTile:carrier ? tile : null, workTile:tile);
                    var point = new Vector2(direction * i * .17f, y);
                    lanes.Add(2, point.X, point.Y, direction>0?4:31, direction * Vector2.UnitX, -direction, destination:tile);
                    lanes.Resolve((uint)(200+i), scene.Game);
                    var actual = point + lanes.Offset(2);
                    var delta = actual-prior;
                    if (i > -120) Assert.IsTrue(delta.Length() <= .751f*ticks);
                    if (i == 240) Assert.IsTrue(actual.X*direction > 28, $"Blocked at {actual} {rise} {direction} {ticks} {carrier} {y}");
                    if (i > -110 && Vector2.Dot(delta, velocity) < -.12f * ticks * ticks) flips++;
                    prior = actual;
                    velocity = delta;
                }
                if (flips>worst) { worst=flips; example=$"{rise} {direction} {ticks} {carrier} {y}"; }
            }
            Assert.IsTrue(worst == 0, $"{worst} rapid reversals at mill {example}");
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PassingWorkshopStaysWithinStride()
    {
        var scene = new Scenario();
        try
        {
            var hut = scene.PlaceReady(28, 24, Building.Type.Lumberjack);
            var tile = scene.Game.Map.MoveDownRight(hut.Position);
            foreach (int rise in new[] {0, 1, 2})
            foreach (int direction in new[] {-1, 1})
            foreach (bool working in new[] {true, false})
            foreach (int y in new[] {0, -1, -2, -3})
            {
                var lanes = new PassingLanes();
                scene.Game.Map.SetHeight(tile, scene.Game.Map.GetHeight(hut.Position) + (uint)rise);
                Vector2 previous = new(-direction * 16.4f, y);
                for (int i = -40; i <= 40; i++)
                {
                    lanes.Clear();
                    lanes.Add(1, 0, 0, PassingLanes.Stationary, postTile: working ? null : tile, workTile: tile);
                    var point = new Vector2(direction * i * .4f, y);
                    lanes.Add(2, point.X, point.Y, 4, direction * Vector2.UnitX, -direction);
                    lanes.Resolve((uint)(200 + i), scene.Game);
                    Vector2 actual = point + lanes.Offset(2);
                    Assert.IsTrue(Vector2.Distance(previous, actual) <= .751f,
                        $"Workshop {direction} {working} {i} {previous} to {actual}");
                    previous = actual;
                }
            }
        }
        finally { scene.Game.Close(); }
    }
}
