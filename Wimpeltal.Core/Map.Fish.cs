using System;
using System.Collections.Generic;
using System.IO;
using Wimpeltal.Serialize;

namespace Wimpeltal;

internal partial class Map
{
    // One byte per tile. The lake boundaries come from the saved terrain.
    // Only the river footprint needs storing, not a second map of fish.
    byte[] fishCapacity;
    uint[] riverChannel;
    internal ReadOnlySpan<uint> FishChannel => riverChannel;
    internal bool HasFishHabitat => fishCapacity != null;
    internal int FishCapacity(uint p) => fishCapacity?[p] ?? MaxFishPerPosition;

    internal void SetFishHabitat(uint[] channel, bool stock)
    {
        riverChannel = channel;
        var caps = fishCapacity = new byte[TileCount];
        const byte visited = 255, river = 254, barren = 253;
        foreach (var p in channel) caps[p] = river;
        var lake = new List<uint>();
        foreach (uint start in Geometry)
        {
            if (caps[start] != 0 || !IsInWater(start)) continue;
            lake.Clear();
            lake.Add(start);
            caps[start] = visited;
            // Stable lake lottery, independent of the simulation RNG and
            // of how many fish were taken before saving. Includes map seams.
            uint hash = 2166136261;
            for (int i = 0; i < lake.Count; ++i)
            {
                uint p = lake[i];
                hash = unchecked((hash ^ p) * 16777619);
                for (int d = 0; d < 6; ++d)
                {
                    uint q = Move(p, (Direction)d);
                    if (caps[q] != 0 || !IsInWater(q)) continue;
                    caps[q] = visited;
                    lake.Add(q);
                }
            }
            byte limit = (hash % 100) switch { < 16 => barren, < 42 => 2, < 82 => 4, _ => 7 };
            // The sea around an island always holds fish.
            if (Island && lake.Exists(IsEdge)) limit = 4;
            foreach (uint p in lake) caps[p] = limit;
        }
        // Restore each course from its footprint. A fish-rich lake on the
        // other side of a huge map must not seed an unrelated river.
        foreach (uint start in channel)
        {
            if (caps[start] != river) continue;
            bool stockedMouth = false;
            lake.Clear();
            lake.Add(start);
            caps[start] = visited;
            for (int i = 0; i < lake.Count; ++i)
            for (int d = 0; d < 6; ++d)
            {
                uint q = Move(lake[i], (Direction)d);
                if (caps[q] == river)
                {
                    caps[q] = visited;
                    lake.Add(q);
                }
                else if (caps[q] is > 1 and < barren) stockedMouth = true;
            }
            foreach (uint p in lake) caps[p] = (byte)(stockedMouth ? 1 : barren);
        }
        foreach (uint p in Geometry)
        {
            if (caps[p] == 0) continue;
            if (caps[p] == barren) caps[p] = 0;
            if (stock)
            {
                // Reuse the original 0..7 roll. Spread the initial population
                // below capacity and leave only scattered fish upstream.
                var tile = landscapeTiles[(int)p];
                int roll = tile.ResourceAmount & 7;
                tile.ResourceAmount = caps[p] switch
                {
                    0 => 0, 1 => roll < 2 ? 1 : 0, 2 => 1 + roll / 4,
                    4 => 2 + roll / 3, _ => 5 + roll / 3
                };
            }
        }
    }

    internal void UpdateFish(uint p, int roll)
    {
        int cap = fishCapacity[p];
        if (cap == 0) return;
        var tile = landscapeTiles[(int)p];
        uint target = p;
        int lowest = tile.ResourceAmount, neighbours = 0, shore = 0;
        for (int i = 0; i < 6; i++)
        {
            uint q = Move(p, (Direction)(((roll >> 8) + i) % 6));
            if (fishCapacity[q] == 0) { shore++; continue; }
            int amount = landscapeTiles[(int)q].ResourceAmount;
            neighbours += amount;
            if (amount < lowest && amount < fishCapacity[q])
            {
                lowest = amount;
                target = q;
            }
        }
        // Spawning is strongest along populated shores. A sparse breeding
        // stock recovers slowly. Even a depleted fertile lake can recover.
        if (tile.ResourceAmount < cap)
        {
            int brood = Math.Min(cap, tile.ResourceAmount + neighbours / 4);
            int chance = cap == 1 ? 2 : 2 + (3 + 14 * shore) * brood / cap;
            if ((roll & 255) < chance) ++tile.ResourceAmount;
        }
        if (target != p && lowest + 2 <= tile.ResourceAmount)
        {
            --tile.ResourceAmount;
            ++landscapeTiles[(int)target].ResourceAmount;
        }
    }

    internal void WriteFishHabitat(SaveWriterText writer)
    {
        if (!HasFishHabitat) return;
        writer.Value("fish.channel_count").Write(riverChannel.Length);
        for (int i = 0; i < riverChannel.Length; ++i)
            writer.Value($"fish.channel.{i}").Write(riverChannel[i]);
    }

    internal void ReadFishHabitat(SaveReaderText reader)
    {
        if (!reader.HasValue("fish.channel_count")) return;
        int count = reader.Value("fish.channel_count").ReadInt();
        if (count < 0 || count > ClassicMapGenerator.RiverLimit(Size, RiverAmount.Many) * ClassicMapGenerator.RiverCells(Size))
            throw new InvalidDataException("Invalid river length.");
        var channel = new uint[count];
        for (int i = 0; i < count; ++i)
        {
            uint p = reader.Value($"fish.channel.{i}").ReadUInt();
            if (p >= TileCount || !IsInWater(p)) throw new InvalidDataException("Invalid river position.");
            channel[i] = p;
        }
        SetFishHabitat(channel, stock: false);
    }
}
