using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// A Tribock against ships. It is wound up, waits for the ship and aims ahead of it. A stone in the
// air follows nobody: whoever turns in time gets away with a shower.
internal sealed partial class Tribock
{
    // The ship it is after, 0 for a target on land.
    internal uint Prey;
    internal Ship PreyShip => Prey == 0 ? null : game.Ships.Find(s => s.Index == Prey);
    // Further away nobody starts to wind.
    internal const int Lookout = 24;

    internal Game World => game;
    internal bool Huntable(Ship ship) => ship is { Afloat: true } && !game.AreAllies(ship.Owner, Owner);
    internal bool InReach(Ship ship) => Huntable(ship) && CanFireFrom(Position, ship.Position, true);
    internal bool InSight(Ship ship) => Huntable(ship) && game.Map.Distance(Position, ship.Position) <= Lookout;
    bool HoldsFire => Prey != 0 && !InReach(PreyShip);
    // Wound up with the trigger in the hand.
    internal bool LiesInWait => Prey != 0 && Phase == SiegePhase.Winding && Elapsed >= PhaseLength;

    internal bool AimAt(Ship ship)
    {
        if (WaitingToFire || CuttingTrees || !InSight(ship) || Stones < 1 || Fighting || !HasOperators ||
            Phase is not (SiegePhase.Idle or SiegePhase.Ready) || !CanStand(Position)) return false;
        (Prey, Target, Victim, Enemy, Machine) = (ship.Index, ship.Position, 0, ship.Owner, false);
        if (Phase == SiegePhase.Idle) BeginDeployment();
        else Enter(SiegePhase.Winding);
        game.GetPlayer(Enemy).WarnOfSiege(this);
        return true;
    }

    // The barrel of the engine follows the ship.
    void TrackPrey()
    {
        if (Prey == 0) return;
        if (Target == None) Prey = 0;
        else if (PreyShip is { } ship && Huntable(ship)) Target = ship.Position;
        else
        {
            LoseTarget();
            if (Target == None) Prey = 0;
        }
    }
}

// Goods from a wreck. They float for a while and belong to whoever fishes them out.
internal sealed class Flotsam
{
    internal uint Position, Until;
    internal Good Good;
    internal int Count;
}

public partial class Game
{
    internal const int FloatSeconds = 300;
    internal readonly List<Flotsam> Drift = new();

    // Where the stone comes down, in the units of the ships. At anchor nine in ten hit. Speed makes it
    // harder, and a ship in a curve is the hardest to aim ahead of.
    internal void AimAhead(SiegeShot shot, Ship ship)
    {
        int steps = ship.Phase == ShipPhase.Sailing ? shot.Duration / Ship.StepTicks : 0;
        int wide = 19 + 20 * ship.Speed / Ship.Cruise + 44 * Math.Min(Math.Abs(ship.Rudder), 90) / 90;
        int Scatter() => (RandomInt() % (wide + 1) + RandomInt() % (wide + 1) - wide) * Ship.Unit;
        var (dx, dy) = ship.Drift(steps);
        shot.Prey = ship.Index;
        shot.AimX = ship.X + dx + Scatter();
        shot.AimY = ship.Y + dy + Scatter();
    }

    void ImpactAtSea(SiegeShot shot)
    {
        // Also a ship that only happens to be there.
        foreach (var ship in Ships)
        {
            if (!ship.Afloat || AreAllies(ship.Owner, shot.Owner) || !ship.Covers(shot.AimX, shot.AimY)) continue;
            shot.Hit = true;
            Report(new(shot.AimX, shot.AimY, Ship.StoneDamage, ship.Index, ShipBlow.Stone));
            GetPlayer(ship.Owner).WarnOfAttack(ship.Position, shot.Owner, Notification.Type.None);
            ship.Hurt(Ship.StoneDamage, ship.SideOf(shot.AimX - ship.X, shot.AimY - ship.Y));
            RecordTribockHit(shot.Owner);
            return;
        }
        Report(new(shot.AimX, shot.AimY, 0, 0, ShipBlow.Stone));
    }

    // Half of the hold floats, the rest goes down with the ship.
    internal void Scatter(Ship ship)
    {
        uint spot = 1;
        for (int good = 0; good < Ship.Goods; good++)
        {
            int rest = (ship.Cargo[good] + 1) / 2;
            for (int i = rest; i < ship.Cargo[good]; i++) LoseResource((Good)good);
            while (rest > 0 && spot < 61 && Map.PositionAddSpirally(ship.Position, spot) is var at)
            {
                spot += 2;
                if (!Map.IsSea(at) || Map.IsQuay(at)) continue;
                int count = Math.Min(3, rest);
                Drift.Add(new() { Position = at, Good = (Good)good, Count = count, Until = GameTime + FloatSeconds });
                rest -= count;
            }
            for (; rest > 0; rest--) LoseResource((Good)good);
        }
    }

    // Once a second: the crew of a ship nearby takes aboard what fits, one piece after the other.
    void UpdateDrift()
    {
        for (int i = Drift.Count - 1; i >= 0; i--)
        {
            var crate = Drift[i];
            if (Ships.Find(s => s.Afloat && !s.Supplying && s.Beaching == 0 && s.Free > 0 && s.Lift < 0 && Map.Distance(s.Position, crate.Position) <= 2) is { } ship)
            {
                ship.Cargo[(int)crate.Good]++;
                crate.Count--;
                Report(new(ship.X, ship.Y, 0, ship.Index, ShipBlow.Salvage));
            }
            else if (GameTime >= crate.Until)
                for (; crate.Count > 0; crate.Count--) LoseResource(crate.Good);
            if (crate.Count <= 0) Drift.RemoveAt(i);
        }
    }
}

internal sealed partial class Ship
{
    // As far as it gets in so many steps if nobody touches the wheel.
    internal (int X, int Y) Drift(int steps) => (Share(Speed * steps, Cos(Heading)), Share(Speed * steps, Sin(Heading)));

    internal bool Covers(int x, int y)
    {
        long dx = x - X, dy = y - Y;
        long along = (dx * Cos(Heading) + dy * Sin(Heading)) / 16384, across = (dy * Cos(Heading) - dx * Sin(Heading)) / 16384;
        return Math.Abs(along) <= HullHalf && Math.Abs(across) <= 13 * Unit;
    }
}
