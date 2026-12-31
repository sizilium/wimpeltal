using System;

namespace Wimpeltal.Render;

// Local foot positions for layered worker art. Only the saved animation and
// counter drive the path, so resuming a game cannot restart a row or stroke.
internal readonly record struct OutdoorWorkPose(int X, int Y, int WalkBody = -1,
    int Phase = 0, int Swing = 0, int SwingEnd = 0, int FrameTicks = 0, int WaterFrame = -1)
{
    // The crown leans in 117 and hits the ground at 118. A skipped lean
    // still lands once. Entering view mid-job must not replay the fall.
    internal static Audio.Audio.TypeSfx? TreeCue(int previous, int current) => (previous, current) switch
    {
        (116, 117) => Audio.Audio.TypeSfx.TreeSplit,
        (116 or 117, 118) => Audio.Audio.TypeSfx.TreeFall,
        _ => null
    };

    // The final 28 ticks follow the last axe impact in every stroke variant.
    internal const int LogLiftTicks = 28;
    internal static bool LiftingLog(Serf worker) => worker.SerfState == Serf.State.Logging &&
        worker.Animation == 120 && worker.Counter < LogLiftTicks;

    internal int Cycle(uint worker) => ((int)(worker % 3) + Swing) % 3;
    internal static int StrokeContact(int cycle) => cycle switch { 0 => 4, 1 => 5, _ => 3 };
    internal int CompletedCuts(uint worker) => Swing + (WalkBody < 0 && Phase >= StrokeContact(Cycle(worker)) ? 1 : 0);

    internal static OutdoorWorkPose? At(Serf.State state, int animation, int duration, int remaining, bool water = false)
    {
        if (state == Serf.State.Logging && animation is >= 116 and <= 120)
        {
            remaining = Math.Clamp(remaining, 0, duration - 1);
            // landscape.js draws the root cut at x=3 and the successive tips
            // at 27, 19 and 11. The scaled axe edge is six units ahead of
            // the boots and two above them. Work out to the crown, then
            // trim back towards the root as each section is removed.
            if (animation == 117) return new(-6, 0); // Stand clear of the falling tree.
            ReadOnlySpan<int> cuts = animation switch
            {
                116 => [6, 0, 0, 0, 0, 0, 0, 0, 0],
                118 => [0, 4, 8, 12, 16, 20, 26],
                119 => [26, 19, 16, 13, 10],
                _ => [10, 8, 6]
            };
            int slot = duration / (cuts.Length - 1);
            int n = cuts.Length - 2 - remaining / slot;
            int from = cuts[n] - 6, to = cuts[n + 1] - 6;
            return Stroke(from, 0, to, 0, 0xb00, n, slot, duration - (n + 1) * slot, remaining);
        }
        if (state == Serf.State.Farming && animation is 135 or 136)
        {
            if (water && animation == 135)
            {
                if (remaining < Serf.WateringTicks) return Water(remaining);
                // Finish all twelve sowing gestures before the first pour.
                var sow = At(state, animation, duration - Serf.WateringTicks, remaining - Serf.WateringTicks).Value;
                return sow with { SwingEnd = sow.SwingEnd + Serf.WateringTicks };
            }
            remaining = Math.Clamp(remaining, 0, duration - 1);
            // Traverse the three furrows in alternating directions. Leave
            // the plot at the tile centre where the engine resumes walking.
            int slot = (duration - 128) / 12 / 8 * 8;
            int elapsed = duration - 1 - remaining;
            int home = duration - 96 - 12 * slot;
            int tool = animation == 135 ? 0 : 0x3d00;
            if (elapsed < 96) return Walk(0, 0, -13, -2, tool, elapsed, 96);
            if (remaining < home) return Walk(2, 2, 0, 0, tool, home - 1 - remaining, home);
            int n = (elapsed - 96) / slot;
            static int Column(int i) => -13 + (i / 4 == 1 ? 3 - i % 4 : i % 4) * 5;
            int prev = Math.Max(0, n - 1);
            return Stroke(Column(prev), prev / 4 * 2 - 2, Column(n), n / 4 * 2 - 2,
                tool, n, slot, home + (11 - n) * slot, remaining);
        }
        return null;
    }

    // Collect the can at the far edge, then water in three passes. The
    // spray reaches six units beyond the boots. Backstep to centre at the end.
    static OutdoorWorkPose Water(int remaining)
    {
        int elapsed = Serf.WateringTicks - 1 - Math.Max(remaining, 0);
        if (elapsed < 96) return Walk(0, 0, -14, -2, 0, elapsed, 96);
        if (remaining < 16) return new(0, 0, WaterFrame: 0);
        int pass = (elapsed - 96) / 112, beat = (elapsed - 96) % 112;
        int x = -14 + pass * 8, y = pass * 2 - 2;
        if (beat < 80)
            return new(x, y, Phase: beat / 10, Swing: pass, SwingEnd: remaining + beat - 79,
                FrameTicks: 10, WaterFrame: beat / 5);
        int step = beat - 80;
        if (pass == 2)
            return new(x - (step + 8) / 16, y - (step + 8) / 16,
                Swing: pass, WaterFrame: 16 + (7 - step / 4));
        return new(x + (step + 2) / 4, y + (step + 8) / 16, Swing: pass, WaterFrame: 16 + step / 4);
    }

    static OutdoorWorkPose Stroke(int x, int y, int toX, int toY, int tool,
        int n, int slot, int end, int remaining)
    {
        int distance = Math.Max(Math.Abs(toX - x), Math.Abs(toY - y));
        int walk = distance * 8;
        int elapsed = end + slot - 1 - remaining;
        if (elapsed < walk) return Walk(x, y, toX, toY, tool, elapsed, walk) with { Swing = n };
        int frameTicks = (slot - walk) / 8;
        return new(toX, toY, Phase: (elapsed - walk) / frameTicks, Swing: n,
            SwingEnd: end, FrameTicks: frameTicks);
    }

    static OutdoorWorkPose Walk(int x, int y, int toX, int toY, int tool, int elapsed, int ticks)
    {
        // Backstep between close cuts without turning away from the timber.
        int distance = Math.Max(Math.Abs(toX - x), Math.Abs(toY - y));
        int frame = elapsed * Math.Max(1, (distance + 2) / 6) * 8 / ticks;
        int pose = toX < x && distance > 8 ? 24 + (frame & 7) : (toX < x ? -frame : frame) & 7;
        int Offset(int delta) => (int)MathF.Round(delta * elapsed / (float)ticks);
        return new(x + Offset(toX - x), y + Offset(toY - y), tool + pose);
    }
}
