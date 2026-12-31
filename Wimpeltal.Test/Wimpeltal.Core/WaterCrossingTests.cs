using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class WaterCrossingTests
{
    const string Seed = "8667715887436237";

    static OnlineMatch Lake(int ruleset = 47, bool nearDocks = false, bool eastCastle = false)
    {
        var match = OnlineMatch.Create(0, Seed, null, null, ruleset: ruleset);
        var map = match.Game.Map;
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        uint center = map.Position(21, 17);
        foreach (var tile in map.Geometry)
        {
            if (map.Distance(center, tile) > 2) continue;
            if (nearDocks && tile != center && tile != map.MoveRight(center) && tile != map.MoveDown(center) &&
                tile != map.MoveRight(map.MoveRight(center)) && tile != map.MoveDown(map.MoveDown(center))) continue;
            uint back = map.MoveUpLeft(tile);
            tiles[tile].TypeUp = tiles[tile].TypeDown = Map.Terrain.Water2;
            tiles[back].TypeUp = tiles[back].TypeDown = Map.Terrain.Water2;
            tiles[map.MoveLeft(tile)].TypeDown = tiles[map.MoveUp(tile)].TypeUp = Map.Terrain.Water2;
        }
        map.InitTiles(generator);
        map.SetFishHabitat([], stock: false);
        Assert.IsTrue(match.Apply(0, [1, map.Position(eastCastle ? 26u : 15u, 16)]));
        foreach (var tile in map.Geometry) map.SetOwner(tile, 0);
        foreach (var d in DirectionCycleCW.CreateDefault())
        {
            uint dock = map.Move(map.Move(map.Move(center, d), d), d);
            if (nearDocks && d is Direction.UpLeft or Direction.DownRight) continue;
            if (nearDocks && d is Direction.Left or Direction.Up) dock = map.Move(center, d);
            Assert.IsTrue(match.Apply(0, [3, dock]), d.ToString());
        }
        return match;
    }

    [TestMethod]
    [DataRow("SurrenderLand", true)]
    [DataRow("SurrenderLand", false)]
    [DataRow("DemolishFlagAndRoads", true)]
    [DataRow("DemolishFlagAndRoads", false)]
    public void LosingWaterRemovesBothRoutesButLosingOneDockKeepsTheOther(string method, bool loseWater)
    {
        var match = Lake(nearDocks: true);
        var game = match.Game;
        try
        {
            var map = game.Map;
            uint west = map.Position(20, 17), north = map.Position(21, 16), center = map.Position(21, 17);
            Assert.IsTrue(match.Apply(0, [4, west, 0, 0, 0, 0, 0]));
            Assert.IsTrue(match.Apply(0, [4, north, 0, 2, 2, 2, 2]));
            var pos = loseWater ? center : north;
            typeof(Game).GetMethod(method, System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).Invoke(game, method == "SurrenderLand" ? [pos, null] : [pos]);
            Assert.IsFalse(map.IsWaterCrossing(center));
            Assert.IsFalse(map.HasPath(center, Direction.Down));
            Assert.IsFalse(game.GetFlagAtPosition(map.Position(21, 20)).HasPath(Direction.Up));
            Assert.AreEqual(!loseWater, game.GetFlagAtPosition(west).HasPath(Direction.Right));
            if (loseWater) Assert.AreEqual(0u, map.Paths(center));
            else Assert.AreEqual(map.Position(24, 17), Road.CreateRoadFromMapPath(map, west, Direction.Right).EndPosition);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void DepartingBoatKeepsTheOtherMooredUntilItsOwnRouteIsRemoved()
    {
        var match = Lake(nearDocks: true, eastCastle: true);
        var game = match.Game;
        try
        {
            var map = game.Map;
            uint west = map.Position(20, 17), north = map.Position(21, 16), center = map.Position(21, 17);
            uint east = map.Position(24, 17);
            Assert.IsTrue(match.Apply(0, [4, map.Position(27, 17), 0, 3, 3, 3]));
            Assert.IsTrue(match.Apply(0, [4, east, 0, 2, 2, 2, 3, 3, 3]));
            Assert.IsTrue(match.Apply(0, [4, west, 0, 0, 0, 0, 0]));
            Assert.IsTrue(match.Apply(0, [4, north, 0, 2, 2, 2, 2]));
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            uint before = stock.GetCountOf(Resource.Type.Stone);
            Assert.IsTrue(game.GetFlagAtPosition(west).DropResource(Resource.Type.Stone, stock.Flag));
            Assert.IsTrue(game.GetFlagAtPosition(north).DropResource(Resource.Type.Stone, stock.Flag));
            game.SetSpeed(10);
            while (game.GameTime < 500 && stock.GetCountOf(Resource.Type.Stone) < before + 2) game.Update();
            var waiting = game.GetSerfsAtPosition(center).Where(s => s.SerfState == Serf.State.IdleOnPath).ToArray();
            Assert.AreEqual(2, waiting.Length);
            var second = waiting.Single(s => s.OnRoute(Direction.Down));
            Assert.IsTrue(game.GetFlagAtPosition(west).DropResource(Resource.Type.Stone, stock.Flag));
            while (game.GameTime < 600 && waiting.All(s => s.SerfState == Serf.State.IdleOnPath)) game.Update();
            Assert.IsTrue(game.GameTime < 600);
            Assert.IsTrue(map.GetIdleSerf(center));
            Assert.AreEqual(Serf.State.IdleOnPath, second.SerfState);
            Assert.IsTrue(match.Apply(0, [7, map.MoveDown(center)]));
            Assert.AreEqual(Serf.State.WakeAtFlag, second.SerfState);
            while (game.GameTime < 850 && stock.GetCountOf(Resource.Type.Stone) < before + 3) game.Update();
            Assert.AreEqual(before + 3, stock.GetCountOf(Resource.Type.Stone));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(46)]
    [DataRow(47)]
    public void CrossingOnBothManualAndAutomaticRoutesFollowsRoomRules(int ruleset)
    {
        var match = Lake(ruleset);
        var game = match.Game;
        try
        {
            var map = game.Map;
            var player = game.GetPlayer(0);
            uint west = map.Position(18, 17), north = map.Position(21, 14), south = map.Position(21, 20);
            Assert.IsTrue(match.Apply(0, [4, west, 0, 0, 0, 0, 0, 0, 0]));
            var draft = new Road();
            draft.Start(north);
            var route = Viewport.FindRoadRoute(player, draft, south);
            Assert.AreEqual(ruleset >= 47, route?.Length == 6);
            for (int i = 0; i < 2; i++) draft.Extend(map, Direction.Down);
            Assert.AreEqual(ruleset >= 47 ? 38u : 43u, Interface.RoadDirectionMarker(map, draft, Direction.Down, player));
            if (ruleset >= 47)
            {
                draft.Extend(map, Direction.Down);
                Assert.AreEqual(44u, Interface.RoadDirectionMarker(map, draft, Direction.Up, player));
                Assert.AreEqual(43u, Interface.RoadDirectionMarker(map, draft, Direction.Right, player));
                Assert.AreEqual(38u, Interface.RoadDirectionMarker(map, draft, Direction.Down, player));
                Assert.AreEqual(3u, Viewport.FindRoadRoute(player, draft, south).Length);
                Assert.IsFalse(match.Apply(0, [4, north, 0, 2, 2, 2, 0, 0, 0]));
            }
            Assert.AreEqual(ruleset >= 47, match.Apply(0, [4, north, 0, 2, 2, 2, 2, 2, 2]));
            Assert.AreEqual(ruleset >= 47, map.IsWaterCrossing(map.Position(21, 17)));
            Assert.AreEqual(map.Position(24, 17), Road.CreateRoadFromMapPath(map, west, Direction.Right).EndPosition);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void ThreeWaterwaysKeepTheirBendsThroughSnapshotAndDemolition()
    {
        var host = Lake();
        var guest = OnlineMatch.Create(1, Seed, null, null, ruleset: 47);
        try
        {
            var map = host.Game.Map;
            uint center = map.Position(21, 17), west = map.Position(18, 17), north = map.Position(21, 14);
            uint northWest = map.Position(18, 14), east = map.Position(24, 17), southEast = map.Position(24, 20);
            Assert.IsTrue(host.Apply(0, [4, west, 0, 0, 0, 0, 1, 1, 1]));
            Assert.IsTrue(host.Apply(0, [4, north, 0, 2, 2, 2, 2, 2, 2]));
            Assert.IsTrue(host.Apply(0, [4, northWest, 0, 1, 1, 1, 0, 0, 0]));
            Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(host)));
            foreach (var match in new[] { host, guest })
            {
                map = match.Game.Map;
                Assert.AreEqual(63u, map.Paths(center));
                Assert.AreEqual(northWest, Road.CreateRoadFromMapPath(map, east, Direction.Left).EndPosition);
                Assert.AreEqual(southEast, Road.CreateRoadFromMapPath(map, west, Direction.Right).EndPosition);
                Assert.AreEqual(north, match.Game.TracePathAndGetFlagAtEnd(center, Direction.Up, out _).Position);
                Assert.IsTrue(match.Apply(0, [7, map.MoveDown(north)]));
                Assert.IsTrue(map.IsWaterCrossing(center));
                Assert.AreEqual(northWest, Road.CreateRoadFromMapPath(map, east, Direction.Left).EndPosition);
                Assert.AreEqual(west, Road.CreateRoadFromMapPath(map, southEast, Direction.UpLeft).EndPosition);
                Assert.IsTrue(match.Apply(0, [7, center]));
                Assert.IsFalse(map.IsWaterCrossing(center));
                Assert.AreEqual(southEast, Road.CreateRoadFromMapPath(map, west, Direction.Right).EndPosition);
                Assert.IsTrue(match.Apply(0, [7, center]));
                Assert.AreEqual(0u, map.Paths(center));
            }
            CollectionAssert.AreEqual(MatchSnapshot.Write(host), MatchSnapshot.Write(guest));
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, DataRow(49), DataRow(50)]
    public void BoatCargoUsesTheOriginalRoomRulesAfterResuming(int ruleset)
    {
        var host = Lake(ruleset);
        var guest = OnlineMatch.Create(1, Seed, null, null, ruleset: ruleset);
        try
        {
            var game = host.Game;
            var map = game.Map;
            var east = game.GetFlagAtPosition(map.Position(24, 17));
            Assert.IsTrue(host.Apply(0, [4, map.Position(16, 17), 0, 0, 0]));
            Assert.IsTrue(host.Apply(0, [4, map.Position(18, 17), 0, 0, 0, 0, 0, 0, 0]));
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            uint before = stock.GetCountOf(Resource.Type.Beer);
            for (int i = 0; i < 2; i++) Assert.IsTrue(east.DropResource(Resource.Type.Beer, stock.Flag));
            var centre = map.Position(21, 17);
            while (host.Tick < 10000 && game.GetSerfAtPosition(centre)?.GetDelivery() != (int)Resource.Type.Beer + 1)
                host.Advance(1);
            Assert.IsTrue(host.Tick < 10000);
            var snapshot = MatchSnapshot.Write(host);
            Assert.IsTrue(MatchSnapshot.Restore(guest, snapshot));
            CollectionAssert.AreEqual(snapshot, MatchSnapshot.Write(guest));
            foreach (var match in new[] { host, guest })
            {
                var boat = match.Game.GetSerfAtPosition(centre);
                Assert.AreEqual(Serf.Type.Sailor, boat.SerfType);
                Assert.AreEqual(ruleset >= 50, boat.CarriesPair);
                Assert.AreEqual(ruleset >= 50 ? stock.Flag : 0u, boat.SecondDestination);
                match.Advance(5000);
                Assert.AreEqual(before + 2, match.Game.GetInventory(stock.Index).GetCountOf(Resource.Type.Beer));
            }
            Assert.AreEqual(host.Checksum(), guest.Checksum());
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod]
    public void BoatsKeepTheirCargoRoutesAcrossSaveAndRemovalOfTheOtherWay()
    {
        var match = Lake();
        var game = match.Game;
        try
        {
            var map = game.Map;
            uint center = map.Position(21, 17), west = map.Position(18, 17), north = map.Position(21, 14);
            uint south = map.Position(21, 20), east = map.Position(24, 17);
            Assert.IsTrue(match.Apply(0, [4, map.Position(16, 17), 0, 0, 0]));
            Assert.IsTrue(match.Apply(0, [4, west, 0, 5, 5, 5]));
            Assert.IsTrue(match.Apply(0, [4, map.Position(18, 14), 0, 0, 0, 0]));
            Assert.IsTrue(match.Apply(0, [4, west, 0, 0, 0, 0, 0, 0, 0]));
            Assert.IsTrue(match.Apply(0, [4, north, 0, 2, 2, 2, 2, 2, 2]));
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            uint before = stock.GetCountOf(Resource.Type.Stone);
            for (int i = 0; i < 4; i++)
                foreach (var dock in new[] { south, east })
                    Assert.IsTrue(game.GetFlagAtPosition(dock).DropResource(Resource.Type.Stone, stock.Flag));
            game.SetSpeed(10);
            bool restored = false;
            while (game.GameTime < 900 && stock.GetCountOf(Resource.Type.Stone) < before + 8)
            {
                game.Update();
                if (restored || game.GetSerfAtPosition(center)?.GetDelivery() != (int)Resource.Type.Stone + 1) continue;
                if (Environment.GetEnvironmentVariable("WIMPELTAL_WATER_CROSSING") is { } path)
                    Assert.IsTrue(GameStore.Instance.Save(path, game));
                using var buffer = new MemoryStream();
                GameSave.Write(buffer, game);
                buffer.Position = 0;
                var loaded = HeadlessGame.Load(buffer);
                game.Close();
                game = loaded;
                map = game.Map;
                Assert.IsTrue(map.IsWaterCrossing(center));
                Assert.AreEqual(south, Road.CreateRoadFromMapPath(map, north, Direction.Down).EndPosition);
                game.SetSpeed(10);
                stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
                restored = true;
            }
            Assert.IsTrue(restored);
            Assert.AreEqual(before + 8, stock.GetCountOf(Resource.Type.Stone));
            Assert.IsTrue(game.GetFlagAtPosition(south).DropResource(Resource.Type.Stone, stock.Flag));
            while (game.GameTime < 1150 && game.GetSerfAtPosition(center)?.GetDelivery() != (int)Resource.Type.Stone + 1)
                game.Update();
            Assert.IsTrue(game.GameTime < 1150);
            Assert.IsTrue(game.DemolishRoad(map.MoveRight(west), game.GetPlayer(0)));
            Assert.IsFalse(map.IsWaterCrossing(center));
            while (game.GameTime < 1350 && stock.GetCountOf(Resource.Type.Stone) < before + 9) game.Update();
            Assert.AreEqual(before + 9, stock.GetCountOf(Resource.Type.Stone));
        }
        finally { game.Close(); }
    }
}
