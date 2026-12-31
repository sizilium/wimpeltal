using System;
using System.Numerics;

namespace Wimpeltal.Render;

// Boots relative to the destination tile. Simulation never claims a road slot.
internal readonly record struct ArcherStride(Vector2 Feet, Vector2 Tangent, Direction Direction)
{
    static Vector2 Anchor(Game game, uint tile)
    {
        if (!game.Map.HasFlag(tile)) return TreeBypass.Anchor(game,tile);
        var ground = new PassingGround(game,tile,default);
        ReadOnlySpan<Vector2> sides = [new(-5,4),new(5,4),new(0,6),new(-6,0),new(6,0),new(0,-6)];
        var flag = RoadCurve.Anchor(game,tile);
        foreach (var side in sides) if (ground.Allows(flag+side)) return flag+side;
        return flag;
    }

    internal static ArcherStride At(Game game, uint from, uint to, float progress)
    {
        var map = game.Map;
        var arrival = Anchor(game,to);
        if (from == to || progress >= 1) return new(arrival,default,Direction.None);
        foreach (var d in DirectionCycleCW.CreateDefault())
        {
            if (map.Move(from,d) != to) continue;
            var delta = default(RoadCurve).WalkTangent(d,0,(int)map.GetHeight(to)-(int)map.GetHeight(from));
            if (map.HasBuilding(from) || map.HasBuilding(to))
            {
                bool leaving = map.HasBuilding(from);
                var site = game.GetBuildingAtPosition(leaving ? from : to);
                var door = RoadCurve.Entrance(site);
                var threshold = new Vector2(door.X,door.Y);
                var start = (leaving ? threshold : Anchor(game,from)) - delta;
                var end = leaving ? arrival : threshold;
                return new(Vector2.Lerp(start,end,progress),end-start,d);
            }
            float remaining = 1-progress;
            var curve = new TreeBypass(arrival,Anchor(game,from)).At(remaining,delta);
            return new(-delta*remaining + curve.Offset,delta+curve.Tangent,d);
        }
        return new(arrival,default,Direction.None);
    }

    internal static Vector2 Clear(Game game, uint tile, Vector2 feet)
    {
        // Check the adjacent stone silhouettes as well as trunks, water and walls.
        var ground = new PassingGround(game,tile,default);
        Vector2 stone = default;
        float nearest = 81;
        foreach (var d in DirectionCycleCW.CreateDefault())
        {
            uint next = game.Map.Move(tile,d);
            if (!Map.IsRock(game.Map.GetObject(next))) continue;
            var centre = default(RoadCurve).WalkTangent(d,0,(int)game.Map.GetHeight(next)-(int)game.Map.GetHeight(tile));
            float distance = Vector2.DistanceSquared(centre,feet);
            if (distance < nearest) { nearest = distance; stone = centre; }
        }
        if (nearest < 81) feet += ground.Constrain(feet,default,stone,9);
        if (game.Map.HasFlag(tile) && RoadCurve.Anchor(game,tile) is var flag && Vector2.DistanceSquared(feet,flag)<16)
            feet += ground.Constrain(feet,default,flag,4);
        if (ground.Allows(feet)) return feet;
        for (int radius=1;radius<=24;radius++)
        for (int i=0;i<12;i++)
        {
            float angle = MathF.PI*i/6;
            var other = feet + radius*new Vector2(MathF.Sin(angle),MathF.Cos(angle));
            if (ground.Allows(other) && (nearest>=81 || Vector2.DistanceSquared(other,stone)>=81)) return other;
        }
        return feet;
    }
}
