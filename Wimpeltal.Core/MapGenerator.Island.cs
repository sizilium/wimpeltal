using System;
using System.Collections.Generic;

namespace Wimpeltal;

// Turns the endless landscape into one island in the sea. Only plain
// arithmetic and square roots, which are exact on every device.
internal partial class ClassicMapGenerator
{
    const int Unreachable = 3;
    // Sea between the land and the edge of the map, in pixels of the picture.
    const double SeaX = 6.5 * 32, SeaY = 9.5 * 20;
    // Steps of dry ground between the sea and the first lake.
    const int Strand = 7;
    bool[] sea;

    void ShapeIsland()
    {
        // Independent of the rolls for terrain, objects, rivers and players.
        var stream = random ^ new Random(0x6973, 0x6c61, 0x6e64);
        if ((stream.State[1] | stream.State[2]) == 0) stream.State[2] = 1;
        for (int i = 0; i < 3; i++) stream.Next();
        var bays = new Noise(stream);
        var inlets = new Noise(stream);
        var ripples = new Noise(stream);
        var coves = new Noise(stream);
        var shores = new Noise(stream);

        double width = map.Columns * 32, height = map.Rows * 20;
        double halfX = width / 2 - SeaX, halfY = height / 2 - SeaY;
        double reach = Math.Min(halfX, halfY), radius = .7 * reach;
        // A few deep bays as wide as the island allows, more small ones and coves.
        double bayWidth = .62 * reach, inletWidth = Math.Min(430, .5 * reach);
        sea = new bool[map.TileCount];
        var inside = new double[map.TileCount];
        var cuts = new double[map.TileCount];
        foreach (uint p in map.Geometry)
        {
            var (x, y) = Place(p);
            // Distance to the shore of a rounded rectangle, and the bays cut into it.
            double qx = Math.Abs(x - width / 2) - halfX + radius, qy = Math.Abs(y - height / 2) - halfY + radius;
            double outX = Math.Max(qx, 0), outY = Math.Max(qy, 0);
            inside[p] = radius - Math.Sqrt(outX * outX + outY * outY) - Math.Min(Math.Max(qx, qy), 0);
            cuts[p] = .85 * reach * Cut(bays.At(x / bayWidth, y / bayWidth)) +
                .5 * inletWidth * Cut(inlets.At(x / inletWidth, y / inletWidth)) +
                95 * ripples.At(x / 290, y / 290) + 60 * coves.At(x / 125, y / 125);
            if (World != null) ShapeCoast(p, reach, ref inside[p], ref cuts[p]);
        }

        // Every island of a size offers the same room, however deep its bays are.
        int wanted = (int)(.72 * (2 * halfX / 32) * (2 * halfY / 20));
        double depth = 0;
        for (double step = 2; step > .002; step /= 2)
        {
            int count = 0;
            for (int i = 0; i < inside.Length; i++)
                if (inside[i] > (depth + step) * cuts[i]) count++;
            if (count >= wanted) depth += step;
        }

        // Only what the edge can reach is sea. A hollow inland stays as it was.
        var open = new Queue<uint>([0u]);
        sea[0] = true;
        while (open.TryDequeue(out uint p))
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (sea[next] || inside[next] > depth * cuts[next]) continue;
                sea[next] = true;
                open.Enqueue(next);
            }
        if (World != null) CloseNooks();

        foreach (uint p in map.Geometry)
        {
            var (x, y) = Place(p);
            double land = (inside[p] - depth * cuts[p]) / 32; // tiles
            var tile = tiles[p];
            if (sea[p])
            {
                tile.Height = 10;
                continue;
            }
            if (land <= 0) continue;
            // Flat beaches at one place, the hills close behind the shore at another.
            double slope = 2.5 + 7 * shores.At(x / 300, y / 300);
            double share = Math.Min(1, land / slope);
            share = share * share * (3 - 2 * share);
            double low = waterLevel + 3 + 5 * Math.Min(land, 3);
            tile.Height = (uint)(low + (tile.Height - low) * share);
        }

        LevelShore();

        (double X, double Y) Place(uint p) =>
            (map.Geometry.ScreenColumn(p) * 32 + 16 - map.PositionRow(p) % 2 * 16, map.PositionRow(p) * 20);
    }

    void LevelShore()
    {
        // The shore itself lies at water level. From there the land may rise by
        // as much as between any two tiles, so that levelling keeps the shore.
        Array.Clear(tags);
        var steps = new Queue<uint>();
        foreach (uint p in map.Geometry)
            if (sea[p]) steps.Enqueue(p);
        while (steps.TryDequeue(out uint p))
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (sea[next] || tags[next] != 0) continue;
                tags[next] = sea[p] ? 1 : tags[p] + 1;
                if (tags[next] is > 1 and <= Strand) tiles[next].Height = Math.Max(tiles[next].Height, waterLevel + 12);
                tiles[next].Height = Math.Min(tiles[next].Height, waterLevel + 30 * (uint)(tags[next] - 1));
                steps.Enqueue(next);
            }
    }

    // Most of the shore stays where it is. Only the highest values cut deep.
    static double Cut(double value)
    {
        double part = Math.Max(0, value - .42) / .58;
        return part * part;
    }

    // The codes of CreateWaterBodies: 253 is water, 252 its shore. Lakes of
    // the island cannot grow into either of them.
    void MarkSea()
    {
        foreach (uint p in map.Geometry)
        {
            if (!sea[p]) continue;
            tiles[p].Height = 253;
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (!sea[next]) tiles[next].Height = 252;
            }
        }
    }

    // Reeds grow in lakes, not in the open sea.
    void ClearSea()
    {
        Array.Clear(tags);
        var open = new Queue<uint>([0u]);
        tags[0] = 1;
        while (open.TryDequeue(out uint p))
        {
            tiles[p].Object = Map.Object.None;
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (tags[next] != 0 || !IsInWater(next)) continue;
                tags[next] = 1;
                open.Enqueue(next);
            }
        }
    }

    // Smooth values from 0 to 1 over the picture.
    sealed class Noise
    {
        readonly double[] values = new double[64 * 64];

        internal Noise(Random stream)
        {
            for (int i = 0; i < values.Length; i++) values[i] = stream.Next() / 65535.0;
        }

        internal double At(double x, double y)
        {
            int column = (int)x, row = (int)y;
            double u = Ease(x - column), v = Ease(y - row);
            double top = Value(column, row) * (1 - u) + Value(column + 1, row) * u;
            double bottom = Value(column, row + 1) * (1 - u) + Value(column + 1, row + 1) * u;
            return top * (1 - v) + bottom * v;
        }

        double Value(int column, int row) => values[(row & 63) * 64 + (column & 63)];
        static double Ease(double t) => t * t * (3 - 2 * t);
    }
}
