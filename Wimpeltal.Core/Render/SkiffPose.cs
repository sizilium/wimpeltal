using System;
using System.Numerics;
using System.Collections.Generic;

namespace Wimpeltal.Render;

// Relative to the same waterline origin as the painted hull, in logical pixels.
internal readonly record struct SkiffPose(int SeatX, int SeatY, int HoldX, int HoldY)
{
    internal const int Width = 46, Height = 40, OriginY = Height - 16;
    // Ease the whole boat two pixels closer to the landing. The moored
    // hull uses integer coordinates, so round here for all three phases.
    internal static Vector2 Landing(Direction toWater) =>
        Vector2.Round(default(RoadCurve).WalkTangent(toWater, 0, 0) * (14f / 32));

    internal static Vector2 DockOffset(Direction heading, float remaining, bool arriving, bool departing)
    {
        float t = Math.Clamp(remaining, 0, 1);
        return Landing(heading) * ((departing ? t : 0) - (arriving ? 1 - t : 0));
    }

    // A landing shortens only the straight part at the flag. Advance on
    // the painted curve and reach the next bend with normal velocity.
    internal static (Vector2 Position, Vector2 Tangent) Sail(Game game, uint destination,
        Direction heading, float remaining)
    {
        var map = game.Map;
        var back = heading.Reverse();
        var path = RoadCurve.Waterway(game, destination, back);
        bool arriving = map.HasFlag(destination), departing = map.HasFlag(map.Move(destination, back));
        float t = Math.Clamp(remaining, 0, 1);
        var straight = default(RoadCurve).WalkTangent(heading, 0, 0);
        var position = -straight * t + DockOffset(heading, t, arriving, departing);
        if (path != default && (arriving || departing))
        {
            float dock = arriving ? 1 - t : t;
            position = -straight * t + DockOffset(heading, t, arriving, departing) * dock;
            t += (arriving ? 1 : -1) * (14f / 32) * dock * dock;
        }
        return (position + path.Offset(t), path.WalkTangent(heading, t, 0));
    }

    internal const int Moored = -5, RestHull = -4, CarriedHull = -3, SupportingArm = -2, Hull = -1, Strokes = 8;
    internal static uint Index(int direction, int frame) =>
        96000u + (uint)(direction * (Strokes - Moored) + frame - Moored);

    // Opposite headings share the same projected beam and end grain.
    internal const int CargoHeight = 20;
    internal static int CargoAxis(int view) => view % 3 * 2 + (view >= 6 ? 1 : 0);
    internal static uint Cargo(int good, int axis) => 96500u + (uint)(6 * good + axis);

    // Two loads sit along the forward benches. The half-turns use
    // the same stagger as the rower, including the two end-on views.
    internal (int X, int Y) CargoSeat(bool bow)
    {
        int dx = (int)MathF.Round(HoldX * .55f), dy = (int)MathF.Round(HoldY * .66f);
        return bow ? (HoldX + dx, HoldY + dy) : (HoldX - dx, HoldY - dy);
    }

    internal static SkiffPose At(int view)
    {
        float heading = (view % 6 + (view >= 6 ? .5f : 0)) * MathF.PI / 3;
        var (z, x) = MathF.SinCos(heading);
        // Stagger the two seats in the end-on views so the cargo stays visible.
        bool endOn = view is 7 or 10;
        return new(endOn ? -3 : (int)MathF.Round(-6 * x), (int)MathF.Round(-4 * z),
            endOn ? 3 : (int)MathF.Round(9 * x), (int)MathF.Round(6 * z));
    }
}

// Boats have their own waterline. Cargo, rider, oars and rower all read
// the same displacement. A walker on the bridge cannot steer the boat.
internal sealed class SkiffLanes
{
    readonly record struct Boat(uint Id, Vector2 Centre, Vector2 Heading, float Mobility);
    static readonly Vector2 projection = new(1, .72f);
    readonly List<Boat> fleet = new();
    readonly Dictionary<uint, Vector2> shifts = new();
    Dictionary<(uint, uint), Vector2> previous = new(), current = new();

    internal void Clear()
    {
        (previous, current) = (current, previous);
        current.Clear();
        fleet.Clear();
        shifts.Clear();
    }

    internal void Add(uint id, Vector2 feet, Direction heading, float mobility, Vector2 tangent = default)
    {
        var axis = (tangent == default ? default(RoadCurve).WalkTangent(heading, 0, 0) : tangent) / projection;
        fleet.Add(new(id, feet / projection, Vector2.Normalize(axis), mobility));
    }

    internal Vector2 Offset(uint id) => shifts.Count == 0 ? default : shifts.GetValueOrDefault(id);

    internal void Resolve()
    {
        for (int i = 1; i < fleet.Count; i++)
        for (int j = 0; j < i; j++)
        {
            var a = fleet[i];
            var b = fleet[j];
            if (a.Id > b.Id) (a,b) = (b,a);
            var delta = b.Centre - a.Centre;
            float distance = delta.Length();
            if (distance >= 60 || a.Mobility + b.Mobility <= 0) continue;
            var pair = (a.Id, b.Id);
            // Keep the side during a head-on swap, even while one waits.
            if (!previous.TryGetValue(pair, out var normal) || a.Mobility == 0 || b.Mobility == 0)
            {
                // A moored hull has no velocity. Its painted heading must
                // never steer the crossing boat towards its berth.
                var axis = a.Mobility == 0 ? -b.Heading : b.Mobility == 0 ? a.Heading : a.Heading - b.Heading;
                if (axis.LengthSquared() < .25f)
                {
                    if (distance >= 30) continue;
                    axis = a.Heading;
                }
                axis = Vector2.Normalize(axis);
                normal = new Vector2(axis.Y, -axis.X);
                float lateral = Vector2.Dot(normal, delta);
                if (MathF.Abs(lateral) >= 24) continue;
                if (lateral > 1) normal = -normal;
            }
            current[pair] = normal;
            float t = Math.Clamp((60 - distance) / 38, 0, 1);
            float width = Math.Clamp(23 + Vector2.Dot(normal, delta), 0, 24) * (t * t * (3 - 2 * t));
            var displacement = normal * projection * width / (a.Mobility + b.Mobility);
            Shift(a, displacement);
            Shift(b, -displacement);
        }
    }

    void Shift(Boat boat, Vector2 delta)
    {
        delta *= boat.Mobility;
        if (delta.LengthSquared() > Offset(boat.Id).LengthSquared()) shifts[boat.Id] = delta;
    }
}
