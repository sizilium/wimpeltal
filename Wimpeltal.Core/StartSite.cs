using System;
using System.Linq;

namespace Wimpeltal;

// Rule 73: no realm begins where the slopes leave room for two or three large
// houses only. The landscape stays as it is, just the place is chosen with care.
internal static class StartSite
{
    internal const int Plots = 12, Fewest = 8; // a crowded start is better than one with fewer

    // Fields for a large house within eight steps, counted up to a limit.
    internal static int Room(Game game, uint site, Player player, int most = Plots)
    {
        int room = 0;
        for (uint i = 1; i < 217 && room < most; i++)
            if (game.CanBuildCastle(game.Map.PositionAddSpirally(site, i), player)) room++;
        return room;
    }

    // The nearest castle site to the intended place that has room, wood and stone.
    internal static uint Near(Game game, uint center, Player player, uint[] taken)
    {
        var map = game.Map;
        var sites = map.Geometry.Where(p => game.CanBuildCastle(p, player)).OrderBy(p => map.Distance(center, p)).ToArray();
        uint best = Global.INVALID_MAPPOS;
        int most = int.MinValue;
        foreach (uint site in sites)
        {
            int far = map.Distance(center, site);
            if (-far <= most) break;
            int trees = 0, stones = 0, crowd = 0;
            foreach (uint other in taken) crowd += Math.Max(0, 30 - map.Distance(site, other));
            int score = -far - 3 * crowd;
            if (score <= most) continue;
            for (uint i = 7; i < 217; i++)
            {
                uint p = map.PositionAddSpirally(site, i);
                if (map.GetObject(p) is >= Map.Object.Tree0 and <= Map.Object.Pine7) trees++;
                else if (map.HasStonecuttingAccess(p)) stones++;
            }
            score -= 2 * Math.Max(0, 10 - trees) + 2 * Math.Max(0, 4 - stones);
            if (score <= most) continue;
            int room = Room(game, site, player);
            score -= 5 * (Plots - room) + 30 * Math.Max(0, Fewest - room);
            if (score > most) (most, best) = (score, site);
        }
        return best;
    }
}
