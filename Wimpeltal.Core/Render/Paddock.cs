using System;
using System.Numerics;

namespace Wimpeltal.Render;

// Per-pen timing uses simulation time so low frame rates still hear the herd.
internal struct PigCalls
{
    uint last, delay;

    internal bool Due(uint now, int count, uint tile)
    {
        if (count == 0)
        {
            delay = 0;
            return false;
        }
        if (unchecked(now - last) < delay) return false;
        bool call = delay != 0;
        uint jitter = unchecked((tile ^ now) * 2654435761u) >> 16;
        last = now;
        delay = call ? (uint)(330 - 16 * count) + jitter % 185 : 35 + jitter % 65;
        return call;
    }
}

// A pen is visual state only. Reserve the short stretch until the animal
// reaches its destination, leaving a place for each possible new arrival.
internal sealed class Paddock(uint site)
{
    struct Pig
    {
        public int From, To, Wait, Duration, Age, Gait, Facing;
        public uint Route, Seed;
        public int Pick(int count)
        {
            Seed = unchecked(1664525u * Seed + 1013904223u);
            return (int)((Seed >> 8) % count);
        }
    }

    readonly Pig[] pigs = new Pig[8];
    int present;
    uint lastTick, reserved;

    // Rear and front corners follow the rounded fence. Keep the feeding aisle free.
    static Vector2 Spot(int i) => new(-16 + i % 4 * 10, -26 + i / 4 * 7);

    internal void Update(uint tick, int count)
    {
        int delta = (int)Math.Min(12u, unchecked(tick - lastTick));
        lastTick = tick;
        while (present > count) reserved &= ~pigs[--present].Route;
        while (present < count)
        {
            ref Pig p = ref pigs[present];
            p = new Pig { Seed = unchecked(site * 2654435761u + tick + (uint)present * 40503u) };
            int slot = p.Pick(12);
            while ((reserved & (1u << slot)) != 0) slot = (slot + 1) % 12;
            p.From = p.To = slot;
            p.Route = 1u << slot;
            reserved |= p.Route;
            p.Wait = 5 + p.Pick(121);
            p.Gait = p.Pick(128);
            p.Facing = p.Pick(3) * 2;
            present++;
        }
        if (delta == 0) return;
        for (int i = 0; i < present; i++)
        {
            ref Pig p = ref pigs[i];
            p.Gait = (p.Gait + delta) % 512;
            if (p.From != p.To)
            {
                p.Age += delta;
                if (p.Age < p.Duration) continue;
                reserved &= ~p.Route;
                p.Facing = (p.To - p.From) switch { 1 => 4, -1 => 0, _ => 2 };
                p.From = p.To;
                p.Route = 1u << p.From;
                reserved |= p.Route;
                p.Wait = p.Pick(4) == 0 ? 5 : 24 + p.Pick(140);
            }
            else if ((p.Wait -= delta) <= 0)
            {
                p.Wait = 12 + p.Pick(35);
                if (BitOperations.PopCount(reserved) >= present + 4) continue;
                ReadOnlySpan<int> dirs = [-4, -1, 1, 4];
                int first = p.Pick(4);
                for (int j = 0; j < 4; j++)
                {
                    int step = dirs[(first + j) % 4], next = p.From + step;
                    if ((uint)next >= 12 || (Math.Abs(step) == 1 && next / 4 != p.From / 4)
                        || (reserved & (1u << next)) != 0) continue;
                    p.To = next;
                    p.Route |= 1u << next;
                    reserved |= p.Route;
                    p.Age = 0;
                    p.Duration = (Math.Abs(step) == 1 ? 78 : 57) + p.Pick(42);
                    break;
                }
            }
        }
    }

    internal (Vector2 Position, int Frame) Pose(int index)
    {
        ref Pig p = ref pigs[index];
        if (p.From == p.To)
            return (Spot(p.From), (5 + p.Facing / 2) * 16 + p.Gait / 8 % 16);
        float t = (float)p.Age / p.Duration;
        int direction = (p.To - p.From) switch { 1 => 4, -1 => 0, _ => 2 };
        int facing = p.Facing + Math.Clamp(direction - p.Facing, -p.Age / 3, p.Age / 3);
        return (Vector2.Lerp(Spot(p.From), Spot(p.To), t * t * (3 - 2 * t)), facing * 16 + p.Age / 2 % 16);
    }
}
