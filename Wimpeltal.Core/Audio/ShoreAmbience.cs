using System;
using System.Collections.Generic;

namespace Wimpeltal.Audio;

// Shoreline noise needs a connected body of water. The terrain triangles do
// not change during a match. Store only the result for visited water samples.
internal sealed class ShoreAmbience
{
    const int MinimumTriangles = 48;
    readonly HashSet<uint> visited = new(MinimumTriangles);
    readonly uint[] queue = new uint[MinimumTriangles];
    Map terrain;
    byte[] classification;

    internal bool Audible(Map map, uint position)
    {
        if (map.TypeUp(position) > Map.Terrain.Water3) return false;
        if (!ReferenceEquals(terrain, map))
        {
            terrain = map;
            classification = new byte[map.TileCount];
        }
        if (classification[position] != 0) return classification[position] == 2;

        // Low bit selects the lower triangle. A common corner alone does not
        // connect two ponds. Stop as soon as the threshold is reached.
        visited.Clear();
        int count = 0;
        void Add(uint tile, bool down)
        {
            if (count == MinimumTriangles ||
                (down ? map.TypeDown(tile) : map.TypeUp(tile)) > Map.Terrain.Water3) return;
            uint id = tile * 2 + (down ? 1u : 0u);
            if (visited.Add(id)) queue[count++] = id;
        }

        Add(position, false);
        for (int i = 0; i < count && count < MinimumTriangles; i++)
        {
            uint tile = queue[i] >> 1;
            bool down = (queue[i] & 1) != 0;
            Add(tile, !down);
            Add(down ? map.MoveRight(tile) : map.MoveLeft(tile), !down);
            Add(down ? map.MoveUp(tile) : map.MoveDown(tile), !down);
        }
        byte result = count >= MinimumTriangles ? (byte)2 : (byte)1;
        for (int i = 0; i < count; i++)
            if ((queue[i] & 1) == 0) classification[queue[i] >> 1] = result;
        return result == 2;
    }
}
