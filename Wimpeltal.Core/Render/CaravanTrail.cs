using System;
using System.Numerics;

namespace Wimpeltal.Render;

// Positions relative to From. Never interpolate projected screen endpoints:
// they can be a whole map apart when the procession crosses an edge.
internal static class CaravanTrail
{
    internal readonly record struct Walker(Vector2 Feet, Vector2 Heading, Direction Direction, uint Tile);
    internal readonly record struct Pair(Walker Leader, Walker Donkey, float Stride);
    const float Gap = .54f;

    static Direction DirectionOf(Map map, uint a, uint b) =>
        (map.DistanceX(a,b), map.DistanceY(a,b)) switch
        {
            (1, 0) => Direction.Right, (1, 1) => Direction.DownRight, (0, 1) => Direction.Down,
            (-1, 0) => Direction.Left, (-1, -1) => Direction.UpLeft, (0, -1) => Direction.Up,
            _ => Direction.None
        };

    static Vector2 Heading(Direction d)
    {
        float angle = MathF.Tau * (int)d / 6;
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }

    internal static Pair Project(Game game, uint previous, uint from, uint to, uint next,
        float progress, int completed)
    {
        var map = game.Map;
        var before = DirectionOf(map, previous, from);
        var now = DirectionOf(map, from, to);
        var after = DirectionOf(map, to, next);
        // Stand both travellers on the first legal edge until the animal
        // clears the post. The leader slows down instead of stretching the rein.
        float t = before == Direction.None ? Gap + (1 - Gap) * progress : progress;
        if (before == Direction.None && now == Direction.None)
        {
            var post = RoadCurve.Anchor(game, from);
            return new(new(post, Vector2.UnitX, Direction.None, from),
                new(post + new Vector2(-14,0), Vector2.UnitX, Direction.None, from), completed);
        }
        Vector2 Delta(uint a, uint b, Direction d) => default(RoadCurve).WalkTangent(d, 0,
            (int)map.GetHeight(b) - (int)map.GetHeight(a));
        Walker OnTrail(float distance)
        {
            bool trailing = distance < 0 || now == Direction.None;
            var d = trailing ? before : now;
            var origin = trailing ? previous : from;
            var destination = trailing ? from : to;
            float s = trailing ? 1 + distance : distance;
            var curve = RoadCurve.Between(game, origin, d);
            var feet = Delta(origin, destination, d) * distance + curve.Offset(s);
            // Inclines change the ground projection, not which way a head
            // turns. Aim a little ahead of the planted feet at each bend.
            var outgoing = trailing ? now : after;
            var heading = Heading(d);
            if (outgoing != Direction.None && outgoing != d && outgoing != d.Reverse() && s > .71f)
                heading = Vector2.Lerp(heading, Heading(outgoing), (s - .71f) * 2.4f);
            return new(feet, heading, d, destination);
        }
        var leader = OnTrail(t);
        var donkey = OnTrail(t - Gap);
        if (now != Direction.None && before == now.Reverse() && t < Gap)
        {
            // At the receiving flag they double back on the same link.
            // Pass one another in an arc, keeping both ends of the rein.
            var edge = Vector2.Normalize(Delta(from, to, now));
            var side = new Vector2(-edge.Y, edge.X) * (5.4f * MathF.Sin(MathF.PI * t / Gap));
            var area = new PassingGround(game, from, default);
            Vector2 Shift(Vector2 feet, Vector2 offset)
            {
                for (int i = 8; i >= 1; --i)
                {
                    var point = feet + offset * (i / 8f);
                    if (area.Allows(point)) return point;
                }
                return feet;
            }
            leader = leader with { Feet = Shift(leader.Feet, side) };
            donkey = donkey with { Feet = Shift(donkey.Feet, -side) };
        }
        return new(leader, donkey, completed + t);
    }
}
