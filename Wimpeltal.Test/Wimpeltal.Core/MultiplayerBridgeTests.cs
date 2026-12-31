using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class MultiplayerBridgeTests
{
    const string Seed = "2576638844855422";

    [TestMethod]
    [DataRow(2, 4, false)]
    [DataRow(4, 4, false)]
    [DataRow(2, 5, true)]
    [DataRow(4, 7, true)]
    public void GuestCanOrderAndRemoveBridgeAcrossDeliveryCadences(int humans, int size, bool coop)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, Seed, null, null, humans, coop ? humans : 0,
            size, ruleset: 29, coop: coop);
        int guestSeat = humans - 1;
        var host = Create(0);
        var guest = Create(guestSeat);
        try
        {
            var map = host.Game.Map;
            // On these three maps a two-edge access road leads from
            // the castle flag to a navigable crossing on the south bank.
            uint castle = size switch { 4 => 2513u, 5 => 446u, _ => 2319u };
            uint bank = map.MoveRight(map.MoveDownRight(map.MoveDownRight(castle)));
            const Direction crossing = Direction.Down;
            foreach (var m in new[] {host, guest})
            {
                Assert.IsTrue(m.Apply(guestSeat, [1, castle]));
                Assert.IsTrue(m.Apply(guestSeat, [4, map.MoveDownRight(castle), 2, 1, 0]));
                uint id = m.Game.GetFlagAtPosition(bank).Index;
                Assert.IsFalse(m.Apply(0, [30, bank, (uint)crossing, 0, id]));
                Assert.IsTrue(m.Apply(guestSeat, [30, bank, (uint)crossing, 0, id]));
            }
            for (int i = 0; i < 2500; i++) host.Advance(5);
            guest.Advance(12500);
            Assert.AreEqual(host.Checksum(), guest.Checksum());
            foreach (var m in new[] {host, guest})
            {
                var span = m.Game.Bridges.Single(b => b.Start == bank);
                Assert.IsTrue(span.Finished);
                uint id = m.Game.GetFlagAtPosition(span.End).Index;
                Assert.IsFalse(m.Apply(0, [30, span.End, (uint)crossing.Reverse(), 1, id]));
                Assert.IsTrue(m.Apply(guestSeat, [30, span.End, (uint)crossing.Reverse(), 1, id]));
                Assert.IsNull(m.Game.BridgeAt(bank, crossing));
            }
            Assert.AreEqual(host.Checksum(), guest.Checksum());
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod]
    public void AIShortensLongDetourOnlyWithSparePlanks()
    {
        var terrain = new Map(new MapGeometry(3), null);
        var generator = new FlatGrassMapGenerator(terrain);
        var tiles = generator.GetLandscape();
        for (uint x = 20; x < 22; x++)
        for (uint y = 12; y <= 24; y++)
        {
            var tile = tiles[terrain.Position(x, y)];
            tile.TypeUp = tile.TypeDown = Map.Terrain.Water2;
        }
        terrain.InitTiles(generator);
        var game = new Game(terrain);
        try
        {
            var map = game.Map;
            game.InsertPlayer(0, 40, 20).InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            var player = game.InsertPlayer(1, 40, 20);
            player.InitView(PlayerInfo.PlayerColors[1], PlayerFace.KumpyOnefinger);
            game.CreateBuilding(0);
            game.CreateFlag(0);
            game.CreateSerf(0);
            game.InitKnights();
            game.SetGameType((int)Game.GameType.OnePlayer, 0);
            Assert.IsTrue(game.BuildCastle(map.Position(24,16), player));
            foreach (var tile in map.Geometry) map.SetOwner(tile, player.Index);
            var info = PlayerInfo.Create(1, PlayerFace.KumpyOnefinger, 40, 20);
            var ai = new AI(player, info);
            var stock = game.GetPlayerInventories(player).Single();
            uint p = game.GetFlag(stock.Flag).Position;
            void RoadTo(Direction d, int steps)
            {
                var road = new Road();
                road.Start(p);
                for (int i = 0; i < steps; i++) road.Extend(map, d);
                p = road.EndPosition;
                Assert.IsTrue(game.BuildFlag(p, player));
                Assert.IsTrue(game.BuildRoad(road, player));
            }
            RoadTo(Direction.Left, 3);
            uint near = p;
            RoadTo(Direction.Up, 6);
            RoadTo(Direction.Left, 2);
            RoadTo(Direction.Down, 6);
            uint site = map.MoveUpLeft(p);
            Assert.IsTrue(game.BuildBuilding(site, Building.Type.Lumberjack, player));
            game.SetSpeed(10);
            while (game.GameTime < 1100 && !game.GetBuildingAtPosition(site).IsDone) game.Update();
            Assert.IsTrue(game.GetBuildingAtPosition(site).IsDone);
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + 3);
            Assert.IsFalse(AIBridge.TryShortcut(ai, game, player, game.GetPlayerFlags(player)));
            stock.SetCountOf(Resource.Type.Plank, 30);
            Assert.IsTrue(AIBridge.TryShortcut(ai, game, player, game.GetPlayerFlags(player)));
            Assert.AreEqual(near, game.Bridges.Single().Start);
            Assert.AreEqual(p, game.Bridges.Single().End);
            Assert.IsTrue(game.GetFlagAtPosition(near).HasPath(Direction.Up));
            Assert.IsFalse(AIBridge.TryShortcut(ai, game, player, game.GetPlayerFlags(player)));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(28)]
    [DataRow(29)]
    public void AIPlansAccessRoadBeforeChoosingAnIsolatedWorkplace(int rules)
    {
        var game = OnlineMatch.Create(0, Seed, null, null, ai: 1, mapSize: 4, ruleset: rules).Game;
        try
        {
            var map = game.Map;
            var player = game.GetPlayer(2);
            var ai = player.AI;
            Assert.IsTrue(game.BuildCastle(map.Position(85,25), player));
            uint target = map.Position(85,21), site = map.MoveUpLeft(target);
            int before = game.GetPlayerFlags(player).Count();
            bool canLink = ai.CanLinkBuildingSite(site, Building.Type.Lumberjack);
            Assert.AreEqual(before, game.GetPlayerFlags(player).Count());
            Assert.AreEqual(0, game.Bridges.Count);
            Assert.IsTrue(game.BuildBuilding(site, Building.Type.Lumberjack, player));
            var state = new AIStateLinkBuilding(site);
            ai.PushState(state);
            state.Update(ai, game, player, player.GetPlayerInfo(), 50);
            if (rules == 28)
            {
                Assert.AreEqual(0, game.Bridges.Count);
                return;
            }
            Assert.IsTrue(canLink);
            Assert.IsTrue(AIBridge.Pending(game, game.GetFlagAtPosition(target)));
            var bridge = game.Bridges.Single();
            Assert.AreEqual(target, bridge.End);
            Assert.IsTrue(game.GetFlagAtPosition(bridge.Start).LandPaths != 0);
            Assert.IsFalse(game.GetBuildingAtPosition(site).IsBurning);
        }
        finally { game.Close(); }
    }
}
