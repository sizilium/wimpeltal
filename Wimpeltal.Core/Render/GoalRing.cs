using System;
using System.Numerics;

namespace Wimpeltal;

// When the ring at a ship's goal is to be seen. Picture only: nothing of it is saved or compared.
internal sealed class GoalRing
{
    // Half a ship, and how long a tap is confirmed, in seconds.
    const float Bow = 50, Glimpse = .9f;
    (uint Ship, uint Goal, bool Plan) shown;
    double since;
    bool over;

    // The hull and the sails above it on the screen, with room for the ring around its middle.
    // `way` leads from the ship to the ring in pixels of the map, downwards positive.
    internal static bool Covers(Vector2 way, float heading, float ring = 17) =>
        Math.Abs(way.X) < 16 + 34 * Math.Abs(MathF.Cos(heading)) + ring &&
        way.Y > -112 - ring && way.Y < 8 + 20 * Math.Abs(MathF.Sin(heading)) + ring;

    // False: fade it out. Once gone it stays away until there is another goal or another order.
    internal bool Visible(uint ship, uint goal, bool plan, Vector2 way, float heading, float speed, bool mooring, double now)
    {
        if (shown != (ship, goal, plan)) (shown, since, over) = ((ship, goal, plan), now, false);
        // The ground is drawn flatter than it is: one length before the bow, earlier at speed.
        float far = (way * new Vector2(1, 1.6f)).Length() - Bow;
        over |= mooring || Covers(way, heading) || !plan && far < 2 * Bow + speed;
        return !over || !mooring && now - since < Glimpse;
    }
}
