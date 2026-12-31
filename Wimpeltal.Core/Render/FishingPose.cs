namespace Wimpeltal.Render
{
    internal static class FishingPose
    {
        const int StrokeTicks = 64;
        const int TicksPerFrame = StrokeTicks / 8;

        internal static int RemainingAtStart(int animation) => animation is 131 or 132 ? 767 : 127;

        // The long engine phase pays out the line and waits. The short one lifts it.
        internal static int Frame(int animation, int counter)
        {
            int age = RemainingAtStart(animation) - counter;
            int frame = System.Math.Clamp(age / TicksPerFrame, 0, 7);
            return animation is 131 or 132 ? frame : 7 - frame;
        }

        internal static Audio.Audio.TypeSfx? CrossedCue(int animation, int counter,
            int previousAnimation, int previousCounter)
        {
            int age = RemainingAtStart(animation) - counter;
            bool lowering = animation is 131 or 132;
            int cueAge = (lowering ? 6 : 2) * TicksPerFrame;
            int previousAge = previousAnimation == animation && previousCounter >= counter
                ? RemainingAtStart(animation) - previousCounter : -1;
            // A newly visible or loaded fisherman may already be waiting with a settled rod.
            if (previousAge >= cueAge || age < cueAge || (previousAge < 0 && age >= StrokeTicks))
                return null;
            return lowering ? Audio.Audio.TypeSfx.FishingRodLower : Audio.Audio.TypeSfx.FishingRodReel;
        }
    }
}
