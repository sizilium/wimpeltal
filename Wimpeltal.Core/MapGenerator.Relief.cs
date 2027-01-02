using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Rule 73: single hills, ridges, tables and hollows for the worlds of islands.
// As in the classic landscape about one field of land in seven carries a large
// house, in groups with slopes between them. Only plain arithmetic, the same on
// every device.
internal partial class ClassicMapGenerator
{
    // Heights before HeightsRescale. Eight of them are one step on the map.
    const int Shore = 33, MeadowTop = 150;
    // Large plots on a home island before the woods, as a share of its land.
    const double HomePlots = .27, FreePlots = .215;

    // A hill, or a hollow with a negative height. Long and Wide are its half axes
    // in pixels, Flat is the level part of its top.
    readonly record struct Hill(double X, double Y, double DirX, double DirY, double Long, double Wide, double Height, double Flat)
    {
        internal double At(double x, double y)
        {
            double dx = x - X, dy = y - Y, along = (dx * DirX + dy * DirY) / Long, across = (dy * DirX - dx * DirY) / Wide;
            double far = along * along + across * across;
            return far >= 1 ? 0 : Height * (1 - Ease(Flat, 1, Math.Sqrt(far)));
        }
    }

    sealed class Relief
    {
        readonly Noise[] noise;
        readonly double ox, oy;
        readonly List<Hill> hills = [];
        readonly List<(Hill Ground, double Level)> lots = [];

        internal Relief(IsleDraft isle, Noise[] noise, Random dice, double steep)
        {
            this.noise = noise;
            (ox, oy) = (70 + 50 * Share(dice), 70 + 50 * Share(dice));
            var land = Enumerable.Range(0, isle.Land.Length).Where(i => isle.Land[i]).ToArray();

            // Every part of an island has its own lie of the land: direction, size and shape of its hills.
            var parts = new (double X, double Y, double Turn, double Size, double Shape)[Math.Clamp(isle.Area / 380, 1, 5)];
            double turn = Share(dice), size = Share(dice), shape = Share(dice);
            for (int k = 0; k < parts.Length; k++)
            {
                var (x, y) = isle.Spot(land[dice.Next() * land.Length >> 16]);
                parts[k] = (x, y, turn + k * .31 + .1 * Share(dice), (size + k * .62) % 1, (shape + k * .38) % 1);
            }

            // Large hills first, smaller ones into the room that is left.
            int tries = Math.Max(24, land.Length / 7);
            for (int n = 0; n < tries; n++)
            {
                var (x, y) = isle.Spot(land[dice.Next() * land.Length >> 16]);
                var part = parts[0];
                foreach (var other in parts)
                    if (Square(other.X - x) + Square(other.Y - y) < Square(part.X - x) + Square(part.Y - y)) part = other;
                double reach = (1 - .62 * Math.Min(1, 1.6 * n / tries)) * (100 + 110 * part.Size) * (.8 + .4 * Share(dice));
                double form = (part.Shape + .45 * (Share(dice) - .5) + 1) % 1, height = steep * Math.Clamp(.62 * reach, 42, 100) * (.75 + .5 * Share(dice));
                // Round tops, long ridges, tables with a steep edge, hollows.
                var (slim, flat) = form < .34 ? (1 - .25 * Share(dice), .1) : form < .6 ? (.3 + .2 * Share(dice), .05) : form < .84 ? (.6 + .4 * Share(dice), .5) : (.55 + .4 * Share(dice), .3);
                if (form >= .84) height *= -.6;
                double root = Math.Sqrt(slim);
                var (dx, dy) = Heading(part.Turn + .09 * (Share(dice) - .5));
                var hill = new Hill(x, y, dx, dy, reach / root, Math.Max(44, reach * root), height, flat);
                // Hills touch at the foot, so that most of the ground between them is a slope.
                if (Apart(hill)) hills.Add(hill);
            }

            if (isle.Castle < 0) return;
            // Ground for the first large houses: some level places of unlike shape and
            // height around the castle, never a disc.
            var (cx, cy) = isle.Spot(isle.Castle);
            Lay(cx, cy, 62 + 12 * Share(dice), 1.25);
            double around = Share(dice);
            for (int k = 0; k < 2; k++)
            {
                var (ux, uy) = Heading(around + k * .5 + .16 * (Share(dice) - .5));
                double far = 180 + 70 * Share(dice);
                Lay(cx + far * ux, cy + .8 * far * uy, 42 + 18 * Share(dice), 1.1 + .5 * Share(dice));
            }

            void Lay(double x, double y, double reach, double stretch)
            {
                var (dx, dy) = Heading(Share(dice));
                lots.Add((new Hill(x, y, dx, dy, reach * stretch, reach / stretch, 1, .5), Math.Clamp(Open(x, y), 6, 62)));
            }
        }

        static double Square(double a) => a * a;

        bool Apart(Hill hill)
        {
            foreach (var h in hills)
                if (Math.Sqrt((h.X - hill.X) * (h.X - hill.X) + 1.5 * (h.Y - hill.Y) * (h.Y - hill.Y)) <= .4 * (h.Long + h.Wide + hill.Long + hill.Wide)) return false;
            return true;
        }

        // Smooth values from 0 to 1, a different picture for each layer.
        double Soft(int layer, double x, double y, double wide) =>
            noise[layer & 3].At(ox + 7.37 * layer + x / wide, oy + 11.83 * layer + y / wide);

        double Open(double x, double y)
        {
            double plain = 34 + 56 * (Soft(4, x, y, 230) - .5), top = 0, low = 0;
            foreach (var hill in hills)
            {
                double here = hill.At(x, y);
                top = Math.Max(top, here);
                low = Math.Min(low, here);
            }
            return plain + top + low;
        }

        // How high the open meadow lies above the shore.
        internal double Meadow(double x, double y)
        {
            // Crooked outlines instead of ellipses.
            double bx = x + 64 * (Soft(5, x, y, 88) - .5), by = y + 50 * (Soft(6, x, y, 88) - .5);
            double height = Open(bx, by) + 26 * (Soft(7, x, y, 74) - .5);
            foreach (var (ground, level) in lots) height += (level + 14 * (Soft(8, x, y, 110) - .5) - height) * ground.At(bx, by);
            return height < 0 ? -.5 * height : Math.Min(height, MeadowTop - Shore);
        }

        // A little unevenness from field to field.
        internal double Rough(int i, int wide) => 13 * (noise[3].At(i % wide, i / wide) - .5);

        // How fast the land rises behind the shore: a flat beach or a steep bank.
        internal double Bank(double x, double y) => 3 + 27 * Ease(.3, .5, Soft(9, x, y, 170));

        // The foot of the mountain: spurs here, bays there.
        internal double Foot(double x, double y) => 14 + 24 * Ease(.25, .75, Soft(10, x, y, 105));
    }

    // Flat beaches all around, so that men who land anywhere reach every place.
    static List<int> Strands(IsleDraft isle)
    {
        const int apart = 13;
        var strands = new List<int>();
        for (int n = 0; n < 12; n++)
        {
            var steps = Steps(isle, i => strands.Contains(i), _ => true);
            int best = -1;
            for (int i = 0; i < steps.Length; i++)
                if (isle.Inland[i] == 1 && isle.Land[i] && (best < 0 || steps[i] > steps[best])) best = i;
            if (best < 0 || steps[best] <= apart) break;
            strands.Add(best);
        }
        return strands;
    }

    // No edge is steeper than figures can walk. Lowers only what stands out.
    static void Ease(IsleDraft isle)
    {
        const int most = 31;
        var open = new PriorityQueue<int, (int, int)>();
        for (int i = 0; i < isle.Land.Length; i++)
            if (isle.Land[i]) open.Enqueue(i, (isle.Height[i], i));
        while (open.TryDequeue(out int i, out var key))
        {
            if (key.Item1 != isle.Height[i]) continue;
            for (int d = 0; d < 6; d++)
            {
                int next = isle.Step(i, d);
                if (!isle.Land[next] || isle.Height[next] <= isle.Height[i] + most) continue;
                isle.Height[next] = isle.Height[i] + most;
                open.Enqueue(next, (isle.Height[next], next));
            }
        }
    }

    // All realms begin with about the same room: of several drawings of the same
    // island the one that comes closest. There is always a result.
    static void DrawRelief(IsleDraft isle, Noise[] noise, Random dice, Action<Relief> raise)
    {
        int[] best = null, spare = null, steps = isle.Castle < 0 ? null : Steps(isle, i => i == isle.Castle, _ => true);
        double least = double.MaxValue, steep = 1;
        for (int attempt = 0; attempt < (isle.Castle < 0 ? 1 : 14) && least > .05; attempt++)
        {
            isle.Height = spare ?? new int[isle.Land.Length];
            spare = null;
            Array.Clear(isle.Height);
            raise(new Relief(isle, noise, dice, steep));
            // See LevelShore.
            for (int i = 0; i < isle.Land.Length; i++)
                if (isle.Land[i] && isle.Inland[i] <= 2) isle.Height[i] = isle.Inland[i] == 1 ? 20 : Math.Clamp(isle.Height[i], 32, 50);
            Ease(isle);
            if (isle.Castle < 0) return;
            var (all, near) = Plots(isle, steps);
            double fault = Math.Abs(all / (HomePlots * isle.Area) - 1) + .01 * Math.Max(0, 48 - near) + .006 * Math.Max(0, near - 88);
            if (fault < least) (least, best, spare) = (fault, isle.Height, best);
            else spare = isle.Height;
            // Too much level ground: higher hills next time.
            steep = Math.Clamp(steep * (all > HomePlots * isle.Area ? 1.08 : .93), .6, 1.5);
        }
        isle.Height = best;
    }

    // The woods of a home island are planted again until it has as much free room
    // as the others, above all around the castle.
    void EvenWoods(IsleDraft isle, Random dice, Action<Random> grow)
    {
        var land = Enumerable.Range(0, isle.Land.Length).Where(i => isle.Land[i]).Select(i => At(isle, i)).ToArray();
        var quays = Quays(isle);
        uint castle = At(isle, isle.Castle);
        Map.Object[] best = null;
        double least = double.MaxValue;
        for (int attempt = 0; attempt < 16 && least > .02; attempt++)
        {
            foreach (uint p in land) tiles[p].Object = Map.Object.None;
            grow(dice);
            int all = 0, near = 0, rocks = 0;
            foreach (uint p in land)
            {
                if (tiles[p].Object is >= Map.Object.Stone0 and <= Map.Object.Stone7 && map.Distance(castle, p) <= 6) rocks++;
                if (!Roomy(p)) continue;
                all++;
                if (map.Distance(castle, p) <= 8 && Clear(p)) near++;
            }
            double fault = 1.5 * Math.Abs(all / (FreePlots * isle.Area) - 1) + .012 * Math.Max(0, 30 - near) + .008 * Math.Max(0, near - 35) +
                .2 * Math.Max(0, 5 - rocks) + .1 * Math.Max(0, 3 - quays.Count(FreeQuay));
            if (fault < least) (least, best) = (fault, Array.ConvertAll(land, p => tiles[p].Object));
        }
        for (int i = 0; i < land.Length; i++) tiles[land[i]].Object = best[i];
    }

    // On the finished map no realm has much less room than another.
    bool Even(List<IsleDraft> isles)
    {
        var all = new List<int>();
        var near = new List<int>();
        foreach (var isle in isles)
        {
            if (isle.Castle < 0) continue;
            if (!Quays(isle).Exists(FreeQuay)) return false;
            var free = Enumerable.Range(0, isle.Land.Length).Where(i => isle.Land[i]).Select(i => At(isle, i)).Where(Roomy).ToArray();
            uint castle = At(isle, isle.Castle);
            all.Add(free.Length);
            near.Add(free.Count(p => map.Distance(castle, p) <= 8 && Clear(p)));
        }
        return all.Min() >= .84 * all.Max() && near.Min() >= Math.Max(16, .5 * near.Max());
    }

    // Fields at the shore where the land of the castle has room for a harbour.
    List<uint> Quays(IsleDraft isle)
    {
        uint castle = At(isle, isle.Castle);
        return Enumerable.Range(0, isle.Land.Length).Where(i => isle.Land[i] && isle.Inland[i] is 3 or 4).Select(i => At(isle, i))
            .Where(p => map.Distance(castle, p) is >= 3 and <= 6).ToList();
    }

    bool FreeQuay(uint p) => Roomy(p) && Clear(p);

    // No tree stands on the field or at its door.
    bool Clear(uint p) => Map.MapSpaceFromObject[(int)tiles[p].Object] == Map.Space.Open &&
        Map.MapSpaceFromObject[(int)tiles[map.MoveDownRight(p)].Object] == Map.Space.Open;

    // See Game.CanBuildLarge.
    bool Roomy(uint p)
    {
        if (!HexagonTypesInRange(p, Map.Terrain.Grass1, Map.Terrain.Grass1)) return false;
        uint low = 31, high = 0;
        for (uint i = 0; i < 19; i++)
        {
            var tile = tiles[map.PositionAddSpirally(p, i)];
            if (i < 7 && Map.MapSpaceFromObject[(int)tile.Object] >= Map.Space.Semipassable) return false;
            if (i >= 7) (low, high) = (Math.Min(low, tile.Height), Math.Max(high, tile.Height));
        }
        return high - low < 9;
    }

    // Fields for a large house as the finished map will judge them, without the
    // woods: on the whole island and within eight steps of the castle.
    static (int All, int Near) Plots(IsleDraft isle, int[] steps)
    {
        int all = 0, near = 0;
        for (int i = 0; i < isle.Land.Length; i++)
        {
            if (!isle.Land[i] || isle.Rock[i] || isle.Inland[i] < 3) continue;
            int low = int.MaxValue, high = 0, top = 0;
            for (int d = 0; d < 6; d++)
            {
                int next = isle.Step(i, d);
                top = Math.Max(top, Raised(i) + Raised(next) + Raised(isle.Step(i, (d + 1) % 6)));
                for (int side = 0; side < 2; side++)
                {
                    int step = Raised(isle.Step(next, (d + side) % 6)) + 5 >> 3;
                    (low, high) = (Math.Min(low, step), Math.Max(high, step));
                }
            }
            if (top >= 384 || high - low >= 9) continue;
            all++;
            if (steps[i] <= 8) near++;
        }
        return (all, near);

        int Raised(int i) => Math.Max(0, isle.Height[i] - 19);
    }
}
