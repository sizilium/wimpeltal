using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CampaignBeerCompetesForFreshGrainOnlyWithFoodSecured()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var owner = scene.Defender;
            game.SetGameType((int)Game.GameType.Mission, 23); // Bread and beer.
            game.StartMissionGoals();
            scene.PlaceReady(28, 24, Building.Type.Farm);
            var mill = scene.PlaceReady(32, 24, Building.Type.Mill);
            scene.PlaceReady(36, 24, Building.Type.Baker);
            var brewery = scene.PlaceReady(40, 24, Building.Type.Brewery);
            foreach (var building in new[] { mill, brewery })
                building.StockInit(0, Resource.Type.Wheat, 8);
            mill.SetPriorityInStock(0, 255);
            brewery.SetPriorityInStock(0, 96);
            var inv = scene.Castle.Inventory;
            foreach (var food in new[] { Resource.Type.Bread, Resource.Type.Meat,
                         Resource.Type.Flour, Resource.Type.Wheat })
                inv.SetCountOf(food, 0);
            inv.SetCountOf(Resource.Type.Fish, 3);
            int Priority(Building b) => b.GetMaxPriorityForResource(Resource.Type.Wheat, 16);
            Assert.AreEqual(255, Priority(mill)); // Human settings still apply.
            Assert.AreEqual(96, Priority(brewery));

            owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Frollin);
            owner.SetAIIntelligence(10);
            Assert.AreEqual(-1, Priority(brewery));
            owner.SetAIIntelligence(40);
            Assert.AreEqual(255, Priority(brewery));
            Assert.IsTrue(Priority(mill) is > 0 and <= 204);
            Assert.IsTrue(brewery.AddRequestedResource(Resource.Type.Wheat, false));
            brewery.SetPriorityInStock(0, 96);
            Assert.AreEqual(-1, Priority(brewery));
            brewery.CancelTransportedResource(Resource.Type.Wheat);
            brewery.SetPriorityInStock(0, 96);
            inv.SetCountOf(Resource.Type.Fish, 0);
            Assert.AreEqual(-1, Priority(brewery));
            Assert.IsTrue(Priority(mill) > 0);
            // A delayed bakery must not block brewing with a large harvest.
            inv.SetCountOf(Resource.Type.Wheat, 10);
            Assert.AreEqual(255, Priority(brewery));
            inv.SetCountOf(Resource.Type.Wheat, 0);
            inv.SetCountOf(Resource.Type.Fish, 6);
            Assert.AreEqual(255, Priority(brewery));

            // With plenty of grain a second sack may already be on the road, never a third.
            Assert.IsTrue(brewery.AddRequestedResource(Resource.Type.Wheat, false));
            brewery.SetPriorityInStock(0, 96);
            Assert.AreEqual(-1, Priority(brewery));
            inv.SetCountOf(Resource.Type.Wheat, 10);
            Assert.AreEqual(255, Priority(brewery));
            Assert.IsTrue(brewery.AddRequestedResource(Resource.Type.Wheat, false));
            brewery.SetPriorityInStock(0, 96);
            Assert.AreEqual(-1, Priority(brewery));
            for (int i = 0; i < 2; ++i) brewery.CancelTransportedResource(Resource.Type.Wheat);
            brewery.SetPriorityInStock(0, 96);
            inv.SetCountOf(Resource.Type.Wheat, 0);

            // A different realm's production must never change this choice.
            int target = (int)game.RemainingProduction(owner.Index, "Beer");
            Assert.IsTrue(target > 0);
            for (int i = 0; i < target; ++i)
                game.RecordMissionGoods(Resource.Type.Beer, scene.Invader.Index);
            Assert.AreEqual(255, Priority(brewery));
            for (int i = 0; i < target; ++i)
                game.RecordMissionGoods(Resource.Type.Beer, owner.Index);
            Assert.AreEqual(255, Priority(mill));
            Assert.IsTrue(Priority(brewery) < Priority(mill));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CampaignBreadWinsOverPigsUntilFulfilledAndLeavesOlderGamesAlone()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var owner = scene.Defender;
            owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.Kallina);
            owner.SetAIIntelligence(40);
            game.SetGameType((int)Game.GameType.Mission, 13); // Bread and shields.
            var pigs = scene.PlaceReady(32, 24, Building.Type.PigFarm);
            pigs.StockInit(0, Resource.Type.Wheat, 8);
            pigs.SetPriorityInStock(0, 255);
            int Priority() => pigs.GetMaxPriorityForResource(Resource.Type.Wheat);
            Assert.AreEqual(255, Priority());
            game.LoadObjectives(2);
            Assert.AreEqual(255, Priority());
            game.StartMissionGoals();
            Assert.IsTrue(Priority() is > 0 and <= 204);
            Assert.AreEqual(-1, pigs.GetMaxPriorityForResource(Resource.Type.Wheat, 205));
            int target = (int)game.RemainingProduction(owner.Index, "Bread");
            Assert.IsTrue(target > 0);
            for (int i = 0; i < target; ++i)
                game.RecordMissionGoods(Resource.Type.Bread, owner.Index);
            Assert.AreEqual(255, Priority());
        }
        finally { game.Close(); }
    }
}
