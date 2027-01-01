using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class BridgeTrafficTests
{
    [TestMethod]
    public void BoatsPassOnOppositeSidesAtEveryHeading()
    {
        var lanes = new Render.SkiffLanes();
        for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
        {
            var axis = default(Render.RoadCurve).WalkTangent(dir, 0, 0);
            for (int i = -20; i <= 20; i++)
            {
                lanes.Clear();
                var pos = axis * (i / 20f);
                lanes.Add(1, pos, dir, 1);
                lanes.Add(2, -pos, dir.Reverse(), 1);
                lanes.Resolve();
                var separation = 2 * pos + lanes.Offset(1) - lanes.Offset(2);
                Assert.IsTrue(separation.Length() >= 16, $"Direction {dir}, sample {i}");
                Assert.AreEqual(-lanes.Offset(2), lanes.Offset(1));
            }
        }
        int elapsed = 0;
        for (int tick = 65500; tick < 65756; ++tick) elapsed += Serf.RowingTicks(1, (ushort)tick);
        Assert.AreEqual(640, elapsed);
    }

    [TestMethod]
    public void CrossingBoatAvoidsStationaryHullRegardlessOfItsHeading()
    {
        var lanes = new Render.SkiffLanes();
        var berth = new System.Numerics.Vector2(-18, 0);
        foreach (var travel in new[] { Direction.Down, Direction.Up })
        for (var view = Direction.Right; view <= Direction.Up; ++view)
        {
            var axis = default(Render.RoadCurve).WalkTangent(travel, 0, 0);
            for (int step = -20; step <= 20; step++)
            {
                lanes.Clear();
                var pos = axis * (step / 20f);
                lanes.Add(1, berth, view, 0);
                lanes.Add(2, pos, travel, 1);
                lanes.Resolve();
                Assert.AreEqual(System.Numerics.Vector2.Zero, lanes.Offset(1));
                Assert.IsTrue(lanes.Offset(2).X >= 0);
                Assert.IsTrue((pos + lanes.Offset(2) - berth).Length() >= 16);
            }
        }
    }

    static void SaveScene(Game game, string name)
    {
        if (Environment.GetEnvironmentVariable("WIMPELTAL_BRIDGE_SCENES") is { } folder)
            Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder, name + ".save"), game));
    }

    [TestMethod]
    public void BridgeCommandsCheckBankAndOwnership()
    {
        var match = OnlineMatch.Create(0, "2576638844855422", null, null, mapSize: 4, ruleset: 28);
        var game = match.Game;
        try
        {
            var map = game.Map;
            uint bank = map.Position(84, 21);
            Assert.IsTrue(match.Apply(0, [1, map.Position(81,19)]));
            Assert.IsTrue(match.Apply(0, [3, bank]));
            Assert.IsTrue(match.Apply(0, [4, map.Position(82,20), 0, 1, 0]));
            uint id = game.GetFlagAtPosition(bank).Index;
            Assert.IsFalse(match.Apply(1, [30, bank, 2, 0, id]));
            Assert.IsFalse(match.Apply(0, [30, bank, 2, 0, id + 1]));
            Assert.IsTrue(match.Apply(0, [30, bank, 2, 0, id]));
            Assert.IsFalse(match.Apply(0, [30, bank, 2, 0, id]));
            Assert.IsFalse(match.Apply(1, [30, bank, 2, 1, id]));
            Assert.IsTrue(match.Apply(0, [30, bank, 2, 1, id]));
            Assert.AreEqual(0, game.Bridges.Count);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SelectBareBankOrFinishDraftWithOneCommand()
    {
        const string seed = "2576638844855422";
        var match = OnlineMatch.Create(0, seed, null, null, mapSize: 4, ruleset: 31);
        var game = match.Game;
        try
        {
            var map = game.Map;
            var player = game.GetPlayer(0);
            uint start = map.Position(82, 20), bank = map.Position(84, 21), end = map.Position(84, 23);
            Assert.IsTrue(match.Apply(0, [1, map.Position(81, 19)]));
            uint id = game.GetFlagAtPosition(start).Index;
            var path = game.FindApproach(bank, player);
            Assert.IsTrue(game.CanApproach(path, Direction.Down, player, out var landing));
            Assert.AreEqual(end, landing);
            Assert.IsFalse(match.Apply(1, [31, start, 2, end, id, 1, 0]));
            Assert.IsFalse(match.Apply(0, [31, start, 2, end + 1, id, 1, 0]));
            Assert.IsFalse(match.Apply(0, [31, start, 2, end, id + 1, 1, 0]));
            Assert.IsFalse(map.HasFlag(bank));
            Assert.IsTrue(match.Apply(0, [31, start, 2, end, id, 1, 0]));
            Assert.IsTrue(map.HasFlag(bank) && map.HasFlag(end));
            Assert.IsTrue(Bridge.CanSupply(game, game.GetFlagAtPosition(bank)));
            Assert.IsFalse(match.Apply(0, [31, start, 2, end, id, 1, 0]));
            Assert.AreEqual(1, game.Bridges.Count);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void CrossingOnGeneratedRiver()
    {
        const string seed = "2576638844855422";
        var info = new GameInfo(new Random(seed), 4, new[] { PlayerInfo.Create(0, PlayerFace.You, 40, 20),
            PlayerInfo.Create(1, PlayerFace.Friend, 40, 20) });
        // The shore and bank fixtures refer to coordinates on the pre-59 course.
        // RiverTests.CheckCrossing exercises the newly generated channels.
        var game = info.Instantiate(null, null, new Random(seed), longValleys: false, squareMap: false);
        try
        {
            var map = game.Map;
            var player = game.GetPlayer(0);
            Assert.IsTrue(game.BuildCastle(map.Position(81,19), player));
            SaveScene(game, "shore");
            uint start = map.Position(84,21);
            Assert.IsTrue(game.BuildFlag(start, player));
            var road = new Road();
            road.Start(map.Position(82,20));
            road.Extend(map, Direction.DownRight);
            road.Extend(map, Direction.Right);
            Assert.IsTrue(game.BuildRoad(road, player));
            Assert.IsTrue(game.CanBuildBridge(start, Direction.Down, player, out var end));
            SaveScene(game, "bank");
            Assert.IsTrue(game.BuildBridge(start, Direction.Down, player));
            Assert.IsFalse(game.CanDemolishFlag(end, player));
            Assert.IsFalse(game.CanBuildBridge(start, Direction.Down, player, out _));
            Assert.IsFalse(map.IsRoadSegmentValid(start, Direction.Down));
            game.SetSpeed(10);
            while (game.GameTime < 250 && !game.Bridges.Single().Finished) game.Update();
            Assert.IsTrue(game.Bridges.Single().Finished);
            var inventory = game.GetPlayerInventories(player).Single();
            Assert.IsTrue(game.GetFlagAtPosition(end).DropResource(Resource.Type.Stone,inventory.Flag));
            while (game.GameTime < 450 && !game.Serfs.Any(s => s.Deck != null &&
                s.GetDelivery() == (int)Resource.Type.Stone + 1)) game.Update();
            Assert.IsTrue(game.Serfs.Any(s => s.Deck != null && s.GetDelivery() == (int)Resource.Type.Stone + 1));
            SaveScene(game, "deck");
            Assert.IsTrue(game.DemolishBridge(end, Direction.Up, player));
            Assert.IsTrue(game.CanBuildBridge(start, Direction.Down, player, out _));
            Assert.IsFalse(game.Serfs.Any(s => s.Deck != null));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void PortersAndBoatsCrossIndependently(bool waterFirst) => WaterRoute(waterFirst, false);

    [TestMethod]
    public void IsolatedSiteReceivesBuilderAndMaterialsByBoatWithoutWarning() => WaterRoute(true, true);

    static void WaterRoute(bool waterFirst, bool site)
    {
        var map = new Map(new MapGeometry(3), null);
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        for (uint x = 10; x <= 18; x++)
        {
            uint center = map.Position(21, x + 3), back = map.MoveUpLeft(center);
            tiles[center].TypeUp = tiles[center].TypeDown = Map.Terrain.Water2;
            tiles[back].TypeUp = tiles[back].TypeDown = Map.Terrain.Water2;
            tiles[map.MoveLeft(center)].TypeDown = tiles[map.MoveUp(center)].TypeUp = Map.Terrain.Water2;
        }
        map.InitTiles(generator);
        var game = new Game(map);
        map = game.Map;
        var player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.CreateBuilding(0);
        game.CreateFlag(0);
        game.CreateSerf(0);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
        var inventory = game.GetPlayerInventories(player).Single();
        var castle = game.GetFlag(inventory.Flag);
        foreach (var tile in map.Geometry) map.SetOwner(tile, player.Index);
        uint start = map.Position(20,17);
        uint end = map.Position(22,17);
        Assert.IsTrue(game.BuildFlag(start, player));
        Assert.IsTrue(game.BuildFlag(end, player));
        var access = new Road();
        access.Start(castle.Position);
        for (int i=0;i<3;i++) access.Extend(map, Direction.Right);
        Assert.IsTrue(game.BuildRoad(access, player));

        try
        {
            uint dock = map.Position(21,12), farDock = map.Position(21,22);
            Assert.IsTrue(game.BuildFlag(dock,player));
            Assert.IsTrue(game.BuildFlag(farDock,player));
            var feeder = new Road();
            feeder.Start(start);
            for (int i=0; i<5; i++) feeder.Extend(map,Direction.Up);
            feeder.Extend(map,Direction.Right);
            Assert.IsTrue(game.BuildRoad(feeder,player));
            var boat = new Road();
            boat.Start(dock);
            for (int i=0; i<10; i++) boat.Extend(map,Direction.Down);
            if (site)
            {
                game.SetSpeed(10);
                while (game.GameTime < 150 && !castle.Building.IsDone) game.Update();
                Assert.IsTrue(castle.Building.IsDone);
                var landing = new Road();
                landing.Start(farDock);
                for (int i = 0; i < 3; i++) landing.Extend(map, Direction.Right);
                uint spot = map.MoveUpLeft(landing.EndPosition);
                Assert.IsTrue(game.BuildBuilding(spot, Building.Type.Lumberjack, player));
                Assert.IsTrue(game.BuildRoad(landing, player));
                var building = game.GetBuildingAtPosition(spot);
                bool Missing() => BeginnerHints.Find(game, player).Any(m => m.Building == building &&
                    m.Kind == Notification.Type.HintNoRoad);
                Assert.IsTrue(Missing());
                Assert.IsTrue(game.BuildRoad(boat, player, true));
                Assert.IsFalse(Missing());
                BeginnerHints.Watch(game, player);
                game.SetSpeed(10);
                bool boarded = false;
                while (game.GameTime < 1500 && !building.IsDone)
                {
                    game.Update();
                    boarded |= game.Serfs.Any(s => s.Passenger?.SerfType == Serf.Type.Builder);
                }
                Assert.IsTrue(boarded);
                Assert.IsTrue(building.IsDone);
                Assert.IsFalse(Missing());
                Assert.IsTrue(game.DemolishRoad(map.MoveDown(dock), player));
                Assert.IsTrue(Missing());
                return;
            }
            if (waterFirst) Assert.IsTrue(game.BuildRoad(boat,player,true));
            Assert.IsTrue(game.BuildBridge(start,Direction.Right,player));
            game.SetSpeed(10);
            while (game.GameTime < 250 && !game.Bridges.Single().Finished) game.Update();
            Assert.IsTrue(game.Bridges.Single().Finished);
            if (!waterFirst) Assert.IsTrue(game.BuildRoad(boat,player,true));
            var cargo = game.GetFlagAtPosition(end);
            var shipment = game.GetFlagAtPosition(farDock);
            uint before = inventory.GetCountOf(Resource.Type.Stone);
            for (int i=0; i<4; i++)
            {
                Assert.IsTrue(cargo.DropResource(Resource.Type.Stone,castle.Index));
                Assert.IsTrue(shipment.DropResource(Resource.Type.Stone,castle.Index));
            }
            bool seen = false, twoBoats = false;
            uint maxBoats = 0;
            while (game.GameTime < 850 && inventory.GetCountOf(Resource.Type.Stone) < before + 8)
            {
                game.Update();
                uint active = game.GetFlagAtPosition(dock).FreeTransporterCount(Direction.Down);
                Assert.IsTrue(active <= 2);
                maxBoats = Math.Max(maxBoats, active);
                if (!twoBoats && game.Serfs.Count(s => s.SerfType == Serf.Type.Sailor &&
                    s.SerfState == Serf.State.Transporting && game.Map.IsInWater(s.Position)) == 2)
                {
                    twoBoats = true;
                    SaveScene(game, "pair");
                }
                if (seen || !game.Serfs.Any(s => s.Deck != null &&
                    game.GetSerfAtPosition(s.Position)?.SerfType == Serf.Type.Sailor)) continue;
                seen = true;
                SaveScene(game, "crossing");
                using var buffer = new MemoryStream();
                GameSave.Write(buffer,game);
                buffer.Position = 0;
                var restored = HeadlessGame.Load(buffer);
                game.Close();
                game = restored;
                game.SetSpeed(10);
                player = game.GetPlayer(0);
                inventory = game.GetPlayerInventories(player).Single();
                Assert.IsTrue(game.Serfs.Any(s => s.Deck != null &&
                    game.GetSerfAtPosition(s.Position)?.SerfType == Serf.Type.Sailor));
            }
            Assert.IsTrue(twoBoats, $"Peak boat count {maxBoats}");
            Assert.IsTrue(seen, "No simultaneous crossing");
            Assert.AreEqual(before + 8, inventory.GetCountOf(Resource.Type.Stone));
            Assert.IsTrue(game.DemolishBridge(end,Direction.Left,player));
            Assert.IsTrue(game.GetFlagAtPosition(dock).IsWaterPath(Direction.Down));
            Assert.IsTrue(game.GetFlagAtPosition(farDock).DropResource(Resource.Type.Stone,inventory.Flag));
            while (game.GameTime < 1150 && inventory.GetCountOf(Resource.Type.Stone) == before + 8) game.Update();
            Assert.AreEqual(before + 9, inventory.GetCountOf(Resource.Type.Stone));
        }
        finally { game.Close(); }
    }
}
