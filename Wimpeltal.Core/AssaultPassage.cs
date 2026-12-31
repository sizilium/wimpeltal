using System;
using System.Numerics;

namespace Wimpeltal;

internal partial class Serf
{
    // Only the interpolation is cosmetic. Occupation, walking counters and the
    // goods on the flags are ordinary saved simulation state.
    internal sealed record EscapeStep(uint Tile, uint Tick, Vector2 Start, int Animation);
    internal EscapeStep Escape;

    bool ClearAssaultStep(Direction direction, uint next, bool water)
    {
        if (water || SerfState != State.KnightFreeWalking || !Game.RulesV56 ||
            !Game.Map.HasSerf(next) || ActiveAssault == null || WaterBlocksWalk(direction) ||
            !CanPatrolStand(Game.Map, next)) return false;
        var worker = Game.GetSerfAtPosition(next);
        return worker != null && !Game.AreAllies(Player, worker.Player) && worker.FleeAssault(direction);
    }

    bool FleeAssault(Direction advance)
    {
        if (IsKnight || SerfType is Type.Sailor or Type.Dead || BowReinforcement || OffRoadPassenger ||
            Deck != null || SerfState is not (State.Walking or State.Transporting or State.Delivering or State.FreeWalking or State.StoneCutterFreeWalking))
            return false;
        var map = Game.Map;
        // Prefer open ground to either side, never the incoming knight's
        // tile. A retreat along his route is the last choice at a shore.
        Direction escape = Direction.None;
        int best = int.MaxValue;
        int side = (Index & 1) == 0 ? 1 : -1;
        foreach (int angle in (ReadOnlySpan<int>)[2, -2, 1, -1, 0])
        {
            var step = advance.Turn(side * angle);
            var tile = map.Move(Position, step);
            if (map.HasSerf(tile) || map.HasFlag(tile) || !CanPatrolStand(map, tile) ||
                map.RoadSegmentInWater(Position, step) || map.BridgeDecks.ContainsKey(tile)) continue;
            int cost = (map.Paths(tile) == 0 ? 0 : 4) + (angle == 0 ? 8 : 0) +
                (map.GetObject(tile) == Map.Object.None ? 0 : 1);
            if (cost >= best) continue;
            best = cost;
            escape = step;
        }
        if (escape == Direction.None) return false;

        // The tile already points at the end of the incoming stride.
        var origin = Position;
        Vector2 offset = default;
        if (SerfState != State.Delivering && Animation is >= 0 and < 81 && Counter > 0)
        {
            var from = map.Move(origin, ((Direction)(Animation / 9 % 6)).Reverse());
            offset = Render.CivilianFlight.Delta(map, origin, from) * Math.Min(1, (Counter + 1f) / AnimationDuration);
        }
        if (SerfState is State.Transporting or State.Delivering && stateData.Walking.Resource != Resource.Type.None)
        {
            var load = stateData.Walking;
            var dropped = load.Resource;
            var extra = SecondGood;
            var flag = Game.GetFlagAtPosition(Position);
            Flag other = null;
            if (TryGetTransportAssignment(out var end, out var dir, out _))
            {
                other = end.GetOtherEndFlag(dir);
                if (other?.Player != Player) other = null;
                flag = end;
                if (other != null && map.Distance(Position, other.Position) < map.Distance(Position, end.Position))
                    (flag, other) = (other, flag);
            }
            // Keep both orders, even if the nearer flag only has one free slot.
            // SetLostState accounts for overflow when both ends are full.
            while (load.Resource != Resource.Type.None &&
                ((flag?.Player == Player && flag.DropResource(load.Resource, load.Destination, falling: true)) ||
                    other?.DropResource(load.Resource, load.Destination, falling: true) == true))
                FinishDelivery();
            Game.DropAtApproach(origin, offset, dropped, extra);
        }
        state.Tick = Game.Tick;
        Counter = 0;
        if (SerfState is State.FreeWalking or State.StoneCutterFreeWalking)
        {
            // Raw materials aren't counted as output until left at a flag.
            var walk = stateData.FreeWalking;
            if (walk.NegDistance1 == -128 && walk.NegDistance2 > 0)
            {
                var good = SerfType switch
                {
                    Type.Lumberjack => Resource.Type.Lumber,
                    Type.Stonecutter => Resource.Type.Stone,
                    Type.Fisher => Resource.Type.Fish,
                    Type.Farmer => Resource.Type.Wheat,
                    _ => Resource.Type.None
                };
                if (good != Resource.Type.None)
                {
                    var home = Game.GetFlagAtPosition(map.PositionAdd(Position, walk.DistanceX, walk.DistanceY));
                    if (home?.Player == Player && home.DropResource(good, 0, falling: true))
                        Game.GetPlayer(Player).IncreaseResourceCount(good);
                    walk.NegDistance2 = 0;
                    Game.DropAtApproach(origin, offset, good, Resource.Type.None);
                }
            }
            // Keep the worker's original destination and profession.
            walk.Flags = 0;
            HandleSerfFreeWalkingSwitchOnDirection(escape);
        }
        else
        {
            // Release the original route before moving off it. The normal
            // lost-worker state finds a reachable flag after this stride.
            SetLostState();
            StartWalking(escape, 32, true);
        }
        Escape = new(Position, Game.SimulationTicks, Render.CivilianFlight.Delta(map, Position, origin) + offset, Animation);
        return true;
    }
}

public partial class Game
{
    internal const uint DropDuration = 86;
    internal bool HasDropAnimation => GoodsDropped != null;
    internal event Action<uint, Vector2, Resource.Type, Resource.Type> GoodsDropped;
    internal void DropAtApproach(uint tile, Vector2 offset, Resource.Type good, Resource.Type second) =>
        GoodsDropped?.Invoke(tile, offset, good, second);
}
