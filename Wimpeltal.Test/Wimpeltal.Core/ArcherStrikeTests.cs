using System;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass]
public class ArcherStrikeTests
{
    static Map Meadow()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        return map;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void KnightRunsToTheShoulderAndReturnsAtWalkingPace()
    {
        var map = Meadow();
        uint tile = map.Position(0, 0);
        map.SetHeight(tile, 3);
        var offset = new Vector2(-4.5f, 1.25f);
        const uint tick = uint.MaxValue - 32;
        foreach (var direction in DirectionCycleCW.CreateDefault())
        {
            uint origin = map.Move(tile, direction);
            var victim = ArcherStrike.Delta(map, origin, tile) + offset;
            Vector2 march = new(3.5f, .5f);
            var strike = new ArcherStrike(tick, map, tile, offset, march - victim);
            var previous = march;
            for (int age = 0; age <= strike.End; age++)
            {
                var now = unchecked(tick + (uint)age);
                Assert.AreEqual(age, strike.Age(now));
                Assert.AreEqual(age < strike.End, strike.Active(now) != null);
                var (feet, heading) = strike.Step(map, origin, march, age);
                var step = feet - previous;
                bool swinging = age >= strike.Impact - ArcherStrike.Windup &&
                    age <= strike.Impact + ArcherStrike.FollowThrough;
                Assert.IsTrue(step.Length() <= (swinging ? .48f : .32f), $"{direction}, {age}: {step}");
                if (!swinging) Assert.IsTrue(Vector2.Dot(step, heading) >= 0);
                if (age == strike.Impact)
                {
                    Assert.AreEqual(DuelPose.Contact, strike.Beat(age));
                    var hit = DuelChoreography.At(ArcherStrike.Technique, strike.Beat(age));
                    float sign = strike.Left ? -1 : 1;
                    Assert.AreEqual(victim.X, feet.X + sign * hit.TipX * IWorkerPart.Scale, .001f);
                    Assert.AreEqual(victim.Y - 9.12f, feet.Y + hit.TipY * IWorkerPart.Scale, .1f);
                }
                if (age > strike.Impact && swinging) Assert.AreEqual(previous, feet);
                previous = feet;
            }
            Assert.AreEqual(march, previous);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SecondArcherWaitsForTheFirstCutAndStartsFromThePlantedFoot()
    {
        var map = Meadow();
        uint first = map.Position(0, 0), second = map.MoveLeft(first);
        var offset = ArcherStrike.Delta(map, first, second);
        var march = new Vector2(16, 20);
        const uint tick = 400;
        var a = new ArcherStrike(tick, map, first, Vector2.Zero, march);
        var b = new ArcherStrike(tick, map, second, Vector2.Zero, march - offset, a);
        int next = a.Impact + ArcherStrike.FollowThrough;
        Assert.AreSame(a, b.Active(tick + (uint)a.Impact));
        Assert.AreSame(b, b.Active(tick + (uint)next));
        Assert.AreEqual(0, b.Age(tick + (uint)next));
        Assert.IsTrue(Vector2.Distance(a.Step(map, first, march, next).Feet,
            b.Step(map, first, march, 0).Feet) < .001f);
        Assert.AreSame(b, b.Active(tick + (uint)(next + b.Impact)));
        Assert.AreEqual(march, b.Step(map, first, march, b.End).Feet);
    }
}
