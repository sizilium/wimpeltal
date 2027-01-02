using System;
using System.Collections.Generic;

namespace Wimpeltal;

// Rule 75: two ships in a narrow passage. The way round another ship may only be a little longer than the
// way ahead; otherwise one of them goes back to where there is room, lets the other pass and sails on.
internal sealed partial class Ship
{
    // So many fields more are worth it. Crossing half the sea because someone is in the way is not.
    const int Detour = 24, Strait = 60 * 32 * Unit;

    internal int Fields(List<uint> way)
    {
        int all = 0;
        uint at = Position;
        foreach (uint corner in way) { all += game.Map.Distance(at, corner); at = corner; }
        return all;
    }

    void Meet(Ship other)
    {
        if (FindWay(Destination, true, FinalGoal, out int arrival) is { Count: > 0 } way && Fields(way) <= Fields(Route) + Detour)
        {
            var old = (Route, QuayCourse);
            Route = way;
            if (Destination == Lane) QuayCourse = arrival;
            Clear = Lookout(out _);
            if (Clear > 0) return;
            (Route, QuayCourse) = old;
        }
        if (other.Phase == ShipPhase.Anchored) other.GiveWay(this);
        else if (other.Waiting > 0 && other.Index < Index && !GiveWay(other)) other.GiveWay(this);
    }

    int FinalGoal => Destination == Lane ? QuayCourse : -1;

    // Back to the nearest water beside the course of the other ship.
    bool GiveWay(Ship other)
    {
        if (Phase is not (ShipPhase.Anchored or ShipPhase.Sailing) || Helm || Speed > 0 || Beaching != 0) return false;
        var map = game.Map;
        var lane = new HashSet<uint>();
        foreach (var (x, y, _) in other.WayAhead(Strait))
            for (uint i = 0, at = TileAt(x, y); i < 7; i++) lane.Add(map.PositionAddSpirally(at, i));
        var steps = new Dictionary<uint, int> { [Position] = 0 };
        var open = new Queue<uint>();
        open.Enqueue(Position);
        int tries = 8;
        while (open.TryDequeue(out uint at))
        {
            int step = steps[at] + 1;
            if (step > 2 && !lane.Contains(at) && map.IsDeep(at) &&
                !game.Ships.Exists(s => s != this && s.Built && map.Distance(s.Position, at) < 3) &&
                tries-- > 0 && FindWay(at, true) is { Count: > 0 } way && Fields(way) <= step + Detour)
            {
                Route = way;
                if (Phase == ShipPhase.Anchored)
                {
                    Phase = ShipPhase.Sailing;
                    Destination = at;
                }
                Waiting = 0;
                return true;
            }
            if (step > 60 || tries <= 0) break;
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(at, (Direction)d);
                // Not past the other one.
                if (map.IsDeep(next) && map.Distance(next, other.Position) > 1 && steps.TryAdd(next, step)) open.Enqueue(next);
            }
        }
        return false;
    }

    // Another ship under way still has to come past this place.
    bool SomeonePasses()
    {
        foreach (var other in game.Ships)
        {
            if (other == this || !other.Afloat || other.Phase != ShipPhase.Sailing || other.Speed == 0) continue;
            long now = Length(other.X - X, other.Y - Y);
            if (now > Strait) continue;
            foreach (var (x, y, _) in other.WayAhead(Strait))
                if (Length(x - X, y - Y) < Math.Min(now - 64 * Unit, 160 * Unit)) return true;
        }
        return false;
    }

    // The way on after it had made room: round the others only where that is no detour.
    List<uint> WayOn(out int arrival)
    {
        var round = FindWay(Destination, true, FinalGoal, out int beside);
        var straight = FindWay(Destination, false, FinalGoal, out arrival);
        if (round == null || straight != null && Fields(round) > Fields(straight) + Detour) return straight;
        arrival = beside;
        return round;
    }

    // What once stood in the way may be gone. Every twenty seconds a ship on a long course looks again.
    void Reconsider()
    {
        if (Helm || Stopping || Route.Count < 2 || Route[^1] != Destination || (game.SeaClock + Index * 37) % 250 != 0) return;
        int left = Fields(Route);
        if (left <= game.Map.Distance(Position, Destination) + Detour ||
            FindWay(Destination, false, FinalGoal, out int arrival) is not { Count: > 0 } way || Fields(way) + Detour >= left) return;
        Route = way;
        if (Destination == Lane) QuayCourse = arrival;
    }
}
