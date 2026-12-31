using System;
using System.Numerics;

namespace Wimpeltal.Render;

// Both legs keep their original simulation duration. Stop at the counter,
// set the load down, leave it there briefly, then fade it before the turn.
internal readonly record struct OpenDeliveryPose(float Walk, float Lift, float Opacity)
{
    // Reserve the operator's working space even between strokes. Choosing a
    // different stop whenever the operator moves would pull the goods sideways.
    internal float Approach(float span, bool construction)
    {
        float stop = Math.Min(.68f, (construction ? 12f : 9f) / Math.Max(1f, span));
        return stop + (1 - stop) * Walk;
    }

    internal static OpenDeliveryPose At(float distance, bool returning)
    {
        static float Ease(float t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }

        const float ramp = .12f;
        float stop = returning ? .38f : .36f;
        float d = Math.Max(0, distance - stop);
        float walk = (d < ramp ? d * d / (2 * ramp) : d - ramp / 2) / (1 - stop - ramp / 2);
        return new(walk, Ease((distance - .20f) / .16f), Ease(distance / .12f));
    }
}

// All offsets are relative to the carrier's own tile, even across the map seam.
internal readonly record struct FlagPickupPose(Vector2 Feet, Vector2 Facing, int Frame)
{
    Vector2 Flag { get; init; }

    // The moving arm and long goods share one projection during transfer.
    internal static bool OnShoulder(Resource.Type type) => type is Resource.Type.Plank or Resource.Type.Lumber or Resource.Type.Steel;

    internal const int GroundWidth = 24, GroundHeight = 16;
    internal const int LoggerWidth = 40;
    internal const uint LoggerLift = 91940;
    internal const uint LoggerGear = 91950;
    internal const uint SmithGear = 91951;
    internal const uint SawGear = 91963;
    internal const uint SmelterGear = 91975;
    internal const uint FarmerGear = 91987;
    internal const int LoadWidth = 32, LoadHeight = 24, LiftSteps = 7;
    internal static uint LiftIndex(int good, int direction, int phase) =>
        91000u + (uint)((good * 6 + direction) * LiftSteps + phase);

    internal static bool IsRear(int view) => view is 4 or 5 or 9 or 10 or 11;
    internal static bool Left(int view) => view is 2 or 3 or 4 or 8 or 9;
    internal static int HandX(int view) => (Left(view) ? -1 : 1) * (view switch
    {
        7 => 0, 10 => 2, 1 or 2 or 4 => 3, 5 => 4, 6 or 8 => 5, _ => 6
    });
    // Carry one item on each side, staggering the hands in profile. The grips
    // are painted at the same coordinates over the near edge of each load.
    internal static Vector2 PairHand(int view, bool left)
    {
        int step = view is 7 or 10 ? 0 : Left(view) ? -1 : 1;
        return new((left ? -6 : 6) + step, -7 + (left ? step : -step));
    }

    internal static int RoadLiftPhase(Serf carrier)
    {
        // Waiting (81–86) and retrying a full flag (110–115) restart
        // their counters indefinitely. Only an actual step moves the load.
        if (carrier.Animation is < 0 or >= 81) return LiftSteps;
        var map = carrier.Game.Map;
        var position = carrier.Position;
        int elapsed = carrier.AnimationDuration - 1 - carrier.Counter;
        if (carrier.LiftedAtFlag && elapsed < 4 * LiftSteps)
            return Math.Clamp(elapsed / 4, 0, LiftSteps);

        if (carrier.Counter >= 4 * LiftSteps || !map.HasFlag(position)) return LiftSteps;
        var flag = carrier.Game.GetFlagAtPosition(position);
        if (flag == null || flag.Index == carrier.WalkingDestination) return LiftSteps;
        // A scheduled exchange can take place even when every slot is full.
        var direction = (Direction)carrier.WalkingDirection;
        bool exchange = carrier.WalkingWaitCounter >= 0 && direction is >= Direction.Right and <= Direction.Up &&
            flag.IsScheduled(direction) && !flag.PickupInProgress(direction);
        return exchange || flag.HasEmptySlot() ? Math.Clamp(carrier.Counter / 4, 0, LiftSteps) : LiftSteps;
    }

    internal static int LiftPhase(int counter) => counter > Serf.PickupContactCounter ? -1 :
        Math.Min(LiftSteps, (Serf.PickupContactCounter - counter) * LiftSteps / Serf.PickupLiftTicks);

    internal static uint CargoIndex(int good, bool left) =>
        90000u + (uint)(2 * good + (left ? 1 : 0));

    // Ground goods shrink about their bottom edge, carried goods about the feet.
    // Pin both centres together at contact and ease into the walking grip.
    internal Vector2 TransferOffset(int slot, bool longLoad, int phase)
    {
        const float scale = IWorkerPart.Scale;
        Vector2 ground = Flag + RenderFlag.ResourceOffset(slot);
        ground.Y += longLoad ? 5 - 8 * scale : 5 - 6 * scale;
        var grip = new Vector2(Math.Sign(Facing.X) * (longLoad ? 3.2f : 6), -4) * scale;
        return (ground - Feet - grip) * (1f - phase / (float)LiftSteps);
    }

    internal static Vector2 FlagCentre(Direction direction, int rise)
    {
        var (x, y) = direction switch
        {
            Direction.Right => (32, 0), Direction.DownRight => (16, 20), Direction.Down => (-16, 20),
            Direction.Left => (-32, 0), Direction.UpLeft => (-16, -20), Direction.Up => (16, -20),
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };
        return new(x, y - rise * 4);
    }

    const float WaiterRadius = 9;

    internal static FlagPickupPose At(Direction approach, int rise, int slot, int counter, RoadCurve curve = default)
    {
        // The flag stands on the drawn road, not always in the middle of its tile.
        Vector2 flag = FlagCentre(approach, rise) + curve.Offset(1);
        Vector2 start = curve.Offset(0) - flag;
        Vector2 good = RenderFlag.ResourceOffset(slot);
        // Stand just outside the pile, facing inwards. The standing serf stays
        // at the centre. A slot on the far side requires walking around them.
        int side = Math.Sign(good.X);
        // Step in close enough to lift from the slot. Keep the same clearance
        // as the detour around the occupant, including the two inner slots.
        Vector2 stop = new(side * Math.Max(WaiterRadius, Math.Abs(good.X) + 2), good.Y + 2.5f);
        int walk = Math.Clamp(Math.Min(counter, Serf.FlagPickupDuration - counter), 0, Serf.PickupWalkTicks);
        float t = walk / (float)Serf.PickupWalkTicks;
        var (point, tangent, length) = AroundWaiter(start, stop, t);
        bool returning = counter < Serf.PickupWalkTicks;
        Vector2 facing = walk >= Serf.PickupWalkTicks - 32 ? new(-side, 0) : returning ? -tangent : tangent;
        // The return has its own forward stride, not a reversed approach animation.
        int cycles = Math.Max(1, (int)MathF.Round(length / 10));
        int phase = (int)MathF.Round((returning ? 1 - t : t) * cycles * 8) & 7;
        return new(point + flag, facing, WorkerTurn.Heading(facing, false) * 8 + phase) { Flag = flag };
    }

    // Straight when unobstructed. Otherwise join the two tangents with a
    // circular arc, parametrised by travelled distance for an even gait.
    static (Vector2 point, Vector2 tangent, float length) AroundWaiter(Vector2 start, Vector2 end, float t)
    {
        float r = Math.Min(WaiterRadius, start.Length());
        Vector2 delta = end - start;
        float nearest = Math.Clamp(-Vector2.Dot(start, delta) / Math.Max(.0001f, delta.LengthSquared()), 0, 1);
        if ((start + delta * nearest).LengthSquared() >= r * r)
            return (Vector2.Lerp(start, end, t), delta, delta.Length());

        float a = MathF.Atan2(start.Y, start.X);
        float angle = MathF.IEEERemainder(MathF.Atan2(end.Y, end.X) - a, MathF.Tau);
        int sign = Math.Sign(angle);
        float first = MathF.Acos(r / start.Length()), last = MathF.Acos(r / end.Length());
        float arc = Math.Max(0, Math.Abs(angle) - first - last) * r;
        float entry = MathF.Sqrt(Math.Max(0, start.LengthSquared() - r * r));
        float exit = MathF.Sqrt(Math.Max(0, end.LengthSquared() - r * r));
        float length = entry + arc + exit, distance = length * t;
        static Vector2 Unit(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));
        if (distance < entry)
        {
            Vector2 join = Unit(a + sign * first) * r;
            return (Vector2.Lerp(start, join, distance / entry), join - start, length);
        }
        if (distance > entry + arc && exit > 0)
        {
            Vector2 join = Unit(a + angle - sign * last) * r;
            return (Vector2.Lerp(join, end, (distance - entry - arc) / exit), end - join, length);
        }
        Vector2 normal = Unit(a + sign * (first + (distance - entry) / r));
        return (normal * r, sign * new Vector2(-normal.Y, normal.X), length);
    }
}
