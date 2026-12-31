using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class BoatMooringTests
{
    [TestMethod]
    public void BoatFollowsBothHalvesOfEveryTurnAcrossTheMapSeam()
    {
        for (var entry = Direction.Right; entry <= Direction.Up; entry++)
        foreach (int turn in new[] { -2, -1, 1, 2 })
        {
            var game = new Game(new Map(new MapGeometry(3), null));
            var map = game.Map;
            var generator = new FlatGrassMapGenerator(map);
            var tiles = generator.GetLandscape();
            foreach (var p in map.Geometry) tiles[p].TypeUp = tiles[p].TypeDown = Map.Terrain.Water2;
            map.InitTiles(generator);
            try
            {
                var exit = entry.Turn(turn);
                uint middle = map.Position(0, 0), start = map.Move(middle, entry.Reverse()), end = map.Move(middle, exit);
                map.AddPath(start, entry);
                map.AddPath(middle, entry.Reverse());
                map.AddPath(middle, exit);
                map.AddPath(end, exit.Reverse());
                var incoming = default(RoadCurve).WalkTangent(entry, 0, 0);
                var outgoing = default(RoadCurve).WalkTangent(exit, 0, 0);
                var paint = RoadCurve.Waterway(game, start, entry);
                Assert.AreNotEqual(Vector2.Zero, paint.EndInset);
                var join = SkiffPose.Sail(game, middle, entry, 0);
                var next = SkiffPose.Sail(game, end, exit, 1);
                Assert.AreEqual(join.Position, outgoing + next.Position);
                Assert.AreEqual(join.Tangent, next.Tangent);
                Assert.AreEqual((incoming + outgoing) / 2, join.Tangent);
                var lanes = new SkiffLanes();
                for (int i = 0; i <= 64; i++)
                {
                    float t = i / 64f;
                    var boat = SkiffPose.Sail(game, middle, entry, t);
                    var reverse = SkiffPose.Sail(game, start, entry.Reverse(), 1 - t);
                    Assert.AreEqual(paint.Offset(1 - t) - incoming * t, boat.Position);
                    Assert.AreEqual(boat.Position, reverse.Position - incoming);
                    Assert.AreEqual(boat.Tangent, -reverse.Tangent);
                    var other = SkiffPose.Sail(game, middle, exit.Reverse(), t);
                    lanes.Clear();
                    lanes.Add(1, boat.Position, entry, 1, boat.Tangent);
                    lanes.Add(2, other.Position, exit.Reverse(), 1, other.Tangent);
                    lanes.Resolve();
                    var gap = boat.Position + lanes.Offset(1) - other.Position - lanes.Offset(2);
                    Assert.IsTrue(gap.Length() >= 16, $"Entry {entry}, turn {turn}, sample {i}, gap {gap.Length()}");
                }
                map.SetObject(start, Map.Object.Flag, 1);
                Assert.AreEqual(SkiffPose.Landing(entry), SkiffPose.Sail(game, start, entry.Reverse(), 0).Position);
                Assert.AreEqual(SkiffPose.Landing(entry) - incoming, SkiffPose.Sail(game, middle, entry, 1).Position);
                Assert.AreEqual(join, SkiffPose.Sail(game, middle, entry, 0));
                game.RoundRoadCorners = false;
                Assert.AreEqual(default, RoadCurve.Waterway(game, start, entry));
                Assert.AreEqual(Vector2.Zero, SkiffPose.Sail(game, middle, entry, 0).Position);
            }
            finally { game.Close(); }
        }
    }

    [TestMethod]
    public void PassingBoatClearsTheMooredHullFromEitherDirection()
    {
        for (var shore = Direction.Right; shore <= Direction.Up; ++shore)
        foreach (var turn in new[] { -2, -1, 1, 2 })
        {
            var lanes = new SkiffLanes();
            var berth = default(RoadCurve).WalkTangent(shore, 0, 0) - SkiffPose.Landing(shore);
            var heading = shore.Turn(turn);
            var course = default(RoadCurve).WalkTangent(heading, 0, 0);
            for (int i = -40; i <= 40; ++i)
            {
                var feet = course * (i / 20f);
                lanes.Clear();
                lanes.Add(1, berth, shore.Reverse(), 0);
                lanes.Add(2, feet, heading, 1);
                lanes.Resolve();
                Assert.AreEqual(Vector2.Zero, lanes.Offset(1));
                var gap = feet + lanes.Offset(2) - berth;
                Assert.IsTrue(gap.Length() >= 16, $"Berth {shore}, course {heading}, frame {i}, gap {gap.Length()}");
            }
        }
    }

    // Two perpendicular routes, each with a dock just one step from the crossing.
    // The other ends have land connections to the castle on the eastern shore.
    static OnlineMatch Lake(bool bend, bool narrow = false)
    {
        var match = OnlineMatch.Create(0, "8667715887436237", null, null, ruleset: 56);
        var map = match.Game.Map;
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        void Fill(uint tile)
        {
            uint back = map.MoveUpLeft(tile);
            tiles[tile].TypeUp = tiles[tile].TypeDown = Map.Terrain.Water2;
            tiles[back].TypeUp = tiles[back].TypeDown = Map.Terrain.Water2;
            tiles[map.MoveLeft(tile)].TypeDown = tiles[map.MoveUp(tile)].TypeUp = Map.Terrain.Water2;
        }
        for (uint i = 0; i <= 2; i++)
        {
            Fill(narrow ? map.Position(21, 17 - i) : map.Position(21 + i, 17));
            Fill(map.Position(21, 17 + i));
        }
        if (bend) Fill(map.Position(22, 18));
        map.InitTiles(generator);
        map.SetFishHabitat([], stock: false);
        Assert.IsTrue(match.Apply(0, [1, map.Position(26, 16)]));
        foreach (uint tile in map.Geometry) map.SetOwner(tile, 0);
        uint east = map.Position(narrow ? 22u : 24u, 17);
        foreach (uint dock in new[] { map.Position(20, 17), east, map.Position(21, narrow ? 14u : 16u), map.Position(21, 20) })
            Assert.IsTrue(match.Apply(0, [3, dock]));
        uint origin = map.Position(27, 17);
        Assert.IsTrue(match.Apply(0, narrow ? [4, origin, 0, 3, 3, 3, 3, 3] : [4, origin, 0, 3, 3, 3]));
        Assert.IsTrue(match.Apply(0, narrow ? [4, east, 0, 1, 2, 2, 3, 3] : [4, east, 0, 2, 2, 2, 3, 3, 3]));
        uint west = map.Position(20, 17);
        Assert.IsTrue(match.Apply(0, narrow ? [4, west, 0, 0, 0] :
            bend ? [4, west, 0, 0, 1, 5, 0, 0] : [4, west, 0, 0, 0, 0, 0]));
        return match;
    }

    [TestMethod]
    public void CrossingKeepsBothCurvesSeparateAndCarriesBothLoads()
    {
        var match = Lake(bend: true);
        var game = match.Game;
        try
        {
            var map = game.Map;
            uint west = map.Position(20, 17), center = map.MoveRight(west), north = map.MoveUp(center);
            var before = RoadCurve.Waterway(game, west, Direction.Right);
            Assert.AreNotEqual(Vector2.Zero, before.EndInset);
            Assert.IsTrue(match.Apply(0, [4, north, 0, 2, 2, 2, 2]));
            Assert.IsTrue(map.IsWaterCrossing(center));
            Assert.AreEqual(before, RoadCurve.Waterway(game, west, Direction.Right));
            Assert.AreEqual(before.EndInset, RoadCurve.Waterway(game, center, Direction.DownRight).StartInset);
            Assert.AreEqual(Vector2.Zero, RoadCurve.Waterway(game, center, Direction.Down).StartInset);
            Assert.AreEqual(Vector2.Zero, RoadCurve.Waterway(game, north, Direction.Down).EndInset);
            game.SetSpeed(1);
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            var dock = game.GetFlagAtPosition(west);
            Assert.IsTrue(dock.DropResource(Resource.Type.Beer, stock.Flag));
            Assert.IsTrue(dock.DropResource(Resource.Type.Beer, stock.Flag));
            while (game.GameTime < 500 && game.GetSerfAtPosition(center)?.CarriesPair != true) game.Update();
            Assert.IsTrue(game.GameTime < 500);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_BEND_SAVE") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, game));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void ABoatOnTheOnlyWaterTileDoesNotBlockPassingCargo()
    {
        var match = Lake(bend: false, narrow: true);
        var game = match.Game;
        try
        {
            var map = game.Map;
            uint center = map.Position(21, 17), west = map.Position(20, 17), north = map.Position(21, 14);
            Assert.IsTrue(match.Apply(0, [4, north, 0, 2, 2, 2, 2, 2, 2]));
            Assert.IsTrue(map.IsWaterCrossing(center));
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            uint before = stock.GetCountOf(Resource.Type.Stone);
            game.SetSpeed(10);
            Assert.IsTrue(game.GetFlagAtPosition(west).DropResource(Resource.Type.Stone, stock.Flag));
            while (game.GameTime < 500 && stock.GetCountOf(Resource.Type.Stone) < before + 1) game.Update();
            Assert.AreEqual(before + 1, stock.GetCountOf(Resource.Type.Stone));
            var boat = game.GetSerfsAtPosition(center).Single(s => s.SerfState == Serf.State.IdleOnPath);
            Assert.IsTrue(boat.OnRoute(Direction.Right));
            Assert.IsFalse(boat.OnRoute(Direction.Down));
            Assert.IsTrue(game.GetFlagAtPosition(north).DropResource(Resource.Type.Stone, stock.Flag));
            while (game.GameTime < 800 && game.GetSerfAtPosition(center)?.GetDelivery() != (int)Resource.Type.Stone + 1)
                game.Update();
            Assert.IsTrue(game.GameTime < 800);
            Assert.AreEqual(Serf.State.IdleOnPath, boat.SerfState);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_SHORT_CROSSING_SAVE") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, game));
            while (game.GameTime < 900 && stock.GetCountOf(Resource.Type.Stone) < before + 2) game.Update();
            Assert.AreEqual(before + 2, stock.GetCountOf(Resource.Type.Stone));
            Assert.IsTrue(game.GetFlagAtPosition(west).DropResource(Resource.Type.Stone, stock.Flag));
            while (game.GameTime < 1100 && stock.GetCountOf(Resource.Type.Stone) < before + 3) game.Update();
            Assert.AreEqual(before + 3, stock.GetCountOf(Resource.Type.Stone));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void IdleBoatsLeaveTheCrossingClearAndResumeTheirOwnRoute(bool buildAfterMooring, bool bend)
    {
        var match = Lake(bend);
        var game = match.Game;
        try
        {
            var map = game.Map;
            uint west = map.Position(20, 17), north = map.Position(21, 16), center = map.Position(21, 17);
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            uint before = stock.GetCountOf(Resource.Type.Stone);
            game.SetSpeed(10);
            Assert.IsTrue(game.GetFlagAtPosition(west).DropResource(Resource.Type.Stone, stock.Flag));
            if (buildAfterMooring)
            {
                while (game.GameTime < 500 && (stock.GetCountOf(Resource.Type.Stone) < before + 1 || !map.GetIdleSerf(center)))
                    game.Update();
                Assert.AreEqual(before + 1, stock.GetCountOf(Resource.Type.Stone));
                Assert.IsTrue(map.GetIdleSerf(center));
                Assert.IsFalse(map.IsWaterCrossing(center));
            }
            Assert.IsTrue(match.Apply(0, [4, north, 0, 2, 2, 2, 2]));
            Assert.IsTrue(map.IsWaterCrossing(center));
            Assert.IsTrue(game.GetFlagAtPosition(north).DropResource(Resource.Type.Stone, stock.Flag));
            while (game.GameTime < 900 && stock.GetCountOf(Resource.Type.Stone) < before + 2)
                game.Update();
            Assert.AreEqual(before + 2, stock.GetCountOf(Resource.Type.Stone));

            void CheckMoorings()
            {
                var boats = game.Serfs.Where(s => s.SerfType == Serf.Type.Sailor && s.SerfState == Serf.State.IdleOnPath).ToArray();
                Assert.AreEqual(2, boats.Length);
                Assert.IsFalse(map.GetIdleSerf(center));
                Assert.IsFalse(map.HasSerf(center));
                foreach (var boat in boats)
                {
                    Assert.AreNotEqual(center, boat.Position);
                    Assert.IsTrue(map.GetIdleSerf(boat.Position));
                    Assert.IsTrue(map.IsInWater(boat.Position));
                    Assert.IsTrue(map.HasPath(boat.Position, boat.IdleBoatHeading.Reverse()));
                    Assert.IsTrue(boat.TryGetTransportAssignment(out var dock, out var edge, out var pending));
                    Assert.IsFalse(pending);
                    Assert.IsTrue(dock.CanFerry(edge));
                }
                Assert.AreEqual(1, boats.Count(b => map.PositionColumn(b.Position) == 21));
                Assert.AreEqual(1, boats.Count(b => map.PositionRow(b.Position) == 17 ||
                    bend && b.Position == map.Position(22, 18)));
            }
            CheckMoorings();
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            save.Position = 0;
            game.Close();
            game = HeadlessGame.Load(save);
            map = game.Map;
            game.SetSpeed(10);
            stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            CheckMoorings();
            foreach (uint dock in new[] { west, north })
                Assert.IsTrue(game.GetFlagAtPosition(dock).DropResource(Resource.Type.Stone, stock.Flag));
            while (game.GameTime < 1250 && stock.GetCountOf(Resource.Type.Stone) < before + 4)
            {
                game.Update();
                Assert.IsFalse(map.GetIdleSerf(center));
            }
            Assert.AreEqual(before + 4, stock.GetCountOf(Resource.Type.Stone));
            CheckMoorings();
        }
        finally { game.Close(); }
    }
}
