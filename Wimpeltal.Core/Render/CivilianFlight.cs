using System;
using System.Collections.Generic;
using System.Numerics;

namespace Wimpeltal.Render;

// A local detour, like passing on a road. Keep the actual post, route and
// load reserved. Work in coordinates relative to the duel, including at a seam.
internal struct CivilianFlight
{
    // Both (32,0) and (16,20) are one flat tile. Measure speed and gait in
    // the ground plane, then project the actual movement back for the artist.
    static readonly Vector2 Ground = new(1, MathF.Sqrt(32 * 32 - 16 * 16) / 20);
    const float Walk = 32f / Serf.FlatStepTicks, Sprint = 2.2f * Walk;
    const float Acceleration = Sprint / 18;
    uint last, threat, previousTile;
    Vector2 refuge, previousFeet;
    float steps, speed;
    bool escaping, tracking, sprinting;
    public Vector2 Offset { get; private set; }
    public bool Active => escaping || Offset != default;
    public int Frame { get; private set; }
    public Vector2 Facing { get; private set; }
    public float Lift { get; private set; }
    public float Lean { get; private set; }
    public float Panic { get; private set; }
    public float RunPhase => steps;

    // A real escape has already freed the road. Sprint from the incoming
    // footprint to the safe tile, brake, then look back at the attacker.
    public void Run(Serf.EscapeStep run, uint now)
    {
        this = default;
        sprinting = escaping = true;
        var age = unchecked(now - run.Tick);
        float length = (run.Start * Ground).Length();
        float duration = Math.Clamp(length / (Sprint * 1.4f), 35, 155);
        float t = Math.Clamp((age - 6f) / duration, 0, 1);
        float progress = t * t * (3 - 2 * t);
        Offset = run.Start * (1 - progress);
        Facing = t >= 1 ? run.Start : -run.Start;
        if (Facing.LengthSquared() < .01f) Facing = Vector2.UnitX;
        else Facing /= (Facing * Ground).Length();
        float effort = 4 * t * (1 - t);
        steps = (length * progress / 10) % 1;
        float foot = MathF.Sin(steps * MathF.Tau);
        Lift = effort * foot * foot * 1.3f;
        Lean = effort * Facing.X * .22f;
        Panic = t < 1 ? 1 + Math.Clamp(1 - MathF.Abs(age - 6f) / 10f, 0, 1) : 0;
        Frame = WorkerTurn.Heading(Facing, false) * 8 + (t < 1 ? (int)(steps * 8) : 0);
    }

    internal static Vector2 Delta(Map map, uint from, uint to)
    {
        int dx = map.DistanceX(from, to), dy = map.DistanceY(from, to);
        return new(32 * dx - 16 * dy, 20 * dy - 4 * ((int)map.GetHeight(to) - (int)map.GetHeight(from)));
    }

    public void Update(Game game, uint tile, uint id, Vector2 feet, Vector2 heading,
        List<uint> fights, uint now, Vector2 idleShift = default)
    {
        if (sprinting) this = default;
        if (!Active && fights.Count == 0) { this = default; return; }
        uint elapsed = tracking ? unchecked(now - last) : 1;
        if (elapsed == 0) return;
        // An off-screen worker may have changed tasks many times since the last frame.
        if (elapsed > 120) { this = default; elapsed = 1; }
        var map = game.Map;
        // The simulation continues along the road. Move from the last drawn
        // footprint, not from a new point that has already advanced a step.
        bool passing = heading.LengthSquared() > .001f;
        var start = Active || tracking && passing
            ? Offset + (previousFeet - feet) + (tile == previousTile ? default : Delta(map, tile, previousTile)) : idleShift;
        tracking = true;
        last = now;
        previousTile = tile;
        previousFeet = feet;
        float radius = passing ? 31 : 21;
        bool near = false;
        float best = 1;
        uint chosen = 0;
        Vector2 relative = default;
        foreach (uint centre in fights)
        {
            int dx = map.DistanceX(centre, tile), dy = map.DistanceY(centre, tile);
            if (Math.Abs(dx) > 2 || Math.Abs(dy) > 2) continue;
            var delta = feet + Delta(map, centre, tile);
            float distance = (delta * Ground).LengthSquared() / (radius * radius);
            if (distance >= best) continue;
            best = distance;
            chosen = centre;
            relative = delta;
            near = true;
        }
        if (!near && !Active) return;
        if (passing && !Active) speed = Walk;
        if (!near) relative = feet + Delta(map, threat, tile);
        var ground = new PassingGround(game, near ? chosen : threat, default, avoidRocks: true);
        Vector2 goal = default;
        if (near)
        {
            if (!escaping || threat != chosen || !ground.Allows(refuge))
            {
                threat = chosen;
                // A knight is already registered at the flag during his
                // approach. Leave his last stride clear as well as the flag.
                Vector2 approach = default;
                if (game.GetSerfAtPosition(chosen) is { IsKnight: true, Animation: >= 0 and < 81 } knight)
                {
                    var direction = (Direction)(knight.Animation / 9 % 6);
                    var origin = map.Move(chosen, direction.Reverse());
                    approach = Vector2.Normalize(Delta(map, chosen, origin) * Ground);
                }
                refuge = FindRefuge(ground, relative + start, heading, approach, id);
            }
            // Stay on the same side of both swords throughout the exchange.
            // A passer-by follows the outside of the ellipse and rejoins the road.
            goal = refuge - relative;
            if (passing)
            {
                var axis = Vector2.Normalize(heading * Ground);
                var advance = axis * Vector2.Dot(relative * Ground, axis) / Ground;
                var bypass = Vector2.Lerp(relative, advance + refuge, 1 - best);
                if (ground.Allows(bypass)) goal = bypass - relative;
            }
        }
        escaping = near;
        var step = goal - start;
        float length = (step * Ground).Length();
        // Accelerate during the turn. Leave enough distance to plant both
        // feet at the refuge. A passing worker has a moving target instead.
        float dt = Math.Min(32, elapsed);
        float limit = near ? Sprint : Walk * 1.35f;
        if (!passing) limit = Math.Min(limit, MathF.Sqrt(2 * Acceleration * length));
        float previousSpeed = speed;
        speed += Math.Clamp(limit - speed, -Acceleration * dt, Acceleration * dt);
        float stride = dt * (previousSpeed + speed) * .5f;
        Offset = length <= stride ? goal : start + step * (stride / length);
        if (ground.Restricted && !ground.Allows(relative + Offset))
            Offset = ground.Slide(relative, start, Offset, stride);

        var motion = Offset - start;
        float distanceMoved = (motion * Ground).Length();
        Lift = Lean = 0;
        int phase = 0;
        if (distanceMoved > .001f)
        {
            Facing = motion / distanceMoved;
            // Eight poses cover two footfalls. Shorten the planted phase
            // and raise the body between contacts as the runner speeds up.
            steps = (steps + distanceMoved / 8) % 1;
            phase = (int)(steps * 8);
            float effort = Math.Min(1, distanceMoved / (dt * Sprint));
            float airborne = MathF.Sin(steps * MathF.Tau);
            Lift = effort * airborne * airborne * (near ? .95f : .48f);
            if (near) Lean = Facing.X * effort * (.23f - .04f * airborne * airborne);
        }
        else
        {
            speed = 0;
            Facing = -(relative + Offset);
        }
        Frame = WorkerTurn.Heading(Facing, false) * 8 + phase;
        if (!Active) this = default;
    }

    static Vector2 FindRefuge(PassingGround ground, Vector2 from, Vector2 heading, Vector2 approach, uint id)
    {
        // Prefer a short escape towards the viewer. At a shore or a gate
        // also check both flanks and the complete stride to the chosen spot.
        Vector2 choice = from;
        float best = float.MaxValue;
        var forward = heading == default ? default : Vector2.Normalize(heading * Ground);
        for (int i = 0; i < 16; ++i)
        {
            float angle = i * (MathF.Tau / 16);
            var target = new Vector2(23 * MathF.Cos(angle), 16 * MathF.Sin(angle));
            // A passer needs clearance beside the road. Shortening the
            // approach by choosing a point on the road defeats the detour.
            var delta = (from - target) * Ground;
            var across = delta - Vector2.Dot(forward, delta) * forward;
            float score = across.LengthSquared() - target.Y * 3 +
                Math.Abs(Vector2.Dot(forward, target * Ground)) * 60 +
                Math.Max(0, Vector2.Dot(approach, target * Ground)) * 160 +
                ((id & 1) == 0 ? target.X : -target.X) * 4;
            if (score >= best) continue;
            bool clear = true;
            for (int j = 1; j <= 8; j++)
                if (!ground.Allows(Vector2.Lerp(from, target, j / 8f))) { clear = false; break; }
            if (!clear) continue;
            best = score;
            choice = target;
        }
        return choice;
    }
}
