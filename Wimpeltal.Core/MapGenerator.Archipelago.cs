using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

internal enum IsleKind : byte { Home, Middle, Gold, Coal, Forest, Meadow }

// One deposit that exists on a single free island only, for a mission.
// The island is counted among those without an owner.
internal readonly record struct IslandDeposit(int FreeIsland, Map.Minerals Mineral, int Tiles, int Amount);

// Rule 73: a home island for every realm, free ones between them and a large one
// in the middle. Only plain arithmetic and square roots, as for a single island.
//
// Every island is first drawn on its own grid with an exact share of land, rock
// and ore. Only then it gets its place, so that no realm is better off.
internal partial class ClassicMapGenerator
{
    const double FieldWidth = 32, FieldHeight = 20;
    // Water between two islands in steps, and in the few narrow passages.
    const int Channel = 10, StraitMin = 5, StraitMax = 8;
    internal const int MostStraits = 8;

    protected int Homes { get; set; }
    protected IslandDeposit? Special { get; set; }
    bool specialPlaced = true;
    // Castle places by seat, the kinds of the islands by their id.
    internal uint[] HomeSites { get; private set; } = [];
    internal IsleKind[] IsleKinds { get; private set; } = [];
    internal int Straits { get; private set; }

    void GenerateArchipelago()
    {
        var stream = random ^ new Random(0x6861, 0x7665, 0x6e73);
        if ((stream.State[1] | stream.State[2]) == 0) stream.State[2] = 1;
        for (int i = 0; i < 3; i++) stream.Next();
        // A world with a flaw is drawn again from the following numbers.
        for (int attempt = 0; attempt < 12; attempt++)
        {
            if (attempt > 0)
            {
                for (int i = 0; i < tiles.Length; i++) tiles[i] = new Map.LandscapeTile(null, i);
                Array.Clear(tags);
            }
            var isles = DrawArchipelago(stream);
            if (specialPlaced && Sound(isles) && Even(isles)) break;
        }
    }

    // As many islands as were drawn, two landing places on each of them, and
    // a few narrow passages.
    bool Sound(List<IsleDraft> isles)
    {
        // The sea as the finished map will read it.
        var sea = map.FindSea(Drowned);
        var seen = new bool[tiles.Length];
        var owner = new int[tiles.Length];
        int found = 0;
        foreach (uint start in map.Geometry)
        {
            if (sea[start] || seen[start]) continue;
            found++;
            var open = new Queue<uint>([start]);
            var shore = new HashSet<uint>();
            var land = new List<uint>();
            seen[start] = true;
            owner[start] = found;
            while (open.TryDequeue(out uint p))
            {
                land.Add(p);
                if (Shallow(p)) shore.Add(p);
                for (int d = 0; d < 6; d++)
                {
                    uint next = map.Move(p, (Direction)d);
                    if (sea[next] || seen[next]) continue;
                    seen[next] = true;
                    owner[next] = found;
                    open.Enqueue(next);
                }
            }
            if (land.Count < Map.ReefTiles)
            {
                // Only a rock in the sea. The water around it belongs to the islands.
                foreach (uint p in land) owner[p] = 0;
                found--;
                continue;
            }
            int landings = 0;
            foreach (uint start2 in shore.Order().ToArray())
            {
                if (!shore.Remove(start2)) continue;
                int size = 0;
                open.Enqueue(start2);
                while (open.TryDequeue(out uint p))
                {
                    size++;
                    for (int d = 0; d < 6; d++)
                        if (shore.Remove(map.Move(p, (Direction)d))) open.Enqueue(map.Move(p, (Direction)d));
                }
                if (size >= 5) landings += 1 + size / 24;
            }
            if (landings < 2) return false;
        }
        if (found != isles.Count) return false;

        // Steps of water between any two of them.
        var far = new int[tiles.Length];
        var gaps = new Dictionary<(int, int), int>();
        var front = new Queue<uint>(map.Geometry.Where(p => owner[p] != 0));
        while (front.TryDequeue(out uint p))
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (owner[next] == 0)
                {
                    (owner[next], far[next]) = (owner[p], far[p] + 1);
                    front.Enqueue(next);
                }
                else if (owner[next] != owner[p])
                {
                    var pair = (Math.Min(owner[p], owner[next]), Math.Max(owner[p], owner[next]));
                    gaps[pair] = Math.Min(gaps.GetValueOrDefault(pair, int.MaxValue), far[p] + far[next]);
                }
            }
        return gaps.Values.Min() >= StraitMin && gaps.Values.Count(gap => gap <= StraitMax) is >= 1 and <= MostStraits;

        bool Water(uint p) => tiles[p].TypeUp <= Map.Terrain.Water3 && tiles[p].TypeDown <= Map.Terrain.Water3;
        bool Drowned(uint p) => Water(p) && Water(map.MoveUpLeft(p)) &&
            tiles[map.MoveLeft(p)].TypeDown <= Map.Terrain.Water3 && tiles[map.MoveUp(p)].TypeUp <= Map.Terrain.Water3;
        // See Map.IsBeach.
        bool Shallow(uint p)
        {
            if (tiles[p].Height > 2 || Drowned(p)) return false;
            bool water = false, land = false;
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (sea[next]) water = true;
                else if (Drowned(next)) continue;
                else if (tiles[next].Height > 3) return false;
                else if (Map.MapSpaceFromObject[(int)tiles[next].Object] < Map.Space.Impassable) land = true;
            }
            return water && land;
        }
    }

    List<IsleDraft> DrawArchipelago(Random stream)
    {
        var isles = PlaceIsles(stream);
        sea = Enumerable.Repeat(true, (int)map.TileCount).ToArray();
        foreach (uint p in map.Geometry) tiles[p].Height = 10;
        foreach (var isle in isles) isle.Raise();
        foreach (var isle in isles)
            for (int i = 0; i < isle.Land.Length; i++)
            {
                if (!isle.Land[i]) continue;
                uint p = At(isle, i);
                sea[p] = false;
                tiles[p].Height = (uint)isle.Height[i];
            }
        LevelShore();
        ClampHeights();
        MarkSea();
        CreateWaterBodies();
        HeightsRebase();
        InitTypes();
        HeightsRescale();
        ChangeShoreWaterType();
        ChangeShoreGrassType();

        foreach (var isle in isles) Furnish(isle, stream);
        PlaceSpecial(isles);
        CleanUp();
        foreach (var tile in tiles) tile.Object = Map.PlayableObject(tile.Object);
        ClearSea();
        ConsolidateMountains();
        ScatterReefs(stream);

        HomeSites = isles.Where(isle => isle.Seat >= 0).OrderBy(isle => isle.Seat).Select(isle => At(isle, isle.Castle)).ToArray();
        IsleKinds = isles.OrderBy(isle => isle.Land.Select((land, i) => land ? At(isle, i) : uint.MaxValue).Min()).Select(isle => isle.Kind).ToArray();
        return isles;
    }

    // ---- One island on its own grid ----

    sealed class IsleDraft
    {
        internal IsleKind Kind;
        internal int Seat = -1, Orbit, Area;
        internal double Angle, Turn;          // place in its ring, direction from the middle of the map
        internal int Column, Row;             // centre on the map, always an even row
        internal int Wide, High;              // grid, the centre lies at (Wide / 2, High / 2)
        internal bool[] Land, Rock;
        internal int[] Inland, Height;
        internal int Castle = -1;
        internal Action Raise;
        internal readonly List<int> Calm = [];
        internal readonly double[] Reach = new double[16]; // furthest land in each direction
        internal double Left, Right, Top, Bottom;

        internal (double X, double Y) Spot(int i)
        {
            int row = i / Wide - High / 2;
            return ((i % Wide - Wide / 2) * FieldWidth - (row & 1) * FieldWidth / 2, row * FieldHeight);
        }

        // The six neighbours in the order of Direction.
        internal int Step(int i, int d)
        {
            int odd = i / Wide - High / 2 & 1;
            return d switch
            {
                0 => i + 1,
                1 => i + Wide + 1 - odd,
                2 => i + Wide - odd,
                3 => i - 1,
                4 => i - Wide - odd,
                _ => i - Wide + 1 - odd
            };
        }

        internal bool Border(int i) => i % Wide is 0 || i % Wide == Wide - 1 || i < Wide || i >= Land.Length - Wide;
    }

    uint At(IsleDraft isle, int i)
    {
        int row = isle.Row + i / isle.Wide - isle.High / 2;
        return map.WrappedPosition(isle.Column + i % isle.Wide - isle.Wide / 2 + (row >> 1), row);
    }

    // A series of its own, so that drawing one thing again leaves all others as they are.
    static Random Offspring(Random stream)
    {
        ushort a = stream.Next(), b = stream.Next(), c = stream.Next();
        return new Random(a, (ushort)(b | 1), c);
    }

    static double Share(Random stream) => stream.Next() / 65536.0;

    // Direction for a part of a full turn. A short series is the same on every device.
    static (double X, double Y) Heading(double turn)
    {
        turn -= Math.Floor(turn + .5);
        double a = turn * 6.283185307179586, q = a * a;
        double sine = a * (1 - q / 6 * (1 - q / 20 * (1 - q / 42 * (1 - q / 72 * (1 - q / 110 * (1 - q / 156 * (1 - q / 210)))))));
        double cosine = 1 - q / 2 * (1 - q / 12 * (1 - q / 30 * (1 - q / 56 * (1 - q / 90 * (1 - q / 132 * (1 - q / 182 * (1 - q / 240)))))));
        return (cosine, sine);
    }

    static readonly (double X, double Y)[] Rose = [.. Enumerable.Range(0, 16).Select(k => Heading(k / 16.0))];

    static double Ease(double low, double high, double value)
    {
        double t = Math.Clamp((value - low) / (high - low), 0, 1);
        return t * t * (3 - 2 * t);
    }

    static IsleDraft DrawIsle(IsleKind kind, int area, Random stream, Noise[] noise)
    {
        var isle = new IsleDraft { Kind = kind, Area = area };
        double radius = Math.Sqrt(area * FieldWidth * FieldHeight / 3.141592653589793);
        isle.Wide = 2 * (int)(1.9 * radius / FieldWidth) + 8;
        isle.High = 4 * (int)(.95 * radius / FieldHeight) + 8;
        int count = isle.Wide * isle.High;
        double ox = 70 + 60 * Share(stream), oy = 70 + 60 * Share(stream);
        var axis = Heading(Share(stream));
        // Home islands are roomy, the small ones may be long and torn.
        double stretch = 1 + (kind == IsleKind.Home ? .16 : .3) * Share(stream);
        double bays = kind == IsleKind.Home ? .62 : .8;

        var far = new double[count];
        for (int i = 0; i < count; i++)
        {
            var (x, y) = isle.Spot(i);
            double d = Math.Sqrt(x * x + y * y) + .001, ux = x / d, uy = y / d;
            double along = (x * axis.X + y * axis.Y) / stretch, across = (y * axis.X - x * axis.Y) * stretch;
            double shape = 1 + bays * (noise[0].At(ox + 1.5 * ux, oy + 1.5 * uy) - .5) +
                .6 * bays * (noise[1].At(ox + 3.4 * ux, oy + 3.4 * uy) - .5);
            far[i] = Math.Sqrt(along * along + across * across) / (radius * shape) +
                .2 * (noise[2].At(ox + x / 130, oy + y / 130) - .5);
            if (i % isle.Wide < 3 || i % isle.Wide >= isle.Wide - 3 || i / isle.Wide < 3 || i / isle.Wide >= isle.High - 3) far[i] = 99;
        }
        var order = Enumerable.Range(0, count).OrderBy(i => far[i]).ThenBy(i => i).ToArray();
        int wanted = area;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            isle.Land = new bool[count];
            for (int i = 0; i < wanted; i++) isle.Land[order[i]] = true;
            Smooth(isle);
            int found = isle.Land.Count(land => land);
            if (found == area) break;
            wanted = Math.Clamp(wanted + area - found, area / 2, 2 * area);
        }
        // The last few fields along the shore make the size exact.
        for (int missing = area - isle.Land.Count(land => land); missing != 0;)
        {
            bool add = missing > 0;
            int field = -1;
            for (int k = 0; k < count && field < 0; k++)
            {
                int i = order[add ? k : count - 1 - k];
                if (isle.Land[i] == add || isle.Border(i) || Run(isle, i) is < 3 or > 4) continue;
                field = i;
            }
            if (field < 0) break;
            isle.Land[field] = add;
            missing += add ? -1 : 1;
        }

        isle.Inland = Steps(isle, i => !isle.Land[i], _ => true);
        Shape(isle, radius, ox, oy, stream, noise);
        for (int i = 0; i < count; i++)
        {
            if (!isle.Land[i]) continue;
            var (x, y) = isle.Spot(i);
            (isle.Left, isle.Right) = (Math.Min(isle.Left, x), Math.Max(isle.Right, x));
            (isle.Top, isle.Bottom) = (Math.Min(isle.Top, y), Math.Max(isle.Bottom, y));
            double d = Math.Sqrt(x * x + y * y);
            for (int k = 0; k < 16; k++)
            {
                var u = Rose[k];
                if (x * u.X + y * u.Y > .9 * d) isle.Reach[k] = Math.Max(isle.Reach[k], d);
            }
        }
        return isle;
    }

    // Neighbours of the same kind in one piece. No spits, pinholes or loose fields.
    static int Run(IsleDraft isle, int i)
    {
        int best = 0, run = 0;
        for (int d = 0; d < 12; d++)
        {
            run = isle.Land[isle.Step(i, d % 6)] ? run + 1 : 0;
            best = Math.Max(best, run);
        }
        return Math.Min(best, 6);
    }

    static void Smooth(IsleDraft isle)
    {
        var land = isle.Land;
        for (int pass = 0; pass < 8; pass++)
        {
            bool changed = false;
            for (int i = 0; i < land.Length; i++)
            {
                if (isle.Border(i)) continue;
                int run = Run(isle, i), around = 0;
                for (int d = 0; d < 6; d++) if (land[isle.Step(i, d)]) around++;
                bool next = land[i] ? run >= 3 : around >= 5 || around == 4 && run < 4;
                if (next == land[i]) continue;
                land[i] = next;
                changed = true;
            }
            if (!changed) break;
        }
        // The largest piece, without holes.
        var piece = new int[land.Length];
        int best = 0, size = 0, number = 0;
        for (int start = 0; start < land.Length; start++)
        {
            if (!land[start] || piece[start] != 0) continue;
            int found = Flood(start, ++number, true);
            if (found > size) (best, size) = (number, found);
        }
        for (int i = 0; i < land.Length; i++) land[i] = best > 0 && piece[i] == best;
        Array.Clear(piece);
        Flood(0, 1, false);
        for (int i = 0; i < land.Length; i++) land[i] = piece[i] == 0;

        int Flood(int start, int mark, bool ground)
        {
            var open = new Queue<int>([start]);
            piece[start] = mark;
            int found = 0;
            while (open.TryDequeue(out int i))
            {
                found++;
                for (int d = 0; d < 6; d++)
                {
                    int next = isle.Step(i, d);
                    if ((uint)next >= land.Length || land[next] != ground || piece[next] != 0) continue;
                    piece[next] = mark;
                    open.Enqueue(next);
                }
            }
            return found;
        }
    }

    // Steps from the nearest field of a kind, over the land only.
    static int[] Steps(IsleDraft isle, Func<int, bool> from, Func<int, bool> over)
    {
        var steps = new int[isle.Land.Length];
        Array.Fill(steps, 99);
        var open = new Queue<int>();
        for (int i = 0; i < steps.Length; i++)
            if (from(i)) { steps[i] = 0; open.Enqueue(i); }
        while (open.TryDequeue(out int i))
            for (int d = 0; d < 6; d++)
            {
                int next = isle.Step(i, d);
                if ((uint)next >= steps.Length || steps[next] != 99 || !isle.Land[next] || !over(next)) continue;
                steps[next] = steps[i] + 1;
                open.Enqueue(next);
            }
        return steps;
    }

    static void Shape(IsleDraft isle, double radius, double ox, double oy, Random stream, Noise[] noise)
    {
        int count = isle.Land.Length;
        double turn = Share(stream);
        var peak = Heading(turn);
        double share = isle.Kind switch
        {
            IsleKind.Home => .17, IsleKind.Middle => .25, IsleKind.Gold or IsleKind.Coal => .3, IsleKind.Forest => .1, _ => 0
        };

        // The castle stands across from the mountain and so near the sea that its
        // land reaches a level place for the first harbour.
        int first = -1;
        if (isle.Kind == IsleKind.Home)
        {
            double wx = -.34 * radius * peak.X, wy = -.34 * radius * peak.Y;
            isle.Castle = Nearest(i => isle.Inland[i] is 8 or 9, wx, wy);
            if (isle.Castle < 0) isle.Castle = Nearest(i => isle.Inland[i] >= 6, wx, wy);
            isle.Calm.Add(isle.Castle);
            first = HomeHarbour();
            if (first >= 0) isle.Calm.Add(first);
        }
        // Two places for a harbour beside the mountain.
        foreach (double side in new[] { .27 + .1 * Share(stream), .73 - .1 * Share(stream) })
        {
            var u = Heading(turn + side);
            double best = -1;
            int harbour = -1;
            for (int i = 0; i < count; i++)
            {
                if (isle.Inland[i] != 4 || !isle.Land[i]) continue;
                var (x, y) = isle.Spot(i);
                double value = (x * u.X + y * u.Y) / Math.Sqrt(x * x + y * y + 1);
                if (value > best) (best, harbour) = (value, i);
            }
            if (harbour >= 0) isle.Calm.Add(harbour);
        }

        isle.Rock = new bool[count];
        int rocks = (int)(share * isle.Area);
        double cx = .4 * radius * peak.X, cy = .4 * radius * peak.Y;
        var heights = Enumerable.Range(0, count).Where(i => isle.Land[i] && isle.Inland[i] >= 5 && Away(i) > 150)
            .Select(i => (Field: i, Far: Far(i))).OrderBy(v => v.Far).ThenBy(v => v.Field).Take(rocks).ToArray();
        foreach (var (field, _) in heights) isle.Rock[field] = true;
        var deep = Steps(isle, i => !isle.Rock[i], _ => true);
        var foot = Steps(isle, i => isle.Rock[i], _ => true);

        int lake = isle.Kind == IsleKind.Middle && isle.Area >= 1000
            ? Nearest(i => isle.Inland[i] >= 10 && foot[i] >= 5, -.25 * radius * peak.X, -.25 * radius * peak.Y) : -1;

        // The relief waits until the islands have their places on the map.
        var strands = Strands(isle);
        var harbours = isle.Calm.Where(i => i != isle.Castle).ToList();
        List<int> home = first < 0 ? [] : [first];
        var dice = Offspring(stream);
        isle.Raise = () => DrawRelief(isle, noise, dice, Lift);

        void Lift(Relief relief)
        {
            for (int i = 0; i < count; i++)
            {
                if (!isle.Land[i]) continue;
                var (x, y) = isle.Spot(i);
                double rough = relief.Rough(i, isle.Wide), meadow = relief.Meadow(x, y);
                if (isle.Rock[i])
                {
                    double top = 155 + Math.Min(9 * (deep[i] - 1), 30) * (.5 + meadow / (MeadowTop - Shore)) + 2 * rough;
                    // Snow lies in one piece on the heart of a large mountain.
                    isle.Height[i] = (int)(deep[i] < 4 ? Math.Min(top, 190) : top + 8);
                    continue;
                }
                // Level ground for the harbours and flat beaches, hills everywhere else.
                double calm = Math.Min(Ease(34, 92, Near(harbours, x, y)), Ease(54, 112, Near(home, x, y))), shore = Ease(84, 130, Near(strands, x, y));
                double height = Shore + 5 + calm * meadow + rough;
                height = Math.Min(height, Shore + 2 + (1.5 + calm * shore * relief.Bank(x, y)) * (isle.Inland[i] - 1) + calm * 24 * Math.Max(0, isle.Inland[i] - 3));
                // The mountain comes down to the sea, but never at a landing place.
                height = Math.Max(height, Shore + (124 - relief.Foot(x, y) * foot[i] + rough) * Ease(30, 130, Away(i)) * (isle.Inland[i] < 4 ? shore : 1));
                if (lake >= 0)
                {
                    var (lx, ly) = isle.Spot(lake);
                    height = Math.Min(height, 8 + .32 * Math.Sqrt((x - lx) * (x - lx) + 1.6 * (y - ly) * (y - ly)));
                }
                isle.Height[i] = (int)Math.Clamp(height, lake >= 0 ? 8 : 32, MeadowTop);
            }
        }

        // At a straight shore, as near to the castle as it gets.
        int HomeHarbour()
        {
            var steps = Steps(isle, i => i == isle.Castle, _ => true);
            int best = -1;
            double least = double.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (!isle.Land[i] || isle.Inland[i] != 3 || steps[i] is < 4 or > 7) continue;
                int beside = 0;
                for (int d = 0; d < 6; d++) if (isle.Inland[isle.Step(i, d)] == 3) beside++;
                var (x, y) = isle.Spot(i);
                // Rather on the side away from the mountain.
                double value = 60 * steps[i] + (beside == 2 ? 0 : 40) + .2 * (x * peak.X + y * peak.Y);
                if (value < least) (best, least) = (i, value);
            }
            return best;
        }
        double Far(int i)
        {
            var (x, y) = isle.Spot(i);
            double dx = x - cx, dy = y - cy, along = dx * peak.Y - dy * peak.X, across = dx * peak.X + dy * peak.Y;
            return Math.Sqrt(.45 * along * along + across * across) + .34 * radius * (noise[1].At(ox + x / 170, oy + y / 170) - .5);
        }
        double Away(int i)
        {
            var (x, y) = isle.Spot(i);
            return Near(isle.Calm, x, y);
        }
        double Near(List<int> places, double x, double y)
        {
            double near = 9999;
            foreach (int c in places)
            {
                var (qx, qy) = isle.Spot(c);
                near = Math.Min(near, Math.Sqrt((x - qx) * (x - qx) + 1.4 * (y - qy) * (y - qy)));
            }
            return near;
        }
        int Nearest(Func<int, bool> fits, double x, double y)
        {
            int best = -1;
            double near = double.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (!isle.Land[i] || !fits(i)) continue;
                var (px, py) = isle.Spot(i);
                double d = (px - x) * (px - x) + (py - y) * (py - y);
                if (d < near) (near, best) = (d, i);
            }
            return best;
        }
    }

    // ---- The islands on the map ----

    List<IsleDraft> PlaceIsles(Random stream)
    {
        int homes = Math.Clamp(Homes, 2, 8);
        // Places around the middle. All realms see the same islands around them.
        int slots = homes, least = map.Size switch { 3 => 2, 4 => 2, 5 => 4, 6 => 5, _ => 6 };
        while (slots < least) slots += homes;
        bool inner = map.Size >= 5 || slots == 2 && map.Size == 4;
        // Shares of the land.
        double shares = homes + .55 * (slots - homes) + .36 * slots + (inner ? .3 * slots : 0) + .9;
        int unit = (int)Math.Clamp((map.Size == 3 ? .27 : .3) * map.TileCount / shares, 900, 1700);

        List<(IsleDraft Draft, int Column, int Row)> best = null;
        int faults = int.MaxValue, passages = 0;
        List<IsleDraft> drafts = null;
        for (int attempt = 0; attempt < 16 && faults > 0; attempt++)
        {
            // Often another place on the map is enough.
            if (attempt % 3 == 0) drafts = Draw();
            double lean = slots switch { 2 or 4 => .125, 8 => .0625, _ => .25 } + .05 * (Share(stream) - .5);
            if (slots != 4 && stream.Next() % 2 == 1) lean = slots == 2 ? .5 - lean : lean + .5 / slots;
            foreach (var draft in drafts) draft.Turn = draft.Angle + lean + .012 * (Share(stream) - .5);
            Spread(drafts);
            int left = Separate(drafts, 1 + stream.Next() % 3 + (drafts.Count > 12 ? 3 : 0));
            if (left >= faults) continue;
            faults = left;
            best = drafts.Select(draft => (draft, draft.Column, draft.Row)).ToList();
            passages = Straits;
        }
        Straits = passages;
        foreach (var (draft, column, row) in best) (draft.Column, draft.Row) = (column, row);
        return best.ConvertAll(place => place.Draft);

        List<IsleDraft> Draw()
        {
            var noise = new[] { new Noise(stream), new Noise(stream), new Noise(stream), new Noise(stream) };
            // What lies around one realm, the same for all.
            IsleKind[] kinds = [IsleKind.Coal, IsleKind.Forest, IsleKind.Meadow];
            int shift = stream.Next() % 3;
            int sector = slots / homes;
            // The free islands lean to one side and crowd together there, which leaves wide
            // water on the other. Every realm sees the same picture, only turned.
            bool crowd = slots > 2;
            double side = stream.Next() % 2 == 0 ? 1 : -1;
            double[] lean = new double[2 * sector], much = new double[2 * sector];
            for (int k = 0; k < 2 * sector; k++)
            {
                lean[k] = crowd ? side * (k < sector ? .06 + .16 * Share(stream) : .18 + .24 * Share(stream)) : 0;
                much[k] = crowd ? .72 + .62 * Share(stream) : 1;
                if (k % 2 == 1) lean[k] = -lean[k];
            }
            var plan = new List<(int Orbit, double Turn, int Seat, IsleKind Kind, int Area)>();
            for (int slot = 0; slot < slots; slot++)
            {
                int place = slot % sector, home = slot / sector, next = shift + place;
                plan.Add((0, (double)slot / slots, place == 0 ? home : -1, place == 0 ? IsleKind.Home : kinds[next++ % 3], place == 0 ? unit : (int)(.55 * unit)));
                plan.Add((1, (slot + .5 + lean[place]) / slots, -1, place == 0 ? IsleKind.Gold : kinds[next++ % 3], (int)(.36 * unit * much[place])));
                // With an even number of places every realm has one of each beside it.
                if (inner) plan.Add((2, (slot + (slots == 2 ? .5 : .25) + lean[sector + place]) / slots, -1, kinds[(next + (slots % 2 == 0 && slots > 2 ? slot % 2 : 0)) % 3], (int)(.3 * unit * much[sector + place])));
            }
            plan.Add((3, 0, -1, IsleKind.Middle, (int)(.9 * unit)));
            if (Special is { } special)
            {
                // The deposit needs a mountain.
                int at = Enumerable.Range(0, plan.Count).Where(i => plan[i].Seat < 0).ElementAt(special.FreeIsland);
                if (plan[at].Kind is IsleKind.Meadow or IsleKind.Forest) plan[at] = plan[at] with { Kind = IsleKind.Coal };
            }
            List<IsleDraft> drafts = [];
            foreach (var (orbit, turn, seat, kind, area) in plan)
            {
                var draft = DrawIsle(kind, area, stream, noise);
                (draft.Orbit, draft.Angle, draft.Seat) = (orbit, turn, seat);
                drafts.Add(draft);
            }
            if (homes == 4) // The first two seats face each other.
                foreach (var draft in drafts) if (draft.Seat is 1 or 2) draft.Seat = 3 - draft.Seat;

            return drafts;
        }
    }

    // Water between two islands in steps, estimated from their outlines.
    static double Water(IsleDraft a, IsleDraft b, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay, d = Math.Sqrt(dx * dx + dy * dy) + .001;
        double free = Math.Max(0, 1 - (Toward(a, dx / d, dy / d) + Toward(b, -dx / d, -dy / d)) / d);
        double rows = Math.Abs(dy) * free / FieldHeight;
        return rows + Math.Max(0, Math.Abs(dx) * free / FieldWidth - rows / 2);

        static double Toward(IsleDraft isle, double ux, double uy)
        {
            double best = 0;
            for (int k = 0; k < 16; k++)
            {
                var u = Rose[k];
                if (ux * u.X + uy * u.Y > .92) best = Math.Max(best, isle.Reach[k]);
            }
            return best;
        }
    }

    // One distance for each ring of islands, so that every gap is a short voyage.
    void Spread(List<IsleDraft> isles)
    {
        double bestCost = double.MaxValue;
        double[] best = [1, 1, .5, 0], rings = new double[4];
        int first = isles.Count(isle => isle.Orbit == 2) > 0 ? 5 : 0;
        for (int a = 0; a < 8; a++)
            for (int b = 0; b < 8; b++)
                for (int c = 0; c <= first; c++)
                {
                    (rings[0], rings[1], rings[2]) = (1 - .07 * a, 1 - .08 * b, .62 - .06 * c);
                    double cost = 0;
                    for (int i = 0; i < isles.Count; i++)
                    {
                        var (ax, ay) = Target(isles[i], rings);
                        double near = 99;
                        for (int k = 0; k < isles.Count; k++)
                        {
                            if (k == i) continue;
                            var (bx, by) = Target(isles[k], rings);
                            double water = Water(isles[i], isles[k], ax, ay, bx, by);
                            near = Math.Min(near, water);
                            if (water < 12) cost += 30 * (12 - water);
                        }
                        cost += (near - 14) * (near - 14);
                    }
                    if (cost < bestCost) (bestCost, best) = (cost, (double[])rings.Clone());
                }
        foreach (var isle in isles)
        {
            var (x, y) = Target(isle, best);
            MoveTo(isle, x, y);
        }
    }

    (double X, double Y) Target(IsleDraft isle, double[] rings)
    {
        double width = map.Columns * FieldWidth, height = map.Rows * FieldHeight;
        var u = Heading(isle.Turn);
        double a = width / 2 - SeaX - (isle.Right - isle.Left) / 2, b = height / 2 - SeaY - (isle.Bottom - isle.Top) / 2;
        // Between an oval and the whole rectangle.
        double edge = 1 / Math.Max(Math.Abs(u.X) / a, Math.Abs(u.Y) / b), oval = 1 / Math.Sqrt(u.X * u.X / (a * a) + u.Y * u.Y / (b * b));
        double reach = rings[isle.Orbit] * (.6 * edge + .4 * oval);
        return (width / 2 + reach * u.X, height / 2 + reach * u.Y);
    }

    void MoveTo(IsleDraft isle, double x, double y)
    {
        x = Math.Clamp(x, SeaX - isle.Left, map.Columns * FieldWidth - SeaX - isle.Right);
        y = Math.Clamp(y, SeaY - isle.Top, map.Rows * FieldHeight - SeaY - isle.Bottom);
        isle.Column = (int)((x - 16) / FieldWidth + .5);
        isle.Row = 2 * (int)(y / (2 * FieldHeight) + .5);
    }

    // Measure the real water between all shores and move what is too close. Then
    // pull a few free islands together to a passage that a trebuchet can close.
    // Returns how many gaps are still wrong.
    int Separate(List<IsleDraft> isles, int wanted)
    {
        int count = isles.Count;
        var narrow = new HashSet<(int, int)>();
        int faults = 0;
        for (int round = 0; round < 26; round++)
        {
            var gaps = Gaps(isles);
            if (round == 8)
                foreach (var pair in from i in Enumerable.Range(0, count) from k in Enumerable.Range(0, count)
                                     where i < k && isles[i].Seat < 0 && isles[k].Seat < 0 orderby gaps[i, k], i, k select (i, k))
                {
                    // Up to three islands in a row form a group.
                    int Ties(int isle) => narrow.Count(n => n.Item1 == isle || n.Item2 == isle);
                    if (narrow.Count == wanted || Ties(pair.i) + Ties(pair.k) > (count > 12 ? 1 : 0)) continue;
                    narrow.Add(pair);
                }
            faults = 0;
            for (int i = 0; i < count; i++)
                for (int k = i + 1; k < count; k++)
                {
                    bool strait = narrow.Contains((i, k));
                    int gap = gaps[i, k], change = strait
                        ? gap > StraitMax ? Math.Max(-4, 6 - gap) : gap < StraitMin ? 6 - gap : 0
                        : gap < Channel ? Channel + 1 - gap : 0;
                    if (change == 0) continue;
                    // Two islands grown together would be one.
                    faults += gap < StraitMin ? 10 : 1;
                    double ax = isles[i].Column * FieldWidth, ay = isles[i].Row * FieldHeight, bx = isles[k].Column * FieldWidth, by = isles[k].Row * FieldHeight;
                    double dx = bx - ax, dy = by - ay, d = Math.Sqrt(dx * dx + dy * dy) + .001;
                    // A home island stays where it is as long as the other one can move.
                    double ours = isles[i].Seat >= 0 == isles[k].Seat >= 0 ? .5 : isles[i].Seat >= 0 ? .2 : .8;
                    if (isles[i].Orbit == 3) ours = .15; else if (isles[k].Orbit == 3) ours = .85;
                    double shift = change * 30;
                    Shift(isles[i], -dx / d * shift * ours, -dy / d * shift * ours);
                    Shift(isles[k], dx / d * shift * (1 - ours), dy / d * shift * (1 - ours));
                }
            // Nobody may have a much longer way to the next free island.
            var next = Enumerable.Range(0, count).Where(i => isles[i].Seat >= 0).Select(i => (Home: i,
                Free: Enumerable.Range(0, count).Where(k => isles[k].Seat < 0).MinBy(k => gaps[i, k]))).ToArray();
            int near = next.Min(n => gaps[n.Home, n.Free]);
            foreach (var (home, free) in next)
            {
                int longer = gaps[home, free] - near - 6;
                if (longer <= 0) continue;
                faults++;
                double dx = (isles[home].Column - isles[free].Column) * FieldWidth, dy = (isles[home].Row - isles[free].Row) * FieldHeight;
                double pull = Math.Min(longer, 5) * 30 / (Math.Sqrt(dx * dx + dy * dy) + .001);
                Shift(isles[free], .6 * pull * dx, .6 * pull * dy);
                Shift(isles[home], -.4 * pull * dx, -.4 * pull * dy);
            }
            if (faults == 0 && round > 8) break;
        }
        Straits = narrow.Count;
        return faults;

        void Shift(IsleDraft isle, double x, double y)
        {
            // At least one field in the main direction.
            if (Math.Abs(y) is > 8 and < 20) y = 21 * Math.Sign(y);
            if (Math.Abs(x) is > 8 and < 16) x = 17 * Math.Sign(x);
            MoveTo(isle, isle.Column * FieldWidth + 16 + x, isle.Row * FieldHeight + y);
        }
    }

    // Steps over water between every two islands, 99 if they are far apart.
    int[,] Gaps(List<IsleDraft> isles)
    {
        int count = isles.Count;
        var gaps = new int[count, count];
        for (int i = 0; i < count; i++) for (int k = 0; k < count; k++) gaps[i, k] = 99;
        var owner = new int[map.TileCount];
        var far = new int[map.TileCount];
        var open = new Queue<uint>();
        for (int n = 0; n < count; n++)
            for (int i = 0; i < isles[n].Land.Length; i++)
            {
                if (!isles[n].Land[i]) continue;
                uint p = At(isles[n], i);
                if (owner[p] != 0 && owner[p] != n + 1) Meet(owner[p] - 1, n, 0);
                owner[p] = n + 1;
                if (isles[n].Inland[i] == 1) open.Enqueue(p);
            }
        while (open.TryDequeue(out uint p))
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (owner[next] == 0)
                {
                    owner[next] = owner[p];
                    far[next] = far[p] + 1;
                    if (far[next] < 15) open.Enqueue(next);
                }
                // Fields of water in between.
                else if (owner[next] != owner[p]) Meet(owner[p] - 1, owner[next] - 1, far[p] + far[next]);
            }
        return gaps;

        void Meet(int a, int b, int water)
        {
            if (water < gaps[a, b]) gaps[a, b] = gaps[b, a] = water;
        }
    }

    // ---- Woods, rocks and ore ----

    void Furnish(IsleDraft isle, Random stream)
    {
        var ground = new List<uint>();
        var rock = new List<uint>();
        for (int i = 0; i < isle.Land.Length; i++)
        {
            if (!isle.Land[i]) continue;
            if (isle.Rock[i]) rock.Add(At(isle, i));
            else if (isle.Inland[i] >= 3) ground.Add(At(isle, i));
        }
        var kept = new HashSet<uint>();
        foreach (int calm in isle.Calm)
            for (uint i = 0; i < 37; i++) kept.Add(map.PositionAddSpirally(At(isle, calm), i));

        Ore(isle.Kind switch
        {
            IsleKind.Home => [(Map.Minerals.Coal, 42), (Map.Minerals.Iron, 27), (Map.Minerals.Stone, 16), (Map.Minerals.Gold, 5)],
            IsleKind.Middle => [(Map.Minerals.Gold, 34), (Map.Minerals.Coal, 24), (Map.Minerals.Iron, 20), (Map.Minerals.Stone, 8)],
            IsleKind.Gold => [(Map.Minerals.Gold, 62), (Map.Minerals.Stone, 12), (Map.Minerals.Coal, 12)],
            IsleKind.Coal => [(Map.Minerals.Coal, 66), (Map.Minerals.Iron, 20)],
            IsleKind.Forest => [(Map.Minerals.Stone, 60)],
            _ => Array.Empty<(Map.Minerals, int)>()
        });

        if (isle.Kind == IsleKind.Home) EvenWoods(isle, Offspring(stream), Grow);
        else Grow(stream);

        void Grow(Random stream)
        {
            int area = isle.Area;
            if (isle.Kind == IsleKind.Home)
            {
                // Wood and stone within reach of the castle, then the rest.
                uint castle = At(isle, isle.Castle);
                Group(area / 40, Map.Object.Tree0, 16, castle);
                Group(8, Map.Object.Stone0, 8, castle);
            }
            int trees = isle.Kind switch { IsleKind.Forest => area * 2 / 5, IsleKind.Meadow => area / 16, IsleKind.Home => area / 9, _ => area / 8 };
            int stones = isle.Kind switch { IsleKind.Home => area / 90, IsleKind.Meadow => 4, _ => area / 50 };
            int groups = isle.Kind == IsleKind.Forest ? 7 : 4;
            for (int i = 0; i < groups; i++)
                Group((trees + i) / groups, i % 3 == 2 ? Map.Object.Pine0 : Map.Object.Tree0, i % 3 == 0 ? 16 : 8, null);
            for (int i = 0; i < 2; i++) Group((stones + i) / 2, Map.Object.Stone0, 8, null);
            Group(3 + area / 300, Map.Object.Sandstone0, 2, null);
            Group(2 + area / 250, Map.Object.Stub, 1, null);

            void Group(int amount, Map.Object first, int kinds, uint? near)
            {
                uint centre = near is { } around ? map.PositionAddSpirally(around, 61 + (uint)stream.Next() % 60) : Any();
                for (int attempt = 0; amount > 0 && attempt < 1200; attempt++)
                {
                    // A wood that has no room left goes on somewhere else.
                    if (attempt % 150 == 149) centre = near is { } again ? map.PositionAddSpirally(again, 61 + (uint)stream.Next() % 60) : Any();
                    uint p = map.PositionAddSpirally(centre, (uint)stream.Next() % (amount > 30 ? 127u : first == Map.Object.Stone0 ? 37u : 61u));
                    int roll = stream.Next() % kinds;
                    if (kept.Contains(p) || tiles[p].Object != Map.Object.None || !HexagonTypesInRange(p, Map.Terrain.Grass1, Map.Terrain.Grass2)) continue;
                    // Nothing else blocks the way around a rock, as CleanUp demands.
                    if (Blocks((Map.Object)((int)first + roll)) && Enumerable.Range(0, 6).Any(d => Blocks(tiles[map.Move(p, (Direction)d)].Object))) continue;
                    tiles[p].Object = (Map.Object)((int)first + roll);
                    amount--;
                }
            }
            static bool Blocks(Map.Object thing) => Map.MapSpaceFromObject[(int)thing] >= Map.Space.Impassable;
            uint Any() => ground[stream.Next() % ground.Count];
        }

        void Ore((Map.Minerals Mineral, int Percent)[] seams)
        {
            if (rock.Count == 0) return;
            var inside = rock.ToHashSet();
            var seeds = new List<uint>();
            foreach (var (mineral, percent) in seams)
            {
                int amount = rock.Count * percent / 100, done = 0;
                while (done < amount)
                {
                    // Every seam begins as far from the others as it can.
                    uint seed = uint.MaxValue;
                    int distance = -1;
                    int turn = stream.Next() % rock.Count;
                    for (int i = 0; i < rock.Count; i++)
                    {
                        uint p = rock[(i + turn) % rock.Count];
                        if (tiles[p].Mineral != Map.Minerals.None) continue;
                        int near = seeds.Count == 0 ? 0 : seeds.Min(s => map.Distance(s, p));
                        if (near > distance) (distance, seed) = (near, p);
                    }
                    if (seed == uint.MaxValue) return;
                    seeds.Add(seed);
                    var open = new Queue<uint>([seed]);
                    Fill(seed);
                    while (open.TryDequeue(out uint p))
                        for (int d = 0; d < 6 && done < amount; d++)
                        {
                            uint next = map.Move(p, (Direction)d);
                            if (!inside.Contains(next) || tiles[next].Mineral != Map.Minerals.None) continue;
                            Fill(next);
                            open.Enqueue(next);
                        }

                    void Fill(uint p)
                    {
                        tiles[p].Mineral = mineral;
                        tiles[p].ResourceAmount = (3 * done < amount ? 13 : 3 * done < 2 * amount ? 10 : 7) + done % 3;
                        done++;
                    }
                }
            }
        }
    }

    // Bare rocks in the open water, too small for a house and never in a fairway.
    void ScatterReefs(Random stream)
    {
        const int free = 6;
        var far = new int[tiles.Length];
        var open = new Queue<uint>();
        var water = map.FindSea(Drowned);
        foreach (uint p in map.Geometry)
            if (!water[p]) { far[p] = 1; open.Enqueue(p); }
        Flood();
        int wanted = (int)map.Size - 1 + stream.Next() % (int)map.Size;
        uint level = tiles[0].Height;
        for (int attempt = 0; attempt < 60 * wanted && wanted > 0; attempt++)
        {
            uint centre = (uint)(((long)stream.Next() << 16 | (uint)stream.Next()) % map.TileCount);
            // Reefs lie near a coast, but ships pass on both sides.
            if (far[centre] is < free + 4 or > free + 8 || NearEdge(centre)) continue;
            var peaks = new List<uint> { centre };
            int size = 1 + stream.Next() % 4;
            for (int i = 1; i < size; i++)
            {
                uint next = map.Move(peaks[stream.Next() % peaks.Count], (Direction)(stream.Next() % 6));
                if (!peaks.Contains(next)) peaks.Add(next);
            }
            foreach (uint p in peaks)
            {
                bool inside = Enumerable.Range(0, 6).Count(d => peaks.Contains(map.Move(p, (Direction)d))) > 1;
                tiles[p].Height = level + (inside ? 4u : 3u) - (uint)(stream.Next() & 1);
                var rock = inside ? Map.Terrain.Tundra2 : Map.Terrain.Tundra1;
                uint up = map.MoveUpLeft(p);
                tiles[p].TypeUp = tiles[p].TypeDown = tiles[up].TypeUp = tiles[up].TypeDown = tiles[map.MoveLeft(p)].TypeDown = tiles[map.MoveUp(p)].TypeUp = rock;
            }
            foreach (uint p in peaks)
                for (uint i = 0; i < 19; i++)
                {
                    var tile = tiles[map.PositionAddSpirally(p, i)];
                    if (tile.TypeUp < Map.Terrain.Water3) tile.TypeUp = i < 7 ? Map.Terrain.Water3 : (Map.Terrain)Math.Max((int)tile.TypeUp, (int)Map.Terrain.Water2);
                    if (tile.TypeDown < Map.Terrain.Water3) tile.TypeDown = i < 7 ? Map.Terrain.Water3 : (Map.Terrain)Math.Max((int)tile.TypeDown, (int)Map.Terrain.Water2);
                    if (far[map.PositionAddSpirally(p, i)] > 1 && i < 7) { far[map.PositionAddSpirally(p, i)] = 1; open.Enqueue(map.PositionAddSpirally(p, i)); }
                }
            Flood();
            wanted--;
        }

        void Flood()
        {
            while (open.TryDequeue(out uint p))
                for (int d = 0; d < 6; d++)
                {
                    uint next = map.Move(p, (Direction)d);
                    if (far[next] != 0 && far[next] <= far[p] + 1) continue;
                    far[next] = far[p] + 1;
                    open.Enqueue(next);
                }
        }
        bool NearEdge(uint p)
        {
            int column = map.Geometry.ScreenColumn(p), row = (int)map.PositionRow(p);
            return Math.Min(column, (int)map.Columns - 1 - column) < 8 || Math.Min(row, (int)map.Rows - 1 - row) < 12;
        }
        bool Wet(uint p) => tiles[p].TypeUp <= Map.Terrain.Water3 && tiles[p].TypeDown <= Map.Terrain.Water3;
        bool Drowned(uint p) => Wet(p) && Wet(map.MoveUpLeft(p)) &&
            tiles[map.MoveLeft(p)].TypeDown <= Map.Terrain.Water3 && tiles[map.MoveUp(p)].TypeUp <= Map.Terrain.Water3;
    }

    void PlaceSpecial(List<IsleDraft> isles)
    {
        if (Special is not { } special) return;
        var isle = isles.Where(i => i.Seat < 0).ElementAt(special.FreeIsland);
        // The heart of the mountain, and nothing else of its kind anywhere.
        foreach (var tile in tiles)
            if (tile.Mineral == special.Mineral) (tile.Mineral, tile.ResourceAmount) = (Map.Minerals.None, 0);
        var inside = Steps(isle, i => !isle.Rock[i], _ => true);
        int heart = Enumerable.Range(0, inside.Length).Where(i => isle.Rock[i]).MaxBy(i => inside[i]);
        uint centre = At(isle, heart);
        int left = special.Tiles;
        for (uint i = 0; i < 61 && left > 0; i++)
        {
            uint p = map.PositionAddSpirally(centre, i);
            if (GetTypeUp(p) < Map.Terrain.Tundra0 && GetTypeDown(p) < Map.Terrain.Tundra0) continue;
            (tiles[p].Mineral, tiles[p].ResourceAmount) = (special.Mineral, special.Amount);
            left--;
        }
        specialPlaced = left == 0;
    }
}
