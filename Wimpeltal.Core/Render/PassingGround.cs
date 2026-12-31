using System;
using System.Numerics;

namespace Wimpeltal.Render;

// The six terrain wedges around the stopping point. Use the same projected
// ground as the road, including height steps and wrapped neighbours.
internal readonly struct PassingGround
{
    readonly Game game;
    readonly uint tile;
    readonly Vector2 origin;
    readonly int wet, buildings, trunks, rocks;
    internal const float TrunkRadius = 3.5f;

    public PassingGround(Game game, uint tile, Vector2 origin, bool avoidRocks = false)
    {
        this.game = game;
        this.tile = tile;
        this.origin = origin;
        var map = game.Map;
        var back = map.MoveUpLeft(tile);
        if (!map.IsInWater(tile))
        {
            if (map.TypeDown(tile) <= Map.Terrain.Water3) wet |= 1;
            if (map.TypeUp(tile) <= Map.Terrain.Water3) wet |= 2;
            if (map.TypeDown(map.MoveLeft(tile)) <= Map.Terrain.Water3) wet |= 4;
            if (map.TypeUp(back) <= Map.Terrain.Water3) wet |= 8;
            if (map.TypeDown(back) <= Map.Terrain.Water3) wet |= 16;
            if (map.TypeUp(map.MoveUp(tile)) <= Map.Terrain.Water3) wet |= 32;
        }
        for (int i = 0; i <= 6; i++)
        {
            uint near = i == 6 ? tile : map.Move(tile, (Direction)i);
            if (map.GetObject(near) is >= Map.Object.Tree0 and <= Map.Object.Palm3) trunks |= 1 << i;
            else if (i < 6 && map.HasBuilding(near)) buildings |= 1 << i;
            else if (avoidRocks && i < 6 && Map.IsRock(map.GetObject(near))) rocks |= 1 << i;
        }
    }

    public bool Restricted => (wet | buildings | trunks | rocks) != 0;

    Vector2 Arm(Direction d)
    {
        var map = game.Map;
        int rise = (int)map.GetHeight(map.Move(tile, d)) - (int)map.GetHeight(tile);
        return default(RoadCurve).WalkTangent(d, 0, rise);
    }

    static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    // The final blend with the last frame can clip a shore even when the
    // chosen side is clear. First trim the shift, then slide around the post.
    public Vector2 Constrain(Vector2 feet, Vector2 shift, Vector2 centre, float radius)
    {
        float minGap = radius * radius;
        for (int i = 7; i >= 0; --i)
        {
            var reduced = shift * (i / 8f);
            if (Vector2.DistanceSquared(feet + reduced, centre) >= minGap && Allows(feet + reduced))
                return reduced;
        }
        var radial = feet + shift - centre;
        radial = radial == default ? Vector2.UnitX * radius : Vector2.Normalize(radial) * radius;
        var tangent = new Vector2(-radial.Y, radial.X);
        for (int i = 1; i <= 16; i++)
        {
            float angle = i * (MathF.PI / 16);
            var middle = centre + radial * MathF.Cos(angle);
            var step = tangent * MathF.Sin(angle);
            if (Allows(middle + step)) return middle + step - feet;
            if (Allows(middle - step)) return middle - step - feet;
        }
        return default;
    }

    // A chord between two legal targets can cross a bank or a foundation.
    // Slide along the boundary within this frame's stride, never snap back.
    public Vector2 Slide(Vector2 feet, Vector2 from, Vector2 step, float stride)
    {
        if (stride == 0) return from;
        Vector2 forward = step - from;
        if (forward == default) return step;
        Vector2 normal = new(-forward.Y, forward.X);
        for (int i = 1; i <= 4; ++i)
        {
            float angle = i * (MathF.PI / 8);
            Vector2 mid = from + forward * MathF.Cos(angle);
            Vector2 side = normal * MathF.Sin(angle);
            if (Allows(feet + mid + side)) return mid + side;
            if (Allows(feet + mid - side)) return mid - side;
        }
        return Allows(feet + from) ? from : step;
    }

    // Place both boots inside a land triangle. The old sideways offset from
    // the boat heading failed at curved shores and on narrow headlands.
    public (int X, int Y) PassengerFeet(int place)
    {
        // Near the flag first, then farther along either side of each dry
        // triangle. Keep the central road node free for other travellers.
        ReadOnlySpan<(float A, float B)> slots = [(.2f,.2f),(.55f,.2f),(.2f,.55f),(.4f,.4f)];
        Span<Vector2> taken = stackalloc Vector2[24];
        int count = 0;
        for (int spacing = 8; spacing >= 4; spacing -= 2)
        foreach (var (u,v) in slots)
        for (int i = 0; i < 6; i++)
        {
            if ((wet & (1 << i)) != 0) continue;
            var d = (Direction)i;
            var a = Arm(d);
            var b = Arm(d.Turn(1));
            var p = a * u + b * v;
            p = new Vector2(MathF.Round(p.X), MathF.Round(p.Y));
            if (p.LengthSquared() < 36 || Cross(a,p) <= 0 || Cross(p,b) <= 0 ||
                Cross(b-a,p-a) <= 0) continue;
            int j = 0;
            while (j < count && Vector2.DistanceSquared(taken[j],p) >= spacing * spacing) ++j;
            if (j != count || !Allows(origin+p) ||
                !Allows(origin+p+new Vector2(-2,-2)) || !Allows(origin+p+new Vector2(2,-2)) ||
                !Allows(origin+p+new Vector2(-2,2)) || !Allows(origin+p+new Vector2(2,2))) continue;
            if (count == place) return ((int)p.X, (int)p.Y);
            taken[count++] = p;
        }
        // Never extend an overflowing line blindly across the next inlet.
        if (count == 0) return default;
        var shared = taken[place % count];
        return ((int)shared.X, (int)shared.Y);
    }

    public bool Allows(Vector2 feet)
    {
        var point = feet - origin;
        for (uint mask = (uint)rocks; mask != 0; mask &= mask - 1)
            if (Vector2.DistanceSquared(point, Arm((Direction)BitOperations.TrailingZeroCount(mask))) < 100) return false;
        for (uint mask = (uint)trunks; mask != 0; mask &= mask - 1)
        {
            int i = BitOperations.TrailingZeroCount(mask);
            var trunk = i == 6 ? Vector2.Zero : Arm((Direction)i);
            if (Vector2.DistanceSquared(point, trunk) < TrunkRadius * TrunkRadius) return false;
        }
        for (uint mask = (uint)wet; mask != 0; mask &= mask - 1)
        {
            var d = (Direction)BitOperations.TrailingZeroCount(mask);
            var a = Arm(d);
            var b = Arm(d.Turn(1));
            // A shoreline is walkable. A seam between two water faces isn't.
            float left = Cross(a, point), right = Cross(point, b);
            if (left < -.001f || right < -.001f || Cross(b - a, point - a) < 0) continue;
            if (left > .001f && right > .001f) return false;
            if (point != default && (left <= .001f && (wet & (1 << (int)d.Turn(5))) != 0 ||
                right <= .001f && (wet & (1 << (int)d.Turn(1))) != 0)) return false;
        }
        for (uint mask = (uint)buildings; mask != 0; mask &= mask - 1)
        {
            var d = (Direction)BitOperations.TrailingZeroCount(mask);
            var site = game.GetBuildingAtPosition(game.Map.Move(tile, d));
            if (site == null) continue;
            var type = site.BuildingType;
            var local = point - Arm(d) - new Vector2(RoadCurve.FoundationX(type), RoadCurve.FoundationY(site));
            // The sloping right wall runs beyond the gate's clearance
            // ellipse. Let the outside walker yield during an encounter.
            if (type == Building.Type.Castle && local.X > 20 && local.Y is >= -16 and <= 8 &&
                local.X < MathF.Min(44, 37 - local.Y)) return false;
            // Test the foundation, not the roof. Allow the road to pass
            // the front corners and keep the larger side of an offset gate.
            float width = 16 + RoadCurve.Clearance(type, local.X >= 0);
            float depth = 9 + Math.Min(6, RoadCurve.Clearance(type, true) * .3f);
            if ((local / new Vector2(width, depth)).LengthSquared() < 1) return false;
        }
        return true;
    }
}
