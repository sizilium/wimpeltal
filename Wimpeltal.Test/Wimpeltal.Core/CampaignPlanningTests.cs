using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.AIStates;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class CampaignPlanningTests
{
    static (Game Game, Player Owner, AI Ai, Flag Hub) CreateNetwork()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        var owner = game.InsertPlayer(0, 40, 40);
        owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KumpyOnefinger);
        game.InitKnights();
        game.SetGameType((int)Game.GameType.Mission, 23);
        game.StartMissionGoals();
        Assert.IsTrue(game.BuildCastle(map.Position(16, 16), owner));
        var ai = new AI(owner, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 40));
        return (game, owner, ai, game.GetFlagForBuildingAtPosition(owner.CastlePosition));
    }

    static readonly PropertyInfo Clock = typeof(AI).GetProperty(nameof(AI.GameTime), BindingFlags.Instance | BindingFlags.NonPublic);

    static void Place(Game game, Player owner, uint x, uint y, Building.Type type)
    {
        var building = game.PlaceBuilding(game.Map.Position(x, y), type, owner);
        Assert.IsNotNull(building);
        while (!building.IsDone) building.BuildProgress();
    }

    // Runs the decision every 15 game seconds. Orders never find a site here.
    static List<Building.Type> Decide(AI ai, Game game, Player owner, int minutes, out int stuck)
    {
        var info = PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 40);
        var order = typeof(AIStateBuildBuilding).GetField("type", BindingFlags.Instance | BindingFlags.NonPublic);
        var state = new AIStateCheckNeededBuilding();
        var orders = new List<Building.Type>();
        AIState last = null;
        stuck = 0;
        long start = ai.GameTime;
        for (int i = 1; i <= minutes * 4; ++i)
        {
            Clock.SetValue(ai, start + i * 15L * Global.TICKS_PER_SEC);
            state.Reset();
            ai.PushState(state);
            state.Update(ai, game, owner, info, 1);
            if (!state.Killed) { ai.PopState(); ++stuck; }
            else if (state.NextState != last && (last = state.NextState) is AIStateBuildBuilding next)
                orders.Add((Building.Type)order.GetValue(next));
        }
        return orders;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void RequiredTradesWithoutASiteLeaveTurnsForOrdinaryConstruction()
    {
        var (game, owner, ai, _) = CreateNetwork();
        try
        {
            Place(game, owner, 20, 16, Building.Type.Sawmill);
            Place(game, owner, 16, 20, Building.Type.Lumberjack);
            Place(game, owner, 20, 20, Building.Type.Stonecutter);
            Place(game, owner, 12, 16, Building.Type.Hut);
            while (game.GameTime < AIStateCheckNeededBuilding.ProjectDelay(40)) game.Update();
            Clock.SetValue(ai, 90L * Global.TICKS_PER_MIN);
            var orders = Decide(ai, game, owner, 20, out int stuck);
            Assert.AreEqual(0, stuck);
            // The contract still comes first and is tried again.
            Assert.IsTrue(game.Project.SupplyChain.Contains(orders[0]), orders[0].ToString());
            Assert.IsTrue(orders.Count(type => type == orders[0]) > 2, string.Join(' ', orders));
            CollectionAssert.Contains(orders, Building.Type.Hut, string.Join(' ', orders));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CampaignRealmWithoutHutsKeepsDecidingAfterTheOpening()
    {
        var (game, owner, ai, _) = CreateNetwork();
        try
        {
            Clock.SetValue(ai, 5L * Global.TICKS_PER_MIN);
            Decide(ai, game, owner, 5, out int opening);
            Assert.IsTrue(opening > 0, "The first hut keeps its priority.");
            Clock.SetValue(ai, 60L * Global.TICKS_PER_MIN);
            Decide(ai, game, owner, 10, out int later);
            Assert.AreEqual(0, later);
            // Games without contracts keep their previous behaviour.
            game.LoadObjectives(2);
            Decide(ai, game, owner, 10, out int free);
            Assert.IsTrue(free > 0);
        }
        finally { game.Close(); }
    }

    static void Fill(Flag hub)
    {
        for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
            Assert.IsTrue(hub.DropResource(Resource.Type.Stone, 0));
        Assert.IsFalse(hub.HasEmptySlot());
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PrioritiesFollowLocalDemandAndRecoverAfterCongestion()
    {
        var (game, owner, _, hub) = CreateNetwork();
        try
        {
            // The two bow ranks rotate with the other goods, but are stored
            // outside the legacy resource array. Keep the initial order fixed.
            var goods = Enumerable.Range(0, owner.TransportGoodsLimit).Select(i => (Resource.Type)i)
                .Where(Resource.Goods.IsRoadGood).ToArray();
            int[] Ranks() => goods.Select(owner.GetFlagPriority).ToArray();
            int[] before = Ranks();
            Assert.AreEqual(goods.Length, before.Distinct().Count());
            Fill(hub);
            AIStateAdjustSettings.AdjustCampaignTransport(game, owner, 40);
            Assert.IsTrue(owner.GetFlagPriority(Resource.Type.Flour) > owner.GetFlagPriority(Resource.Type.Plank));
            Assert.IsTrue(owner.GetFlagPriority(Resource.Type.Wheat) > owner.GetFlagPriority(Resource.Type.Plank));
            CollectionAssert.AreEquivalent(before, Ranks());
            for (int i = 0; i < 60; i++) game.RecordMissionGoods(Resource.Type.Bread, owner.Index);
            AIStateAdjustSettings.AdjustCampaignTransport(game, owner, 40);
            Assert.IsTrue(owner.GetFlagPriority(Resource.Type.Flour) < owner.GetFlagPriority(Resource.Type.Plank));
            Assert.IsTrue(owner.GetFlagPriority(Resource.Type.Wheat) > owner.GetFlagPriority(Resource.Type.Plank));
            var resource = Resource.Type.None;
            uint destination = 0;
            Assert.IsTrue(hub.PickUpResource(0, ref resource, ref destination));
            AIStateAdjustSettings.AdjustCampaignTransport(game, owner, 40);
            CollectionAssert.AreEqual(before, Ranks());

            // Do not overwrite priorities of old save files without projects.
            owner.MoveTransportItemPriority(true, true, owner.GetFlagPriorities(), Resource.Type.GoldBar);
            int[] custom = Ranks();
            game.LoadObjectives(2);
            AIStateAdjustSettings.AdjustCampaignTransport(game, owner, 40);
            CollectionAssert.AreEqual(custom, Ranks());
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void StartingOreDoesNotCloseAMineWithOutstandingProduction()
    {
        var (game, owner, ai, hub) = CreateNetwork();
        try
        {
            game.SetGameType((int)Game.GameType.Mission, 18);
            game.StartMissionGoals();
            var info = PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 40);
            hub.Building.Inventory.SetCountOf(Resource.Type.IronOre, 40);
            void Adjust()
            {
                var state = new AIStateAdjustSettings();
                ai.PushState(state);
                state.Update(ai, game, owner, info, 1);
            }
            Assert.AreEqual(36u, game.RemainingProduction(owner.Index, "IronOre"));
            Adjust();
            Assert.IsTrue(owner.FoodIronmine > 0);
            for (int i = 0; i < 36; ++i) game.RecordMissionGoods(Resource.Type.IronOre, owner.Index);
            Adjust();
            Assert.AreEqual(0u, owner.FoodIronmine);
            hub.Building.Inventory.SetCountOf(Resource.Type.IronOre, 2);
            Adjust();
            Assert.IsTrue(owner.FoodIronmine > 0);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void DeliveryBypassesFullJunctionOnceWithoutMovingTheQueue()
    {
        var (game, owner, ai, hub) = CreateNetwork();
        try
        {
            Flag Connect(Direction dir)
            {
                var road = new Road();
                road.Start(hub.Position);
                road.Extend(game.Map, dir);
                road.Extend(game.Map, dir);
                Assert.IsTrue(game.BuildFlag(road.EndPosition, owner));
                Assert.IsTrue(game.BuildRoad(road, owner));
                return game.GetFlagAtPosition(road.EndPosition);
            }
            var from = Connect(Direction.Right);
            var to = Connect(Direction.DownRight);
            bool Reroute() => AIStateLinkDisconnectedFlags.TryRelieveJunction(ai, game, owner, game.GetPlayerFlags(owner));
            Assert.IsTrue(from.DropResource(Resource.Type.Wheat, to.Index));
            Assert.IsFalse(Reroute());
            Fill(hub);
            Assert.IsTrue(Reroute());
            Assert.IsTrue(from.HasDirectConnectionTo(to));
            Assert.IsTrue(hub.HasDirectConnectionTo(from) && hub.HasDirectConnectionTo(to));
            Assert.IsFalse(Reroute());
            Assert.AreEqual(Global.FLAG_MAX_RES_COUNT, hub.ResourceCount);
            Assert.AreEqual(to.Index, from.GetResourceDestinationAtSlot(0));
            Assert.AreEqual(Resource.Type.Wheat, from.GetResourceAtSlot(0));
        }
        finally { game.Close(); }
    }
}
