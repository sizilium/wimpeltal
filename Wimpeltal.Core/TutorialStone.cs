using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

public partial class Game
{
    // The tutorial asks for a stonecutter. 0: a site in reach of cuttable rock exists,
    // or nothing can be done. 1: a guard hut on Site leads towards the nearest rock.
    // 2: a military building without a knight will extend the land soon. Read only.
    internal (int State, uint Site) TutorialStone(Player player)
    {
        const int cuttersReach = 6;
        var nothing = (0, Global.INVALID_MAPPOS);
        if (player is not { HasCastle: true } || StandingCastle(player) == null) return nothing;
        var buildings = GetPlayerBuildings(player).Where(b => !b.IsBurning).ToArray();
        if (buildings.Any(b => b.BuildingType == Building.Type.Stonecutter)) return nothing;

        var rocks = new List<uint>();
        var land = new List<uint>();
        for (uint p = 0; p < Map.TileCount; ++p)
        {
            if (Map.HasStonecuttingAccess(p)) rocks.Add(p);
            if (Map.HasOwner(p) && Map.GetOwner(p) == player.Index && CanBuildAtSite(p, player) && CanBuildSmall(p)) land.Add(p);
        }
        uint site = Global.INVALID_MAPPOS;
        int nearest = int.MaxValue;
        foreach (uint p in land)
        {
            int distance = int.MaxValue;
            foreach (uint rock in rocks)
            {
                int d = Map.Distance(p, rock);
                if (d <= cuttersReach) return nothing;
                if (d < distance) distance = d;
            }
            if (distance >= nearest || !CanBuildMilitary(p, player) || !CanBuildBuilding(p, Building.Type.Hut, player)) continue;
            nearest = distance;
            site = p;
        }
        if (rocks.Count != 0 && buildings.Any(b => b.IsMilitary(false) && (!b.IsDone || !b.HasKnight())))
            return (2, Global.INVALID_MAPPOS);
        return site == Global.INVALID_MAPPOS ? nothing : (1, site);
    }
}
