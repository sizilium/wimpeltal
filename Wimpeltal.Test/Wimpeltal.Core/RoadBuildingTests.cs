using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    /// <summary>
    /// Map generator that produces flat grass without any map objects.
    /// This gives the tests a fully predictable landscape.
    /// </summary>
    internal class FlatGrassMapGenerator : MapGenerator
    {
        readonly Map.LandscapeTile[] tiles;

        public FlatGrassMapGenerator(Map map)
        {
            int tileCount = (int)map.Geometry.TileCount;

            tiles = new Map.LandscapeTile[tileCount];

            for (int i = 0; i < tileCount; ++i)
            {
                tiles[i] = new Map.LandscapeTile(null, i)
                {
                    TypeUp = Map.Terrain.Grass1,
                    TypeDown = Map.Terrain.Grass1
                };
            }
        }

        public override void Generate() { }
        public override uint GetHeight(uint position) => 0u;
        public override Map.Terrain GetTypeUp(uint position) => Map.Terrain.Grass1;
        public override Map.Terrain GetTypeDown(uint position) => Map.Terrain.Grass1;
        public override Map.Object GetObject(uint position) => Map.Object.None;
        public override Map.Minerals GetResourceType(uint position) => Map.Minerals.None;
        public override int GetResourceAmount(uint position) => 0;
        public override Map.LandscapeTile[] GetLandscape() => tiles;
    }

    /// <summary>
    /// Tests for ending a road on an existing road by placing a flag there
    /// which splits the existing road. This was possible in the original game.
    /// </summary>
    [TestClass]
    public class RoadBuildingTests
    {
        const uint PlayerIndex = 0u;
        const uint OtherPlayerIndex = 1u;

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void UndoingAndRedrawingSlopedStepsPreservesTheReconstructedRoadCost()
        {
            var map = CreateMapWithRoad();
            uint start = map.Position(8, 10);
            map.SetHeight(map.Position(10, 10), 3);
            var road = new Road();
            road.Start(start);
            Assert.IsFalse(road.Undo(map));
            road.Extend(map, Direction.Right);
            var first = road.Cost;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                road.Extend(map, Direction.Right);
                road.Extend(map, Direction.Right);
                Assert.IsTrue(road.Undo(map));
                Assert.IsTrue(road.Undo(map));
                Assert.AreEqual(first, road.Cost);
            }
            while (road.Length < 6) road.Extend(map, Direction.Right);
            Assert.AreEqual(Road.CreateRoadFromMapPath(map, start, Direction.Right).Cost, road.Cost);
            Assert.AreEqual(6 * 255u + 6 * 32u + 2 * 12u, road.Cost);
            while (road.Undo(map)) { }
            Assert.AreEqual(0u, road.Cost);
            Assert.AreEqual(0u, Road.CreateBuildingRoad(map, start).Cost);
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void EqualLengthMountainRoutesPreferAnEvenClimbInBothDirections()
        {
            var map = CreateMapWithRoad();
            uint start = map.Position(8, 16), end = map.Position(10, 17);
            uint gradual = map.MoveRight(start), steep = map.MoveDownRight(start);
            map.SetHeight(end, 4);
            foreach (var (gentleTile, steepTile) in new[] { (gradual, steep), (steep, gradual) })
            {
                map.SetHeight(gentleTile, 2);
                map.SetHeight(steepTile, 1);
                foreach (var (from, to) in new[] { (start, end), (end, start) })
                {
                    var road = Pathfinder.FindShortestPath(map, from, to, maxLength: 2);
                    Assert.IsTrue(road.Valid);
                    Assert.AreEqual(2 * (255u + 2 * 32u), road.Cost);
                    Assert.AreEqual(gentleTile, map.Move(from, road.Directions.Last()));
                }
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void LinkPreferenceIsLocalToEachCandidateAndDoesNotUnderflow()
        {
            long[] scores = [AI.LinkScore(600, 1000, true), AI.LinkScore(0, 510, false),
                AI.LinkScore(0, 3000, false), AI.LinkScore(700, 1100, true)];
            Assert.AreEqual(510L, scores.Min());
            Assert.AreEqual(510L, scores.Reverse().Min());
            Assert.IsTrue(scores[0] < scores[3]);
            Assert.IsTrue(AI.LinkScore(0, 510, true) < 0);
            Assert.IsTrue(AI.LinkScore(uint.MaxValue - 1, 510, false) > uint.MaxValue);
        }

        /// <summary>
        /// Creates a flat map that is owned by the player and holds a single
        /// straight road running east along row 10 between two flags. The flags
        /// are far enough apart to leave flag-able positions in between.
        /// </summary>
        static Map CreateMapWithRoad()
        {
            var map = new Map(new MapGeometry(3), null);

            map.InitTiles(new FlatGrassMapGenerator(map));

            for (uint y = 5; y <= 20; ++y)
            {
                for (uint x = 5; x <= 20; ++x)
                {
                    map.SetOwner(map.Position(x, y), PlayerIndex);
                }
            }

            // Flags at both ends of the existing road.
            map.SetObject(map.Position(8, 10), Map.Object.Flag, 1);
            map.SetObject(map.Position(14, 10), Map.Object.Flag, 2);

            // Paths in between, connecting both flags.
            for (uint x = 8; x < 14; ++x)
            {
                map.AddPath(map.Position(x, 10), Direction.Right);
                map.AddPath(map.Position(x + 1, 10), Direction.Left);
            }

            return map;
        }

        /// <summary>
        /// A position in the middle of the existing road, far enough away
        /// from the flags at both ends to allow a flag there.
        /// </summary>
        static uint RoadPosition(Map map) => map.Position(11, 10);

        /// <summary>
        /// The clear position a road under construction would come from.
        /// Moving up from here leads onto the existing road.
        /// </summary>
        static uint ApproachPosition(Map map) => map.MoveDown(RoadPosition(map));

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void DemolishingMiddleFlagJoinsBothRoadsInTravelOrder()
        {
            var terrain = new Map(new MapGeometry(3), null);
            terrain.InitTiles(new FlatGrassMapGenerator(terrain));
            foreach (uint position in terrain.Geometry)
                terrain.SetOwner(position, PlayerIndex);

            var game = new Game(terrain);
            var map = game.Map;
            var player = game.InsertPlayer(0, 0, 0);
            game.CreateFlag(0);
            var start = AddFlag(6, 10);
            var middle = AddFlag(10, 10);
            var end = AddFlag(12, 14);

            var first = Enumerable.Repeat(Direction.Right, 4).ToArray();
            var second = Enumerable.Repeat(Direction.Right, 2).Concat(Enumerable.Repeat(Direction.Down, 4)).ToArray();
            Connect(start, middle, first);
            Connect(middle, end, second);

            Assert.IsTrue(game.DemolishFlag(middle.Position, player));
            var merged = start.GetRoad(Direction.Right);
            Assert.AreSame(merged, end.GetRoad(Direction.Up));
            Assert.AreEqual(2550u, merged.Cost);
            var fromStart = merged.StartPosition == start.Position ? merged : merged.Reverse(map);
            Assert.AreEqual(end.Position, fromStart.EndPosition);
            CollectionAssert.AreEqual(first.Concat(second).ToArray(), fromStart.Directions.Reverse().ToArray());

            Flag AddFlag(uint x, uint y)
            {
                uint position = map.Position(x, y);
                Assert.IsTrue(game.PlaceFlag(position, player));
                return game.GetFlagAtPosition(position);
            }

            void Connect(Flag from, Flag to, Direction[] directions)
            {
                var road = new Road();
                road.Start(from.Position);
                foreach (var direction in directions)
                {
                    uint position = road.EndPosition;
                    map.AddPath(position, direction);
                    road.Extend(map, direction);
                    map.AddPath(road.EndPosition, direction.Reverse());
                }
                from.LinkWithFlag(to, false, directions[^1].Reverse(), directions[0], road);
            }
        }

        [TestMethod]
        public void ShortestPathUsesTheMapSeamAndHonoursItsLengthLimit()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            foreach (uint position in map.Geometry)
                map.SetOwner(position, PlayerIndex);

            uint start = map.Position(0, 0);
            uint end = map.Position(30, 33);
            Assert.AreEqual(33, map.Distance(start, end));
            Assert.IsFalse(Pathfinder.FindShortestPath(map, start, end, maxLength: 32).Valid);
            var road = Pathfinder.FindShortestPath(map, start, end, maxLength: 33);
            Assert.IsTrue(road.Valid);
            Assert.AreEqual(33u, road.Length);
            Assert.AreEqual(end, road.EndPosition);
        }

        [TestMethod]
        public void ShortestRoadReturnsTheDepartureDirectionOnABend()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var from = new Flag(null, 1) { Position = map.Position(10, 10) };
            var to = new Flag(null, 2) { Position = map.Position(12, 12) };
            var road = new Road();
            road.Start(from.Position);
            foreach (var direction in new[] { Direction.Right, Direction.Right, Direction.Down, Direction.Down })
            {
                road.Extend(map, direction);
            }

            from.LinkWithFlag(to, false, Direction.Up, Direction.Right, road);
            CollectionAssert.AreEqual(new[] { Direction.Right }, Pathfinder.FindShortestRoad(map, from, to, out uint cost));
            Assert.AreEqual(road.Cost, cost);
        }

        [TestMethod]
        public void RoadOnExistingRoad_ShouldBeAllowedAsRoadEnd()
        {
            var map = CreateMapWithRoad();

            Assert.IsTrue(map.CanRoadEndOnExistingRoad(ApproachPosition(map), Direction.Up, PlayerIndex),
                "A road should be allowed to end on an existing road by placing a flag there.");
        }

        [TestMethod]
        public void RoadOnExistingRoad_ShouldNotBeAllowedAsPassThrough()
        {
            var map = CreateMapWithRoad();
            var approachPosition = ApproachPosition(map);

            // Only the destination of a road may have a flag (see Game.CanBuildRoad),
            // so a road must never run across an existing road. This is what keeps
            // the road network consistent and it must stay rejected.
            Assert.IsFalse(map.IsRoadSegmentValid(approachPosition, Direction.Up, false),
                "A road must never pass through an existing road.");
            Assert.IsFalse(map.IsRoadSegmentValid(approachPosition, Direction.Up, true),
                "A road must never pass through an existing road.");
        }

        [TestMethod]
        public void RoadNextToExistingFlag_ShouldNotBeAllowedAsRoadEnd()
        {
            var map = CreateMapWithRoad();

            // This position is part of the road as well but it is a direct
            // neighbor of the flag at the start of the existing road.
            var positionNextToFlag = map.Position(9, 10);

            Assert.IsTrue(map.Paths(positionNextToFlag) != 0, "Test setup is broken.");
            Assert.IsFalse(map.CanRoadEndOnExistingRoad(map.MoveDown(positionNextToFlag), Direction.Up, PlayerIndex),
                "A flag must not be built next to an existing flag.");
        }

        [TestMethod]
        public void RoadWithObject_ShouldNotBeAllowedAsRoadEnd()
        {
            var map = CreateMapWithRoad();

            map.SetObject(RoadPosition(map), Map.Object.Tree0, -1);

            Assert.IsFalse(map.CanRoadEndOnExistingRoad(ApproachPosition(map), Direction.Up, PlayerIndex),
                "A flag must not be built where the land is not clear.");
        }

        [TestMethod]
        public void RoadOnForeignLand_ShouldNotBeAllowedAsRoadEnd()
        {
            var map = CreateMapWithRoad();

            map.SetOwner(RoadPosition(map), OtherPlayerIndex);

            Assert.IsFalse(map.CanRoadEndOnExistingRoad(ApproachPosition(map), Direction.Up, PlayerIndex),
                "A flag must not be built on foreign land.");
        }

        [TestMethod]
        public void RoadOnUnownedLand_ShouldNotBeAllowedAsRoadEnd()
        {
            var map = CreateMapWithRoad();

            map.DeleteOwner(RoadPosition(map));

            Assert.IsFalse(map.CanRoadEndOnExistingRoad(ApproachPosition(map), Direction.Up, PlayerIndex),
                "A flag must not be built on unowned land.");
        }

        [TestMethod]
        public void RoadStartingOnForeignLand_ShouldNotBeAllowedAsRoadEnd()
        {
            var map = CreateMapWithRoad();

            map.SetOwner(ApproachPosition(map), OtherPlayerIndex);

            Assert.IsFalse(map.CanRoadEndOnExistingRoad(ApproachPosition(map), Direction.Up, PlayerIndex),
                "A road must be built on the player's own land.");
        }

        [TestMethod]
        public void PositionWithoutRoad_ShouldNotBeHandled()
        {
            var map = CreateMapWithRoad();

            // A clear position is covered by IsRoadSegmentValid, not by this rule.
            var clearPosition = map.Position(11, 15);

            Assert.AreEqual(0u, map.Paths(clearPosition), "Test setup is broken.");
            Assert.IsFalse(map.CanRoadEndOnExistingRoad(map.MoveDown(clearPosition), Direction.Up, PlayerIndex),
                "Positions without a road are not handled by this rule.");
            Assert.IsTrue(map.IsRoadSegmentValid(map.MoveDown(clearPosition), Direction.Up, true),
                "Clear positions should still be valid road segments.");
        }

        [TestMethod]
        public void ExistingFlagOnRoad_ShouldNotBeHandled()
        {
            var map = CreateMapWithRoad();

            // Connecting to an existing flag is covered by IsRoadSegmentValid,
            // no new flag is needed there.
            var flagPosition = map.Position(8, 10);

            Assert.IsFalse(map.CanRoadEndOnExistingRoad(map.MoveDown(flagPosition), Direction.Up, PlayerIndex),
                "Existing flags are not handled by this rule.");
            Assert.IsTrue(map.IsRoadSegmentValid(map.MoveDown(flagPosition), Direction.Up, true),
                "Connecting to an existing flag should still be a valid road segment.");
        }

        [TestMethod]
        public void ExistingRoad_ShouldBeAValidFlagPosition()
        {
            var map = CreateMapWithRoad();

            // Building the flag will split the existing road (see Game.BuildFlag).
            Assert.IsTrue(map.CanBuildFlag(RoadPosition(map), PlayerIndex),
                "A flag should be buildable on an existing road.");
        }

        [TestMethod]
        public void Pathfinder_ShouldFindRoadEndingOnExistingRoad()
        {
            var map = CreateMapWithRoad();

            // The double click during road construction routes through the
            // pathfinder (see Viewport.HandleDoubleClick), so it has to be
            // able to reach a position on an existing road.
            var road = Pathfinder.FindShortestPath(map, ApproachPosition(map), RoadPosition(map), null, int.MaxValue, true);

            Assert.AreEqual(1u, road.Length, "The pathfinder should reach a position on an existing road.");
        }
    }
}
