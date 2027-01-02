using System;
using System.Collections.Generic;

namespace Wimpeltal;

// Rule 73: hills, ridges, tables and hollows under the meadows of the finished
// mission worlds. Every tree, rock, fish and ore, all water, the mountains, the
// deserts and the ground at the castles stay as they are. Only plain arithmetic,
// the same on every device.
internal partial class ClassicMapGenerator
{
    // The meadow in eighths of a height step: above the shore and below the mines.
    const double MeadowLow = 30, MeadowHigh = 142;

    void RaiseHills()
    {
        if (World.Hilly <= 0) return;
        var ground = new double[tiles.Length];
        for (int i = 0; i < ground.Length; i++) ground[i] = 8 * tiles[i].Height + 18;
        var dice = worldStream ^ new Random(0x6869, 0x6c6c, 0x7331);
        if ((dice.State[1] | dice.State[2]) == 0) dice.State[2] = 1;
        for (int i = 0; i < 3; i++) dice.Next();

        var top = new double[ground.Length];
        var low = new double[ground.Length];
        var hills = new List<(Spot At, double Reach)>();
        // Gentle swells between the hills, without a seam around the world.
        var swell = new double[ground.Length];
        Swell(3, 48);
        Swell(2, 52);
        Swell(1, 26);
        // Each part of the world has its own lie of the land.
        var parts = new (Spot At, double Turn, double Size, double Shape)[3 + (int)map.Size];
        double turn = Share(dice), size = Share(dice), shape = Share(dice);
        for (int k = 0; k < parts.Length; k++)
            parts[k] = (Anywhere(), turn + k * .31 + .1 * Share(dice), (size + k * .62) % 1, (shape + k * .38) % 1);

        int tries = ground.Length / 11;
        for (int n = 0; n < tries; n++)
        {
            var at = Anywhere();
            uint centre = World.Tile(map, at);
            var part = parts[0];
            double nearest = double.MaxValue;
            foreach (var other in parts)
            {
                double far = Far(centre, other.At);
                if (far < nearest) (part, nearest) = (other, far);
            }
            // Large hills first, smaller ones into the room that is left.
            double reach = (1 - .6 * Math.Min(1, 1.6 * n / tries)) * (110 + 110 * part.Size) * (.8 + .4 * Share(dice));
            double form = (part.Shape + .45 * (Share(dice) - .5) + 1) % 1;
            double height = World.Hilly * Math.Clamp(.62 * reach, 42, 100) * (.75 + .5 * Share(dice));
            // Round tops, long ridges, tables with a steep edge, hollows.
            var (slim, flat) = form < .34 ? (1 - .25 * Share(dice), .1) : form < .6 ? (.3 + .2 * Share(dice), .05) :
                form < .84 ? (.6 + .4 * Share(dice), .5) : (.55 + .4 * Share(dice), .3);
            if (form >= .84) height *= -.6;
            double root = Math.Sqrt(slim);
            var (dx, dy) = Heading(part.Turn + .09 * (Share(dice) - .5));
            var hill = new Hill(0, 0, dx, dy, reach / root, Math.Max(44, reach * root), height, flat);
            double middle = .5 * (hill.Long + hill.Wide);
            if (ground[centre] is < MeadowLow or > MeadowHigh || !Apart(centre, middle)) continue;
            hills.Add((at, middle));
            Stamp(centre, hill);
        }

        // Hills end in front of water, mountains and deserts.
        var inland = Steps(p => !HexagonTypesInRange(p, Map.Terrain.Grass1, Map.Terrain.Grass1));
        var fresh = new int[ground.Length];
        foreach (uint p in map.Geometry)
        {
            fresh[p] = (int)tiles[p].Height;
            double here = ground[p];
            double share = inland[p] == 0 ? 0 : Free(p) * Smooth(inland[p] / 4.0) * Smooth((here - MeadowLow) / 16) * Smooth((MeadowHigh + 4 - here) / 22);
            if (share <= 0) continue;
            // The plain sinks a little, so that the hills have room below the mines.
            double plain = here - 30 * World.Hilly * Smooth((here - 42) / 36);
            double level = plain + top[p] + low[p] + World.Hilly * swell[p];
            double change = share * (Math.Clamp(level, MeadowLow + 6, MeadowHigh) - here);
            fresh[p] += (int)Math.Floor(change / 8 + .5);
        }
        Ease();
        foreach (uint p in map.Geometry) tiles[p].Height = (uint)fresh[p];

        // No step between neighbours is higher than four, as everywhere. Ground that
        // stayed gives the limits, then the hills give way.
        void Ease()
        {
            bool Stays(uint p) => fresh[p] == tiles[p].Height;
            var least = new int[fresh.Length];
            foreach (uint p in map.Geometry) least[p] = Stays(p) ? fresh[p] : 0;
            for (bool again = true; again;)
            {
                again = false;
                foreach (uint p in map.Geometry)
                    for (int d = 0; d < 6 && inland[p] > 0; d++)
                        if (least[map.Move(p, (Direction)d)] - 4 is var low && low > least[p]) { least[p] = low; again = true; }
            }
            foreach (uint p in map.Geometry) fresh[p] = Math.Max(fresh[p], least[p]);
            for (bool again = true; again;)
            {
                again = false;
                foreach (uint p in map.Geometry)
                    for (int d = 0; d < 6 && inland[p] > 0; d++)
                        if (fresh[map.Move(p, (Direction)d)] + 4 is var high && high < fresh[p]) { fresh[p] = high; again = true; }
            }
        }

        // Random heights on every second, fourth or eighth tile, smooth in between.
        void Swell(int shift, double height)
        {
            uint columns = map.Columns >> shift, rows = map.Rows >> shift, wide = 1u << shift;
            var knots = new double[columns * rows];
            for (int i = 0; i < knots.Length; i++) knots[i] = Share(dice) - .5;
            foreach (uint p in map.Geometry)
            {
                uint column = map.PositionColumn(p), row = map.PositionRow(p), x = column >> shift, y = row >> shift;
                double fx = Smooth(column % wide / (double)wide), fy = Smooth(row % wide / (double)wide);
                double upper = Knot(x, y) + fx * (Knot(x + 1, y) - Knot(x, y));
                double lower = Knot(x, y + 1) + fx * (Knot(x + 1, y + 1) - Knot(x, y + 1));
                swell[p] += height * (upper + fy * (lower - upper));
            }

            double Knot(uint x, uint y) => knots[y % rows * columns + x % columns];
        }

        Spot Anywhere() => new(100 * Share(dice), 100 * Share(dice));

        double Far(uint p, Spot from)
        {
            var (dx, dy) = World.Offset(map, p, from);
            return Math.Sqrt(dx * dx + 1.5 * dy * dy);
        }

        // Hills touch at the foot, so that most of the ground between them is a slope.
        bool Apart(uint centre, double reach)
        {
            foreach (var (at, other) in hills)
                if (Far(centre, at) <= .72 * (reach + other)) return false;
            return true;
        }

        void Stamp(uint centre, Hill hill)
        {
            int rows = (int)(hill.Long / 20) + 3, columns = (int)(hill.Long / 32) + 3;
            for (int row = -rows; row <= rows; row++)
                for (int column = -columns; column <= columns; column++)
                {
                    // Each row begins half a field further left.
                    int step = column + (row >> 1);
                    uint p = map.PositionAdd(centre, step, row);
                    double x = step * Tile - row * 16, y = row * 20;
                    // Crooked outlines instead of ellipses.
                    double bx = x + 60 * (patches.At((x + 9600) / 88, (y + 9600) / 88) - .5);
                    double by = y + 46 * (edges.At((x + 9600) / 88, (y + 9600) / 88) - .5);
                    double here = hill.At(bx, by);
                    if (here > top[p]) top[p] = here;
                    else if (here < low[p]) low[p] = here;
                }
        }

        // 0 where the ground has to stay: beside a river and at a castle.
        double Free(uint p)
        {
            double share = river[p] >= RiverReach ? 1 : Smooth((river[p] - 3) / 4.0);
            foreach (var start in World.Starts)
            {
                var (dx, dy) = World.Offset(map, p, start);
                share *= Smooth((Math.Sqrt(dx * dx + dy * dy) / Tile - .45 * World.Home) / (.45 * World.Home));
            }
            return share;
        }
    }
}
