using System;
using System.Linq;

namespace Wimpeltal;

// Skill is the original 0..40 slider. Increase planning effort, never resources
// or simulation speed. No new mutable state or wall-clock-dependent decisions.
internal static class AIStrategy
{
    internal static int Effort(Game game, uint skill) =>
        game.StrategicAI ? (int)(skill * skill) : 0;

    internal static int Scale(int effort, int maximum) => (effort * maximum + 800) / 1600;

    internal static uint CastleWatch(int available, int effort, bool assault)
    {
        // Includes the existing guards. Keep a pair on an exposed gate
        // once two more knights remain for expansion and replacements.
        int target = assault ? 5 + Scale(effort, 3) : 3 + Scale(effort, 2);
        int budget = assault ? Math.Max(2, available - 2) : Math.Max(available >= 4 ? 2 : 1, available / 3);
        return (uint)Math.Min(target, budget);
    }

    // The base morale is 1024. Only delivered supplies count. A poor army
    // waits for a better opening unless the prize justifies the risk.
    internal static int MoraleGoal(int effort) => 1024 + Scale(effort, 640);

    internal static bool WorthRisk(int effort, uint morale, int troops, int defenders, int value)
    {
        if (value >= 22 || morale >= MoraleGoal(effort)) return true;
        int shortfall = MoraleGoal(effort) - (int)morale;
        // An undefended post remains viable even without a gold deposit.
        return defenders == 0 || troops >= defenders + 2 + (shortfall + 399) / 400;
    }

    // Use the normal castle assault ceiling when the garrison would
    // otherwise exceed the personality's field limit. Actual troops still
    // come only from nearby posts, after their local defence reserve.
    internal static int SortieLimit(int limit, int defenders, bool castle) =>
        castle ? Math.Min(20, Math.Max(limit, defenders + 4)) : Math.Min(limit, defenders * 2 + 3);

    // Prefer taking a castle or relieving pressure near our own keep. A
    // favourable force ratio matters more than a tempting but costly objective.
    internal static int TargetScore(int available, int defenders, int limit,
        bool castle, int distanceHome, bool preferred, bool engaged)
    {
        int margin = Math.Min(available, limit) - defenders;
        if (margin < 2 || available < 3) return int.MinValue;
        return Math.Min(margin, 6) * 4 + (castle ? 30 : 0) +
            Math.Max(0, 18 - distanceHome) + (preferred ? 5 : 0) - (engaged ? 12 : 0);
    }

    // Add capacity at the bottleneck only. A mill cannot fix a shortage of logs.
    internal static Building.Type Bottleneck(int effort, int boards, int logs, int stone)
    {
        if (effort == 0) return Building.Type.None;
        int reserve = Scale(effort, 18);
        if (boards < reserve && boards <= stone * 2)
            return logs >= 6 ? Building.Type.Sawmill : Building.Type.Lumberjack;
        return stone < (reserve + 1) / 2 ? Building.Type.Stonecutter : Building.Type.None;
    }
}

public partial class Game
{
    // First-order estimate only: do not mutate ownership, remove buildings or
    // recursively simulate subsequent captures while evaluating alternatives.
    internal int CaptureValue(Player attacker, Building target)
    {
        if (target.BuildingType == Building.Type.Castle) return 40;
        var defender = GetPlayer(target.Player);
        // Finishing a realm is worth a full sortie, even at a small hut.
        // Less skilled opponents evaluate strategic targets less often.
        if (AllMilitaryVictory && !OwnCastleStands(defender) && HoldsRealm(target) &&
            !Buildings.Any(b => b != target && b.Player == defender.Index && HoldsRealm(b))) return 40;
        var owners = CalculateLandOwners(target.Position, capturingPlayer: attacker);
        int gain = 0, rivalGain = 0, production = 0, junctions = 0;
        int k = 0;
        for (int y = -LandCalculateRadius; y <= LandCalculateRadius; y++)
        for (int x = -LandCalculateRadius; x <= LandCalculateRadius; x++)
        {
            int after = owners[k++];
            var pos = Map.PositionAdd(target.Position, x, y);
            if (!Map.HasOwner(pos) || Map.GetOwner(pos) != defender.Index) continue;
            bool lost = after != defender.Index;
            if (lost && !Map.IsInWater(pos))
            {
                if (AreAllies((uint)after, attacker.Index)) gain++;
                else if (after >= 0) rivalGain++;
            }
            // OccupyEnemyBuilding clears the ring at distance two, even
            // where a neighbouring watchtower would preserve ownership.
            if (Map.HasBuilding(pos) && GetBuildingAtPosition(pos) is { IsBurning: false } b &&
                b != target && b.Player == defender.Index &&
                (lost || (b.BuildingType != Building.Type.Castle && Map.Distance(pos, target.Position) == 2)))
            {
                int value = b.BuildingType switch
                {
                    Building.Type.Stock or Building.Type.Castle => 18,
                    Building.Type.WeaponSmith or Building.Type.SteelSmelter => 14,
                    Building.Type.CoalMine or Building.Type.IronMine or Building.Type.GoldMine => 10,
                    Building.Type.Sawmill or Building.Type.Lumberjack or Building.Type.Stonecutter => 8,
                    Building.Type.Farm or Building.Type.Mill or Building.Type.Baker => 6,
                    _ => 3
                };
                if (Project is { } project)
                {
                    if (b.IsMonument) value += 14;
                    else if (project.SupplyChain.Contains(b.BuildingType)) value += 5;
                }
                production += b.IsDone ? value : value / 3;
            }
            if (Map.HasFlag(pos) && (lost || pos == Map.MoveDownRight(target.Position)))
            {
                int paths = System.Numerics.BitOperations.PopCount((uint)Map.Paths(pos));
                junctions += Math.Max(0, paths - 2);
            }
        }
        int approach = defender.HasCastle && (!AllMilitaryVictory || OwnCastleStands(defender))
            ? Math.Max(0, 18 - Map.Distance(target.Position, defender.CastlePosition)) : 0;
        return (target.IsMonument ? 14 : 0) + Math.Min(24, production) + Math.Min(8, junctions * 2) + approach +
            Math.Clamp((gain - rivalGain) / 12, -6, 8);
    }
}
