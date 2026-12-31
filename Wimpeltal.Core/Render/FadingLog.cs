using System;

namespace Wimpeltal.Render;

// A dropped log has no inventory or collision. Only its picture lingers.
internal sealed class FadingLog(Game game, uint position, uint tick)
{
    internal uint Position => position;
    internal float Opacity => Math.Clamp((5f - (game.SimulationTicks - tick) / (float)Global.TICKS_PER_SEC) / 3f, 0, 1);
}
