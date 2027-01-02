using System.Reflection;
using System.Threading.Tasks;
using Wimpeltal.AIStates;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class AIHarvestSiteTests
    {
        [TestMethod]
        [DataRow(0, 0)]
        [DataRow(10, 0)]
        [DataRow(19, 0)]
        [DataRow(20, 1)]
        [DataRow(30, 2)]
        [DataRow(40, 3)]
        public void LumberjackMovesCloserToForestAsIntelligenceIncreases(int intelligence, int steps)
        {
            var (game, player, ai) = CreateSettlement((uint)intelligence);
            var map = game.Map;
            var proposed = map.Position(20, 16);
            for (uint y = 15; y <= 19; ++y)
                map.SetObject(map.Position(25, y), Map.Object.Pine0, -1);

            var order = new AIStateBuildBuilding(Building.Type.Lumberjack);
            var site = order.ChooseHarvestSite(ai, game, player, proposed, (uint)intelligence);

            Assert.AreEqual(steps, map.Distance(proposed, site));
            Assert.AreEqual(5 - steps, map.Distance(map.Position(25, 17), site));
            Assert.IsTrue(game.CanBuildBuilding(site, Building.Type.Lumberjack, player));
            Assert.IsTrue(ai.CanLinkFlag(map.MoveDownRight(site)));
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void StonecutterWeighsRemainingStoneAndRequiresAFreeWorkingTile(bool obstructed)
        {
            var (game, player, ai) = CreateSettlement(40);
            var map = game.Map;
            var proposed = map.Position(20, 16);
            var rich = map.Position(25, 17);
            var depleted = map.Position(15, 16);
            map.SetObject(rich, Map.Object.Stone0, -1);
            map.SetObject(depleted, Map.Object.Stone7, -1);
            if (obstructed)
                map.SetObject(map.MoveDownRight(rich), Map.Object.Sandstone0, -1);

            var order = new AIStateBuildBuilding(Building.Type.Stonecutter);
            var site = order.ChooseHarvestSite(ai, game, player, proposed, 40);
            var target = map.MoveDownRight(obstructed ? depleted : rich);

            Assert.IsTrue(map.Distance(site, target) < map.Distance(proposed, target));
            Assert.IsTrue(game.CanBuildBuilding(site, Building.Type.Stonecutter, player));
            Assert.IsTrue(ai.CanLinkFlag(map.MoveDownRight(site)));
        }

        [TestMethod]
        public void SideAccessCountsEachRockOnceAtItsShortestWalkingDistance()
        {
            var (game, _, _) = CreateSettlement(40);
            var map = game.Map;
            var site = map.Position(20, 16);
            var rock = map.Position(25, 17);
            var normal = map.MoveDownRight(rock);
            var order = new AIStateBuildBuilding(Building.Type.Stonecutter);
            map.SetObject(rock, Map.Object.Stone0, -1);
            map.SetObject(normal, Map.Object.SmallBuilding, -1);

            Assert.IsTrue(map.HasStonecuttingAccess(rock));
            Assert.AreEqual(8 * (9 - 3), order.HarvestScore(map, site));
            map.SetObject(rock, Map.Object.LargeRock, -1);
            Assert.AreEqual(9 * (9 - 3), order.HarvestScore(map, site));
            map.SetObject(rock, Map.Object.Stone7, -1);
            Assert.AreEqual(9 - 3, order.HarvestScore(map, site));

            foreach (var direction in DirectionCycleCW.CreateDefault())
                if (direction != Direction.DownRight)
                    map.SetObject(map.Move(rock, direction), Map.Object.Sandstone0, -1);
            Assert.IsFalse(map.HasStonecuttingAccess(rock));
            Assert.AreEqual(0, order.HarvestScore(map, site));
        }

        [TestMethod]
        [DataRow(23)]
        [DataRow(24)]
        public void LumberjackChoosesBestSiteWithinRoadRange(int originalColumn)
        {
            var (game, player, ai) = CreateSettlement(40);
            var map = game.Map;
            var proposed = map.Position((uint)originalColumn, 16);
            map.SetObject(map.Position(29, 17), Map.Object.Tree0, -1);
            Assert.IsTrue(ai.CanLinkFlag(map.MoveDownRight(proposed)));

            var order = new AIStateBuildBuilding(Building.Type.Lumberjack);
            var site = order.ChooseHarvestSite(ai, game, player, proposed, 40);

            Assert.IsTrue(ai.CanLinkFlag(map.MoveDownRight(site)));
            Assert.AreEqual(24u, map.PositionColumn(site));
            if (originalColumn == 24)
                Assert.AreEqual(proposed, site);
        }

        [TestMethod]
        [DataRow(10u)]
        [DataRow(40u)]
        public void StonecutterRechecksTheLastRockAfterDelayedSearch(uint intelligence)
        {
            var (game, player, ai) = CreateSettlement(intelligence);
            try
            {
                var map = game.Map;
                var site = map.Position(20, 16);
                var rock = map.Position(25, 17);
                map.SetObject(rock, Map.Object.Stone7, -1);
                var order = new AIStateBuildBuilding(Building.Type.Stonecutter);
                Assert.IsTrue(order.HarvestScore(map, site) > 0);
                Assert.IsTrue(ai.CanLinkBuildingSite(site, Building.Type.Stonecutter));
                typeof(AIStateBuildBuilding).GetField("searchTask", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(order, Task.FromResult(site));
                ai.PushState(order);

                map.SetObject(rock, Map.Object.None, -1);
                order.Update(ai, game, player, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, intelligence, 10), 50);
                Assert.IsNull(game.GetBuildingAtPosition(site));
                Assert.IsTrue(ai.ContainsState(order));
            }
            finally { game.Close(); }
        }

        [TestMethod]
        public void FailedSearchWaitsForItsOwnTurnBeforePopping()
        {
            var (game, player, ai) = CreateSettlement(40);
            var info = PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 10);
            var build = new AIStateBuildBuilding(Building.Type.Lumberjack);
            var search = new TaskCompletionSource<uint>();
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(AIStateBuildBuilding).GetField("searchTask", fields).SetValue(build, search.Task);
            typeof(AIStateBuildBuilding).GetField("tries", fields).SetValue(build, 18);
            ai.PushState(build);

            build.Update(ai, game, player, info, 50);
            Assert.IsFalse(build.Killed);

            var intervening = new AIStateLinkBuilding(game.Map.Position(12, 12));
            ai.PushState(intervening);
            search.SetResult(Global.INVALID_MAPPOS);
            Assert.IsTrue(ai.ContainsState(intervening));
            Assert.IsTrue(ai.ContainsState(build));
            Assert.IsFalse(build.Killed);

            intervening.Kill(ai);
            build.Update(ai, game, player, info, 50);
            Assert.IsTrue(build.Killed);
            Assert.IsFalse(ai.ContainsState(build));
        }

        [TestMethod]
        public void IsolatedFlagDoesNotDisplaceSiteWithRealInventoryAccess()
        {
            var (game, player, ai) = CreateSettlement(40);
            var map = game.Map;
            var isolated = map.Position(30, 19);
            Assert.IsTrue(game.BuildFlag(isolated, player));
            Assert.AreEqual(-1, game.GetFlagAtPosition(isolated).FindNearestInventoryForSerf());
            map.SetObject(map.Position(29, 17), Map.Object.Tree0, -1);
            var proposed = map.Position(24, 16);
            var richer = map.Position(26, 16);
            Assert.IsTrue(ai.CanLinkFlag(map.MoveDownRight(richer)));
            Assert.IsFalse(ai.CanLinkBuildingSite(richer, Building.Type.Lumberjack));
            var build = new AIStateBuildBuilding(Building.Type.Lumberjack);
            var site = build.ChooseHarvestSite(ai, game, player, proposed, 40);
            Assert.AreEqual(proposed, site);
            Assert.IsTrue(game.BuildBuilding(site, Building.Type.Lumberjack, player));

            var link = new AIStateLinkBuilding(site);
            ai.PushState(link);
            link.Update(ai, game, player, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 10), 50);
            Assert.IsFalse(game.GetBuildingAtPosition(site).IsBurning);
            Assert.AreNotEqual(uint.MaxValue, game.GetFlagForBuildingAtPosition(site).GetCostToNearestInventory(false, true));
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void ReconnectingAnEmptyFlagRequiresALandRouteToTheInventory()
        {
            var (game, player, ai) = CreateSettlement(40);
            var storage = game.GetFlagAtPosition(game.Map.Position(16, 15));
            var position = game.Map.Position(20, 15);
            Assert.IsTrue(game.BuildFlag(position, player));
            var flag = game.GetFlagAtPosition(position);
            storage.LinkWithFlag(flag, true, Direction.Left, Direction.Right, new Road());
            Assert.AreEqual(uint.MaxValue, ai.LinkRoutes(Building.Type.None).Cost(flag));
            Assert.AreNotEqual(uint.MaxValue, ai.LinkRoutes(Building.Type.None, allowWater: true).Cost(flag));
            Assert.AreEqual(uint.MaxValue, ai.LinkRoutes(Building.Type.Lumberjack, allowWater: true).Cost(flag));
        }

        [TestMethod]
        public void SearchResultIsRecheckedBeforeBuildingIfInventoryBecomesUnavailable()
        {
            var (game, player, ai) = CreateSettlement(40);
            var site = game.Map.Position(24, 16);
            Assert.IsTrue(ai.CanLinkBuildingSite(site, Building.Type.Lumberjack));
            var build = new AIStateBuildBuilding(Building.Type.Lumberjack);
            typeof(AIStateBuildBuilding).GetField("searchTask", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(build, Task.FromResult(site));
            ai.PushState(build);

            game.GetFlagAtPosition(game.Map.Position(16, 15)).SetAcceptsSerfs(false);
            build.Update(ai, game, player, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 10), 50);

            Assert.IsNull(game.GetBuildingAtPosition(site));
            Assert.IsTrue(ai.ContainsState(build));
        }

        [TestMethod]
        public void LumberjackMovesTowardAccessibleTreeInsteadOfEnclosedForest()
        {
            var (game, player, ai) = CreateSettlement(40);
            var map = game.Map;
            var proposed = map.Position(20, 16);
            var accessibleTree = map.Position(15, 16);
            var enclosedTrees = new[] { map.Position(25, 16), map.Position(25, 17), map.Position(25, 18) };
            foreach (uint tree in enclosedTrees)
                for (uint i = 1; i <= 6; ++i)
                    map.SetObject(map.PositionAddSpirally(tree, i), Map.Object.Sandstone0, -1);
            foreach (uint tree in enclosedTrees)
                map.SetObject(tree, Map.Object.Tree0, -1);
            map.SetObject(accessibleTree, Map.Object.Tree0, -1);

            var build = new AIStateBuildBuilding(Building.Type.Lumberjack);
            var site = build.ChooseHarvestSite(ai, game, player, proposed, 40);
            Assert.IsTrue(map.Distance(site, accessibleTree) < map.Distance(proposed, accessibleTree));
        }

        [TestMethod]
        public void CivilianProductionCanStartWithAnEmptyStock()
        {
            var (game, player, ai) = CreateSettlement(20);
            var inventory = game.GetInventory(1);
            Assert.AreEqual(0u, inventory.AvailableWorkerCount);
            foreach (var type in System.Enum.GetValues<Building.Type>())
            {
                if (!Building.IsAvailable(type) || Game.IsSeaHouse(type) || Building.Requests[(int)type].SerfType == Serf.Type.None)
                    continue;
                Assert.IsTrue(AIStateCheckNeededBuilding.CanStaff(game, player, type), type.ToString());
            }
            Assert.IsFalse(AIStateCheckNeededBuilding.CanStaff(game, player, Building.Type.ToolMaker));
            Assert.IsFalse(ai.HasResourcesForBuilding(Building.Type.ToolMaker));
        }

        static (Game Game, Player Player, AI Ai) CreateSettlement(uint intelligence)
        {
            var terrain = new Map(new MapGeometry(3), null);
            terrain.InitTiles(new FlatGrassMapGenerator(terrain));
            var game = new Game(terrain);
            var map = game.Map;
            var player = game.InsertPlayer(0, intelligence, 10);
            game.CreateFlag(0);
            game.CreateBuilding(0);
            var state = (PlayerState)typeof(Player).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player);
            state.HasCastle = true;
            for (uint x = 10; x <= 32; ++x)
                for (uint y = 9; y <= 24; ++y)
                    map.SetOwner(map.Position(x, y), player.Index);
            var storage = map.Position(16, 15);
            Assert.IsTrue(game.BuildFlag(storage, player));
            var storageFlag = game.GetFlagAtPosition(storage);
            var storageBuilding = game.PlaceBuilding(map.MoveUpLeft(storage), Building.Type.Stock, player);
            var inventory = game.CreateInventory(1);
            inventory.Flag = storageFlag.Index;
            inventory.Player = player.Index;
            inventory.Building = storageBuilding.Index;
            storageBuilding.Inventory = inventory;
            storageFlag.SetHasInventory();
            storageFlag.SetAcceptsSerfs(true);
            return (game, player, new AI(player, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, intelligence, 10)));
        }
    }
}
