using System.Collections.Generic;
using System.Linq;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal;

// A forester can close a narrow approach before a siege. No standing
// orders or reserved trees: reconsider the terrain each time he goes out.
internal static class ForestDefence
{
    static bool Plans(Player p) => p.Game.RulesV63 && p.AISkill >= 36 && p.Game.GameTime >= 60 * 60 &&
        p.Game.TrebuchetUnlocked && !p.Game.IsTribockLesson && p.HasCastle && !p.EmergencyProgramActive &&
        p.Game.Tribocks.Count != 0;

    internal static int PlantingSpot(Player p, uint home)
    {
        if (!Plans(p)) return 0;
        uint tree = Pass(p, home);
        if (tree == Global.INVALID_MAPPOS || !Reachable(p.Game.Map, home, tree)) return 0;
        for (int i = 1; i <= 128; i++)
            if (p.Game.Map.PositionAddSpirally(home, (uint)i) == tree) return i;
        return 0;
    }

    static bool Reachable(Map map, uint home, uint tree) =>
        Serf.TryFindLandStep(map, map.MoveDownRight(home), at => at == tree, 10, out _, home);

    internal static uint Site(AI ai, Player p)
    {
        const uint none = Global.INVALID_MAPPOS;
        var game = p.Game;
        if (!Plans(p) || p.CastleUnderSiege || p.IncompleteBuildingCount >= 4 ||
            p.GetIncompleteBuildingCount(Works.Forester) != 0 ||
            p.GetCompletedBuildingCount(Works.Sawmill) == 0 || p.GetCompletedBuildingCount(Works.Lumberjack) == 0 ||
            p.GetTotalBuildingCount(Works.Forester) >= p.GetTotalBuildingCount(Works.Lumberjack) + 2 ||
            !ai.HasResourcesForBuilding(Works.Forester, 12, 6) ||
            !AIStates.AIStateCheckNeededBuilding.CanStaff(game, p, Works.Forester)) return none;

        uint tree = Pass(p, none);
        var map = game.Map;
        if (tree == none || game.GetPlayerBuildings(p, Works.Forester)
            .Any(b => !b.IsBurning && map.Distance(b.Position, tree) <= 6)) return none;

        // Leave the passage itself clear for planting, including the flag.
        var routes = ai.LinkRoutes(Works.Forester);
        int attempts = 0;
        for (uint i = 19; i <= 126 && attempts < 6; i++)
        {
            uint site = map.PositionAddSpirally(tree, i);
            if (!game.CanBuildBuilding(site, Works.Forester, p) || NeededByAlly(p, site)) continue;
            attempts++;
            if (Reachable(map, site, tree) && ai.CanLinkBuildingSite(site, Works.Forester, routes)) return site;
        }
        return none;
    }

    static bool NeededByAlly(Player p, uint tile) => p.Game.Tribocks.Any(t => !t.Burning &&
        p.Game.AreAllies(p.Index, t.Owner) && (p.Game.Map.Distance(t.Position, tile) <= 6 ||
            t.Destination == tile || t.Route.Skip(t.RouteStep).Any(at => p.Game.Map.Distance(at, tile) <= 1)));

    static uint Pass(Player p, uint home)
    {
        const uint none = Global.INVALID_MAPPOS;
        var game = p.Game;
        var map = game.Map;
        // Consider one actual siege at a time. A parked, abandoned engine
        // or a position from which the enemy can already shoot is too late.
        var threat = (from t in game.Tribocks
                      where t.EnemyTarget(p.Index) && t.Manned
                      from b in game.GetPlayerBuildings(p)
                      where b.IsDone && !b.IsBurning && b.BuildingType is Works.Castle or Works.Fortress or Works.Stock
                      let distance = map.Distance(t.Position, b.Position)
                      where distance <= 30 && !t.CanFireAt(b.Position) &&
                            (home == none || map.Distance(home, b.Position) <= 26)
                      orderby b.BuildingType != Works.Castle, distance, b.Index, t.Index
                      select (Wagon: t, Target: b.Position)).FirstOrDefault();
        var wagon = threat.Wagon;
        if (wagon == null || wagon.Approach(threat.Target, none, out int cost) is not { Count: >= 4 } route)
            return none;

        // Test the most confined stretch. A lone tree on open ground or a
        // bend that can be rounded in a few steps is not worth a detour.
        uint tree = none;
        int fewest = 5;
        foreach (uint tile in route)
        {
            if (map.Distance(wagon.Position, tile) <= Tribock.GuardRadius ||
                home != none && map.Distance(home, tile) > 6 ||
                map.HasOwner(tile) && map.GetOwner(tile) != p.Index ||
                !Serf.CanPlant(game, tile) || NeededByAlly(p, tile)) continue;
            int exits = 0;
            foreach (var d in DirectionCycleCW.CreateDefault())
                if (game.WagonStep(tile, map.Move(tile, d), d, wagon, ignoreWagons: true)) exits++;
            if (exits >= fewest) continue;
            tree = tile;
            fewest = exits;
        }
        if (tree == none || route.Any(tile => map.Distance(tile, tree) <= 1 && map.Paths(tile) != 0)) return none;
        wagon.Approach(threat.Target, tree, out int bypass);
        return bypass >= cost + 6 * Tribock.FlatTravelTicks ? tree : none;
    }
}

internal sealed partial class Tribock
{
    internal const int FlatTravelTicks = Pace * Serf.FlatStepTicks;

    // Other wagons may temporarily obstruct a bypass. Only permanent
    // obstacles count when measuring how much time the tree would buy.
    internal List<uint> Approach(uint target, uint tree, out int cost) =>
        SearchRoute(target, 12, at => CanFireFrom(at, target) ? 0 : -1, 512, Position,
            tree, tree != None, out cost);
}
