using System;
using System.Collections.Generic;
using System.Linq;
using Wimpeltal.UI;

namespace Wimpeltal;

internal partial class Flag
{
    // Include a legacy first parcel recorded only in the pickup schedule.
    // Do not count unsorted goods or a load already being lifted.
    internal int AdvisorQueue(Direction direction, Span<uint> destinations)
    {
        int count = 0;
        bool scheduled = IsScheduled(direction);
        int first = scheduled ? (int)ScheduledSlot(direction) : -1;
        for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; i++)
        {
            var slot = state.Slots[i];
            if (slot.Type == Resource.Type.None || slot.DestinationObjectIndex == 0 ||
                slot.DestinationObjectIndex == Index || i == first && PickupInProgress(direction) ||
                slot.Direction != direction && !(slot.Direction == Direction.None && i == first)) continue;
            destinations[count++] = slot.DestinationObjectIndex;
        }
        return count;
    }
}

internal sealed partial class SettlementAdvisor
{
    readonly HashSet<(uint Flag, Direction Direction)> fastRoads = [];

    void MarkFastRoad(Serf worker)
    {
        if (!worker.TryGetTransportAssignment(out var flag, out var dir, out bool pending) ||
            pending || flag.GetOtherEndFlag(dir) is not { } other) return;
        fastRoads.Add((flag.Index, dir));
        fastRoads.Add((other.Index, flag.GetOtherEndDirection(dir)));
    }

    // A road must beat both the routing cost used by goods and the journey
    // time of the fastest existing carrier. Neither comparison charges the
    // old road for a temporary queue or for somebody still on the way.
    int TravelTime(int cost, bool boat, bool fast)
    {
        if (boat) cost = game.BoatRules ? (cost * 2 + 4) / 5 : (cost + 1) / 2;
        else if (fast) cost = (cost * 5 + 7) / 8;
        return cost + RoadCosts.HandOver;
    }

    readonly record struct Way(Flag Previous, Direction First, bool Staffed);
    void Distances(Flag from, RoadCosts costs, Dictionary<uint, Way> roads = null)
    {
        costs.Clear();
        game.FastRoads.Refresh(game);
        costs.Improve(from, 0);
        if (roads != null) roads[from.Index] = new(null, Direction.None, true);
        while (costs.Next(game, out int cost) is { } flag)
        {
            for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
            {
                if (!flag.HasPath(dir) || flag.GetOtherEndFlag(dir) is not { } next ||
                    next.Player != player.Index) continue;
                int length = RoadCosts.OfRoad(flag, dir, goods: true);
                if (roads == null && !game.RulesV52) length = TravelTime(length - RoadCosts.HandOver,
                    flag.IsWaterPath(dir), fastRoads.Contains((flag.Index, dir)));
                if (!costs.Improve(next, cost + length) || roads == null) continue;
                var previous = roads[flag.Index];
                roads[next.Index] = new(flag, flag == from ? dir : previous.First,
                    previous.Staffed && flag.HasTransporter(dir));
            }
        }
    }

    // The same civilian dispatch as Flag.CallTransporter. A sailor brings a
    // boat with him. An accepting warehouse can train one when its reserve
    // is empty. Both endpoints must already be reachable on foot or by ferry.
    bool CanStaff(bool water)
    {
        foreach (var id in stores)
            if (game.GetInventory(id) is { } stock && (stock.AvailableWorkerCount > 0 ||
                stock.HasSerf(water ? Serf.Type.Sailor : Serf.Type.Transporter) ||
                game.GetFlag(stock.Flag).AcceptsSerfs())) return true;
        return false;
    }

    void CheckShortcuts()
    {
        if (!game.RulesV39 || flags.Count < 2 || game.HasPendingBridge(player.Index)) return;
        const int threshold = Serf.OverloadedRoadBacklog;
        Span<uint> destinations = stackalloc uint[Global.FLAG_MAX_RES_COUNT];
        var queues = new List<(Flag Flag, Direction Dir, int Pressure)>();
        foreach (var flag in flags)
        {
            if (flag.ResourceCount < threshold || !passage.Contains(flag.Index)) continue;
            for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
            {
                if (!flag.HasTransporter(dir)) continue;
                int carriers = (int)flag.FreeTransporterCount(dir) + (flag.SerfRequested(dir) ? 1 : 0);
                int load = flag.AdvisorQueue(dir, destinations);
                if (load >= threshold && load - carriers >= 2) queues.Add((flag, dir, load - carriers));
            }
        }
        if (queues.Count == 0) return;
        var nominal = RoadCosts.Rent();
        var time = RoadCosts.Rent();
        try
        {
            var roads = new Dictionary<uint, Way>();
            var demand = new Dictionary<Flag, int>();
            int best = 0, budget = 8;
            AdvisorHint choice = default;
            foreach (var (from, dir, pressure) in queues.OrderByDescending(q => q.Pressure).Take(4))
            {
                roads.Clear();
                demand.Clear();
                Distances(from, nominal, roads);
                int count = from.AdvisorQueue(dir, destinations);
                foreach (uint destination in destinations[..count])
                {
                    if (!roads.TryGetValue(destination, out var way) || way.First != dir || !way.Staffed) continue;
                    // A shared transfer point can bypass the jam even when
                    // the final destinations differ or lie across the map.
                    for (var f = game.GetFlag(destination); f != from; f = roads[f.Index].Previous)
                        if (passage.Contains(f.Index) && f.FreeSlots >= 2 &&
                            map.Distance(from.Position, f.Position) is >= 2 and <= 9)
                            demand[f] = demand.GetValueOrDefault(f) + 1;
                }
                if (demand.Count == 0) continue;
                bool timed = false;
                foreach (var (to, loads) in demand.OrderByDescending(d => d.Value))
                {
                    if (loads < 2 || nominal[to] < (map.Distance(from.Position, to.Position) + 2) *
                        (Serf.FlatStepTicks - 1) + RoadCosts.HandOver) continue;
                    if (budget-- <= 0) break;
                    var road = Pathfinder.FindShortestPath(map, from.Position, to.Position, maxLength: 9);
                    if (!road.Valid) continue;
                    // Verify the exact two taps. A distant tap may branch
                    // onto another road before it reaches the indicated flag.
                    var trace = new Road();
                    trace.Start(from.Position);
                    road = Viewport.FindRoadRoute(player, trace, to.Position);
                    uint end = 0;
                    bool water = false;
                    if (road is not { Valid: true, Length: >= 2 and <= 9 } ||
                        game.CanBuildRoad(road, player, ref end, ref water) != 1 || end != to.Position ||
                        from.HasPath(road.Directions.Last()) || to.HasPath(road.Last.Reverse()) ||
                        !CanStaff(water)) continue;
                    if (!timed)
                    {
                        Distances(from, time);
                        timed = true;
                    }
                    int gain = time[to] - TravelTime((int)road.Cost, water, false);
                    if (nominal[to] <= (game.RulesV52 ? TravelTime((int)road.Cost, water, false) : road.Cost + RoadCosts.HandOver) ||
                        gain < 2 * Serf.FlatStepTicks || gain * 4 < time[to]) continue;
                    // For a similar saving, keep the new stretch short.
                    // One carrier has to make the return journey as well.
                    int score = gain * loads / (2 + (int)road.Length);
                    if (score <= best) continue;
                    best = score;
                    choice = new(water ? "boatShortcut" : "shortcut", from.Position,
                        85 + Math.Min(8, pressure + 2), End: to.Position);
                }
                if (budget <= 0) break;
            }
            if (best > 0) Suggest(choice.Key, choice.Position, choice.Priority, end: choice.End);
        }
        finally
        {
            nominal.Return();
            time.Return();
        }
    }
}
