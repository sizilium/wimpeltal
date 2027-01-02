using System.Collections.Generic;

namespace Wimpeltal;

// Which water looks like the sea. For the picture and the ear only.
internal partial class Map
{
    bool[] salt;

    // IsSea needs room on both sides, so that surf fits and ships can pass. A narrow bay or
    // creek is the same water and looks the same. A river that runs far inland keeps its own.
    internal bool IsSalt(uint position) => Island && (salt ??= FindSalt())[position];

    // Corners of water triangles that hang together with the sea over their edges.
    internal bool[] FindSalt(int reach = 7)
    {
        int count = (int)TileCount;
        var marked = new bool[count];
        // Two triangles per tile: 2p upper, 2p + 1 lower. Steps from the sea, 1 in the sea itself.
        var steps = new int[2 * count];
        var coast = new Queue<int>();
        for (uint p = 0; p < count; p++)
        {
            marked[p] = IsSea(p);
            for (int half = 0; half < 2; half++)
            {
                int t = (int)(2 * p) + half;
                if (!Wet(t)) continue;
                var (a, b, c) = Corners(t);
                if (!IsSea(a) && !IsSea(b) && !IsSea(c)) continue;
                steps[t] = 1;
                coast.Enqueue(t);
            }
        }
        var nooks = new List<int>();
        while (coast.TryDequeue(out int t))
            for (int side = 0; side < 3; side++)
            {
                int next = Beside(t, side);
                if (steps[next] != 0 || !Wet(next)) continue;
                steps[next] = steps[t] + 1;
                nooks.Add(next);
                coast.Enqueue(next);
            }
        // Every piece of water behind the open sea is one or the other as a whole.
        var seen = new HashSet<int>();
        foreach (int first in nooks)
        {
            if (!seen.Add(first)) continue;
            var piece = new List<int> { first };
            bool bay = true;
            for (int i = 0; i < piece.Count; i++)
            {
                bay &= steps[piece[i]] <= 2 * reach + 1;
                for (int side = 0; side < 3; side++)
                    if (Beside(piece[i], side) is var next && steps[next] > 1 && seen.Add(next)) piece.Add(next);
            }
            if (!bay && !Geometry.Archipelago) continue;
            foreach (int t in piece)
            {
                var (a, b, c) = Corners(t);
                marked[a] = marked[b] = marked[c] = true;
            }
        }
        return marked;
    }

    bool Wet(int triangle) => ((triangle & 1) == 0 ? TypeUp((uint)triangle / 2) : TypeDown((uint)triangle / 2)) <= Terrain.Water3;

    // The upper one lies between the tile, the one below and the one below right; the lower one reaches to the right.
    (uint, uint, uint) Corners(int triangle)
    {
        uint p = (uint)triangle / 2;
        return (p, MoveDownRight(p), (triangle & 1) == 0 ? MoveDown(p) : MoveRight(p));
    }

    int Beside(int triangle, int side)
    {
        uint p = (uint)triangle / 2;
        return (triangle & 1) == 0
            ? (int)(2 * (side == 0 ? p : side == 1 ? MoveLeft(p) : MoveDown(p))) + 1
            : (int)(2 * (side == 0 ? p : side == 1 ? MoveRight(p) : MoveUp(p)));
    }
}
