using System.Numerics;

namespace Wimpeltal;

internal partial class Serf
{
    void LeaveIdlePosition(Map map)
    {
        // Two independent boats can be moored at the same tile. During
        // demolition the second path may already have been removed.
        if (SerfType == Type.Sailor && (map.IsWaterCrossing(Position) ||
            SerfState == State.WakeAtFlag && map.WaterCrossings && map.Paths(Position) != 0))
            foreach (var other in Game.GetSerfsAtPosition(Position))
                if (other != this && other.SerfState is State.IdleOnPath or State.WaitIdleOnPath)
                    return;
        map.ClearIdleSerf(Position);
    }

    // The stored edge belongs to the flag. For a bend before the dock we
    // also need the local incoming edge, saved in the existing idle tick.
    Direction BoatBack => (Direction)(unchecked((sbyte)state.Tick) + 6);

    bool TryMoorBeforeCrossing(Direction ahead)
    {
        var map = Game.Map;
        uint tile = map.Move(Position, ahead);
        if (!map.IsWaterCrossing(tile) || map.IsWaterCrossing(Position) ||
            stateData.Walking.FerryPeer != 0 || stateData.Walking.Resource != Resource.Type.None ||
            stateData.Walking.WaitCounter < 0) return false;
        // Only the final stretch matters. If there is open water beyond
        // the junction the boat can wait there as usual.
        tile = BeyondCrossings(map, tile, ref ahead);
        if (ahead == Direction.None || !map.HasFlag(tile)) return false;
        var flag = Game.GetFlagAtPosition(tile);
        var edge = ahead.Reverse();
        if (flag.IsScheduled(edge) || flag.HasPassenger(edge) ||
            flag.FreeTransporterCount(edge) != 1 || flag.GetOtherEndFlag(edge) is not { } other) return false;
        var far = flag.GetOtherEndDirection(edge);
        if (other.IsScheduled(far) || other.HasPassenger(far)) return false;
        Animation = 110 + stateData.Walking.Direction;
        Counter = CounterFromAnimation[Animation];
        stateData.Walking.Direction -= 6;
        MoorOnPath(flag, edge);
        return true;
    }

    void MoorOnPath(Flag flag, Direction edge)
    {
        state.Tick = (ushort)((state.Tick & 0xff00) | (stateData.Walking.Direction & 0xff));
        SetState(State.IdleOnPath);
        stateData.IdleOnPath.ReverseDirection = edge;
        stateData.IdleOnPath.FlagIndex = flag.Index;
        Game.Map.SetIdleSerf(Position);
        Game.Map.SetSerfIndex(Position, 0);
    }

    // A second channel can be laid under a boat that was already moored.
    // Row back on its original route, never onto the newly crossing one.
    bool OpenWaterBehind(Direction back)
    {
        var map = Game.Map;
        var tile = BeyondCrossings(map, map.Move(Position, back), ref back);
        return back != Direction.None && !map.HasFlag(tile);
    }

    static uint BeyondCrossings(Map map, uint tile, ref Direction heading)
    {
        uint start = tile;
        while (map.IsWaterCrossing(tile))
        {
            heading = map.NextPathDirection(tile, heading.Reverse());
            if (heading == Direction.None) break;
            tile = map.Move(tile, heading);
            if (tile == start) { heading = Direction.None; break; }
        }
        return tile;
    }

    internal bool OnRoute(Direction edge)
    {
        var map = Game.Map;
        if (!map.IsWaterCrossing(Position)) return true;
        if (SerfType != Type.Sailor || SerfState is not (State.IdleOnPath or State.WaitIdleOnPath or
            State.WakeOnPath or State.Transporting or State.Delivering)) return false;
        // A waiting boat records its desired direction as a negative
        // number. A moored boat keeps its local edge even across bends.
        int heading = SerfState is State.IdleOnPath or State.WaitIdleOnPath or State.WakeOnPath
            ? (int)(Game.RulesV56 && SerfState is (State.IdleOnPath or State.WaitIdleOnPath)
                ? BoatBack : stateData.IdleOnPath.ReverseDirection.Reverse())
            : (WalkingDirection + 6) % 6;
        return Misc.BitTest(map.PathsThrough(Position, edge), heading);
    }
}

internal partial class Map
{
    internal bool WaterCrossings { get; set; }

    internal bool CanCrossWaterPath(uint tile) =>
        WaterCrossings && IsInWater(tile) && BitOperations.PopCount(Paths(tile)) is 2 or 4;

    internal bool IsWaterCrossing(uint tile) => gameTiles[(int)tile].WaterPairs != 0;

    // Six directions give fifteen unordered pairs. Keep one bit per pair
    // above the six ordinary path bits in saves and snapshots. No extra
    // data is needed for flags or an unbranched path.
    static ushort Pair(Direction a, Direction b)
    {
        if (a > b) (a, b) = (b, a);
        return (ushort)(1 << ((int)b * ((int)b - 1) / 2 + (int)a));
    }

    void AddWaterCrossing(uint tile, Direction back, Direction ahead)
    {
        var cell = gameTiles[(int)tile];
        if (cell.WaterPairs == 0)
        {
            uint existing = Paths(tile);
            cell.WaterPairs = Pair((Direction)BitOperations.TrailingZeroCount(existing),
                (Direction)BitOperations.Log2(existing));
        }
        cell.WaterPairs |= Pair(back, ahead);
    }

    // During demolition the back-references disappear first. Keep each
    // pair until the forward pass has removed both of its edges.
    internal uint PathsThrough(uint tile, Direction edge)
    {
        var pairs = gameTiles[(int)tile].WaterPairs;
        if (pairs == 0) return Paths(tile);
        // A click directly on a crossing chooses the same first edge
        // as GetRoadFromPathAtPosition. An adjacent edge is unambiguous.
        if (edge == Direction.None) edge = (Direction)BitOperations.TrailingZeroCount(Paths(tile));
        for (var d = Direction.Right; d <= Direction.Up; d++)
            if (d != edge && (pairs & Pair(edge, d)) != 0)
                return Misc.BitU((int)edge) | Misc.BitU((int)d);
        return 0;
    }

    internal Direction NextPathDirection(uint tile, Direction back)
    {
        uint paths = PathsThrough(tile, back) & ~Misc.BitU((int)back);
        return paths == 0 ? Direction.None : (Direction)BitOperations.TrailingZeroCount(paths);
    }

    void ForgetRemovedWaterPath(uint tile, Direction edge)
    {
        var route = PathsThrough(tile, edge);
        if (route == 0 || (Paths(tile) & route) != 0) return;
        var cell = gameTiles[(int)tile];
        cell.WaterPairs &= (ushort)~Pair((Direction)BitOperations.TrailingZeroCount(route),
            (Direction)BitOperations.Log2(route));
        if (BitOperations.PopCount(cell.WaterPairs) == 1) cell.WaterPairs = 0;
    }
}
