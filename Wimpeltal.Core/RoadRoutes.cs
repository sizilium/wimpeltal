using System;
using System.Collections.Generic;

namespace Wimpeltal;

using word = UInt16;

// Rule 39: ways over the road network are measured by walking time instead of the
// number of roads. Whole numbers only, and ties are broken by the flag index.
internal sealed class RoadCosts
{
    // The hand-over of a good at a flag, about one step.
    internal const int HandOver = Serf.FlatStepTicks;
    // A road of four steps, for limits that are given in roads.
    internal const int UsualRoad = 4 * Serf.FlatStepTicks + HandOver;
    // Its first carrier is still on the way.
    internal const int Unstaffed = 30 * Serf.FlatStepTicks;
    // A walker waits for the boat.
    const int Boat = 4 * Serf.FlatStepTicks;

    // Working memory only, never part of the game's state.
    [ThreadStatic] static Stack<RoadCosts> free;
    internal static RoadCosts Rent()
    {
        free ??= new();
        return free.Count != 0 ? free.Pop() : new RoadCosts();
    }
    internal void Return()
    {
        Clear();
        free.Push(this);
    }

    int[] cost = new int[256], mark = new int[256];
    ulong[] heap = new ulong[64];
    int count, stamp = 1;

    internal void Clear()
    {
        count = 0;
        if (++stamp == int.MaxValue)
        {
            Array.Clear(mark);
            stamp = 1;
        }
    }

    internal int this[Flag flag] => flag.Index < (uint)mark.Length && mark[flag.Index] == stamp ? cost[flag.Index] : int.MaxValue;

    internal bool Improve(Flag flag, int value)
    {
        int i = (int)flag.Index;
        if (i >= mark.Length)
        {
            int size = Math.Max(i + 1, 2 * mark.Length);
            Array.Resize(ref mark, size);
            Array.Resize(ref cost, size);
        }
        if (mark[i] == stamp && cost[i] <= value) return false;
        mark[i] = stamp;
        cost[i] = value;

        if (count == heap.Length) Array.Resize(ref heap, 2 * count);
        ulong key = (ulong)(uint)value << 32 | (uint)i;
        int at = count++;
        while (at > 0 && heap[(at - 1) >> 1] is var above && above > key)
        {
            heap[at] = above;
            at = (at - 1) >> 1;
        }
        heap[at] = key;
        return true;
    }

    // The nearest flag that has not been visited yet.
    internal Flag Next(Game game, out int value)
    {
        while (count != 0)
        {
            ulong top = heap[0], last = heap[--count];
            int at = 0;
            for (int child; (child = 2 * at + 1) < count; at = child)
            {
                if (child + 1 < count && heap[child + 1] < heap[child]) ++child;
                if (heap[child] >= last) break;
                heap[at] = heap[child];
            }
            if (count != 0) heap[at] = last;
            value = (int)(top >> 32);
            uint index = (uint)top;
            if (cost[index] == value && game.GetFlag(index) is { } flag) return flag;
        }
        value = 0;
        return null;
    }

    // Rule 52: a boat covers its road in two fifths of the time, an advanced carrier in
    // five eighths. Several carriers share a road, so their average counts. A walker
    // rides in the boat too, but goes at his own pace on every other road.
    internal static int OfRoad(Flag flag, Direction direction, bool goods)
    {
        int cost = (int)Math.Max(1, flag.GetRoad(direction)?.Cost ?? UsualRoad);
        bool water = flag.IsWaterPath(direction);
        var game = flag.Game;
        if (game.RulesV52)
        {
            if (water) cost = game.BoatRules ? (2 * cost + 4) / 5 : (cost + 1) / 2;
            else if (goods && game.FastRoads.On(flag, direction) is > 0 and var fast)
            {
                int all = 8 * Math.Max(fast, (int)flag.FreeTransporterCount(direction));
                cost = (cost * (all - 3 * fast) + all - 1) / all;
            }
        }
        return cost + (goods ? HandOver : water ? Boat : 0);
    }
}

// How many advanced carriers work on each road. Never part of the game's state: counted
// afresh once in every tick that asks, so a restored match finds the same numbers.
// Between two ticks nothing is kept, because orders and menus may ask there as well.
internal sealed class FastRoads
{
    byte[] count = new byte[1024];
    readonly List<int> used = [];
    bool inTick, counted;

    internal void BeginTick() => (inTick, counted) = (true, false);
    internal void EndTick() => (inTick, counted) = (false, false);

    // Call before every search over the roads.
    internal void Refresh(Game game)
    {
        if (counted || !game.RulesV52) return;
        counted = inTick;
        foreach (int i in used) count[i] = 0;
        used.Clear();
        foreach (var house in game.Buildings)
        {
            if (house.BuildingType != Building.Type.Residence || house.ResidenceOccupant is not { IsAdvancedCarrier: true } carrier ||
                !carrier.TryGetTransportAssignment(out var flag, out var direction, out bool pending) || pending ||
                flag.GetOtherEndFlag(direction) is not { } other) continue;
            Add(flag, direction);
            Add(other, flag.GetOtherEndDirection(direction));
        }
    }

    void Add(Flag flag, Direction direction)
    {
        int i = 6 * (int)flag.Index + (int)direction;
        if (i >= count.Length) Array.Resize(ref count, Math.Max(i + 1, 2 * count.Length));
        if (count[i]++ == 0) used.Add(i);
    }

    internal int On(Flag flag, Direction direction) =>
        6 * (int)flag.Index + (int)direction is var i && i < count.Length ? count[i] : 0;
}

internal partial class Flag
{
    // A road with several goods waiting costs their round trips, a full flag ahead a pause.
    const int FullAhead = 8 * Serf.FlatStepTicks, NearlyFullAhead = 2 * Serf.FlatStepTicks;

    // The next road for a good. Only a flag that is really nearer to the target may be
    // chosen, whatever is waiting there. So a good never turns round because of a jam.
    // False: there is no way. None: the only sensible road gets its carrier soon.
    bool FindGoodsRoad(Flag destination, int slot, bool connectedOnly, out Direction road)
    {
        road = Direction.None;
        Game.FastRoads.Refresh(Game);
        var costs = RoadCosts.Rent();
        try
        {
            costs.Improve(destination, 0);
            int own = -1;
            while (costs.Next(Game, out int cost) is { } flag)
            {
                if (flag == this)
                {
                    own = cost;
                    break;
                }
                for (var d = Direction.Up; d >= Direction.Right; --d)
                {
                    if (flag.OtherEndPoints[(int)d].Flag is not { } other || other.Player != flag.Player) continue;
                    bool staffed = flag.HasTransporter(d);
                    if (!staffed && !connectedOnly && !flag.SerfRequested(d)) continue;
                    costs.Improve(other, cost + RoadCosts.OfRoad(flag, d, goods: true) + (staffed ? 0 : RoadCosts.Unstaffed));
                }
            }
            if (own < 0) return false;

            int best = int.MaxValue;
            for (var d = Direction.Up; d >= Direction.Right; --d)
            {
                if (!HasTransporter(d) || OtherEndPoints[(int)d].Flag is not { } next || next.Player != Player ||
                    costs[next] >= own) continue;
                int length = RoadCosts.OfRoad(this, d, goods: true), total = costs[next] + length;
                int waiting = 0;
                for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; ++i)
                    if (i != slot && state.Slots[i].Type != Resource.Type.None && state.Slots[i].Direction == d) ++waiting;
                total += waiting * 2 * length / Math.Max(1, (int)FreeTransporterCount(d));
                if (next != destination)
                {
                    int places = next.CountFreeSlots();
                    total += places == 0 ? FullAhead : places == 1 ? NearlyFullAhead : 0;
                }
                if (total >= best) continue;
                best = total;
                road = d;
            }
            return true;
        }
        finally { costs.Return(); }
    }

    int CountFreeSlots()
    {
        int free = 0;
        foreach (var slot in state.Slots)
            if (slot.Type == Resource.Type.None) ++free;
        return free;
    }

    // True: the good has its road, or waits for the carrier of the only one.
    bool ScheduleGoodsRoad(Flag destination, int slot)
    {
        if (!FindGoodsRoad(destination, slot, connectedOnly: false, out var road) &&
            !FindGoodsRoad(destination, slot, connectedOnly: true, out road)) return false;
        if (road == Direction.None) state.EndPointFlags |= EndPointFlags.HasUnscheduledResources;
        else TakeRoad(slot, road);
        return true;
    }

    void TakeRoad(int slot, Direction road)
    {
        state.Slots[slot].Direction = road;
        if (!IsScheduled(road))
        {
            // Item is requesting to be fetched
            state.ScheduleOtherEndpoint(road, (byte)slot);
            return;
        }
        var player = Game.GetPlayer(Player);
        var other = ScheduledSlot(road);
        if (PickupPriority(state.Slots[slot], player) <= PickupPriority(state.Slots[other], player) || PickupInProgress(road)) return;
        // This item has the highest priority now
        state.Slots[other].Direction = road;
        state.SetOtherEndpointSlot(road, (byte)slot);
    }

    // Would a good that is carried back find another road at this flag?
    internal bool HasOtherRoad(uint destination, Direction road) =>
        Game.GetFlag(destination) is { } target && target != this &&
        FindGoodsRoad(target, -1, connectedOnly: false, out var other) && other != Direction.None && other != road;
}
