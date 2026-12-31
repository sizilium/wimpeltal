using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Wimpeltal.Render;

// Where the knights of a trebuchet are drawn. The simulation only knows the
// tile of the wagon. Here every knight has a post beside it, walks to it from
// his last step on the map and leaves from it. Viewer only: never read by the
// simulation, not saved, and rebuilt at the posts after loading.
internal sealed class SiegeEscorts
{
    internal const int Seats = 6, Winches = 2;
    // Along the drawbar and across the axles, as in siege-machine.js.
    static readonly Vector2[] posts = [new(-22, -12), new(-21, 15), new(12, -20), new(13, 21), new(-6, -23), new(-5, 23)];
    // Out of the picture for this long (8 s): start again at the post.
    const uint Stale = 400;
    const int SubStep = 6;
    const float FramePixels = 1.33f; // as on the road, 24 frames for a tile

    // Step is the gait frame, or -1 while standing. Feet are relative to the
    // tile of the knight in view pixels, the heading lies flat on the ground.
    internal readonly record struct Stand(Vector2 Feet, Vector2 Heading, int Step, bool AtWinch);

    internal sealed class Escort
    {
        internal uint Tile, Tick;
        internal Vector2 Feet, Aim, Speed, Heading, Wander;
        internal float Stride, Reach = 6, Pace = .09f, Grip, Engage;
        internal int Rolls;
        internal bool Walking, Working;
        internal Tribock Wagon;
        // Written back by the machine painting while he works at the handles.
        internal Vector2? Shown;
    }

    sealed class Cart
    {
        internal uint Tick;
        internal bool Known, Rolling, Raised;
        internal Vector2 Offset;
        internal float Bearing, Bed, Spread, Engage;
        internal readonly Serf[] Seat = new Serf[Seats];
    }

    readonly Dictionary<Serf, Escort> escorts = new();
    readonly Dictionary<Tribock, Cart> carts = new();

    internal void Clear()
    {
        escorts.Clear();
        carts.Clear();
    }

    // The view squeezes the ground 8:5.
    static Vector2 Flat(Vector2 v) => new(v.X, v.Y * 1.6f);
    static Vector2 View(Vector2 v) => new(v.X, v.Y * .625f);
    static Vector2 Turn(Vector2 v, float a)
    {
        var (s, c) = MathF.SinCos(a);
        return new(c * v.X - s * v.Y, s * v.X + c * v.Y);
    }
    static float Ease(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
    static float Arc(float a) => MathF.Atan2(MathF.Sin(a), MathF.Cos(a));
    static float Chance(uint seed, int roll)
    {
        uint v = unchecked((seed * 37 + (uint)roll + 1) * 2654435761u);
        v = unchecked((v ^ (v >> 15)) * 2246822519u);
        return (v >> 8) / 16777216f;
    }

    // A guard taking his final step onto the tile of the wagon.
    static bool Arriving(Serf knight) => knight.SerfState == Serf.State.KnightFreeWalking &&
        knight.SiegeTask is { Guard: true, Engine: { Burning: false } engine } && knight.Position == engine.Footprint &&
        knight.Animation is >= 0 and < 81;

    static bool Present(Serf knight) => knight.SiegeTask?.Aboard == true || Arriving(knight);

    Cart CartOf(Game game, Tribock wagon)
    {
        if (!carts.TryGetValue(wagon, out var cart))
        {
            if (carts.Count > 48)
                foreach (var old in carts.Keys.Where(w => !game.Tribocks.Contains(w)).ToArray()) carts.Remove(old);
            carts.Add(wagon, cart = new());
        }
        uint now = game.SimulationTicks;
        if (!cart.Known || cart.Tick != now) Measure(game, wagon, cart);
        cart.Known = true;
        cart.Tick = now;
        // Orders arrive during a pause as well.
        Assign(wagon, cart);
        return cart;
    }

    // The same turntable, outriggers and working phases as motion() in
    // siege-machine.js. The handles themselves stay in the painting.
    static void Measure(Game game, Tribock wagon, Cart cart)
    {
        float Angle(uint target)
        {
            var way = CivilianFlight.Delta(game.Map, wagon.Position, target);
            return MathF.Atan2(27.713f * game.Map.DistanceY(wagon.Position, target), way.X);
        }
        static float Swivel(float from, float to) => MathF.Abs(MathF.Sin((to - from) * .5f)) < .002f ? .13f : .35f;
        static float Toward(float a, float b, float t) => a + t * Arc(b - a);
        var (offset, bearing, _, _) = wagon.DrivePose();
        float p = wagon.PhaseProgress;
        float before = wagon.LastAim == Global.INVALID_MAPPOS ? bearing : Angle(wagon.LastAim);
        float aim = wagon.Target == Global.INVALID_MAPPOS ? bearing : Angle(wagon.Target);
        float raised = wagon.Phase is SiegePhase.Ready or SiegePhase.Winding or SiegePhase.Releasing ? 1 : 0;
        float engage = 0, bed = bearing;
        switch (wagon.Phase)
        {
            case SiegePhase.Deploying:
                raised = p;
                bed = before;
                break;
            case SiegePhase.Packing:
                float align = Swivel(before, bearing) > .2f ? .44f : 0;
                raised = 1 - Math.Clamp((p - align) / (1 - align), 0, 1);
                bed = Toward(before, bearing, align > 0 ? Ease(p / align) : 1);
                break;
            case SiegePhase.Ready:
                bed = before;
                break;
            case SiegePhase.Winding:
                float swivel = Swivel(before, aim);
                bed = Toward(before, aim, Ease(p / swivel));
                engage = Ease((p - swivel + .13f) / .14f);
                break;
            case SiegePhase.Releasing:
                bed = aim;
                engage = 1 - Ease((MathF.Round(p * 84) - 48) / 33);
                break;
        }
        if (wagon.Phase is SiegePhase.Deploying or SiegePhase.Packing)
            engage = Ease(raised / .06f) * (1 - Ease((raised - .936f) / .064f));
        // Packing goes on without a crew, everything else waits for two.
        if (wagon.Guards < Winches && wagon.Phase != SiegePhase.Packing) engage = 0;
        (cart.Offset, cart.Bearing, cart.Bed, cart.Engage) = (offset, bearing, bed, engage);
        cart.Spread = Ease((raised - .105f) / .113f);
        cart.Raised = raised > 0 && !(wagon.Phase == SiegePhase.Packing && raised < .22f);
        cart.Rolling = wagon.Phase == SiegePhase.Moving && !wagon.Fighting && !wagon.Leaderless;
    }

    // Everybody keeps his post while others come and go. A knight on a sortie
    // finds his own again. Only the winches are filled from the flanks.
    static void Assign(Tribock wagon, Cart cart)
    {
        var seat = cart.Seat;
        for (int i = 0; i < Seats; i++)
            if (seat[i] is { } gone && (!gone.IsKnight || gone.SiegeTask is not { Guard: true } order || order.Engine != wagon))
                seat[i] = null;
        int place = 0;
        foreach (var order in wagon.Party)
        {
            if (!order.Guard) continue;
            // Prefer the place in the party. The last one is called out first.
            int wish = place++;
            if (Array.IndexOf(seat, order.Knight) >= 0 || !Present(order.Knight)) continue;
            if (wish >= Seats || seat[wish] != null) wish = Array.IndexOf(seat, null);
            if (wish < 0) wish = Array.FindLastIndex(seat, k => !Present(k));
            if (wish >= 0) seat[wish] = order.Knight;
        }
        for (int i = 0; i < Winches; i++)
        {
            if (seat[i] is { } crew && Present(crew)) continue;
            for (int j = Winches; j < Seats; j++)
                if (seat[j] is { } spare && Present(spare))
                {
                    (seat[i], seat[j]) = (spare, seat[i]);
                    break;
                }
        }
    }

    // The two at the handles, for the painting of the machine.
    internal (Serf Knight, Escort Pose)? Crew(Tribock wagon, int winch) =>
        carts.TryGetValue(wagon, out var cart) && cart.Seat[winch] is { } knight &&
        escorts.TryGetValue(knight, out var pose) && pose.Working && pose.Wagon == wagon ? (knight, pose) : null;

    static Vector2 Anchor(Game game, Tribock wagon, uint tile) =>
        CivilianFlight.Delta(game.Map, tile, wagon.Position) + wagon.DrivePose().Offset;
    internal static Vector2 FromWagon(Game game, Tribock wagon, Escort pose) => pose.Feet - Anchor(game, wagon, pose.Tile);
    internal static void Place(Game game, Tribock wagon, Escort pose, Vector2 feet) =>
        pose.Shown = feet + Anchor(game, wagon, pose.Tile);

    // Called once per picture for each knight. The way he takes on the map is
    // the target of a walk at a human pace, never a new position. Null: draw
    // him as any other knight.
    internal Stand? Follow(Game game, Serf knight, Vector2 onMap, Vector2 facing, Vector2 lane)
    {
        bool aboard = knight.SerfState == Serf.State.TribockGuard, arriving = Arriving(knight);
        bool first = !escorts.TryGetValue(knight, out var e);
        if (first && !aboard && !arriving) return null;
        if (!knight.IsKnight || !aboard && knight.SerfState is not (Serf.State.KnightFreeWalking or Serf.State.Walking or
            (>= Serf.State.KnightEngageDefendingFree and <= Serf.State.KnightAttackingFreeWait)))
        {
            escorts.Remove(knight);
            return null;
        }
        var map = game.Map;
        uint now = game.SimulationTicks, elapsed = 0;
        var task = knight.SiegeTask;
        var wagon = task is { Guard: true } ? task.Engine : e?.Wagon;
        var cart = wagon != null ? CartOf(game, wagon) : null;
        bool attached = task is { Guard: true } && (aboard || arriving);
        int seat = attached ? Math.Max(0, Array.IndexOf(cart.Seat, knight)) : -1;
        var centre = cart == null ? default : CivilianFlight.Delta(map, knight.Position, wagon.Position) + cart.Offset;
        var post = attached ? Post(cart, seat) : default;
        if (first)
        {
            if (escorts.Count > 256)
                foreach (var old in escorts.Where(k => unchecked(now - k.Value.Tick) > Stale).Select(k => k.Key).ToArray())
                    escorts.Remove(old);
            escorts.Add(knight, e = new());
        }
        else elapsed = unchecked(now - e.Tick);
        if (first || elapsed > Stale)
        {
            // Without a machine they wait spread out over the tile it stood on.
            e.Feet = !aboard ? onMap + lane : attached ? centre + View(post) :
                View(Turn(new(17, 0), knight.Index % Seats * MathF.PI / 3));
            e.Aim = e.Feet;
            e.Tile = knight.Position;
            e.Speed = default;
            e.Shown = null;
            e.Working = false;
            e.Walking = !aboard;
            e.Heading = facing != default ? Flat(facing) : attached ? Rest(cart, seat) : new(1, 0);
            elapsed = 0;
            first = true;
        }
        if (e.Tile != knight.Position)
        {
            // Hold the place on the ground when the tile he belongs to changes.
            var shift = CivilianFlight.Delta(map, knight.Position, e.Tile);
            e.Feet += shift;
            e.Aim += shift;
            if (e.Shown is { } shown) e.Shown = shown + shift;
            e.Tile = knight.Position;
        }
        e.Tick = now;
        e.Wagon = wagon;

        // Work at the handles begins at the post and not before. If the crew
        // is broken up, he walks off from where he was last painted.
        bool work = aboard && attached && seat < Winches && cart.Engage > 0;
        if (e.Working && !work)
        {
            e.Aim = e.Feet = e.Shown ?? e.Feet;
            e.Working = false;
            e.Speed = default;
        }
        else if (work && !e.Working && Vector2.Distance(Flat(e.Feet - centre), post) < 2)
        {
            e.Working = true;
            e.Grip = first ? 1 : 0;
        }
        if (!e.Working) e.Shown = null;

        var ahead = cart == null ? default : Opponent(game, knight);
        bool march = aboard && attached && cart.Rolling, hold = aboard && !attached;
        var aim = attached ? centre + View(post + (march ? Turn(e.Wander, cart.Bearing) : default)) : hold ? e.Feet : onMap;
        // On the map he starts underneath the machine. Leave it on the side he
        // is heading for and let that way catch up with him.
        if (!attached && !hold && cart != null &&
            knight.SerfState is Serf.State.KnightFreeWalking or Serf.State.KnightEngageDefendingFree &&
            Unit(cart, Flat(onMap - centre)).Length() < .8f)
        {
            hold = true;
            var way = Flat((ahead != default ? ahead : onMap) - centre);
            if (way.Length() < 3) way = Flat(e.Feet - centre);
            aim = centre + View(Edge(cart, way, 1.12f));
        }

        bool fighting = knight.SerfState is Serf.State.KnightAttackingFree or Serf.State.KnightDefendingFree;
        var from = e.Aim;
        float drift = elapsed == 0 ? 0 : Flat(aim - from).Length() / elapsed;
        for (uint done = 0; done < elapsed;)
        {
            uint dt = Math.Min(elapsed - done, SubStep);
            done += dt;
            var goal = Vector2.Lerp(from, aim, done / (float)elapsed);
            Walk(knight, e, cart, Flat(goal - e.Feet), Flat(e.Feet - centre), dt, march, attached, fighting, drift);
        }
        e.Aim = aim;
        if (e.Working)
        {
            e.Grip = Math.Min(1, e.Grip + elapsed / 60f);
            e.Engage = cart.Engage * Ease(e.Grip);
        }

        if (!attached && !hold && Vector2.Distance(e.Feet, onMap) < .35f)
        {
            escorts.Remove(knight);
            return null;
        }
        bool walking = e.Walking && e.Speed.LengthSquared() > .0004f;
        if (walking) e.Heading = e.Speed;
        else if (attached) e.Heading = Rest(cart, seat);
        else if (ahead != default) e.Heading = Flat(ahead - e.Feet);
        return new(e.Feet, e.Heading, walking ? (int)(e.Stride / FramePixels) & 7 : -1, e.Working);
    }

    static Vector2 Post(Cart cart, int seat)
    {
        var place = posts[seat];
        if (cart.Raised) place.Y += (seat % 2 == 0 ? -1 : 1) * (seat < Winches ? 1 : 4.5f);
        place = Turn(place, seat < Winches ? cart.Bed : cart.Bearing);
        if (seat < Winches) return place;
        // The winches turn with the bed. Make room for the crew.
        for (int i = 0; i < Winches; i++)
        {
            var gap = place - Post(cart, i);
            if (gap.LengthSquared() is > .01f and < 121) place += Vector2.Normalize(gap) * (11 - gap.Length());
        }
        return place;
    }

    // Look along the road on the march and outwards from a raised machine.
    static Vector2 Rest(Cart cart, int seat) => seat < Winches ? Turn(new(1, 0), cart.Bed) :
        Turn(new(1, 0), cart.Bearing + (seat % 2 == 0 ? -1 : 1) * cart.Spread * 1.18f);

    // The opponent who has engaged him from a neighbouring tile.
    static Vector2 Opponent(Game game, Serf knight)
    {
        if (knight.SerfState != Serf.State.KnightEngageDefendingFree) return default;
        foreach (var direction in DirectionCycleCW.CreateDefault())
        {
            uint tile = game.Map.Move(knight.Position, direction);
            if (game.GetSerfAtPosition(tile) is { IsKnight: true, SerfState: Serf.State.KnightEngageAttackingFree
                or Serf.State.KnightEngageAttackingFreeJoin } foe && !game.AreAllies(foe.Player, knight.Player))
                return CivilianFlight.Delta(game.Map, knight.Position, tile);
        }
        return default;
    }

    // An ellipse around the wheels, the shafts and the donkeys. Once the
    // machine is raised, the animals stand aside.
    static (float Middle, Vector2 Size) Body(Cart cart) =>
        (7 * (1 - cart.Spread), new(25 - 6 * cart.Spread, 9.5f + 2.5f * cart.Spread));
    static Vector2 Unit(Cart cart, Vector2 fromWagon)
    {
        var (middle, size) = Body(cart);
        var at = Turn(fromWagon, -cart.Bearing);
        return new Vector2(at.X - middle, at.Y) / size;
    }
    static Vector2 Edge(Cart cart, Vector2 way, float margin)
    {
        var (middle, size) = Body(cart);
        var unit = Turn(way, -cart.Bearing) / size;
        unit = unit.LengthSquared() < .0001f ? new(0, 1) : Vector2.Normalize(unit);
        return Turn(new Vector2(middle, 0) + unit * margin * size, cart.Bearing);
    }

    // The straight line, or the tangent past the machine if it is in the way.
    static Vector2 Course(Cart cart, Vector2 at, Vector2 gap)
    {
        if (cart == null) return Vector2.Normalize(gap);
        var p = Unit(cart, at);
        var line = Unit(cart, at + gap) - p;
        float reach = p.Length(), u = -Vector2.Dot(p, line) / Math.Max(.0001f, line.LengthSquared());
        if (u is <= 0 or >= 1 || reach < .05f || (p + u * line).Length() >= .99f) return Vector2.Normalize(gap);
        float side = p.X * line.Y - p.Y * line.X < 0 ? -1 : 1;
        float bend = reach > 1 ? MathF.Asin(1 / reach) : MathF.PI * .5f + Math.Min(.6f, 2 * (1 - reach));
        return Vector2.Normalize(Turn(Turn(-p / reach, -side * bend) * Body(cart).Size, cart.Bearing));
    }

    static void Walk(Serf knight, Escort e, Cart cart, Vector2 gap, Vector2 at, float dt,
        bool march, bool attached, bool fighting, float drift)
    {
        float distance = gap.Length();
        if (march)
        {
            if (!e.Walking && distance > e.Reach) e.Walking = true;
            else if (e.Walking && distance < 1)
            {
                // He has caught up. Stand easy until the wagon is ahead again
                // and pick another spot near the post for the next few steps.
                e.Walking = false;
                float Roll() => Chance(knight.Index, e.Rolls++);
                e.Reach = 5 + 5 * Roll();
                e.Pace = .07f + .035f * Roll();
                e.Wander = new(-1.5f + 6 * Roll(), -2.4f + 4.8f * Roll());
            }
        }
        else if (distance > (attached ? 1.5f : .01f)) e.Walking = true;
        else if (distance < .25f && drift < .01f) e.Walking = false;
        if (!e.Walking || distance < .0001f)
        {
            e.Speed = default;
            if (!e.Walking) e.Stride = 0;
            return;
        }
        // Turn with the bed of the machine, close a gap at a brisk step and
        // run only over a long way or to a duel.
        float pace = fighting ? .4f : !attached ? .2f : march ? e.Pace :
            drift < .01f ? .135f : Math.Min(.135f, drift + distance * .02f);
        pace = Math.Max(pace, Math.Min(fighting ? .5f : attached ? .21f : .29f, distance * .011f));
        e.Speed += (Course(cart, at, gap) * pace - e.Speed) * Math.Min(1, dt / 9);
        var step = e.Speed * dt;
        // The last bit without inertia, so that he comes to rest on his post.
        if (distance < 1.2f || step.Length() >= distance) step = gap * Math.Min(1, pace * dt / distance);
        e.Feet += View(step);
        e.Stride += step.Length();
    }
}
