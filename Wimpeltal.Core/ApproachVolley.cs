using System;
using System.Numerics;

namespace Wimpeltal;

internal partial class Serf
{
    // A firing opportunity is a real closing step, not a stationary patrol,
    // an arrival in the queue at the gate, or a free scan of all towers.
    void CheckApproachVolley(uint previous)
    {
        if (Position == previous || SerfState != State.KnightFreeWalking) return;
        if (Boat == 0) { CheckApproachVolley(previous, ActiveAssault); return; }
        // Men from a ship come under fire from every post whose archers see them.
        foreach (var post in Game.Buildings)
            if (post.ArcherCount != 0 && !post.IsBurning && !Game.AreAllies(post.Player, Player)) CheckApproachVolley(previous, post);
    }

    // Whether archers of this post may shoot at him on his march.
    internal bool Marches(Building post) => SerfState == State.KnightFreeWalking &&
        (ActiveAssault == post || Boat != 0 && !Game.AreAllies(post.Player, Player));

    void CheckApproachVolley(uint previous, Building post)
    {
        if (post is not { BowGuardEnabled: true, BowCapacity: > 0 }) return;
        int range = Game.Map.Distance(post.Position, previous);
        if (range < 3 || range > post.BowRange || Game.Map.Distance(post.Position, Position) >= range) return;
        Bowman ready = null;
        foreach (var guard in post.AllArchers)
        {
            if (guard.Marcher == this) return;
            if (ready == null && !guard.Away && guard.CanShoot(previous) && guard.ClearShot(Position))
                ready = guard;
        }
        if (ready == null || ready.DuelInReach()) return;
        // The protected guard must remain available to answer fire arrows.
        foreach (var b in Game.Buildings)
        {
            if (b.ArcherCount == 0 || b.Player != Player) continue;
            foreach (var bow in b.AllArchers)
                if (bow.EscortsAttack(this, post)) return;
        }
        ready.AimAtMarcher(this);
    }

    // The simulation stores the end of a stride. Both the arrow and the
    // first frame of a fall need the interpolated footprint instead.
    internal Vector2 MarchOffset
    {
        get
        {
            if (Animation is < 0 or >= 81 || Counter <= 0) return default;
            var from = Game.Map.Move(Position, ((Direction)(Animation / 9 % 6)).Reverse());
            return Render.CivilianFlight.Delta(Game.Map, Position, from) * Math.Min(1, (Counter + 1f) / AnimationDuration);
        }
    }

    internal Vector2? ArrowFall;
    internal void FallOnApproach()
    {
        ArrowFall = MarchOffset;
        SetState(State.KnightAttackingDefeat);
        state.Tick = Game.Tick;
        Animation = 152 + (int)SerfType;
        Counter = KnightDeathCounter;
        SerfType = Type.Dead;
    }
}

internal sealed partial class Bowman
{
    // Like gallery and merchant draws, keep this target in the existing
    // draw/salvo fields so resuming doesn't reroll or lose an arrow.
    const uint MarchAim = 1u << 29;
    bool DrawingAtMarcher => Drawing && DrawingFor is >= MarchAim and < GalleryAim;
    internal bool InApproachVolley => DrawingAtMarcher || SalvoPair is >= MarchAim and < GalleryAim;
    internal Serf Marcher => InApproachVolley ? game.GetSerf(ExchangeTag & ~MarchAim) : null;

    internal bool EscortsAttack(Serf knight, Building post) =>
        leader != 0 && Ammo > 0 && game.GetSerf(leader) is { } k &&
        k.AssaultOrder == knight.AssaultOrder && k.BowAssaultTarget == post;

    internal bool DuelInReach()
    {
        // Called only when considering a new volley.
        for (uint i = 1; i < (InField ? 37u : home.BowFieldSize); i++)
        {
            var tile = Map.PositionAddSpirally(Position, i);
            if (Serf.DuelAt(game, tile) is { } duel &&
                (game.AreAllies(duel.Player, home.Player) ||
                 game.GetSerf((uint)(duel.DuelPair >> 32)) is { } opponent &&
                 game.AreAllies(opponent.Player, home.Player)) && WithinRange(tile)) return true;
        }
        return false;
    }

    internal void FocusOnDuel(uint tile)
    {
        if (!(InApproachVolley || InFireExchange || InEngineVolley) || !WithinRange(tile)) return;
        var partner = FirePartner;
        if (partner != null)
        {
            if (partner.WithinRange(tile)) partner.SwitchToDuel();
            else partner.CancelFire();
        }
        SwitchToDuel();
    }

    void SwitchToDuel()
    {
        CancelFire();
        // The spent bundle stays spent. Allow immediate support on a change
        // of target; a cancelled third impact must not grant a second effect.
        fired = unchecked(game.SimulationTicks - 15u * Global.TICKS_PER_SEC);
    }

    internal void AimAtMarcher(Serf knight) => Aim(MarchAim | knight.Index, knight.Position, false);

    internal void AdvanceApproachVolley()
    {
        var knight = Marcher;
        if (knight?.Marches(home) != true ||
            !AtHome || !home.BowGuardEnabled || home.BowCapacity == 0 || !WithinRange(knight.Position) ||
            game.GetSerfAtPosition(knight.Position) != knight || Drawing && Ammo == 0)
        {
            CancelFire();
            return;
        }
        Target = knight.Position;
        if (Drawing)
        {
            if (game.SimulationTicks - DrawStart >= ReleaseTick) Fire(Target, 0);
            return;
        }
        if (ShotAge < ThirdImpact) return;
        SalvoPair = 0;
        experience++;
        // One roll per completed volley. Preserve rule 56's exact 5% cutoff for replays.
        int lethalPercent = game.RulesV57 ? 8 : 5;
        if (game.RandomInt() * 100 < lethalPercent * (ushort.MaxValue + 1)) knight.FallOnApproach();
    }
}
