using System.Collections.Generic;

namespace Wimpeltal;

// An island lies in the middle of its map. Column 0 to Columns - 1 of the
// picture and row 0 to Rows - 1 are the whole world: the sea closes the seam.
internal partial class Map
{
    internal bool Island => Geometry.Island;

    // The outermost ring of the sea. Without roads on it no boat crosses the seam.
    internal bool IsEdge(uint position)
    {
        uint row = PositionRow(position);
        if (row == 0 || row == Rows - 1) return true;
        int column = Geometry.ScreenColumn(position);
        return column == 0 || column == Columns - 1;
    }

    // Searches by steps may look up to 32 tiles around a place. Beyond the seam
    // they meet the opposite shore, which is much further away by land and sea.
    internal bool AcrossTheSea(uint from, uint to) => Island && Distance(from, to) > 32;

    // A place by its share of the picture in percent, from the upper left.
    internal uint PicturePosition(int x, int y)
    {
        int row = (int)Rows * y / 100;
        return WrappedPosition((int)Columns * x / 100 + row / 2, row);
    }

    bool[] sea;

    // Open water that reaches the edge of an island map. Lakes, rivers and
    // narrow channels behind it keep their calm water. Terrain types never change.
    internal bool IsSea(uint position) => Island && (sea ??= FindSea(WetAround()))[position];

    // The same answer as IsInWater, with every tile read once.
    System.Func<uint, bool> WetAround()
    {
        var wet = new byte[TileCount];
        for (int p = 0; p < wet.Length; p++)
        {
            var tile = landscapeTiles[p];
            wet[p] = (byte)((tile.TypeUp <= Terrain.Water3 ? 1 : 0) | (tile.TypeDown <= Terrain.Water3 ? 2 : 0));
        }
        return p => wet[p] == 3 && wet[MoveUpLeft(p)] == 3 && (wet[MoveLeft(p)] & 2) != 0 && (wet[MoveUp(p)] & 1) != 0;
    }

    internal bool[] FindSea(System.Func<uint, bool> inWater)
    {
        const int narrow = 2; // steps to the bank in the middle of a channel
        int count = (int)TileCount;
        var bank = new int[count];
        var open = new Queue<uint>();
        for (uint p = 0; p < count; p++)
        {
            bank[p] = inWater(p) ? int.MaxValue : 0;
            if (bank[p] == 0) open.Enqueue(p);
        }
        while (open.TryDequeue(out uint p))
            for (int d = 0; d < 6; d++)
            {
                uint next = Move(p, (Direction)d);
                if (bank[next] != int.MaxValue) continue;
                bank[next] = bank[p] + 1;
                open.Enqueue(next);
            }
        // Spread from the edge through wide water, then back to its banks.
        var found = new bool[count];
        var wide = new List<uint>();
        for (uint p = 0; p < count; p++)
            if (IsEdge(p)) { found[p] = true; wide.Add(p); }
        for (int i = 0; i < wide.Count; i++)
            for (int d = 0; d < 6; d++)
            {
                uint next = Move(wide[i], (Direction)d);
                if (found[next] || bank[next] <= narrow) continue;
                found[next] = true;
                wide.Add(next);
            }
        int ring = 0;
        for (int step = 0; step < narrow; step++)
        {
            int end = wide.Count;
            for (; ring < end; ring++)
                for (int d = 0; d < 6; d++)
                {
                    uint next = Move(wide[ring], (Direction)d);
                    if (found[next] || bank[next] == 0) continue;
                    found[next] = true;
                    wide.Add(next);
                }
        }
        return found;
    }
}
