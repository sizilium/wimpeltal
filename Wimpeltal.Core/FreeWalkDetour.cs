using System.Collections.Generic;

namespace Wimpeltal;

// Rule 51: a worker or an attacking knight in the open who meets an obstacle takes
// the shortest way around it. Feeling along the bank could lead him round a river
// for ever, and his house or post missed him all the while.
internal partial class Serf
{
    // Beside the direction (1 to 3), the side (4) and the turns (5 to 8) of the
    // edge follower. Stays set until he arrives, so he never walks back into the bay.
    const int Detour = 1 << 8;
    const int LongestDetour = 20; // to the work place, more is not worth the way

    // False: nothing decided, the edge follower takes this step.
    bool TakeDetour()
    {
        if (!Game.RulesV51 || !Game.LandWalkRulesV10 ||
            SerfState is not (State.FreeWalking or State.StoneCutterFreeWalking or State.KnightFreeWalking)) return false;
        var walk = stateData.FreeWalking;
        uint goal = Game.Map.PositionAdd(Position, walk.DistanceX, walk.DistanceY);
        bool knight = SerfState == State.KnightFreeWalking;
        // Knights before the gate queue for their duel, swap places or wait.
        if (knight)
            foreach (var d in DirectionCycleCW.CreateDefault())
                if (Game.Map.Move(Position, d) == goal && !WaterBlocksWalk(d)) return false;
        bool outward = walk.NegDistance1 != -128 &&
            SerfType is Type.Lumberjack or Type.Stonecutter or Type.Forester or Type.Fisher or Type.Farmer;
        int most = outward ? LongestDetour : int.MaxValue;
        var step = WayAround(goal, most, avoidPeople: true);
        if (step != Direction.None)
        {
            walk.Flags = Detour;
            HandleSerfFreeWalkingSwitchOnDirection(step);
            return true;
        }
        walk.Flags = 0;
        // Someone stands in the only passage, or he is hemmed in at his own flag.
        int homeX = walk.DistanceX + walk.NegDistance1, homeY = walk.DistanceY + walk.NegDistance2;
        if (!outward && !(knight && walk.NegDistance1 != -128) || outward && homeX == 0 && homeY == 0 || WayAround(goal, most, avoidPeople: false) != Direction.None) return false;

        if (knight)
        {
            // No attack across the river. He returns like everyone else in the open.
            FindInventory();
            return true;
        }
        // The place cannot be reached on foot. Go home and look for another one.
        walk.DistanceX = homeX;
        walk.DistanceY = homeY;
        walk.NegDistance1 = -128;
        walk.NegDistance2 = 0;
        return true;
    }

    // First step of the shortest dry way. Only the next tile can be occupied for long.
    Direction WayAround(uint goal, int most, bool avoidPeople)
    {
        var map = Game.Map;
        // A knight gives up his attack only when no way exists on the whole map.
        int limit = SerfState == State.KnightFreeWalking ? int.MaxValue : 4096;
        var seen = new HashSet<uint> { Position };
        var queue = new Queue<(uint Position, Direction First, int Steps)>();
        queue.Enqueue((Position, Direction.None, 0));
        while (queue.TryDequeue(out var node) && seen.Count < limit)
        {
            if (node.Steps >= most) return Direction.None;
            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                uint next = map.Move(node.Position, direction);
                if (seen.Contains(next) || !CanPatrolStand(map, next) || map.RoadSegmentInWater(node.Position, direction) ||
                    avoidPeople && node.Steps == 0 && map.HasSerf(next)) continue;
                var first = node.Steps == 0 ? direction : node.First;
                if (next == goal) return first;
                seen.Add(next);
                queue.Enqueue((next, first, node.Steps + 1));
            }
        }
        return Direction.None;
    }
}
