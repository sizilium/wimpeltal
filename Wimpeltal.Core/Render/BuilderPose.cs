using System;

namespace Wimpeltal.Render;

// One work order starts and ends at the door. Calculate the whole motion from
// the saved work counter, so camera changes never reroll a path mid-stride.
internal readonly record struct BuilderPose(float X, float Y, int WalkFrame, bool FaceLeft,
    int Cycle = 0, int Phase = 0, int SwingEnd = 0, int FrameTicks = 0, float Lift = 0)
{
    internal static BuilderPose For(Serf worker, out int remaining)
    {
        var site = worker.GetBuilding();
        // A bridge can grow while a single swing is in progress. Its planking
        // moves the anchor, never the local sequence of steps.
        uint stage = worker.BuildingBowTower && site != null ? (uint)site.BowProgress : site?.Progress ?? 0;
        remaining = worker.Counter;
        if (site is { IsDone: false, SiegeDamage: > 0, RepairWorker: true } && worker.Animation == 102)
        {
            // A damaged site polls for repair every 32 ticks. Its own builder
            // still needs complete swings, independent of those short polls.
            uint clock = worker.Game.SimulationTicks;
            uint interval = (uint)worker.AnimationDuration;
            stage = clock / interval;
            remaining = (int)(interval - 1 - clock % interval);
        }
        uint seed = unchecked((worker.Index * 7919 + worker.Position * 67 + stage * 11 +
            (uint)worker.Animation) * 2654435761u);
        seed ^= seed >> 16;
        int reach = worker.BuildingBridge ? 4 : worker.BuildingBowTower ?
            site?.BuildingType is Building.Type.Hut or Building.Type.Tower ? 10 : 6 :
            site?.IsMonument == true ? 18 :
            worker.Game.Map.GetObject(worker.Position) == Map.Object.SmallBuilding ? 10 :
            site?.BuildingType is Building.Type.Fortress or Building.Type.TrainingArena or Building.Type.Stock or Building.Type.Harbour or Building.Type.Shipyard ? 17 : 14;
        return At(worker.AnimationDuration, remaining, seed, reach);
    }

    internal static BuilderPose At(int duration, int remaining, uint seed, int reach)
    {
        // Fractions of the usable front rail, in sixteenths. Work from one
        // end, double back for a fastening, or alternate between two uprights.
        ReadOnlySpan<int> stations = (seed % 6) switch
        {
            0 => [0, -14, -6, 10, 0],
            1 => [0, -9, 12, 0],
            2 => [0, 7, 15, -5, -13, 0],
            3 => [0, 14, 5, -8, 0],
            4 => [0, -6, -15, 5, 12, 0],
            _ => [0, -13, 4, 14, 0]
        };
        int direction = (seed & 16) == 0 ? 1 : -1;
        float unit = reach * direction / 16f;
        int stops = stations.Length - 1;
        int turn = (int)(seed >> 8) % stops;
        int Strokes(int i) => 1 + ((i + turn) % stops + 1) % 3 + (duration >= 768 && i % 2 == 0 ? 1 : 0);
        int walk = 0, swings = 0;
        for (int i = 0; i < stops; ++i)
        {
            walk += 14 + (int)Math.Abs(3 * unit * (stations[i+1] - stations[i]));
            swings += Strokes(i);
        }
        // Quantise only full hammer arcs. The few spare ticks lengthen the
        // steps, so there is no truncated rebound when a new order starts.
        int budget = (duration - walk) / 8;
        int spare = duration - walk - budget * 8;
        int cursor = duration;
        int stroke = 0;
        float depth = reach <= 6 ? .55f : 2.1f;
        for (int i = 0; i < stops; ++i)
        {
            float from = unit * stations[i], to = unit * stations[i+1];
            int stride = 14 + (int)Math.Abs(3 * (to - from)) + spare / stops + (i < spare % stops ? 1 : 0);
            cursor -= stride;
            if (remaining >= cursor)
            {
                float u = Math.Clamp(1 - (remaining - cursor + 1f) / stride, 0, 1);
                float t = u * (.45f + .55f * u * (3 - 2 * u));
                float x = from + (to - from) * t;
                float y = depth * (2 * t * (1 - t) - Math.Abs(x) / reach);
                float gait = t * (Math.Abs(to - from) > 13 ? 2 : 1);
                float lift = .16f * (1 - MathF.Cos(4 * MathF.PI * gait));
                return new(x, y, (from > to ? 24 : 0) + ((int)(gait * 8) & 7), false, Lift: lift);
            }
            for (int n = 0; n < Strokes(i); ++n, ++stroke)
            {
                int ticks = (stroke + 1) * budget / swings - stroke * budget / swings;
                cursor -= 8 * ticks;
                if (remaining < cursor) continue;
                // A compact tap, a high fastening and a low joint have distinct
                // grips, arcs and sound contacts, even at the same upright.
                int cycle = (int)(((seed >> (i * 3)) + n * 2) % 3);
                return new(to, -depth * Math.Abs(to) / reach, -1, to > 0 || to == 0 && from > 0,
                    cycle, 7 - (remaining - cursor) / ticks, cursor, ticks);
            }
        }
        return default;
    }
}
