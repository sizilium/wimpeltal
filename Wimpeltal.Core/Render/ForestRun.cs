using System;

namespace Wimpeltal.Render;

// A short clearing between mature trees. The wildlife renderer reads the
// landscape only, without taking a tile or consuming simulation randomness.
internal readonly record struct ForestRun(uint Middle, Direction Direction)
{
    static bool Tree(Map map, uint tile) => map.GetObject(tile) is >= Map.Object.Tree0 and <= Map.Object.Pine7;

    public bool Clear(Map map)
    {
        if (map.GetObject(Middle) != Map.Object.None || map.Paths(Middle) != 0 ||
            map.HasSerf(Middle) || map.IsInWater(Middle)) return false;
        int level = (int)map.GetHeight(Middle);
        bool Shelter(uint tile) => Tree(map, tile) && Math.Abs(level - (int)map.GetHeight(tile)) <= 2;
        return Shelter(map.Move(Middle, Direction)) && Shelter(map.Move(Middle, Direction.Reverse()));
    }

    public static ForestRun? Find(Map map, uint center, int seed)
    {
        const int count = 217; // Eight rings around the visible centre.
        for (int i = 0; i < count; i++)
        {
            uint tile = map.PositionAddSpirally(center, (uint)((seed + i * 32) % count));
            if (map.GetObject(tile) != Map.Object.None) continue;
            for (int d = 0; d < 3; d++)
            {
                var run = new ForestRun(tile, (Direction)((seed + d) % 6));
                if (!run.Clear(map)) continue;
                int trees = 0;
                for (uint j = 1; j <= 18; j++)
                    if (Tree(map, map.PositionAddSpirally(tile, j)) && ++trees == 5)
                        return run;
                break;
            }
        }
        return null;
    }
}
