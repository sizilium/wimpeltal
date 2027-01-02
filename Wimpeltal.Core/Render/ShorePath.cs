using System.Numerics;

namespace Wimpeltal.Render;

// Knights in the field follow a bank from tile corner to tile corner, and those
// corners are the waterline itself. Pictures only: keep their feet on dry ground.
internal static class ShorePath
{
    const float Inland = 9;

    internal static Vector2 Offset(Game game, Serf knight, Direction direction, float remaining)
    {
        if (knight.SerfState is not (Serf.State.KnightFreeWalking or Serf.State.Ashore)) return default;
        Vector2 Line(uint tile) => knight.AtPlank(tile) ? default : At(game, tile);
        var here = Line(knight.Position);
        return direction == Direction.None ? here
            : Vector2.Lerp(here, Line(game.Map.Move(knight.Position, direction.Reverse())), remaining);
    }

    internal static Vector2 At(Game game, uint tile)
    {
        var map = game.Map;
        // Roads, flags and trees have their own lines.
        if (!RoadCurve.OnBank(map, tile) || map.Paths(tile) != 0 || map.HasFlag(tile) ||
            TreeBypass.Anchor(game, tile) != default) return default;
        var back = map.MoveUpLeft(tile);
        var land = Vector2.Zero;
        void Look(Map.Terrain terrain, float x, float y) { if (terrain <= Map.Terrain.Water3) land -= new Vector2(x, y); }
        Look(map.TypeDown(tile), 48, 20);
        Look(map.TypeUp(tile), 0, 40);
        Look(map.TypeDown(map.MoveLeft(tile)), -48, 20);
        Look(map.TypeUp(back), -48, -20);
        Look(map.TypeDown(back), 0, -40);
        Look(map.TypeUp(map.MoveUp(tile)), 48, -20);
        // On a spit between two waters the corner already is the middle.
        if (land.LengthSquared() < 1) return default;
        land = Vector2.Normalize(land) * Inland;
        var ground = new PassingGround(game, tile, default);
        return ground.Allows(land) ? land : ground.Allows(land / 2) ? land / 2 : default;
    }
}
