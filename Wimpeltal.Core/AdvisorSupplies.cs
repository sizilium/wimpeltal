using System;
using System.Collections.Generic;
using System.Linq;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

internal sealed partial class SettlementAdvisor
{
    bool ShouldPause(Building mine)
    {
        if (!game.RulesV33 || !game.Unlocked(Game.Lessons.MinePause) || !mine.HasSerf ||
            mine.IsMonument || player.EmergencyProgramActive ||
            game.GetFlag(mine.FlagIndex) is not { ResourceCount: >= Serf.OverloadedRoadBacklog } flag)
            return false;
        Good output = mine.BuildingType switch
        {
            Works.StoneMine => Good.Stone, Works.CoalMine => Good.Coal,
            Works.IronMine => Good.IronOre, _ => Good.GoldOre
        };
        if (Stock(output) < 16) return false;
        int waiting = 0;
        for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; i++)
            if (flag.GetResourceAtSlot(i) == output) waiting++;
        if (waiting < Serf.OverloadedRoadBacklog || Goal(output.ToString()) ||
            game.TradeOrders.Any(o => o.Owner == player.Index && !o.Paused && o.Load.Contains(output))) return false;

        // Keep enough for open building orders or a full refill of every
        // consumer. Do not interrupt a chain working on a mission goal.
        int reserve = 16;
        if (output == Good.Stone)
        {
            foreach (var b in buildings)
                if (!b.IsDone) reserve += (int)Player.GetMaterialsToDeliver(b, 1);
                else if (b.BowProgress is >= 0 and < 100) reserve += b.MissingBowStones;
        }
        if (output is Good.Coal or Good.IronOre)
        {
            if (Goal("Steel") || Goal("Sword") || Goal("Shield") || Goal("Bow")) return false;
            reserve += 8 * planned[(int)Works.SteelSmelter];
        }
        if (output is Good.Coal or Good.GoldOre)
        {
            if (Goal("GoldBar")) return false;
            reserve += 8 * planned[(int)Works.GoldSmelter];
        }
        if (output == Good.Coal) reserve += 8 * planned[(int)Works.WeaponSmith];
        return Stock(output) >= reserve;
    }

    // Several full flags in a row, each waiting for the next one.
    const int MegaJamFlags = 3;

    bool FeedsMegaJam(Building mine)
    {
        var flag = game.GetFlag(mine.FlagIndex);
        var seen = new HashSet<uint>();
        int full = 0;
        while (flag != null && seen.Add(flag.Index) && flag.FreeSlots <= 1)
        {
            if (++full == MegaJamFlags) return true;
            var ways = new int[6];
            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; i++)
                if (flag.GetResourceAtSlot(i) != Good.None && flag.WayOut(i) is >= Direction.Right and <= Direction.Up and var way)
                    ways[(int)way]++;
            var most = (Direction)Array.IndexOf(ways, ways.Max());
            flag = ways.Max() > 0 && flag.HasPath(most) ? flag.GetOtherEndFlag(most) : null;
        }
        return false;
    }

    void CheckPriority(bool lowFood)
    {
        if (busySites < 2 || !game.Unlocked(Game.Lessons.SitePriority) ||
            buildings.Any(b => b.ConstructionPriority) || game.HasPendingBridge(player.Index)) return;
        bool Candidate(Building b) => !b.IsDone && b.CanPrioritizeConstruction && !b.IsLeveling &&
            passage.Contains(b.FlagIndex) && (!player.EmergencyProgramActive ||
                b.BuildingType is Works.Lumberjack or Works.Stonecutter or Works.Sawmill);
        var targets = player.ReservePlankTargets();
        bool Eligible(Building b) => Array.IndexOf(targets, b.BuildingType) >= 0;
        int locked = (int)Math.Min(Player.SawmillPlankReserve, castle.Inventory.GetCountOf(Good.Plank));
        int boards = 0, stones = 0, reserveDemand = 0;
        foreach (var b in buildings)
        {
            if (!Candidate(b)) continue;
            int planks = (int)Player.GetMaterialsToDeliver(b, 0);
            boards += planks;
            if (Eligible(b)) reserveDemand += planks;
            stones += (int)Player.GetMaterialsToDeliver(b, 1);
        }
        // Already delivered or requested goods cannot be redirected. A
        // protected sawmill reserve is not in competition with other sites.
        bool Contested(Building b)
        {
            int wood = (int)Player.GetMaterialsToDeliver(b, 0), rock = (int)Player.GetMaterialsToDeliver(b, 1);
            int available = Stock(Good.Plank) - (Eligible(b) ? 0 : locked);
            if (available < wood || Stock(Good.Stone) < rock) return false;
            if (rock > 0 && stones > Stock(Good.Stone)) return true;
            if (wood == 0 || Eligible(b) && reserveDemand <= locked) return false;
            return boards > Stock(Good.Plank) - locked + Math.Min(locked, reserveDemand);
        }
        foreach (var b in buildings)
        {
            if (!Candidate(b) || Ready(b.BuildingType)) continue;
            int urgency = b.BuildingType switch
            {
                Works.Sawmill when timber => 98,
                Works.Lumberjack when Stock(Good.Lumber) < 3 && AccessibleYield(b.Position, Works.Lumberjack) => 97,
                Works.Stonecutter when !ProductiveMine(Works.StoneMine) && Stock(Good.Stone) <= 3 &&
                    AccessibleYield(b.Position, Works.Stonecutter) => 96,
                _ when player.EmergencyProgramActive || !lowFood => 0,
                Works.Fisher when HasFishingGround(b.Position, allowRecovery: false) => 91,
                Works.Baker when flour => 91,
                Works.Butcher when pigs => 91,
                // A contested upstream site helps only if it completes the chain.
                Works.Mill when !foodSource && grain && Ready(Works.Baker) => 90,
                Works.PigFarm when !foodSource && grain && Ready(Works.Butcher) => 90,
                Works.Farm when !foodSource && !grain && (Ready(Works.Mill) && Ready(Works.Baker) ||
                    Ready(Works.PigFarm) && Ready(Works.Butcher)) && FarmHasPlots(b.Position) => 90,
                _ => 0
            };
            if (urgency != 0 && Contested(b))
                Suggest("prioritize", b.Position, urgency);
        }
    }
}
