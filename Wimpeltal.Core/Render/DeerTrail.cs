using System;

namespace Wimpeltal.Render;

// Shelter -> grazing spot -> two strides into the meadow. No reservations
// or simulation randomness for decorative wildlife.
internal readonly record struct DeerTrail(uint Shelter, Direction Heading)
{
    internal bool Clear(Map map, bool emerging, int passed = 0)
    {
        if (emerging && map.GetObject(Shelter) is not (>= Map.Object.Tree0 and <= Map.Object.Pine7)) return false;
        uint tile = Shelter;
        for (int i = 0; i < 3; i++)
        {
            uint next = map.Move(tile, Heading);
            if (i < passed) { tile = next; continue; }
            if (map.GetObject(next) != Map.Object.None || map.Paths(next) != 0 ||
                !map.TypesWithin(next, Map.Terrain.Grass0, Map.Terrain.Grass3) ||
                Math.Abs((int)map.GetHeight(next) - (int)map.GetHeight(tile)) > 2) return false;
            tile = next;
        }
        return true;
    }

    // Choose cover once at the far edge. A lone tree requires retracing
    // the clearing rather than vanishing in the open.
    internal uint Exit(Map map, uint end)
    {
        foreach (int turn in new[] { 0, 1, 5, 2, 4 })
        {
            var dir = (Direction)(((int)Heading + turn) % 6);
            uint tile = map.Move(end, dir);
            if (map.GetObject(tile) is >= Map.Object.Tree0 and <= Map.Object.Pine7 &&
                Math.Abs((int)map.GetHeight(tile) - (int)map.GetHeight(end)) <= 2 &&
                !map.RoadSegmentInWater(end, dir)) return tile;
        }
        return Shelter;
    }

    internal static DeerTrail? Find(Map map, uint worker, int seed)
    {
        for (int i = 0; i < 19; i++)
        {
            uint tree = map.PositionAddSpirally(worker, (uint)((i + seed) % 19));
            if (map.GetObject(tree) is not (>= Map.Object.Tree0 and <= Map.Object.Pine7)) continue;
            for (int j = 0; j < 6; j++)
            {
                var dir = (Direction)((seed + j) % 6);
                var run = new DeerTrail(tree, dir);
                if (!run.Clear(map, true)) continue;
                uint a = map.Move(tree, dir), b = map.Move(a, dir);
                if (!map.HasSerf(a) && !map.HasSerf(b) && !map.HasSerf(map.Move(b, dir))) return run;
            }
        }
        return null;
    }
}
