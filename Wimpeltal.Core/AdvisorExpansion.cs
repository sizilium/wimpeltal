using System.Collections.Generic;
using System.Linq;
using Works = Wimpeltal.Building.Type;
using Obj = Wimpeltal.Map.Object;

namespace Wimpeltal;

internal sealed partial class SettlementAdvisor
{
    // A staffed hut influences all neutral tiles up to eight steps away.
    // Consider neutral ground only. We cannot promise a change of ownership
    // in contested territory. Leave room for the second site's entire ring.
    readonly HashSet<Works> checkedExpansion = [];
    bool TryExpansion(Works missing, int priority, HashSet<uint> rocks = null)
    {
        if (hints.Any(h => h.Key == "expand" && (missing == Works.Hut || h.Priority >= priority))) return true;
        if (!CanManPost || busySites >= 5 || !checkedExpansion.Add(missing) || !Affordable(Works.Hut)) return false;
        var hut = Building.RecipeFor(game, Works.Hut);
        if (missing != Works.Hut && !Affordable(missing, (int)hut.Planks, (int)hut.Stones)) return false;

        var road = new HashSet<uint>();
        var potential = new Dictionary<uint, int>();
        int best = int.MinValue;
        uint chosen = Global.INVALID_MAPPOS, source = Global.INVALID_MAPPOS;
        bool mountain = missing is >= Works.StoneMine and <= Works.GoldMine;
        int maxYield = missing is Works.Hut or Works.Sawmill ? 0 : 90;
        sites ??= FindSites();
        foreach (var site in sites)
        {
            uint home = site.Position, gate = map.MoveDownRight(home);
            if (!site.ByLand || !Surroundings(home).Neutral || !game.BuildingFitsSite(home, Works.Hut, player)) continue;
            // Require a simple dry connection from the new watch to the
            // eventual workshop. Keep it clear of the watch and its access.
            for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
            {
                uint tile = gate;
                road.Clear();
                for (int step = 1; step <= 7; ++step)
                {
                    if (!mountain && maxYield - 3 * (site.Length + step) <= best) break;
                    if (map.RoadSegmentInWater(tile, dir) || map.HasPath(tile, dir)) break;
                    tile = map.Move(tile, dir);
                    if (map.Distance(home, tile) > 8 || map.HasOwner(tile) && map.GetOwner(tile) != player.Index ||
                        map.IsInWater(tile) || map.Paths(tile) != 0 || tile == home || OnApproach(gate, tile) ||
                        Map.MapSpaceFromObject[(int)map.GetObject(tile)] >= Map.Space.Semipassable ||
                        map.HasFlag(tile)) break;
                    road.Add(tile);
                    if (step < 3 || map.HasOwner(tile) || Map.MapSpaceFromObject[(int)map.GetObject(tile)] != Map.Space.Open)
                        continue;
                    uint p = map.MoveUpLeft(tile);
                    if (road.Contains(p) || map.HasOwner(p) ||
                        map.Paths(p) != 0 || Map.MapSpaceFromObject[(int)map.GetObject(p)] != Map.Space.Open ||
                        !FutureSite(home, p, tile)) continue;
                    // A dense wood or a large outcrop warrants a longer road.
                    // For a similar yield prefer the shorter supply line.
                    int score = -3 * (site.Length + step);
                    uint resource = Global.INVALID_MAPPOS;
                    if (missing == Works.Sawmill || missing == Works.Farm)
                    {
                        if (!game.CanBuildLarge(p)) continue;
                    }
                    else if (mountain)
                    {
                        if (!game.CanBuildMine(p) || !Serf.IsSurveyMountain(map, p)) continue;
                        int marked = MarkedDeposit(p, missing);
                        if (marked == 0 && !game.CanSurvey(p)) continue;
                        // Unexplored slopes are ranked by visible terrain only.
                        // A recent sign outranks a possible survey site.
                        if (marked > 0) score += 100 + marked;
                        else
                        {
                            bool surveyed = false;
                            for (uint i = 1; i <= 60; i++)
                            {
                                uint near = map.PositionAddSpirally(p, i);
                                if (map.GetObject(near) is >= Obj.SignLargeGold and <= Obj.SignEmpty)
                                {
                                    surveyed = true;
                                    break;
                                }
                                if (Serf.IsSurveyMountain(map, near) && game.CanSurvey(near) &&
                                    map.Distance(home, near) <= 8) score++;
                            }
                            if (surveyed) continue;
                        }
                        resource = p;
                    }
                    else if (!game.CanBuildSmall(p)) continue;
                    if (missing is Works.Lumberjack or Works.Stonecutter or Works.Fisher or Works.Farm)
                    {
                        // The same workplace can be reached from several
                        // watches. Its upper bound is independent of the road.
                        if (!potential.TryGetValue(p, out int limit))
                            potential[p] = limit = missing == Works.Farm ? 90 : Yield(p, missing);
                        if (limit == 0 || score + limit <= best) continue;
                        var walks = Walks(tile, 8, p, home);
                        int resources = Yield(p, missing, out resource, walks, home, road, rocks);
                        if (resources == 0) continue;
                        score += resources;
                    }
                    if (score <= best) continue;
                    best = score;
                    source = resource;
                    chosen = home;
                }
            }
        }
        if (chosen == Global.INVALID_MAPPOS) return false;
        // A mountain means "survey here", never a prediction of its ore.
        Suggest("expand", chosen, priority, resource: source,
            resourceType: source == Global.INVALID_MAPPOS ? Works.None : mountain ? Works.StoneMine : missing,
            buildType: Works.Hut);
        return true;
    }

    bool FutureSite(uint home, uint site, uint gate)
    {
        for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
        {
            var adjacent = map.Move(site, dir);
            if (map.Distance(home, adjacent) > 8 ||
                map.HasOwner(adjacent) && map.GetOwner(adjacent) != player.Index ||
                map.HasFlag(map.Move(gate, dir))) return false;
        }
        return true;
    }
}
