using System;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class RoadCurveTests
{
    [TestMethod]
    public void UphillRoadMarkersStaySeparateBetweenOpposingFacades()
    {
        var (game, player, _) = CreateGame();
        var map = game.Map;
        uint a = map.Position(0, 4), b = map.MoveDownRight(a);
        Assert.IsNotNull(game.PlaceBuilding(map.MoveLeft(a), Building.Type.Sawmill, player));
        Assert.IsNotNull(game.PlaceBuilding(map.MoveRight(b), Building.Type.Hut, player));
        int left = RoadCurve.AtTile(game, a), right = RoadCurve.AtTile(game, b);
        Assert.IsTrue(left > 0 && right < 0);
        foreach (int rise in new[] { 3, 4, 5, 0 })
        {
            map.SetHeight(b, map.GetHeight(a) + (uint)rise);
            int dx = 16 + RoadCurve.AtTile(game, b) - RoadCurve.AtTile(game, a);
            int dy = 20 - 4 * rise;
            if (rise == 0) Assert.AreEqual(16 + right - left, dx);
            else Assert.IsTrue(dx > 0 && dx * dx + dy * dy >= 144);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void RestingCarriersKeepTheProjectedCornerCentre()
    {
        for (int i = 0; i < 6; ++i)
        foreach (int angle in new[] { 1, 2, 4, 5 })
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            uint tile = map.Position(9, 9);
            map.AddPath(tile, (Direction)i);
            map.AddPath(tile, ((Direction)i).Turn(angle));
            Assert.AreEqual(System.Numerics.Vector2.Zero, RenderSerf.IdleFootOffset(map, tile));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CarriersStopBeforeTheWorkplaceOnBothLegs()
    {
        foreach (bool construction in new[] { true, false })
        foreach (float span in new[] { 7f, 15f, 23f, 38f })
        foreach (bool returning in new[] { true, false })
        {
            float stop = System.Math.Min(.68f, (construction ? 12 : 9) / span);
            float previous = stop;
            for (int i = 0; i <= 100; ++i)
            {
                var pose = OpenDeliveryPose.At(i/100f, returning);
                float position = pose.Approach(span, construction);
                Assert.IsTrue(position >= previous && position - previous < .02f);
                if (i <= 36) Assert.AreEqual(stop, position, .0001f);
                previous = position;
            }
            Assert.AreEqual(1f, previous, .0001f);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OpenDeliveriesOnlyFadeCargoWhileDoorwaysHideTheVisitor()
    {
        foreach (var type in new[] { Building.Type.Sawmill, Building.Type.GoldSmelter,
            Building.Type.SteelSmelter, Building.Type.WeaponSmith, Building.Type.Butcher,
            Building.Type.PigFarm, Building.Type.CoalMine })
        {
            float previous = 0;
            for (int i = 0; i <= 20; i++)
            {
                var pose = RenderSerf.EntranceAppearance(type, true, i / 20f);
                Assert.AreEqual(1f, pose.Light);
                Assert.AreEqual(1f, pose.Person);
                Assert.IsTrue(pose.Cargo >= previous);
                if (i == 0) Assert.AreEqual(0f, pose.Cargo);
                if (i == 2) Assert.IsTrue(pose.Cargo is > 0 and < 1);
                previous = pose.Cargo;
            }
            Assert.AreEqual(1f, previous);
            Assert.AreEqual(0f, RenderSerf.EntranceAppearance(type, false, 0).Person);
        }
        foreach (var type in new[] { Building.Type.Castle, Building.Type.Stock, Building.Type.Mill,
            Building.Type.Baker, Building.Type.Fortress, Building.Type.Tower })
        {
            var pose = RenderSerf.EntranceAppearance(type, true, 0);
            Assert.AreEqual(0f, pose.Person);
            Assert.AreEqual(0f, pose.Cargo);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BakeryVisitorsUseTheDoorBesideTheOven()
    {
        var door = RoadCurve.PaintedDoor(Building.Type.Baker);
        Assert.AreEqual((-3, 4), door);
        Assert.AreEqual(1, RoadCurve.FoundationX(Building.Type.Baker));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PaintedWalkersCrossOccludersOnlyAtTheGroundContact()
    {
        // A painted worker and a painted tree must compare by foot and root,
        // even on the last uphill step beside the mill.
        Assert.AreEqual(23 - 19 + 2, RenderSerf.PaintedFootDepth);
        // Walking towards a tile beside the castle must not raise a traveller
        // above its wall before the feet have actually reached the forecourt.
        foreach (bool right in new[] { false, true })
        {
            foreach (var type in Enum.GetValues<Building.Type>())
                if (Building.IsAvailable(type))
                    Assert.AreEqual(0, RenderSerf.BuildingOverlap(type, right, true), type.ToString());
            Assert.AreEqual(right ? 12 : 13, RenderSerf.BuildingOverlap(Building.Type.Sawmill, right, false));
            Assert.AreEqual(21, RenderSerf.BuildingOverlap(Building.Type.Castle, right, false));
        }
        foreach (int direction in new[] { -1, 1 })
        {
            int changes = 0;
            bool previous = direction < 0;
            for (int phase = 0; phase <= 256; ++phase)
            {
                float feet = direction * (phase - 128) / 16f;
                float bob = .16f * (1 - MathF.Cos(MathF.Tau * 6 * phase / 256));
                float depth = RenderSerf.WalkDepth(feet - bob, bob);
                Assert.AreEqual(feet, depth, .00001f);
                bool front = depth >= 0;
                if (front != previous) ++changes;
                previous = front;
            }
            Assert.AreEqual(1, changes);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ShoreIsNotOpenWaterOrDryLand()
    {
        var map = new Map(new MapGeometry(3), null);
        var generator = new FlatGrassMapGenerator(map);
        uint tile = map.Position(0, 0);
        var tiles = generator.GetLandscape();
        tiles[tile].TypeDown = Map.Terrain.Water2;
        map.InitTiles(generator);
        Assert.IsTrue(RoadCurve.OnBank(map, tile));
        Assert.IsTrue(RoadCurve.BendsIntoWater(map, tile, 12));
        Assert.IsFalse(RoadCurve.BendsIntoWater(map, tile, -12));
        Assert.IsTrue(RoadCurve.BendsIntoWater(map, map.MoveRight(tile), -12));
        Assert.IsTrue(RoadCurve.OnBank(map, map.MoveRight(tile)));
        Assert.IsFalse(RoadCurve.OnBank(map, map.MoveLeft(tile)));
        Assert.IsFalse(map.RoadSegmentInWater(tile, Direction.Right));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SandTracksFollowTheSameEdgeInBothDirectionsWithoutSnowPenalty()
    {
        for (int cover = 0; cover <= 2; cover++)
        {
            var map = new Map(new MapGeometry(3), null);
            var generator = new FlatGrassMapGenerator(map);
            uint start = map.Position(0, 0);
            var tiles = generator.GetLandscape();
            if (cover > 0) tiles[start].TypeDown = Map.Terrain.Desert2;
            if (cover > 1) tiles[map.MoveUp(start)].TypeUp = Map.Terrain.Desert0;
            map.InitTiles(generator);
            Assert.AreEqual(-cover, map.TrackCover(start, Direction.Right));
            Assert.AreEqual(-cover, map.TrackCover(map.MoveRight(start), Direction.Left));
            Assert.AreEqual(0, map.TrackCover(start, Direction.Left));
            Assert.AreEqual(0, map.SnowCover(start, Direction.Right));
            Assert.AreEqual(255u, Pathfinder.ActualCost(map, start, Direction.Right));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SnowSlowsBothWaysAndPreservesPartialTicksAcrossWrap()
    {
        for (int cover = 0; cover <= 2; cover++)
        {
            var map = new Map(new MapGeometry(3), null);
            var generator = new FlatGrassMapGenerator(map);
            uint start = map.Position(0, 0);
            var tiles = generator.GetLandscape();
            if (cover > 0) tiles[start].TypeDown = Map.Terrain.Snow0;
            if (cover > 1) tiles[map.MoveUp(start)].TypeUp = Map.Terrain.Snow1;
            map.InitTiles(generator);
            uint end = map.MoveRight(start);
            Assert.AreEqual(cover, map.TrackCover(start, Direction.Right));
            Assert.AreEqual(cover, map.SnowCover(start, Direction.Right));
            Assert.AreEqual(cover, map.SnowCover(end, Direction.Left));
            Assert.AreEqual(0, map.SnowCover(start, Direction.Left));
            uint cost = Pathfinder.ActualCost(map, start, Direction.Right);
            Assert.AreEqual(new uint[] { 255, 314, 409 }[cover], cost);
            Assert.AreEqual(cost, Pathfinder.ActualCost(map, end, Direction.Left));
            const ushort from = 65531;
            int ticks = 0;
            for (int i = 0; i < 256; i++)
                ticks += Serf.SnowWalkTicks(unchecked((ushort)(from+i)), unchecked((ushort)(from+i+1)), cover);
            Assert.AreEqual(256 - 48 * cover, ticks);
            Assert.AreEqual(ticks, Serf.SnowWalkTicks(from, 251, cover));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void RouteCostMatchesTheRoundTripOnEveryGrade()
    {
        var (game, _, _) = CreateGame();
        var map = game.Map;
        uint start = map.Position(8, 8);
        uint end = map.MoveRight(start);
        map.SetHeight(start, 4);
        Assert.AreEqual(256, Serf.WalkingDuration(0));
        ReadOnlySpan<int> uphill = [296, 336, 392, 448];
        ReadOnlySpan<int> downhill = [280, 304, 336, 368];
        for (int grade = 1; grade <= 4; grade++)
        {
            map.SetHeight(end, (uint)(4 + grade));
            int up = Serf.WalkingDuration(grade), down = Serf.WalkingDuration(-grade);
            Assert.AreEqual(uphill[grade - 1], up);
            Assert.AreEqual(downhill[grade - 1], down);
            Assert.IsTrue(up > down && up < 2 * Serf.WalkingDuration(0));
            Assert.IsTrue(down > Serf.WalkingDuration(1 - grade));
            uint cost = Pathfinder.ActualCost(map, start, Direction.Right);
            Assert.AreEqual((uint)((up + down) / 2 - 1), cost);
            Assert.AreEqual(cost, Pathfinder.ActualCost(map, end, Direction.Left));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void GentleCornersJoinInBothDirectionsWithoutMovingStraightRoadsOrEndpoints()
    {
        var (game, _, _) = CreateGame();
        var map = game.Map;
        var corner = map.Position(0, 9);
        var left = map.MoveLeft(corner);
        var next = map.MoveDownRight(corner);
        map.SetHeight(corner, 4);
        map.SetHeight(left, 4);
        map.AddPath(left, Direction.Right);
        map.AddPath(corner, Direction.Left);
        map.AddPath(corner, Direction.DownRight);
        map.AddPath(next, Direction.UpLeft);
        foreach (int slope in new[] { 0, 1, -1 })
        {
            map.SetHeight(next, (uint)(map.GetHeight(corner) + slope));
            var incoming = RoadCurve.Between(game, left, Direction.Right);
            var outgoing = RoadCurve.Between(game, corner, Direction.DownRight);
            var back = RoadCurve.Between(game, next, Direction.UpLeft);
            var inset = incoming.Offset(1);
            Assert.IsTrue(inset.X < 0 && inset.Y > 0 && inset.Length() < 3.1f);
            Assert.AreEqual(inset, outgoing.Offset(0));
            Assert.AreEqual(0f, incoming.Offset(.5f).Length());
            Assert.AreEqual(0f, outgoing.Offset(1).Length());
            for (int i = 0; i <= 32; i++)
                Assert.AreEqual(outgoing.Offset(i/32f), back.Offset(1-i/32f));
        }
        game.RoundRoadCorners = false;
        Assert.AreEqual(0f, RoadCurve.Corner(game, corner).Length());
        Assert.AreEqual(default(RoadCurve), RoadCurve.Between(game, left, Direction.Right));
        Assert.AreEqual(default(RoadCurve), RoadCurve.Between(game, corner, Direction.DownRight));
        game.RoundRoadCorners = true;
        uint revision = map.RoadRevision;
        map.DeletePath(corner, Direction.DownRight);
        Assert.AreNotEqual(revision, map.RoadRevision);
        map.AddPath(corner, Direction.Right);
        Assert.AreEqual(0f, RoadCurve.Corner(game, corner).Length());
        map.DeletePath(corner, Direction.Right);
        map.AddPath(corner, Direction.Down);
        var steep = map.MoveDown(corner);
        map.AddPath(steep, Direction.Up);
        map.SetHeight(steep, 8);
        var bend = RoadCurve.Between(game, corner, Direction.Down);
        var delta = new System.Numerics.Vector2(-16, 4);
        float previous = float.NegativeInfinity;
        for (int i = 0; i <= 100; ++i)
        {
            float t = i / 100f;
            float projected = System.Numerics.Vector2.Dot(delta * t + bend.Offset(t), delta);
            Assert.IsTrue(projected > previous, $"Path folds back at {t}");
            previous = projected;
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ReturningFromAnOffRoadJobStartsAtTheActualWorkplace()
    {
        var (game, _, castle) = CreateGame();
        var map = game.Map;
        uint tile = map.MoveRight(castle);
        var next = map.MoveUp(tile);
        Assert.IsTrue(RoadCurve.AtTile(game, tile) > 0);
        foreach (var obj in new[] { Map.Object.Tree0, Map.Object.FelledTree3, Map.Object.FelledTree4,
            Map.Object.FelledPine4, Map.Object.Stub, Map.Object.Field0, Map.Object.FieldExpired, Map.Object.Seeds0 })
        {
            map.SetObject(tile, obj, -1);
            Assert.AreEqual(0, RoadCurve.AtTile(game, tile));
            Assert.AreEqual(default(System.Numerics.Vector2), RoadCurve.Between(game, tile, Direction.Up).Offset(0));
            Assert.AreEqual(default(System.Numerics.Vector2), RoadCurve.Between(game, next, Direction.Down).Offset(1));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleRearRoadClearsTheWallWithoutChangingTheFrontOrTheParallelRoad()
    {
        var (game, _, castle) = CreateGame();
        var map = game.Map;
        uint side = map.MoveRight(castle), rear = map.MoveUpLeft(side);
        var front = RoadCurve.Between(game, side, Direction.Down);
        var parallel = RoadCurve.AtTile(game, map.MoveRight(side));
        map.AddPath(rear, Direction.DownRight);
        map.AddPath(side, Direction.UpLeft);
        map.AddPath(rear, Direction.Up);
        uint turn = map.MoveUp(rear);
        map.AddPath(turn, Direction.Down);
        map.AddPath(turn, Direction.Right);
        map.AddPath(map.MoveRight(turn), Direction.Left);
        var approach = RoadCurve.Between(game, turn, Direction.Down);
        Assert.AreEqual(approach.Start, RoadCurve.Between(game, turn, Direction.Right).Start);
        var bend = RoadCurve.Between(game, rear, Direction.DownRight);
        var reverse = RoadCurve.Between(game, side, Direction.UpLeft);
        Assert.AreEqual(front, RoadCurve.Between(game, side, Direction.Down));
        Assert.AreEqual(parallel, RoadCurve.AtTile(game, map.MoveRight(side)));
        Assert.AreEqual(approach.End, bend.Start);
        Assert.AreEqual(front.Start, bend.End);
        for (int i = 0; i <= 64; ++i)
        {
            float t = i / 64f;
            Assert.AreEqual(bend.At(t), reverse.At(1 - t), .0001f);
            float x = 16 + 16 * t + bend.At(t);
            float back = 32 - 16 * t + approach.At(t);
            Assert.IsTrue(back is >= 42 and <= 48, $"Rear turn at {t}: {back}");
            Assert.IsTrue(x >= 42, $"Rear wall at {t}: {x}");
            Assert.IsTrue(x <= 48, $"Parallel road at {t}: {x}");
            Assert.IsTrue(bend.WalkTangent(Direction.UpLeft, t, 0).Length() < 24);
        }
        map.AddPath(map.MoveRight(rear), Direction.Right);
        Assert.IsTrue(32 - RoadCurve.AtTile(game, rear) >= 17);
        Assert.AreEqual(0, RoadCurve.AtTile(game, turn));
        Assert.AreEqual(front, RoadCurve.Between(game, side, Direction.Down));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(Direction.UpLeft)]
    [DataRow(Direction.Left)]
    public void RoadTurningBehindCastleStaysCloseButClearsTheCorner(Direction exit)
    {
        var (game, _, castle) = CreateGame();
        var map = game.Map;
        uint side = map.MoveRight(castle), rear = map.MoveUpLeft(side);
        var front = RoadCurve.Between(game, side, Direction.Down);
        map.AddPath(side, Direction.UpLeft);
        map.AddPath(rear, Direction.DownRight);
        map.AddPath(rear, exit);
        map.AddPath(map.Move(rear, exit), exit.Reverse());

        var bend = RoadCurve.Between(game, side, Direction.UpLeft);
        var reverse = RoadCurve.Between(game, rear, Direction.DownRight);
        Assert.AreEqual(12, RoadCurve.RecordedCentre(game, rear));
        Assert.AreEqual(front, RoadCurve.Between(game, side, Direction.Down));
        Assert.AreEqual(bend.Offset(1), RoadCurve.Between(game, rear, exit).Offset(0));
        for (int i = 0; i <= 64; ++i)
        {
            float t = i / 64f;
            float x = 32 - 16 * t + bend.At(t);
            Assert.IsTrue(x is >= 44 and <= 48, $"Corner at {t}: {x}");
            Assert.AreEqual(bend.At(t), reverse.At(1 - t), .0001f);
        }
        map.AddPath(map.MoveRight(rear), Direction.Up);
        Assert.IsTrue(32 - RoadCurve.AtTile(game, rear) >= 17);
        Assert.AreEqual(front, RoadCurve.Between(game, side, Direction.Down));
        game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Lumberjack)]
    [DataRow((int)Building.Type.Mill)]
    [DataRow((int)Building.Type.Bowyer)]
    public void CastleWallKeepsItsLaneWhenASmallNeighbourIsBuilt(int kind)
    {
        var (game, player, castle) = CreateGame();
        var map = game.Map;
        uint side = map.MoveRight(castle), rear = map.MoveUpLeft(side), flag = map.MoveDown(side);
        var neighbour = (Building.Type)kind;
        foreach (var direction in new[] { Direction.Down, Direction.UpLeft })
        {
            map.AddPath(side, direction);
            map.AddPath(map.Move(side, direction), direction.Reverse());
        }
        map.AddPath(rear, Direction.Up);
        Assert.IsNotNull(game.PlaceBuilding(map.MoveRight(side), neighbour, player));
        Assert.AreEqual((14 - RoadCurve.Clearance(neighbour, false)) / 2, RoadCurve.RecordedCentre(game, side));
        Assert.AreEqual(28, RoadCurve.RecordedCentre(game, rear));
        Assert.AreEqual(0, RoadCurve.AtTile(game, flag));
        var ground = new PassingGround(game, side, new(32, 0));
        Assert.IsFalse(ground.Allows(new(39, 0)));
        foreach (bool round in new[] { true, false })
        foreach (int grade in new[] { -1, 0, 1 })
        {
            game.RoundRoadCorners = round;
            map.SetHeight(castle, 4);
            map.SetHeight(flag, 4);
            map.SetHeight(rear, 4);
            map.SetHeight(side, (uint)(4 + grade));
            foreach (var d in new[] { Direction.Down, Direction.UpLeft })
            {
                var link = RoadCurve.Between(game, side, d);
                Assert.IsTrue(link.At(0) is >= 13 and <= 15);
                bool back = d == Direction.UpLeft;
                if (!back) Assert.IsTrue(link.At(.5f) is >= 9 and <= 12);
                int endY = back ? -20 : 20;
                for (int i = 0; i <= 64; ++i)
                {
                    float t = i / 64f;
                    float x = 32 - 16 * t + link.At(t);
                    float y = -4 * grade * (1 - t) + endY * t;
                    if (back) Assert.IsTrue(x is >= 45 and <= 48);
                    // The wall itself recedes. Cargo at the inner shoulder must
                    // clear it without lifting the walker in front of a tree.
                    const int turn = RenderBuilding.CastleCorner - 26;
                    float along = Math.Clamp((x - 6 - turn) / (42f - turn), 0, 1);
                    float wall = 8 - along * RenderBuilding.CastleRecess;
                    float foot = y + RenderSerf.PaintedFootDepth;
                    if (y >= -7) Assert.IsTrue(foot - 1 > wall, "Rear cargo behind wall");
                    if (y <= -15) Assert.IsTrue(foot < wall);
                }
            }
        }
        game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AFlagNeverChangesTheCourseOfTheRoadBelowIt()
    {
        foreach (bool round in new[] { false, true })
        {
            var (game, player, castle) = CreateGame();
            game.RoundRoadCorners = round;
            var map = game.Map;
            // Up along the right wall, behind the keep and away to the left.
            uint start = map.MoveDown(map.MoveRight(castle));
            var way = new[] { Direction.Up, Direction.UpLeft, Direction.Up, Direction.Left, Direction.UpLeft, Direction.Left };
            var tiles = new System.Collections.Generic.List<uint> { start };
            foreach (var d in way)
            {
                map.AddPath(tiles[^1], d);
                tiles.Add(map.Move(tiles[^1], d));
                map.AddPath(tiles[^1], d.Reverse());
            }
            RoadCurve[] Course() => System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(
                System.Linq.Enumerable.Range(0, way.Length), i => RoadCurve.Between(game, tiles[i], way[i])));
            var before = Course();
            Assert.IsTrue(System.Linq.Enumerable.Any(before, c => c.Start >= 12));
            for (int i = 1; i < tiles.Count - 1; i++)
            {
                var anchor = RoadCurve.Anchor(game, tiles[i]);
                int recorded = RoadCurve.RecordedCentre(game, tiles[i]);
                var old = map.GetObject(tiles[i]);
                map.SetObject(tiles[i], Map.Object.Flag, 1);
                CollectionAssert.AreEqual(before, Course(), $"Flag on step {i}, round {round}");
                Assert.AreEqual(anchor, RoadCurve.Anchor(game, tiles[i]));
                Assert.AreEqual(before[i].Offset(0), anchor);
                // Saved games and checksums keep the value they always had.
                Assert.AreEqual(0, RoadCurve.RecordedCentre(game, tiles[i]));
                map.SetObject(tiles[i], old, -1);
                Assert.AreEqual(recorded, RoadCurve.RecordedCentre(game, tiles[i]));
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleApproachAndFlagStayPutAndSidePathsClearThePlinthAcrossMapSeam()
    {
        var (game, _, castle) = CreateGame();
        var map = game.Map;
        uint left = map.MoveLeft(castle), right = map.MoveRight(castle);
        Assert.AreEqual(0, RoadCurve.AtTile(game, castle));
        Assert.AreEqual(0, RoadCurve.AtTile(game, map.MoveDownRight(castle)));
        var site = game.GetBuildingAtPosition(castle);
        Assert.IsFalse(site.IsDone);
        var entrance = RoadCurve.Between(game, castle, Direction.DownRight);
        Assert.AreEqual(new System.Numerics.Vector2(0, 6), entrance.Offset(0));
        Assert.AreEqual(default, entrance.Offset(1));
        Assert.IsTrue(RoadCurve.Between(game, map.MoveUpLeft(right), Direction.DownRight).At(.5f) >= 12);
        Assert.IsTrue(RoadCurve.AtTile(game, left) < 0);
        Assert.IsTrue(RoadCurve.AtTile(game, right) is >= 13 and <= 15);
        // A second road one tile to the right needs room for two carriers.
        Assert.IsTrue(32 + RoadCurve.AtTile(game,map.MoveRight(right)) - RoadCurve.AtTile(game,right) >= 17);
        Assert.IsTrue(RoadCurve.Between(game, right, Direction.DownRight).At(.5f) >= 10);
        var approach = RoadCurve.Between(game, right, Direction.Down);
        Assert.IsTrue(approach.At(.5f) is >= 10 and <= 12);
        for (int i = 0; i <= 32; ++i)
        {
            var tangent = approach.WalkTangent(Direction.Up,i/32f,0);
            Assert.IsTrue(tangent.X > 0 && tangent.Length() < 47);
        }
        foreach (uint tile in new[] { left, right })
        foreach (Direction direction in DirectionCycleCW.CreateDefault())
        {
            var other = map.Move(tile, direction);
            var curve = RoadCurve.Between(game, tile, direction);
            var reverse = RoadCurve.Between(game, other, direction.Reverse());
            Assert.AreEqual((float)RoadCurve.AtTile(game, tile), curve.At(0));
            Assert.AreEqual((float)RoadCurve.AtTile(game, other), curve.At(1));
            for (int i = 0; i <= 32; i++)
                Assert.AreEqual(curve.At(i / 32f), reverse.At(1 - i / 32f), .0001f);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BulgesKeepWalkersClearOfWideFoundationsAndRespectSlope()
    {
        foreach (var type in new[] { Building.Type.TrainingArena, Building.Type.Fortress, Building.Type.Sawmill,
            Building.Type.Farm, Building.Type.Stock, Building.Type.PigFarm })
        {
            var (game, player, _) = CreateGame();
            var map = game.Map;
            var center = map.Position(0, 4);
            Assert.IsNotNull(game.PlaceBuilding(center, type, player), type.ToString());
            uint side = map.MoveRight(center);
            var curve = RoadCurve.Between(game, side, Direction.Down);
            Assert.IsTrue(curve.Start > 0 && curve.Bow > 0, type.ToString());
            Assert.AreEqual(0f, curve.End);
            Assert.AreEqual(20, curve.Drop);
            Assert.IsTrue(32 - 16 * .35f + curve.At(.35f) >= 31, type.ToString());
            map.SetHeight(side, map.GetHeight(side) + 1);
            curve = RoadCurve.Between(game, side, Direction.Down);
            Assert.AreEqual(24, curve.Drop);
            Assert.AreEqual(24, RoadCurve.Between(game, map.MoveDown(side), Direction.Up).Drop);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SideRoadAtTheArenaUsesTheProjectedInsideOnBothApproaches()
    {
        foreach (bool arena in new[] { false, true })
        foreach (bool round in new[] { false, true })
        {
            var (game, player, _) = CreateGame();
            game.RoundRoadCorners = round;
            var map = game.Map;
            var center = map.Position(0, 4);
            if (arena) Assert.IsNotNull(game.PlaceBuilding(center, Building.Type.TrainingArena, player));
            uint side = map.MoveRight(center);
            foreach (var d in new[] { Direction.Down, Direction.Right })
            {
                map.AddPath(side, d);
                map.AddPath(map.Move(side, d), d.Reverse());
            }
            // The following elbow turns the other way. Only the two
            // incident halves may determine this post's passing side.
            map.AddPath(map.MoveRight(side), Direction.Up);
            var inside = RoadCurve.PassingInside(game, side);
            Assert.IsTrue(inside.Length() > .99f);
            foreach (var d in new[] { Direction.Down, Direction.Right })
            {
                var lanes = new PassingLanes();
                var curve = RoadCurve.Between(game, side, d);
                var post = curve.Offset(0);
                for (int frame = 64; frame >= 0; frame--)
                {
                    float t = frame / 64f;
                    var pos = default(RoadCurve).WalkTangent(d, t, 0) * t + curve.Offset(t);
                    lanes.Clear();
                    lanes.Add(1, post.X, post.Y, PassingLanes.Stationary, postTile: side);
                    lanes.Add(2, pos.X, pos.Y, 4, curve.WalkTangent(d.Reverse(), t, 0));
                    lanes.Resolve((uint)(300 - 4 * frame), game);
                    Assert.IsTrue((pos + lanes.Offset(2) - post).Length() > 4.6f);
                }
                Assert.IsTrue(System.Numerics.Vector2.Dot(lanes.Offset(2), inside) is > 4.6f and < 4.7f);
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SideRoadsSkirtSmallBuildingsOnBothSidesEvenWithoutDecorativeRounding()
    {
        for (int i = 1; i < Building.ConstructionInfos.Length; ++i)
        {
            var type = (Building.Type)i;
            if (!Building.IsAvailable(type) || type == Building.Type.Castle || Game.IsSeaHouse(type)) continue;
            var (game, player, _) = CreateGame();
            var map = game.Map;
            uint pos = map.Position(0, 4);
            Assert.IsNotNull(game.PlaceBuilding(pos, type, player));
            foreach (bool round in new[] { false, true })
            foreach (bool right in new[] { false, true })
            {
                game.RoundRoadCorners = round;
                uint side = right ? map.MoveRight(pos) : map.MoveLeft(pos);
                Direction dir = right ? Direction.Down : Direction.DownRight;
                uint front = map.Move(side, dir);
                var arc = RoadCurve.Between(game, side, dir);
                int sign = right ? 1 : -1;
                Assert.IsTrue(arc.Bow * sign > 0, type.ToString());
                if (type == Building.Type.Hut)
                    Assert.IsTrue(24 + sign * arc.At(.5f) >= 30);
                var reverse = RoadCurve.Between(game, front, dir.Reverse());
                for (int j = 0; j <= 16; j++)
                    Assert.AreEqual(arc.At(j / 16f), reverse.At(1 - j / 16f), .0001f);
                Assert.AreEqual(default, arc.Offset(1));
                Assert.AreEqual(arc.Offset(1), RoadCurve.Between(game, front, Direction.Right).Offset(0));
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void EveryEntranceAndScaffoldKeepsTheFrontRoadClearAcrossGrades()
    {
        for (int i = 1; i < Building.ConstructionInfos.Length; ++i)
        {
            var type = (Building.Type)i;
            if (!Building.IsAvailable(type) || Game.IsSeaHouse(type)) continue;
            var (game, player, castle) = CreateGame();
            var pos = type == Building.Type.Castle ? castle : game.Map.Position(0, 4);
            if (pos != castle) Assert.IsNotNull(game.PlaceBuilding(pos, type, player));
            var site = game.GetBuildingAtPosition(pos);
            CheckApproach(false);
            for (int step = 0; step < 1500 && !site.IsDone; ++step) site.BuildProgress();
            Assert.IsTrue(site.IsDone, type.ToString());
            CheckApproach(true);

            void CheckApproach(bool done)
            {
                var map = game.Map;
                uint flag = map.MoveDownRight(pos);
                uint left = map.MoveDown(pos);
                map.SetHeight(pos, 4);
                map.SetHeight(left, 4);
                var local = done ? RoadCurve.PaintedDoor(type) : default;
                for (int grade = -4; grade <= 4; grade++)
                {
                    map.SetHeight(flag, (uint)(4 + grade));
                    int drop = 20 - grade * 4;
                    var door = RoadCurve.Entrance(site);
                    int oldLength = (16 - local.X) * (16 - local.X) + (drop - local.Y) * (drop - local.Y);
                    int length = (16 - door.X) * (16 - door.X) + (drop - door.Y) * (drop - door.Y);
                    Assert.AreEqual(Math.Min(RoadCurve.FoundationY(type), drop - 10), door.Y - local.Y, type.ToString());
                    Assert.IsTrue(length > 0, type.ToString());
                    if (drop >= 10)
                        Assert.IsTrue(length <= oldLength && (grade != 0 || length < oldLength), type.ToString());
                    var road = RoadCurve.Between(game, pos, Direction.DownRight);
                    var reverse = RoadCurve.Between(game, flag, Direction.UpLeft);
                    Assert.IsTrue(road.Doorway && reverse.Doorway);
                    Assert.AreEqual(drop, road.Drop);
                    var threshold = new System.Numerics.Vector2(door.X, door.Y);
                    for (int step = 0; step <= 8; ++step)
                    {
                        float t = step / 8f;
                        Assert.AreEqual(threshold * (1 - t), road.Offset(t), type.ToString());
                        Assert.AreEqual(road.Offset(t), reverse.Offset(1 - t));
                    }
                }
                map.SetHeight(flag, 4);
                // The opposite slope can bury the left end even when the flag is level.
                for (int grade = 1; grade <= 4; ++grade)
                {
                    map.SetHeight(left, (uint)(4 + grade));
                    var door = RoadCurve.Entrance(site);
                    int baseEdge = door.Y - local.Y + 7;
                    Assert.IsTrue(baseEdge + 3 <= 20 - 4 * grade, type.ToString());
                }
                map.SetHeight(left, 4);
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void DeerStartUnderMatureCoverAndRecheckTheClearing()
    {
        var (game, _, _) = CreateGame();
        var map = game.Map;
        uint tree = map.Position(0, 12);
        Assert.IsNull(DeerTrail.Find(map, tree, 0));
        map.SetObject(tree, Map.Object.Pine7, -1);
        var trail = new DeerTrail(tree, Direction.Left);
        Assert.AreEqual(trail, DeerTrail.Find(map, tree, (int)Direction.Left));
        uint end = map.MoveLeft(map.MoveLeft(map.MoveLeft(tree)));
        Assert.AreEqual(tree, trail.Exit(map, end));
        uint cover = map.MoveLeft(end);
        map.SetObject(cover, Map.Object.Tree0, -1);
        Assert.AreEqual(cover, trail.Exit(map, end));
        map.SetObject(cover, Map.Object.Stub, -1);
        Assert.AreEqual(tree, trail.Exit(map, end));
        map.SetObject(tree, Map.Object.Stub, -1);
        Assert.IsFalse(trail.Clear(map, true));
        Assert.IsTrue(trail.Clear(map, false));
        map.SetObject(map.MoveLeft(tree), Map.Object.Stone0, -1);
        Assert.IsFalse(trail.Clear(map, false));
        Assert.IsTrue(trail.Clear(map, false, 1));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ForestRunNeedsCoverAndStopsWhenATreeDisappears()
    {
        var (game, _, _) = CreateGame();
        var map = game.Map;
        uint tile = map.Position(0, 12);
        Assert.IsNull(ForestRun.Find(map, tile, 0));
        map.SetObject(map.MoveLeft(tile), Map.Object.Pine7, -1);
        map.SetObject(map.MoveRight(tile), Map.Object.Tree0, -1);
        Assert.IsNull(ForestRun.Find(map, tile, 0));
        map.SetObject(map.MoveDown(tile), Map.Object.Tree0, -1);
        map.SetObject(map.MoveUp(tile), Map.Object.Tree0, -1);
        map.SetObject(map.MoveUpLeft(tile), Map.Object.Tree0, -1);
        Assert.AreEqual(new ForestRun(tile, Direction.Right), ForestRun.Find(map, tile, 0));
        map.SetObject(map.MoveLeft(tile), Map.Object.Stub, -1);
        Assert.IsFalse(new ForestRun(tile, Direction.Right).Clear(map));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ShallowTurnsFollowTheFeetOnBothSidesOfTheCorner()
    {
        var (game, _, _) = CreateGame();
        var map = game.Map;
        var tile = map.Position(12, 12);
        foreach (var heading in DirectionCycleCW.CreateDefault())
        foreach (int side in new[] { 1, 5 })
        {
            var next = (Direction)(((int)heading + side) % 6);
            var exit = map.Move(tile, next);
            var from = map.Move(tile, heading.Reverse());
            map.AddPath(from, heading);
            map.AddPath(tile, heading.Reverse());
            map.AddPath(tile, next);
            map.AddPath(exit, next.Reverse());
            foreach (bool rounded in new[] { false, true })
            {
                game.RoundRoadCorners = rounded;
                Check(tile, heading, .08f);
                Check(exit, next, .94f);
            }
            map.DeletePath(from, heading);
            map.DeletePath(tile, heading.Reverse());
            map.DeletePath(tile, next);
            map.DeletePath(exit, next.Reverse());
        }

        void Check(uint at, Direction direction, float t)
        {
            var curve = RoadCurve.Between(game, at, direction.Reverse());
            var feet = curve.WalkTangent(direction, t, 0);
            Assert.AreEqual(feet, curve.FacingAhead(game, at, direction, t, 0, feet, false));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PreviewOnlyTurnsIntoAnOpenUnambiguousRoad()
    {
        var (game, _, _) = CreateGame();
        var map = game.Map;
        var tile = map.Position(12, 12);
        var exit = map.MoveDown(tile);
        map.AddPath(tile, Direction.Left);
        map.AddPath(tile, Direction.Down);
        map.AddPath(exit, Direction.Up);
        map.AddPath(map.MoveLeft(tile), Direction.Right);
        foreach (bool rounded in new[] { false, true })
        {
            game.RoundRoadCorners = rounded;
            var curve = RoadCurve.Between(game, tile, Direction.Left);
            var currentFacing = curve.WalkTangent(Direction.Right, .08f, 0);
            System.Numerics.Vector2 Preview(float t) =>
                curve.FacingAhead(game, tile, Direction.Right, t, 0, currentFacing, false);
            Assert.AreEqual(currentFacing, Preview(.5f));
            Assert.IsTrue(Preview(.08f).X < 0);
            var onward = RoadCurve.Between(game, exit, Direction.Up);
            Assert.AreEqual(Preview(0), onward.FacingAhead(game, exit, Direction.Down, 1, 0,
                onward.WalkTangent(Direction.Down, 1, 0), false));
            map.SetSerfIndex(exit, 123);
            Assert.AreEqual(currentFacing, Preview(.08f));
            map.SetSerfIndex(exit, 0);
            Assert.IsTrue(Preview(.08f).X < 0);
            map.AddPath(tile, Direction.Right);
            Assert.AreEqual(currentFacing, Preview(.08f));
            map.DeletePath(tile, Direction.Right);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PassAlongWallChoosesTheOpenSide()
    {
        var (game, player, _) = CreateGame();
        try
        {
            var map = game.Map;
            var site = map.Position(0,4);
            Assert.IsNotNull(game.PlaceBuilding(site, Building.Type.Fortress, player));
            uint tile = map.MoveDownRight(site);
            var lanes = new PassingLanes();
            for (int i = -28; i <= 28; ++i)
            {
                lanes.Clear();
                lanes.Add(1,0,0,PassingLanes.Stationary,postTile:tile);
                lanes.Add(2,i*.5f,0,4,System.Numerics.Vector2.UnitX,-1);
                lanes.Resolve((uint)(200 + i*4),game);
                Assert.IsTrue(lanes.Offset(2).Y >= 0, $"wall {i} {lanes.Offset(2)}");
                if (i == 0) Assert.IsTrue(lanes.Offset(2).Y >= 4.6f);
            }
        }
        finally { game.Close(); }
    }

    static (Game, Player, uint) CreateGame()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        var player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.InitKnights();
        uint castle = map.Position(0, 0);
        Assert.IsTrue(game.BuildCastle(castle, player));
        return (game, player, castle);
    }
}
