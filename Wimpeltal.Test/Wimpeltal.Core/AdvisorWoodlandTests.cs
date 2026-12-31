using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod]
    public void AdvisorLeavesCastleApproachesFreeForWorkshops()
    {
        var s = new Scenario();
        s.Castle.Inventory.SetCountOf(Good.Plank, 30);
        s.Castle.Inventory.SetCountOf(Good.Stone, 20);
        s.Castle.Inventory.SetCountOf(Good.Lumber, 6);
        s.Map.SetObject(s.Map.Position(29, 22), Map.Object.Tree0, -1);
        var opening = Advice(s);
        foreach (var key in new[] { "lumberjack", "sawmill", "forester" })
        {
            if (key == "forester")
            {
                s.LinkToCastle(s.PlaceReady(30, 24, Works.Lumberjack));
                opening = Advice(s);
            }
            var site = opening.Single(h => h.Key == key).Position;
            Assert.IsTrue(s.Map.Distance(site, s.Castle.Position) >= 5, key);
            Assert.IsTrue(s.Game.CanBuildBuilding(site, Enum.Parse<Works>(key, true), s.Defender));
        }
    }

    [TestMethod]
    public void AdvisorPlansFieldsAndSurveyDuringConstructionButNeverPigsOnStartingGrain()
    {
        var s = new Scenario((map, tiles) => tiles[map.Position(29, 29)].TypeUp = Map.Terrain.Tundra0);
        s.Castle.Inventory.SetCountOf(Good.Plank, 40);
        s.Castle.Inventory.SetCountOf(Good.Stone, 20);
        s.Castle.Inventory.SetCountOf(Good.Wheat, 50);
        s.Castle.Inventory.SetCountOf(Good.Coal, 10);
        s.Castle.Inventory.SetCountOf(Good.IronOre, 10);
        s.Map.SetObject(s.Map.Position(28, 22), Map.Object.Tree0, -1);
        s.Map.SetObject(s.Map.Position(35, 22), Map.Object.Stone0, -1);
        for (uint x = 14; x <= 47; x++)
            for (uint y = 16; y <= 32; y++) s.Map.SetOwner(s.Map.Position(x, y), 0);
        var wood = s.PlaceReady(28, 24, Works.Lumberjack);
        s.LinkToCastle(wood);
        var mill = s.PlaceReady(32, 24, Works.Sawmill);
        s.LinkBuildings(wood, mill);
        var stone = s.Game.PlaceBuilding(s.Map.Position(36, 24), Works.Stonecutter, s.Defender);
        s.LinkBuildings(mill, stone);
        var advice = Advice(s);
        Assert.IsFalse(stone.IsDone);
        Assert.IsTrue(advice.Any(h => h.Key == "farm"));
        Assert.IsTrue(advice.Any(h => h.Key == "geologist"));
        Assert.IsFalse(advice.Any(h => h.Key is "coalMine" or "ironMine" or "pigFarm"));
        s.Castle.Inventory.SetCountOf(Good.Plank, 1);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "farm"));
        s.Castle.Inventory.SetCountOf(Good.Plank, 40);
        while (!stone.IsDone) stone.BuildProgress();
        var butcher = s.PlaceReady(40, 24, Works.Butcher);
        s.LinkBuildings(stone, butcher);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "pigFarm"));
        var farm = s.PlaceReady(44, 24, Works.Farm);
        s.LinkBuildings(butcher, farm);
        Assert.IsTrue(Advice(s).Any(h => h.Key == "pigFarm"));
    }

    [TestMethod]
    public void AdvisorWoodlandSurvey()
    {
        if (Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_WOOD") is not { Length: > 0 } path) return;
        using var output = File.CreateText(path);
        output.WriteLine("seed,key,distance,trees,x,y,large");
        var random = new System.Random(197);
        for (int i = 0; i < 64; ++i)
        {
            string seed = new string(Enumerable.Range(0, 16).Select(_ => (char)('1' + random.Next(8))).ToArray());
            var game = HeadlessGame.Create(seed);
            try
            {
                var player = game.GetPlayer(0);
                game.SetSpeed(10);
                for (int n = 0; n < 8000 && !player.HasCastle; n++) game.Update();
                Assert.IsTrue(player.HasCastle, seed);
                player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                player.AI = null;
                var castle = game.StandingCastle(player);
                for (int n = 0; n < 2000 && !castle.IsDone; n++) game.Update();
                castle.Inventory.SetCountOf(Good.Lumber, 6);
                foreach (var h in SettlementAdvisor.Evaluate(game, player))
                {
                    if (h.Key is not ("sawmill" or "lumberjack")) continue;
                    var map = game.Map;
                    var p = h.Position;
                    Assert.IsTrue(game.CanBuildBuilding(p, h.Key == "sawmill" ? Works.Sawmill : Works.Lumberjack, player));
                    output.WriteLine($"{seed},{h.Key},{map.Distance(castle.Position,p)},{BeginnerHints.CountTrees(map,p)},{p % map.Columns},{p / map.Columns},{game.CanBuildBuilding(p, Works.WeaponSmith, player)}");
                }
            }
            finally { game.Close(); }
        }
    }
}
