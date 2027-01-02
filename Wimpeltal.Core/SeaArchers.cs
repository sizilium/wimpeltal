using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Archers at sea. They stay members of their post and keep their seat there. A ship borrows them:
// they walk to its harbour, go aboard, follow the knights of a landing party and come back with them.
internal sealed partial class Bowman
{
    // The ship he belongs to for now, 0 for none.
    internal uint Boat;
    // In the ship: no place on the map, no shot, no danger.
    internal bool Aboard;

    Ship Lender => Boat == 0 ? null : game.Ships.Find(s => s.Index == Boat);

    // Where he goes to get on his ship, or None while it is under way.
    uint Gangway => Lender is not { } ship ? Ship.None :
        ship.Beaching == 2 ? ship.Shore :
        ship.Phase == ShipPhase.Docked && game.GetBuilding(ship.House) is { } harbour && harbour.Player == home.Player
            ? Map.MoveDownRight(harbour.Position) : Ship.None;

    internal void GoToSea(Ship ship) => Boat = ship.Index;

    internal void StayAboard(Bowman before)
    {
        (Boat, Aboard) = (before.Boat, true);
        Position = Previous = before.Position;
    }

    // Over the plank onto the land, in reach of his knight if there is one.
    internal void LandAt(uint from, uint to, uint knight)
    {
        Aboard = false;
        Position = from;
        Move(to, false);
        leader = knight;
    }

    // The ship went down, or he is too far from home to walk: the next boat brings him to his post.
    internal void FerryHome()
    {
        Boat = 0;
        Aboard = false;
        leader = 0;
        DrawingFor = 0;
        SalvoPair = 0;
        Position = Previous = home.Position;
        moved = game.SimulationTicks;
        StrideCredit = 0;
    }

    // Between ship and beach: his feet on the plank, seen from his field.
    internal System.Numerics.Vector2? OnPlank(out float lift, out System.Numerics.Vector2 facing)
    {
        (lift, facing) = (0, default);
        bool wet = Map.IsInWater(Position);
        if (Boat == 0 || Lender is not { Beaching: 2 } ship || !(wet ? Previous == ship.Shore : Position == ship.Shore && Map.IsInWater(Previous) && Progress < 1)) return null;
        var feet = ship.PlankFeet(Position, wet ? Progress : 1 - Progress, out lift, out facing);
        if (!wet) facing = -facing;
        return feet;
    }

    internal bool LivesOn(uint tile) => Map.IsleAt(home.Position) == Map.IsleAt(tile);

    // False: his ship has nothing to do with his next step.
    bool AdvanceToBoat(bool justArrived)
    {
        if (!Map.Island || leader != 0 || Progress < 1 || Drawing) return false;
        uint goal = Gangway;
        if (Boat != 0 && goal == Ship.None) Boat = 0;
        if (Boat == 0)
        {
            if (AtHome || LivesOn(Position)) return false;
            FerryHome();
            return true;
        }
        bool afloat = Map.IsInWater(Position);
        if (Position == goal && !afloat && Lender.Beaching == 2)
        {
            // Through the surf to the plank.
            Move(Serf.Surf(Map, Lender), justArrived);
            return true;
        }
        if (Position == goal || afloat)
        {
            Aboard = true;
            Previous = Position;
            return true;
        }
        uint next = Position == home.Position ? Map.MoveDownRight(home.Position) : FirstStep(goal, 0);
        if (next != Position) Move(next, justArrived);
        else if (!LivesOn(Position)) FerryHome();
        return true;
    }
}

internal sealed partial class Ship
{
    internal const int Bows = 34;
    internal const int Watch = 35;
    internal int ArchersWanted;
    // Those who have left their post for this ship, wherever they are. Counted anew every second.
    internal int Archers;

    internal IEnumerable<Bowman> Crew => game.Buildings.Where(b => b.Player == Owner).SelectMany(b => b.AllArchers).Where(a => a.Boat == Index);
    // Somebody is on land who still has to come back.
    internal bool MenAshore => Party.Count > 0 || Beaching == 2 && Archers > 0 && Crew.Any(a => !a.Aboard);

    internal void CountArchers() => Archers = ArchersWanted == 0 && Archers == 0 ? 0 : Crew.Count();

    internal IEnumerable<Bowman> ArchersNear(Building harbour) => game.Buildings.Where(b => b.Player == Owner && b.AllArchers.Count != 0)
        .SelectMany(b => b.AllArchers).Where(a => a.Boat == 0 && a.ReadyToFollow && a.LivesOn(harbour.Position));

    // One at a time. Those who shoot best come first, from the nearest posts.
    void MoveArchers(Building harbour)
    {
        if (game.RulesV75) { BoardArcher(harbour); return; }
        uint gate = game.Map.MoveDownRight(harbour.Position);
        if (Archers > ArchersWanted)
        {
            // First whoever is still on the way, then those of this island. The others stay aboard.
            var away = Crew.Where(a => !a.Aboard || a.LivesOn(gate)).OrderBy(a => a.Aboard).ThenBy(a => a.Rank).FirstOrDefault();
            if (away == null) return;
            if (away.Aboard) away.LandAt(gate, gate, 0);
            away.Boat = 0;
        }
        else if (Archers < ArchersWanted && Free > 0)
            ArchersNear(harbour).OrderByDescending(a => a.Rank).ThenBy(a => game.Map.Distance(a.Home.Position, gate)).ThenBy(a => a.Home.Index).FirstOrDefault()?.GoToSea(this);
        CountArchers();
    }

    // Behind the knights, one for each of them, over the same plank.
    bool LandArcher()
    {
        if (Archers == 0 || Party.Count == 0) return false;
        var crew = Crew.ToList();
        if (crew.Find(a => a.Aboard) is not { } bow) return false;
        foreach (uint id in Party)
        {
            if (crew.Exists(a => a.Leads(id)) || game.GetSerf(id) is not { } knight || game.Map.IsInWater(knight.Position)) continue;
            bow.LandAt(Serf.Surf(game.Map, this), Shore, id);
            return true;
        }
        return false;
    }
}

internal partial class Serf
{
    internal static uint Surf(Map map, Ship ship) => map.Move(ship.Shore, SurfStep(map, ship));
}
