using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

internal partial class Serf
{
    // First the target, then six sectors and up to four extra samples.
    const byte FirstExtra = 7;
    internal const byte SurveyReturn = 11;
    void FinishSample()
    {
        // Roll once at a completed sample, never when previewing a marker.
        if (++state.SurveyStep is >= FirstExtra and < SurveyReturn && Game.RandomInt() < 8192)
            state.SurveyStep = SurveyReturn;
    }
    bool OnSurvey => state.SurveyTarget != Global.INVALID_MAPPOS;

    internal uint SurveyDestination
    {
        get
        {
            // An empty sector is skipped on the next movement tick. Preview
            // the same next spot now so its clickable marker survives reload.
            if (OnSurvey)
                for (byte step = state.SurveyStep; step < SurveyReturn; ++step)
                {
                    uint site = SampleSite(step);
                    if (site != Global.INVALID_MAPPOS) return site;
                }
            return Global.INVALID_MAPPOS;
        }
    }

    uint SampleSite(byte step)
    {
        // Once the sign goes up it occupies the tile. Keep the marker on
        // that sample until the animation actually finishes.
        if (SerfState == State.SamplingGeoSpot) return Position;
        uint center = state.SurveyTarget;
        if (step == 0) return center;
        // Each group in the map spiral holds six rotations. Shuffle the
        // fifteen groups within radius five independently for each sector.
        // No tick-based randomness: a detour or reload must not move a goal.
        uint seed = unchecked(center * 2654435761u + Index * 2246822519u);
        uint sector = ((seed >> 16) + step) % 6;
        uint first = unchecked((seed ^ (sector * 3266489917u)) * 668265263u) >> 16;
        for (uint i = 0; i < 15; i++)
        {
            uint offset = 1 + sector + 6 * ((first + 7 * i) % 15);
            uint site = Game.Map.PositionAddSpirally(center, offset);
            if (Game.CanSurvey(site) && IsSurveyMountain(Game.Map, site)) return site;
        }
        return Global.INVALID_MAPPOS;
    }

    internal void StartSurvey(Inventory stock, uint target)
    {
        state.SurveyTarget = target;
        state.SurveyStep = 0;
        GoOutFromInventory(stock.Index, 0, 6);
    }

    internal bool CancelSurvey(Player owner)
    {
        if (owner == null || SerfType != Type.Geologist || owner != Game.GetPlayer(Player) || Game.GetSerf(Index) != this ||
            !OnSurvey || state.SurveyStep >= SurveyReturn)
            return false;

        if (SerfState == State.ReadyToLeaveInventory &&
            Game.GetInventory(stateData.ReadyToLeaveInventory.InventoryIndex) is { } stock &&
            stock.Player == Player && Game.GetBuilding(stock.Building) is { IsBurning: false } home &&
            home.Position == Position)
        {
            stock.SerfAway();
            if (stock.GetSerfQueueLength() == 0) stock.CancelSerfExit();
            EndSurvey();
            StayIdleInStock(stock.Index);
            return true;
        }

        // Complete an exit or walking step normally. Interrupt sampling before
        // it can place a new sign, then use the existing, saved return leg.
        state.SurveyStep = SurveyReturn;
        if (SerfState == State.SamplingGeoSpot)
        {
            SetState(State.FreeWalking);
            Counter = 0;
        }
        return true;
    }

    void EndSurvey()
    {
        state.SurveyTarget = Global.INVALID_MAPPOS;
        state.SurveyStep = 0;
    }

    internal static bool IsSurveyMountain(Map map, uint site)
    {
        static bool Mountain(Map.Terrain terrain) => terrain is >= Map.Terrain.Tundra0 and <= Map.Terrain.Snow0;
        uint above = map.MoveUpLeft(site);
        return Mountain(map.TypeDown(site)) || Mountain(map.TypeUp(site)) ||
            Mountain(map.TypeDown(above)) || Mountain(map.TypeUp(above)) ||
            Mountain(map.TypeDown(map.MoveLeft(site))) || Mountain(map.TypeUp(map.MoveUp(site)));
    }

    // A* over land, including the wrapping map edges. Resolve equal costs by
    // distance remaining so a long open journey does not flood the whole map.
    internal static bool TrySurveyStep(Map map, uint start, uint goal, bool avoidTraffic, out Direction step,
        HashSet<uint> unreachable = null)
    {
        step = Direction.None;
        if (unreachable?.Contains(start) == true) return false;
        if (start == goal)
            return true;
        if (unreachable == null && !CanPatrolStand(map, goal)) return false;
        // Without a way this floods the whole land, thousands of tiles in one
        // step of a large world. Marks in arrays instead of a dictionary.
        var costs = WagonGroundCache.For(map);
        costs.Begin(start);
        // Total and distance remaining in one number. The order of equal steps
        // decides the way he takes, so the queue is filled exactly as before.
        var open = new PriorityQueue<(uint Position, Direction First, int Cost), long>();
        open.Enqueue((start, Direction.None, 0), 0);
        int visited = 0;
        while (open.TryDequeue(out var node, out _))
        {
            if (node.Position == goal)
            {
                step = node.First;
                return true;
            }
            // A long search is often a hopeless one: see whether the goal lies in a
            // small pocket of its own, among rocks or on an islet.
            if (++visited == 512 && unreachable == null && Enclosed(map, goal, start, avoidTraffic)) return false;
            if (node.Cost > costs.Cost(node.Position))
                continue;

            for (Direction direction = Direction.Right; direction <= Direction.Up; ++direction)
            {
                uint next = map.Move(node.Position, direction);
                int cost = node.Cost + 1;
                if ((costs.Reached(next, out int known) && known <= cost) ||
                    (avoidTraffic && map.HasSerf(next) && next != goal) ||
                    !CanPatrolStand(map, next) || map.RoadSegmentInWater(node.Position, direction))
                    continue;
                int remaining = map.Distance(next, goal);
                costs.Reach(next, node.Position, cost);
                open.Enqueue((next, node.Cost == 0 ? direction : node.First, cost), (long)(cost + remaining) << 32 | (uint)remaining);
            }
        }
        // Several nearby sites can share a disconnected island. A failed
        // search has already exhausted that island for this stock entrance.
        if (unreachable != null)
            for (uint tile = 0; tile < map.TileCount; ++tile)
                if (costs.Reached(tile, out _)) unreachable.Add(tile);
        return false;
    }

    // True only if every way out of the goal is known and none leads to the start.
    static bool Enclosed(Map map, uint goal, uint start, bool avoidTraffic)
    {
        var pocket = new HashSet<uint> { goal };
        var open = new Queue<uint>();
        open.Enqueue(goal);
        while (open.TryDequeue(out uint tile))
            for (var direction = Direction.Right; direction <= Direction.Up; ++direction)
            {
                uint next = map.Move(tile, direction);
                if (map.RoadSegmentInWater(tile, direction)) continue;
                if (next == start || pocket.Count > 512) return false;
                if (CanPatrolStand(map, next) && !(avoidTraffic && map.HasSerf(next)) && pocket.Add(next)) open.Enqueue(next);
            }
        return true;
    }

    bool WalkToSurveyPoint(uint target)
    {
        var map = Game.Map;
        if (!TrySurveyStep(map, Position, target, false, out var direction))
            return false;

        uint next = map.Move(Position, direction);
        if (map.HasSerf(next))
        {
            if (next == target || !TrySurveyStep(map, Position, target, true, out var detour))
            {
                // In a narrow passage, request a normal swap with the approaching worker.
                stateData.FreeWalking.DistanceX = map.DistanceX(Position, next);
                stateData.FreeWalking.DistanceY = map.DistanceY(Position, next);
                HandleSerfFreeWalkingSwitchWithOther(direction);
                return true;
            }
            direction = detour;
        }
        StartWalking(direction, 32, true);
        return true;
    }

    void AdvanceSurvey()
    {
        var map = Game.Map;
        Counter = 0;
        while (state.SurveyStep < SurveyReturn)
        {
            uint site = SampleSite(state.SurveyStep);
            if (Game.CanSurvey(site))
            {
                if (Position == site)
                {
                    SetState(State.SamplingGeoSpot);
                    stateData.FreeWalking.NegDistance1 = 0;
                    Animation = 141;
                    Counter = CounterFromAnimation[Animation];
                    return;
                }
                if (WalkToSurveyPoint(site))
                    return;
            }
            ++state.SurveyStep;
        }

        // Stay on the same return route around obstacles. If the warehouse
        // disappears or stops accepting people, find another reachable one.
        var stocks = Game.SurveyStocks(Game.GetPlayer(Player), Position)
            .Where(flag => flag.AcceptsSerfs())
            .OrderByDescending(flag => flag.Position == state.SurveyTarget);
        foreach (var flag in stocks)
        {
            state.SurveyTarget = flag.Position;
            if (Position == flag.Position)
            {
                if (map.HasSerf(flag.Building.Position))
                {
                    Animation = 85;
                    Counter = 32;
                    return;
                }
                EndSurvey();
                EnterBuilding(-2, false);
                return;
            }
            if (WalkToSurveyPoint(flag.Position))
                return;
        }
        EndSurvey();
        FindInventory();
    }
}
