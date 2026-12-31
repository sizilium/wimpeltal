using System;

namespace Wimpeltal.Render;

// Two existing simulation phases. The first ends when the tree species is
// chosen. The second uses that exact tree, including on restored games.
internal static class PlantingPose
{
    internal const int Strike = 5;
    internal const int DigTicks = 192;
    internal const int TakeRootTicks = 128;
    internal const int StrikeCounter = DigTicks - 1 - Strike * 12;
    internal const float StanceX = -4;

    internal static int Frame(int animation, int counter) => animation == 121
        ? (DigTicks - 1 - Math.Clamp(counter, 0, DigTicks - 1)) / 12
        : 16 + (TakeRootTicks - 1 - Math.Clamp(counter, 0, TakeRootTicks - 1)) / 16;

    // Keep both boots beside the stem until the first stride home.
    internal static float FootX(int animation, int counter) =>
        StanceX * (animation == 121 ? Ease((DigTicks - 1 - counter) / 28f) : 1);

    internal static float Lift(int counter) => 4 * Ease((counter - 66) / 61f);

    static float Ease(float x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }
}
