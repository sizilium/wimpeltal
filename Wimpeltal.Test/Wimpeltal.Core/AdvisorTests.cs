using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static readonly object adviceTraceLock = new();

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AdvisorWaitsForIncomingKnightsEvenWithoutALetter()
    {
        var s = AdvisorSettlement();
        var tower = s.AddTower(40, 24, 2);
        Assert.IsFalse(s.Defender.UnderAttackForAdvice());
        var enemy = s.AddAttacker(tower, s.Map.Position(45, 24), wait: true);
        Assert.IsTrue(s.Defender.UnderAttackForAdvice());
        Assert.IsFalse(s.Game.GetPlayer(enemy.Player).UnderAttackForAdvice());
        s.Game.DeleteSerf(enemy);
        Assert.IsFalse(s.Defender.UnderAttackForAdvice());
        s.Defender.ResetUnderAttackNotificationTime(tower.Position);
        Assert.IsTrue(s.Defender.UnderAttackForAdvice());
        s.Advance(25);
        Assert.IsFalse(s.Defender.UnderAttackForAdvice());
        s.Game.Close();
    }

    static AdvisorHint[] Advice(Scenario s, [System.Runtime.CompilerServices.CallerMemberName] string scene = "")
    {
        var result = SettlementAdvisor.Evaluate(s.Game, s.Defender).ToArray();
        // Optional capture of real ranked candidates for Web/advisor_matrix.py.
        if (Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_TRACE") is { Length: > 0 } path)
        {
            var rows = result.Select(h =>
                $"{h.Key},{h.Position},{h.Priority},{h.Zone},{h.Subject},{(int)h.End},{(int)h.Resource},{h.ResourceType}");
            lock (adviceTraceLock)
                File.AppendAllText(path, $"{scene}|{s.Game.GameTime}|{string.Join(";", rows)}{Environment.NewLine}");
        }
        return result;
    }

    static void CoalSeam(Map map, Map.LandscapeTile[] tiles, uint x)
    {
        var seam = tiles[map.Position(x, 24)];
        seam.Mineral = Map.Minerals.Coal;
        seam.ResourceAmount = 20;
    }

    static Scenario AdvisorSettlement(Action<Map, Map.LandscapeTile[]> terrain = null)
    {
        var s = new Scenario(terrain);
        for (uint x = 14; x <= 55; x++)
            for (uint y = 16; y <= 32; y++) s.Map.SetOwner(s.Map.Position(x, y), 0);
        s.Castle.Inventory.SetCountOf(Good.Plank, 30);
        s.Castle.Inventory.SetCountOf(Good.Stone, 20);
        for (uint i = 0; i < 10; ++i) s.Map.SetObject(s.Map.Position(22 + i, 20), Map.Object.Tree0, -1);
        s.Map.SetObject(s.Map.Position(35, 22), Map.Object.Stone0, -1);
        var a = s.PlaceReady(28, 24, Works.Lumberjack);
        var b = s.PlaceReady(32, 24, Works.Sawmill);
        var c = s.PlaceReady(36, 24, Works.Stonecutter);
        s.LinkToCastle(a);
        s.LinkBuildings(a, b);
        s.LinkBuildings(b, c);
        return s;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AdvisorOpeningFindsUsableSitesAndDetectsExistingOrders()
    {
        var s = new Scenario();
        s.Map.SetObject(s.Map.Position(21, 24), Map.Object.Tree0, -1);
        s.Map.SetObject(s.Map.Position(26, 22), Map.Object.Stone0, -1);
        var hints = Advice(s);
        var wood = hints.Single(h => h.Key == "lumberjack");
        var stone = hints.Single(h => h.Key == "stonecutter");
        Assert.IsTrue(s.Game.CanBuildBuilding(wood.Position, Works.Lumberjack, s.Defender));
        Assert.IsTrue(s.Game.CanBuildBuilding(stone.Position, Works.Stonecutter, s.Defender));
        Assert.IsTrue(BeginnerHints.CountTrees(s.Map, wood.Position) > 0);
        Assert.IsTrue(s.Game.BuildBuilding(wood.Position, Works.Lumberjack, s.Defender));
        var next = Advice(s);
        Assert.IsFalse(next.Any(h => h.Key == "lumberjack"));
        var connection = next.Single(h => h.Key == "road");
        Assert.AreEqual(Works.None, connection.BuildType);
        Assert.AreEqual(s.Map.MoveDownRight(wood.Position), connection.Position);
        Assert.AreEqual(s.Map.MoveDownRight(s.Castle.Position), connection.End);
        Assert.IsFalse(next.Any(h => h.Key == "sawmill"), "No logs and no connected lumberjack yet.");
        var link = Pathfinder.FindShortestPath(s.Map, s.Map.MoveDownRight(s.Castle.Position),
            s.Map.MoveDownRight(wood.Position), landOnly: true);
        Assert.IsTrue(s.Game.BuildRoad(link, s.Defender));
        s.Advance(300, () => s.Game.GetBuildingAtPosition(wood.Position).IsDone);
        var mill = Advice(s).Single(h => h.Key == "sawmill");
        Assert.IsTrue(s.Game.BuildBuilding(mill.Position, Works.Sawmill, s.Defender));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "sawmill"));
        s.Game.SetGameType((int)Game.GameType.Tutorial, 1);
        Assert.IsEmpty(Advice(s));
    }

    [TestMethod]
    public void AdvisorChecksEarlyProjectsAndMissionUnlocks()
    {
        var s = new Scenario();
        s.Game.SetGameType((int)Game.GameType.Mission, 1);
        Assert.IsFalse(Advice(s).Any(h => h.Key is "residence" or "earlyResidence" or "arena" or "bowyer"));
        s.Game.SetGameType((int)Game.GameType.Mission, 2);
        var house = s.Game.PlaceBuilding(s.Map.Position(28, 24), Works.Residence, s.Defender);
        Assert.AreEqual(house.Position, Advice(s).Single(h => h.Key == "earlyResidence").Position);
        s.Game.SetGameType((int)Game.GameType.Mission, 4);
        s.PlaceReady(20, 24, Works.TrainingArena);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "earlyArena"));
        var extra = s.Game.PlaceBuilding(s.Map.Position(24, 20), Works.TrainingArena, s.Defender);
        Assert.AreEqual(extra.Position, Advice(s).Single(h => h.Key == "earlyArena").Position);
        s.Game.SetGameType((int)Game.GameType.Mission, 1);
        Assert.IsFalse(Advice(s).Any(h => h.Key is "earlyResidence" or "earlyArena"));
    }

    [TestMethod]
    public void AdvisorProposesGrainForPigsOnlyWhileMissing()
    {
        var s = AdvisorSettlement();
        var pigs = s.PlaceReady(40, 24, Works.PigFarm);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), pigs);
        var farm = Advice(s).Single(h => h.Key == "pigsNeedFarm");
        Assert.IsTrue(s.Game.BuildBuilding(farm.Position, Works.Farm, s.Defender));
        Assert.IsFalse(Advice(s).Any(h => h.Key is "farm" or "pigsNeedFarm"));
    }

    [TestMethod]
    public void AdvisorCampaignNeedsFreshGrainEvenWithWheatInTheStore()
    {
        var s = AdvisorSettlement();
        s.Game.SetGameType((int)Game.GameType.Mission, 2);
        s.Game.StartMissionGoals();
        s.Castle.Inventory.SetCountOf(Good.Wheat, 6);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), s.PlaceReady(40, 24, Works.PigFarm));
        Assert.IsTrue(Advice(s).Any(h => h.Key == "pigsNeedFarm"));
        s.Game.RecordMissionGoods(Good.Wheat, s.Defender.Index, 16);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "pigsNeedFarm"));
    }

    [TestMethod]
    public void AdvisorCampaignProtectsTheRequiredResidence()
    {
        var s = AdvisorTightSpace(false, Works.Sawmill, out _);
        Assert.IsTrue(Advice(s).Any(h => h.Key == "clearHouseSawmill"));
        s.Game.SetGameType((int)Game.GameType.Mission, 3);
        s.Game.StartMissionGoals();
        Assert.IsFalse(Advice(s).Any(h => h.Key == "clearHouseSawmill"));
    }

    [TestMethod]
    [DataRow((int)Works.Mill, "baker", "farm")]
    [DataRow((int)Works.PigFarm, "butcher", "pigsNeedFarm")]
    public void AdvisorRepairsTheFirstBrokenLinkBeforeAddingConsumers(int trade, string consumer, string first)
    {
        var s = AdvisorSettlement();
        var factory = s.PlaceReady(40, 24, (Works)trade);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), factory);
        foreach (var ware in new[] { Good.Wheat, Good.Flour, Good.Pig }) s.Castle.Inventory.SetCountOf(ware, 0);
        var before = Advice(s);
        Assert.IsTrue(before.Any(h => h.Key == first));
        Assert.IsFalse(before.Any(h => h.Key == consumer));
        var farm = s.PlaceReady(44, 24, Works.Farm);
        Assert.IsFalse(Advice(s).Any(h => h.Key == consumer));
        Assert.AreEqual(s.Map.MoveDownRight(farm.Position), Advice(s).Single(h => h.Key == "road").Position);
        s.LinkBuildings(factory, farm);
        Assert.IsTrue(Advice(s).Any(h => h.Key == consumer));
        for (uint i = 7; i <= 38; ++i)
        {
            uint plot = s.Map.PositionAddSpirally(farm.Position, i);
            if (s.Map.Paths(plot) == 0 && s.Map.GetObject(plot) == Map.Object.None)
                s.Map.SetObject(plot, Map.Object.Tree0, -1);
        }
        Assert.IsFalse(Advice(s).Any(h => h.Key == consumer), "A farm without fields cannot supply this chain.");
        Assert.IsTrue(Advice(s).Any(h => h.Key == first));
    }

    [TestMethod]
    public void AdvisorSuggestsFoodProductionBeforeLookingForTheRoadAndHonoursAllocation()
    {
        var s = AdvisorSettlement((map, tiles) => CoalSeam(map, tiles, 40));
        var mine = s.PlaceReady(40, 24, Works.CoalMine);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), mine);
        foreach (var food in new[] { Good.Fish, Good.Bread, Good.Meat, Good.Wheat, Good.Flour })
            s.Castle.Inventory.SetCountOf(food, 0);
        s.Advance(1800, () => mine.AssignedWorker?.MiningSubstate == 1 && mine.AssignedWorker.Animation == 98);
        Assert.AreEqual(98, mine.AssignedWorker.Animation);
        var hints = Advice(s);
        Assert.IsFalse(hints.Any(h => h.Key == "hungryMine"));
        Assert.IsTrue(hints.Any(h => h.Key == "farm"));
        s.Defender.FoodCoalmine = 0;
        var feed = Advice(s).Single(h => h.Key == "feedMine");
        Assert.AreEqual(mine.Position, feed.Position);
        Assert.AreEqual(1, feed.Zone);
        // Let the changed allocation reach the mine before offering fresh bread.
        s.Advance(5, () => false);
        s.Castle.Inventory.SetCountOf(Good.Bread, 8);
        for (uint i = 0; i < 10; ++i) s.Map.SetObject(s.Map.Position(22 + i, 20), Map.Object.Tree0, -1);
        Assert.AreEqual("feedMine", Advice(s).First().Key);
        var saved = ReloadGame(s.Game);
        try
        {
            Assert.AreEqual("feedMine", SettlementAdvisor.Evaluate(saved, saved.GetPlayer(0)).First().Key);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_FOOD") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
        }
        finally { saved.Close(); }
        Assert.IsTrue(mine.SetMinePaused(true));
        Assert.IsFalse(Advice(s).Any(h => h.Key is "hungryMine" or "feedMine"));
        Assert.IsTrue(mine.SetMinePaused(false));
        s.Map.RemoveGroundDeposit(mine.Position, (int)s.Map.GetResourceAmount(mine.Position));
        Assert.IsFalse(Advice(s).Any(h => h.Key is "hungryMine" or "feedMine"));
    }

    [TestMethod]
    public void AdvisorResumesOnlyANeededAndSuppliableMineBeforeTheSmelter()
    {
        var s = AdvisorSettlement((map, tiles) =>
        {
            var tile = tiles[map.Position(40, 24)];
            tile.Mineral = Map.Minerals.Iron;
            tile.ResourceAmount = 10;
        });
        var iron = s.PlaceReady(40, 24, Works.IronMine);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), iron);
        s.LinkBuildings(iron, s.PlaceReady(44, 24, Works.WeaponSmith));
        s.Castle.Inventory.SetCountOf(Good.Coal, 4);
        s.Castle.Inventory.SetCountOf(Good.IronOre, 0);
        s.Castle.Inventory.SetCountOf(Good.Steel, 0);
        s.Castle.Inventory.SetCountOf(Good.Fish, 8);
        Assert.IsTrue(iron.SetMinePaused(true));
        var hints = Advice(s);
        Assert.AreEqual(iron.Position, hints.Single(h => h.Key == "resumeMine").Position);
        Assert.IsFalse(hints.Any(h => h.Key is "steelSmelter" or "ironMine"));
        Assert.IsTrue(iron.SetMinePaused(false));
        Assert.IsTrue(Advice(s).Any(h => h.Key == "steelSmelter"));
        Assert.IsTrue(iron.SetMinePaused(true));
        s.Castle.Inventory.SetCountOf(Good.IronOre, 20);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "resumeMine"));
    }

    [TestMethod]
    public void AdvisorExpansionActuallyReachesTheMissingWood()
    {
        var s = new Scenario();
        s.Castle.Inventory.SetCountOf(Good.Plank, 20);
        s.Castle.Inventory.SetCountOf(Good.Stone, 20);
        for (int i = 0; i < 3; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "expand"), "No forest anywhere.");
        s.Map.SetObject(s.Map.Position(40, 24), Map.Object.Tree0, -1);
        var hints = Advice(s);
        Assert.IsFalse(hints.Any(h => h.Key == "lumberjack"));
        var hut = hints.Single(h => h.Key == "expand");
        Assert.AreEqual(Works.Hut, hut.BuildType);
        Assert.AreEqual(Works.Lumberjack, hut.ResourceType);
        Assert.AreEqual(s.Map.Position(40, 24), hut.Resource);
        var saved = ReloadGame(s.Game);
        try
        {
            Assert.AreEqual(hut, SettlementAdvisor.Evaluate(saved, saved.GetPlayer(0)).First());
            if (Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_EXPAND") is { } file)
                Assert.IsTrue(GameStore.Instance.Save(file, s.Game));
        }
        finally { saved.Close(); }
        Assert.IsTrue(s.Game.BuildBuilding(hut.Position, Works.Hut, s.Defender));
        var gate = s.Map.MoveDownRight(hut.Position);
        Assert.AreEqual(gate, Advice(s).Single(h => h.Key == "road").Position);
        var path = Pathfinder.FindShortestPath(s.Map, s.Map.MoveDownRight(s.Castle.Position), gate, landOnly: true);
        Assert.IsTrue(s.Game.BuildRoad(path, s.Defender));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "expand"));
        var post = s.Game.GetBuildingAtPosition(hut.Position);
        s.Advance(900, post.HasKnight);
        Assert.IsTrue(post.HasKnight());
        var wood = Advice(s).Single(h => h.Key == "lumberjack");
        Assert.IsTrue(s.Game.BuildBuilding(wood.Position, Works.Lumberjack, s.Defender));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(4)]
    public void AdvisorSuggestsAPostForTheOpeningGoalOnlyWhenItCanBeManned(int mission)
    {
        var s = AdvisorSettlement();
        s.Game.SetGameType((int)Game.GameType.Mission, mission);
        s.Game.StartMissionGoals();
        s.Defender.SetCastleKnightsWanted(99);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "expand"));
        s.Defender.SetCastleKnightsWanted(1);
        for (int i = 0; i < 3; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
        var hut = Advice(s).Single(h => h.Key == "expand");
        Assert.IsTrue(s.Game.BuildBuilding(hut.Position, Works.Hut, s.Defender));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "expand"));
    }

    [TestMethod]
    public void AdvisorExpansionPrefersAStandOfTreesToALoneTreeAndRechecksTheSource()
    {
        var s = new Scenario();
        s.Castle.Inventory.SetCountOf(Good.Plank, 20);
        s.Castle.Inventory.SetCountOf(Good.Stone, 20);
        for (int i = 0; i < 3; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
        uint lone = s.Map.Position(40, 24);
        s.Map.SetObject(lone, Map.Object.Tree0, -1);
        var first = Advice(s).Single(h => h.Key == "expand");
        Assert.AreEqual(lone, first.Resource);
        for (uint y = 21; y <= 27; y++) s.Map.SetObject(s.Map.Position(9, y), Map.Object.Tree0, -1);
        var better = Advice(s).Single(h => h.Key == "expand");
        Assert.AreNotEqual(first.Position, better.Position);
        Assert.AreEqual(9u, s.Map.PositionColumn(better.Resource));
        Assert.IsTrue(s.Game.CanBuildBuilding(better.Position, Works.Hut, s.Defender));
        for (uint y = 21; y <= 27; y++) s.Map.SetObject(s.Map.Position(9, y), Map.Object.None, -1);
        Assert.AreEqual(first, Advice(s).Single(h => h.Key == "expand"));
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void AdvisorBuildsAWatchOnlyForAMajorityOfClaimableRocks()
    {
        var s = new Scenario();
        s.Castle.Inventory.SetCountOf(Good.Plank, 20);
        s.Castle.Inventory.SetCountOf(Good.Stone, 20);
        uint x = 25;
        while (s.Map.HasOwner(s.Map.Position(x, 24))) ++x;
        var inside = s.Map.Position(x - 2, 24);
        var first = s.Map.Position(x + 1, 24);
        var second = s.Map.Position(x + 1, 26);
        Assert.IsTrue(s.Map.HasOwner(inside));
        Assert.IsFalse(s.Map.HasOwner(second));
        s.Map.SetObject(inside, Map.Object.Stone0, -1);
        s.Map.SetObject(first, Map.Object.Stone0, -1);
        s.Map.SetObject(second, Map.Object.Stone0, -1);
        s.Defender.SetCastleKnightsWanted(99);
        Assert.IsTrue(Advice(s).Any(h => h.Key == "stonecutter"), "No spare garrison");
        s.Defender.SetCastleKnightsWanted(1);
        for (int i = 0; i < 3; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
        s.Map.SetObject(second, Map.Object.None, -1);
        Assert.IsTrue(Advice(s).Any(h => h.Key == "stonecutter"), "Equal counts");
        s.Map.SetObject(second, Map.Object.Stone0, -1);
        s.Map.SetOwner(second, s.Invader.Index);
        Assert.IsTrue(Advice(s).Any(h => h.Key == "stonecutter"), "Foreign rocks are not claimable");
        s.Map.DeleteOwner(second);
        var hints = Advice(s);
        Assert.IsFalse(hints.Any(h => h.Key == "stonecutter"));
        var hut = hints.Single(h => h.Key == "expand");
        Assert.AreEqual(Works.Hut, hut.BuildType);
        Assert.AreEqual(Works.Stonecutter, hut.ResourceType);
        Assert.IsTrue(hut.Resource == first || hut.Resource == second);
        Assert.IsTrue(s.Map.Distance(hut.Position, hut.Resource) <= 8);
        Assert.IsTrue(s.Game.CanBuildBuilding(hut.Position, Works.Hut, s.Defender));
        if (Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_ROCKS") is { } file)
            Assert.IsTrue(GameStore.Instance.Save(file, s.Game));
        Assert.IsTrue(s.Game.BuildBuilding(hut.Position, Works.Hut, s.Defender));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "expand"));
    }

    [TestMethod]
    public void AdvisorDoesNotPromiseRocksBeyondTheFutureQuarry()
    {
        var s = new Scenario();
        s.Castle.Inventory.SetCountOf(Good.Plank, 20);
        s.Castle.Inventory.SetCountOf(Good.Stone, 20);
        for (int i = 0; i < 3; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
        s.Map.SetObject(s.Map.Position(50, 24), Map.Object.Stone0, -1);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "expand" && h.ResourceType == Works.Stonecutter));
    }

    [TestMethod]
    public void AdvisorExpansionPointsToTheStoneAndLeadsToAWorkingQuarry()
    {
        var s = new Scenario();
        s.Castle.Inventory.SetCountOf(Good.Plank, 20);
        s.Castle.Inventory.SetCountOf(Good.Stone, 20);
        for (int i = 0; i < 3; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
        uint rock = s.Map.Position(40, 24);
        s.Map.SetObject(rock, Map.Object.Stone0, -1);
        var hut = Advice(s).Single(h => h.Key == "expand");
        Assert.AreEqual(Works.Stonecutter, hut.ResourceType);
        Assert.AreEqual(rock, hut.Resource);
        Assert.IsTrue(s.Game.BuildBuilding(hut.Position, Works.Hut, s.Defender));
        var path = Pathfinder.FindShortestPath(s.Map, s.Map.MoveDownRight(s.Castle.Position),
            s.Map.MoveDownRight(hut.Position), landOnly: true);
        Assert.IsTrue(s.Game.BuildRoad(path, s.Defender));
        var post = s.Game.GetBuildingAtPosition(hut.Position);
        s.Advance(900, post.HasKnight);
        Assert.IsTrue(post.HasKnight());
        var quarry = Advice(s).Single(h => h.Key == "stonecutter");
        Assert.IsTrue(s.Game.BuildBuilding(quarry.Position, Works.Stonecutter, s.Defender));
    }

    [TestMethod]
    public void AdvisorExpansionPointsToFishOnlyUntilTheLakeIsEmpty()
    {
        var s = AdvisorSettlement((map, tiles) =>
        {
            for (uint x = 26; x <= 30; ++x)
                for (uint y = 40; y <= 43; ++y)
                {
                    var tile = tiles[map.Position(x, y)];
                    tile.TypeDown = tile.TypeUp = Map.Terrain.Water0;
                    tile.ResourceAmount = 6;
                }
        });
        for (int i = 0; i < 3; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
        s.Game.SetGameType((int)Game.GameType.Mission, 1);
        s.Game.StartMissionGoals();
        var hut = Advice(s).Single(h => h.Key == "expand");
        Assert.AreEqual(Works.Fisher, hut.ResourceType);
        Assert.IsTrue(s.Map.IsInWater(hut.Resource) && s.Map.GetResourceFish(hut.Resource) > 0);
        foreach (var p in s.Map.Geometry)
            if (s.Map.IsInWater(p)) s.Map.RemoveFish(p, (int)s.Map.GetResourceFish(p));
        Assert.IsFalse(Advice(s).Any(h => h.ResourceType == Works.Fisher));
    }

    [TestMethod]
    public void AdvisorExpansionCannotReadHiddenOre()
    {
        AdvisorHint Suggestion(Map.Minerals mineral)
        {
            var s = AdvisorSettlement((map, tiles) =>
            {
                var tile = tiles[map.Position(28, 36)];
                tile.TypeUp = Map.Terrain.Tundra0;
                tile.Mineral = mineral;
                tile.ResourceAmount = 10;
            });
            for (int i = 0; i < 3; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
            s.Castle.Inventory.SetCountOf(Good.Fish, 8);
            s.Castle.Inventory.SetCountOf(Good.IronOre, 0);
            s.Castle.Inventory.SetCountOf(Good.Coal, 5);
            s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)),
                s.PlaceReady(40, 24, Works.SteelSmelter));
            var hut = Advice(s).Single(h => h.Key == "expand");
            Assert.AreEqual(Works.StoneMine, hut.ResourceType);
            Assert.IsTrue(Serf.IsSurveyMountain(s.Map, hut.Resource));
            return hut;
        }
        Assert.AreEqual(Suggestion(Map.Minerals.Coal), Suggestion(Map.Minerals.Iron));
    }

    [TestMethod]
    public void AdvisorOnlyReadsSurveySignsAndHonoursTheRealDispatchRules()
    {
        var s = AdvisorSettlement((map, tiles) =>
        {
            uint site = map.Position(29, 29);
            tiles[site].TypeUp = Map.Terrain.Tundra0;
            tiles[site].Mineral = Map.Minerals.Iron;
            tiles[site].ResourceAmount = 14;
        });
        var smelter = s.PlaceReady(40, 24, Works.SteelSmelter);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), smelter);
        s.Castle.Inventory.SetCountOf(Good.Fish, 8);
        var hints = Advice(s);
        Assert.IsFalse(hints.Any(h => h.Key == "ironMine"), "No prospecting through the fog.");
        var survey = hints.Single(h => h.Key == "geologist");
        Assert.IsTrue(s.Game.CanSurvey(survey.Position));
        Assert.IsTrue(s.Game.SendGeologist(s.Defender, survey.Position));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "geologist"));
        s.Map.SetObject(s.Map.Position(29, 29), Map.Object.SignLargeIron, -1);
        var iron = Advice(s).Single(h => h.Key == "ironMine");
        Assert.IsTrue(s.Game.BuildBuilding(iron.Position, Works.IronMine, s.Defender));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "ironMine"));
    }

    [TestMethod]
    public void AdvisorRejectsStaleSignsAndWaitsForFoodAndMineAllocation()
    {
        var s = AdvisorSettlement((map, tiles) =>
        {
            var seam = tiles[map.Position(29, 29)];
            seam.TypeUp = Map.Terrain.Tundra0;
            seam.Mineral = Map.Minerals.Iron;
            seam.ResourceAmount = 12;
        });
        var smelter = s.PlaceReady(40, 24, Works.SteelSmelter);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), smelter);
        var tile = s.Map.Position(29, 29);
        s.Map.SetObject(tile, Map.Object.SignLargeIron, -1);
        bool Mine() => Advice(s).Any(h => h.Key == "ironMine");
        Assert.IsFalse(Mine(), "No source of food.");
        Assert.IsTrue(Advice(s).Any(h => h.Key == "farm"));
        s.Castle.Inventory.SetCountOf(Good.Fish, 8);
        uint allocation = s.Defender.FoodIronmine;
        s.Defender.FoodIronmine = 0;
        Assert.IsFalse(Mine());
        s.Defender.FoodIronmine = allocation;
        Assert.IsTrue(Mine());
        s.Map.RemoveGroundDeposit(tile, 12);
        Assert.IsFalse(Mine(), "The marker still stands, but another shaft worked out the deposit.");
    }

    [TestMethod]
    public void AdvisorDoesNotSpendTheBoardsPledgedToAnOrdinaryConstructionSiteTwice()
    {
        var s = AdvisorSettlement();
        var mill = s.PlaceReady(40, 24, Works.Mill);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), mill);
        var house = s.Game.PlaceBuilding(s.Map.Position(44, 24), Works.Residence, s.Defender);
        s.LinkBuildings(mill, house);
        uint boards = Player.SawmillPlankReserve + Building.RecipeFor(s.Game, Works.Farm).Planks;
        s.Castle.Inventory.SetCountOf(Good.Plank, boards);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "farm"));
        s.Castle.Inventory.SetCountOf(Good.Plank, boards + Player.GetMaterialsToDeliver(house, 0));
        Assert.IsTrue(Advice(s).Any(h => h.Key == "farm"));
    }

    [TestMethod]
    public void AdvisorStopsHungerAdviceAsSoonAsFoodIsOrderedOrMinePaused()
    {
        var s = new Scenario((map, tiles) => CoalSeam(map, tiles, 28));
        var mine = s.PlaceReady(28, 24, Works.CoalMine);
        s.LinkToCastle(mine);
        s.Advance(1800, () => mine.AssignedWorker?.MiningSubstate == 1 && mine.AssignedWorker.Animation == 98);
        var baker = s.PlaceReady(32, 24, Works.Baker);
        s.LinkBuildings(mine, baker);
        s.Castle.Inventory.SetCountOf(Good.Flour, 3);
        Assert.AreEqual(mine.Position, Advice(s).Single(h => h.Key == "hungryMine").Position);
        Assert.IsTrue(mine.SetMinePaused(true));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "hungryMine"));
        Assert.IsTrue(mine.SetMinePaused(false));
        s.Castle.Inventory.SetCountOf(Good.Bread, 3);
        s.Advance(300, () => mine.GetRequestedInStock(0) > 0);
        Assert.IsTrue(mine.GetRequestedInStock(0) > 0);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "hungryMine"));
    }

    [TestMethod]
    public void AdvisorAttackLeavesTheSelectedCommandAlone()
    {
        var s = new Scenario();
        var source = s.AddTower(28, 24, 6);
        s.LinkToCastle(source);
        s.Defender.RefreshKnightMorale();
        var target = s.AddTower(33, 24, 1, Works.Hut, s.Invader);
        s.Map.SetOwner(target.Position, s.Invader.Index);
        target.ThreatLevel = Building.Front;
        Assert.IsTrue(s.Defender.CanAttackBuilding(target));
        int before = s.Defender.BuildingToAttack;
        Assert.AreEqual(target.Position, Advice(s).Single(h => h.Key == "attack").Position);
        Assert.AreEqual(before, s.Defender.BuildingToAttack);
        Assert.IsTrue(s.Defender.PrepareAttack(target.Position));
        Assert.IsTrue(s.Defender.TotalKnightsAttacking >= 3);
        s.Defender.StartAttack();
        Assert.IsFalse(Advice(s).Any(h => h.Key == "attack"));
    }

    [TestMethod]
    public void AdvisorAttackNeedsAReachableGateFreeGuardsAndAQuietWatch()
    {
        var s = new Scenario();
        var source = s.AddTower(28, 24, 6);
        s.LinkToCastle(source);
        s.Defender.RefreshKnightMorale();
        var target = s.AddTower(33, 24, 1, Works.Hut, s.Invader);
        s.Map.SetOwner(target.Position, s.Invader.Index);
        target.ThreatLevel = Building.Front;
        bool Attack() => Advice(s).Any(h => h.Key == "attack");
        Assert.IsTrue(Attack());
        Assert.IsTrue(s.Defender.SwapKnights((uint)source.GarrisonZone));
        Assert.IsFalse(Attack());
        s.Defender.RestoreSwap(source.GarrisonZone, 0);
        Assert.IsTrue(Attack());
        s.Defender.SetKnightOccupations(0x44, 0x44, 0x44);
        Assert.IsFalse(Attack(), "The entire garrison stays home.");
        s.Defender.SetKnightOccupations(0x31, 0x31, 0x31);
        Assert.IsTrue(Attack());
        uint gate = s.Map.MoveDownRight(target.Position);
        for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
            if (dir != Direction.UpLeft) s.Map.SetObject(s.Map.Move(gate, dir), Map.Object.Stone0, -1);
        Assert.IsTrue(s.Defender.CanAttackBuilding(target));
        Assert.IsFalse(Attack(), "The target is near but the attackers cannot reach its gate.");
    }

    [TestMethod]
    public void AdvisorDoesNotChangeSaveOrReplay()
    {
        static byte[] Save(Game game)
        {
            using var stream = new MemoryStream();
            GameSave.Write(stream, game);
            return stream.ToArray();
        }
        var s = AdvisorSettlement();
        var store = s.Game.GetBuildingAtPosition(s.Map.Position(36, 24));
        var tower = s.AddTower(40, 24, 3);
        s.LinkBuildings(store, tower);
        s.LinkBuildings(tower, s.AddTower(44, 24, 3));
        var before = Save(s.Game);
        var advice = Advice(s);
        Assert.IsNotEmpty(advice);
        CollectionAssert.AreEqual(before, Save(s.Game));
        var watch = Stopwatch.StartNew();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 30; i++) CollectionAssert.AreEqual(advice, Advice(s));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Console.WriteLine($"30 checks, {watch.Elapsed.TotalMilliseconds / 30:F2} ms and {allocated / 30} bytes per check");
        CollectionAssert.AreEqual(before, Save(s.Game));
        var copy = ReloadGame(s.Game);
        var reference = ReloadGame(s.Game);
        try
        {
            for (int i = 0; i < 300; i++)
            {
                if (i % 30 == 0) SettlementAdvisor.Evaluate(copy, copy.GetPlayer(0));
                reference.Update();
                copy.Update();
            }
            CollectionAssert.AreEqual(Save(reference), Save(copy));
        }
        finally { copy.Close(); reference.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(Building.Interior, 0)]
    [DataRow(Building.NearBorder, 1)]
    [DataRow(Building.Front, 2)]
    public void AdvisorNeedsRealReliefInTheRightZone(byte threat, int zone)
    {
        var s = new Scenario();
        var post = s.AddTower(28, 24, 4);
        post.ThreatLevel = threat;
        s.Defender.SetKnightOccupations(0x30, 0x30, 0x30);
        AdvisorHint Rotation() => Advice(s).SingleOrDefault(h => h.Key == "rotate");
        Assert.IsNull(Rotation().Key);
        StockKnightForRotation(s, s.Castle, Serf.Type.Knight4);
        StockKnightForRotation(s, s.Castle, Serf.Type.Knight3);
        Assert.IsNull(Rotation().Key, "No road for replacements.");
        s.LinkToCastle(post);
        var hint = Rotation();
        Assert.AreEqual("rotate", hint.Key);
        Assert.AreEqual(post.Position, hint.Position);
        Assert.AreEqual(zone, hint.Zone);
        var copy = ReloadGame(s.Game);
        try
        {
            Assert.AreEqual(hint, SettlementAdvisor.Evaluate(copy, copy.GetPlayer(0)).Single(h => h.Key == "rotate"));
        }
        finally { copy.Close(); }
        if (zone == 0 && Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_SWAP") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
        Assert.IsTrue(s.Defender.SwapKnights((uint)zone));
        Assert.IsNull(Rotation().Key, "Relief is already on its way.");
    }

    [TestMethod]
    public void AdvisorFindsAnActualRoadCarrierAndRechecksTheVacancy()
    {
        var s = AdvisorSettlement();
        var origin = s.Game.GetFlag(s.Castle.FlagIndex);
        var destination = s.Game.GetFlagAtPosition(s.Map.Position(29, 25));
        s.Advance(300, () => origin.HasTransporter(Direction.Right) && destination.HasTransporter(Direction.Left) &&
            s.Game.GetPlayerSerfs(s.Defender).Any(w => w.TakesCarrierClicks && w.Position == s.Map.Position(26, 25)));
        Assert.IsTrue(origin.HasTransporter(Direction.Right));
        for (int n = 0; n < 6; n++) Assert.IsTrue(origin.DropResource(Good.Plank, destination.Index));
        origin.Update();
        Assert.IsTrue(origin.GetRoadBacklog(Direction.Right) >= 3);
        var residence = Advice(s).Single(h => h.Key == "residence");
        Assert.IsTrue(s.Game.CanBuildBuilding(residence.Position, Works.Residence, s.Defender));
        Assert.IsTrue(s.Map.Distance(residence.Position, origin.Position) <= 6);
        var house = s.Game.PlaceBuilding(s.Map.Position(40, 24), Works.Residence, s.Defender);
        var stock = s.Game.GetBuildingAtPosition(s.Map.Position(36, 24));
        s.LinkBuildings(stock, house);
        Assert.IsFalse(Advice(s).Any(h => h.Key is "residence" or "promote"));
        while (!house.IsDone) house.BuildProgress();
        var promotion = Advice(s).Single(h => h.Key == "promote");
        var carrier = s.Game.GetSerf(promotion.Subject);
        Assert.AreEqual(carrier.Position, promotion.Position);
        Assert.AreSame(house, carrier.FindTrainingResidence());
        Assert.IsTrue(carrier.TryQueueCarrierPromotion(s.Defender, house));
        Assert.IsFalse(Advice(s).Any(h => h.Key is "promote" or "promoteCastle"));
    }

    static Scenario AdvisorDetour(bool lake, int depth, out Flag from, out Flag to)
    {
        var s = new Scenario((map, tiles) =>
        {
            if (!lake) return;
            for (uint x = 29; x <= 31; x++)
            {
                uint tile = map.Position(x, 25), back = map.MoveUpLeft(tile);
                tiles[tile].TypeUp = tiles[tile].TypeDown = Map.Terrain.Water2;
                tiles[back].TypeUp = tiles[back].TypeDown = Map.Terrain.Water2;
                tiles[map.MoveLeft(tile)].TypeDown = tiles[map.MoveUp(tile)].TypeUp = Map.Terrain.Water2;
            }
        });
        foreach (var tile in s.Map.Geometry) s.Map.SetOwner(tile, s.Defender.Index);
        Flag Extend(Flag origin, Direction dir, int steps)
        {
            var road = new Road();
            road.Start(origin.Position);
            for (int i = 0; i < steps; i++) road.Extend(s.Map, dir);
            Assert.IsTrue(s.Game.BuildFlag(road.EndPosition, s.Defender));
            Assert.IsTrue(s.Game.BuildRoad(road, s.Defender));
            return s.Game.GetFlagAtPosition(road.EndPosition);
        }
        var west = Extend(s.Game.GetFlag(s.Castle.FlagIndex), Direction.Right, 3);
        var south = Extend(west, Direction.Down, depth);
        var corner = Extend(south, Direction.Right, 4);
        var east = Extend(corner, Direction.Up, depth);
        s.Advance(300, () => west.HasTransporter(Direction.Left) && west.HasTransporter(Direction.Down) &&
            south.HasTransporter(Direction.Right) && east.HasTransporter(Direction.Down));
        Assert.IsTrue(east.HasTransporter(Direction.Down));
        from = east;
        to = west;
        return s;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false, "shortcut")]
    [DataRow(true, "boatShortcut")]
    public void AdvisorFindsAShortcutForRealShipmentsAndTheNewCarrierUsesIt(bool lake, string key)
    {
        var s = AdvisorDetour(lake, 4, out var from, out var to);
        bool Offered() => Advice(s).Any(h => h.Key is "shortcut" or "boatShortcut");
        Assert.IsFalse(Offered());
        for (int i = 0; i < 2; i++) Assert.IsTrue(from.DropResource(Good.Stone, s.Castle.FlagIndex));
        from.Update();
        Assert.IsFalse(Offered(), "Two parcels do not justify another road.");
        for (int i = 0; i < 5; i++) Assert.IsTrue(from.DropResource(Good.Stone, s.Castle.FlagIndex));
        from.Update();
        using var before = new MemoryStream();
        using var after = new MemoryStream();
        GameSave.Write(before, s.Game);
        var hints = Advice(s);
        var hint = hints.Single(h => h.Key is "shortcut" or "boatShortcut");
        GameSave.Write(after, s.Game);
        CollectionAssert.AreEqual(before.ToArray(), after.ToArray());
        Assert.AreEqual(key, hint.Key);
        Assert.AreEqual(from.Position, hint.Position);
        Assert.AreEqual(to.Position, hint.End);
        var copy = ReloadGame(s.Game);
        try
        {
            var restored = SettlementAdvisor.Evaluate(copy, copy.GetPlayer(0));
            Assert.AreEqual(hint, restored.First(), string.Join(", ", restored));
            if (Environment.GetEnvironmentVariable(lake ? "WIMPELTAL_ADVISOR_BOAT" :
                "WIMPELTAL_ADVISOR_SHORTCUT") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
        }
        finally { copy.Close(); }
        var trace = new Road();
        trace.Start(hint.Position);
        var road = Viewport.FindRoadRoute(s.Defender, trace, hint.End);
        Assert.AreEqual(hint.End, road.EndPosition);
        Assert.IsTrue(s.Game.BuildRoad(road, s.Defender));
        Assert.AreEqual(lake, from.IsWaterPath(Direction.Left));
        Assert.IsFalse(Offered(), "Do not duplicate a road awaiting its first carrier.");
        s.Advance(300, () => from.HasTransporter(Direction.Left) && from.FreeSlots > 0);
        Assert.IsTrue(from.HasTransporter(Direction.Left));
        Assert.IsTrue(from.DropResource(Good.Stone, s.Castle.FlagIndex));
        from.Update();
        Assert.IsTrue(from.HasOutgoingPickup(Direction.Left), "The actual goods route must choose this road.");
    }

    [TestMethod]
    public void AdvisorSkipsSmallTimeSavingsAndUnassignedLoads()
    {
        var s = AdvisorDetour(false, 2, out var from, out _);
        for (int i = 0; i < 7; i++) Assert.IsTrue(from.DropResource(Good.Plank, 0));
        Assert.IsFalse(Advice(s).Any(h => h.Key is "shortcut" or "boatShortcut"));
        var straight = AdvisorSettlement();
        var flag = straight.Game.GetFlag(straight.Castle.FlagIndex);
        var target = straight.Game.GetFlagAtPosition(straight.Map.Position(37, 25));
        straight.Advance(300, () => target.HasTransporter(Direction.Left));
        for (int i = 0; i < 7; i++) Assert.IsTrue(flag.DropResource(Good.Plank, target.Index));
        flag.Update();
        Assert.IsFalse(Advice(straight).Any(h => h.Key is "shortcut" or "boatShortcut"));
    }

    [TestMethod]
    public void AdvisorBoatNeedsAStaffableRouteAndAReachableLanding()
    {
        var s = AdvisorDetour(true, 4, out var from, out var to);
        for (int i = 0; i < 7; i++) Assert.IsTrue(from.DropResource(Good.Stone, s.Castle.FlagIndex));
        from.Update();
        bool Boat() => Advice(s).Any(h => h.Key == "boatShortcut");
        Assert.IsTrue(Boat());
        var stock = s.Castle.Inventory;
        s.Game.SetInventorySerfMode(stock, Inventory.Mode.Stop);
        while (stock.CallCivilian(Serf.Type.Sailor) != null) { }
        Assert.IsFalse(Boat(), "No inventory can provide a sailor.");
        s.Game.SetInventorySerfMode(stock, Inventory.Mode.In);
        Assert.IsTrue(Boat(), "Sailors do not require a separate boat in stock.");
        for (uint y = 22; y <= 27; ++y) s.Map.SetOwner(s.Map.Position(30, y), s.Invader.Index);
        Assert.IsFalse(Boat(), "The path crosses land or water outside our territory.");
        for (uint y = 22; y <= 27; ++y) s.Map.SetOwner(s.Map.Position(30, y), s.Defender.Index);
        Assert.IsTrue(Boat());
        to.SetRoadTransporters(Direction.Left, 0);
        Assert.IsFalse(Boat(), "The onward road to the actual recipient is not staffed.");
    }

    [TestMethod]
    public void AdvisorPrefersTheCarrierByTheCastleEvenBeforeTheRoadIsFull()
    {
        var s = new Scenario();
        var house = s.PlaceReady(28, 24, Works.Residence);
        s.LinkToCastle(house);
        s.Advance(300, () => s.Game.GetPlayerSerfs(s.Defender).Any(w =>
            w.TakesCarrierClicks && w.FindTrainingResidence() != null));
        var origin = s.Game.GetFlag(s.Castle.FlagIndex);
        Assert.IsTrue(origin.DropResource(Good.Plank, house.FlagIndex));
        origin.Update();
        var offer = Advice(s).Single(h => h.Key == "promoteCastle");
        Assert.IsTrue(s.Game.GetSerf(offer.Subject).TryQueueCarrierPromotion(s.Defender, house));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "promoteCastle"));
    }

    [TestMethod]
    public void AdvisorFollowsAWorkingCarrierAfterLoading()
    {
        var s = new Scenario();
        var house = s.PlaceReady(30, 24, Works.Residence);
        s.LinkToCastle(house);
        var origin = s.Game.GetFlag(s.Castle.FlagIndex);
        var end = s.Game.GetFlag(house.FlagIndex);
        s.Advance(300, () => origin.HasTransporter(Direction.Right) && end.HasTransporter(Direction.Left) &&
            s.Game.GetPlayerSerfs(s.Defender).Any(w => w.TakesCarrierClicks));
        for (int n = 0; n < 8; n++) Assert.IsTrue(end.DropResource(Good.Stone, origin.Index));
        s.Advance(30, () => s.Game.GetPlayerSerfs(s.Defender).Any(w => w.SerfState == Serf.State.Transporting &&
            w.Position == s.Map.Position(29, 25) && w.FindTrainingResidence() != null));
        var copy = ReloadGame(s.Game);
        try
        {
            var player = copy.GetPlayer(0);
            var hint = SettlementAdvisor.Evaluate(copy, player).First();
            Assert.AreEqual("promote", hint.Key);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_CARRIER") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
            copy.SetSpeed(10);
            for (int i = 0; i < 100; ++i) copy.Update();
            var moved = SettlementAdvisor.Evaluate(copy, player).First();
            Assert.AreEqual(hint.Subject, moved.Subject);
            Assert.AreNotEqual(hint.Position, moved.Position);
            Assert.IsNotNull(copy.GetSerf(moved.Subject).FindTrainingResidence());
            Console.WriteLine($"Carrier {hint.Subject}, {hint.Position} to {moved.Position}.");
        }
        finally { copy.Close(); }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvisorRecommendsFishingOnlyAtAProductiveShore(bool fish)
    {
        var s = AdvisorSettlement((map, tiles) =>
        {
            CoalSeam(map, tiles, 40);
            for (uint x = 26; x <= 30; ++x)
                for (uint y = 28; y <= 31; ++y)
                {
                    var tile = tiles[map.Position(x, y)];
                    tile.TypeDown = tile.TypeUp = Map.Terrain.Water0;
                    tile.ResourceAmount = fish ? 6 : 0;
                }
        });
        if (!fish)
            foreach (var p in s.Map.Geometry)
                if (s.Map.IsInWater(p)) s.Map.RemoveFish(p, (int)s.Map.GetResourceFish(p));
        var mine = s.PlaceReady(40, 24, Works.CoalMine);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), mine);
        var hint = Advice(s).SingleOrDefault(h => h.Key == "fisher");
        Assert.AreEqual(fish, hint.Key != null);
        if (fish) Assert.IsTrue(s.Game.BuildBuilding(hint.Position, Works.Fisher, s.Defender));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AdvisorDetectsABarrenLakeAndOffersAnAvailableAlternative(bool finished, bool alternative)
    {
        var s = AdvisorSettlement((map, tiles) =>
        {
            void Lake(uint start)
            {
                for (uint x = start; x <= start + 4; ++x)
                    for (uint y = 28; y <= 31; ++y)
                        tiles[map.Position(x, y)].TypeDown = tiles[map.Position(x, y)].TypeUp = Map.Terrain.Water0;
            }
            Lake(33);
            if (alternative) Lake(26);
        });
        s.Map.SetFishHabitat([], stock: true);
        Assert.AreEqual(0, s.Map.FishCapacity(s.Map.Position(35, 29)));
        uint site = s.Map.Position(36, 27);
        Assert.IsTrue(s.Game.BuildBuilding(site, Works.Fisher, s.Defender));
        var fishery = s.Game.GetBuildingAtPosition(site);
        if (finished) while (!fishery.IsDone) fishery.BuildProgress();
        var hints = Advice(s);
        Assert.IsFalse(hints.Any(h => h.Key == "road" && h.Position == s.Map.MoveDownRight(site)));
        var advice = hints.Single(h => h.Key is "dryFishery" or "moveFishery");
        if (alternative)
        {
            Assert.AreEqual("moveFishery", advice.Key);
            Assert.IsTrue(s.Map.FishCapacity(s.Map.Position(28, 29)) > 0);
            Assert.IsTrue(s.Game.BuildBuilding(advice.Position, Works.Fisher, s.Defender));
            Assert.IsFalse(Advice(s).Any(h => h.Key is "moveFishery" or "dryFishery"));
        }
        else
        {
            Assert.AreEqual("dryFishery", advice.Key);
            Assert.AreEqual(site, advice.Position);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AdvisorLeavesRecoveringLakesAlone(bool habitats)
    {
        var s = AdvisorSettlement((map, tiles) =>
        {
            for (uint x = 26; x <= 30; ++x)
                for (uint y = 28; y <= 31; ++y)
                    tiles[map.Position(x, y)].TypeDown = tiles[map.Position(x, y)].TypeUp = Map.Terrain.Water0;
        });
        if (habitats) s.Map.SetFishHabitat([], stock: true);
        Assert.IsTrue(s.Map.FishCapacity(s.Map.Position(28, 29)) > 0);
        foreach (var p in s.Map.Geometry)
            if (s.Map.IsInWater(p)) s.Map.RemoveFish(p, (int)s.Map.GetResourceFish(p));
        Assert.IsTrue(s.Game.BuildBuilding(s.Map.Position(28, 27), Works.Fisher, s.Defender));
        Assert.IsFalse(Advice(s).Any(h => h.Key is "dryFishery" or "moveFishery"));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AdvisorWaitsForReliefInEveryZoneIncludingLongJourneys()
    {
        var s = new Scenario();
        var home = s.AddTower(28, 24, 4);
        home.ThreatLevel = Building.Interior;
        var front = s.AddTower(32, 24, 4);
        front.ThreatLevel = Building.Front;
        s.LinkToCastle(home);
        s.LinkBuildings(home, front);
        for (int i = 0; i < 4; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight4);
        Assert.AreEqual(2, Advice(s).Single(h => h.Key == "rotate").Zone);
        Assert.IsTrue(s.Defender.SwapKnights(0));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "rotate"));
        s.Defender.RestoreSwap(0, 0);
        home.ReliefOrders = 1;
        Assert.IsFalse(Advice(s).Any(h => h.Key == "rotate"));
        home.ReliefOrders = 0;
        Assert.AreEqual(2, Advice(s).Single(h => h.Key == "rotate").Zone);
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void AdvisorWaitsForAUsefulWarehouseBeforeExplainingSharing()
    {
        var s = AdvisorSettlement();
        try
        {
            var state = (GameState)typeof(Game).GetField("state",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(s.Game);
            state.GameTime = 2400;
            bool Offered(uint? since = 2100) => SettlementAdvisor.Evaluate(s.Game, s.Defender, since)
                .Any(h => h.Key == "balanceTip" && h.Position == Global.INVALID_MAPPOS);
            Assert.IsFalse(Offered());
            var stock = s.PlaceReady(40, 24, Works.Stock);
            stock.Update(s.Game.Tick);
            var flag = s.Game.GetFlag(stock.FlagIndex);
            flag.SetHasInventory();
            flag.SetAcceptsResources(true);
            Assert.IsFalse(Offered(), "No road");
            s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), stock);
            Assert.IsFalse(Offered(), "No carriers");
            for (uint x = 24; x <= 40; x += 4)
            {
                var f = s.Game.GetFlag(s.Game.GetBuildingAtPosition(s.Map.Position(x, 24)).FlagIndex);
                if (x > 24) f.SetRoadTransporters(Direction.Left, 1);
                if (x < 40) f.SetRoadTransporters(Direction.Right, 1);
                f.Update();
            }
            Assert.IsFalse(Offered(null));
            Assert.IsFalse(Offered(2101));
            Assert.IsTrue(Offered(), string.Join(", ", SettlementAdvisor.Evaluate(s.Game, s.Defender, 2100)));
            stock.Inventory.ResourceMode = Inventory.Mode.Stop;
            Assert.IsFalse(Offered());
            stock.Inventory.ResourceMode = Inventory.Mode.In;
            stock.Inventory.RestoreBlocked(uint.MaxValue);
            Assert.IsFalse(Offered());
            stock.Inventory.Block(Good.Plank, false);
            s.Castle.Inventory.SetCountOf(Good.Plank, Player.SawmillPlankReserve);
            Assert.IsFalse(Offered(), "The castle keeps its sawmill reserve");
            stock.Inventory.Block(Good.Plank, true);
            stock.Inventory.Block(Good.Stone, false);
            stock.Inventory.SetCountOf(Good.Stone, 19);
            Assert.IsFalse(Offered(), "An odd unit stays in place");
            stock.Inventory.SetCountOf(Good.Stone, 18);
            Assert.IsTrue(Offered());
            s.Game.RulesV56 = false;
            Assert.IsFalse(Offered());
            s.Game.RulesV56 = true;
            Assert.IsTrue(s.Game.SetGoodMode(s.Castle.Inventory, Good.Stone, 2));
            Assert.IsFalse(Offered());
        }
        finally { s.Game.Close(); }
    }

    [TestMethod]
    public void AdvisorExplainsGarrisonOnlyLateWithFoodTimberAndStone()
    {
        var s = AdvisorSettlement();
        var home = s.AddTower(40, 24, 2);
        var front = s.AddTower(44, 24, 2);
        var border = s.AddTower(48, 24, 2);
        home.ThreatLevel = Building.Interior;
        front.ThreatLevel = Building.Front;
        border.ThreatLevel = Building.NearBorder;
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), home);
        s.LinkBuildings(home, front);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "garrison"));
        s.LinkBuildings(front, border);
        var fourth = s.AddTower(52, 24, 2);
        s.LinkBuildings(border, fourth);
        var state = (GameState)typeof(Game).GetField("state",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(s.Game);
        state.GameTime = 3600;
        Assert.IsFalse(Advice(s).Any(h => h.Key == "garrison"), "No regular food supply");
        var bakery = s.PlaceReady(56, 24, Works.Baker);
        s.LinkBuildings(fourth, bakery);
        s.Castle.Inventory.SetCountOf(Good.Flour, 8);
        s.Castle.Inventory.SetCountOf(Good.Plank, 6);
        s.Castle.Inventory.SetCountOf(Good.Stone, 4);
        state.GameTime = 2699;
        Assert.IsFalse(Advice(s).Any(h => h.Key == "garrison"), "Still too early");
        state.GameTime++;
        s.Castle.Inventory.SetCountOf(Good.Stone, 2);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "garrison"), "Stone shortage");
        s.Castle.Inventory.SetCountOf(Good.Stone, 4);
        Assert.IsFalse(Advice(s).Any(h => h.Key is "cursorTip" or "stockTip"));
        state.GameTime = 3600;
        Assert.IsTrue(Advice(s).Any(h => h.Key == "cursorTip"));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "stockTip"));
        state.GameTime = 5400;
        Assert.IsTrue(Advice(s).Any(h => h.Key == "stockTip"));
        s.Game.RulesV39 = false;
        Assert.IsFalse(Advice(s).Any(h => h.Key == "stockTip"));
        s.Game.RulesV39 = true;
        state.GameTime = 2700;
        var example = Advice(s).Single(h => h.Key == "garrison");
        Assert.AreEqual(front.Position, example.Position);
        Assert.AreEqual(2, example.Zone);
        var copy = ReloadGame(s.Game);
        try
        {
            var hints = SettlementAdvisor.Evaluate(copy, copy.GetPlayer(0));
            Assert.AreEqual("garrison", hints.First().Key, string.Join(", ", hints));
            if (Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_WATCH") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
        }
        finally { copy.Close(); }
    }

    [TestMethod]
    public void AdvisorOnlyPrioritizesCompetingSitesThatCanReceiveScarceMaterials()
    {
        var s = new Scenario();
        var mill = s.Game.PlaceBuilding(s.Map.Position(28, 24), Works.Sawmill, s.Defender);
        var other = s.Game.PlaceBuilding(s.Map.Position(32, 24), Works.Residence, s.Defender);
        s.Castle.Inventory.SetCountOf(Good.Lumber, 3);
        uint demand = Player.GetMaterialsToDeliver(mill, 0);
        s.Castle.Inventory.SetCountOf(Good.Plank, demand);
        s.LinkToCastle(mill);
        bool Priority() => Advice(s).Any(h => h.Key == "prioritize");
        Assert.IsFalse(Priority());
        s.LinkBuildings(mill, other);
        Assert.IsFalse(Priority());
        mill.DoneLeveling();
        Assert.AreEqual(mill.Position, Advice(s).Single(h => h.Key == "prioritize").Position);
        s.Game.SetGameType((int)Game.GameType.Mission, 6);
        Assert.IsFalse(Priority());
        s.Game.SetGameType((int)Game.GameType.Mission, 7);
        Assert.IsTrue(Priority());
        s.Castle.Inventory.SetCountOf(Good.Plank, 30);
        Assert.IsTrue(Priority(), "The stone is still contested.");
        s.Castle.Inventory.SetCountOf(Good.Stone, 30);
        Assert.IsFalse(Priority());
        s.Castle.Inventory.SetCountOf(Good.Plank, demand);
        Assert.IsFalse(Priority(), "The other building cannot use the sawmill's reserve.");
        s.Castle.Inventory.SetCountOf(Good.Stone, 2);
        Assert.IsTrue(Priority());
        Assert.IsTrue(other.SetConstructionPriority(true));
        Assert.IsFalse(Priority());
        Assert.IsTrue(other.SetConstructionPriority(false));
        Assert.IsTrue(mill.SetConstructionPriority(true));
        Assert.IsFalse(Priority());
    }

    [TestMethod]
    public void AdvisorLimitsMinePauseToAnActiveMineWithASurplusAndAQueueOfItsOwnOutput()
    {
        var s = new Scenario();
        var mine = s.PlaceReady(28, 24, Works.CoalMine);
        s.LinkToCastle(mine);
        s.Advance(300, () => mine.HasSerf);
        Assert.IsTrue(mine.HasSerf);
        bool Pause() => Advice(s).Any(h => h.Key == "pauseMine");
        s.Castle.Inventory.SetCountOf(Good.Coal, 35);
        var flag = s.Game.GetFlag(mine.FlagIndex);
        for (int i = 0; i < 3; i++) Assert.IsTrue(flag.DropResource(Good.Stone, s.Castle.FlagIndex));
        Assert.IsFalse(Pause());
        for (int i = 0; i < 3; i++) Assert.IsTrue(flag.DropResource(Good.Coal, s.Castle.FlagIndex));
        Assert.AreEqual(mine.Position, Advice(s).Single(h => h.Key == "pauseMine").Position);
        s.Castle.Inventory.SetCountOf(Good.Coal, 4);
        Assert.IsFalse(Pause());
        s.Castle.Inventory.SetCountOf(Good.Coal, 35);
        s.Game.SetGameType((int)Game.GameType.Mission, 7);
        Assert.IsFalse(Pause());
        s.Game.SetGameType((int)Game.GameType.Mission, 8);
        Assert.IsTrue(Pause());
        Assert.IsTrue(mine.SetMinePaused(true));
        Assert.IsFalse(Pause());
    }

    static Scenario AdvisorTightSpace(bool road, Works needed, out uint site)
    {
        var s = new Scenario();
        var map = s.Map;
        site = map.Position(36, road ? 25u : 24u);
        for (uint x = 14; x <= 46; x++)
            for (uint y = 14; y <= 34; y++) map.SetOwner(map.Position(x, y), 0);
        s.Castle.Inventory.SetCountOf(Good.Plank, 10);
        s.Castle.Inventory.SetCountOf(Good.Stone, 10);
        s.Castle.Inventory.SetCountOf(Good.Lumber, 3);
        var a = s.PlaceReady(28, 24, needed == Works.Farm ? Works.Sawmill : Works.Forester);
        var b = s.PlaceReady(32, 24, needed == Works.Farm ? Works.PigFarm : Works.Lumberjack);
        var c = s.PlaceReady(road ? 40u : 36u, 24, road ? Works.Mill : Works.Residence);
        s.LinkToCastle(a);
        s.LinkBuildings(a, b);
        s.LinkBuildings(b, c);
        foreach (var p in map.Geometry)
        {
            if (map.GetOwner(p) != 0 || map.GetObject(p) != Map.Object.None || map.Paths(p) != 0 ||
                p == map.MoveDownRight(site) || p == map.Position(24, 22) || p == map.Position(25, 23)) continue;
            map.SetObject(p, Map.Object.Tree0, -1);
        }
        if (needed == Works.Farm)
        {
            uint y = map.PositionRow(site);
            for (uint i = 0; i < 4; i++)
            {
                map.SetObject(map.Position(33 + i, y - 3), Map.Object.None, -1);
                map.SetObject(map.Position(36 + i, y + 3), Map.Object.None, -1);
            }
        }
        Assert.IsTrue(s.Game.CanBuildLarge(site));
        Assert.IsFalse(s.Game.CanBuildBuilding(site, needed, s.Defender));
        Assert.IsFalse(map.Geometry.Any(p => s.Game.CanBuildBuilding(p, needed, s.Defender)));
        return s;
    }

    [TestMethod]
    [DataRow(true, false, "clearRoadSawmill")]
    [DataRow(false, false, "clearHouseSawmill")]
    [DataRow(true, true, "clearRoadFarm")]
    [DataRow(false, true, "clearHouseFarm")]
    public void AdvisorShowsOnlyRealConvertiblePlots(bool road, bool farm, string key)
    {
        var needed = farm ? Works.Farm : Works.Sawmill;
        var s = AdvisorTightSpace(road, needed, out var site);
        using var before = new MemoryStream();
        using var after = new MemoryStream();
        GameSave.Write(before, s.Game);
        var hints = Advice(s);
        Assert.AreEqual(site, hints.SingleOrDefault(h => h.Key == key).Position, string.Join(", ", hints));
        GameSave.Write(after, s.Game);
        CollectionAssert.AreEqual(before.ToArray(), after.ToArray());
        if (road)
        {
            var old = s.Game.GetRoadFromPathAtPosition(site);
            var bypass = Pathfinder.FindShortestPath(s.Map, old.StartPosition, old.EndPosition,
                maxLength: (int)old.Length + 3, blockedPosition: s.Map.MoveDownRight(site), landOnly: true);
            Assert.IsTrue(s.Game.BuildRoad(bypass, s.Defender));
            Assert.IsTrue(s.Game.DemolishRoad(site, s.Defender));
            Assert.IsTrue(s.Map.HasPath(bypass.StartPosition, bypass.Directions.Last()));
        }
        else
        {
            var house = s.Game.GetBuildingAtPosition(site);
            Assert.IsTrue(FlagDemolition.ForBuilding(house, s.Defender).Confirm(s.Defender));
            s.Advance(300, () => !s.Map.HasBuilding(site));
        }
        Assert.IsTrue(s.Game.BuildBuilding(site, needed, s.Defender));
    }

    [TestMethod]
    public void AdvisorPrefersAFreeSiteThatCanShareAnExistingRoad()
    {
        var s = AdvisorTightSpace(true, Works.Sawmill, out var road);
        var free = s.Map.MoveUpLeft(road);
        s.Map.SetObject(free, Map.Object.None, -1);
        var hints = Advice(s);
        Assert.IsFalse(hints.Any(h => h.Key == "clearRoadSawmill"));
        Assert.AreEqual(free, hints.Single(h => h.Key == "sawmill").Position);
        Assert.IsTrue(s.Game.BuildBuilding(free, Works.Sawmill, s.Defender));
        Assert.IsTrue(s.Map.HasFlag(road));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "road" && h.Position == road));
    }

    [TestMethod]
    public void AdvisorKeepsBusyRoadsOccupiedHomesAndFreeAlternatives()
    {
        var s = AdvisorTightSpace(true, Works.Sawmill, out var road);
        var flag = s.Game.GetFlagAtPosition(s.Game.GetRoadFromPathAtPosition(road).StartPosition);
        Assert.IsTrue(flag.DropResource(Good.Lumber, s.Castle.FlagIndex));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "clearRoadSawmill"));
        s = AdvisorTightSpace(false, Works.Sawmill, out var site);
        var house = s.Game.GetBuildingAtPosition(site);
        house.SetResidentCarrier(1);
        Assert.IsFalse(Advice(s).Any(h => h.Key == "clearHouseSawmill"));
        house.SetResidentCarrier(0);
        var free = s.Map.Position(28, 29);
        s.Map.SetObject(free, Map.Object.None, -1);
        s.Map.SetObject(s.Map.MoveDownRight(free), Map.Object.None, -1);
        var hints = Advice(s);
        Assert.AreEqual(free, hints.Single(h => h.Key == "sawmill").Position);
        Assert.IsFalse(hints.Any(h => h.Key == "clearHouseSawmill"));
    }

    [TestMethod]
    public void AdvisorFindsLateChainsOnlyWithSuppliesAndTrainingPartners()
    {
        var s = AdvisorSettlement();
        s.Castle.Inventory.SetCountOf(Good.Coal, 4);
        s.Castle.Inventory.SetCountOf(Good.IronOre, 4);
        s.Castle.Inventory.SetCountOf(Good.GoldOre, 4);
        s.Castle.Inventory.SetCountOf(Good.Steel, 4);
        var farm = s.PlaceReady(40, 24, Works.Farm);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), farm);
        var prior = farm;
        for (uint i = 0; i < 4; ++i)
        {
            var tower = s.AddTower(43 + i * 3, 24, 4);
            s.LinkBuildings(prior, tower);
            prior = tower;
        }
        var hints = Advice(s);
        foreach (var (key, type) in new[]
        {
            ("brewery", Works.Brewery), ("steelSmelter", Works.SteelSmelter),
            ("weaponSmith", Works.WeaponSmith), ("arena", Works.TrainingArena), ("bowyer", Works.Bowyer)
        })
        {
            var matches = hints.Where(h => h.Key == key).ToArray();
            Assert.AreEqual(1, matches.Length, key + " in " + string.Join(", ", hints.Select(h => h.Key)));
            Assert.IsTrue(s.Game.CanBuildBuilding(matches[0].Position, type, s.Defender));
        }
        s.Game.SetGameType((int)Game.GameType.Mission, 3);
        Assert.IsFalse(Advice(s).Any(h => h.Key is "arena" or "bowyer" or "rotate"));
        s.Game.SetGameType((int)Game.GameType.Mission, 4);
        Assert.IsTrue(Advice(s).Any(h => h.Key == "arena"));
        Assert.IsFalse(Advice(s).Any(h => h.Key == "bowyer"));
    }

    [TestMethod]
    public void AdvisorTowerLeavesRoomBetweenThePostAndHostileLand()
    {
        var s = AdvisorSettlement();
        var post = s.AddTower(40, 24, 3);
        s.LinkBuildings(s.Game.GetBuildingAtPosition(s.Map.Position(36, 24)), post);
        post.ThreatLevel = Building.Front;
        for (uint y = 16; y <= 32; y++) s.Map.SetOwner(s.Map.Position(44, y), s.Invader.Index);
        for (int i = 0; i < 3; i++) StockKnightForRotation(s, s.Castle, Serf.Type.Knight0);
        var site = Advice(s).Single(h => h.Key == "tower");
        Assert.IsTrue(s.Game.CanBuildBuilding(site.Position, Works.Tower, s.Defender));
        for (uint y = 16; y <= 32; y++)
            Assert.IsTrue(s.Map.Distance(s.Map.Position(44, y), site.Position) > 4);
    }

    [TestMethod]
    [DataRow("8667715887436237")]
    [DataRow("2831713285431227")]
    public void AdvisorOnGeneratedTerrainLeavesTheAiAndTheWorldUntouched(string seed)
    {
        var game = HeadlessGame.Create(seed);
        try
        {
            var player = game.GetPlayer(0);
            Assert.IsEmpty(SettlementAdvisor.Evaluate(game, player).ToArray());
            game.SetSpeed(10);
            for (int n = 0; n < 8000 && !player.HasCastle; n++) game.Update();
            Assert.IsTrue(player.HasCastle);
            Assert.IsEmpty(SettlementAdvisor.Evaluate(game, player).ToArray());
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            player.AI = null;
            for (int n = 0; n < 2000 && !game.StandingCastle(player).IsDone; n++) game.Update();
            using var before = new MemoryStream();
            using var after = new MemoryStream();
            GameSave.Write(before, game);
            var hints = SettlementAdvisor.Evaluate(game, player);
            Assert.IsTrue(hints.Any(h => h.Key is "lumberjack" or "stonecutter" or "sawmill"));
            foreach (var hint in hints)
            {
                if (hint.Key is "attack" or "rotate" or "road" or "geologist" or "promote" or "promoteCastle" or
                    "earlyResidence" or "earlyArena" or "hungryMine" or "pauseMine" or "megaJam" or "prioritize" or "garrison" or
                    "shortcut" or "boatShortcut" or "feedMine" or "resumeMine" or "dryFishery" or
                    "clearRoadSawmill" or "clearHouseSawmill" or
                    "clearRoadFarm" or "clearHouseFarm" || SettlementAdvisor.IsSeaHint(hint.Key)) continue;
                var type = hint.Key switch
                {
                    "moveFishery" => Works.Fisher, "pigsNeedFarm" => Works.Farm, "arena" => Works.TrainingArena,
                    "expand" => Works.Hut,
                    _ => Enum.Parse<Works>(hint.Key, true)
                };
                Assert.IsTrue(game.CanBuildBuilding(hint.Position, type, player));
            }
            GameSave.Write(after, game);
            CollectionAssert.AreEqual(before.ToArray(), after.ToArray());
            Console.WriteLine($"{seed}, {game.GameTime}s, {game.GetPlayerBuildings(player).Count()} buildings, " +
                string.Join(", ", hints.Select(h => h.Key)));
        }
        finally { game.Close(); }
    }
}
