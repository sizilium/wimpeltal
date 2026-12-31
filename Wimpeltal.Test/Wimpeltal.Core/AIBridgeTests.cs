using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;

namespace Wimpeltal.Test.Core;

[TestClass]
public class AIBridgeTests
{
    [TestMethod]
    [DataRow(28)]
    [DataRow(29)]
    public void ReachesTheOtherBankOfAGeneratedRiver(int rules)
    {
        const string seed = "2576638844855422";
        var game = OnlineMatch.Create(0, seed, null, null, ai: 1, mapSize: 4, ruleset: rules).Game;
        try
        {
            var map = game.Map;
            var player = game.GetPlayer(2);
            Assert.IsTrue(game.BuildCastle(map.Position(85, 25), player));
            uint near = map.Position(85, 23), far = map.Position(85, 21);
            Assert.IsTrue(game.BuildFlag(near, player));
            var road = new Road();
            road.Start(map.Position(86, 26));
            foreach (var direction in new[] { Direction.Right, Direction.Up, Direction.Up, Direction.UpLeft, Direction.Left })
                road.Extend(map, direction);
            Assert.IsTrue(game.BuildRoad(road, player));
            Assert.IsTrue(game.BuildBuilding(map.MoveUpLeft(far), Building.Type.Lumberjack, player));
            var state = new AIStateLinkDisconnectedFlags();
            player.AI.PushState(state);
            state.Update(player.AI, game, player, player.GetPlayerInfo(), 50);
            Assert.AreEqual(near, game.Bridges.Single().Start);
            Assert.AreEqual(far, game.Bridges.Single().End);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(2)]
    [DataRow(3)]
    public void ReconnectsIsolatedWorkshopOnlyWhenMaterialsAndRulesPermit(int width)
    {
        var terrain = new Map(new MapGeometry(3), null);
        var generator = new FlatGrassMapGenerator(terrain);
        var tiles = generator.GetLandscape();
        for (uint x = 20; x < 20 + width; ++x)
        for (uint y = 6; y <= 28; ++y)
            tiles[terrain.Position(x, y)].TypeUp = tiles[terrain.Position(x, y)].TypeDown = Map.Terrain.Water2;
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
            Assert.IsTrue(game.BuildCastle(map.Position(24, 16), player));
            var stock = game.GetPlayerInventories(player).Single();
            uint near = map.Position(20u + (uint)width, 17), far = map.Position(20, 17);
            Assert.IsTrue(game.BuildFlag(near, player));
            var road = new Road();
            road.Start(game.GetFlag(stock.Flag).Position);
            for (int i = 0; i < 5 - width; i++) road.Extend(map, Direction.Left);
            Assert.IsTrue(game.BuildRoad(road, player));
            Assert.IsTrue(game.BuildFlag(far, player));
            Assert.IsTrue(game.CanBuildBridge(near, Direction.Left, player, out _));
            var info = PlayerInfo.Create(1, PlayerFace.KumpyOnefinger, 40, 20);
            var ai = new AI(player, info);
            void Run(AIState state)
            {
                ai.PushState(state);
                state.Update(ai, game, player, info, 50);
            }

            Run(new AIStateLinkDisconnectedFlags());
            Assert.AreEqual(0, game.Bridges.Count, "An empty flag does not warrant a bridge.");
            uint site = map.MoveUpLeft(far);
            Assert.IsTrue(game.BuildBuilding(site, Building.Type.Lumberjack, player));
            game.BridgeRules = false;
            Run(new AIStateLinkDisconnectedFlags());
            Assert.AreEqual(0, game.Bridges.Count);
            game.BridgeRules = true;
            game.SetGameType((int)Game.GameType.Mission, 0);
            Run(new AIStateLinkDisconnectedFlags());
            Assert.AreEqual(0, game.Bridges.Count);
            game.SetGameType((int)Game.GameType.OnePlayer, 0);
            uint required = Player.SawmillPlankReserve + 2;
            stock.SetCountOf(Resource.Type.Plank, required - 1);
            Run(new AIStateLinkDisconnectedFlags());
            Assert.AreEqual(0, game.Bridges.Count);
            stock.SetCountOf(Resource.Type.Plank, required);
            Run(new AIStateLinkDisconnectedFlags());
            Assert.AreEqual(near, game.Bridges.Single().Start);
            Assert.AreEqual(far, game.Bridges.Single().End);
            Run(new AIStateLinkBuilding(site));
            Assert.IsFalse(game.GetBuildingAtPosition(site).IsBurning);
            Assert.AreEqual(1, game.Bridges.Count);
            game.SetSpeed(10);
            while (game.GameTime < 450 && !game.Bridges.Single().Finished) game.Update();
            Assert.IsTrue(game.Bridges.Single().Finished);
            Assert.AreEqual(stock.Flag, (uint)game.GetFlagAtPosition(far).FindNearestInventoryForSerf());
        }
        finally { game.Close(); }
    }
}
