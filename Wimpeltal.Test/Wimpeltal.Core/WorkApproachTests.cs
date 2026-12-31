using System;
using System.Collections.Generic;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class WorkApproachTests
{
    [TestMethod]
    public void OccupiedTargetShortensBothLegsBeforeTheFirstStroke()
    {
        foreach (var direction in DirectionCycleCW.CreateDefault())
        for (int slope = -4; slope <= 4; slope++)
        {
            var home = default(RoadCurve).WalkTangent(direction, 0, slope);
            var inward = default(RoadCurve).WalkTangent(direction, 0, 0);
            var job = WorkApproach.DigSpot(inward, Vector2.Zero);
            Assert.IsTrue(Vector2.Distance(home, job) < home.Length());
            Assert.AreEqual(8f, job.Length(), .001f);
            int duration = Serf.WalkingDuration(slope);
            for (int i = 0; i <= duration; i++)
            {
                var approach = WorkApproach.Between(home, job, duration - i, duration, 0);
                var departure = WorkApproach.Between(job, home, i, duration, 0);
                Assert.IsTrue(Vector2.Distance(approach.Feet, departure.Feet) < .001f);
                Assert.IsTrue(approach.Feet.Length() >= 7.99f);
            }
        }
    }

    [TestMethod]
    public void SideAccessStaysOnTheNearSideOfTheRock()
    {
        foreach (var exit in DirectionCycleCW.CreateDefault())
        {
            var road = default(RoadCurve).WalkTangent(exit, 0, 0);
            var job = WorkApproach.RockFoot(exit);
            Assert.AreEqual(Math.Sign(road.X), Math.Sign(job.X));
            for (int frame = 0; frame <= 128; ++frame)
                Assert.IsTrue(Math.Abs(WorkApproach.Between(road, job, frame, 128, 0).Feet.X) >= 11);
        }
    }

    [TestMethod]
    public void ChangingOccupancyCannotMoveTheStartOfTheReturnStep()
    {
        var station = new WorkApproach.Station();
        Vector2 occupied = new(8, 0), free = new(1.5f, 0);
        Assert.AreEqual(occupied, station.Hold(123, false, occupied));
        Assert.AreEqual(occupied, station.Hold(123, true, free));
        Assert.AreEqual(free, station.Hold(123, false, free));
        Assert.AreEqual(free, station.Hold(123, true, occupied));
        Assert.AreEqual(occupied, station.Hold(124, false, occupied));
    }

    [TestMethod]
    [DataRow(Direction.DownRight, true)]
    [DataRow(Direction.Down, true)]
    [DataRow(Direction.Left, true)]
    [DataRow(Direction.UpLeft, true)]
    [DataRow(Direction.Up, true)]
    [DataRow(Direction.Right, true)]
    [DataRow(Direction.Down, false)]
    public void GradingGoesStraightFromStrokeToStroke(Direction next, bool direct)
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map) { DirectGrading = direct };
        map = game.Map;
        try
        {
            var player = game.InsertPlayer(0, 0, 10);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
            uint plot = map.Position(16, 20), from = map.MoveRight(plot), to = map.Move(plot, next);
            for (uint i = 0; i < 7; i++) map.SetHeight(map.PositionAddSpirally(plot, i), 1);
            map.SetHeight(from, 2);
            map.SetHeight(to, from == to ? 3u : 2u);
            var farm = game.PlaceBuilding(plot, Building.Type.Farm, player);
            farm.Level = 1;
            var road = new Road();
            road.Start(map.MoveDownRight(plot));
            for (int i = 0; i < 4; i++) road.Extend(map, Direction.Up);
            Assert.IsTrue(game.BuildRoad(road, player));

            Serf worker = null;
            var station = new WorkApproach.Station();
            bool returned = false, crossed = false, resumed = false;
            Vector2? previous = null;
            for (int tick = 0; tick < 10000 && farm.IsLeveling; tick++)
            {
                game.Update();
                if (worker == null && game.GetSerfAtPosition(from) is { SerfState: Serf.State.Digging } digging) worker = digging;
                if (worker?.SerfState != Serf.State.Digging) continue;
                uint tile = worker.Position;
                var pose = WorkApproach.At(game, worker, ref station);
                int dx = map.DistanceX(plot, tile), dy = map.DistanceY(plot, tile);
                var feet = pose.Feet + new Vector2(32 * dx - 16 * dy, 20 * dy - 4 * map.GetHeight(tile));
                if (previous.HasValue)
                    Assert.IsTrue(Vector2.Distance(previous.Value, feet) < 2, $"Jump at {tick}: {previous} -> {feet}");
                previous = feet;
                // Inspect only the interval between the first and second strokes.
                if (map.GetHeight(from) != (from == to ? 2u : 1u) || map.GetHeight(to) != 2) continue;
                if (tile == plot) returned = true;
                if (tile != to || worker.ReturningFromDig) continue;
                crossed = true;
                Assert.AreSame(farm, worker.GetBuilding());
                if (from == to && direct) Assert.AreEqual(Vector2.Zero, pose.Heading);
                if (direct && from != to && pose.Heading != default) Assert.AreEqual(Direction.Right, worker.DigOrigin);
                if (next == Direction.Down && direct && !resumed && worker.FirstDigStrideActive && worker.Counter < worker.AnimationDuration / 2)
                {
                    CheckReload(game, plot, to, pose);
                    resumed = true;
                }
            }
            Assert.IsTrue(crossed, $"Worker {worker?.SerfState} heights {map.GetHeight(from)} {map.GetHeight(to)} leveling {farm.IsLeveling}");
            Assert.AreEqual(!direct, returned);
            if (next == Direction.Down && direct) Assert.IsTrue(resumed);
            Assert.IsFalse(farm.IsLeveling);
            for (uint i = 0; i < 7; i++) Assert.AreEqual(1u, map.GetHeight(map.PositionAddSpirally(plot, i)));
        }
        finally { game.Close(); }
    }

    static void CheckReload(Game game, uint plot, uint to, WorkApproach pose)
    {
        using var save = new System.IO.MemoryStream();
        GameSave.Write(save, game);
        save.Position = 0;
        var loaded = HeadlessGame.Load(save);
        try
        {
            var station = new WorkApproach.Station();
            Assert.AreEqual(pose, WorkApproach.At(loaded, loaded.GetSerfAtPosition(to), ref station));
            loaded.SetSpeed(game.GameSpeed);
            for (int i = 0; i < 2000 && loaded.GetBuildingAtPosition(plot).IsLeveling; i++) loaded.Update();
            Assert.AreEqual(1u, loaded.Map.GetHeight(to));
        }
        finally { loaded.Close(); }
    }

    [TestMethod]
    public void LevelAndQuarryWorkersReachTheirStrokeWithoutJumping()
    {
        var game = HeadlessGame.Create("8667715887436237");
        try
        {
            var map = game.Map;
            var last = new Dictionary<uint, (uint tick, uint tile, int height, Vector2 feet, bool moving)>();
            var stations = new Dictionary<uint, WorkApproach.Station>();
            int dig = 0, cut = 0;
            for (uint tick = 1; tick <= 20000; tick++)
            {
                game.Update();
                foreach (var worker in game.Serfs)
                {
                    if (worker.SerfState is not (Serf.State.Digging or Serf.State.StoneCutting)) continue;
                    uint tile = worker.Position;
                    int height = (int)map.GetHeight(tile);
                    stations.TryGetValue(worker.Index, out var station);
                    var pose = WorkApproach.At(game, worker, ref station);
                    stations[worker.Index] = station;
                    bool moving = pose.Heading != default;
                    if (last.TryGetValue(worker.Index, out var old) && old.tick + 1 == tick && old.moving != moving)
                    {
                        int dx = map.DistanceX(old.tile, tile), dy = map.DistanceY(old.tile, tile);
                        var delta = new Vector2(32 * dx - 16 * dy, 20 * dy - 4 * (height - old.height));
                        float jump = (delta + pose.Feet - old.feet).Length();
                        Assert.IsTrue(jump < 2f, $"{worker.SerfState} #{worker.Index} tick {tick} moved {jump} on transition to animation {worker.Animation}, rem={worker.Counter}, old={old.feet} h{old.height}, delta={delta}, feet={pose.Feet} h{height}, moving={moving}, tile={tile}, oldTile={old.tile}");
                        if (worker.SerfState == Serf.State.Digging) dig++;
                        else cut++;
                    }
                    last[worker.Index] = (tick, tile, height, pose.Feet, moving);
                }
            }
            Assert.IsTrue(dig >= 3 && cut >= 3, $"Observed {dig} grading and {cut} quarry transitions");
        }
        finally { game.Close(); }
    }
}
