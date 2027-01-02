using System;
using System.Numerics;

namespace Wimpeltal.Render;

// Visual centre line, in tile units. The route, its reservations and the
// time spent crossing each edge remain part of the simulation.
internal readonly record struct RoadCurve(float Start, float End, float Bow, int Drop)
{
    internal Vector2 StartInset { get; init; }
    internal Vector2 EndInset { get; init; }
    internal bool Doorway { get; init; }
    internal bool Water { get; init; }
    float Reach => Water ? .5f : .32f;

    // A boat turns from the midpoint of one link to the midpoint of the
    // next. At a crossing only the paired links share a control point.
    internal static RoadCurve Waterway(Game game, uint from, Direction edge)
    {
        var map = game.Map;
        if (!game.RoundRoadCorners || !map.HasPath(from, edge)) return default;
        var start = Bend(from, edge);
        var end = Bend(map.Move(from, edge), edge.Reverse());
        if (start == default && end == default) return default;
        return new RoadCurve { Water = true, StartInset = start, EndInset = end };

        Vector2 Bend(uint tile, Direction arm)
        {
            if (map.HasFlag(tile)) return default;
            var other = map.NextPathDirection(tile, arm);
            if (other == Direction.None || other == arm.Reverse()) return default;
            // Evaluate the quadratic at its midpoint using local vectors,
            // including when a neighbouring tile wraps across the map seam.
            return (default(RoadCurve).WalkTangent(arm, 0, 0)
                + default(RoadCurve).WalkTangent(other, 0, 0)) * .125f;
        }
    }

    // A quadratic fillet across the two incident segments. Both halves reach
    // the same point and tangent at the join, with a straight middle stretch.
    internal Vector2 Offset(float t)
    {
        t = Math.Clamp(t, 0, 1);
        if (Doorway) return Vector2.Lerp(StartInset, EndInset, t);
        float a = Math.Max(0, 1 - t / Reach), b = Math.Max(0, 1 - (1 - t) / Reach);
        return new Vector2(At(t), 0) + StartInset * (a * a) + EndInset * (b * b);
    }

    // Rendering starts at the destination. Remaining distance therefore decreases.
    internal Vector2 WalkTangent(Direction heading, float remaining, int rise)
    {
        int dx = heading switch { Direction.Right => 32, Direction.Left => -32,
            Direction.DownRight or Direction.Up => 16, _ => -16 };
        int dy = heading switch { Direction.Right or Direction.Left => 0,
            Direction.DownRight or Direction.Down => 20, _ => -20 };
        float t = Math.Clamp(remaining, 0, 1);
        if (Doorway) return new Vector2(dx, dy - 4 * rise) + StartInset - EndInset;
        Vector2 derivative = new(End - Start + 4 * Bow * (1 - 2 * t), 0);
        derivative += (2 / Reach) * (EndInset * Math.Max(0, 1 - (1 - t) / Reach)
            - StartInset * Math.Max(0, 1 - t / Reach));
        return new Vector2(dx, dy - 4 * rise) - derivative;
    }

    // Two hex directions (120°) require a head start. One follows the tangent.
    static bool SharpTurn(Direction from, Direction to) => Math.Abs((int)from - (int)to) is 2 or 4;

    internal Vector2 FacingAhead(Game game, uint tile, Direction heading, float remaining,
        int rise, Vector2 tangent, bool mayStopAtFlag)
    {
        // Look along the outgoing arc just after the join as well. Otherwise
        // the face would turn back to the bisector for the first few frames.
        const float lead = .17f;
        var map = game.Map;
        if (remaining > lead)
        {
            if (EndInset == default || remaining <= .68f || Doorway ||
                map.HasFlag(map.Move(tile, heading.Reverse()))) return tangent;
            // On departure apply the same test in reverse, otherwise a
            // shallow turn would still jump ahead immediately after the join.
            uint origin = map.Move(tile, heading.Reverse());
            uint incoming = (uint)map.Paths(origin) & ~(1u << (int)heading);
            return BitOperations.IsPow2(incoming) &&
                SharpTurn(heading.Reverse(), (Direction)BitOperations.TrailingZeroCount(incoming))
                ? WalkTangent(heading, Math.Max(.68f, remaining - lead), rise) : tangent;
        }

        uint paths = map.Paths(tile);
        uint back = 1u << (int)heading.Reverse();
        if ((paths & back) == 0 || BitOperations.PopCount(paths) != 2 ||
            map.HasFlag(tile) || map.HasBuilding(tile)) return tangent;

        var next = (Direction)BitOperations.TrailingZeroCount(paths ^ back);
        if (!SharpTurn(heading, next)) return tangent;
        var to = map.Move(tile, next);
        if (!map.HasPath(to, next.Reverse()) || map.HasBuilding(to) || map.HasSerf(to) ||
            map.RoadSegmentInWater(tile, next) || (map.HasFlag(to) && (mayStopAtFlag ||
            Serf.GetInventoryOfFlag(game.GetFlagAtPosition(to))?.SerfExitRequested == true)))
            return tangent;

        int grade = (int)map.GetHeight(to) - (int)map.GetHeight(tile);
        // Only the body anticipates. Feet and collision clearance use the
        // original tangent. No second curve projection or route search.
        // The same corner becomes the end inset of the reverse-projected
        // next step. Match its first heading exactly at the seam.
        var outgoing = new RoadCurve { EndInset = StartInset };
        return outgoing.WalkTangent(next, 1 - lead, grade);
    }

    // Bisect the two actual links at a resting carrier. A walker can still
    // be on a straight piece when it must pick a side for the next corner.
    internal static Vector2 PassingInside(Game game, uint tile)
    {
        var map = game.Map;
        uint paths = map.Paths(tile);
        if (BitOperations.PopCount(paths) != 2) return default;
        var first = (Direction)BitOperations.TrailingZeroCount(paths);
        var second = (Direction)BitOperations.TrailingZeroCount(paths & (paths - 1));
        var inward = Arm(first) + Arm(second);
        return inward.LengthSquared() > .01f ? Vector2.Normalize(inward) : default;

        Vector2 Arm(Direction d)
        {
            var link = Between(game, tile, d);
            var rise = (int)map.GetHeight(map.Move(tile, d)) - (int)map.GetHeight(tile);
            var straight = default(RoadCurve).WalkTangent(d, .5f, rise);
            var delta = straight * .5f + link.Offset(.5f) - link.Offset(0);
            return delta.LengthSquared() > .01f ? Vector2.Normalize(delta) : default;
        }
    }

    // Where the road, its flag and everybody standing there meet the ground.
    // A flag never straightens the road below it, it stands on the curve.
    internal static Vector2 Anchor(Game game, uint tile) =>
        new Vector2(AtTile(game, tile), 0) + Corner(game, tile);

    // Doorways, jetties and bridges end exactly at the tile of their flag.
    static bool Fixed(Game game, uint tile)
    {
        var map = game.Map;
        if (!map.HasFlag(tile)) return false;
        if (map.HasBuilding(map.MoveUpLeft(tile))) return true;
        for (var d = Direction.Right; d <= Direction.Up; ++d)
            if (map.HasPath(tile, d) && map.RoadSegmentInWater(tile, d) ||
                map.BridgeEdges.Count != 0 && game.BridgeAt(tile, d) != null) return true;
        return false;
    }

    internal static Vector2 Corner(Game game, uint tile)
    {
        var map = game.Map;
        if (!game.RoundRoadCorners || OnBank(map, tile)) return default;
        uint paths = map.Paths(tile);
        if (BitOperations.PopCount(paths) != 2 || map.HasBuilding(tile) || Fixed(game, tile))
            return default;
        var a = (Direction)BitOperations.TrailingZeroCount(paths);
        var b = (Direction)BitOperations.TrailingZeroCount(paths & (paths - 1));
        if (a.Reverse() == b || AtTile(game, tile) != 0) return default;
        uint first = map.Move(tile, a), second = map.Move(tile, b);
        // Building detours have their own clearance envelope. Preserve both
        // endpoints of those curves, including on the adjacent ordinary link.
        if (AtTile(game, first) != 0 || AtTile(game, second) != 0) return default;
        var u = Delta(a, first);
        var v = Delta(b, second);
        var inset = .08f * (u + v);
        if (inset.LengthSquared() > 9) inset = Vector2.Normalize(inset) * 3;
        // A foreshortened arm on steep ground must not fold back on itself.
        // Keep its projected shift below half the .32 transition length.
        float along = MathF.Max(Vector2.Dot(inset, u) / u.LengthSquared(), Vector2.Dot(inset, v) / v.LengthSquared());
        if (along > .10f) inset *= .10f / along;
        return new(MathF.Round(inset.X * 16) / 16, MathF.Round(inset.Y * 16) / 16);

        Vector2 Delta(Direction d, uint neighbor)
        {
            int x = d switch { Direction.Right => 32, Direction.Left => -32,
                Direction.DownRight or Direction.Up => 16, _ => -16 };
            int y = d switch { Direction.Right or Direction.Left => 0,
                Direction.DownRight or Direction.Down => 20, _ => -20 };
            return new(x, y + 4 * ((int)map.GetHeight(tile) - (int)map.GetHeight(neighbor)));
        }
    }

    // Match the inverse mapping in the WebGL road mask. A quadratic arc
    // keeps both adjoining links at the same position at a shared junction.
    public float At(float t) => Start + (End - Start) * t + 4 * Bow * t * (1 - t);

    // Ground footprint measured from the entrance tile. The castle and
    // the training ring have an off-centre entrance. Leave a shoulder
    // wide enough for a carrier, not just for the road texture.
    const int CastleSideShift = 14;
    const int SharedCastleSideShift = 13;
    const int CastleRearShift = 30;
    const int CastleTurnShift = 13;
    const int NarrowRearShift = 12;
    internal static int Clearance(Building.Type type, bool right) => type switch
    {
        // The keep projects above the road. Only the plinth needs a detour.
        // Leave the next path a full walking lane on the outside.
        Building.Type.Castle => right ? CastleSideShift : 9,
        Building.Type.TrainingArena => right ? 20 : 2,
        Building.Type.Sawmill => 12,
        Building.Type.Tavern => 7,
        Building.Type.Brewery => 9,
        Building.Type.Fortress => 20,
        Building.Type.PigFarm => 9,
        Building.Type.Farm or Building.Type.Stock or Building.Type.Harbour or Building.Type.Shipyard => 8,
        // The diagonal passes only 24 pixels from the centre at the
        // front wall. Allow for the road edge and a carrier's load.
        Building.Type.Hut or Building.Type.Mill or Building.Type.Baker
            or Building.Type.Butcher or Building.Type.SteelSmelter
            or Building.Type.GoldSmelter or Building.Type.WeaponSmith => 7,
        Building.Type.Tower => 4,
        _ => Building.IsAvailable(type) || type == Building.Type.Merchant ? 6 : 0
    };

    // Move off-centre doors towards the flag without blocking a side road.
    // The same anchor applies from first scaffold to finished workshop.
    internal static int FoundationX(Building.Type type) => type switch
    {
        Building.Type.Stock or Building.Type.Harbour or Building.Type.Shipyard or Building.Type.WeaponSmith or Building.Type.Farm => 5,
        _ => Math.Clamp(-PaintedDoor(type).X / 3, 0, 3)
    };

    internal static int FoundationY(Building site, int heightChange = 0)
    {
        var map = site.Game.Map;
        // The road across the facade runs from the left shoulder to the flag.
        // Reserve both ends before a road is laid so the house never jumps.
        uint front = Math.Max(map.GetHeight(map.MoveDown(site.Position)), map.GetHeight(map.MoveDownRight(site.Position)));
        int drop = 20 + 4 * ((int)map.GetHeight(site.Position) + heightChange - (int)front);
        // Seven pixels of painted base plus the near half of the path.
        // At grades three and four the foundation must sit above the tile.
        return Math.Min(FoundationY(site.BuildingType), drop - 10);
    }

    internal static int FoundationY(Building.Type type) =>
        Building.IsAvailable(type) || type == Building.Type.Merchant ? Math.Clamp(9 - PaintedDoor(type).Y, 3, 6) : 0;

    // World-space threshold relative to the tile. Scaffolds use the same
    // foundation, but their working entrance stays centred.
    internal static (int X, int Y) Entrance(Building site)
    {
        var door = site.IsDone ? PaintedDoor(site) : default;
        return (door.X + FoundationX(site.BuildingType), door.Y + FoundationY(site));
    }

    internal static (int X, int Y) PaintedDoor(Building site) => site.Monument is { } project
        ? MonumentFacade.For(project.Cell).Threshold : PaintedDoor(site.BuildingType);

    // Local to the artwork, so the door shader never applies the offset twice.
    internal static (int X, int Y) PaintedDoor(Building.Type type) => type switch
    {
        Building.Type.Castle => (1, -1),
        Building.Type.Fortress => (-9, 6),
        Building.Type.Tower => (1, 6),
        Building.Type.Hut => (-4, 5),
        Building.Type.TrainingArena => (3, 7),
        Building.Type.Residence => (-8, 3),
        Building.Type.Stock => (-15, 4),
        // Their doors stand where sea-art.js paints them.
        Building.Type.Harbour => (-5, 4),
        Building.Type.Shipyard => (-1, 4),
        Building.Type.Fisher => (-6, 0),
        Building.Type.Lumberjack => (-8, 4),
        Building.Type.Boatbuilder => (-3, 4),
        Building.Type.Stonecutter => (-8, 2),
        Building.Type.Forester => (-9, 1),
        Building.Type.StoneMine => (8, 0),
        Building.Type.CoalMine => (-3, 0),
        Building.Type.IronMine => (4, 1),
        Building.Type.GoldMine => (-2, 1),
        Building.Type.Farm => (-13, 4),
        Building.Type.PigFarm => (0, 6),
        Building.Type.Butcher => (0, 5),
        Building.Type.Mill => (0, 5),
        Building.Type.Baker => (-3, 4),
        Building.Type.Brewery => (3, 4),
        Building.Type.Tavern => (-2, 6),
        Building.Type.Merchant => (3, 5),
        Building.Type.Bowyer => (2, 4),
        Building.Type.Sawmill => (-7, 3),
        Building.Type.SteelSmelter => (13, 3),
        Building.Type.WeaponSmith => (-14, 2),
        Building.Type.GoldSmelter => (11, 3),
        _ => (0, 0)
    };

    // A bank can be a legal land link even though one of the two
    // adjacent triangles is water. Never bow a detour across that edge.
    internal static bool OnBank(Map map, uint tile)
    {
        var back = map.MoveUpLeft(tile);
        int wet = (map.TypeUp(tile) <= Map.Terrain.Water3 ? 1 : 0)
            + (map.TypeDown(tile) <= Map.Terrain.Water3 ? 1 : 0)
            + (map.TypeUp(back) <= Map.Terrain.Water3 ? 1 : 0)
            + (map.TypeDown(back) <= Map.Terrain.Water3 ? 1 : 0)
            + (map.TypeDown(map.MoveLeft(tile)) <= Map.Terrain.Water3 ? 1 : 0)
            + (map.TypeUp(map.MoveUp(tile)) <= Map.Terrain.Water3 ? 1 : 0);
        return wet is > 0 and < 6;
    }

    internal static bool BendsIntoWater(Map map, uint tile, float shift)
    {
        if (shift == 0) return false;
        // The two triangles straddling the vertical axis also bound the
        // diagonal links. The opposite bank need not limit an inland bend.
        var back = map.MoveUpLeft(tile);
        if (map.TypeUp(tile) <= Map.Terrain.Water3 || map.TypeDown(back) <= Map.Terrain.Water3)
            return true;
        return shift > 0
            ? map.TypeDown(tile) <= Map.Terrain.Water3 || map.TypeUp(map.MoveUp(tile)) <= Map.Terrain.Water3
            : map.TypeUp(back) <= Map.Terrain.Water3 || map.TypeDown(map.MoveLeft(tile)) <= Map.Terrain.Water3;
    }

    internal static int AtTile(Game game, uint tile) => AtTile(game, tile, false);

    // Part of the simulation: the arrow's recorded impact is saved and counts
    // for the checksum of a shared game. It keeps the rule from before 2.3.176,
    // when flags stood in the middle of their tile. Never use it for drawing.
    internal static int RecordedCentre(Game game, uint tile) => AtTile(game, tile, true);

    static int AtTile(Game game, uint tile, bool recorded)
    {
        int shift = FacadeOffset(game, tile, recorded);
        if (shift == 0) return 0;
        // On an uphill diagonal two different vertices can project to the
        // same spot. Share the clearance budget even during road previews.
        var map = game.Map;
        int height = (int)map.GetHeight(tile);
        int limit = Math.Abs(shift);
        void Check(uint neighbor, int row)
        {
            int dy = Math.Abs(20 * row + 4 * (height - (int)map.GetHeight(neighbor)));
            if (dy >= 12) return;
            int other = FacadeOffset(game, neighbor, recorded);
            if (shift * other >= 0) return;
            int available = 16 - (int)Math.Ceiling(Math.Sqrt(144 - dy * dy));
            limit = Math.Min(limit, available * Math.Abs(shift) / (Math.Abs(shift) + Math.Abs(other)));
        }
        Check(shift > 0 ? map.MoveDownRight(tile) : map.MoveDown(tile), 1);
        Check(shift > 0 ? map.MoveUp(tile) : map.MoveUpLeft(tile), -1);
        return Math.Sign(shift) * limit;
    }

    static int CastleRearOffset(Map map, uint rear, bool recorded)
    {
        if (!map.HasPath(rear, Direction.DownRight) || map.GetObject(map.MoveDown(rear)) != Map.Object.Castle)
            return 0;
        var outside = map.MoveRight(rear);
        // A road turning left behind the keep must first clear the same
        // corner as one going straight on. Keep saved impact positions
        // unchanged and leave room for an adjacent lane, tree or shore.
        bool clearsCorner = map.HasPath(rear, Direction.Up) || !recorded &&
            (map.HasPath(rear, Direction.UpLeft) || map.HasPath(rear, Direction.Left));
        if (!clearsCorner || map.Paths(outside) != 0 || map.GetObject(outside) != Map.Object.None ||
            map.IsInWater(outside) || OnBank(map, outside)) return NarrowRearShift;
        return recorded ? 28 : CastleRearShift;
    }

    static int FacadeOffset(Game game, uint tile, bool recorded)
    {
        var map = game.Map;
        if (map.HasBuilding(tile) || recorded && map.HasFlag(tile)) return 0;
        // Off-road work is anchored to the object itself. Preserve that
        // anchor when logging, planting or harvesting becomes a walk.
        if (map.GetObject(tile) >= Map.Object.Tree0 && map.Paths(tile) == 0) return 0;
        var left = game.GetBuildingAtPosition(map.MoveLeft(tile));
        var right = game.GetBuildingAtPosition(map.MoveRight(tile));
        int a = left == null ? 0 : Clearance(left.BuildingType, true) + FoundationX(left.BuildingType);
        int b = right == null ? 0 : Clearance(right.BuildingType, false);
        // A landmark can be wider than its ordinary workshop. Keep one
        // carrier shoulder clear without changing recorded attack positions.
        if (!recorded && left?.Monument is { Type: not Building.Type.Tower } west)
            a = Math.Max(a, MonumentFacade.For(west.Cell).Width / 2 + FoundationX(west.Type) - 28);
        if (!recorded && right?.Monument is { Type: not Building.Type.Tower } east)
            b = Math.Max(b, MonumentFacade.For(east.Cell).Width / 2 - FoundationX(east.Type) - 28);
        // Split the available space between opposing facades.
        int shift = a != 0 && b != 0 ? (a - b) / 2 : a - b;
        // The shed is 70 pixels wide and its door shifts the footprint
        // two pixels east. A residence spans only 38. Bias the shared
        // lane towards the cottage instead of crossing the end posts.
        if (!recorded && left?.Monument == null && right?.Monument == null)
        {
            if (left?.BuildingType == Building.Type.Sawmill && right?.BuildingType == Building.Type.Residence)
                shift = 10;
            if (right?.BuildingType == Building.Type.Sawmill && left?.BuildingType == Building.Type.Residence)
                shift = -7;
        }
        // A small neighbour two tiles to the right has its left eave at
        // the height of the roof. At ground level the gap is beside the
        // projecting castle wall (x=42), not midway between the two doors.
        if (!recorded && b != 0 && left?.BuildingType == Building.Type.Castle)
            shift = SharedCastleSideShift;
        // Carry the detour all the way to the turn behind the keep. Sharing
        // the vertices keeps the road, stationary carriers and steps aligned.
        if (a == 0 && (b == 0 || !recorded))
        {
            int rear = CastleRearOffset(map, tile, recorded);
            if (rear != 0) shift = rear;
            else if (b == 0 && map.HasPath(tile, Direction.Down) && map.HasPath(tile, Direction.Right) &&
                CastleRearOffset(map, map.MoveDown(tile), recorded) > NarrowRearShift)
                shift = CastleTurnShift;
        }
        return shift == 0 || BendsIntoWater(map, tile, shift) || Fixed(game, tile) ? 0 : shift;
    }

    public static RoadCurve Between(Game game, uint from, Direction direction)
    {
        var map = game.Map;
        uint to = map.Move(from, direction);
        if (direction is Direction.DownRight or Direction.UpLeft)
        {
            bool outward = direction == Direction.DownRight;
            uint door = outward ? from : to;
            uint flag = outward ? to : from;
            if (map.HasBuilding(door) && map.HasFlag(flag) && game.GetBuildingAtPosition(door) is { } site)
            {
                var (x, y) = Entrance(site);
                int height = 20 + 4 * ((int)map.GetHeight(door) - (int)map.GetHeight(flag));
                // The painted road starts at the actual threshold. Extrapolating
                // under the facade can miss the door or protrude on steep ground.
                Vector2 entrance = new(x, y);
                return new RoadCurve(0, 0, 0, height) { Doorway = true,
                    StartInset = outward ? entrance : default, EndInset = outward ? default : entrance };
            }
        }
        int start = AtTile(game, from), end = AtTile(game, to);
        if (start == 0 && end == 0)
        {
            if (!game.RoundRoadCorners || !map.HasPath(from, direction)) return default;
            return new RoadCurve { StartInset = Corner(game, from), EndInset = Corner(game, to) };
        }
        if (direction is Direction.Right or Direction.Left)
            return new RoadCurve(start, end, 0, 0);

        // The outer arc is strongest on links that run towards the door.
        // Reverse traversal must trace the same world-space curve.
        bool down = direction is Direction.Down or Direction.DownRight;
        int near = down ? start : end;
        int far = down ? end : start;
        int side = direction is Direction.Down or Direction.Up ? 1 : -1;
        int drop = 20 + (down ? 4 : -4) * ((int)map.GetHeight(from) - (int)map.GetHeight(to));
        float bow = near * side > 0 ? Math.Min(8f, Math.Abs(near) * .6f) * side : 0;
        // Keep the inner edge of the lane outside the last timber until
        // the diagonal has cleared the shed, even beside a second doorway.
        if (near * side > 0 && Math.Abs(near) < 14)
        {
            var upper = down ? from : to;
            var inside = side > 0 ? map.MoveLeft(upper) : map.MoveRight(upper);
            if (game.GetBuildingAtPosition(inside)?.BuildingType == Building.Type.Sawmill)
                bow = side * 8f;
        }
        // The far wall of the keep extends up the slope. Round the second
        // diagonal too, including the outgoing link that runs away from it.
        if (Math.Abs(near) >= 14 && near * side < 0)
            bow = Math.Sign(near) * 3f;
        // Approaching the displaced side tile from behind the building,
        // the upper endpoint is usually unshifted. A straight interpolation
        // would cut through the rear corner before reaching the side tile.
        if (near == 0 && far * side < 0)
            bow = Math.Clamp(far * .5f, -9f, 9f);
        // Only flatten the front diagonal towards the flag. The other
        // diagonal must clear the projecting rear corner of the keep.
        if (near is CastleSideShift or SharedCastleSideShift && side > 0 &&
            map.GetObject(map.MoveLeft(down ? from : to)) == Map.Object.Castle)
            bow = 3f;
        if (far == CastleRearShift && side > 0) bow = near == CastleTurnShift ? 1 : 4;
        if (near is CastleRearShift or NarrowRearShift && far is CastleSideShift or SharedCastleSideShift && side < 0 &&
            map.GetObject(map.MoveLeft(down ? to : from)) == Map.Object.Castle)
            bow = near == CastleRearShift ? 2 : 8;
        if (BendsIntoWater(map, from, bow) || BendsIntoWater(map, to, bow)) bow = 0;
        return new RoadCurve(start, end, bow, drop);
    }
}
