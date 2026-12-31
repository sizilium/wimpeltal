using System;
using System.Numerics;

namespace Wimpeltal.Render;

// A short visit to the verge. Coordinates are visual only, never fed to
// pathfinding, occupancy or the random number generator of the simulation.
internal enum Pastime { Daisy, Butterfly, Dandelion, Ladybird, Apple, Mug }

internal struct CarrierPastime
{
    internal const int Frames = 32, Walk = 72;
    internal int FrameTicks => Kind is Pastime.Daisy or Pastime.Dandelion ? 13 : 9;
    int Duration => Walk * 2 + Frames * FrameTicks;
    const int Slots = 42;
    internal const int Period = Slots * CarrierRest.SlotTicks;
    internal bool PocketProp => Kind is Pastime.Apple or Pastime.Mug;
    const int MinimumWait = 12 * GameState.DEFAULT_GAME_SPEED * Global.TICKS_PER_SEC;
    const int ReleaseTicks = 76;
    uint firstIdle, lastTick, start, release;
    bool waiting, active, released;
    int side, releasePhase;
    Vector2 returnFrom;
    internal uint Tile { get; private set; }
    internal Pastime Kind { get; private set; }
    internal bool Left => side < 0;
    internal int Age => (int)(lastTick - start);
    internal int Phase => Math.Clamp((Age - Walk) / FrameTicks, 0, Frames - 1);
    internal bool Acting => active && Age >= Walk && Age < Duration - Walk;
    internal bool Active => active;
    internal bool Tracking => waiting || active || released;
    internal bool Returning => Age >= Duration - Walk;
    internal int ReleaseAge => (int)(lastTick - release);
    internal bool ShowProp => PocketProp ? Acting : active && Age < Duration - Walk || released;
    internal int PropPhase => released ? releasePhase : Phase;
    internal int WalkFrame => (Returning != Left ? 24 : 0) +
        Math.Clamp(((Returning ? Age - Duration + Walk : Age) - 18) * 8 / (Walk - 18), 0, 7);
    static float Unit(float x) => Math.Clamp(x, 0, 1);
    static float Ease(float x) => x * x * (3 - 2 * x);
    internal Vector2 Displacement
    {
        get
        {
            if (!active) return released ? returnFrom * (1 - Ease(Unit(ReleaseAge / 36f))) : default;
            float amount = Returning ? 1 - Unit((Age - Duration + Walk - 18) / (float)(Walk - 18))
                : Unit((Age - 18) / (float)(Walk - 18));
            return new Vector2(side * 4, 3.5f) * Ease(amount);
        }
    }

    // Replace a normal pacing slot at most once per ~94 seconds. Mix the
    // workers' slots so a newly built route never synchronises the carriers.
    internal void Update(uint now, uint id, uint tile, bool idle, CarrierRest rest, Game game)
    {
        if (now - lastTick > 64) this = default; // off-screen or newly loaded
        if (active && (!idle || Tile != tile))
        {
            returnFrom = Displacement;
            releasePhase = Age < Walk ? -1 : Age >= Duration - Walk ? Frames : Phase;
            active = false;
            released = true;
            release = now;
        }
        lastTick = now;
        if (released && now - release >= ReleaseTicks) released = false;
        if (active && Age >= Duration) active = false;
        if (!idle) { waiting = false; return; }
        if (!waiting) { firstIdle = now; waiting = true; }
        if (active || now - firstIdle < MinimumWait || rest.Gesture != -1 ||
            rest.WalkTick % CarrierRest.SlotTicks >= 16) return;

        uint hash = unchecked(id * 2654435761u);
        uint slot = unchecked(now + (hash >> 12) % (12 * CarrierRest.SlotTicks)) / CarrierRest.SlotTicks;
        if (slot % Slots != 5 + 6 * ((hash >> 7) % (Slots / 6))) return;
        // Only on open grass, away from bends around buildings and paths
        // running through the chosen verge. Never walk into an obstacle.
        var map = game.Map;
        var direction = rest.Left ? Direction.Down : Direction.DownRight;
        uint near = map.Move(tile, direction);
        if (map.HasPath(tile, direction) || map.GetObject(near) != Map.Object.None ||
            map.Paths(near) != 0 || map.HasSerf(near) || !game.CanBuildSmall(tile) ||
            RoadCurve.AtTile(game, tile) != 0 || Math.Abs((int)map.GetHeight(near) - (int)map.GetHeight(tile)) > 1)
            return;
        // Keep flowers in half of the visits despite adding two activities.
        ReadOnlySpan<Pastime> cycle = [Pastime.Daisy, Pastime.Apple, Pastime.Dandelion, Pastime.Butterfly,
            Pastime.Daisy, Pastime.Mug, Pastime.Dandelion, Pastime.Ladybird];
        Begin(now, tile, cycle[(int)((slot / Slots + hash) % cycle.Length)], rest.Left);
    }

    void Begin(uint now, uint tile, Pastime kind, bool left)
    {
        start = lastTick = now;
        Tile = tile;
        side = left ? -1 : 1;
        Kind = kind;
        active = true;
    }

    internal static float TossHeight(float frame)
    {
        float t = Unit((frame - (frame < 15 ? 6 : 16)) / 8);
        return 4 * t * (1 - t) * (frame < 15 ? 9 : 11);
    }

    // The grip and the object use the same coordinates, even when an order
    // interrupts a lift. A planted stem is only dropped once actually picked.
    internal static (int Lean, Vector2 Hand) Pose(Pastime kind, int frame)
    {
        var low = new Vector2(4.7f, -2.2f);
        var rest = new Vector2(0, -3);
        if (kind == Pastime.Apple)
        {
            float show = Ease(Unit(frame / 5f)) * Ease(Unit((31 - frame) / 6f));
            float dip = MathF.Min(1, TossHeight(frame) * .22f);
            var palm = new Vector2(4.85f, -8.6f + 2.3f * dip);
            return (show > .5f ? 1 : 0, Vector2.Lerp(rest, palm, show));
        }
        if (kind == Pastime.Mug)
        {
            float sip = Ease(Unit(frame / 10f)) * Ease(Unit((31 - frame) / 9f));
            return (sip > .9f ? -1 : 0, Vector2.Lerp(rest, new Vector2(3.25f, -10.45f), sip));
        }
        var high = kind switch
        {
            Pastime.Butterfly => new Vector2(5, -9),
            Pastime.Ladybird => new Vector2(5.4f, -7.7f),
            Pastime.Dandelion => new Vector2(5.6f, -9.2f),
            _ => new Vector2(5.35f, -8.75f)
        };
        float reach = Ease(Unit(frame / 6f)), raise = Ease(Unit((frame - 7) / 8f));
        float lower = Ease(Unit((frame - 23) / 8f));
        var hand = kind == Pastime.Butterfly ? Vector2.Lerp(rest, high, reach) :
            Vector2.Lerp(Vector2.Lerp(rest, low, reach), high, raise);
        float bend = kind == Pastime.Butterfly ? reach : reach * (3 - 2 * raise);
        return ((int)MathF.Round(bend * (1 - lower)), Vector2.Lerp(hand, rest, lower));
    }
}
