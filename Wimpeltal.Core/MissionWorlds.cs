using System;
using System.Collections.Generic;

namespace Wimpeltal;

// A place in percent of the picture of the map, from the upper left.
internal readonly record struct Spot(double X, double Y)
{
    public static implicit operator Spot((double X, double Y) at) => new(at.X, at.Y);
}

internal enum FeatureKind { Ground, Ridge, River, Bay, Forest, Bare, Desert, Rocks, Ore }

// One edit of a mission world. Radii are in percent of the picture as well.
internal sealed record Feature(FeatureKind Kind, Spot At, double RadiusX, double RadiusY, double Level = 0, double Rough = 0)
{
    internal Spot[] Path { get; init; }
    internal double Soft { get; init; } = .45;
    internal RiverEnd Ends { get; init; }
}

// A river springs at its last point and flows into the lake or sea at its first.
// Pools starts and ends in a pool. A loop runs once around the endless world.
internal enum RiverEnd { Spring, Pools, LoopDown, LoopRight }

/// <summary>
/// The world of one campaign mission: kind, size, start sites and the edits that
/// give it its character. The features shape the relief of the seed, everything
/// else follows from the ordinary map generator (MapGenerator.Missions.cs).
/// Saves hold the finished map. Only the rivers are traced again on loading, so
/// the seed may change later, the rivers and the kind of a published world not.
/// </summary>
internal sealed partial record MissionWorld(string Seed, uint Size, bool Island)
{
    // Mean height of the land and how much of the rolled relief is kept. Water
    // lies below 20, mines begin at about 150 and snow at 195.
    internal double Base { get; init; } = 70;
    internal double Relief { get; init; } = .3;
    // How high the hills on the meadows are (MapGenerator.MissionHills.cs). At 0 the
    // world is the one of rule 72.
    internal double Hilly { get; init; }
    // Share of the ordinary trees that stay.
    internal double Trees { get; init; } = 1;
    // Steps from a river to the end of its valley, and of level ground around a castle.
    internal double Valley { get; init; } = 7;
    internal double Home { get; init; } = 10;
    // The castles already stand when the mission begins.
    internal bool Founded { get; init; }
    // The human first, then the rivals in their order.
    internal Spot[] Starts { get; init; }
    internal Feature[] Features { get; init; } = [];

    internal static MissionWorld For(int level) => level >= 0 && level < worlds.Length ? worlds[level] : null;

    // Every world is square or nearly so. Ordinary lakes may grow to the full size.
    internal LandscapeParameters Landscape => new(ClassicMapGenerator.DefaultWaterLevel, 30, ClassicMapGenerator.DefaultTerrainSpikyness)
        { TerrainV41 = true, RichStone = true, Rivers = RiverAmount.None };

    internal uint Tile(Map map, Spot at)
    {
        double y = map.Rows * at.Y / 100;
        int row = (int)Math.Floor(y);
        return map.WrappedPosition((int)Math.Floor(map.Columns * at.X / 100 + row / 2.0), row);
    }

    // Shortest way in pixels from a spot to a tile. One map height further down
    // the same tile lies half as many tiles further left.
    internal (double X, double Y) Offset(Map map, uint p, Spot from)
    {
        double width = map.Columns * 32, height = map.Rows * 20, lean = map.Rows * 16;
        uint row = map.PositionRow(p);
        double dx = map.Geometry.ScreenColumn(p) * 32 - row % 2 * 16 - from.X * width / 100;
        double dy = row * 20 - from.Y * height / 100;
        if (Island) return (dx, dy);
        double bestX = 0, bestY = 0, best = double.MaxValue;
        for (int turn = -1; turn <= 1; turn++)
        {
            double y = dy + turn * height, x = dx - turn * lean;
            while (x > width / 2) x -= width;
            while (x < -width / 2) x += width;
            if (x * x + y * y >= best) continue;
            (bestX, bestY, best) = (x, y, x * x + y * y);
        }
        return (bestX, bestY);
    }

    /// <summary>Every river cell from mouth to spring, without looking at the terrain.</summary>
    internal List<uint>[] TraceRivers(Map map)
    {
        var rivers = new List<List<uint>>();
        foreach (var feature in Features)
            if (feature.Kind == FeatureKind.River) rivers.Add(Trace(map, feature, (ushort)rivers.Count));
        return rivers.ToArray();
    }

    internal uint[] River(Map map)
    {
        var channel = new List<uint>();
        foreach (var river in TraceRivers(map)) channel.AddRange(river);
        return channel.Count == 0 ? [] : new List<uint>(new HashSet<uint>(channel)).ToArray();
    }

    static List<uint> Trace(Map map, Feature feature, ushort index)
    {
        var bends = new Random(0x666c, (ushort)(0x7573 + feature.Path.Length), (ushort)(0x7331 + 77 * index));
        int columns = (int)map.Columns, rows = (int)map.Rows;
        var seen = new HashSet<uint>();
        var channel = new List<uint>();
        var (column, row) = Cell(feature.Path[0]);
        var start = (column, row);
        Add();
        for (int i = 1; i < feature.Path.Length; i++) Go(Cell(feature.Path[i]));
        if (feature.Ends == RiverEnd.LoopRight) Go((start.column + columns, start.row));
        if (feature.Ends == RiverEnd.LoopDown)
        {
            // The same tile one map further down, at the nearest turn of the columns.
            int end = start.column, lean = column - (row >> 1) + ((start.row + rows) >> 1);
            while (end < lean - columns / 2) end += columns;
            while (end > lean + columns / 2) end -= columns;
            Go((end, start.row + rows));
        }
        if (feature.Ends is RiverEnd.Spring or RiverEnd.Pools) Pool(channel[^1]);
        if (feature.Ends == RiverEnd.Pools) Pool(channel[0]);
        return channel;

        (int Column, int Row) Cell(Spot at)
        {
            int y = (int)Math.Floor(rows * at.Y / 100);
            return ((int)Math.Floor(columns * at.X / 100) + (y >> 1), y);
        }

        void Add()
        {
            uint p = map.WrappedPosition(column, row);
            if (seen.Add(p)) channel.Add(p);
        }

        void Pool(uint centre)
        {
            for (int d = 0; d < 6; d++)
            {
                uint p = map.Move(centre, (Direction)d);
                if (seen.Add(p)) channel.Add(p);
            }
        }

        // Straight reaches of two or three steps leave room for bridges. The aim
        // swings slowly from side to side, which makes the course wind.
        void Go((int Column, int Row) target)
        {
            double swing = 0;
            while (column != target.Column || row != target.Row)
            {
                double left = Left(0, 0);
                int reach = left > 200 ? 2 + bends.Next() % 2 : 1;
                swing = .6 * swing + (bends.Next() / 65536.0 - .5) * 1.5;
                double ahead = reach == 1 ? 0 : swing * .9;
                double wayY = (target.Row - row) * 20, wayX = (target.Column - column) * 32 - wayY * .8;
                double aimX = wayX - ahead * wayY, aimY = wayY + ahead * wayX;
                int best = 0;
                double furthest = double.MinValue;
                for (int d = 0; d < 6; d++)
                {
                    var (dx, dy) = Step(d);
                    double alongX = dx * 32 - dy * 16, alongY = dy * 20;
                    double gain = (alongX * aimX + alongY * aimY) / Math.Sqrt(alongX * alongX + alongY * alongY);
                    if (gain > furthest) (best, furthest) = (d, gain);
                }
                if (reach == 1)
                {
                    double shortest = double.MaxValue;
                    for (int d = 0; d < 6; d++)
                    {
                        var (dx, dy) = Step(d);
                        if (Left(dx, dy) < shortest) (best, shortest) = (d, Left(dx, dy));
                    }
                }
                var (x, y) = Step(best);
                for (int i = 0; i < reach; i++)
                {
                    column += x;
                    row += y;
                    Add();
                }
            }

            double Left(int dx, int dy)
            {
                double y = (target.Row - row - dy) * 20, x = (target.Column - column - dx) * 32 - y * .8;
                return Math.Sqrt(x * x + y * y);
            }
        }

        // Directions of the map: right, down right, down, left, up left, up.
        static (int X, int Y) Step(int d) => d switch
        { 0 => (1, 0), 1 => (1, 1), 2 => (0, 1), 3 => (-1, 0), 4 => (-1, -1), _ => (0, -1) };
    }

    // The vocabulary of the worlds below. Later features win over earlier ones.
    static Feature Ground(double x, double y, double rx, double ry, double level, double rough) => new(FeatureKind.Ground, (x, y), rx, ry, level, rough);
    static Feature Meadow(double x, double y, double rx, double ry, double level = 80) => Ground(x, y, rx, ry, level, .3);
    static Feature Hills(double x, double y, double rx, double ry, double level = 128) => Ground(x, y, rx, ry, level, .6);
    static Feature Mountain(double x, double y, double rx, double ry, double level = 196) => Ground(x, y, 1.2 * rx, 1.2 * ry, level, .5) with { Soft = .32 };
    static Feature Lake(double x, double y, double rx, double ry) => Ground(x, y, rx, ry, -40, .3) with { Soft = .4 };
    static Feature Ridge(double width, double level, params Spot[] path) => new(FeatureKind.Ridge, path[0], width, width, level + 10, .45) { Path = path };
    // A deep bay of the sea, from the shore to its head.
    static Feature Bay(double width, params Spot[] path) => new(FeatureKind.Bay, path[0], width, width) { Path = path };
    static Feature River(RiverEnd ends, params Spot[] path) => new(FeatureKind.River, path[0], 0, 0) { Path = path, Ends = ends };
    static Feature Forest(double x, double y, double rx, double ry, double density = .55, double pines = .4) => new(FeatureKind.Forest, (x, y), rx, ry, density, pines);
    static Feature Bare(double x, double y, double rx, double ry, double share = .9) => new(FeatureKind.Bare, (x, y), rx, ry, share);
    static Feature Desert(double x, double y, double rx, double ry) => new(FeatureKind.Desert, (x, y), rx, ry);
    static Feature Rocks(double x, double y, double radius, int count) => new(FeatureKind.Rocks, (x, y), radius, radius, count);
    static Feature Ore(double x, double y, Map.Minerals mineral) => new(FeatureKind.Ore, (x, y), 0, 0, (int)mineral);

    // A closed ring of sixteen points. Gaps are laid over it afterwards.
    static Feature Ring(double x, double y, double rx, double ry, double width, double level)
    {
        double[] cos = [1, .92388, .70711, .38268, 0, -.38268, -.70711, -.92388, -1, -.92388, -.70711, -.38268, 0, .38268, .70711, .92388, 1];
        var path = new Spot[17];
        for (int i = 0; i < path.Length; i++) path[i] = (x + rx * cos[i], y + ry * cos[(i + 12) % 16]);
        return Ridge(width, level, path);
    }
}
