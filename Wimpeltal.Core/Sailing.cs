using System;
using System.Collections.Generic;

namespace Wimpeltal;

// How a ship moves. Place, heading, speed and rudder are whole numbers of their own, so
// that every device of a shared match gets the same curve. All of it happens in steps
// of four ticks, seen from above, where a field is 32 wide and 32 deep.
internal sealed partial class Ship
{
    internal const int Unit = 1024, StepTicks = 4, Circle = 65536;
    // Units of 1/1024 per step. A settler on flat ground makes 512.
    internal const int SmallSail = 620, Cruise = 1280, FullSail = 1792;
    // From here on a blow does damage, and from here on twice as much.
    internal const int HardBlow = 700, HeavyBlow = 1400;
    const int Creep = 130, Shove = 260, HullHalf = 38 * Unit, Girth = 26 * Unit;
    static readonly int[] Paces = { 0, SmallSail, Cruise, FullSail };

    // The middle of the ship on the ground, in 1/1024.
    internal int X, Y;
    internal int Heading, Speed, Rudder;
    // Steering by hand: the sails set, 0 to 3, and the heading to take.
    internal bool Helm;
    internal int Sails, Aim;
    // True from taking the helm until the ship lies still: such a ship can run into something.
    internal bool Loose;
    // Sails down, the ship glides along its way until it lies still.
    internal bool Stopping;
    // Set back by a blow, and steps for which no further blow counts.
    internal int PushX, PushY, Shaken;
    // Steps for which a ship that found no way round slips past the others.
    internal int Ghost;
    // Free water ahead on the way, in 1/1024, looked up now and then.
    internal int Clear = int.MaxValue;

    // ---- Whole-number geometry ----
    static readonly int[] SineTable = MakeSines();
    static int[] MakeSines()
    {
        // A quarter of the circle by its series, in whole numbers.
        var table = new int[1025];
        for (int i = 0; i <= 1024; i++)
        {
            long z = (long)i << 10, zz = z * z >> 20;
            long inner = 83564 - (zz * 4909 >> 20);
            inner = 677343 - (zz * inner >> 20);
            inner = 1647099 - (zz * inner >> 20);
            table[i] = (int)Math.Min(16384, z * inner + (1L << 25) >> 26);
        }
        return table;
    }
    // 16384 is one.
    internal static int Sin(int angle)
    {
        angle &= Circle - 1;
        int half = angle & 32767, q = half > 16384 ? 32768 - half : half, i = q >> 4, rest = q & 15;
        int s = rest == 0 ? SineTable[i] : SineTable[i] + (SineTable[i + 1] - SineTable[i]) * rest / 16;
        return angle >= 32768 ? -s : s;
    }
    internal static int Cos(int angle) => Sin(angle + 16384);
    internal static int AngleOf(long x, long y)
    {
        if (x == 0 && y == 0) return 0;
        long ax = Math.Abs(x), ay = Math.Abs(y);
        int low = 0, high = 16384;
        while (high - low > 1)
        {
            int mid = (low + high) / 2;
            if (ay * Cos(mid) >= ax * Sin(mid)) low = mid; else high = mid;
        }
        int a = ay == 0 ? 0 : ax == 0 ? 16384 : low;
        if (x < 0) a = 32768 - a;
        return (y < 0 ? -a : a) & (Circle - 1);
    }
    internal static int Arc(int from, int to) => ((to - from + Circle * 3 / 2) & (Circle - 1)) - Circle / 2;
    static int Root(long square) => square <= 0 ? 0 : (int)Math.Sqrt(square);
    static int Length(long x, long y) => Root(x * x + y * y);
    static int Share(long length, int part) => (int)(length * part / 16384);

    // The six courses as they lie on the ground.
    static readonly int[] Angles = { 0, 11548, 21220, 32768, 44316, 53988 };
    internal static int AngleOfCourse(int course) => Angles[course];

    internal uint Position => TileAt(X, Y);
    internal int Course
    {
        get
        {
            int best = 0;
            for (int d = 1; d < 6; d++)
                if (Math.Abs(Arc(Heading, Angles[d])) < Math.Abs(Arc(Heading, Angles[best]))) best = d;
            return best;
        }
    }

    // ---- Places ----
    (int X, int Y) PlaceOf(uint tile) => PlaceOf(game.Map, tile);
    internal static (int X, int Y) PlaceOf(Map map, uint tile)
    {
        int wide = (int)map.Columns * 32, row = (int)map.PositionRow(tile), x = ((int)map.PositionColumn(tile) * 32 - row * 16) % wide;
        return ((x < 0 ? x + wide : x) * Unit, row * 32 * Unit);
    }
    uint TileAt(int x, int y) => TileAt(game.Map, x, y);
    internal static uint TileAt(Map map, int x, int y)
    {
        int rows = (int)map.Rows, columns = (int)map.Columns, row = Math.Clamp((y + 16 * Unit) / (32 * Unit), 0, rows - 1);
        int column = (x + row * 16 * Unit + 16 * Unit) / (32 * Unit) % columns;
        return map.Position((uint)(column < 0 ? column + columns : column), (uint)row);
    }
    internal void PutAt(uint tile) => (X, Y) = PlaceOf(tile);
    internal bool LiesAt(uint tile) => (X, Y) == PlaceOf(tile);

    // ---- One step ----
    internal int Loading => Math.Min(Hold, Loaded + Settlers / 2);
    // A damaged ship is slower in everything: way, picking up speed, the rudder and the ropes at the quay.
    int Limit(int speed) => Damage == 0 ? speed : Damage == 1 ? speed * 3 / 4 : speed / 2;
    // A full hold makes everything a third slower.
    int Lazy(int value) => value * (3 * Hold - Loading) / (3 * Hold);
    static int Brake(int speed) => 5 + speed / 512;
    // The curve gets wider the faster the ship is.
    // Rule 76: a ship is heavy. It turns a fifth and gathers way a third slower.
    int Agility(int speed) => Limit(Lazy((speed < 640 ? 120 + speed * 90 / 640 : 210 - (speed - 640) * 50 / 1152) * (game.RulesV76 ? 4 : 5) / 5));

    void SteerTo(int angle)
    {
        int error = Arc(Heading, angle), want = Math.Min(Agility(Speed), Root((game.RulesV76 ? 6L : 8L) * Math.Abs(error)));
        if (Math.Abs(error) < 40 && Math.Abs(Rudder) < 24) { Heading = angle & (Circle - 1); Rudder = 0; return; }
        Rudder += Math.Clamp((error < 0 ? -want : want) - Rudder, game.RulesV76 ? -4 : -5, game.RulesV76 ? 4 : 5);
        Heading = (Heading + Rudder) & (Circle - 1);
    }

    void Trim(int want, bool hard = false)
    {
        want = Limit(want);
        if (Speed < want) Speed += Math.Min(want - Speed, Math.Max(1, Limit(Lazy(game.RulesV76 ? Math.Min(5, 1 + (want - Speed) / 130) : Math.Min(7, 1 + (want - Speed) / 90)))));
        else if (Speed > want) Speed -= Math.Min(Speed - want, hard ? 2 * Brake(Speed) : Brake(Speed));
    }

    // Drifts outwards a little in every curve.
    (int X, int Y) Ahead() => (Share(Speed, Cos(Heading - 7 * Rudder)), Share(Speed, Sin(Heading - 7 * Rudder)));

    internal void Step()
    {
        if (!Afloat) return;
        if (Shaken > 0) Shaken--;
        if (Ghost > 0) Ghost--;
        if (PushX != 0 || PushY != 0) Recoil();
        switch (Phase)
        {
            case ShipPhase.Anchored when Beaching == 1: RunUp(); break;
            case ShipPhase.Sailing when SlideTo != None: Slide(); break;
            case ShipPhase.Sailing when Helm: SteerByHand(); break;
            case ShipPhase.Sailing: FollowRoute(); break;
            case ShipPhase.Docked when game.SeaPlaceOf(House) is { } place && !Alongside(place.Course):
                // Only ships that were put there, as in the first saves of the test version.
                SteerTo(Angles[Nearer(place.Course, Heading)]);
                break;
        }
    }

    // For the tests: a curve and a glide on paper, without shores.
    internal void Turn(int angle) { SteerTo(angle); var (dx, dy) = Ahead(); X += dx; Y += dy; }
    internal void Coast() { Trim(0); var (dx, dy) = Ahead(); X += dx; Y += dy; }

    // ---- By hand ----
    internal bool TakeHelm(int sail, int aim)
    {
        if (!Afloat || Supplying || sail is < 0 or > 3 || sail == 0 && Phase != ShipPhase.Sailing) return false;
        if (Phase != ShipPhase.Sailing) { Lift = -1; LiftTicks = 0; }
        // First off the quay. The wheel turns nothing until the hull is clear of it.
        if (WayOut is var lane && lane != None) { if (SlideTo != lane) Haul(lane); }
        else { SlideTo = None; game.FreeBerths(this); }
        Quay = Lane = None;
        QuayCourse = -1;
        House = 0;
        Route.Clear();
        Landfall = Destination = None;
        ForgetBeach();
        Waiting = Stay = Ghost = 0;
        Stopping = false;
        Phase = ShipPhase.Sailing;
        Helm = Loose = true;
        Sails = sail;
        Aim = aim & (Circle - 1);
        return true;
    }

    void SteerByHand()
    {
        int heading = Heading;
        if (Sails > 0) SteerTo(Aim);
        else if (Speed > 60) SteerTo(Heading + 4 * Rudder);
        else Rudder = 0;
        Trim(Paces[Sails]);
        if (Heading != heading && Touches(X, Y, Heading, out var hit) && !Touches(X, Y, heading, out _))
        {
            // No room to swing round: the shore holds the bow, the crew pushes off.
            Heading = heading;
            Rudder = 0;
            PushOff(hit);
        }
        Glide();
        if (Sails != 0 || Speed != 0) return;
        Helm = Loose = false;
        Rudder = 0;
        Phase = ShipPhase.Anchored;
    }

    // ---- What a hull runs into ----
    internal readonly record struct Contact(int X, int Y, int Side, uint House);

    // Bow, stern and three places between them, against the shore and the jetties.
    bool Touches(int x, int y, int heading, out Contact hit)
    {
        int c = Cos(heading), s = Sin(heading);
        for (int i = 0; i < 5; i++)
        {
            int along = i switch { 0 => HullHalf, 1 => -HullHalf, 2 => HullHalf / 2, 3 => -HullHalf / 2, _ => 0 };
            if (!Blocks(x + Share(along, c), y + Share(along, s), (i < 2 ? 2 : i < 4 ? 9 : 11) * Unit, out hit)) continue;
            long across = (long)c * (hit.Y - y) - (long)s * (hit.X - x);
            hit = hit with { Side = i == 0 ? 0 : i == 1 ? 3 : across < 0 ? 1 : 2 };
            return true;
        }
        // Steered by hand also the bowsprit and the stern gallery stay out of jetties and slipways.
        if (Loose)
            foreach (int along in Ends)
                if (game.WorksAt(x + Share(along, c), y + Share(along, s), 2 * Unit, out hit))
                {
                    hit = hit with { Side = along > 0 ? 0 : 3 };
                    return true;
                }
        hit = default;
        return false;
    }
    static readonly int[] Ends = [54 * Unit, -46 * Unit];
    internal bool Aground => Touches(X, Y, Heading, out _);

    // The nearest two places of two hulls, each made of three round parts.
    static long Gap(int x, int y, int heading, Ship other, out int nx, out int ny)
    {
        long best = long.MaxValue;
        nx = ny = 0;
        int c = Cos(heading), s = Sin(heading), oc = Cos(other.Heading), os = Sin(other.Heading);
        for (int i = -Girth; i <= Girth; i += Girth)
            for (int j = -Girth; j <= Girth; j += Girth)
            {
                int dx = other.X + Share(j, oc) - x - Share(i, c), dy = other.Y + Share(j, os) - y - Share(i, s);
                long square = (long)dx * dx + (long)dy * dy;
                if (square >= best) continue;
                best = square;
                nx = dx;
                ny = dy;
            }
        return best;
    }
    internal bool Overlaps(Ship other) => Gap(X, Y, Heading, other, out _, out _) < (long)Girth * Girth;

    void Glide()
    {
        var (dx, dy) = Ahead();
        int x = X + dx, y = Y + dy;
        if (Loose && Touches(x, y, Heading, out var hit) && !(Touches(X, Y, Heading, out var held) && Away(held, dx, dy)))
        {
            RunAground(hit);
            return;
        }
        if (Ghost == 0)
            foreach (var other in game.Ships)
            {
                if (other == this || !other.Afloat || !Loose && !other.Loose || Math.Abs(other.X - x) + Math.Abs(other.Y - y) > 160 * Unit) continue;
                long gap = Gap(x, y, Heading, other, out int nx, out int ny);
                if (gap >= (long)Girth * Girth || gap >= Gap(X, Y, Heading, other, out _, out _)) continue;
                Ram(other, nx, ny);
                return;
            }
        X = x;
        Y = y;
    }

    bool Away(Contact held, int dx, int dy) => (long)(X - held.X) * dx + (long)(Y - held.Y) * dy > 0;

    void PushOff(Contact hit, int force = Shove)
    {
        int l = Math.Max(1, Length(X - hit.X, Y - hit.Y));
        PushX = (int)((long)(X - hit.X) * force / l);
        PushY = (int)((long)(Y - hit.Y) * force / l);
    }

    // Thrown back, slower with every step.
    void Recoil()
    {
        int x = X + PushX, y = Y + PushY;
        if (Touches(x, y, Heading, out _) && !(Touches(X, Y, Heading, out var held) && Away(held, PushX, PushY))) { PushX = PushY = 0; return; }
        X = x;
        Y = y;
        PushX = PushX * 15 / 16;
        PushY = PushY * 15 / 16;
    }

    static int Blow(int speed) => speed >= HeavyBlow ? 2 : speed >= HardBlow ? 1 : 0;

    void RunAground(Contact hit)
    {
        int level = Shaken > 0 ? 0 : Blow(Speed);
        PushOff(hit, Shove + Speed / 2);
        Speed = Rudder = 0;
        game.Report(new(hit.X, hit.Y, level, Index, 0));
        if (level == 0) return;
        Sails = 0;
        if (hit.House != 0) game.RamHouse(hit.House, level, Owner);
        Hurt(level, hit.Side);
    }

    // Both ships suffer, by the speed at which they close in on each other.
    void Ram(Ship other, int nx, int ny)
    {
        var (ax, ay) = Ahead();
        var (bx, by) = other.Phase == ShipPhase.Sailing ? other.Ahead() : (0, 0);
        int l = Math.Max(1, Length(nx, ny)), closing = (int)(((long)(ax - bx) * nx + (long)(ay - by) * ny) / l);
        int level = Shaken > 0 || other.Shaken > 0 ? 0 : Blow(closing), push = Shove + Math.Max(0, closing) / 2;
        PushX = (int)(-(long)nx * push / l);
        PushY = (int)(-(long)ny * push / l);
        if (other.Phase != ShipPhase.Docked) (other.PushX, other.PushY) = (-PushX, -PushY);
        int mine = SideOf(nx, ny), theirs = other.SideOf(-nx, -ny);
        Speed = Rudder = 0;
        other.Speed /= 3;
        game.Report(new(X + nx / 2, Y + ny / 2, level, Index, other.Index));
        if (level == 0) return;
        Sails = 0;
        Hurt(level, mine);
        other.Hurt(level, theirs);
    }

    // Where a blow from a direction lands: 0 bow, 1 port, 2 starboard, 3 stern.
    internal int SideOf(int dx, int dy)
    {
        int a = Arc(Heading, AngleOf(dx, dy));
        return Math.Abs(a) < 9000 ? 0 : Math.Abs(a) > 23800 ? 3 : a < 0 ? 1 : 2;
    }

    // ---- On its own along a way ----
    // The course on which it has to arrive beside its quay, or -1.
    internal int FinalCourse => Quay != None && Route.Count != 0 && Route[^1] == Lane ? QuayCourse : -1;

    void FollowRoute()
    {
        if (Stopping)
        {
            if (Route.Count != 0) SteerTo(Bearing(out _, out _));
            Trim(0, true);
            Glide();
            if (Speed != 0) return;
            Stopping = Loose = false;
            Rudder = 0;
            Route.Clear();
            Destination = Quay = Lane = None;
            QuayCourse = -1;
            Phase = ShipPhase.Anchored;
            return;
        }
        if (Route.Count == 0) { WaitForWay(); return; }
        if (game.RulesV75) Reconsider();
        var (gx, gy) = PlaceOf(Route[^1]);
        int left = Length(gx - X, gy - Y), final = FinalCourse;
        if (Route.Count == 1 && left < 20 * Unit && Speed <= 340)
        {
            // The last fathoms on ropes, sideways if need be.
            int pull = Math.Max(Creep, Speed - 6), berth = final < 0 ? Heading : Angles[final];
            Speed = pull;
            if (Math.Abs(Arc(Heading, berth)) > 9000 && Shift()) return;
            if (!Swing(berth)) return;
            if (left > pull) { X += (int)((long)(gx - X) * pull / left); Y += (int)((long)(gy - Y) * pull / left); }
            else { X = gx; Y = gy; Speed = 0; }
            if (Speed != 0 || Heading != berth) return;
            Route.Clear();
            Rudder = 0;
            Loose = false;
            // Only aside for another ship: the voyage is not over.
            if (game.RulesV75 && Destination != None && !LiesAt(Destination)) { Speed = Waiting = 0; return; }
            if (final >= 0 && Lane != Quay) Haul(Quay); else Arrive();
            return;
        }
        if ((game.SeaClock + Index) % 5 == 0) Clear = Lookout(out _);
        int course = Bearing(out int corner, out int bend), error = Math.Abs(Arc(Heading, course));
        if (error > 9000 && Speed <= 360 && Shift()) return;
        if (!Swing(course)) return;
        // As fast as the way allows: its end, its bends, shallow water and other ships.
        int speed = Shallow();
        if (Route.Count == 1) speed = Math.Min(speed, Within(left - 14 * Unit, 200));
        else if (bend > 5000) speed = Math.Min(speed, Within(corner - 30 * Unit, bend > 16000 ? 420 : bend > 9000 ? 700 : 1000));
        if (error > 20000) speed = Math.Min(speed, 60);
        // A goal abeam and inside the curve would be circled for ever: dead slow, and the curve gets narrower.
        else if (error > 9000) speed = Math.Min(speed, Route.Count == 1 && left < 80 * Unit ? 60 : 360);
        // Swing round where there is room instead of creeping back into the narrow place.
        if (error > 9000 && Speed <= 360 && !CanSwing(X + Share(16 * Unit, Cos(Heading)), Y + Share(16 * Unit, Sin(Heading)))) speed = 0;
        if (Clear != int.MaxValue) speed = Math.Min(speed, Clear <= 0 ? 0 : Within(Clear, 0));
        Trim(speed, true);
        if (Speed == 0 && Clear <= 0) { Blocked(); return; }
        // Creeping up to the other ship is still waiting.
        if (Speed > 20) Waiting = 0;
        Glide();
    }

    // The speed that can still be taken off over a distance.
    static int Within(int distance, int end) => Math.Max(end, Root(18L * Math.Max(0, distance) + (long)end * end));

    // Towards a place some way ahead on the route, which rounds off every corner.
    int Bearing(out int corner, out int bend)
    {
        int look = 26 * Unit + 26 * Speed;
        while (true)
        {
            bend = 0;
            var (ax, ay) = PlaceOf(Route[0]);
            corner = Length(ax - X, ay - Y);
            if (Route.Count == 1)
            {
                // Beyond the end, so that the ship arrives on its final course.
                if (corner > look || FinalCourse is var final && final < 0) return corner < Unit ? Heading : AngleOf(ax - X, ay - Y);
                int beyond = (look - corner) / 2;
                return AngleOf(ax + Share(beyond, Cos(Angles[final])) - X, ay + Share(beyond, Sin(Angles[final])) - Y);
            }
            var (bx, by) = PlaceOf(Route[1]);
            int next = AngleOf(bx - ax, by - ay);
            bend = Math.Abs(Arc(AngleOf(ax - X, ay - Y), next));
            if (corner > look) return AngleOf(ax - X, ay - Y);
            if (corner < 10 * Unit || (long)(X - ax) * (bx - ax) + (long)(Y - ay) * (by - ay) > 0) { Route.RemoveAt(0); continue; }
            return AngleOf(ax + Share(look - corner, Cos(next)) - X, ay + Share(look - corner, Sin(next)) - Y);
        }
    }

    // Slowly between rocks and along the shore, at full speed only in open water.
    int Shallow()
    {
        int far = 24 * Unit + Speed * 40, room = 9;
        for (int i = 0; i < 4; i++) room = Math.Min(room, game.Map.RoomAt(TileAt(X + Share(far * i / 3, Cos(Heading)), Y + Share(far * i / 3, Sin(Heading)))));
        return room switch { 0 => 300, 1 => 560, 2 => 860, _ => Cruise };
    }

    // ---- Other ships ----
    internal bool Afloat => Built && Phase != ShipPhase.Sinking;

    // Places along the way ahead, every 16 units.
    IEnumerable<(int X, int Y, int Far)> WayAhead(int most)
    {
        int x = X, y = Y, far = 0;
        yield return (x, y, 0);
        if (Helm || Route.Count == 0)
        {
            if (Speed > 0)
                for (far = 16 * Unit; far < most; far += 16 * Unit) yield return (X + Share(far, Cos(Heading)), Y + Share(far, Sin(Heading)), far);
            yield break;
        }
        foreach (uint tile in Route)
        {
            var (gx, gy) = PlaceOf(tile);
            int leg = Length(gx - x, gy - y);
            for (int at = 16 * Unit; at < leg; at += 16 * Unit)
            {
                if (far + at > most) yield break;
                yield return (x + (int)((long)(gx - x) * at / leg), y + (int)((long)(gy - y) * at / leg), far + at);
            }
            far += leg;
            (x, y) = (gx, gy);
            if (far > most) yield break;
            yield return (x, y, far);
        }
    }

    // How far the way is free of other ships. The younger one gives way to the older.
    int Lookout(out Ship inTheWay)
    {
        inTheWay = null;
        if (Ghost > 0 || game.Ships.Count < 2) return int.MaxValue;
        int range = 130 * Unit + (int)((long)Speed * Speed / 18), free = int.MaxValue;
        const long wide = 46L * Unit * (46L * Unit);
        foreach (var other in game.Ships)
        {
            if (other == this || !other.Afloat || Math.Abs(other.X - X) + Math.Abs(other.Y - Y) > 2 * range + 200 * Unit) continue;
            long now = Distance(X, Y, other, false);
            bool yields = other.Phase == ShipPhase.Sailing && other.Speed > 0 && (other.Index < Index || other.Loose);
            foreach (var (x, y, far) in WayAhead(range))
            {
                if (far >= free) break;
                if (far == 0) continue;
                long d = Distance(x, y, other, yields);
                if (d >= wide || d >= now && far < 60 * Unit) continue;
                free = far;
                inTheWay = other;
                break;
            }
        }
        return free == int.MaxValue ? free : Math.Max(0, free - 54 * Unit);
    }

    static long Distance(int x, int y, Ship other, bool course)
    {
        long best = long.MaxValue;
        for (int j = -Girth; j <= Girth; j += Girth)
        {
            long dx = other.X + Share(j, Cos(other.Heading)) - x, dy = other.Y + Share(j, Sin(other.Heading)) - y;
            best = Math.Min(best, dx * dx + dy * dy);
        }
        if (course)
            foreach (var (ox, oy, _) in other.WayAhead(70 * Unit + (int)((long)other.Speed * other.Speed / 36)))
                best = Math.Min(best, (long)(ox - x) * (ox - x) + (long)(oy - y) * (oy - y));
        return best;
    }

    // Lies still before another ship. After a while it looks for a way round, the younger one first.
    void Blocked()
    {
        int patience = (game.Ships.Exists(s => s != this && s.Waiting > 0 && s.Index > Index) ? 12 : 4) * Global.TICKS_PER_SEC, before = Waiting;
        Waiting += StepTicks;
        if (Waiting > 90 * Global.TICKS_PER_SEC) { Ghost = 400; Waiting = 0; Clear = int.MaxValue; return; }
        if (before / patience == Waiting / patience) return;
        Clear = Lookout(out var other);
        if (other == null) return;
        if (game.RulesV75) { Meet(other); return; }
        if (FindWay(Destination, true, Destination == Lane ? QuayCourse : -1, out int arrival) is { Count: > 0 } way)
        {
            var old = (Route, QuayCourse);
            Route = way;
            if (Destination == Lane) QuayCourse = arrival;
            Clear = Lookout(out _);
            if (Clear > 0) return;
            (Route, QuayCourse) = old;
        }
        if (other.Phase == ShipPhase.Anchored) other.MakeWay(this);
        else if (other.Waiting > 0 && other.Index < Index) MakeWay(other);
    }

    // It had made way for another ship. Let that one pass first.
    void WaitForWay()
    {
        Trim(0, true);
        Glide();
        if (Speed > 0) return;
        Rudder = 0;
        if (Destination != None && Destination == Lane && LiesAt(Lane)) { Route = [Lane]; return; }
        if (Destination == None || LiesAt(Destination)) { Arrive(); return; }
        Waiting += StepTicks;
        if (Waiting < 6 * Global.TICKS_PER_SEC) return;
        Waiting = 0;
        if (game.RulesV75)
        {
            if (SomeonePasses()) return;
            int berth = FinalGoal;
            if (WayOn(out int course) is { } ahead)
            {
                Route = ahead;
                if (berth >= 0) QuayCourse = course;
            }
            else Destination = None;
            return;
        }
        int final = Destination == Lane ? QuayCourse : -1;
        if ((FindWay(Destination, true, final, out int arrival) ?? FindWay(Destination, false, final, out arrival)) is { } on)
        {
            Route = on;
            if (final >= 0) QuayCourse = arrival;
        }
        else Destination = None;
    }

    // ---- Where the ship comes to rest if the sails go down now: for the picture only ----
    internal List<(int X, int Y)> Forecast(out bool crash)
    {
        var ghost = new Ship(game, Index, Owner) { X = X, Y = Y, Heading = Heading, Speed = Speed, Rudder = Rudder, Settlers = Settlers, Phase = ShipPhase.Sailing, Loose = Loose };
        Array.Copy(Cargo, ghost.Cargo, Goods);
        ghost.Archers = Archers;
        ghost.Troops.AddRange(Troops);
        ghost.Wounds.AddRange(Wounds);
        var line = new List<(int, int)>();
        crash = false;
        for (int i = 0; i < 900 && ghost.Speed > 0; i++)
        {
            ghost.SteerTo(Helm && Sails > 0 && i < 25 ? Aim : ghost.Heading + 4 * ghost.Rudder);
            ghost.Trim(0);
            var (dx, dy) = ghost.Ahead();
            if (ghost.Touches(ghost.X + dx, ghost.Y + dy, ghost.Heading, out _) || game.Ships.Exists(s => s != this && s.Afloat && ghost.Overlaps(s)))
            {
                crash = ghost.Speed >= HardBlow;
                break;
            }
            ghost.X += dx;
            ghost.Y += dy;
            if (i % 12 == 11) line.Add((ghost.X, ghost.Y));
        }
        line.Add((ghost.X, ghost.Y));
        return line;
    }
}

internal partial class Map
{
    byte[] room;
    // Steps from deep water to the nearest place that does not carry a ship, at most 4.
    internal int RoomAt(uint position)
    {
        if (!Island) return 0;
        if (room == null)
        {
            var found = new byte[TileCount];
            for (uint p = 0; p < TileCount; p++) found[p] = (byte)(IsDeep(p) ? 4 : 0);
            for (int level = 0; level < 3; level++)
                for (uint p = 0; p < TileCount; p++)
                    for (int d = 0; d < 6 && found[p] == 4; d++)
                        if (found[Move(p, (Direction)d)] == level) found[p] = (byte)(level + 1);
            room = found;
        }
        return room[position];
    }
}
