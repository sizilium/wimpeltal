using System;
using System.Collections.Generic;

namespace Wimpeltal.AIStates;

internal static class AIBridge
{
    internal static bool Pending(Game game, Flag target)
    {
        if (!game.BridgeRules || game.Bridges.Count == 0) return false;
        foreach (var span in game.Bridges)
            if (!span.Finished && span.End == target.Position && span.Owner == target.Player)
                return true;
        return false;
    }

    // Rule 29 can select a workplace across the river and connect its
    // supply bank first. A search is read-only, even for an unbuilt site.
    internal readonly record struct Plan(uint Bank, Direction Across, Road Approach, long Score)
    {
        internal bool Build(Game game, Player player)
        {
            if (Approach != null)
            {
                bool newFlag = !game.Map.HasFlag(Bank);
                if (newFlag && !game.BuildFlag(Bank, player)) return false;
                if (!game.BuildRoad(Approach, player))
                {
                    if (newFlag) game.DemolishFlag(Bank, player);
                    return false;
                }
            }
            return game.BuildBridge(Bank, Across, player);
        }
    }

    internal static Plan? Find(AI ai, Game game, Player player, uint target, Flag.InventoryRoutes routes,
        long limit = long.MaxValue, bool shortcut = false, bool river = false)
    {
        if (!game.BridgePlanning || !game.BridgeRules || game.GameTypeValue != (int)Game.GameType.OnePlayer && game.MissionRiver.Length == 0)
            return null;
        var map = game.Map;
        Plan? best = null;
        for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
        {
            if (!map.IsInWater(map.Move(target, dir)) ||
                !game.BridgeSite(target, dir, player, out var bank, out int length) ||
                river && !game.CrossesRiver(target, dir, length) ||
                ai.WasRoadDemolished(target, bank)) continue;
            foreach (var b in game.Bridges)
                if (b.Owner == player.Index && !b.Finished) return null;

            // Spare timber for the next site. A second connection needs a
            // bigger saving and a larger surplus than a first connection.
            long overhead = (length + (shortcut ? 6 : 3)) * (Serf.FlatStepTicks - 1);
            if (overhead >= limit) continue;
            var near = game.GetFlagAtPosition(bank);
            if (near != null && routes.Cost(near) != uint.MaxValue)
            {
                Consider(near, null);
                continue;
            }
            if (shortcut) continue;

            foreach (var source in game.GetPlayerFlags(player))
            {
                if (source.Index == 0 || source.Position == target ||
                    map.Distance(source.Position, bank) is < 2 or > 6 ||
                    ai.WasRoadDemolished(source.Position, bank) || routes.Cost(source) == uint.MaxValue)
                    continue;
                var road = Pathfinder.FindShortestPath(map, source.Position, bank, maxLength: 6,
                    blockedPosition: map.MoveUpLeft(target), landOnly: true);
                if (road.Valid && !road.HasPosition(map, target)) Consider(source, road);
            }

            void Consider(Flag source, Road approach)
            {
                long score = overhead + routes.Cost(source) + (approach?.Cost ?? 0);
                if (score >= limit || !Affordable(game, player, source, game.BridgePlanks(length) + (shortcut ? 4 : 0)))
                    return;
                best = new Plan(bank, dir.Reverse(), approach, score);
                limit = score;
            }
        }
        return best;
    }

    internal static bool TryMission(AI ai, Game game, Player player)
    {
        foreach (var b in game.Bridges)
            if (b.Owner == player.Index && (!b.Finished || game.CrossesRiver(b.Start, b.Direction, b.Length)))
                return false;
        var routes = ai.LinkRoutes(Building.Type.None);
        Plan? best = null;
        var seen = new HashSet<uint>();
        foreach (var water in game.MissionRiver)
        for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
        {
            uint bank = game.Map.Move(water, dir);
            if (!seen.Add(bank) || game.Map.IsInWater(bank) || game.Map.GetOwner(bank) != player.Index) continue;
            if (Find(ai, game, player, bank, routes, best?.Score ?? long.MaxValue, river: true) is { } plan)
                best = plan;
        }
        return best?.Build(game, player) == true;
    }

    static bool Affordable(Game game, Player player, Flag source, int cost)
    {
        var stores = game.SupplyStores(source, out uint reserved, out _, needsPassage: true);
        long available = 0;
        foreach (var stock in stores)
        {
            long planks = stock.GetCountOf(Resource.Type.Plank);
            if (stock.Index == player.CastleInventoryIndex) planks -= Player.SawmillPlankReserve;
            available += Math.Max(0, planks);
        }
        return available - reserved >= cost;
    }

    // Only improve existing routes after all isolated flags were considered.
    // Avoid spending on an empty junction or building both ways at once.
    internal static bool TryShortcut(AI ai, Game game, Player player, IEnumerable<Flag> flags)
    {
        if (!game.BridgeRules || !game.BridgePlanning || game.GameTypeValue != (int)Game.GameType.OnePlayer && game.MissionRiver.Length == 0)
            return false;
        foreach (var span in game.Bridges)
            if (span.Owner == player.Index && !span.Finished) return false;
        Plan? best = null;
        long saving = 0;
        var routes = ai.LinkRoutes(Building.Type.None);
        foreach (var flag in flags)
        {
            if (flag.Building is not { IsBurning: false, IsDone: true } || flag.HasInventory() ||
                game.HasBridgeBank(flag.Position)) continue;
            bool onBank = false;
            for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
                if (game.Map.IsInWater(game.Map.Move(flag.Position, dir))) { onBank = true; break; }
            if (!onBank) continue;
            uint current = routes.Cost(flag);
            if (current == uint.MaxValue || current <= saving + 8 * (Serf.FlatStepTicks - 1)) continue;
            if (Find(ai, game, player, flag.Position, routes, current - saving, shortcut: true) is { } plan)
            {
                best = plan;
                saving = current - plan.Score;
            }
        }
        return best?.Build(game, player) == true;
    }

    // Called only after the usual short land connection failed. Rescue an
    // existing workplace, never build a crossing to an unused flag.
    internal static bool TrySupply(AI ai, Game game, Player player, Flag target)
    {
        if (game.BridgePlanning || !game.BridgeRules || game.GameTypeValue != (int)Game.GameType.OnePlayer ||
            target.Player != player.Index || target.Building is not { IsBurning: false } ||
            target.HasInventory() || target.GetCostToNearestInventory(false, false) != uint.MaxValue)
            return false;

        // Don't promise the same boards or worker to several sites.
        foreach (var span in game.Bridges)
            if (!span.Finished && span.Owner == player.Index) return false;

        var map = game.Map;
        for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
        {
            uint bank = map.Move(target.Position, dir);
            if (!map.IsInWater(bank)) continue;
            bank = map.Move(bank, dir);
            int length = 2;
            if (map.IsInWater(bank))
            {
                bank = map.Move(bank, dir);
                length++;
            }
            if (!map.HasFlag(bank) || ai.WasRoadDemolished(target.Position, bank) ||
                !game.CanBuildBridge(bank, dir.Reverse(), player, out uint end) || end != target.Position)
                continue;

            if (Affordable(game, player, game.GetFlagAtPosition(bank), game.BridgePlanks(length)))
                return game.BuildBridge(bank, dir.Reverse(), player);
        }
        return false;
    }
}
