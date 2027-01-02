using System;
using System.Collections.Generic;

namespace Wimpeltal;

// Water that carries a ship of three fields. Nothing here ever changes during
// a match: the sea is terrain, and everything follows from it.
internal partial class Map
{
    bool[] deep;
    int[] waters;
    // The open sea, as against a bay that is cut off.
    internal int LargestWaters { get; private set; } = -1;

    // Sea on all sides, and not at the seam of the world.
    internal bool IsDeep(uint position) => Island && (deep ??= FindDeep())[position];

    bool[] FindDeep()
    {
        var found = new bool[TileCount];
        for (uint p = 0; p < TileCount; p++)
        {
            bool sea = IsSea(p) && !IsEdge(p);
            for (int d = 0; d < 6 && sea; d++) sea = IsSea(Move(p, (Direction)d));
            found[p] = sea;
        }
        return found;
    }

    // Two places are joined by water if their numbers are equal. -1: no ship gets there.
    internal int WatersAt(uint position)
    {
        if (!Island) return -1;
        if (waters == null)
        {
            waters = new int[TileCount];
            Array.Fill(waters, -1);
            var open = new Queue<uint>();
            int number = 0, most = 0;
            for (uint start = 0; start < TileCount; start++)
            {
                if (waters[start] >= 0 || !IsDeep(start)) continue;
                waters[start] = number;
                open.Enqueue(start);
                int size = 0;
                while (open.TryDequeue(out uint p))
                {
                    size++;
                    for (int d = 0; d < 6; d++)
                    {
                        uint next = Move(p, (Direction)d);
                        if (waters[next] >= 0 || !IsDeep(next)) continue;
                        waters[next] = number;
                        open.Enqueue(next);
                    }
                }
                if (size > most) { most = size; LargestWaters = number; }
                number++;
            }
        }
        return waters[position];
    }

    // Land and water that belong to a yard or a harbour: slipway, quay and jetty.
    internal readonly Dictionary<uint, uint> Quays = new();
    internal bool IsQuay(uint position) => Quays.Count != 0 && Quays.ContainsKey(position);

    // Room for a flag, whoever owns the land.
    internal bool CanBuildFlagGround(uint position)
    {
        if (GetObject(position) != Object.None || IsInWater(position)) return false;
        for (int d = 0; d < 6; d++)
            if (GetObject(Move(position, (Direction)d)) == Object.Flag) return false;
        return true;
    }

    // Steps on the ground, seen from above. One field is 32 wide and 32 deep.
    internal (int X, int Y) GroundStep(uint from, uint to)
    {
        int y = DistanceY(from, to);
        return (32 * DistanceX(from, to) - 16 * y, 32 * y);
    }
}

// The way of a ship. A course is part of every place, so that a ship sails
// wide curves: at most one of six points per field. Only where there is no
// room for a curve it is rowed round on the spot, which costs a lot of time.
// Across open water the corners are then joined by straight lines.
internal static class Fairway
{
    const int Enclosure = 60, Field = 8, Ahead = 12, Curve = 2, Shallows = 3, Spot = 48, Danger = 48, Sharp = 14000;

    internal static int Turn(int from, int to) => (to - from + 9) % 6 - 3;

    // A place can only be reached along a course, one way or the other, if the field before it carries a ship.
    internal static bool Open(Map map, uint end, int course) =>
        map.IsDeep(map.Move(end, ((Direction)course).Reverse())) || map.IsDeep(map.Move(end, (Direction)course));

    // Fields from start (not included) to end. Null: no way.
    // avoid: fields that other ships hold at the moment.
    // danger: water that is only crossed if the way round is several times as long.
    // narrow: beside a quay, where a ship only goes ahead and never swings round.
    internal static List<uint> Find(Map map, uint start, int course, uint end, Func<uint, bool> avoid = null, int final = -1, HashSet<uint> narrow = null, HashSet<uint> danger = null)
    {
        if (end >= map.TileCount || !map.IsDeep(end) || !map.IsDeep(start) ||
            map.WatersAt(start) != map.WatersAt(end) || start == end || final >= 0 && !Open(map, end, final) ||
            avoid != null && Enclosed(map, start, end, avoid, final)) return null;
        int states = (int)map.TileCount * 6;
        if (seen == null || seen.Length < states) (seen, done, costs, cameFrom, search) = (new int[states], new int[states], new int[states], new int[states], 0);
        if (++search == int.MaxValue) { Array.Clear(seen); Array.Clear(done); search = 1; }
        var open = waiting ??= new();
        open.Clear();
        int order = 0, goal = -1, first = (int)start * 6 + course;
        (seen[first], costs[first], cameFrom[first]) = (search, 0, -1);
        open.Enqueue((first, 0), 0);
        while (open.TryDequeue(out var at, out _))
        {
            // Every place once. Coming back for a slightly better way took ten times as long in narrow waters.
            if (done[at.State] == search) continue;
            done[at.State] = search;
            uint tile = (uint)at.State / 6;
            int heading = at.State % 6;
            if (tile == end && (final < 0 || heading % 3 == final % 3)) { goal = at.State; break; }
            bool tight = narrow != null && narrow.Contains(tile);
            for (int d = 0; d < 6; d++)
            {
                int turn = Math.Abs(Turn(heading, d));
                if (turn > 1 && tight) continue;
                uint next = map.Move(tile, (Direction)d);
                if (!map.IsDeep(next)) continue;
                // A little distance from every shore looks better and is safer.
                int cost = at.Cost + Field + (turn <= 1 ? turn * Curve : Curve + (turn - 1) * Spot) + Shallows * (4 - map.RoomAt(next)) +
                    (danger != null && danger.Contains(next) ? Danger : 0);
                int state = (int)next * 6 + d;
                if (done[state] == search || seen[state] == search && costs[state] <= cost || avoid != null && avoid(next)) continue;
                (seen[state], costs[state], cameFrom[state]) = (search, cost, at.State);
                // The older one first among equals. The way ahead counts a little more than it costs at
                // least: a good way is enough, and the best one would take a look at the whole sea.
                open.Enqueue((state, cost), (long)(cost + Ahead * Steps(map, next, end)) << 32 | (uint)++order);
            }
        }
        if (goal < 0) return null;
        var path = new List<uint>();
        for (; cameFrom[goal] >= 0; goal = cameFrom[goal]) path.Add((uint)goal / 6);
        path.Reverse();
        return path;
    }

    // Ships or quays lie all around the end. Seen from there it takes a few fields to find out,
    // seen from the start the whole sea.
    static bool Enclosed(Map map, uint start, uint end, Func<uint, bool> avoid, int final)
    {
        var near = new List<uint>(Enclosure + 6);
        if (final < 0) near.Add(end);
        // Beside a quay only the fields before and behind lead to it.
        else
            foreach (var d in new[] { (Direction)final, ((Direction)final).Reverse() })
            {
                uint next = map.Move(end, d);
                if (next == start) return false;
                if (map.IsDeep(next) && !avoid(next)) near.Add(next);
            }
        for (int i = 0; i < near.Count; i++)
        {
            if (near.Count > Enclosure) return false;
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(near[i], (Direction)d);
                if (next == start) return false;
                if (map.IsDeep(next) && !avoid(next) && !near.Contains(next)) near.Add(next);
            }
        }
        return true;
    }

    // Scratch space of Find, kept because a search may look at the whole sea. A place counts
    // as visited while its number is the one of the running search.
    [ThreadStatic] static int[] seen, done, costs, cameFrom;
    [ThreadStatic] static int search;
    [ThreadStatic] static PriorityQueue<(int State, int Cost), long> waiting;

    // Only the corners of a way. Nowhere closer to the shore than the way itself.
    internal static List<uint> Straighten(Map map, uint start, List<uint> way, Func<uint, bool> avoid, int final)
    {
        var corners = new List<uint>();
        uint from = start;
        // The last field before a jetty keeps its course.
        int last = way.Count - 1, tail = final >= 0 && way.Count > 2 ? last - 1 : last;
        int berth = tail < last ? AngleTo(map, way[tail], way[last]) : 0;
        for (int i = 0; i <= last;)
        {
            int far = i;
            if (i <= tail)
                for (int step = tail; step > i; step -= Math.Max(1, (step - i) / 6))
                    // Not straight up to the quay and round right beside it: the curve of the way stays.
                    if (!(step == tail && tail < last && Math.Abs(Ship.Arc(AngleTo(map, from, way[step]), berth)) > Sharp) && Clear(map, from, way[step], avoid, way, i, step)) { far = step; break; }
            corners.Add(from = way[far]);
            i = far + 1;
        }
        return corners;
    }

    static int AngleTo(Map map, uint from, uint to)
    {
        var (ax, ay) = Ship.PlaceOf(map, from);
        var (bx, by) = Ship.PlaceOf(map, to);
        return Ship.AngleOf(bx - ax, by - ay);
    }

    internal static bool Clear(Map map, uint from, uint to, Func<uint, bool> avoid, List<uint> way = null, int first = 0, int last = -1)
    {
        int room = Math.Min(3, map.RoomAt(from));
        for (int i = first; i <= last; i++) room = Math.Min(room, map.RoomAt(way[i]));
        var (ax, ay) = Ship.PlaceOf(map, from);
        var (bx, by) = Ship.PlaceOf(map, to);
        long dx = bx - ax, dy = by - ay;
        int steps = (int)(Math.Max(Math.Abs(dx), Math.Abs(dy)) / (8 * Ship.Unit)) + 1;
        for (int i = 1; i <= steps; i++)
        {
            uint at = Ship.TileAt(map, (int)(ax + dx * i / steps), (int)(ay + dy * i / steps));
            if (map.RoomAt(at) < Math.Max(1, room) || avoid != null && avoid(at)) return false;
        }
        return true;
    }

    // Never shorter than the map says: a ship does not cross the seam.
    static int Steps(Map map, uint from, uint to) => map.Distance(from, to);

    internal static int CourseTo(Map map, uint from, uint to)
    {
        for (int d = 0; d < 6; d++)
            if (map.Move(from, (Direction)d) == to) return d;
        return -1;
    }

    // The nearest field where a ship can lie, seen from a place on shore or at sea.
    internal static uint Nearest(Map map, uint place, int radius, Func<uint, bool> allowed = null)
    {
        uint count = (uint)(3 * radius * (radius + 1) + 1);
        for (uint i = 0; i < count; i++)
        {
            uint at = map.PositionAddSpirally(place, i);
            if (map.IsDeep(at) && (allowed == null || allowed(at))) return at;
        }
        return Global.INVALID_MAPPOS;
    }
}
