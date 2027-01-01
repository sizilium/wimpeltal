using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

internal partial class ClassicMapGenerator
{
    protected bool LongValleys { get; set; }
    protected bool MoreRivers { get; set; }
    protected bool TerrainV41 { get; set; }
    protected bool LongRivers { get; set; }
    protected RiverAmount Rivers { get; set; }
    internal uint[] RiverChannel { get; private set; } = [];

    internal static int RiverLimit(uint size, RiverAmount amount) => amount switch
    {
        RiverAmount.None => 0,
        RiverAmount.Many => size switch { >= 7 => 8, 6 => 6, 5 => 4, 4 => 3, _ => 2 },
        _ => size >= 7 ? 4 : size >= 5 ? 2 : 1
    };
    // Include the mouth and the five extra cells of the spring.
    internal static int RiverCells(uint size) => size >= 7 ? 126 : size >= 5 ? 94 : 64;
    static int OriginalRiverCells(uint size) => size >= 7 ? 74 : size >= 5 ? 58 : 46;

    // Independent of the rolls for terrain, objects and players. Mix all
    // three seed words without consuming any terrain draws.
    internal static Random RiverRandom(Random seed, uint size, bool expanded = false, RiverAmount amount = RiverAmount.Few)
    {
        if (amount == RiverAmount.None) return null;
        var stream = seed ^ new Random(0x7269, 0x7665, 0x7273);
        // As in the simulation, two zero feedback words would repeat
        // the same value forever, including the rejected 65535.
        if ((stream.State[1] | stream.State[2]) == 0) stream.State[2] = 1;
        for (int i = 0; i < 3; i++) stream.Next();
        int roll;
        do roll = stream.Next(); while (roll == ushort.MaxValue);
        // Size zero preserves the original one-in-three selection and stream.
        // Add nested groups so larger sizes never lose an eligible seed.
        bool selected = roll % 3 == 0 || size >= 3 && roll % 6 == 1 ||
            size >= 5 && roll % 6 == 4 || size >= 7 && roll % 12 == 2;
        // Rule 41 adds candidates from the same roll: 8, 10 or 11 of 12.
        if (expanded) selected |= roll % 6 == 4 || size >= 5 && roll % 6 == 2 || size >= 7 && roll % 12 == 5;
        return selected || amount == RiverAmount.Many ? stream : null;
    }

    // Reduce isolated lakes after carving. Lowering the global water level
    // would reroll forests, ore veins and starting terrain for the same seed.
    void ReclaimSmallLakes()
    {
        System.Array.Clear(tags);
        var protectedWater = RiverChannel.ToHashSet();
        var lakes = new List<List<uint>>();
        for (uint t = 0; t < 2 * tiles.Length; t++)
        {
            if (!UnseenWater(t)) continue;
            var lake = new List<uint>();
            bool connected = false;
            Visit(t);
            for (int i = 0; i < lake.Count; i++)
            {
                uint tri = lake[i], p = tri / 2;
                connected |= protectedWater.Contains(p);
                Visit(tri ^ 1);
                Visit(tri % 2 == 0 ? 2 * map.MoveLeft(p) + 1 : 2 * map.MoveRight(p));
                Visit(tri % 2 == 0 ? 2 * map.MoveDown(p) + 1 : 2 * map.MoveUp(p));
            }
            if (!connected) lakes.Add(lake);

            void Visit(uint triangle)
            {
                if (!UnseenWater(triangle)) return;
                tags[triangle / 2] |= 1 << (int)(triangle & 1);
                lake.Add(triangle);
            }
        }
        // Keep the largest lake for fishing and shipping. Stable tie order
        // also keeps the same lake on every multiplayer client.
        // The sea around an island is not one of the lakes.
        int reclaimed = (map.Island ? lakes.Count - 1 : lakes.Count) / 2;
        foreach (var lake in lakes.OrderBy(l => l.Count).Take(reclaimed))
        foreach (uint tri in lake)
        {
            var tile = tiles[tri / 2];
            if (tri % 2 == 0) tile.TypeUp = Map.Terrain.Grass1;
            else tile.TypeDown = Map.Terrain.Grass1;
            if (tile.Mineral == Map.Minerals.None) tile.ResourceAmount = 0;
            if (tile.Object is >= Map.Object.WaterTree0 and <= Map.Object.WaterTree3
                or Map.Object.WaterStone0 or Map.Object.WaterStone1) tile.Object = Map.Object.None;
        }

        bool UnseenWater(uint t) => (tags[t / 2] & (1 << (int)(t & 1))) == 0 &&
            (t % 2 == 0 ? GetTypeUp(t / 2) : GetTypeDown(t / 2)) <= Map.Terrain.Water3;
    }

    bool TryAddRiver(Random stream, bool preferLong)
    {
        // Keep earlier mouths and crossings where possible. If neither
        // course fits, try a wooded valley with the new relocation budget.
        if (LongValleys && Rivers == RiverAmount.Many)
        {
            // Consider wooded valleys from the start. A short clear valley
            // should not win just because the longer course crosses trees.
            return TryCourse(new Random(stream), true, wooded: true) ||
                TryCourse(stream, false, wooded: true) ||
                TryCourse(stream, false, wooded: true, inlandPool: true);
        }
        return LongRivers && TryCourse(new Random(stream), preferLong) ||
            TryCourse(stream, LongRivers && !preferLong) ||
            TerrainV41 && TryCourse(stream, false, wooded: true) ||
            Rivers == RiverAmount.Many && TryCourse(stream, false, wooded: true, inlandPool: true);
    }

    bool TryCourse(Random stream, bool extended, bool wooded = false, bool inlandPool = false)
    {
        // Start on a lake and trace upstream, turning once either side
        // of a straight with room for two landings and a crossing.
        uint count = map.Geometry.TileCount;
        uint start = ((uint)stream.Next() << 16 | stream.Next()) % count;
        // Compare only a bounded number of viable valleys. Inspect candidates
        // without changing terrain, then relocate trees once, for the winner.
        bool many = Rivers == RiverAmount.Many;
        int trials = LongValleys ? (many ? 32 : 5) : 1;
        int target = LongValleys ? (many ? RiverCells(map.Size) : OriginalRiverCells(map.Size) + 12)
            : OriginalRiverCells(map.Size);
        List<uint> best = null;
        var channel = new List<uint>(target);
        var valley = new HashSet<uint>();
        var occupied = new HashSet<uint>();
        var trees = new List<uint>();
        // Keep six dry steps between courses, also across the map seams.
        // Otherwise a new mouth could start on the bank of an earlier river.
        bool[] reserved = null;
        if (TerrainV41 && RiverChannel.Length > 0)
        {
            reserved = new bool[count];
            foreach (uint p in RiverChannel)
                for (uint j = 0; j < 127; ++j) reserved[map.PositionAddSpirally(p, j)] = true;
        }
        for (uint i = 0; i < count; ++i)
        {
            uint mouth = (start + i) % count;
            if (inlandPool)
            {
                if (GetHeight(mouth) > 14 || GetTypeUp(mouth) != Map.Terrain.Grass1) continue;
            }
            else if (GetHeight(mouth) != 0 || GetObject(mouth) != Map.Object.None ||
                GetTypeUp(mouth) != Map.Terrain.Grass0 && GetTypeDown(mouth) != Map.Terrain.Grass0) continue;

            // Before rule 41 two courses were at most 27 steps from their mouths.
            if (reserved != null ? reserved[mouth] : RiverChannel.Length > 0 && map.Distance(mouth, RiverChannel[0]) < 72) continue;
            var first = (Direction)(stream.Next() % 6);
            for (int n = 0; n < 6; n++)
            {
                var inland = first.Turn(n);
                uint lake = map.Move(mouth, inland.Reverse());
                if (!inlandPool && (!IsInWater(lake) || GetObject(lake) != Map.Object.None ||
                    IsInWater(map.Move(mouth, inland)))) continue;

                int bend = (stream.Next() & 1) == 0 ? -1 : 1;
                for (int side = 0; side < 2; side++, bend = -bend)
                {
                    channel.Clear();
                    // A small map can have no lake at all. As on inland
                    // campaign rivers, fit a pool at the other end too.
                    if (inlandPool)
                    {
                        channel.Add(lake);
                        Spring(inland.Reverse());
                    }
                    channel.Add(mouth);
                    if (extended)
                    {
                        // 18–26 edges plus the mouth and five cells of spring pool.
                        Extend(inland, 3 + stream.Next() % 2);
                        Extend(inland.Turn(bend), 5 + stream.Next() % 3);
                        Extend(inland, 4 + stream.Next() % 3);
                        Extend(inland.Turn(-bend), 4 + stream.Next() % 3);
                        Extend(inland, 2 + stream.Next() % 2);
                    }
                    else
                    {
                        Extend(inland, inlandPool ? 2 : 2 + stream.Next() % 3);
                        Extend(inland.Turn(bend), inlandPool ? 6 : 6 + stream.Next() % 3);
                        Extend(inland, inlandPool ? 2 : 2 + stream.Next() % 2);
                    }
                    Spring(inland);
                    if (TerrainV41)
                    {
                        if (!Fits(wooded)) continue;
                        Grow(inland);
                    }
                    if (LongValleys)
                    {
                        if (best == null || channel.Count > best.Count) best = new List<uint>(channel);
                        if (--trials > 0 && best.Count < target - 5) continue;
                        return Commit(best);
                    }
                    if (Commit(channel)) return true;
                }
            }
        }

        return best != null && Commit(best);

        bool Commit(List<uint> selected)
        {
            if (!ClearValley(selected, valley, trees, extended || TerrainV41, true, TerrainV41, inlandPool)) return false;
            CarveRiver(selected, stream, inlandPool);
            return true;
        }

        bool Fits(bool growing) => (reserved == null || !channel.Exists(p => reserved[p])) &&
            ClearValley(channel, valley, trees, extended || growing, false, growing, inlandPool);

        // Continue a usable crossing upstream in gentle bends. Try the other
        // side or a shorter reach around obstacles. Only the final course
        // moves trees and changes the terrain.
        void Grow(Direction inland)
        {
            int limit = target - stream.Next() % 10;
            var heading = inland;
            while (channel.Count + 3 <= limit)
            {
                int length = System.Math.Min(limit - channel.Count, 5 + stream.Next() % 5);
                int turn = heading == inland ? ((stream.Next() & 1) == 0 ? 1 : -1) : 0;
                int last = channel.Count - 5;
                bool found = false;
                for (; length >= 3 && !found; length -= 2)
                for (int choice = 0; choice < (LongValleys && many ? 3 : turn == 0 ? 2 : 3); ++choice)
                {
                    var direction = choice == 0 ? inland.Turn(turn) : choice == 1 ? heading : inland.Turn(-turn);
                    // If a ridge blocks the return to the valley axis, try
                    // following its contour. Keep the spring away from older
                    // bends so it cannot turn into a loop or pinch a bank.
                    if (LongValleys && many && turn == 0)
                    {
                        int sign = heading == inland.Turn(1) || heading == inland.Turn(2) ? 1 : -1;
                        if (heading == inland.Turn(2 * sign))
                        {
                            if (choice == 2) continue;
                            if (choice == 0) direction = inland.Turn(sign);
                        }
                        else if (choice == 2) direction = inland.Turn(2 * sign);
                    }
                    channel.RemoveRange(last, channel.Count - last);
                    Extend(direction, length);
                    Spring(direction);
                    if (LongValleys)
                    {
                        occupied.Clear();
                        occupied.UnionWith(channel);
                        if (channel.Count != occupied.Count) continue;
                        if (many && last > 6)
                        {
                            bool tooClose = false;
                            for (int k = last; !tooClose && k < channel.Count; k++)
                            for (int j = 0; j < last - 6; j++)
                                if (map.Distance(channel[k], channel[j]) < 4) { tooClose = true; break; }
                            if (tooClose) continue;
                        }
                    }
                    if (!Fits(true)) continue;
                    heading = direction;
                    found = true;
                    break;
                }
                if (found) continue;
                channel.RemoveRange(last, channel.Count - last);
                Spring(heading);
                break;
            }
        }

        void Spring(Direction direction)
        {
            uint spring = channel[^1];
            for (int d = 0; d < 6; d++)
                if ((Direction)d != direction.Reverse())
                    channel.Add(map.Move(spring, (Direction)d));
        }

        void Extend(Direction direction, int length)
        {
            for (int step = 0; step < length; step++)
                channel.Add(map.Move(channel[^1], direction));
        }
    }

    bool ClearValley(List<uint> channel, HashSet<uint> valley, List<uint> trees, bool extended, bool apply, bool growing, bool inlandPool = false)
    {
        valley.Clear();
        trees.Clear();
        // A continuous collar of clear land leaves a walk around the
        // spring, and clear sites for flags along both banks. Only the
        // first few hexagons may touch the lake.
        for (int i = 0; i < channel.Count; i++)
        {
            uint p = channel[i];
            if (tiles[p].Mineral != Map.Minerals.None || GetHeight(p) > (extended ? 14 : 10) || i > 0 && IsInWater(p)) return false;
            for (int d = 0; d < 6; d++)
            {
                uint bank = map.Move(p, (Direction)d);
                if ((inlandPool || i >= 4) && !Grass(bank)) return false;
                if (!valley.Add(bank)) continue;
                if (GetHeight(bank) > (extended ? 15 : 11) || GetTypeUp(bank) > Map.Terrain.Grass1 ||
                    GetTypeDown(bank) > Map.Terrain.Grass1) return false;
                if (GetObject(bank) == Map.Object.None) continue;
                if (GetObject(bank) is < Map.Object.Tree0 or > Map.Object.Pine7 ||
                    trees.Count >= (growing ? channel.Count : extended ? 24 : 5)) return false;
                trees.Add(bank);
            }
        }

        // Keep the entire wood supply nearby. Reserve every replacement
        // site before making any change. Never displace a rock or vein.
        var replacements = new List<uint>(trees.Count);
        foreach (uint tree in trees)
        {
            uint j = 1;
            for (; j < 61; j++)
            {
                uint site = map.PositionAddSpirally(tree, j);
                if (GetObject(site) != Map.Object.None || !Grass(site) || !valley.Add(site)) continue;
                replacements.Add(site);
                break;
            }
            if (j == 61) return false;
        }
        if (!apply) return true;
        for (int i = 0; i < trees.Count; ++i)
        {
            tiles[replacements[i]].Object = tiles[trees[i]].Object;
            tiles[trees[i]].Object = Map.Object.None;
        }
        return true;

        bool Grass(uint p)
        {
            var nw = tiles[map.MoveUpLeft(p)];
            return Meadow(GetTypeUp(p)) && Meadow(GetTypeDown(p)) &&
                Meadow(nw.TypeUp) && Meadow(nw.TypeDown) &&
                Meadow(GetTypeDown(map.MoveLeft(p))) && Meadow(GetTypeUp(map.MoveUp(p)));
        }

        static bool Meadow(Map.Terrain t) => t is Map.Terrain.Grass0 or Map.Terrain.Grass1;
    }

    void CarveRiver(List<uint> channel, Random stream, bool inlandPool = false)
    {
        // The channel is a sequence of fully submerged hexagons. Its
        // neighbours are level with the water but keep their dry triangles.
        // The six pool cells preceding the mouth are lake habitat.
        var course = inlandPool ? channel.GetRange(6, channel.Count - 6) : channel;
        RiverChannel = RiverChannel.Length == 0 ? course.ToArray() : [.. RiverChannel, .. course];
        var valley = new HashSet<uint>(channel);
        var fringe = new Queue<uint>(channel);
        foreach (uint p in channel)
        {
            tiles[p].Height = 0;
            tiles[p].ResourceAmount = stream.Next() & 7;
            Paint(p, Map.Terrain.Water3);
        }

        // Grade the valley from its floor outwards. Never raise ground
        // or cut by more than required for the maximum four-step slope.
        uint ceiling = 0;
        while (fringe.Count > 0)
        {
            for (int left = fringe.Count; left > 0; --left)
            {
                uint p = fringe.Dequeue();
                for (int d = 0; d < 6; d++)
                {
                    uint q = map.Move(p, (Direction)d);
                    if (!valley.Add(q)) continue;
                    if (ceiling == 0) Paint(q, Map.Terrain.Grass0);
                    if (ceiling != 0 && GetHeight(q) <= ceiling) continue;
                    tiles[q].Height = ceiling;
                    fringe.Enqueue(q);
                }
            }
            ceiling += ceiling == 0 ? 2u : ceiling == 2 ? 3u : 4u;
        }

        // Deepen only triangles whose three vertices are submerged.
        foreach (uint p in channel)
        {
            if (!IsInWater(map.MoveDownRight(p))) continue;
            if (IsInWater(map.MoveDown(p))) tiles[p].TypeUp = Map.Terrain.Water2;
            if (IsInWater(map.MoveRight(p))) tiles[p].TypeDown = Map.Terrain.Water2;
        }

        void Paint(uint p, Map.Terrain type)
        {
            var nw = tiles[map.MoveUpLeft(p)];
            Set(ref tiles[p].TypeUp);
            Set(ref tiles[p].TypeDown);
            Set(ref nw.TypeUp);
            Set(ref nw.TypeDown);
            Set(ref tiles[map.MoveLeft(p)].TypeDown);
            Set(ref tiles[map.MoveUp(p)].TypeUp);

            void Set(ref Map.Terrain triangle)
            {
                if (type == Map.Terrain.Water3 || triangle == Map.Terrain.Grass1)
                    triangle = type;
            }
        }
    }
}
