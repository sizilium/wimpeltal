using System;
using System.Collections.Generic;
using System.Linq;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;
using Obj = Wimpeltal.Map.Object;

namespace Wimpeltal;

internal sealed partial class SettlementAdvisor
{
    readonly record struct Approach(uint Root, uint Previous, int Length);
    Dictionary<uint, Approach> approaches;
    Dictionary<uint, Approach> Approaches => approaches ??= FindApproaches();

    // Work outwards from supplied flags. A placement must also leave room for
    // the approach after the building replaces its own tile. Do not assume a
    // road can go through a building, over a path or across a water edge.
    Dictionary<uint, Approach> FindApproaches(int limit = 9)
    {
        var routes = new Dictionary<uint, Approach>();
        var queue = new Queue<uint>();
        foreach (var f in flags)
        {
            routes.Add(f.Position, new(f.Index, f.Position, 0));
            queue.Enqueue(f.Position);
        }
        while (queue.TryDequeue(out var here))
        {
            var path = routes[here];
            if (path.Length >= limit) continue;
            for (var dir = Direction.Right; dir <= Direction.Up; dir++)
            {
                uint next = map.Move(here, dir);
                if (routes.ContainsKey(next) || map.HasPath(here, dir) || !map.IsRoadSegmentValid(here, dir) ||
                    map.RoadSegmentInWater(here, dir)) continue;
                routes.Add(next, new(path.Root, here, path.Length + 1));
                if (!map.HasFlag(next)) queue.Enqueue(next);
            }
        }
        return routes;
    }

    readonly record struct Site(uint Position, int Length, bool ByLand);
    readonly List<Site> mountains = [];
    List<Site> sites;
    List<Site> FindSites()
    {
        var result = new List<Site>();
        foreach (var (flag, path) in Approaches)
        {
            var p = map.MoveUpLeft(flag);
            if (map.HasFlag(flag) && path.Length != 0 || !game.CanBuildAtSite(p, player)) continue;
            uint walk = flag;
            while (walk != p && Approaches[walk].Length != 0) walk = Approaches[walk].Previous;
            if (walk == p) continue;
            Add(new Site(p, path.Length, land.Contains(path.Root)));
        }
        // A flag placed on a working land road joins its two ends at once.
        // Include these sites for every trade, before proposing any removal.
        foreach (var f in flags)
        {
            for (var dir = Direction.Right; dir <= Direction.Up; dir++)
            {
                if (!f.HasPath(dir) || f.IsWaterPath(dir) || f.GetOtherEndFlag(dir) is not { } end ||
                    end.Index <= f.Index || !supplied.Contains(end.Index) ||
                    f.GetRoad(dir) is not { Valid: true } road) continue;
                var tile = road.StartPosition;
                foreach (var step in road.Directions.Reverse())
                {
                    tile = map.Move(tile, step);
                    if (tile == road.EndPosition) break;
                    uint p = map.MoveUpLeft(tile);
                    if (game.CanBuildAtSite(p, player)) Add(new Site(p, 0, land.Contains(f.Index)));
                }
            }
        }
        return result;

        void Add(Site site)
        {
            uint p = site.Position;
            if (Serf.IsSurveyMountain(map, p))
            {
                if (game.CanBuildMine(p)) mountains.Add(site);
            }
            else result.Add(site);
        }
    }

    bool Affordable(Works type, int extraBoards = 0, int extraStone = 0)
    {
        if (!game.BuildingAvailableTo(type, player)) return false;
        var cost = game.CanFoundMonument(player.Index, type) ? game.Project.Find(type).Recipe : Building.RecipeFor(game, type);
        if (player.EmergencyProgramActive && type is not (Works.Lumberjack or Works.Sawmill or Works.Stonecutter))
            return false;
        int available = Stock(Good.Plank) - promisedBoards - extraBoards;
        if (available < cost.Planks || Stock(Good.Stone) - promisedStone - extraStone < cost.Stones) return false;
        if (available - cost.Planks < Math.Min(Player.SawmillPlankReserve, castle.Inventory.GetCountOf(Good.Plank)) &&
            Array.IndexOf(player.ReservePlankTargets(), type) < 0) return false;
        return true;
    }

    // Nearby sites share most of their search area. Reject empty regions
    // once per snapshot. The margin covers every work offset plus one
    // neighbour, including on the other side of a wrapped map edge.
    readonly Dictionary<uint, (bool Wood, bool Stone, bool Neutral)> surroundings = [];
    (bool Wood, bool Stone, bool Neutral) Surroundings(uint position)
    {
        uint corner = map.Position(map.PositionColumn(position) & ~7u, map.PositionRow(position) & ~7u);
        if (surroundings.TryGetValue(corner, out var area)) return area;
        for (int y = -8; y < 16; ++y)
            for (int x = -8; x < 16; ++x)
            {
                uint p = map.PositionAdd(corner, x, y);
                var obj = map.GetObject(p);
                area.Wood |= obj is >= Obj.Tree0 and <= Obj.Pine7;
                area.Stone |= Map.IsRock(obj);
                area.Neutral |= !map.HasOwner(p);
                if (area.Wood && area.Stone && area.Neutral) return surroundings[corner] = area;
            }
        return surroundings[corner] = area;
    }

    bool Build(string key, Works type, int priority, uint anchor, bool byLand = false, bool directOnly = false)
    {
        if (!Affordable(type)) return false;
        int best = int.MinValue;
        uint chosen = Global.INVALID_MAPPOS;
        HashSet<uint> rocksAcrossBorder = null;
        bool outdoor = type is Works.Lumberjack or Works.Stonecutter or Works.Fisher or Works.Forester or Works.Farm;
        bool mine = type is >= Works.StoneMine and <= Works.GoldMine;
        // A forester is useful here only if the logger can also reach the
        // saplings. Nearby ground on the other side of a lake does not count.
        var shared = type == Works.Forester ? Walks(map.MoveDownRight(anchor), 8, anchor).Keys
            .Where(tile => map.Distance(anchor, tile) <= 5).ToHashSet() : null;
        sites ??= FindSites();
        foreach (var site in mine ? mountains : sites)
        {
            if (byLand && !site.ByLand) continue;
            uint p = site.Position;
            if (type == Works.Lumberjack && !Surroundings(p).Wood ||
                type == Works.Stonecutter && !Surroundings(p).Stone) continue;
            int distance = map.Distance(anchor, p);
            if (type is Works.Residence or Works.Forester && distance > 5) continue;
            int score = -3 * distance - 4 * site.Length;
            // Keep the castle's inner plots and approaches available for
            // workshops. Still permit a cramped start with only one legal site.
            if (type is Works.Lumberjack or Works.Sawmill or Works.Forester)
            {
                int radius = map.Distance(castle.Position, p);
                if (radius < 6)
                {
                    score -= (6 - radius) * 16;
                    if (score + (outdoor ? 90 : 0) <= best) continue;
                    if (game.CanBuildLarge(p)) score -= 15;
                }
            }
            if (mine)
            {
                int found = MarkedDeposit(p, type);
                if (found == 0) continue;
                score += found;
            }
            if (score + (outdoor ? 90 : 0) <= best || !game.BuildingFitsSite(p, type, player)) continue;
            if (type == Works.Tower && !SafeBorder(p)) continue;
            if (outdoor)
            {
                int resources = Yield(p, type);
                if (resources == 0 || score + resources <= best) continue;
                // Narrow the expensive walk checks to sites that can improve
                // on the current choice. The gate will remain passable.
                resources = Yield(p, type, Walks(map.MoveDownRight(p), 8, p), shared: shared);
                if (resources == 0) continue;
                score += resources;
            }
            if (score <= best) continue;
            best = score;
            chosen = p;
            // The worker can walk past the border. Count each reachable rock
            // only once, even if several cutting faces lead to it.
            if (type == Works.Stonecutter)
                rocksAcrossBorder = 2 * stoneAccess.Keys.Count(stone => !map.HasOwner(stone)) > stoneAccess.Count
                    ? stoneAccess.Keys.Where(stone => !map.HasOwner(stone)).ToHashSet() : null;
        }
        // A lone rock within walking distance of a quarry already protected
        // by a staffed post is not a reason to build another watch.
        if (rocksAcrossBorder != null && (rocksAcrossBorder.Count > 1 ||
            !posts.Any(post => post.HasKnight() && map.Distance(post.Position, chosen) <= 8)) &&
            TryExpansion(type, priority, rocksAcrossBorder) &&
            hints.Any(h => h.Key == "expand" && h.ResourceType == Works.Stonecutter)) return true;
        if (chosen == Global.INVALID_MAPPOS && directOnly) return false;
        if (chosen == Global.INVALID_MAPPOS && type is Works.Sawmill or Works.Farm)
            chosen = LookForSpace(type);
        if (chosen == Global.INVALID_MAPPOS &&
            (type is Works.Stonecutter or Works.Farm or Works.Fisher ||
             type == Works.Lumberjack && !timber || type == Works.Sawmill && !Any(type)))
            TryExpansion(type, priority - 5);
        Suggest(key, chosen, priority, buildType: type);
        return chosen != Global.INVALID_MAPPOS;
    }

    // Serfs walk across grass and around obstacles, independently of roads.
    readonly Dictionary<uint, int> walked = [];
    readonly Queue<uint> steps = [];
    Dictionary<uint, int> Walks(uint start, int radius, uint blocked, uint second = Global.INVALID_MAPPOS)
    {
        walked.Clear();
        if (!Serf.CanPatrolStand(map, start)) return walked;
        walked.Add(start, 0);
        steps.Enqueue(start);
        while (steps.TryDequeue(out uint tile))
        {
            int cost = walked[tile] + 1;
            for (var d = Direction.Right; d <= Direction.Up; d++)
            {
                uint p = map.Move(tile, d);
                if (p == blocked || p == second || walked.ContainsKey(p) || !Serf.CanPatrolStand(map, p) ||
                    map.RoadSegmentInWater(tile, d)) continue;
                walked.Add(p, cost);
                if (cost < radius) steps.Enqueue(p);
            }
        }
        return walked;
    }

    readonly Dictionary<uint, int> stoneAccess = [];
    bool AccessibleYield(uint site, Works type) => Yield(site, type, Walks(map.MoveDownRight(site), 8, site)) > 0;

    bool FarmHasPlots(uint home)
    {
        var walks = Walks(map.MoveDownRight(home), 8, home);
        for (uint i = 7; i <= 38; ++i)
        {
            uint p = map.PositionAddSpirally(home, i);
            if (walks.ContainsKey(p) && (Serf.SuitableField(p, map) ||
                map.GetObject(p) is >= Obj.Seeds0 and <= Obj.Seeds5 or >= Obj.Field0 and <= Obj.Field5)) return true;
        }
        return false;
    }

    int Yield(uint site, Works type, Dictionary<uint, int> walks = null, uint anchor = Global.INVALID_MAPPOS,
        HashSet<uint> projectedRoad = null, HashSet<uint> shared = null) =>
        Yield(site, type, out _, walks, anchor, projectedRoad, shared);

    int Yield(uint site, Works type, out uint resource, Dictionary<uint, int> walks,
        uint anchor, HashSet<uint> projectedRoad, HashSet<uint> shared = null)
    {
        resource = Global.INVALID_MAPPOS;
        // Cheap upper bound before searching for a reachable cutting face.
        // The 128 work offsets extend to radius seven, plus one for the rock.
        // Count each possible outcrop once, at maximum weight, without
        // inspecting six neighbours and path terrain for each work offset.
        if (type == Works.Stonecutter && walks == null)
        {
            int potential = 0;
            for (uint i = 0; i <= 3 * 8 * 9; ++i)
            {
                var obj = map.GetObject(map.PositionAddSpirally(site, i));
                potential += 9 * Map.StonesLeft(obj);
                if (potential >= 90) return 90;
            }
            return potential;
        }
        int best = 0;
        uint first = type == Works.Farm ? 7u : 1u;
        uint last = type switch { Works.Farm => 38u, Works.Fisher => 64u, _ => 128u };
        int score = 0, count = 0;
        var gate = map.MoveDownRight(site);
        stoneAccess.Clear();
        for (uint i = first; i <= last; i++)
        {
            uint work = map.PositionAddSpirally(site, i);
            if (type != Works.Stonecutter && shared != null && !shared.Contains(work)) continue;
            int distance = 0;
            if (walks != null && !walks.TryGetValue(work, out distance)) continue;
            int weight = 9 - distance;
            switch (type)
            {
                case Works.Lumberjack:
                    if (map.GetObject(work) is >= Obj.Tree0 and <= Obj.Pine7)
                    {
                        score += weight;
                        if (weight > best) (resource, best) = (work, weight);
                    }
                    break;
                case Works.Stonecutter:
                    // If a quarry is possible already, only replace it with a
                    // post that brings this very outcrop into our territory.
                    // Otherwise the new quarry can work beyond its own border.
                    if (projectedRoad != null && map.HasOwner(work) && map.GetOwner(work) != player.Index) continue;
                    for (var d = Direction.Right; d <= Direction.Up; d++)
                    {
                        var stone = map.Move(work, d);
                        if (Map.IsRock(map.GetObject(stone)) &&
                            (projectedRoad == null || !map.HasOwner(stone)) &&
                            (shared == null || shared.Contains(stone) && map.Distance(anchor, stone) <= 8) &&
                            map.CanCutStoneFrom(stone, work, site, game.HarvestRulesV18) &&
                            !map.RoadSegmentInWater(work, d) && stoneAccess.GetValueOrDefault(stone) < weight)
                            stoneAccess[stone] = weight;
                    }
                    break;
                case Works.Fisher:
                    if (work != gate && FishingWater(work) is var water && water != Global.INVALID_MAPPOS &&
                        !OnApproach(gate, work) && projectedRoad?.Contains(work) != true)
                    {
                        score += weight;
                        if (weight > best) (resource, best) = (water, weight);
                    }
                    break;
                default:
                    if (work != gate && (map.GetOwner(work) == player.Index ||
                        projectedRoad != null && !map.HasOwner(work) && map.Distance(anchor, work) <= 8) &&
                        projectedRoad?.Contains(work) != true && !OnApproach(gate, work) &&
                        (type == Works.Farm ? Serf.SuitableField(work, map) :
                            map.GetObject(work) == Obj.None && map.Paths(work) == 0 &&
                            map.TypeUp(work) == Map.Terrain.Grass1 && map.TypeDown(work) == Map.Terrain.Grass1 &&
                            map.TypeUp(map.MoveUpLeft(work)) == Map.Terrain.Grass1 &&
                            map.TypeDown(map.MoveUpLeft(work)) == Map.Terrain.Grass1))
                    {
                        score += weight;
                        count++;
                        if (weight > best) (resource, best) = (work, weight);
                    }
                    break;
            }
            if (score >= 90) return 90;
        }
        foreach (var (stone, weight) in stoneAccess)
        {
            int amount = weight * Map.StonesLeft(map.GetObject(stone));
            score += amount;
            if (amount > best) (resource, best) = (stone, amount);
        }
        if (type is Works.Farm or Works.Forester && count < 5) return 0;
        return Math.Min(90, score);
    }

    bool OnApproach(uint gate, uint tile)
    {
        while (Approaches.TryGetValue(gate, out var route) && route.Length != 0)
        {
            if (gate == tile) return true;
            gate = route.Previous;
        }
        return false;
    }

    // A catch removes the last fish surprisingly often. Never tell a player
    // to move away from a shore that can recover, including in historic maps.
    // For a new location insist on fish the worker could catch right now.
    bool HasFishingGround(uint site, bool allowRecovery = true)
    {
        Dictionary<uint, int> reachable = null;
        for (uint i = 1; i <= 64; ++i)
        {
            uint work = map.PositionAddSpirally(site, i);
            if (FishingWater(work, allowRecovery) == Global.INVALID_MAPPOS) continue;
            reachable ??= Walks(map.MoveDownRight(site), 12, site);
            if (reachable.ContainsKey(work)) return true;
        }
        return false;
    }

    uint FishingWater(uint p, bool allowRecovery = false)
    {
        if (map.GetObject(p) != Obj.None || map.Paths(p) != 0) return Global.INVALID_MAPPOS;
        bool Fish(uint q) => map.IsInWater(q) && (map.GetResourceFish(q) != 0 ||
            allowRecovery && map.FishCapacity(q) > 0);
        uint Cast(uint first, uint fallback) => Fish(first) ? first :
            (map.HasFishHabitat || !map.IsInWater(first)) && Fish(fallback) ? fallback : Global.INVALID_MAPPOS;
        if (map.TypeDown(p) <= Map.Terrain.Water3 && map.TypeUp(map.MoveUpLeft(p)) >= Map.Terrain.Grass0)
            return Cast(map.MoveRight(p), map.MoveDownRight(p));
        return map.TypeDown(map.MoveLeft(p)) <= Map.Terrain.Water3 && map.TypeUp(map.MoveUp(p)) >= Map.Terrain.Grass0
            ? Cast(map.MoveLeft(p), map.MoveDown(p)) : Global.INVALID_MAPPOS;
    }

    // A neighbouring mine can have exhausted the vein since the survey.
    // Consult the ground only to reject a stale sign or an exhausted mine.
    bool Remaining(uint tile, Works type) => map.GetResourceType(tile) ==
        (Map.Minerals)(4 - (type - Works.StoneMine)) && map.GetResourceAmount(tile) > 0;

    bool HasDeposit(uint p, Works type)
    {
        for (uint i = 0; i < 32; ++i)
            if (Remaining(map.PositionAddSpirally(p, i), type)) return true;
        return false;
    }

    // Only the signs placed by a geologist are evidence. The miner samples
    // exactly offsets 0 through 31, including the tile below the mine itself.
    int MarkedDeposit(uint p, Works type)
    {
        var large = type switch
        {
            Works.StoneMine => Obj.SignLargeStone, Works.CoalMine => Obj.SignLargeCoal,
            Works.IronMine => Obj.SignLargeIron, _ => Obj.SignLargeGold
        };
        int score = 0;
        for (uint i = 0; i < 32; ++i)
        {
            uint tile = map.PositionAddSpirally(p, i);
            var sign = map.GetObject(tile);
            if ((sign == large || sign == large + 1) && Remaining(tile, type))
                score += (sign == large ? 28 : 12) + (i == 0 ? 10 : 0);
        }
        return score;
    }

    void CheckSurvey(Works missing, bool urgent, bool allowExpansion = true)
    {
        if (surveying) return;
        uint best = Global.INVALID_MAPPOS;
        int score = 0;
        foreach (var site in mountains)
        {
            var p = site.Position;
            if (!game.CanSurvey(p)) continue;
            int value = 12 - site.Length;
            for (uint i = 1; i <= 60; ++i)
            {
                var nearby = map.PositionAddSpirally(p, i);
                if (map.GetObject(nearby) is >= Obj.SignLargeGold and <= Obj.SignEmpty)
                {
                    value = 0;
                    break;
                }
                if (Serf.IsSurveyMountain(map, nearby) && game.CanSurvey(nearby)) value++;
            }
            if (value <= score) continue;
            score = value;
            best = p;
        }
        if (best != Global.INVALID_MAPPOS &&
            game.OrderSurvey(player, best, false, out _, previewReservations: []) == Game.SurveyResult.Sent)
            Suggest("geologist", best, urgent ? 74 : 52);
        else if (allowExpansion && best == Global.INVALID_MAPPOS) TryExpansion(missing, 60);
    }

    bool SafeBorder(uint p)
    {
        bool border = false;
        for (uint i = 1; i <= 126; i++)
        {
            uint other = map.PositionAddSpirally(p, i);
            if (!map.HasOwner(other) || game.AreAllies(player.Index, map.GetOwner(other))) continue;
            if (map.Distance(p, other) <= 4) return false;
            border = true;
        }
        return border;
    }
}

internal partial class Serf
{
    internal static bool SuitableField(uint plot, Map map) => CanSow(map, plot);
}
