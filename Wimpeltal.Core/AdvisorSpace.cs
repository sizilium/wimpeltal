using System.Linq;
using System.Numerics;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

internal sealed partial class SettlementAdvisor
{
    // This is a last resort for an essential first building. Nothing on the
    // map is temporarily removed, even to probe a site.
    uint LookForSpace(Works type)
    {
        const uint none = Global.INVALID_MAPPOS;
        if (Any(type) || player.CastleUnderSiege || game.CanFoundMonument(player.Index, type) ||
            game.HasPendingBridge(player.Index)) return none;
        if (type == Works.Sawmill)
        {
            if (Stock(Good.Plank) > 12 || !Ready(Works.Lumberjack) && Stock(Good.Lumber) < 2) return none;
        }
        else if (Stock(Good.Wheat) >= 3 || !(Ready(Works.PigFarm) || Ready(Works.Mill) ||
            Ready(Works.Brewery) || Goal("Wheat")) || !Ready(Works.Sawmill)) return none;

        // Prefer even a longer connection. A free plot with an uncertain
        // approach is still a reason not to recommend demolition.
        var routes = FindApproaches(18);
        bool uncertain = false;
        foreach (var (gate, route) in routes)
        {
            var site = map.MoveUpLeft(gate);
            if (!game.CanBuildBuilding(site, type, player)) continue;
            var walk = gate;
            var fields = type == Works.Farm ? Walks(gate, 8, site) : null;
            while (walk != site && routes[walk].Length != 0)
            {
                fields?.Remove(walk);
                walk = routes[walk].Previous;
            }
            if (fields != null && Yield(site, type, fields) == 0) continue;
            if (walk != site && (!map.HasFlag(gate) || route.Length == 0)) return site;
            uncertain = true;
        }
        if (uncertain) return none;

        int priority = type == Works.Sawmill ? 93 : 81;
        // A staffed hut can leave the entire old settlement intact.
        if (TryExpansion(type, priority)) return none;
        int attempts = 0;
        foreach (var (gate, route) in Approaches)
        {
            uint site = map.MoveUpLeft(gate);
            if (!land.Contains(route.Root) || map.Paths(site) == 0 || map.HasBuilding(site) || map.HasFlag(site) ||
                Map.MapSpaceFromObject[(int)map.GetObject(site)] != Map.Space.Open ||
                (map.HasFlag(gate) ? route.Length != 0 : !game.CanBuildFlag(gate, player)) ||
                !RoomForLarge(site) || !game.CanDemolishRoad(site, player)) continue;
            if (++attempts > 12) break;
            if (!Bypass(site, gate, type)) continue;
            Suggest(type == Works.Sawmill ? "clearRoadSawmill" : "clearRoadFarm", site, priority);
            return none;
        }

        // Keep the one residence the campaign asks the player to hold.
        if (Goals.Any(g => g.Key == "Residence" && g.Current <= g.Target)) return none;
        foreach (var b in buildings)
        {
            if (b.IsMonument || !b.IsDone || !land.Contains(b.FlagIndex) ||
                b.BuildingType != Works.Residence || b.ResidentCarrier != 0 || b.HasTrainingCarrier ||
                b.SerfRequested || b.HasSerf ||
                game.GetFlag(b.FlagIndex) is not { ResourceCount: 0 } flag ||
                BitOperations.PopCount((uint)flag.Paths()) != 1 || game.HasBridgeBank(flag.Position) ||
                !RoomForLarge(b.Position) || !EnoughFields(b.Position, type) ||
                FlagDemolition.ForBuilding(b, player) is not { Action: FlagDemolition.Effect.Keep }) continue;
            if (!sites.Any(other => other.ByLand &&
                map.Distance(other.Position, b.Position) >= 3 && game.CanBuildBuilding(other.Position, Works.Residence, player)))
                continue;
            Suggest(type == Works.Sawmill ? "clearHouseSawmill" : "clearHouseFarm", b.Position, priority);
            return none;
        }
        return none;
    }

    // CanBuildLarge checks leveling, all six terrain triangles, nearby
    // obstacles and other large buildings without looking at the center.
    bool RoomForLarge(uint site)
    {
        for (uint i = 0; i <= 6; i++)
        {
            uint p = map.PositionAddSpirally(site, i);
            if (!map.HasOwner(p) || map.GetOwner(p) != player.Index) return false;
        }
        return game.CanBuildLarge(site);
    }

    bool EnoughFields(uint site, Works type, Road bypass = null)
    {
        if (type != Works.Farm) return true;
        uint gate = map.MoveDownRight(site);
        var walks = Walks(gate, 8, site);
        if (bypass != null)
        {
            // Exclude the future road from the farmer's usable fields.
            // Keep the walk distance to plots beyond the road intact.
            uint p = bypass.StartPosition;
            foreach (var dir in bypass.Directions.Reverse())
            {
                p = map.Move(p, dir);
                walks.Remove(p);
            }
            while (Approaches[gate].Length != 0)
            {
                walks.Remove(gate);
                gate = Approaches[gate].Previous;
            }
        }
        return Yield(site, type, walks) > 0;
    }

    bool Bypass(uint site, uint gate, Works type)
    {
        if (game.GetRoadFromPathAtPosition(site) is not { Valid: true, Length: >= 2 and <= 8 } road ||
            game.GetFlagAtPosition(road.StartPosition) is not { ResourceCount: 0 } start ||
            game.GetFlagAtPosition(road.EndPosition) is not { ResourceCount: 0 } end ||
            !land.Contains(start.Index) || !land.Contains(end.Index) || map.HasSerf(start.Position) ||
            game.HasBridgeBank(start.Position) || game.HasBridgeBank(end.Position) ||
            start.IsWaterPath(road.Directions.Last())) return false;
        uint p = road.StartPosition;
        foreach (var dir in road.Directions.Reverse())
        {
            p = map.Move(p, dir);
            if (map.HasSerf(p) || map.GetOwner(p) != player.Index) return false;
        }
        var first = road.Directions.Last();
        var last = road.Last.Reverse();
        if (start.SerfRequested(first) || end.SerfRequested(last)) return false;
        foreach (var worker in game.GetPlayerSerfs(player))
        {
            if (!worker.TryGetTransportAssignment(out var flag, out var dir, out bool pending)) continue;
            if ((flag == start && dir == first || flag == end && dir == last) &&
                (pending || worker.IsAdvancedCarrier || worker.IsWaitingForTraining ||
                    worker.SerfState is Serf.State.Transporting or Serf.State.Delivering)) return false;
        }
        // The new connection has to be buildable first, while the old
        // connection is intact. Leave the future flag and its approach free.
        var access = new Road();
        access.Start(gate);
        for (var tile = gate; Approaches[tile].Length > 1; tile = Approaches[tile].Previous)
        {
            for (var dir = Direction.Right; dir <= Direction.Up; dir++)
                if (map.Move(tile, dir) == Approaches[tile].Previous) access.Extend(map, dir);
        }
        var bypass = Pathfinder.FindShortestPath(map, start.Position, end.Position, access,
            maxLength: (int)road.Length + 3, blockedPosition: gate, landOnly: true);
        if (!bypass.Valid || bypass.HasPosition(map, site)) return false;
        uint destination = 0;
        bool water = false;
        if (game.CanBuildRoad(bypass, player, ref destination, ref water) != 1 || water ||
            destination != end.Position) return false;
        for (var tile = gate; Approaches[tile].Length != 0; tile = Approaches[tile].Previous)
            if (bypass.HasPosition(map, tile)) return false;
        return EnoughFields(site, type, bypass);
    }
}
