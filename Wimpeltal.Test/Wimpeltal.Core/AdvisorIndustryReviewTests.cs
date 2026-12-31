using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static AdvisorHint IndustryFirst(Scenario s, string key)
    {
        var hints = Advice(s, $"AdvisorIndustryReview_{key}");
        var first = hints.FirstOrDefault();
        Assert.AreEqual(key, first.Key, string.Join(", ", hints.Select(h => h.Key)));
        Assert.AreEqual(1, hints.Count(h => h.Key == key));
        if (key is "lumberjack" or "sawmill" or "arena" or "pigsNeedFarm" or "moveFishery" or "ironMine" or "geologist" or "weaponSmith" &&
            Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_BUILD") is { Length: > 0 } directory)
            Assert.IsTrue(GameStore.Instance.Save(System.IO.Path.Combine(directory, key + ".save"), s.Game));
        Console.WriteLine($"{s.Game.GameTime}s {key} {s.Map.PositionColumn(first.Position)},{s.Map.PositionRow(first.Position)}");
        return first;
    }

    static void FollowIndustryOrder(Scenario s, string key, Works type)
    {
        var hint = IndustryFirst(s, key);
        Assert.AreEqual(type, hint.BuildType, key);
        Assert.IsTrue(s.Game.BuildBuilding(hint.Position, type, s.Defender), key);
        Assert.IsFalse(Advice(s).Any(h => h.Key == key), key);
    }

    static Building IndustryChain(Scenario s, params Works[] types)
    {
        uint x = 36;
        var previous = s.Game.GetBuildingAtPosition(s.Map.Position(x, 24));
        foreach (var type in types)
        {
            x += 4;
            var next = type == Works.Tower ? s.AddTower(x, 24, 4) : s.PlaceReady(x, 24, type);
            s.LinkBuildings(previous, next);
            previous = next;
        }
        return previous;
    }

    [TestMethod]
    [DataRow("lumberjack")]
    [DataRow("stonecutter")]
    [DataRow("sawmill")]
    [DataRow("forester")]
    public void AdvisorIndustryReviewOpening(string key)
    {
        var s = new Scenario();
        s.Castle.Inventory.SetCountOf(Good.Plank, 20);
        s.Castle.Inventory.SetCountOf(Good.Stone, 10);
        if (key == "stonecutter")
            s.Map.SetObject(s.Map.Position(26, 22), Map.Object.Stone0, -1);
        else
            s.Map.SetObject(s.Map.Position(27, 21), Map.Object.Tree0, -1);
        if (key is "sawmill" or "forester")
        {
            var wood = s.PlaceReady(28, 24, Works.Lumberjack);
            s.LinkToCastle(wood);
            if (key == "forester") s.LinkBuildings(wood, s.PlaceReady(32, 24, Works.Sawmill));
        }
        FollowIndustryOrder(s, key, Enum.Parse<Works>(key, true));
    }

    [TestMethod]
    [DataRow("farm", (int)Works.Mill)]
    [DataRow("pigsNeedFarm", (int)Works.PigFarm)]
    [DataRow("mill", (int)Works.Baker)]
    [DataRow("baker", (int)Works.Mill)]
    [DataRow("pigFarm", (int)Works.Butcher)]
    [DataRow("butcher", (int)Works.PigFarm)]
    [DataRow("brewery", (int)Works.Tavern)]
    public void AdvisorIndustryReviewFood(string key, int consumer)
    {
        var s = AdvisorSettlement();
        if (key is "farm" or "pigsNeedFarm") IndustryChain(s, (Works)consumer);
        else IndustryChain(s, Works.Farm, (Works)consumer);
        FollowIndustryOrder(s, key, key == "pigsNeedFarm" ? Works.Farm : Enum.Parse<Works>(key, true));
    }

    [TestMethod]
    [DataRow("fisher")]
    [DataRow("moveFishery")]
    [DataRow("dryFishery")]
    public void AdvisorIndustryReviewShore(string key)
    {
        var s = AdvisorSettlement((map, tiles) =>
        {
            CoalSeam(map, tiles, 40);
            void Lake(uint start)
            {
                for (uint x = start; x <= start + 4; ++x)
                    for (uint y = 28; y <= 31; ++y)
                        tiles[map.Position(x, y)].TypeDown = tiles[map.Position(x, y)].TypeUp = Map.Terrain.Water0;
            }
            if (key != "fisher") Lake(33);
            if (key != "dryFishery") Lake(26);
        });
        s.Map.SetFishHabitat([], stock: true);
        uint site = s.Map.Position(36, 27);
        if (key == "fisher") IndustryChain(s, Works.CoalMine);
        else Assert.IsTrue(s.Game.BuildBuilding(site, Works.Fisher, s.Defender));
        if (key == "dryFishery") Assert.AreEqual(site, IndustryFirst(s, key).Position);
        else FollowIndustryOrder(s, key, Works.Fisher);
    }

    [TestMethod]
    [DataRow("geologist", (int)Map.Minerals.Iron, (int)Map.Object.None)]
    [DataRow("ironMine", (int)Map.Minerals.Iron, (int)Map.Object.SignLargeIron)]
    [DataRow("coalMine", (int)Map.Minerals.Coal, (int)Map.Object.SignLargeCoal)]
    [DataRow("goldMine", (int)Map.Minerals.Gold, (int)Map.Object.SignLargeGold)]
    [DataRow("stoneMine", (int)Map.Minerals.Stone, (int)Map.Object.SignLargeStone)]
    public void AdvisorIndustryReviewSurveyAndShafts(string key, int mineral, int marker)
    {
        var s = AdvisorSettlement((map, tiles) =>
        {
            var seam = tiles[map.Position(29, 29)];
            seam.TypeUp = Map.Terrain.Tundra0;
            seam.Mineral = (Map.Minerals)mineral;
            seam.ResourceAmount = 12;
        });
        var site = s.Map.Position(29, 29);
        s.Map.SetObject(site, (Map.Object)marker, -1);
        s.Castle.Inventory.SetCountOf(Good.Flour, 5);
        s.Castle.Inventory.SetCountOf(Good.Wheat, 5);
        if (key == "stoneMine")
        {
            s.Castle.Inventory.SetCountOf(Good.Stone, 3);
            s.Map.SetObject(s.Map.Position(35, 22), Map.Object.None, -1);
            IndustryChain(s, Works.Mill, Works.Baker);
        }
        else
        {
            IndustryChain(s, Works.Mill, Works.Baker, key == "goldMine" ? Works.GoldSmelter : Works.SteelSmelter);
            if (key != "coalMine") s.Castle.Inventory.SetCountOf(Good.Coal, 5);
        }
        if (key == "geologist")
        {
            var survey = IndustryFirst(s, key);
            Assert.AreEqual(Works.None, survey.BuildType);
            Assert.IsTrue(s.Game.SendGeologist(s.Defender, survey.Position));
            Assert.IsFalse(Advice(s).Any(h => h.Key == key));
        }
        else
        {
            var shaft = IndustryFirst(s, key);
            Assert.AreEqual(Enum.Parse<Works>(key, true), shaft.BuildType);
            Assert.IsTrue(Enumerable.Range(0, 32).Any(i => s.Map.PositionAddSpirally(shaft.Position, (uint)i) == site));
            Assert.IsTrue(s.Game.BuildBuilding(shaft.Position, Enum.Parse<Works>(key, true), s.Defender));
            Assert.IsFalse(Advice(s).Any(h => h.Key == key));
        }
    }

    [TestMethod]
    [DataRow("steelSmelter")]
    [DataRow("goldSmelter")]
    [DataRow("weaponSmith")]
    [DataRow("bowyer")]
    public void AdvisorIndustryReviewSmiths(string key)
    {
        var s = AdvisorSettlement();
        s.Castle.Inventory.SetCountOf(Good.Wheat, 6);
        s.Castle.Inventory.SetCountOf(Good.Flour, 6);
        s.Castle.Inventory.SetCountOf(Good.Coal, 6);
        switch (key)
        {
            case "steelSmelter":
                IndustryChain(s, Works.Mill, Works.Baker, Works.WeaponSmith);
                s.Castle.Inventory.SetCountOf(Good.IronOre, 4);
                break;
            case "goldSmelter":
                var tower = IndustryChain(s, Works.Mill, Works.Baker, Works.Tower, Works.Tower);
                tower.StockInit(1, Good.GoldBar, 4);
                tower.RequestedSerfReached(s.Game.GetSerf(tower.FirstKnight));
                s.Game.AddGoldTotal(40);
                s.Defender.RefreshKnightMorale();
                s.Castle.Inventory.SetCountOf(Good.GoldOre, 4);
                s.Castle.Inventory.SetCountOf(Good.GoldBar, 0);
                break;
            case "weaponSmith":
                IndustryChain(s, Works.Mill, Works.Baker, Works.SteelSmelter);
                s.Castle.Inventory.SetCountOf(Good.Sword, 0);
                s.Castle.Inventory.SetCountOf(Good.Shield, 0);
                s.Castle.Inventory.SetCountOf(Good.Steel, 4);
                break;
            default:
                IndustryChain(s, Works.Mill, Works.Baker);
                Assert.IsTrue(s.Castle.TryBuildBowTower());
                s.Castle.Inventory.SetCountOf(Good.Steel, 4);
                break;
        }
        FollowIndustryOrder(s, key, Enum.Parse<Works>(key, true));
    }

    [TestMethod]
    [DataRow(5, "stock", (int)Works.Stock)]
    [DataRow(7, "tavern", (int)Works.Tavern)]
    public void AdvisorIndustryReviewCampaignLandmarks(int mission, string key, int type)
    {
        var s = AdvisorSettlement();
        var outer = IndustryChain(s, Works.Farm, Works.Mill, Works.Baker);
        var previous = outer;
        if (key == "stock")
            for (uint x = 52; x <= 60; x += 4)
            {
                var tower = s.AddTower(x, 24, 2);
                s.LinkBuildings(previous, tower);
                previous = tower;
            }
        else s.LinkBuildings(outer, s.PlaceReady(52, 24, Works.Brewery));
        var inv = s.Castle.Inventory;
        inv.SetCountOf(Good.Beer, 4);
        Assert.IsFalse(Advice(s).Any(h => h.Key == key));
        s.Game.SetGameType((int)Game.GameType.Mission, mission - 1);
        s.Game.StartMissionGoals();
        if (key == "tavern")
        {
            inv.SetCountOf(Good.Beer, 0);
            Assert.IsFalse(Advice(s).Any(h => h.Key == key));
            inv.SetCountOf(Good.Beer, 4);
            s.Defender.BeerTavern = 0;
            Assert.IsFalse(Advice(s).Any(h => h.Key == key));
            s.Defender.BeerTavern = 32750;
        }
        var cost = s.Game.Project.Find((Works)type).Recipe;
        inv.SetCountOf(Good.Stone, cost.Stones - 1);
        Assert.IsFalse(Advice(s).Any(h => h.Key == key));
        inv.SetCountOf(Good.Stone, cost.Stones);
        var first = IndustryFirst(s, key);
        Assert.IsTrue(s.Map.Distance(first.Position, outer.Position) < s.Map.Distance(first.Position, s.Castle.Position));
        Assert.IsTrue(s.Game.BuildBuilding(first.Position, (Works)type, s.Defender));
        Assert.IsTrue(s.Game.GetBuildingAtPosition(first.Position).IsMonument);
        Assert.IsFalse(Advice(s).Any(h => h.Key == key));
    }

    [TestMethod]
    public void AdvisorIndustryReviewTavernsNeedBeerAndStopAtMissionTarget()
    {
        var s = AdvisorSettlement();
        s.Game.SetGameType((int)Game.GameType.Mission, 11);
        s.Game.StartMissionGoals();
        var baker = IndustryChain(s, Works.Farm, Works.Mill, Works.Baker);
        var before = Advice(s);
        Assert.IsTrue(before.Any(h => h.Key == "brewery"));
        Assert.IsFalse(before.Any(h => h.Key == "tavern"));
        var brewery = s.PlaceReady(52, 24, Works.Brewery);
        s.LinkBuildings(baker, brewery);
        s.Castle.Inventory.SetCountOf(Good.Beer, 4);
        var inn = s.PlaceReady(56, 24, Works.Tavern);
        s.LinkBuildings(brewery, inn);
        var next = Advice(s).Single(h => h.Key == "tavern");
        Assert.IsTrue(s.Map.Distance(next.Position, inn.Position) > 5);
        var second = s.Game.PlaceBuilding(s.Map.Position(60, 24), Works.Tavern, s.Defender);
        s.LinkBuildings(inn, second);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "tavern"));
        while (!second.IsDone) second.BuildProgress();
        Assert.IsFalse(Advice(s).Any(h => h.Key == "tavern"));
    }

    [TestMethod]
    public void AdvisorIndustryReviewPriority()
    {
        var s = new Scenario();
        var saw = s.Game.PlaceBuilding(s.Map.Position(28, 24), Works.Sawmill, s.Defender);
        var house = s.Game.PlaceBuilding(s.Map.Position(32, 24), Works.Residence, s.Defender);
        s.Castle.Inventory.SetCountOf(Good.Lumber, 3);
        s.Castle.Inventory.SetCountOf(Good.Plank, Player.GetMaterialsToDeliver(saw, 0));
        s.LinkToCastle(saw);
        s.LinkBuildings(saw, house);
        saw.DoneLeveling();
        Assert.AreEqual(saw.Position, IndustryFirst(s, "prioritize").Position);
        Assert.IsTrue(saw.SetConstructionPriority(true));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "prioritize"));
    }

    [TestMethod]
    [DataRow((int)Works.Farm, (int)Works.Mill, (int)Works.Baker)]
    [DataRow((int)Works.Farm, (int)Works.PigFarm, (int)Works.Butcher)]
    [DataRow((int)Works.Mill, (int)Works.Farm, (int)Works.Baker)]
    [DataRow((int)Works.PigFarm, (int)Works.Farm, (int)Works.Butcher)]
    public void AdvisorIndustryReviewPrioritizeLastFoodLink(int missing, int producer, int consumer)
    {
        var s = AdvisorSettlement((map, tiles) => CoalSeam(map, tiles, 40));
        var previous = IndustryChain(s, Works.CoalMine, (Works)producer);
        var site = s.Game.PlaceBuilding(s.Map.Position(48, 24), (Works)missing, s.Defender);
        var rival = s.Game.PlaceBuilding(s.Map.Position(52, 24), Works.Residence, s.Defender);
        s.LinkBuildings(previous, site);
        s.LinkBuildings(site, rival);
        site.DoneLeveling();
        rival.DoneLeveling();
        s.Castle.Inventory.SetCountOf(Good.Stone, Player.GetMaterialsToDeliver(site, 1));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "prioritize"), "No one can turn the output into food yet.");
        s.LinkBuildings(rival, s.PlaceReady(56, 24, (Works)consumer));
        Assert.AreEqual(site.Position, IndustryFirst(s, "prioritize").Position);
        s.Castle.Inventory.SetCountOf(Good.Bread, 8);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "prioritize"));
    }

    [TestMethod]
    public void AdvisorIndustryReviewArenaWaitsForTwoTrainingPartnersAndTime()
    {
        var s = AdvisorSettlement();
        s.Advance(1199 - s.Game.GameTime);
        for (uint i = 0; i < 10; ++i) s.Map.SetObject(s.Map.Position(22 + i, 20), Map.Object.Tree0, -1);
        s.Castle.Inventory.SetCountOf(Good.Plank, 30);
        s.Castle.Inventory.SetCountOf(Good.Stone, 20);
        s.Castle.Inventory.SetCountOf(Good.Wheat, 6);
        IndustryChain(s, Works.Mill, Works.Baker, Works.Tower, Works.Tower);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "arena"));
        s.Advance(1);
        FollowIndustryOrder(s, "arena", Works.TrainingArena);
    }

    [TestMethod]
    public void AdvisorIndustryReviewExtraArena()
    {
        var s = AdvisorSettlement();
        IndustryChain(s, Works.TrainingArena);
        var extra = s.Game.PlaceBuilding(s.Map.Position(44, 24), Works.TrainingArena, s.Defender);
        Assert.AreEqual(extra.Position, IndustryFirst(s, "earlyArena").Position);
        while (!extra.IsDone) extra.BuildProgress();
        Assert.IsFalse(Advice(s).Any(h => h.Key == "earlyArena"));
    }

    [TestMethod]
    public void AdvisorIndustryReviewBowPostNeedsSteelBeforeBows()
    {
        var s = AdvisorSettlement();
        IndustryChain(s, Works.Farm, Works.Mill, Works.Baker);
        s.Castle.Inventory.SetCountOf(Good.IronOre, 5);
        s.Castle.Inventory.SetCountOf(Good.Coal, 5);
        s.Castle.Inventory.SetCountOf(Good.Steel, 0);
        Assert.IsFalse(Advice(s).Any(h => h.Key is "steelSmelter" or "bowyer"));
        Assert.IsTrue(s.Castle.TryBuildBowTower());
        Assert.IsFalse(Advice(s).Any(h => h.Key == "bowyer"));
        FollowIndustryOrder(s, "steelSmelter", Works.SteelSmelter);
    }

    [TestMethod]
    [DataRow("feedMine")]
    [DataRow("hungryMine")]
    [DataRow("pauseMine")]
    [DataRow("resumeMine")]
    public void AdvisorIndustryReviewMineManagement(string key)
    {
        var s = new Scenario((map, tiles) => CoalSeam(map, tiles, 28));
        var mine = s.PlaceReady(28, 24, Works.CoalMine);
        s.LinkToCastle(mine);
        switch (key)
        {
            case "feedMine":
                s.Defender.FoodCoalmine = 0;
                s.Castle.Inventory.SetCountOf(Good.Bread, 8);
                break;
            case "hungryMine":
                s.Advance(1800, () => mine.AssignedWorker?.MiningSubstate == 1 && mine.AssignedWorker.Animation == 98);
                s.LinkBuildings(mine, s.PlaceReady(32, 24, Works.Baker));
                s.Castle.Inventory.SetCountOf(Good.Flour, 3);
                break;
            case "pauseMine":
                s.Advance(300, () => mine.HasSerf);
                s.Castle.Inventory.SetCountOf(Good.Coal, 35);
                var flag = s.Game.GetFlag(mine.FlagIndex);
                for (int i = 0; i < Serf.OverloadedRoadBacklog; i++)
                    Assert.IsTrue(flag.DropResource(Good.Coal, s.Castle.FlagIndex));
                break;
            default:
                s = AdvisorSettlement((map, tiles) => CoalSeam(map, tiles, 44));
                mine = IndustryChain(s, Works.SteelSmelter, Works.CoalMine);
                Assert.IsTrue(mine.SetMinePaused(true));
                s.Castle.Inventory.SetCountOf(Good.Bread, 8);
                break;
        }
        Assert.AreEqual(mine.Position, IndustryFirst(s, key).Position);
        if (key == "feedMine") s.Defender.FoodCoalmine = 32750;
        else if (key == "hungryMine")
        {
            s.Castle.Inventory.SetCountOf(Good.Bread, 3);
            s.Advance(300, () => mine.GetRequestedInStock(0) > 0);
            Assert.IsTrue(mine.GetRequestedInStock(0) > 0);
        }
        else Assert.IsTrue(mine.SetMinePaused(key == "pauseMine"));
        Assert.IsFalse(Advice(s).Any(h => h.Key == key));
    }
}
