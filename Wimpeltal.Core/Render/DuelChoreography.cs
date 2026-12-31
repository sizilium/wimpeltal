using System;

namespace Wimpeltal.Render;

// Locations are relative to the soles of a right-facing knight. Apply Lift
// once to the whole figure and reflect the complete pose for the other side.
internal readonly record struct DuelFrame(int Distance, int Lift, int Crouch, int Lean, int View, int Stride,
    int HandX, int HandY, int TipX, int TipY, int ShieldX, int ShieldY);

internal static class DuelChoreography
{
    internal const int Width = 40, Height = 34, Sole = 28;
    internal static int Direction(int view) => view switch
    {
        1 => 5, 2 => 10, 3 => 4, 4 => 3, 5 => 2, 6 => 7, 7 => 1, _ => 0
    };

    // One eighth-turn per view, clockwise blade angles in screen coordinates.
    // The wrist is the pivot. Interpolating the tip instead would shorten the
    // sword during a wide swing. The same guard joins any two exchanges.
    readonly record struct Key(int Phase, int Distance, int Lift, int Crouch, int Lean, int View, int Stride,
        int HandX, int HandY, int Degrees, int ShieldX, int ShieldY);

    static readonly Key Guard = new(0, 7, 0, 0, 0, 0, 0, 2, -7, -74, 4, -7);

    static DuelFrame[] Sequence(params ReadOnlySpan<Key> keys)
    {
        var frames = new DuelFrame[DuelPose.Frames];
        Key a = Guard;
        for (int i = 0; i <= keys.Length; i++)
        {
            Key b = i < keys.Length ? keys[i] : Guard with { Phase = frames.Length - 1 };
            int turn = ((b.View - a.View + 4) & 7) - 4;
            for (int phase = a.Phase; phase <= b.Phase; phase++)
            {
                static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
                int Mix(int from, int to) => Round((from * (b.Phase - phase) + to * (phase - a.Phase))
                    / (double)(b.Phase - a.Phase));

                int x = Mix(a.HandX, b.HandX), y = Mix(a.HandY, b.HandY);
                double angle = Mix(a.Degrees, b.Degrees) * Math.PI / 180;
                frames[phase] = new(Mix(a.Distance, b.Distance), Mix(a.Lift, b.Lift),
                    Mix(a.Crouch, b.Crouch), Mix(a.Lean, b.Lean), Mix(a.View, a.View + turn) & 7,
                    Mix(a.Stride, b.Stride), x, y, x + Round(9 * Math.Cos(angle)), y + Round(9 * Math.Sin(angle)),
                    Mix(a.ShieldX, b.ShieldX), Mix(a.ShieldY, b.ShieldY));
            }
            a = b;
        }
        // Straighten the sword arm into the bind. Moving the stance back by
        // exactly the wrist extension preserves the world-space blade crossing.
        for (int phase = 7; phase <= 14; phase++)
        {
            var f = frames[phase];
            int reach = Math.Min(3, Math.Min(phase - 6, 15 - phase));
            frames[phase] = f with { Distance=f.Distance+reach, HandX=f.HandX+reach, TipX=f.TipX+reach };
        }
        return frames;
    }

    // The first six tracks attack, the next six parry in matching order.
    // On beats 10 and 11 both edges cross at x = Distance, with the same
    // height after subtracting Lift. All other beats have clear blades.
    // Key columns: beat, gap, lift, crouch, lean, view, stride | hand x/y, angle | shield x/y.
    static readonly DuelFrame[][] Tracks =
    [
        // 0. Overhead cut. Let the blade trail the shoulder until the last two steps.
        Sequence(
            new( 2,  8, 0, 1, -1,  0, -1,   0,  -9,  -99,   4,  -7),
            new( 5,  9, 0, 2, -3, -1,  1,  -6, -12, -162,   4,  -8),
            new( 6,  9, 0, 2, -3, -1,  1,  -6, -13, -172,   4,  -9),
            new( 8,  8, 0, 0,  0,  0,  0,  -2, -15, -122,   3,  -7),
            new( 9,  7, 0, 0,  1,  0,  1,   1, -14,  -78,   2,  -6),
            new(10,  6, 0, 1,  2,  0,  2,   2, -12,  -27,   1,  -5),
            new(11,  5, 0, 2,  1,  0,  3,   1, -11,  -27,   1,  -4),
            new(12,  5, 0, 3,  3,  0,  3,   1,  -9,  -62,   2,  -4),
            new(14,  6, 0, 2,  1, -1,  2,  -2, -10, -112,   4,  -6),
            new(17,  8, 0, 0, -1,  0, -1,   0,  -8, -101,   4,  -8)),

        // 1. Rising cut from a low guard, carrying the sword over the head on release.
        Sequence(
            new( 3,  8, 0, 2, -2,  0,  1,   0,  -6,  -27,   4,  -9),
            new( 5,  9, 0, 4, -2, -1,  2,  -3,  -5,    9,   3,  -8),
            new( 7,  8, 0, 5,  0, -1,  3,  -3,  -4,   19,   4,  -8),
            new( 9,  6, 0, 3,  1,  0,  2,  -1,  -4,    1,   0,  -7),
            new(10,  5, 0, 2,  0,  0,  3,   2,  -5,  -45,  -1,  -6),
            new(11,  5, 0, 1,  0,  0,  2,   2,  -6,  -45,  -1,  -6),
            new(13,  6, 0, 0,  1,  0,  1,   2, -12,  -86,   2,  -6),
            new(15,  7, 0, 0, -1, -1, -1,  -3, -13, -137,   4,  -7),
            new(17,  8, 0, 1, -2,  0,  0,  -2, -10, -109,   4,  -8)),

        // 2. Withdraw behind the shield, then drive a level thrust off the rear foot.
        Sequence(
            new( 2,  8, 0, 1, -1,  0, -1,   1,  -9,  -42,   5,  -7),
            new( 5, 11, 0, 2, -3, -1,  2,  -5,  -9,   -5,   4,  -8),
            new( 6, 11, 0, 3, -3, -1,  2,  -5,  -9,    0,   4,  -8),
            new( 8,  9, 0, 2,  0,  0,  0,  -2, -10,    0,   3,  -6),
            new( 9,  8, 0, 1,  2,  0,  2,  -1, -10,    0,   1,  -5),
            new(10,  7, 0, 1,  2,  0,  3,   1, -10,    0,   0,  -5),
            new(11,  6, 0, 1,  1,  0,  3,   0,  -9,  -27,   1,  -5),
            new(12,  6, 0, 2,  3,  0,  3,   1, -12,  -58,   2,  -5),
            new(14,  8, 0, 3,  0,  0,  1,  -1,  -9,  -38,   4,  -7),
            new(16,  9, 0, 1, -2, -1, -1,  -2,  -8,  -25,   4,  -8)),

        // 3. Leaping blow. Compress before take-off and absorb the landing on bent knees.
        Sequence(
            new( 2,  8, 0, 2, -1,  0,  1,   0,  -7,  -93,   4,  -6),
            new( 4,  9, 0, 5,  1, -1,  3,  -3,  -6, -141,   4,  -6),
            new( 5,  9, 0, 3,  0, -1,  1,  -5,  -9, -165,   3,  -6),
            new( 6,  9, 3, 1, -1, -1,  0,  -6, -12, -159,   3,  -7),
            new( 7,  8, 5, 1, -1,  0, -2,  -5, -13, -134,   3,  -7),
            new( 8,  7, 6, 1,  0,  0, -3,  -2, -14,  -94,   2,  -6),
            new( 9,  6, 5, 0,  1,  0,  0,   1, -14,  -47,   0,  -5),
            new(10,  5, 4, 0,  2,  0,  2,   2, -11,   45,  -2,  -5),
            new(11,  5, 2, 1,  3,  0,  3,   2, -12,   45,  -1,  -5),
            new(12,  5, 0, 3,  2,  0,  3,   2,  -9,   51,   0,  -6),
            new(13,  5, 0, 5,  3,  0,  3,   2,  -6,   32,   1,  -7),
            new(15,  6, 0, 4,  1, -1,  2,  -1,  -5,   14,   4,  -8),
            new(17,  7, 0, 1, -1,  0, -1,   0,  -6,  -27,   4,  -8)),

        // 4. Spin. Spread the arms on the pivot, then bring the point around last.
        Sequence(
            new( 1,  8, 0, 1,  0,  1,  0,   3,  -8,  -60,   2,  -7),
            new( 2,  9, 0, 2,  0,  2, -1,   5,  -9,  -49,  -3,  -7),
            new( 3, 10, 0, 2, -1,  3, -2,   3, -10,  -72,  -5,  -8),
            new( 4, 10, 0, 1, -1,  4, -2,   0, -11, -108,  -5,  -8),
            new( 5, 10, 0, 1, -1,  5, -1,  -4, -11, -149,  -2,  -9),
            new( 6, 10, 0, 2,  0,  6, -2,  -6, -10, -176,   3,  -8),
            new( 7,  9, 0, 3,  0,  7, -1,  -6,  -9, -154,   4,  -8),
            new( 8,  8, 0, 3,  1,  0,  0,  -3,  -9, -112,   2,  -8),
            new( 9,  7, 0, 2,  2,  0,  1,   0,  -8,  -67,   0,  -7),
            new(10,  6, 0, 2,  0,  0,  3,   0,  -6,  -27,  -3,  -5),
            new(11,  5, 0, 2, -1,  0,  3,  -1,  -7,  -27,  -3,  -5),
            new(12,  5, 0, 2,  0,  1,  2,   0,  -8,  -61,  -2,  -5),
            new(14,  7, 0, 1, -1,  2, -1,   4,  -9,  -90,  -4,  -7),
            new(16,  8, 0, 1, -1,  1,  0,   3, -10, -119,   0,  -8),
            new(17,  8, 0, 1, -1,  0,  0,   2,  -9, -103,   2,  -8)),

        // 5. Duck under a high feint, answer with a diagonal cut to the shin.
        Sequence(
            new( 2,  8, 0, 1, -1,  0,  1,   2,  -8,  -88,   5, -10),
            new( 4,  9, 0, 4, -2, -1,  2,  -2,  -7, -135,   4, -10),
            new( 6,  9, 0, 5, -1, -1,  3,  -4,  -7, -147,   4,  -9),
            new( 8,  7, 0, 4,  0,  0,  2,  -1, -10,  -73,   3,  -7),
            new( 9,  6, 0, 3,  2,  0,  2,   0, -10,  -40,   1,  -9),
            new(10,  5, 0, 4,  3,  0,  3,   2,  -8,   45,   0,  -9),
            new(11,  5, 0, 5,  3,  0,  3,   2,  -7,   45,   0,  -9),
            new(12,  6, 0, 5,  2,  0,  3,   0,  -7,    2,   1,  -9),
            new(14,  8, 0, 3, -1, -1,  1,  -3,  -6,   12,   4,  -9),
            new(17,  9, 0, 1, -2,  0, -1,   0,  -7,  -38,   4,  -8)),

        // 6. Brace behind a high shield, sink under the weight, spring back.
        Sequence(
            new( 3,  7, 0, 0,  1,  0,  1,   2,  -8,  -88,   4,  -8),
            new( 6,  8, 0, 1, -1,  0,  0,   1,  -9, -105,   5, -11),
            new( 8,  8, 0, 2, -2, -1,  1,   1, -10,  -95,   5, -11),
            new( 9,  7, 0, 2, -1,  0,  1,   3, -10,  -82,   4,  -9),
            new(10,  6, 0, 2,  0,  0,  2,   4, -10,  -63,   3,  -7),
            new(11,  7, 0, 3,  0,  0,  3,   4,  -7,  -63,   3,  -6),
            new(12,  8, 0, 4, -1,  0,  3,   3,  -8,  -80,   4,  -7),
            new(14, 10, 0, 3, -4, -1,  1,  -1,  -6, -116,   3,  -9),
            new(16,  9, 0, 1, -2,  0, -1,   1,  -7,  -76,   4, -10)),

        // 7. Skip over the low sweep and catch the rising edge while coming down.
        Sequence(
            new( 3,  7, 0, 1,  0,  0,  1,   1,  -7,  -90,   4,  -8),
            new( 5,  7, 0, 3,  1,  0,  2,   0,  -6,  -65,   5,  -8),
            new( 6,  7, 0, 2,  0,  0,  1,  -1,  -6,  -36,   4,  -8),
            new( 7,  7, 2, 1, -1, -1,  0,  -2,  -6,   -8,   4,  -9),
            new( 8,  7, 4, 1, -2, -1, -2,  -1,  -5,   16,   4,  -9),
            new( 9,  7, 3, 2, -1,  0, -2,   1,  -4,    0,   2,  -9),
            new(10,  7, 2, 2,  0,  0,  0,   1,  -3,  -27,   1, -10),
            new(11,  7, 1, 2,  0,  0,  1,   1,  -5,  -27,   1, -10),
            new(12,  8, 0, 3, -2,  0,  2,   1,  -7,  -69,   4,  -8),
            new(13,  9, 0, 4, -3, -1,  3,   0,  -8, -105,   4,  -8),
            new(16,  9, 0, 2, -2,  0,  0,   1,  -7,  -96,   4,  -7)),

        // 8. Step inside the thrust and beat it up and away.
        Sequence(
            new( 3,  7, 0, 0,  0,  0, -1,   2,  -8,  -73,   4,  -8),
            new( 5,  6, 0, 1,  1,  1,  0,   2,  -8,  -92,   2,  -7),
            new( 7,  6, 0, 3,  1,  1,  1,   1,  -6, -110,   2,  -7),
            new( 9,  5, 0, 2, -1,  0,  2,   2,  -5,  -88,   2,  -6),
            new(10,  5, 0, 1, -2,  0,  2,   2,  -4,  -63,   1,  -6),
            new(11,  6, 0, 1, -1,  0,  2,   3,  -6,  -63,   1,  -6),
            new(12,  7, 0, 0,  1,  0,  1,   3, -12,  -86,   2,  -6),
            new(14,  8, 0, 0, -1, -1, -1,  -1, -13, -122,   4,  -7),
            new(17,  8, 0, 1, -1,  0,  0,   0,  -9, -103,   5,  -9)),

        // 9. Lift a hanging guard over the eyes, then roll the impact off the shoulder.
        Sequence(
            new( 3,  7, 0, 1,  0,  0,  1,   2,  -7,  -83,   4,  -8),
            new( 6,  8, 0, 2, -1,  0,  0,   1,  -8,  -96,   5, -10),
            new( 8,  8, 0, 1,  0,  0,  1,   2, -12,  -55,   4, -10),
            new( 9,  7, 0, 0,  1,  0,  2,   3, -14,   -8,   3,  -8),
            new(10,  7, 0, 0,  1,  0,  2,   3, -14,   27,   2,  -6),
            new(11,  7, 0, 1,  0,  0,  2,   3, -13,   27,   2,  -6),
            new(12,  8, 0, 2, -1, -1,  3,   1, -13,  -15,   4,  -7),
            new(14, 10, 0, 4, -3, -1,  3,  -2,  -9,  -44,   4,  -8),
            new(16,  9, 0, 2, -2,  0,  0,   0,  -7,  -62,   4,  -9)),

        // 10. Try to close the gap, then lean back and turn the shield across the ribs.
        Sequence(
            new( 2,  6, 0, 1,  1,  0,  1,   2,  -8,  -93,   4,  -7),
            new( 4,  5, 0, 2,  2,  1,  2,   3,  -9,  -84,   2,  -7),
            new( 6,  6, 0, 1,  0,  0,  0,   2,  -9, -103,   4,  -8),
            new( 8,  7, 0, 2, -2, -1,  1,   0,  -7,  -89,   5,  -8),
            new( 9,  7, 0, 3, -1,  0,  2,   1,  -6,  -76,   2,  -6),
            new(10,  6, 0, 3, -1,  0,  3,   2,  -5,  -45,   1,  -5),
            new(11,  7, 0, 3, -1,  0,  3,   3,  -6,  -45,   1,  -5),
            new(12,  8, 0, 3, -2, -1,  2,   2,  -6,  -80,   3,  -7),
            new(14, 10, 0, 1, -4, -1, -1,  -1,  -7,  -98,   4, -10),
            new(16, 10, 0, 2, -2,  0,  1,   0,  -6,  -53,   4,  -8)),

        // 11. High feint, pull the leading foot back and turn the point down to parry.
        Sequence(
            new( 2,  6, 0, 0,  1,  0,  1,   2, -11,  -67,   3,  -6),
            new( 4,  5, 0, 1,  2,  0,  2,   3, -13,  -21,   1,  -5),
            new( 5,  5, 0, 1,  2,  0,  3,   3, -14,   -9,   1,  -5),
            new( 7,  6, 0, 1,  0,  0,  1,   2, -13,  -36,   3,  -7),
            new( 9,  7, 0, 1, -1,  0, -1,   1,  -8,    9,   4, -10),
            new(10,  7, 0, 2, -1,  0,  0,   3,  -7,   27,   3, -10),
            new(11,  7, 0, 3, -1,  0,  1,   3,  -6,   27,   3,  -9),
            new(12,  8, 0, 2, -2,  0,  0,   0,  -7,   42,   4, -10),
            new(14, 10, 0, 1, -3, -1, -2,  -2,  -8,   15,   4, -10),
            new(16,  9, 0, 1, -1,  0,  0,   0,  -8,  -32,   4,  -9))
    ];

    internal static DuelFrame At(int variant, int phase) => Tracks[variant][phase];
}
