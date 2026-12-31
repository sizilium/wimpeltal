using System;
using System.Linq;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

internal sealed partial class SettlementAdvisor
{
    readonly System.Collections.Generic.HashSet<uint> dryFisheries = [];
    bool fishSupply;

    void CheckFisheries()
    {
        if (!Any(Works.Fisher)) return;
        Building dry = null;
        foreach (var hut in buildings)
        {
            if (hut.BuildingType != Works.Fisher) continue;
            bool catches = HasFishingGround(hut.Position, allowRecovery: false);
            if (catches || hut.RecentCatches != 0 || HasFishingGround(hut.Position))
            {
                if (catches && Running(hut)) fishSupply = true;
                continue;
            }
            dryFisheries.Add(hut.Index);
            if (dry == null || !hut.IsDone) dry = hut;
        }
        // Once the player has followed our advice the old hut can remain in
        // place. Do not keep suggesting a third, fourth, ... fishery.
        if (dry != null && planned[(int)Works.Fisher] == dryFisheries.Count &&
            !Build("moveFishery", Works.Fisher, 87, dry.Position))
            Suggest("dryFishery", dry.Position, 87);
    }

    // Staffed posts and standing buildings are counted live, even when
    // the mission also has a landmark. Read the report once per evaluation.
    MissionGoal[] goals;
    MissionGoal[] Goals => goals ??= game.MissionGoals(player.Index);
    bool Goal(string key) => game.HasMissionGoals && Goals.Any(g => g.Key == key && g.Current < g.Target);

    bool fields, grain, flour, pigs, foodSource, canFeed, timber;
    bool ProductiveMine(Works trade) => buildings.Any(b => b.BuildingType == trade &&
        Running(b) && Fed(b) && HasDeposit(b.Position, trade));
    bool Fed(Building mine) => !Empty(mine, 0) || canFeed && player.GetFoodForBuilding(mine.BuildingType) > 0;
    bool Producer(Works trade, bool incoming) => buildings.Any(b => b.BuildingType == trade &&
        Running(b) && (incoming || !Empty(b, 0)));
    static bool Empty(Building b, int slot) =>
        b.GetResourceCountInStock(slot) == 0 && b.GetRequestedInStock(slot) == 0;

    // Reserve all outstanding orders before planning the next link. A site
    // over an unfinished bridge is not a supplier yet.
    bool FundedWorks(Works type) => Ready(type) || buildings.Any(b =>
        b.BuildingType == type && !b.IsDone && Connected(b) && !b.IsLeveling &&
        Stock(Good.Plank) >= promisedBoards && Stock(Good.Stone) >= promisedStone);

    void CheckIndustry()
    {
        int mines = 0, mineSites = 0, mealDeficit = 0, food = Stock(Good.Fish) + Stock(Good.Bread) + Stock(Good.Meat);
        fields = buildings.Any(b => b.BuildingType == Works.Farm && Running(b) &&
            FarmHasPlots(b.Position));
        grain = Stock(Good.Wheat) > 0 || fields;
        bool needsFarm = !fields && !buildings.Any(b => b.BuildingType == Works.Farm && !Running(b));
        flour = Stock(Good.Flour) > 0 || Producer(Works.Mill, grain);
        pigs = Stock(Good.Pig) > 0 || Producer(Works.PigFarm, grain);
        foodSource = fishSupply || Producer(Works.Butcher, pigs) || Producer(Works.Baker, flour);
        Building hungry = null;
        foreach (var b in buildings)
        {
            if (b.BuildingType is < Works.StoneMine or > Works.GoldMine || !Connected(b) || b.MinePaused) continue;
            if (!b.IsDone)
            {
                // A shaft needs food soon. Never count its building materials as meals.
                mineSites++;
                continue;
            }
            if (ShouldPause(b))
            {
                if (FeedsMegaJam(b)) Suggest("megaJam", b.Position, 94);
                else Suggest("pauseMine", b.Position, 79);
                continue;
            }
            if (!HasDeposit(b.Position, b.BuildingType)) continue;
            mines++;
            // At most two meals per shaft. A delivery for another mine
            // cannot feed a waiting miner here.
            mealDeficit += Math.Max(0, 2 - (int)(b.GetResourceCountInStock(0) + b.GetRequestedInStock(0)));
            if (Empty(b, 0) && player.GetFoodForBuilding(b.BuildingType) == 0)
                Suggest("feedMine", b.Position, foodSource || food > 0 ? 95 : 80,
                    b.BuildingType - Works.StoneMine);
            else if (Empty(b, 0) && b.AssignedWorker is { SerfState: Serf.State.Mining, MiningSubstate: 1, Animation: 98 })
                hungry ??= b;
        }
        if (hungry != null && foodSource) Suggest("hungryMine", hungry.Position, 92);

        bool lowFood = hungry != null || food < mealDeficit;
        int futureDemand = mealDeficit + 2 * mineSites;
        canFeed = !lowFood && (foodSource || food >= 3 + futureDemand);
        bool needStone = CheckMaterials();
        CheckPriority(lowFood);
        if (game.Unlocked(3) && needsFarm && Any(Works.PigFarm) && (Stock(Good.Wheat) < 3 || Goal("Wheat")))
            Build("pigsNeedFarm", Works.Farm, 83, Near(Works.PigFarm));
        if (player.EmergencyProgramActive) return;
        bool foundation = Ready(Works.Lumberjack) && Ready(Works.Sawmill);
        // Sow while the builders finish the first workshops, well before
        // the first mine uses up the food in the keep. A planned field is
        // not yet a grain supply for a pig farm.
        bool preparing = !game.HasMissionGoals && busySites <= 3 &&
            FundedWorks(Works.Lumberjack) && FundedWorks(Works.Sawmill) && FundedWorks(Works.Stonecutter);
        if (preparing && !Basics)
        {
            if (needsFarm && game.Unlocked(3) && !Any(Works.PigFarm) &&
                Stock(Good.Plank) - promisedBoards > 5 && Stock(Good.Stone) - promisedStone > 3)
                Build("farm", Works.Farm, 82, castle.Position, directOnly: true);
            if (game.Unlocked(5) && !Any(Works.CoalMine) && !Any(Works.IronMine))
            {
                sites ??= FindSites();
                if (mountains.Count > 0 && !mountains.Any(s => MarkedDeposit(s.Position, Works.CoalMine) > 0 ||
                    MarkedDeposit(s.Position, Works.IronMine) > 0))
                    CheckSurvey(Works.CoalMine, true, allowExpansion: false);
            }
        }
        if (!foundation && !lowFood && mineSites == 0) return;

        bool hungryPosts = posts.Any(b => Running(b) && b.MilitaryGoldCapacity > b.EffectiveMilitaryGold +
            b.GetRequested(Good.GoldBar) + b.GetRequested(Good.Beer));
        bool weakMorale = Developing && hungryPosts && player.KnightMorale < AIStrategy.MoraleGoal(1600);
        bool bowPost = game.BowRules && buildings.Any(b => b.BowProgress >= 0);
        // A small self-sufficient village should be able to take the next
        // step even if the player builds only what we suggest.
        bool startMining = CanExpand && timber && !game.HasMissionGoals;
        bool metals = game.Unlocked(5) && (startMining || needStone || Developing || bowPost || Any(Works.SteelSmelter) ||
            Any(Works.GoldSmelter) || Any(Works.WeaponSmith) || Any(Works.Bowyer) ||
            Goal("Coal") || Goal("IronOre") || Goal("Steel") || Goal("Sword") || Goal("Shield") || Goal("GoldBar"));
        bool foodNeeded = lowFood || food < futureDemand ||
            !foodSource && (mines + mineSites > 0 || Developing || metals || Goal("Food"));
        if (game.Unlocked(2) && !Any(Works.Fisher) && (foodNeeded || Goal("Fish")))
            Build("fisher", Works.Fisher, lowFood ? 90 : 68, hungry?.Position ?? castle.Position);
        if (game.Unlocked(3))
            CheckGrain(foodNeeded, weakMorale, lowFood, needsFarm, mines + mineSites > 0);

        if (game.HasMissionGoals && CanExpand && !lowFood) CheckCampaignSupply();
        if (metals && foundation) CheckMetals(needStone, weakMorale, bowPost, startMining);
    }

    void CheckCampaignSupply()
    {
        bool Landmark(Works type) => game.Project?.Find(type) is { } project &&
            Goal(project.Key) && game.CanFoundMonument(player.Index, type);

        if (Landmark(Works.Stock))
        {
            // Put the second store near the outlying workshops, away from the keep.
            var far = buildings.Where(b => Running(b) && land.Contains(b.FlagIndex) &&
                b.BuildingType is not (Works.Castle or Works.Stock) && !b.IsMilitary(false))
                .MaxBy(b => map.Distance(castle.Position, b.Position));
            if (far != null) Build("stock", Works.Stock, 64, far.Position, byLand: true);
        }

        if (Stock(Good.Beer) == 0 || game.SupplyRules && player.BeerTavern == 0 ||
            buildings.Any(b => b.BuildingType == Works.Tavern && !Running(b))) return;
        if (!Landmark(Works.Tavern) && !Goal("Tavern")) return;
        // Only these workers can visit. They cannot take a ferry to their table.
        var brewery = Near(Works.Brewery);
        var inns = buildings.Where(b => b.BuildingType == Works.Tavern).ToArray();
        var guest = buildings.Where(b => Running(b) && land.Contains(b.FlagIndex) &&
            b.BuildingType is Works.Lumberjack or Works.Forester or Works.Farm or Works.Baker or
                >= Works.StoneMine and <= Works.GoldMine)
            .MaxBy(b => inns.Length == 0 ? -map.Distance(b.Position, brewery) :
                inns.Min(inn => map.Distance(b.Position, inn.Position)));
        if (guest != null) Build("tavern", Works.Tavern, 64, guest.Position, byLand: true);
    }

    bool CheckMaterials()
    {
        int boards = Stock(Good.Plank), stone = Stock(Good.Stone), logs = Stock(Good.Lumber);
        bool lowBoards = boards - promisedBoards <= 5 && (busySites > 0 || player.EmergencyProgramActive);
        bool lowStone = stone - promisedStone <= 3;
        bool hasWood = false, hasStone = false;
        Building sparse = null;
        foreach (var b in buildings)
        {
            if (!Running(b)) continue;
            if (b.BuildingType == Works.Lumberjack && (!hasWood || sparse == null))
            {
                var walks = Walks(map.MoveDownRight(b.Position), 8, b.Position);
                int trees = 0;
                for (uint i = 1; i <= 128 && trees < 8; ++i)
                {
                    var tree = map.PositionAddSpirally(b.Position, i);
                    if (map.GetObject(tree) is >= Map.Object.Tree0 and <= Map.Object.Pine7 && walks.ContainsKey(tree))
                        trees++;
                }
                if (trees > 0) hasWood = true;
                if (trees < 8 && (Goal("Forester") || !buildings.Any(f => f.BuildingType == Works.Forester &&
                    map.Distance(f.Position, b.Position) <= 6))) sparse ??= b;
            }
            if (!hasStone && b.BuildingType == Works.Stonecutter && (!lowStone || AccessibleYield(b.Position, Works.Stonecutter)))
                hasStone = true;
        }
        timber = hasWood || logs > 0;
        if (sparse != null && !buildings.Any(b => b.BuildingType == Works.Forester && !b.IsDone))
            Build("forester", Works.Forester, hasWood ? 73 : 96, sparse.Position);
        if (!Any(Works.Lumberjack) || lowBoards && logs < 3 && planned[(int)Works.Lumberjack] == finished[(int)Works.Lumberjack] &&
            (!hasWood || buildings.Any(b => b.BuildingType == Works.Sawmill && Running(b) && Empty(b, 0))))
            Build("lumberjack", Works.Lumberjack, !hasWood ? 99 : 89, Near(Works.Sawmill));
        if (!Any(Works.Sawmill) && timber ||
            lowBoards && logs >= 6 && planned[(int)Works.Sawmill] == finished[(int)Works.Sawmill])
            Build("sawmill", Works.Sawmill, !Any(Works.Sawmill) ? 98 : 90, Near(Works.Lumberjack));
        bool needStone = !hasStone && !ProductiveMine(Works.StoneMine) &&
            !buildings.Any(b => b.BuildingType == Works.StoneMine && (!b.IsDone || !Connected(b))) &&
            planned[(int)Works.Stonecutter] == finished[(int)Works.Stonecutter];
        if (needStone && !buildings.Any(b => b.BuildingType == Works.StoneMine && HasDeposit(b.Position, Works.StoneMine))
            && Build("stonecutter", Works.Stonecutter, lowStone ? 98 : 94, castle.Position)) return false;
        return needStone;
    }

    void CheckGrain(bool foodNeeded, bool weakMorale, bool lowFood, bool needsFarm, bool mining)
    {
        bool bread = Goal("Bread");
        bool meat = Goal("Meat");
        bool beer = Goal("Beer") || (Any(Works.Tavern) || Goal("Tavern")) &&
            (!game.SupplyRules || player.BeerTavern > 0) && Stock(Good.Beer) == 0 ||
            game.Unlocked(7) && player.BeerMilitary > 0 && (weakMorale || Mature);
        if (needsFarm && !Any(Works.PigFarm) &&
            (Goal("Wheat") || foodNeeded || Any(Works.Mill) || Any(Works.Brewery) ||
                Any(Works.Baker) || Any(Works.Butcher) || bread || meat || beer))
        {
            bool reserve = !foodNeeded && Stock(Good.Wheat) >= 3 && !Goal("Wheat");
            // Give the first crop a head start over optional workshops and
            // a second survey. A waiting miner can still use fish sooner.
            bool sowEarly = Basics && foodNeeded && !mining && !foodSource && !game.HasMissionGoals;
            Build("farm", Works.Farm, lowFood ? 84 : sowEarly ? 75 : reserve ? 43 : 69,
                Any(Works.Mill) ? Near(Works.Mill) : Near(Works.Brewery), directOnly: reserve);
        }
        bool needMill = bread || Any(Works.Baker) || foodNeeded && !Any(Works.PigFarm) && (!beer || lowFood || mining);
        if (needMill && grain && (fields || Any(Works.Baker) || bread || lowFood) && !Any(Works.Mill))
            Build("mill", Works.Mill, lowFood ? 84 : 67, Near(Works.Farm));
        if (flour && (Ready(Works.Mill) || bread || lowFood) && !Any(Works.Baker) && (foodNeeded || bread || Any(Works.Mill)))
            Build("baker", Works.Baker, lowFood ? 88 : 69, Near(Works.Mill));
        if (fields && !Any(Works.PigFarm) && (Any(Works.Butcher) || meat || lowFood && Ready(Works.Baker)))
            Build("pigFarm", Works.PigFarm, 68, Near(Works.Farm));
        if (!Any(Works.Butcher) && pigs && (Ready(Works.PigFarm) || meat || lowFood))
            Build("butcher", Works.Butcher, lowFood ? 88 : 71, Near(Works.PigFarm));
        if (CanExpand && grain && beer && !lowFood && !Any(Works.Brewery) && (Goal("Beer") || Stock(Good.Beer) < 3))
            Build("brewery", Works.Brewery, weakMorale ? 77 : 49, Near(Works.Farm));
    }

    void CheckMetals(bool needStone, bool weakMorale, bool bowPost, bool startMining)
    {
        bool iron = Stock(Good.IronOre) > 0 || ProductiveMine(Works.IronMine);
        bool gold = Stock(Good.GoldOre) > 0 || ProductiveMine(Works.GoldMine);
        bool coal = Stock(Good.Coal) > 0 || ProductiveMine(Works.CoalMine);
        bool steel = Stock(Good.Steel) > 0 || buildings.Any(b => b.BuildingType == Works.SteelSmelter &&
            Running(b) && (iron || !Empty(b, 1)) && (coal || !Empty(b, 0)));
        bool wantGold = weakMorale || Any(Works.GoldSmelter) || Goal("GoldBar");
        bool weapons = Goal("Sword") || Goal("Shield");
        bool wantSteel = Developing || Ready(Works.IronMine) || Ready(Works.CoalMine) || bowPost || Any(Works.SteelSmelter) || Any(Works.WeaponSmith) || Any(Works.Bowyer) ||
            Goal("Steel") || weapons;

        Works survey = Works.None;
        void Mine(string key, Works type, bool need, int priority)
        {
            if (!need || ProductiveMine(type)) return;
            if (buildings.Any(b => b.BuildingType == type && (!b.IsDone || !Connected(b)))) return;
            if (buildings.FirstOrDefault(b => b.BuildingType == type && HasDeposit(b.Position, type)) is { } existing)
            {
                if (existing.MinePaused && game.RulesV33 && game.Unlocked(Game.Lessons.MinePause) &&
                    Fed(existing)) Suggest("resumeMine", existing.Position, priority + 12);
                return;
            }
            // Prospecting needs no rations. Wait for food before building the mine itself.
            if (player.GetFoodForBuilding(type) == 0) return;
            sites ??= FindSites();
            if (!mountains.Any(site => MarkedDeposit(site.Position, type) > 0))
            {
                if (survey == Works.None) survey = type;
            }
            else if (canFeed) Build(key, type, priority, castle.Position);
        }
        Mine("stoneMine", Works.StoneMine, needStone &&
            (!Any(Works.StoneMine) || Stock(Good.Stone) - promisedStone <= 3 || Goal("Stone")), 82);
        Mine("coalMine", Works.CoalMine, Goal("Coal") || startMining && !Any(Works.CoalMine) || !coal && (wantSteel || wantGold), 64);
        Mine("ironMine", Works.IronMine, Goal("IronOre") || startMining && !Any(Works.IronMine) || !iron && wantSteel, 63);
        Mine("goldMine", Works.GoldMine, !gold && wantGold, 62);
        if (survey != Works.None) CheckSurvey(survey, !coal || !iron || startMining && !Any(Works.CoalMine) && !Any(Works.IronMine));
        if (!CanExpand) return;
        if (coal && iron && !Any(Works.SteelSmelter) && wantSteel)
            Build("steelSmelter", Works.SteelSmelter, 66, Near(Works.IronMine));
        if (coal && gold && !Any(Works.GoldSmelter) && wantGold && (Goal("GoldBar") || Stock(Good.GoldBar) < 3))
            Build("goldSmelter", Works.GoldSmelter, weakMorale ? 78 : 57, Near(Works.GoldMine));
        if (steel && coal && !Any(Works.WeaponSmith) && (weapons || Mature || player.KnightEquipmentSets() < 3))
            Build("weaponSmith", Works.WeaponSmith, 61, Near(Works.SteelSmelter));
        if (timber && steel && game.BowRules && !Any(Works.Bowyer) && (Mature || bowPost))
            Build("bowyer", Works.Bowyer, 53, Near(Works.SteelSmelter));
    }
}
