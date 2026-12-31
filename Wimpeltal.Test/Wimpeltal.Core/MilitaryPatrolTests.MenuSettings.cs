using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SettlementMenuChoicesSurviveTwoSaves()
    {
        var s = new Scenario();
        var player = s.Defender;
        var store = s.PlaceReady(31, 24, Building.Type.Stock);
        store.Update(s.Game.Tick);
        var arena = s.PlaceReady(36, 24, Building.Type.TrainingArena);
        var smelter = s.PlaceReady(41, 24, Building.Type.SteelSmelter);
        var mine = s.PlaceReady(46, 24, Building.Type.CoalMine);
        var site = s.Game.PlaceBuilding(s.Map.Position(51, 24), Building.Type.Sawmill, player);
        Assert.IsTrue(site.SetConstructionPriority(true));
        Assert.IsTrue(mine.SetMinePaused(true));
        Assert.IsTrue(smelter.SetWoodFuel(true));
        Assert.IsTrue(arena.SetArenaRanks(5));

        var home = s.Castle.Inventory;
        Assert.IsTrue(s.Game.SetGoodMode(home, Good.Beer, 2));
        Assert.IsTrue(s.Game.SetGoodMode(home, Good.Bow, 1));
        Assert.IsTrue(s.Game.SetGoodMode(store.Inventory, Good.Stone, 1));
        store.Inventory.ResourceMode = Inventory.Mode.Stop;
        store.Inventory.SerfMode = Inventory.Mode.Out;
        player.MoveTransportItemPriority(true, true, player.GetFlagPriorities(), Good.ArrowBundle);
        var order = player.TransportOrder();
        Assert.AreEqual(Good.ArrowBundle, order[0]);
        player.AttackPriority = AttackOrder.Weakest;
        player.SetCastleKnightsWanted(0);
        player.SetBowReserveTarget(1);
        player.SetKnightOccupations(0x11, 0x20, 0x42);
        Assert.IsTrue(player.RecruitOrder(0));
        player.FoodGoldmine = 6550;
        player.FoodIronmine = 13100;
        player.FoodCoalmine = 45850;
        player.FoodStonemine = 0;
        player.BeerTavern = 16375;
        player.BeerMilitary = 49125;

        var game = s.Game;
        for (int n = 0; n < 2; n++)
        {
            var loaded = ReloadGame(game);
            game.Close();
            game = loaded;
            var p = game.GetPlayer(0);
            var castle = game.Buildings.Single(b => b.BuildingType == Building.Type.Castle).Inventory;
            var warehouse = game.Buildings.Single(b => b.BuildingType == Building.Type.Stock).Inventory;
            Assert.IsTrue(castle.Blocks(Good.Bow));
            Assert.AreEqual(1u << (int)Good.Beer, castle.Shared);
            Assert.IsTrue(warehouse.Blocks(Good.Stone));
            Assert.AreEqual(Inventory.Mode.Stop, warehouse.ResourceMode);
            Assert.AreEqual(Inventory.Mode.Out, warehouse.SerfMode);
            Assert.AreEqual(AttackOrder.Weakest, p.AttackPriority);
            Assert.AreEqual(0u, p.CastleKnightsWanted);
            Assert.AreEqual(1, p.BowReserveTarget);
            Assert.AreEqual(0u, p.Recruiting);
            Assert.AreEqual(0x11, (int)p.GetKnightOccupation(Building.Interior));
            Assert.AreEqual(0x20, (int)p.GetKnightOccupation(Building.NearBorder));
            Assert.AreEqual(0x42, (int)p.GetKnightOccupation(Building.Front));
            CollectionAssert.AreEqual(order, p.TransportOrder());
            CollectionAssert.AreEqual(new uint[] { 6550, 13100, 45850, 0, 16375, 49125 },
                new[] { p.FoodGoldmine, p.FoodIronmine, p.FoodCoalmine, p.FoodStonemine, p.BeerTavern, p.BeerMilitary });
            Assert.AreEqual(5, game.Buildings.Single(b => b.BuildingType == Building.Type.TrainingArena).ArenaRanks);
            Assert.IsTrue(game.Buildings.Single(b => b.BuildingType == Building.Type.SteelSmelter).WoodFuel);
            Assert.IsTrue(game.Buildings.Single(b => b.BuildingType == Building.Type.CoalMine).MinePaused);
            Assert.IsTrue(game.Buildings.Single(b => b.BuildingType == Building.Type.Sawmill).ConstructionPriority);
        }
        game.Close();
    }
}
