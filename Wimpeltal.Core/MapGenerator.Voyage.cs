using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// The map of the mission «The first voyage»: a world of islands like any other, in which the
// own island has given away its stones to the nearest free one.
internal partial class ClassicMapGenerator
{
    const int VoyageRocks = 46;

    internal void MoveStonesAbroad()
    {
        var water = map.FindSea(Wet);
        uint castle = HomeSites[0];
        var home = Isle(castle);
        // Three rocks stay far from the castle: who has built with the last stone can still go on.
        var rest = home.Where(p => Map.IsRock(tiles[p].Object) && map.Distance(p, castle) > 19).OrderBy(p => map.Distance(p, castle)).ThenBy(p => p).ToList();
        rest = rest.OrderBy(p => map.Distance(p, rest[0])).ThenBy(p => p).Take(3).ToList();
        foreach (uint p in home)
        {
            if (rest.Contains(p)) tiles[p].Object = Map.Object.Stone0;
            else if (Map.IsRock(tiles[p].Object)) tiles[p].Object = Map.Object.None;
            if (tiles[p].Mineral == Map.Minerals.Stone) (tiles[p].Mineral, tiles[p].ResourceAmount) = (Map.Minerals.None, 0);
        }

        // The nearest island without a castle.
        var neighbour = Isle(HomeSites[1]);
        HashSet<uint> rocky = null;
        foreach (uint p in map.Geometry.Where(p => !water[p]).OrderBy(p => map.Distance(p, castle)).ThenBy(p => p))
        {
            if (home.Contains(p) || neighbour.Contains(p) || rocky?.Contains(p) == true) continue;
            rocky = Isle(p);
            if (rocky.Count >= Map.ReefTiles) break;
        }

        // Its mountain is stone, apart from what lies there already in other colours.
        foreach (uint p in rocky.Order())
            if (tiles[p].Mineral == Map.Minerals.None && HexagonTypesInRange(p, Map.Terrain.Tundra0, Map.Terrain.Tundra2))
                (tiles[p].Mineral, tiles[p].ResourceAmount) = (Map.Minerals.Stone, 12);

        // Rocks on the meadow in loose groups, and never so dense that a house finds no room.
        int placed = rocky.Count(p => Map.IsRock(tiles[p].Object));
        var centres = new List<uint>();
        foreach (uint centre in rocky.OrderBy(p => map.Distance(p, castle)).ThenBy(p => p))
        {
            if (placed >= VoyageRocks) break;
            if (centres.Exists(c => map.Distance(c, centre) < 9) || !Meadow(centre)) continue;
            centres.Add(centre);
            int group = 0;
            for (uint i = 0; i < 37 && group < 9 && placed < VoyageRocks; i++)
            {
                uint p = map.PositionAddSpirally(centre, i);
                if (!rocky.Contains(p) || !Meadow(p) || Enumerable.Range(0, 6).Any(d =>
                    Map.MapSpaceFromObject[(int)tiles[map.Move(p, (Direction)d)].Object] >= Map.Space.Impassable)) continue;
                tiles[p].Object = (Map.Object)((int)Map.Object.Stone0 + (int)(i % 3));
                group++;
                placed++;
            }
        }

        bool Meadow(uint p) => tiles[p].Object == Map.Object.None && HexagonTypesInRange(p, Map.Terrain.Grass1, Map.Terrain.Grass2);
        bool Water(uint p) => tiles[p].TypeUp <= Map.Terrain.Water3 && tiles[p].TypeDown <= Map.Terrain.Water3;
        bool Wet(uint p) => Water(p) && Water(map.MoveUpLeft(p)) &&
            tiles[map.MoveLeft(p)].TypeDown <= Map.Terrain.Water3 && tiles[map.MoveUp(p)].TypeUp <= Map.Terrain.Water3;
        HashSet<uint> Isle(uint start)
        {
            var land = new HashSet<uint> { start };
            var open = new Queue<uint>([start]);
            while (open.TryDequeue(out uint p))
                for (int d = 0; d < 6; d++)
                    if (map.Move(p, (Direction)d) is var next && !water[next] && land.Add(next)) open.Enqueue(next);
            return land;
        }
    }
}
