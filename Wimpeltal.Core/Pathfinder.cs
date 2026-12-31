/*
 * Pathfinder.cs - Path finder functions
 *
 * Copyright (C) 2012  Jon Lund Steffensen
 * Copyright (C) 2018  Robert Schneckenhaus
 *
 * This file is part of freeserf.net. freeserf.net is based on freeserf.
 *
 * freeserf.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * freeserf.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with freeserf.net. If not, see <http://www.gnu.org/licenses/>.
 */

using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal
{
    using MapPos = System.UInt32;

    internal class Pathfinder
    {
        struct SearchBudget
        {
            // Allow a full size-3 map search and bound work in larger matches.
            const int HeadlessNodeLimit = 4096;
            readonly long? startTime;
            int nodesRemaining;

            public SearchBudget(Map map, bool fixedBudget = false)
            {
                startTime = fixedBudget || map.UseDeterministicPathfinding ? null : Stopwatch.GetTimestamp();
                nodesRemaining = HeadlessNodeLimit;
            }

            public bool TryVisitNode()
            {
                return startTime.HasValue
                    ? Stopwatch.GetElapsedTime(startTime.Value).TotalMilliseconds <= 2 * Global.TICK_LENGTH
                    : nodesRemaining-- > 0;
            }
        }

        public static MapPos FindNearestSpot(Map map, MapPos start, Func<Map, MapPos, bool> searchFunc,
            Func<Map, MapPos, uint> costFunction = null, int maxDistance = int.MaxValue)
        {
            var budget = new SearchBudget(map);
            var pending = new Queue<(MapPos Position, int Distance)>();
            var visited = new HashSet<MapPos> { start };
            pending.Enqueue((start, 0));
            MapPos best = Global.INVALID_MAPPOS;
            long bestCost = long.MaxValue;

            while (pending.TryDequeue(out var node) && node.Distance < bestCost)
            {
                if (!budget.TryVisitNode())
                    break;

                if (searchFunc(map, node.Position))
                {
                    long cost = node.Distance + (node.Distance == 0 ? 0L : costFunction?.Invoke(map, node.Position) ?? 0L);
                    if (cost < bestCost)
                    {
                        best = node.Position;
                        bestCost = cost;
                    }
                }

                if (node.Distance >= maxDistance || node.Distance + 1 >= bestCost)
                    continue;

                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    var next = map.Move(node.Position, direction);
                    if (visited.Add(next))
                        pending.Enqueue((next, node.Distance + 1));
                }
            }

            return best;
        }

        sealed class RoadNode(MapPos position, uint cost, int length, RoadNode parent, Direction direction, bool water)
        {
            public MapPos Position { get; } = position;
            public uint Cost { get; } = cost;
            public int Length { get; } = length;
            public RoadNode Parent { get; } = parent;
            public Direction Direction { get; } = direction;
            public bool Water { get; } = water;
            public RoadNode Alternative;
            public bool Superseded;
        }

        // For a distant tap on a flag, seed the same reverse search with legal
        // junctions on its own land network. Existing road still costs walking
        // time, plus a small hand-off cost to keep close calls direct.
        static IEnumerable<RoadNode> Junctions(Map map, MapPos target, MapPos start, Road traced, uint owner)
        {
            uint limit = StepCost * (uint)Math.Min(Road.MaxLength, 2 * map.Distance(start, target) + 10);
            var costs = new Dictionary<MapPos, uint> { [target] = 0 };
            var queue = new PriorityQueue<MapPos, (uint Cost, MapPos Position)>();
            queue.Enqueue(target, (0, target));
            int remaining = 512;
            while (remaining-- > 0 && queue.TryDequeue(out var position, out var key))
            {
                if (key.Cost != costs[position]) continue;
                if (position != target && !map.HasFlag(position) && map.CanBuildFlag(position, owner))
                    yield return new RoadNode(position, key.Cost + 2 * StepCost, 0, null, Direction.None, false);

                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    if (!map.HasPath(position, direction) || map.RoadSegmentInWater(position, direction)) continue;
                    var next = map.Move(position, direction);
                    if (next == traced.StartPosition || map.HasBuilding(next) || !map.HasOwner(next) ||
                        map.GetOwner(next) != owner || !map.HasPath(next, direction.Reverse())) continue;
                    uint cost = key.Cost + ActualCost(map, position, direction);
                    if (cost + HeuristicCost(map, next, start) > limit ||
                        (costs.TryGetValue(next, out var old) && old <= cost)) continue;
                    costs[next] = cost;
                    queue.Enqueue(next, (cost, next));
                }
            }
        }

        // Length and walking time can favour different routes to the same tile.
        public static Road FindShortestPath(Map map, MapPos start, MapPos end, Road buildingRoad = null,
            int maxLength = int.MaxValue, bool endThere = false, MapPos? blockedPosition = null, bool landOnly = false, uint? joinOwner = null)
        {
            maxLength = Math.Min(maxLength, Road.MaxLength - (int)(buildingRoad?.Length ?? 0));
            if (maxLength < 1 || start == blockedPosition || end == blockedPosition ||
                map.Distance(start, end) > maxLength || buildingRoad?.HasPosition(map, end) == true)
                return new Road();

            var budget = new SearchBudget(map);
            bool? requiredWater = buildingRoad?.Length > 0
                ? map.RoadSegmentInWater(buildingRoad.StartPosition, buildingRoad.Directions.Last())
                : landOnly ? false : null;
            var pending = new PriorityQueue<RoadNode, (uint EstimatedCost, int Order)>();
            var origin = new RoadNode(end, 0, 0, null, Direction.None, false);
            var routes = new Dictionary<(MapPos, bool), RoadNode> { [(end, false)] = origin };
            int order = 0;
            pending.Enqueue(origin, (HeuristicCost(map, start, end), order++));
            if (joinOwner is uint owner && buildingRoad != null && requiredWater != true && map.HasFlag(end))
            {
                foreach (var branch in Junctions(map, end, start, buildingRoad, owner))
                    pending.Enqueue(branch, (branch.Cost + HeuristicCost(map, branch.Position, start), order++));
            }

            while (pending.TryDequeue(out var node, out _))
            {
                if (node.Superseded)
                    continue;

                if (!budget.TryVisitNode())
                    return new Road();

                if (node.Position == start)
                {
                    var solution = new Road();
                    solution.Start(start);
                    for (var step = node; step.Parent != null; step = step.Parent)
                        solution.Extend(map, step.Direction);
                    return solution;
                }

                int length = node.Length + 1;
                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    var next = map.Move(node.Position, direction);
                    if (next == blockedPosition || length + map.Distance(next, start) > maxLength ||
                        !map.IsRoadSegmentValid(node.Position, direction, endThere && node.Parent == null) ||
                        (next != start && (map.HasFlag(next) || buildingRoad?.HasPosition(map, next) == true)))
                        continue;

                    bool water = map.RoadSegmentInWater(node.Position, direction);
                    bool junction = node.Parent == null && node.Position != end;
                    if ((water && (landOnly || junction)) ||
                        (requiredWater.HasValue && water != requiredWater.Value) ||
                        (node.Length != 0 && water != node.Water))
                        continue;

                    uint cost = node.Cost + ActualCost(map, node.Position, direction);
                    // Most tiles have a single viable route. Chain only true
                    // length/cost trade-offs, without a List or captured predicates.
                    routes.TryGetValue((next, water), out var head);
                    var known = head;
                    while (known != null && (known.Cost > cost || known.Length > length))
                        known = known.Alternative;
                    if (known != null) continue;

                    var step = new RoadNode(next, cost, length, node, direction.Reverse(), water);
                    routes[(next, water)] = step;
                    var tail = step;
                    while (head != null)
                    {
                        var following = head.Alternative;
                        head.Alternative = null;
                        if (cost <= head.Cost && length <= head.Length)
                            head.Superseded = true;
                        else
                        {
                            tail.Alternative = head;
                            tail = head;
                        }
                        head = following;
                    }
                    pending.Enqueue(step, (cost + HeuristicCost(map, next, start), order++));
                }
            }

            return new Road();
        }

        internal sealed record FlagNode(Flag Flag, uint Cost, FlagNode Parent, Direction Direction)
        {
            internal bool Settled;
        }

        public static List<Direction> FindShortestRoad(Map map, Flag start, Flag end, out uint totalCost, bool landOnly = false)
        {
            totalCost = uint.MaxValue;
            if (start == null || end == null ||
                start.Position == Global.INVALID_MAPPOS || end.Position == Global.INVALID_MAPPOS)
                return null;

            var node = new RoadSearch(map, end, landOnly).Find(start);
            if (node == null) return null;
            totalCost = node.Cost;
            var solution = new List<Direction>();
            for (var step = node; step.Parent != null; step = step.Parent)
                solution.Add(step.Direction);
            return solution;
        }

        // One reverse Dijkstra frontier per destination, scoped to a single
        // read-only planning pass. Only settled costs may answer later queries.
        internal sealed class RoadSearch
        {
            readonly Map map;
            readonly bool landOnly;
            readonly PriorityQueue<FlagNode, (uint Cost, int Order)> pending = new();
            readonly Dictionary<Flag, FlagNode> routes = new();
            int order;
            SearchBudget budget;

            readonly bool fixedBudget;

            internal RoadSearch(Map map, Flag end, bool landOnly, bool fixedBudget = false)
            {
                this.map = map;
                this.landOnly = landOnly;
                this.fixedBudget = fixedBudget || map.UseDeterministicPathfinding;
                budget = new SearchBudget(map, this.fixedBudget);
                if (end == null || end.Position == Global.INVALID_MAPPOS) return;
                var origin = new FlagNode(end, 0, null, Direction.None);
                routes.Add(end, origin);
                pending.Enqueue(origin, (0, order++));
            }

            internal uint Cost(Flag start) => Find(start)?.Cost ?? uint.MaxValue;

            internal FlagNode Find(Flag start)
            {
                if (start == null || start.Position == Global.INVALID_MAPPOS) return null;
                if (routes.TryGetValue(start, out var cached) && cached.Settled) return cached;
                // Preserve the deterministic node cap across continuations. Real
                // time spent doing other work must not consume a search timeout.
                if (!fixedBudget) budget = new SearchBudget(map);
                while (pending.TryDequeue(out var node, out var priority))
                {
                    if (!ReferenceEquals(routes[node.Flag], node))
                        continue;

                    if (!budget.TryVisitNode())
                    {
                        pending.Enqueue(node, priority);
                        return null;
                    }
                    node.Settled = true;

                    foreach (var direction in DirectionCycleCW.CreateDefault())
                    {
                        if ((landOnly && node.Flag.IsWaterPath(direction)) ||
                            node.Flag.GetRoad(direction) is not { } road ||
                            node.Flag.GetOtherEndFlag(direction) is not { } neighbor)
                            continue;

                        uint cost = node.Cost + road.Cost;
                        if (routes.TryGetValue(neighbor, out var known) && cost >= known.Cost)
                            continue;

                        var step = new FlagNode(neighbor, cost, node, node.Flag.GetOtherEndDirection(direction));
                        routes[neighbor] = step;
                        pending.Enqueue(step, (cost, order++));
                    }
                    if (node.Flag == start) return node;
                }

                return null;
            }
        }

        // A* only charges the base grade here. A gradual climb can avoid the steep-step penalty.
        const uint StepCost = Serf.FlatStepTicks - 1;
        const uint GradeCost = (Serf.UphillTicks + Serf.DownhillTicks) / 2;
        static uint HeuristicCost(Map map, MapPos start, MapPos end) =>
            StepCost * (uint)map.Distance(start, end) +
            GradeCost * (uint)Math.Abs((int)map.GetHeight(start) - (int)map.GetHeight(end));

        internal static uint ActualCost(Map map, MapPos position, Direction direction)
        {
            var otherPosition = map.Move(position, direction);
            int delta = (int)map.GetHeight(otherPosition) - (int)map.GetHeight(position);
            // Both endpoints share a road. Average the outward trip and return.
            int duration = (Serf.WalkingDuration(delta) + Serf.WalkingDuration(-delta)) / 2;
            int rate = Serf.SnowSpeed(map.SnowCover(position, direction));
            return (uint)((duration * Serf.SnowPeriod + rate / 2) / rate - 1);
        }
    }
}
