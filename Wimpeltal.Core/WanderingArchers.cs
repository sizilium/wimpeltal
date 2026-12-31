using System;

namespace Wimpeltal;

// Rule 39: an archer on his way stops for a duel within his reach, whoever
// fights it, and shoots for the knight on his side. The bonus is the same as at
// the start of a duel, and each side still gets a single salvo per duel.
public partial class Game
{
    // Also: the builder of an archer tower uses what has already arrived.
    internal bool RulesV39 { get; set; } = true;
    // Rule 40: logs go to a bowyer with an incomplete store before any sawmill.
    internal bool RulesV40 { get; set; } = true;
    internal bool RulesV41 { get; set; } = true;

    // At a new exchange a gallery may have finished reloading or recovered
    // from a previous salvo. Only check live duels, never poll idle towers.
    internal void CheckGallerySupport(Serf attacker, Serf defender)
    {
        if (!RulesV41 || !RulesV39 || !BowRules || !attacker.DuelRunning) return;
        TryDraw(attacker, null);
        TryDraw(defender, attacker.BowAssaultTarget);

        void TryDraw(Serf knight, Building post)
        {
            if (!attacker.TimeForVolley || !attacker.CanSupport(knight.Player, out bool attacking)) return;
            var bow = Supporter(knight, preferred: post, lateDuel: attacker.Index);
            bow?.Aim(attacker.Index, attacker.Position, false, attacker.ImpactFor(attacking));
        }
    }
}

internal sealed partial class Bowman
{
    internal bool DuelVolley => game.RulesV57 && PendingSalvo && !FireArrow && !InApproachVolley;
    bool StandsForSalvo => DuelVolley || ShotAge <= SalvoEnd && SalvoPair != CancelledSalvo;

    // Fire and approach shots use a fixed clock. For a supported duel only
    // the first impact counts. The other draws follow the knights' exchanges.
    const ulong CancelledSalvo = ulong.MaxValue;
    internal const int FirstImpact = 45, ThirdImpact = ThirdDraw + FirstImpact;
    internal ulong SalvoPair;
    internal bool PendingSalvo => SalvoPair is not (0 or CancelledSalvo);

    internal void AdvanceSalvo()
    {
        var duel = game.GetSerf((uint)SalvoPair);
        if (duel == null || !(duel.DuelRunning || DuelVolley && duel.InLastExchange && !duel.HasReservedSalvo(home.Player)) ||
            duel.DuelPair != SalvoPair ||
            game.GetSerf((uint)(SalvoPair >> 32)) is not { IsKnight: true } opponent ||
            opponent.Position != duel.Position || Position != Origin || Progress < 1 ||
            !home.BowGuardEnabled || home.BowCapacity == 0 || !WithinRange(duel.Position) ||
            (FireArrow ? !FireTargetValid() : duel.Position != Target || !duel.HasActiveSalvo(home.Player)))
        {
            SalvoPair = CancelledSalvo;
            return;
        }
        // The first hit converts the saved reservation into support. Keep
        // tracking the pair so the remaining arrows stop if the duel ends.
        if (!FireArrow && ShotAge >= FirstImpact && duel.HasReservedSalvo(home.Player))
        {
            duel.ReceiveSupport(game.AreAllies(home.Player, duel.Player), SupportPercent);
            experience++;
        }
        if (DuelVolley || ShotAge < ThirdImpact) return;
        SalvoPair = 0;
        if (FireArrow)
        {
            if (InField) game.GetBuildingAtPosition(Target).ReceiveFireArrow(game.RandomInt());
            experience++;
        }
    }

    bool FireTargetValid()
    {
        if (Map.Distance(Position, Target) is < 2 or > 4 || !ClearShot(Target)) return false;
        return !InField || game.GetBuildingAtPosition(Target) is { BowCapacity: > 0, IsBurning: false } enemy &&
            !game.AreAllies(home.Player, enemy.Player);
    }

    bool HelpNearbyDuel()
    {
        if (Ammo == 0 || ShotAge < 15 * Global.TICKS_PER_SEC) return false;
        for (int i = 7; i < 37; i++)
        {
            var duel = Serf.DuelAt(game, Map.PositionAddSpirally(Position, (uint)i));
            if (duel == null || !duel.TimeForVolley || !duel.CanSupport(home.Player, out bool attacking) ||
                !CanShoot(duel.Position, wandering: true)) continue;
            Aim(duel.Index, duel.Position, false, duel.ImpactFor(attacking));
            return true;
        }
        return false;
    }

    internal void ReleaseForDuel()
    {
        if (!Drawing || game.SimulationTicks - DrawStart < ReleaseTick) return;
        // The first exchange of a duel releases its own two shooters.
        if (game.GetSerf(DrawingFor) is not { DuelRunning: true } duel || duel.Position != Target) return;
        if (duel.CanSupport(home.Player, out bool attacking) && CanShoot(Target, DrawingFor, wandering: true))
        {
            int percent = SupportPercent;
            Fire(Target, 0, impactX: ImpactX);
            if (game.TimedSalvos) duel.ReserveSalvo(attacking);
            else duel.ReceiveSupport(attacking, percent);
        }
        else DrawingFor = 0;
    }
}

internal partial class Serf
{
    // Behind the outcome in bit 0: which side has had its salvo.
    const int AttackerSupported = 2, DefenderSupported = 4;
    const int AttackerReserved = 8, DefenderReserved = 16;
    internal ulong DuelPair => ((ulong)(uint)stateData.Attacking.DefenderIndex << 32) | Index;
    internal void ReserveSalvo(bool attacking) =>
        stateData.Attacking.AttackerWon |= attacking ? AttackerReserved : DefenderReserved;
    internal bool HasActiveSalvo(uint player)
    {
        var mask = Game.AreAllies(player, Player)
            ? AttackerReserved | AttackerSupported : DefenderReserved | DefenderSupported;
        return (stateData.Attacking.AttackerWon & mask) != 0;
    }
    internal bool HasReservedSalvo(uint player)
    {
        bool attacking = Game.AreAllies(player, Player);
        return (stateData.Attacking.AttackerWon & (attacking ? AttackerReserved : DefenderReserved)) != 0;
    }
    bool AttackerLoses => (stateData.Attacking.AttackerWon & 1) == 0;

    // The first exchange is over and the outcome is not on show yet.
    bool InExchange => IsKnight && SerfState is State.KnightAttacking or State.KnightAttackingFree &&
        stateData.Attacking.AttackerWon >= 0;
    internal bool DuelRunning => InExchange && KnightAttackMoves[stateData.Attacking.Move] >= 0;
    internal bool InLastExchange => InExchange && KnightAttackMoves[stateData.Attacking.Move] < 0;

    // The next move index and the counter survive a save. Each exchange lasts
    // at least 72 ticks. Draw midway and in the last exchange, so the last
    // impact lands 27 ticks before the result, even with variable move times.
    internal int DuelShotAge(int age)
    {
        const int spacing = 100;
        if (!InExchange || age < spacing) return age;
        int move = stateData.Attacking.Move;
        int remaining = 0;
        while (KnightAttackMoves[move + remaining] >= 0)
            if (++remaining > 4) return age;
        int phase = 72 - Counter;
        if (remaining == 0 && phase >= 0 && age - phase >= spacing + Bowman.ShotEnd + 1)
            return phase;
        // A late arrival still needs time to nock the second arrow.
        int second = remaining == 4 ? Math.Min(phase, age - spacing) : age - spacing;
        return second is >= 0 and <= Bowman.ShotEnd ? second : age;
    }

    // Do not start a volley if the final exchange will already be over.
    internal bool TimeForVolley
    {
        get
        {
            if (!Game.TimedSalvos) return true;
            int remaining = Counter < 0 ? 72 : Counter;
            for (int move = stateData.Attacking.Move; KnightAttackMoves[move] >= 0; ++move)
            {
                if (remaining > Bowman.FirstImpact) return true;
                remaining += 72;
            }
            return false;
        }
    }

    internal static Serf DuelAt(Game game, uint position)
    {
        var knight = game.GetSerfAtPosition(position);
        if (knight?.SerfState is State.KnightDefending or State.KnightDefendingFree)
            foreach (var other in game.Serfs)
                if (other.Position == position && other.DuelRunning &&
                    other.stateData.Attacking.DefenderIndex == (int)knight.Index) return other;
        return knight is { DuelRunning: true } ? knight : null;
    }

    internal bool CanSupport(uint player, out bool attacking)
    {
        attacking = Game.AreAllies(player, Player);
        var defender = Game.GetSerf((uint)stateData.Attacking.DefenderIndex);
        return defender is { IsKnight: true } && (attacking || Game.AreAllies(player, defender.Player)) &&
            (stateData.Attacking.AttackerWon & (attacking ? AttackerSupported | AttackerReserved
                : DefenderSupported | DefenderReserved)) == 0;
    }

    // The arrow lands on the side of the opponent.
    internal int ImpactFor(bool attacking)
    {
        int side = Render.DuelPose.AttackerRight(this) ? Render.DuelPose.Stance : -Render.DuelPose.Stance;
        int centre = SerfState == State.KnightAttackingFree ? Render.RoadCurve.RecordedCentre(Game, Position) : 0;
        return attacking ? centre - side : centre + side;
    }

    internal (uint, uint) WeightsForTest(Serf defender) => FightWeights(this, defender, 0);
    internal bool LateSalvoForTest(bool won, bool attacking, int percent)
    {
        stateData.Attacking.AttackerWon = won ? 1 : 0;
        // Exercise the fallback for duels begun in older saves.
        stateData.Attacking.AttackWeight = 0;
        ReceiveSupport(attacking, percent);
        return !AttackerLoses;
    }

    // The outcome is already drawn. A losing side gets exactly the part of its
    // chance that the salvo would have added at the start.
    internal void ReceiveSupport(bool attacking, int percent)
    {
        var duel = stateData.Attacking;
        var defender = Game.GetSerf((uint)duel.DefenderIndex);
        int state = (duel.AttackerWon & ~(attacking ? AttackerReserved : DefenderReserved)) |
            (attacking ? AttackerSupported : DefenderSupported);
        if (Game.TimedSalvos && duel.AttackWeight != 0)
        {
            if (attacking) duel.AttackWeight = Bowman.SupportedWeight(duel.AttackWeight, percent);
            else duel.DefenseWeight = Bowman.SupportedWeight(duel.DefenseWeight, percent);
            bool won = AttackerWins(duel.AttackWeight, duel.DefenseWeight, duel.Roll,
                Game.GetPlayer(Player).CombatBias - Game.GetPlayer(defender.Player).CombatBias);
            duel.AttackerWon = (state & ~1) | (won ? 1 : 0);
            return;
        }
        if (AttackerLoses == attacking)
        {
            var (attack, defense) = FightWeights(this, defender, 0);
            // A salvo of the other side counts as that of a beginner.
            uint Supported(uint weight) => Game.RulesV45
                ? Bowman.SupportedWeight(weight, Game.BowSupportPercent(0))
                : weight * 7 / 5;
            if (!attacking && (duel.AttackerWon & AttackerSupported) != 0) attack = Supported(attack);
            if (attacking && (duel.AttackerWon & DefenderSupported) != 0) defense = Supported(defense);
            ulong own = attacking ? attack : defense, other = attacking ? defense : attack;
            int bias = Math.Clamp(Game.GetPlayer(Player).CombatBias - Game.GetPlayer(defender.Player).CombatBias, -20, 20) * 65536 / 1000;
            long Chance(ulong weight) => Math.Clamp((long)(weight * 65536 / (weight + other)) + (attacking ? bias : -bias), 0, 65535);
            long before = Chance(own), after = Chance(own * (ulong)(100 + percent) / 100);
            if (Game.RandomInt() * (65536 - before) < (after - before) * 65536) state ^= 1;
        }
        duel.AttackerWon = state;
    }
}
