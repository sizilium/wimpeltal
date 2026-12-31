using System;
using System.Numerics;

namespace Wimpeltal.Render;

internal readonly record struct TreeBypass(Vector2 Arrival, Vector2 Departure)
{
    // Choose once per tile, irrespective of approach, turn, pause or reload.
    // The front of the trunk is preferable unless it faces water or a wall.
    internal static Vector2 Anchor(Game game, uint tile)
    {
        if (game.Map.GetObject(tile) is < Map.Object.Tree0 or > Map.Object.Palm3) return default;
        var ground = new PassingGround(game, tile, default);
        ReadOnlySpan<Vector2> sides = [new(0, 6), new(0, -6), new(5, 3), new(-5, 3), new(5, -3), new(-5, -3)];
        if (!RoadCurve.OnBank(game.Map, tile) && ground.Allows(sides[0])) return sides[0];
        // Prefer the middle of the dry sector. Choosing the first legal
        // point at the bank could still bow a shore-parallel step into water.
        Vector2 first = default, inland = default;
        foreach (var side in sides)
        {
            if (!ground.Allows(side)) continue;
            if (first == default) first = side;
            inland += side;
        }
        if (inland != default)
        {
            var centre = Vector2.Normalize(inland) * 6;
            if (ground.Allows(centre)) return centre;
        }
        return first;
    }

    internal static TreeBypass For(Game game, Serf worker, Direction direction)
    {
        if (worker.SerfState is not (Serf.State.FreeWalking or Serf.State.StoneCutterFreeWalking
            or Serf.State.KnightFreeWalking)) return default;
        uint tile = worker.Position;
        // The first axe stroke starts at the tree itself. All other trees
        // on the lumberjack's way out and back are ordinary obstacles.
        bool logging = worker.SerfType == Serf.Type.Lumberjack && worker.FreeWalkingNegDistance1 != -128
            && worker.AtFreeWalkTarget && game.Map.GetObject(tile) is >= Map.Object.Tree0 and <= Map.Object.Pine7;
        // Continue from the planting stance instead of stepping back onto
        // the sapling on the first frame of the walk home.
        Vector2 Foot(uint spot) => worker.SerfType == Serf.Type.Forester &&
            game.Map.GetObject(spot) is Map.Object.NewTree or Map.Object.NewPine
            ? new(PlantingPose.StanceX, 0) : Anchor(game, spot);
        return new(logging ? default : Foot(tile),
            direction == Direction.None ? default : Foot(game.Map.Move(tile, direction.Reverse())));
    }

    // Hermite corrections to the existing stride. At the trunk both edges
    // meet tangentially. At the far end neither position nor heading changes.
    internal (Vector2 Offset, Vector2 Tangent) At(float remaining, Vector2 delta)
    {
        var a = Arc(Arrival, -delta, remaining);
        var b = Arc(Departure, delta, 1 - remaining);
        return (a.Offset + b.Offset, b.Tangent - a.Tangent);
    }

    internal static (Vector2 Offset, Vector2 Tangent) Quarry(Vector2 side, bool returning, float remaining, Vector2 delta)
    {
        // On a foreshortened slope the rock can be only five pixels away.
        // Use the entire shortened approach, reversed when carrying the stone.
        var arc = Arc(side, returning ? -delta : delta, returning ? remaining : 1 - remaining, 1);
        return (arc.Offset, returning ? -arc.Tangent : arc.Tangent);
    }

    static (Vector2 Offset, Vector2 Tangent) Arc(Vector2 side, Vector2 outward, float distance, float span = .7f)
    {
        if (side == default || distance >= span) return default;
        float t = Math.Max(0, distance) / span, u = 1 - t;
        var tangent = Vector2.Normalize(new Vector2(side.Y, -side.X));
        // A diagonal bank may force the first steps almost directly back
        // around the trunk. Give the outer bend a little extra width.
        float speed = side.X == 0 ? 28 : 36;
        if (span == 1) speed = Math.Min(speed, 2 * outward.Length());
        var change = tangent * MathF.CopySign(speed, Vector2.Dot(tangent, outward)) - outward;
        return (u * u * ((1 + 2 * t) * side + span * t * change),
                u * ((1 - 3 * t) * change - 6 * t / span * side));
    }
}
