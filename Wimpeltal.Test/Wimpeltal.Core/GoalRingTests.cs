using System;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// The ring at the goal of a ship never lies on the ship.
[TestClass]
public class GoalRingTests
{
    static Vector2 From(float heading, float far) => new(far * MathF.Cos(heading), .625f * far * MathF.Sin(heading));

    [TestMethod]
    public void ItGoesBeforeTheBowArrives()
    {
        foreach (float speed in new[] { 20f, 90f })
            for (int course = 0; course < 16; course++)
            {
                float heading = course * MathF.Tau / 16, gone = 0;
                var ring = new GoalRing();
                double now = 0;
                for (float far = 900; far > 0; far -= speed * .04f, now += .04)
                {
                    bool seen = ring.Visible(1, 7, false, From(heading, far), heading, speed, false, now);
                    Assert.IsTrue(!seen || !GoalRing.Covers(From(heading, far), heading), $"{course} {far}");
                    if (!seen && gone == 0) gone = far - 50;
                    Assert.IsFalse(seen && gone != 0, "It does not come back.");
                }
                // A length before the bow, earlier at full speed, and not much too early.
                Assert.IsTrue(gone >= 95 + speed * .95f && gone < 190 + speed, $"course {course}, speed {speed}: {gone}");
            }
    }

    [TestMethod]
    public void ANearGoalIsConfirmedForAMoment()
    {
        var ring = new GoalRing();
        bool At(uint goal, double now, float far = 30, bool plan = false, bool mooring = false) => ring.Visible(1, goal, plan, From(0, far), 0, 10, mooring, now);
        Assert.IsTrue(At(7, 0));
        Assert.IsTrue(At(7, .5));
        Assert.IsFalse(At(7, 1));
        Assert.IsFalse(At(7, 5, 600), "The old one stays away.");
        Assert.IsTrue(At(8, 5.1), "Another goal shows at once.");
        Assert.IsFalse(At(8, 6.2));
        Assert.IsTrue(At(9, 7, 120, plan: true));
        Assert.IsTrue(At(9, 20, 120, plan: true), "A plan beside the ship waits for the answer.");
        Assert.IsTrue(At(10, 30, 600));
        Assert.IsFalse(At(10, 30.1, 600, mooring: true));
    }
}
