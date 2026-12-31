using System;
using System.Numerics;

namespace Wimpeltal.Render;

// All anchors are relative to the archer's tile, including across a map seam.
// An exchange changes only the pictures, never either unit's simulation.
internal sealed class ArcherStrike
{
    internal const int Technique = 0, Windup = 14, FollowThrough = 18;
    const float RunSpeed = .31f, ReturnSpeed = .28f;
    readonly uint start, tile;
    readonly Vector2 contact, ready;
    readonly ArcherStrike previous;
    readonly Vector2 startFeet;
    internal readonly int Impact, End;
    internal readonly bool Left;
    internal int LastSound = -1;

    internal ArcherStrike(uint now, Map map, uint tile, Vector2 target, Vector2 attacker, ArcherStrike prior = null)
    {
        this.tile = tile;
        start = now;
        startFeet = target + attacker;
        // A second fall must not replace the first swing. Continue from
        // the planted foot, or turn back from a return already under way.
        if (prior != null && prior.Age(now) < prior.End)
        {
            int age = Math.Max(prior.Age(now), prior.Impact + FollowThrough);
            start = unchecked(now + (uint)(age - prior.Age(now)));
            previous = prior;
            startFeet = prior.Step(map, tile, startFeet, age).Feet;
        }
        Left = startFeet.X > target.X;
        int direction = Left ? -1 : 1;
        var hit = DuelChoreography.At(Technique, DuelPose.Contact);
        contact = target + new Vector2(-direction * hit.TipX * IWorkerPart.Scale, .8f);
        ready = contact - new Vector2(direction * 2.8f, 0);
        // Keep the brief cut independent of the distance to the victim.
        Impact = Windup + Math.Max(6, (int)MathF.Ceiling(Vector2.Distance(startFeet, ready) / RunSpeed));
        End = Impact + FollowThrough + Math.Max(12,
            (int)MathF.Ceiling(Vector2.Distance(target + attacker, contact) / ReturnSpeed));
    }

    internal int Age(uint now) => unchecked((int)(now - start));

    internal ArcherStrike Active(uint now)
    {
        var strike = this;
        while (strike != null && strike.Age(now) < 0) strike = strike.previous;
        return strike != null && strike.Age(now) < strike.End ? strike : null;
    }

    internal static Vector2 Delta(Map map, uint from, uint to)
    {
        int dx = map.DistanceX(from, to), dy = map.DistanceY(from, to);
        return new(32 * dx - 16 * dy, 20 * dy + 4 * ((int)map.GetHeight(from) - (int)map.GetHeight(to)));
    }

    internal int Beat(int age) => Math.Clamp(DuelPose.Contact +
        (int)MathF.Floor((age - Impact) / 2f), 0, DuelPose.Frames - 1);

    internal (Vector2 Feet, Vector2 Heading) Step(Map map, uint origin, Vector2 march, int age)
    {
        var anchor = Delta(map, origin, tile);
        if (age < Impact - Windup)
        {
            var from = previous == null ? march : anchor + startFeet;
            var to = anchor + ready;
            return (Vector2.Lerp(from, to, age / (float)(Impact - Windup)), to - from);
        }
        if (age < Impact + FollowThrough)
        {
            float lunge = Math.Clamp(1 - (Impact - age) / 6f, 0, 1);
            return (anchor + Vector2.Lerp(ready, contact, lunge), new Vector2(Left ? -1 : 1, 0));
        }
        float retreat = Math.Clamp((age - Impact - FollowThrough) / (float)(End - Impact - FollowThrough), 0, 1);
        return (Vector2.Lerp(anchor + contact, march, retreat), march - (anchor + contact));
    }
}
