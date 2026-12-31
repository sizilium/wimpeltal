using System.Collections.Generic;
using System.Linq;
using Works = Wimpeltal.Building.Type;
using Target = Wimpeltal.AI.AttackTarget;

namespace Wimpeltal;

// A single commission per realm. Only the first site uses the longer recipe.
// The flag, production, jobs and garrison still belong to the underlying trade.
internal sealed class CampaignProject(int number, Works type, string frame, string finish,
    Target target, params MissionGoal[] objectives)
{
    public const int Count = 26;
    public const uint ArtIndex = 5400;
    public readonly int Cell = number - 5;
    public static int Size(int cell) => (cell % Count) switch { < 6 => 64, < 16 => 68, _ => 72 };
    public readonly Works Type = type;
    public readonly string Key = "Monument" + number;
    public string Name => GameInfo.MissionGoalText(Key);
    public readonly Target RivalTarget = target;
    public readonly ConstructionInfo Recipe = new(Building.ConstructionInfos[(int)type].MapObject, frame, finish);
    // Resolve a production plan once per definition. A later mission can combine
    // the same goods, buildings and garrisons without adding an AI branch.
    Works[] supplyChain;
    public Works[] SupplyChain => supplyChain ??= objectives.SelectMany(g => Chain(g.Key))
        .Concat(Monuments().SelectMany(m => Inputs(m.Type).Append(m.Type))).Distinct().ToArray();

    internal static Works[] Chain(string key) => key switch
    {
        "Food" or "Bread" => [Works.Farm, Works.Mill, Works.Baker],
        "Fish" => [Works.Fisher],
        "Wheat" => [Works.Farm],
        "Meat" => [Works.Farm, Works.PigFarm, Works.Butcher],
        "Beer" => [Works.Farm, Works.Brewery],
        "Plank" => [Works.Lumberjack, Works.Sawmill, Works.Forester],
        "Stone" => [Works.Stonecutter],
        "Coal" => [Works.CoalMine],
        "IronOre" => [Works.IronMine],
        "Steel" => [Works.CoalMine, Works.IronMine, Works.SteelSmelter],
        "Sword" or "Shield" => [.. Chain("Steel"), Works.WeaponSmith],
        "GoldBar" => [Works.CoalMine, Works.GoldMine, Works.GoldSmelter],
        "Posts" => [Works.Hut],
        "Towers" => [Works.Tower],
        _ when Game.RequiredBuilding(key) is { } b => [.. Inputs(b), b],
        _ => throw new System.ArgumentException("Unknown campaign goal " + key)
    };

    internal static Works[] Inputs(Works type) => type switch
    {
        Works.Tavern => Chain("Beer"),
        Works.Brewery or Works.Mill => [Works.Farm],
        Works.WeaponSmith => Chain("Steel"),
        Works.SteelSmelter => [Works.CoalMine, Works.IronMine],
        Works.GoldSmelter => [Works.CoalMine, Works.GoldMine],
        _ => []
    };

    public CampaignProject[] Additional { get; init; } = [];
    public IEnumerable<CampaignProject> Monuments()
    {
        yield return this;
        foreach (var other in Additional) yield return other;
    }

    public CampaignProject Find(Works trade) => Type == trade ? this :
        System.Array.Find(Additional, item => item.Type == trade);
    public CampaignProject Find(string key) => Key == key ? this :
        System.Array.Find(Additional, item => item.Key == key);

    public MissionGoal[] Goals() => [.. Monuments().Select(m => new MissionGoal(m.Key, 0, 1)), .. objectives];
}

public partial class GameInfo
{
    internal static CampaignProject Project(int level) =>
        level == 30 ? finale : level >= 4 && level - 4 < commissions.Length ? commissions[level - 4] : null;

    static readonly CampaignProject[] commissions =
    [
        new(5, Works.Stock, "PPPS", "SSPP", Target.FoodProduction,
            new("Bread", 0, 16), new("Posts", 0, 3), new("Coal", 0, 8)),
        new(6, Works.Mill, "PPP", "SSPP", Target.Stocks,
            new("Wheat", 0, 22), new("Bread", 0, 16), new("Posts", 0, 3)),
        new(7, Works.Tavern, "PPPS", "SSPP", Target.FoodProduction,
            new("Bread", 0, 16), new("Beer", 0, 8), new("Posts", 0, 3)),
        new(8, Works.SteelSmelter, "PPPS", "SSPP", Target.MaterialProduction,
            new("Plank", 0, 24), new("Steel", 0, 8), new("Posts", 0, 3)),
        new(9, Works.Tower, "PPPS", "SSPP", Target.SmallMilitary,
            new("Towers", 0, 2), new("Fish", 0, 18), new("Shield", 0, 6)),
        new(10, Works.Fortress, "PPPPS", "SSSSP", Target.FoodProduction,
            new("Fish", 0, 24), new("Plank", 0, 32), new("Shield", 0, 6)),
        new(11, Works.Sawmill, "PP", "SSSSSS", Target.MaterialProduction,
            new("Plank", 0, 66), new("Stone", 0, 36), new("Forester", 0, 3)),
        new(12, Works.Fortress, "PPPPPS", "SSSSPP", Target.Stocks,
            new("Bread", 0, 48), new("Tavern", 0, 2), new("Shield", 0, 12)),
        new(13, Works.Brewery, "PPPPPS", "SSSSPP", Target.FoodProduction,
            new("Bread", 0, 35), new("Beer", 0, 32), new("Tavern", 0, 3)),
        new(14, Works.TrainingArena, "PPPPPPPS", "SSSSSSSP", Target.SmallMilitary,
            new("Bread", 0, 45), new("Shield", 0, 12), new("Posts", 0, 6)),
        new(15, Works.WeaponSmith, "PPPPPS", "SSSSPP", Target.WeaponProduction,
            new("Shield", 0, 12), new("Posts", 0, 6)),
        new(16, Works.Stock, "PPPPPS", "SSSSPP", Target.Stocks,
            new("Fish", 0, 40), new("Plank", 0, 65), new("Posts", 0, 6)),
        new(17, Works.Farm, "PPPPPS", "SSSSPP", Target.FoodProduction,
            new("Wheat", 0, 72), new("Bread", 0, 40), new("Towers", 0, 3)),
        new(18, Works.Mill, "PPPP", "SSSSPP", Target.FoodProduction,
            new("Bread", 0, 40), new("Fish", 0, 35), new("Posts", 0, 6)),
        new(19, Works.WeaponSmith, "PPPPPS", "SSSSPP", Target.Mines,
            new("IronOre", 0, 36), new("Sword", 0, 20)),
        new(20, Works.Tower, "PPPPPS", "SSSSPP", Target.MaterialProduction,
            new("Wheat", 0, 56), new("Plank", 0, 75), new("Coal", 0, 40)),
        new(21, Works.Farm, "PPPPPPS", "SSSSSPP", Target.FoodProduction,
            new("Wheat", 0, 84), new("Beer", 0, 40), new("Posts", 0, 8)),
        new(22, Works.Stock, "PPPPPPS", "SSSSSPP", Target.MaterialProduction,
            new("Plank", 0, 96), new("Steel", 0, 24), new("Towers", 0, 5)),
        new(23, Works.GoldSmelter, "PPPPPPS", "SSSSSPP", Target.Mines,
            new("Fish", 0, 68), new("GoldBar", 0, 24)),
        new(24, Works.Brewery, "PPPPPPS", "SSSSSPP", Target.FoodProduction,
            new("Beer", 0, 54), new("Bread", 0, 60), new("Tavern", 0, 3)),
        new(25, Works.TrainingArena, "PPPPPPPS", "SSSSSSSP", Target.WeaponProduction,
            new("Sword", 0, 24), new("Towers", 0, 6)),
        new(26, Works.Tavern, "PPPPPPS", "SSSSSPP", Target.Stocks,
            new("Posts", 0, 10), new("Food", 0, 96), new("Beer", 0, 42)),
        new(27, Works.Fortress, "PPPPPPSS", "SSSSSSPP", Target.MaterialProduction,
            new("Stone", 0, 84), new("Shield", 0, 28)),
        new(28, Works.SteelSmelter, "PPPPPPSS", "SSSSSSPP", Target.Mines,
            new("Steel", 0, 42), new("Bread", 0, 72)),
        new(29, Works.GoldSmelter, "PPPPPPSS", "SSSSSSPP", Target.Mines,
            new("GoldBar", 0, 30), new("Sword", 0, 22)),
        new(30, Works.Stock, "PPPPPPSS", "SSSSSSPP", Target.Stocks,
            new("Plank", 0, 120), new("Bread", 0, 84), new("GoldBar", 0, 32)),
    ];

    // Reunite the palace, observatory tower, gardens, foundry and tournament ring.
    static readonly CampaignProject finale = new(30, Works.Stock, "PPPPPPSS", "SSSSSSPP", Target.MaterialProduction,
        new("Steel", 0, 48), new("Beer", 0, 68))
    {
        Additional = [commissions[20-5], commissions[17-5], commissions[28-5], commissions[25-5]]
    };
}
