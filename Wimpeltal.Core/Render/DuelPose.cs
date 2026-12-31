using System;
using State = Wimpeltal.Serf.State;

namespace Wimpeltal.Render;

// Offsets are relative to the shared combat tile, never to the previous screen
// position. A camera movement, tick wrap or reload cannot move a knight.
internal readonly record struct DuelPose(int X, bool Left, int WalkFrame = -1, int FinishPhase = -1)
{
    internal const int Stance = 7;

    // The fallen knight owns the clock for both poses. Leave the simulation
    // counter untouched so the next duel and saved games keep their timing.
    internal const int Strike = 20, Flight = 44, Rebound = 12;
    internal static (int Frame, float Back, float Lift, float Opacity) Knockback(Serf fallen) =>
        Knockback(fallen.Counter, fallen.SerfState);

    internal static (int Frame, float Back, float Lift, float Opacity) Knockback(int remaining, State state)
    {
        // A victorious gate guard is already walking home. Only the other
        // winners perform Finish(), so only their opponents wait for its cut.
        int impact = state == State.KnightAttackingDefeat ? 0 : Strike;
        int age = Serf.KnightDeathCounter - remaining - impact;
        if (age < 0) return (0, 0, 0, 1);
        float flight = Math.Min(1, age / (float)Flight);
        float bounce = Math.Clamp((age - Flight) / (float)Rebound, 0, 1);
        float slide = Math.Clamp((age - Flight) / 22f, 0, 1);
        float fade = Math.Clamp((age - Flight - Rebound) / 56f, 0, 1);
        // Frame zero is the standing guard. Recoil on the actual contact frame.
        int frame = age < Flight ? 1 + age * 10 / Flight : 11 + Math.Min(4, (age - Flight) / 4);
        return (frame, 16 * flight + 3 * slide * (2 - slide),
            36 * flight * (1 - flight) + 5 * bounce * (1 - bounce),
            1 - fade * fade * (3 - 2 * fade));
    }

    // Follow the rising cut through, salute with the blade overhead, recover.
    internal static int Finish(int remaining)
    {
        int t = Math.Clamp(Serf.KnightDeathCounter - remaining, 0, Serf.KnightDeathCounter);
        return t < Strike ? t / 2 : t < Strike + 15 ? Contact + (t - Strike) / 3 :
            t < 76 ? 15 : Math.Min(Frames - 1, 15 + (t - 76) / 10);
    }

    internal const int Frames = 20, Contact = 10, Techniques = 6;

    // Both counters expire on the same tick. This key is constant for an
    // exchange, survives a reload and never consumes a simulation random number.
    internal static (int Variant, int Phase) Exchange(uint now, int counter, bool defending, bool sparring)
    {
        uint beat = sparring ? now / Serf.ArenaSparringMoveTicks : (now + (uint)Math.Max(0,counter)) / 64;
        int technique = (int)(beat % Techniques);
        bool parry = defending != (((beat + beat / Techniques) & 1) != 0);
        // Keep contact at 35 ticks remaining, or halfway through an arena move.
        int phase = sparring ? counter * Frames / Serf.ArenaSparringMoveTicks :
            counter >= 36 ? Math.Max(0, Contact - 1 - (counter - 36) / 4) : Frames - 1 - Math.Max(0,counter) * Contact / 36;
        return (technique + (parry ? Techniques : 0), phase);
    }

    // Preserve the step on the map while bringing the two wrists into the
    // same coordinate system as the weapons over the course of the stroke.
    internal static float Distance(int phase, int variant)
    {
        float distance = DuelChoreography.At(variant, phase).Distance;
        float close = Math.Clamp(Math.Min(phase - 3, 17 - phase) / 6f, 0, 1);
        return distance * (1 - close * (1 - IWorkerPart.Scale));
    }

    internal static int DefenderStep(bool attackerRight, int counter, int duration)
    {
        float progress = Math.Clamp(1 - (counter + 1f) / duration, 0, 1);
        return (int)MathF.Round((attackerRight ? -1 : 1) * Stance * progress);
    }

    internal static DuelPose Approach(int side, int remaining, int duration, bool retreat = false)
    {
        float t = Math.Clamp(1f - remaining / (float)duration, 0, 1);
        float progress = t * t * (3 - 2 * t);
        int x = (int)MathF.Round(side * Stance * (retreat ? 1 - progress : progress));
        // Back into position facing the opponent. Reverse the gait, never the
        // facing, so drawing the sword does not cause a half-turn in one frame.
        int step = (int)(t * 8);
        int frame = t >= .93f ? -1 : (side > 0 ? 24 : 0) + (retreat ? step : -step & 7);
        return new(x, side > 0, frame);
    }

    internal static bool AttackerRight(Serf knight) => knight.SerfState is
        State.KnightAttacking or State.KnightDefending or State.KnightAttackingDefeat || knight.DuelAttackerRight;

    internal static int FlagOffset(Serf knight) =>
        knight.ReturningFromDuel || knight.SerfState == State.LeavingBuilding &&
        knight.LeavingBuildingNextState == State.KnightPrepareDefending ? -Stance : 0;

    internal static DuelPose? Transition(Game game, Serf knight)
    {
        // Both gate states reset the countdown to 32 while defenders are
        // on patrol. Complete the step before that repeating interval.
        const int patrolWait = 32;
        int side = knight.DuelAttackerRight ? 1 : -1;
        switch (knight.SerfState)
        {
            case State.KnightEngagingBuilding when knight.Animation == 167:
                return Approach(1, knight.Counter - patrolWait, 191 - patrolWait);
            case State.KnightEngagingBuilding:
            case State.KnightPrepareAttacking:
                return new(Stance, true);
            case State.KnightOccupyEnemyBuilding when knight.Animation == 179:
                return Approach(1, knight.Counter - patrolWait, 127 - patrolWait, retreat: true);
            case State.KnightOccupyEnemyBuilding:
                // First arrival still carries the walking animation from
                // the last road tile. Hold the flag facing the gate.
                return new(0, true);
            case State.KnightPrepareDefending:
                return new(-Stance, false);
            case State.KnightEngageAttackingFreeJoin:
                return Approach(side, knight.Counter, 191);
            case State.KnightPrepareAttackingFree:
                return new(side * Stance, side > 0);
            case State.KnightEngageDefendingFree:
                return new(0, side < 0);
            case State.KnightPrepareDefendingFreeWait:
                return new(-side * Stance, side < 0);
            case State.KnightAttackingVictory:
            case State.KnightAttackingVictoryFree:
            case State.KnightDefendingVictoryFree:
                bool gate = knight.SerfState == State.KnightAttackingVictory;
                bool attacker = knight.SerfState == State.KnightAttackingVictoryFree;
                var fallen = gate ? game.GetSerf((uint)knight.AttackingDefenderIndex) :
                    attacker ? game.GetSerf((uint)knight.FallenDefenderIndex) : game.GetSerfAtPosition(knight.Position);
                // The survivor's counter is zero, the fallen knight owns the clock.
                int remaining = fallen?.SerfType == Serf.Type.Dead ? fallen.Counter : 0;
                int winnerSide = gate ? 1 : attacker ? side : -side;
                return gate || remaining > 112 ?
                    new(winnerSide * Stance, winnerSide > 0, FinishPhase: Finish(remaining)) :
                    Approach(winnerSide, remaining, 112, retreat: true);
            default:
                return null;
        }
    }
}
