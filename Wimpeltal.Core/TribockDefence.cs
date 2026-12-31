using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

internal sealed partial class Tribock
{
    internal const int GuardRadius = 3;
    internal bool Standing => Phase is SiegePhase.Idle or SiegePhase.Deploying or
        SiegePhase.Ready or SiegePhase.Winding or SiegePhase.Releasing;

    void SendGuard()
    {
        if (!Standing || GuardTarget <= 2 || Guards <= 2 || game.Map.HasSerf(Footprint) ||
            party.Exists(o => o.Intercepting)) return;
        // Keep the first two crew members at the handles. Once the guard
        // engages an opponent, another spare can intercept a second attacker.
        var guard = party.Last(o => o.Guard && o.Aboard);
        // Avoid allocating a search for every quiet second.
        for (uint i = 1; i <= 3 * GuardRadius * (GuardRadius + 1); ++i)
        {
            var tile = game.Map.PositionAddSpirally(Footprint, i);
            if (!game.Map.HasSerf(tile) || !guard.Knight.CanIntercept(game.GetSerfAtPosition(tile))) continue;
            if (guard.Knight.InterceptNearEngine(this) && watchAtContact < 0)
                watchAtContact = GuardTarget;
            break;
        }
    }
}

internal partial class Serf
{
    internal bool InterceptNearEngine(Tribock wagon)
    {
        var map = Game.Map;
        uint center = wagon.Footprint;
        uint start = SiegeTask.Aboard ? center : Position;
        if (!wagon.Standing || map.Distance(start, center) > Tribock.GuardRadius) return false;

        // A bounded breadth-first walk, never a chase around a lake. The map
        // already reserves a moving knight's next tile. Recheck at every step.
        var visited = new HashSet<uint> { start };
        var queue = new Queue<(uint Tile, Direction First)>();
        queue.Enqueue((start, Direction.None));
        while (queue.TryDequeue(out var node))
        {
            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                uint next = map.Move(node.Tile, direction);
                if (map.Distance(next, center) > Tribock.GuardRadius ||
                    !CanPatrolStand(map, next) || map.RoadSegmentInWater(node.Tile, direction) ||
                    map.BridgeDecks.ContainsKey(next) || !visited.Add(next)) continue;
                if (!map.HasSerf(next))
                {
                    queue.Enqueue((next, node.First == Direction.None ? direction : node.First));
                    continue;
                }
                var enemy = Game.GetSerfAtPosition(next);
                if (!CanIntercept(enemy)) continue;
                if (SiegeTask.Aboard) StepOffEngine(center);
                SiegeTask.Steps.Clear();
                if (node.First == Direction.None)
                {
                    SiegeTask.Goal = center;
                    Intercept(enemy, direction);
                }
                else
                {
                    // No fixed destination until the duel. On victory, if the
                    // enemy retreats or the machine moves, resume the usual
                    // march to the engine. This marker travels in the saved order.
                    SiegeTask.Goal = Global.INVALID_MAPPOS;
                    StartWalking(node.First, 32, true);
                }
                return true;
            }
        }
        return false;
    }
}
