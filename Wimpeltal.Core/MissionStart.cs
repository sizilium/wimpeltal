using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

public partial class Game
{
    // Wait for the last castle. Each grant is all-or-none and never claims land.
    void PlaceMissionWorkshops()
    {
        if (!HasMissionGoals || originalGoals || MissionLevel is not (2 or 3)
            || Players.Any(p => !p.HasCastle)) return;

        GrantWorkshop(MissionLevel == 3 ? Building.Type.Forester : Building.Type.Mill);
    }

    void GrantWorkshop(Building.Type type)
    {
        var plans = new List<(Player owner, uint site, Road road)>();
        foreach (var owner in Players)
        {
            uint start = Map.MoveDownRight(owner.CastlePosition);
            Road best = null;
            uint bestSite = 0;
            int bestCost = int.MaxValue;
            // Prefer small sites, leaving space for the rest of the production chain.
            foreach (var site in Enumerable.Range(7,54)
                .Select(i => Map.PositionAddSpirally(owner.CastlePosition,(uint)i))
                .Where(pos => CanBuildBuilding(pos,type,owner)))
            {
                uint flag = Map.MoveDownRight(site);
                if (Map.HasFlag(flag) || Map.Paths(flag) != 0) continue;
                var road = Pathfinder.FindShortestPath(Map,start,flag,maxLength:5,endThere:true,
                    blockedPosition:site,landOnly:true);
                uint destination = 0;
                bool water = false;
                if (!road.Valid || CanBuildRoad(road,owner,ref destination,ref water,true)!=1 ||
                    destination!=flag || water) continue;
                // Each lost large site outweighs the whole five-step walk.
                int cost = (int)road.Length + (CanBuildLarge(site) ? 6 : 0);
                uint pos = start;
                foreach (var direction in road.Directions.Reverse())
                {
                    pos = Map.Move(pos, direction);
                    if (CanBuildBuilding(pos, Building.Type.Sawmill, owner)) cost += 6;
                }
                if (cost >= bestCost) continue;
                bestCost = cost;
                best = road;
                bestSite = site;
            }
            if (best == null) return;
            plans.Add((owner, bestSite, best));
        }
        foreach (var (owner,site,road) in plans)
        {
            var building = PlaceBuilding(site,type,owner);
            // Plans are on disjoint owned land and committed in one simulation step.
            if (building == null || !BuildRoad(road, owner))
                throw new WimpeltalException(this, ErrorSystemType.Game, "Invalid prevalidated mission workshop.");
            while (!building.BuildProgress()) { }
        }
    }
}
