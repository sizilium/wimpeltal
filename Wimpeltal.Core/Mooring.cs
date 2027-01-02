using System;
using System.Collections.Generic;

namespace Wimpeltal;

// Coming alongside and casting off. Beside every berth runs a lane in free water. A ship arrives
// there parallel to the quay, in one direction or the other, and is hauled in sideways. It leaves
// the same way, so its hull never swings through the quay.
internal sealed partial class Ship
{
    // The berth it makes for or lies at, the field of the lane beside it and the course it lies on.
    internal uint Quay = None, Lane = None;
    internal int QuayCourse = -1;
    // Where the ship is being hauled, sideways or astern. None: it moves under sail.
    internal uint SlideTo = None;

    internal static int Opposite(int course) => (course + 3) % 6;
    // Of the two directions along a quay the one nearer to a heading.
    internal static int Nearer(int course, int heading) =>
        Math.Abs(Arc(heading, Angles[course])) <= 16384 ? course : Opposite(course);
    // Parallel to the quay, whichever way the bow points.
    bool Alongside(int course) => Heading == Angles[course] || Heading == Angles[Opposite(course)];

    // The lane into which a ship at a quay has to be hauled first, or the one it is being hauled to.
    internal uint WayOut
    {
        get
        {
            if (SlideTo != None && SlideTo != Quay) return SlideTo;
            if (Quay != None && (SlideTo == Quay || LiesAt(Quay))) return Lane;
            // Saves of the first test version and ships that were put there.
            return Phase == ShipPhase.Docked && game.SeaPlaceOf(House) is { } place && LiesAt(place.Water) ? game.LaneOf(place) : None;
        }
    }

    void Haul(uint tile)
    {
        SlideTo = tile;
        Elapsed = Speed = Rudder = 0;
    }

    void Slide()
    {
        var (gx, gy) = PlaceOf(SlideTo);
        int left = Length(gx - X, gy - Y);
        Elapsed += StepTicks;
        int pace = Limit(Math.Min(Math.Clamp(left / 70 + 30, 30, 450), 2 * Elapsed));
        Speed = Rudder = 0;
        if (left > pace)
        {
            int x = X + (int)((long)(gx - X) * pace / left), y = Y + (int)((long)(gy - Y) * pace / left);
            if (Ghost == 0 && Closes(x, y))
            {
                // Somebody is in the way. He goes on, or after a while they pass each other.
                Elapsed = 0;
                if ((Waiting += StepTicks) > 60 * Global.TICKS_PER_SEC) { Ghost = 400; Waiting = 0; }
                return;
            }
            (X, Y) = (x, y);
            return;
        }
        (X, Y) = (gx, gy);
        bool into = SlideTo == Quay;
        SlideTo = None;
        Elapsed = Waiting = 0;
        if (into) { Arrive(); return; }
        // Only now the berth is free for the next ship.
        game.FreeBerths(this, Quay);
        if (!Helm && Route.Count == 0) { Destination = None; Phase = ShipPhase.Anchored; }
    }

    // A new ship runs on into free water, stern first as it came down the slip.
    void RunOut()
    {
        uint best = None, at = Position;
        var astern = (Direction)Opposite(Course);
        for (int i = 0; i < 3; i++)
        {
            at = game.Map.Move(at, astern);
            if (!game.Map.IsDeep(at)) break;
            best = at;
        }
        House = 0;
        if (best == None) { Phase = ShipPhase.Anchored; return; }
        Phase = ShipPhase.Sailing;
        Destination = None;
        Haul(best);
    }

    // May the ship swing right round at this place? Land, quays and other ships count.
    bool CanSwing(int x, int y)
    {
        for (int i = 0; i < 12; i++)
            if (Blocks(x + Share(HullHalf, Cos(i * Circle / 12)), y + Share(HullHalf, Sin(i * Circle / 12)), 2 * Unit, out _)) return false;
        // The bowsprit would sweep over a quay: the curve comes in free water.
        if (game.QuayAt(x, y, 60 * Unit, out _)) return false;
        const long wide = 52L * Unit * (52L * Unit);
        if (Ghost == 0)
            foreach (var other in game.Ships)
                if (other != this && other.Afloat && Distance(x, y, other, false) < wide) return false;
        return true;
    }

    // Room to swing round, and from there the next corner can be reached past every shore and quay.
    bool CanGoOn(int x, int y)
    {
        if (!CanSwing(x, y)) return false;
        if (Route.Count == 0) return true;
        var (gx, gy) = PlaceOf(Route[0]);
        int leg = Length(gx - x, gy - y), angle = AngleOf(gx - x, gy - y);
        for (int far = 8 * Unit; far < Math.Min(leg, 160 * Unit); far += 8 * Unit)
            if (Touches(x + Share(far, Cos(angle)), y + Share(far, Sin(angle)), angle, out _)) return false;
        return true;
    }

    // Making room to swing round: 1 ahead, -1 astern. Kept until there is room, so that the ship does not dither.
    // Tries: how often on this voyage. It never goes on for ever.
    internal int Backing, Tries;

    bool Shift()
    {
        if (CanGoOn(X, Y) || Tries > 3 || Waiting > 20 * Global.TICKS_PER_SEC) { Backing = 0; return false; }
        int c = Cos(Heading), s = Sin(Heading);
        bool Free(int far) => !Touches(X + Share(far, c), Y + Share(far, s), Heading, out _) &&
            (Ghost > 0 || !Closes(X + Share(far, c), Y + Share(far, s)));
        if (Backing == 0)
        {
            bool ahead = true, astern = true;
            int back = 0;
            for (int far = 8 * Unit; far <= 128 * Unit && Backing == 0 && (ahead || astern); far += 8 * Unit)
            {
                ahead = ahead && Free(far);
                astern = astern && Free(-far);
                if (ahead && CanGoOn(X + Share(far, c), Y + Share(far, s))) Backing = 1;
                else if (astern && back == 0 && CanGoOn(X - Share(far, c), Y - Share(far, s))) back = -1;
            }
            // Astern only if there is no room ahead.
            if (Backing == 0) Backing = back;
            if (Backing == 0) return false;
            Tries++;
        }
        int step = Backing * 2 * Creep;
        Waiting += StepTicks;
        Speed = Rudder = 0;
        if (!Free(step)) { Backing = 0; return true; }
        X += Share(step, c);
        Y += Share(step, s);
        return true;
    }

    // Turns on its own way, but never with the bow or the stern into a shore or a quay.
    bool Swing(int angle)
    {
        int heading = Heading;
        SteerTo(angle);
        if (Heading == heading || Waiting > 40 * Global.TICKS_PER_SEC || !Touches(X, Y, Heading, out var hit) || Touches(X, Y, heading, out _)) return true;
        // The crew pushes off until there is room.
        Heading = heading;
        Speed = Rudder = 0;
        Waiting += StepTicks;
        PushOff(hit, Shove / 2);
        return false;
    }

    // At this place it would touch another ship and be nearer to it than now.
    bool Closes(int x, int y)
    {
        foreach (var other in game.Ships)
            if (other != this && other.Afloat && Gap(x, y, Heading, other, out _, out _) is var gap && gap < (long)Girth * Girth &&
                gap < Gap(X, Y, Heading, other, out _, out _)) return true;
        return false;
    }

    // Shore or quay under one point of the hull that is `half` wide there.
    bool Blocks(int x, int y, int half, out Contact hit)
    {
        var map = game.Map;
        uint tile = TileAt(x, y), house = map.Quays.GetValueOrDefault(tile);
        if (map.IsSea(tile) && !map.IsEdge(tile) && house == 0) return game.QuayAt(x, y, half, out hit);
        var (tx, ty) = PlaceOf(tile);
        // Right beside a quay it is the quay that gives way.
        for (int d = 0; d < 6 && house == 0; d++) house = map.Quays.GetValueOrDefault(map.Move(tile, (Direction)d));
        hit = new(tx, ty, 0, house);
        return true;
    }
}

public partial class Game
{
    // The quay as it is drawn, seen from the berth: along the ship and towards the house. See harbour.js.
    internal const int QuayHalf = 48, QuayFront = 21, QuayBack = 50;

    static long Cross((int X, int Y) a, (int X, int Y) b) => (long)a.X * b.Y - (long)a.Y * b.X;

    internal uint LaneOf(SeaPlace place) => GetBuilding(place.House) is { } house ? LaneOf(house.Position, place.Water, place.Course) : Ship.None;

    // The field beside a berth on the side of the open water, where a ship can come and go along the quay.
    internal uint LaneOf(uint house, uint water, int course)
    {
        var along = Map.GroundStep(water, Map.Move(water, (Direction)course));
        long inland = Cross(along, Map.GroundStep(water, house));
        uint best = Ship.None;
        (long Out, long Along) most = default;
        for (int d = 0; d < 6; d++)
        {
            uint at = Map.Move(water, (Direction)d);
            var step = Map.GroundStep(water, at);
            long outward = inland > 0 ? -Cross(along, step) : Cross(along, step);
            var rank = (outward, -Math.Abs((long)along.X * step.X + (long)along.Y * step.Y));
            if (outward <= 0 || best != Ship.None && rank.CompareTo(most) <= 0 || !Map.IsDeep(at) || !Fairway.Open(Map, at, course)) continue;
            most = rank;
            best = at;
        }
        return best;
    }

    internal void FreeBerths(Ship ship, uint except = Ship.None)
    {
        foreach (var place in SeaPlaces)
            if (place.Ship == ship.Index && place.Water != except) place.Ship = 0;
    }

    // From the berth to a place at sea, along the quay and towards the house, in 1/1024.
    bool FromBerth(SeaPlace place, int x, int y, out int u, out int v)
    {
        u = v = 0;
        if (place.Kind != Building.Type.Harbour) return false;
        var (bx, by) = Ship.PlaceOf(Map, place.Water);
        if (Math.Abs(x - bx) + Math.Abs(y - by) > 160 * Ship.Unit || GetBuilding(place.House) is not { IsDone: true } house) return false;
        int a = Ship.AngleOfCourse(place.Course), c = Ship.Cos(a), s = Ship.Sin(a);
        var (hx, hy) = Map.GroundStep(place.Water, house.Position);
        u = (int)(((long)c * (x - bx) + (long)s * (y - by)) / 16384);
        v = (int)(((long)c * (y - by) - (long)s * (x - bx)) / 16384);
        if ((long)c * hy - (long)s * hx < 0) v = -v;
        return true;
    }

    internal bool QuayAt(int x, int y, int half, out Ship.Contact hit)
    {
        foreach (var place in SeaPlaces)
            if (FromBerth(place, x, y, out int u, out int v) && Math.Abs(u) < QuayHalf * Ship.Unit + half &&
                v > QuayFront * Ship.Unit - half && v < QuayBack * Ship.Unit)
            {
                hit = new(x, y, 0, place.House);
                return true;
            }
        hit = default;
        return false;
    }

    // A jetty, or the part of a slipway that stands out of the water. See shipyard.js: the
    // waterline lies two fields inland of the floating place.
    internal bool WorksAt(int x, int y, int half, out Ship.Contact hit)
    {
        if (QuayAt(x, y, half, out hit)) return true;
        foreach (var place in SeaPlaces)
        {
            if (place.Kind != Building.Type.Shipyard) continue;
            var (wx, wy) = Ship.PlaceOf(Map, place.Water);
            if (Math.Abs(x - wx) + Math.Abs(y - wy) > 240 * Ship.Unit || GetBuilding(place.House) is not { IsDone: true }) continue;
            var step = Map.GroundStep(place.Water, Map.Move(place.Water, (Direction)place.Course));
            int a = Ship.AngleOfCourse(place.Course), c = Ship.Cos(a), s = Ship.Sin(a), line = step.Y == 0 ? 64 : 71;
            long u = ((long)c * (x - wx) + (long)s * (y - wy)) / 16384, v = ((long)c * (y - wy) - (long)s * (x - wx)) / 16384;
            if (Math.Abs(v) >= 11 * Ship.Unit + half || u <= (line - 16) * Ship.Unit - half || u >= (line + 91) * Ship.Unit) continue;
            hit = new(x, y, 0, place.House);
            return true;
        }
        return false;
    }

    // Deep fields where a passing ship would touch a quay.
    internal HashSet<uint> QuayWater(int wide = 30)
    {
        var fields = new HashSet<uint>();
        foreach (var place in SeaPlaces)
        {
            if (place.Kind != Building.Type.Harbour) continue;
            for (uint i = 1; i < 37; i++)
            {
                uint at = Map.PositionAddSpirally(place.Water, i);
                if (!Map.IsDeep(at)) continue;
                var (x, y) = Ship.PlaceOf(Map, at);
                if (QuayAt(x, y, wide * Ship.Unit, out _)) fields.Add(at);
            }
        }
        return fields;
    }
}
