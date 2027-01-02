using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Suggest sites on two facing fronts. No resources, terrain or ownership
// change during planning, and each human still chooses their own castle.
internal static class CoopStart
{
    internal static uint[] Choose(Game game, int humans)
    {
        var map = game.Map;
        var sites = new uint[2 * humans];
        var candidates = new List<(uint Site, int Quality, int Region)>();
        var regions = LandRegions(game);
        var player = game.GetPlayer(0);
        // The same plot occurs in dozens of neighbouring searches. Check
        // building clearance and quarry access just once per tile.
        var buildable = new bool[map.TileCount];
        var stone = new bool[map.TileCount];
        foreach (uint pos in map.Geometry)
        {
            buildable[pos] = game.CanBuildCastle(pos, player);
            stone[pos] = map.HasStonecuttingAccess(pos);
        }
        int room = game.RulesV73 && game.HomeSites.Length == 0 ? StartSite.Plots : 4;
        foreach (uint site in map.Geometry)
        {
            if (!buildable[site]) continue;
            int trees = 0, stones = 0, plots = 0;
            for (uint i = 7; i < 217; i++) // complete rings 2 to 8
            {
                uint pos = map.PositionAddSpirally(site, i);
                if (map.GetObject(pos) is >= Map.Object.Tree0 and <= Map.Object.Pine7) trees++;
                else if (stone[pos]) stones++;
                else if (plots < room && (room > 4 || i is >= 19 and < 127) && buildable[pos]) plots++;
                if (plots == room && trees >= 10 && stones >= 4) break;
            }
            int quality = Math.Min(10, trees) + Math.Min(4, stones) * 3 + plots * 2;
            if (trees < 3 || stones == 0 || plots == 0) quality -= 30;
            if (room > 4) quality -= 3 * (room - plots) + 2 * room;
            candidates.Add((site, quality, regions[map.MoveDownRight(site)]));
        }

        // Prefer the largest connected set of build sites so merchants can
        // walk between allies. If the landscape is split, keep a legal fallback.
        int main = candidates.GroupBy(c => c.Region).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? 0;
        for (int seat = 0; seat < sites.Length; seat++)
        {
            // Leave room for four economies per front, but keep allies in
            // trading range. Preserve the historical sites on smaller maps.
            int row = (humans == 4 ? 36 : 28) * (seat % humans);
            // The narrower square map of the smallest team size would leave
            // less than 64 steps between the fronts. Shift one of them down.
            if (seat >= humans && map.Geometry.Square && map.Columns < 128) row += 96;
            uint center = map.PositionAdd(0, (seat < humans ? 0 : 64) + row / 2, row);
            if (map.Island)
            {
                // One team on the western shore, the other one on the eastern.
                int lane = (humans == 4 ? 36 : 28) * (2 * (seat % humans) - humans + 1) / 2;
                center = map.PositionAdd(map.PicturePosition(seat < humans ? 25 : 75, 50), lane / 2, lane);
            }
            // Allies are neighbours. With four realms the map names opposite seats first.
            if (seat < game.HomeSites.Length) center = game.HomeSites[sites.Length == 4 && seat is 1 or 2 ? 3 - seat : seat];
            int best = int.MinValue;
            sites[seat] = Global.INVALID_MAPPOS;
            foreach (var candidate in candidates)
            {
                int score = candidate.Quality - map.Distance(center, candidate.Site);
                if (candidate.Region != main && game.HomeSites.Length == 0) score -= 150;
                for (int other = 0; other < seat; other++)
                {
                    if (sites[other] == Global.INVALID_MAPPOS) continue;
                    int distance = map.Distance(candidate.Site, sites[other]);
                    if (distance < 12) { score = int.MinValue; break; }
                    int spacing = game.AreAllies((uint)seat, (uint)other) ? 20 : 42;
                    score -= Math.Max(0, spacing - distance) * 12;
                }
                if (score <= best) continue;
                best = score;
                sites[seat] = candidate.Site;
            }
        }
        return sites;
    }

    static int[] LandRegions(Game game)
    {
        var map = game.Map;
        var regions = new int[map.TileCount];
        var queue = new Queue<uint>();
        int region = 0;
        foreach (uint start in map.Geometry)
        {
            if (regions[start] != 0 || map.IsInWater(start) ||
                Map.MapSpaceFromObject[(int)map.GetObject(start)] != Map.Space.Open) continue;
            regions[start] = ++region;
            queue.Enqueue(start);
            while (queue.TryDequeue(out uint pos))
            {
                for (Direction d = Direction.Right; d <= Direction.Up; d++)
                {
                    uint next = map.Move(pos, d);
                    if (regions[next] != 0 || !game.TradeStep(pos, d, next)) continue;
                    regions[next] = region;
                    queue.Enqueue(next);
                }
            }
        }
        return regions;
    }
}
