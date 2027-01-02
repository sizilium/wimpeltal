using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Knights land on an open beach. The bow runs up, the plank falls, one man after the other wades
// ashore and attacks the chosen house as in any other assault. Whoever has nothing left to do
// walks back, and the ship waits for everybody.
internal sealed partial class Ship
{
    // The field on which the men set foot, and the house they are after.
    internal uint Shore = None, Foe;
    // 1: the bow turns to the beach and runs up, 2: it lies there with the plank down.
    internal int Beaching;
    // Back aboard, all of you.
    internal bool Recall;
    // Those ashore, by their number. Their places aboard are kept.
    internal readonly List<uint> Party = new();
    // The order for afterwards: its number plus one, as in Game.SeaOrder.
    internal uint Next, NextValue, NextExtra;

    // One man needs this long over the plank, twelve of them about twenty seconds.
    internal const int PlankTicks = 80;
    const int RunUpPace = 320;

    // Where the plank lies on the rail beside the stem, in units of the map from the middle of the ship. See ship-landing.js.
    const float RailX = 35.4f, RailY = 9.2f, RailHigh = 17.4f;

    // Somebody on the plank, drawn from his field. back: 0 on the beach, 1 at the rail. facing: up the plank.
    internal System.Numerics.Vector2 PlankFeet(uint field, float back, out float lift, out System.Numerics.Vector2 facing)
    {
        var map = game.Map;
        back = Math.Clamp(back, 0, 1);
        var (offset, heading, _) = Pose();
        var (sx, sy) = map.GroundStep(Position, Shore);
        var beach = new System.Numerics.Vector2(sx, sy) - offset;
        float c = MathF.Cos(heading), s = MathF.Sin(heading), side = c * beach.Y - s * beach.X < 0 ? -RailY : RailY;
        var plank = new System.Numerics.Vector2(c * RailX - s * side, s * RailX + c * side) - beach;
        facing = new(plank.X, plank.Y * .625f);
        lift = back * (RailHigh - 4 * ((int)map.GetHeight(Shore) - (int)map.GetHeight(Position)));
        var (fx, fy) = map.GroundStep(field, Shore);
        return new(fx + back * plank.X, .625f * (fy + back * plank.Y) - 4 * ((int)map.GetHeight(Shore) - (int)map.GetHeight(field)) - lift);
    }

    internal bool Assaults => !Recall && game.HostileHouse(Foe, Owner) != null;

    void ForgetBeach()
    {
        Shore = None;
        Foe = Next = NextValue = NextExtra = 0;
        Beaching = 0;
        Recall = false;
    }

    internal void BeginRunUp()
    {
        if (game.Map.Distance(Position, Shore) > 4) { ForgetBeach(); return; }
        Beaching = 1;
        Elapsed = Speed = Rudder = 0;
    }

    // Turns the bow to the beach, then runs up slowly until the keel touches.
    void RunUp()
    {
        Elapsed += StepTicks;
        var (sx, sy) = PlaceOf(Shore);
        int angle = AngleOf(sx - X, sy - Y);
        if (Math.Abs(Arc(Heading, angle)) > 700 && Elapsed < 40 * Global.TICKS_PER_SEC)
        {
            Speed = 0;
            SteerTo(angle);
            return;
        }
        Heading = angle;
        Rudder = 0;
        Speed = Math.Min(RunUpPace, Speed + 6);
        int dx = Share(Speed, Cos(Heading)), dy = Share(Speed, Sin(Heading));
        if (!Touches(X + dx, Y + dy, Heading, out _) && Length(sx - X, sy - Y) > HullHalf)
        {
            X += dx;
            Y += dy;
            return;
        }
        Speed = Elapsed = 0;
        Beaching = 2;
        game.Report(new(X + Share(HullHalf, Cos(Heading)), Y + Share(HullHalf, Sin(Heading)), 0, Index, 0));
        if (game.HostileHouse(Foe, Owner) is not { } house) return;
        if (house.IsMilitary()) house.SetUnderAttack();
        game.GetPlayer(house.Player).WarnOfAttack(house.Position, Owner);
    }

    void LandParty(int ticks)
    {
        Elapsed = Math.Min(Elapsed + ticks, PlankTicks);
        if (Assaults && Elapsed < PlankTicks && Troops.Count + Archers > 0) return;
        if (Assaults && LandArcher())
        {
            Elapsed = 0;
            return;
        }
        if (Assaults && Troops.Count > 0)
        {
            if (game.GetSerf(Troops[0]) is not { } man) Troops.RemoveAt(0);
            else if (man.WadeAshore(this))
            {
                Troops.RemoveAt(0);
                Party.Add(man.Index);
                Elapsed = 0;
            }
            return;
        }
        if (MenAshore) return;
        ArchersWanted = Archers;
        KnightsWanted = Troops.Count;
        // Called back: they stay aboard until the next order.
        if (Recall || game.HostileHouse(Foe, Owner) == null) Foe = 0;
        Recall = false;
        if (Next == 0) return;
        var (order, value, extra) = (Next - 1, NextValue, NextExtra);
        Next = NextValue = NextExtra = 0;
        game.SeaOrder(game.GetPlayer(Owner), order, Index, value, extra);
    }

    // The ship never leaves anybody behind: the men come back first, then it sails.
    internal bool Postpone(uint order, uint value, uint extra)
    {
        Recall = true;
        (Next, NextValue, NextExtra) = (order + 1, value, extra);
        return true;
    }

    internal bool CallBack()
    {
        if (Beaching != 2 || Recall || !MenAshore) return false;
        Recall = true;
        Next = NextValue = NextExtra = 0;
        return true;
    }

    internal void TakeAboard(Serf man)
    {
        Party.Remove(man.Index);
        Troops.Add(man.Index);
        KnightsWanted = Math.Max(KnightsWanted, Troops.Count);
    }

    // The ship is gone. Those ashore fight on and then look for another way home.
    void AbandonParty()
    {
        foreach (uint id in Party)
            if (game.GetSerf(id) is { } man && man.Boat == Index) man.Boat = Serf.Castaway;
        Party.Clear();
        ForgetBeach();
    }
}

// Where a ship lands and what its men attack there.
internal readonly record struct LandingPlan(uint Shore, uint Water, uint Foe);

public partial class Game
{
    // Whoever fell or moved into a house no longer belongs to the ship. At the end of every step, for a
    // save or another device can only take over men who exist.
    void CallRollAshore()
    {
        foreach (var ship in Ships)
            if (ship.Party.Count > 0) ship.Party.RemoveAll(id => GetSerf(id) is not { } man || man.Boat != ship.Index);
    }

    // As far as the men march from the beach.
    internal const int LandingMarch = 24;

    // A house that men from a ship can take: a post, a castle or a harbour of the enemy.
    internal Building HostileHouse(uint index, uint owner) => index != 0 && GetBuilding(index) is { IsBurning: false } house &&
        !AreAllies(house.Player, owner) && (house.IsDone && (house.IsMilitary() || house.IsOpenHarbour) || house.IsColonySite) ? house : null;

    // Steps on foot from one field to those around it.
    Dictionary<uint, int> OnFoot(uint from, uint player, int most)
    {
        var steps = new Dictionary<uint, int> { [from] = 0 };
        var open = new Queue<uint>();
        open.Enqueue(from);
        while (open.TryDequeue(out uint at))
        {
            int step = steps[at] + 1;
            if (step > most) break;
            for (int d = 0; d < 6; d++)
            {
                uint next = Map.Move(at, (Direction)d);
                if (steps.ContainsKey(next) || Map.BridgeEdges.ContainsKey((at, (Direction)d)) || !Wimpeltal.SiegeOrder.CanStep(Map, player, at, (Direction)d)) continue;
                steps[next] = step;
                open.Enqueue(next);
            }
        }
        return steps;
    }

    // From this beach straight out to sea: the field where a ship turns its bow to the land, or None.
    internal uint BeachWater(uint shore, int waters, HashSet<uint> quays)
    {
        if (Map.IsInWater(shore) || Map.IsQuay(shore) || !Serf.CanPatrolStand(Map, shore)) return Ship.None;
        uint best = Ship.None;
        int room = 0;
        for (int d = 0; d < 6; d++)
        {
            uint surf = Map.Move(shore, (Direction)d), at = surf;
            if (!Carries(surf)) continue;
            for (int i = 0; i < 2; i++)
            {
                at = Map.Move(at, (Direction)d);
                if (!Carries(at)) break;
                if (!Map.IsDeep(at) || Map.WatersAt(at) != waters || quays.Contains(at)) continue;
                int wide = 1 + Map.RoomAt(at);
                if (wide > room) { room = wide; best = at; }
                break;
            }
        }
        return best;

        bool Carries(uint at) => Map.IsSea(at) && !Map.IsEdge(at) && !Map.IsQuay(at) && !Map.IsReef(at);
    }

    // Aground the ship may lie in shallow water.
    int WatersOf(Ship ship)
    {
        for (uint i = 0; i < 37; i++)
            if (Map.PositionAddSpirally(ship.Position, i) is var near && Map.IsDeep(near)) return Map.WatersAt(near);
        return Map.WatersAt(ship.Position);
    }

    // The nearest houses that men from this ship can take. Most of a realm may lie far inland: a look
    // round for the sea costs little and spares those houses the search for a way on foot.
    internal List<uint> LandingGoals(Ship ship, int most)
    {
        int waters = WatersOf(ship);
        return Buildings.Where(b => HostileHouse(b.Index, ship.Owner) != null).Select(b => b.Position)
            .OrderBy(p => Map.Distance(p, ship.Position)).ThenBy(p => p)
            .Where(p => SeaWithin(p, LandingMarch + 3, waters) && PlanLanding(ship, p) != null).Take(most).ToList();
    }

    bool SeaWithin(uint at, int reach, int waters)
    {
        for (int y = -reach; y <= reach; y++)
            for (int x = -reach; x <= reach; x++)
                if (Map.WatersAt(Map.PositionAdd(at, x, y)) == waters) return true;
        return false;
    }

    // A tap on an enemy house or on a coast. Null: nothing to attack there, or no beach.
    internal LandingPlan? PlanLanding(Ship ship, uint tap)
    {
        if (tap >= Map.TileCount) return null;
        int waters = WatersOf(ship);
        var quays = QuayWater(44);
        uint house = Map.HasBuilding(tap) ? Map.GetObjectIndex(tap) : Map.Quays.GetValueOrDefault(tap);
        if (HostileHouse(house, ship.Owner) is { } foe)
        {
            LandingPlan? best = null;
            var least = (int.MaxValue, int.MaxValue, uint.MaxValue);
            foreach (var (shore, steps) in OnFoot(Map.MoveDownRight(foe.Position), ship.Owner, LandingMarch))
            {
                var rank = (steps, Map.Distance(shore, ship.Position), shore);
                if (rank.CompareTo(least) >= 0 || BeachWater(shore, waters, quays) is var water && water == Ship.None) continue;
                least = rank;
                best = new(shore, water, foe.Index);
            }
            return best;
        }
        int tries = 0;
        for (uint i = 0; i < 61 && tries < 4; i++)
        {
            uint shore = Map.PositionAddSpirally(tap, i), water = BeachWater(shore, waters, quays);
            if (water == Ship.None) continue;
            tries++;
            if (NearestFoe(shore, ship.Owner) is { } near) return new(shore, water, near.Index);
        }
        return null;
    }

    Building NearestFoe(uint shore, uint owner)
    {
        var steps = OnFoot(shore, owner, LandingMarch);
        return Buildings.Where(b => HostileHouse(b.Index, owner) != null && steps.ContainsKey(Map.MoveDownRight(b.Position)))
            .OrderBy(b => steps[Map.MoveDownRight(b.Position)]).ThenBy(b => b.Index).FirstOrDefault();
    }

    internal bool SailToLand(Ship ship, uint tap)
    {
        if (ship.Troops.Count + ship.Party.Count == 0 || ship.Supplying || tap >= Map.TileCount) return false;
        // From the same beach against another house: the men simply go there.
        uint house = Map.HasBuilding(tap) ? Map.GetObjectIndex(tap) : 0;
        if (ship.Beaching == 2 && HostileHouse(house, ship.Owner) is { } other &&
            OnFoot(ship.Shore, ship.Owner, LandingMarch).ContainsKey(Map.MoveDownRight(other.Position)))
        {
            Turn(other.Index);
            return true;
        }
        if (PlanLanding(ship, tap) is not { } plan) return false;
        if (ship.Beaching == 2 && ship.Shore == plan.Shore)
        {
            Turn(plan.Foe);
            return true;
        }
        if (ship.MenAshore) return ship.Postpone(13, tap, 0);
        bool there = ship.LiesAt(plan.Water) && ship.Phase == ShipPhase.Anchored;
        if (!there && !ship.Sail(plan.Water)) return false;
        ship.Shore = plan.Shore;
        ship.Foe = plan.Foe;
        ship.Auto = ship.Fresh = false;
        if (there) ship.BeginRunUp();
        return true;

        void Turn(uint foe)
        {
            ship.Foe = foe;
            ship.Recall = false;
            ship.Next = ship.NextValue = ship.NextExtra = 0;
            GetPlayer(GetBuilding(foe).Player).WarnOfAttack(GetBuilding(foe).Position, ship.Owner);
        }
    }

    // Knights inside a harbour come out one by one, the strongest first.
    internal Serf StoredDefender(Building house)
    {
        if (house is not { IsOpenHarbour: true, Inventory: { } store }) return null;
        Serf best = null;
        foreach (var k in knights[house.Player])
            if (k.SerfState == Serf.State.IdleInStock && k.IdleInStockInventoryIndex == store.Index && k.IsKnight && k.SiegeTask == null &&
                (best == null || k.SerfType > best.SerfType || k.SerfType == best.SerfType && k.Index < best.Index)) best = k;
        return best;
    }

    internal IEnumerable<Serf> StoredKnights(Building house) => house is { IsOpenHarbour: true, Inventory: { } store }
        ? UnassignedKnights(house.Player).Where(k => k.IdleInStockInventoryIndex == store.Index) : [];

    internal Serf CallStoredDefender(Building house)
    {
        var knight = StoredDefender(house);
        house.Inventory.CallInternal(knight);
        house.Inventory.OfferNextKnight(knight.SerfType);
        return knight;
    }

    // Nobody is left to defend the harbour. It changes hands with everything in it, even between posts of
    // the enemy, for its own ground always belongs to it. Ships cast off and keep what is aboard.
    internal bool TakeHarbour(Building harbour, uint by)
    {
        var lord = GetPlayer(by);
        uint old = harbour.Player, gate = harbour.Position;
        // A site without its store is worth nothing to others: it burns, and the coast is free again.
        if (SeaPlaceOf(harbour.Index) is not { } place || harbour.IsColonySite)
        {
            GetPlayer(old).AddNotification(Notification.Type.LoseFight, gate, by);
            lord.AddNotification(Notification.Type.WinFight, gate, old);
            DemolishBuilding(gate);
            return false;
        }
        foreach (var ship in Ships)
            if (ship.House == harbour.Index && !AreAllies(ship.Owner, by)) ship.LeaveHarbour();
        if (Ships.Find(s => s.Index == place.Ship) is not { } guest || !AreAllies(guest.Owner, by)) place.Ship = 0;
        Array.Clear(place.Wanted);
        Array.Clear(place.Garrison);
        place.Watch = null;
        Array.Clear(place.Freight);
        foreach (var serf in GetSerfsAtPosition(gate).Concat(GetSerfsAtPosition(Map.MoveDownRight(gate))).ToArray())
        {
            if (serf.Player != old || serf.SerfState == Serf.State.Aboard) continue;
            if (serf.SerfType == Serf.Type.TransporterInventory) serf.LoseGate(gate);
            else if (serf.Position == gate) serf.BuildingDeleted(gate, true);
        }
        harbour.Inventory.ChangeHands(by);
        OccupyEnemyBuilding(harbour, by);
        // A third realm holds the land around: then it has just burnt down.
        if (harbour.IsBurning) return false;
        lord.SpawnSerfGeneric().TakeGate(harbour);
        return true;
    }
}

internal partial class Inventory
{
    // Conquered: the goods stay, the people have fled.
    internal void ChangeHands(uint player)
    {
        for (int i = 0; i < 2; ++i)
        {
            var good = state.OutQueue[i].Type;
            if (good == Resource.Type.None) continue;
            Game.CancelTransportedResource(good, state.OutQueue[i].Destination);
            state.OutQueue[i].Type = Resource.Type.None;
            state.OutQueue[i].Destination = 0;
            PushResource(good);
        }
        state.QueueYielded = false;
        if (Game.RulesV74) { RestoreBlocked(0); RestoreShared(0); }
        for (var type = Serf.Type.Transporter; type < Serf.Type.Dead; ++type) state.Serfs[type] = 0;
        state.GenericCount = state.SerfsOut = 0;
        state.ExitState = (byte)ExitState.None;
        Player = player;
    }
}

internal partial class Serf
{
    // The ship whose landing party he belongs to. Castaway: it went down.
    internal const uint Castaway = uint.MaxValue;
    internal uint Boat;

    // Off the roads, one field after the other: drawn with the same smooth strides, whatever the errand.
    internal bool RoamsFree => SerfState is State.FreeWalking or State.StoneCutterFreeWalking or State.KnightFreeWalking or State.Ashore;
    // Where the plank ends he walks over the middle of the beach.
    internal bool AtPlank(uint tile) => PartyShip is { Beaching: 2 } ship && ship.Shore == tile;

    Ship PartyShip => Boat is 0 or Castaway ? null : Game.Ships.Find(s => s.Index == Boat);

    // The house he marches on. A conquered post takes in as many as it holds.
    Building PartyGoal
    {
        get
        {
            if (Boat == Castaway) return GetAssaultTarget();
            if (PartyShip is not { Recall: false, Foe: not 0 } ship) return null;
            return Game.HostileHouse(ship.Foe, Player) ?? (Game.GetBuilding(ship.Foe) is { IsDone: true, IsBurning: false } own &&
                own.Player == Player && own.IsMilitary(false) && own.IsEnoughPlaceForKnight ? own : null);
        }
    }

    // From the ship into the surf, and with the first step onto the beach.
    internal bool WadeAshore(Ship ship)
    {
        var map = Game.Map;
        if (map.HasSerf(ship.Shore)) return false;
        var step = SurfStep(map, ship);
        Position = map.Move(ship.Shore, step);
        Boat = ship.Index;
        JoinParty();
        state.Tick = Game.Tick;
        Counter = 0;
        StartWalking(step.Reverse(), 32, false);
        map.SetSerfIndex(Position, (int)Index);
        Game.AddSerfForDrawing(this, Position);
        return true;
    }

    void JoinParty()
    {
        state.ReturningPatrol = false;
        state.AssaultTarget = 0;
        AssaultOrder = 0;
        SetState(State.Ashore);
        stateData.Walking.Resource = Resource.Type.None;
        stateData.Walking.Destination = 0;
        stateData.Walking.WaitCounter = 0;
    }

    // Between ship and beach he walks over the plank. feet: from his field to his feet; they are moved there.
    internal bool OnPlank(ref System.Numerics.Vector2 feet, out float lift, out System.Numerics.Vector2 facing)
    {
        (lift, facing) = (0, default);
        if (PartyShip is not { Shore: not Ship.None, Beaching: 2 } ship) return false;
        var map = Game.Map;
        bool wet = map.IsInWater(Position);
        if (!wet && Position != ship.Shore) return false;
        var (ax, ay) = Ship.PlaceOf(map, Position);
        var (bx, by) = Ship.PlaceOf(map, wet ? ship.Shore : map.Move(ship.Shore, SurfStep(map, ship)));
        var way = new System.Numerics.Vector2(bx - ax, (by - ay) * .625f) / Ship.Unit;
        float far = way.LengthSquared(), t = System.Numerics.Vector2.Dot(feet, way) / far;
        if (Math.Abs(feet.X * way.Y - feet.Y * way.X) / far > .4f) return false;
        float back = wet ? 1 - t : t;
        if (back <= 0) return false;
        feet = ship.PlankFeet(Position, back, out lift, out facing);
        if (!wet) facing = -facing;
        return true;
    }

    // From the beach into the water on the side of the ship.
    static Direction SurfStep(Map map, Ship ship)
    {
        var best = Direction.Right;
        int least = int.MaxValue;
        for (int d = 0; d < 6; d++)
        {
            uint at = map.Move(ship.Shore, (Direction)d);
            if (!map.IsInWater(at)) continue;
            var (x, y) = Ship.PlaceOf(map, at);
            int far = Math.Abs(ship.X - x) / Ship.Unit + Math.Abs(ship.Y - y) / Ship.Unit;
            if (far < least) { least = far; best = (Direction)d; }
        }
        return best;
    }

    // Called before everything else. Whoever lost his way or his goal goes back to the boat.
    void KeepToParty()
    {
        switch (SerfState)
        {
            case State.EnteringBuilding or State.DefendingHut or State.DefendingTower or State.DefendingFortress or State.DefendingCastle or State.IdleInStock:
                Boat = 0;
                return;
            case State.Lost or State.FreeWalking:
            case State.Walking when Deck == null:
            case State.KnightFreeWalking when state.ReturningPatrol || stateData.FreeWalking.NegDistance1 == -128 || PartyGoal == null:
                if (!IsKnight) { Boat = 0; return; }
                JoinParty();
                if (Counter < 0) Counter = 0;
                return;
            default:
                if (!IsKnight) Boat = 0;
                return;
        }
    }

    // Around woods and bays to the gate. True: he has made his step or waits for one.
    bool MarchFromBoat()
    {
        if (PartyGoal is not { } goal) return false;
        uint door = Game.Map.MoveDownRight(goal.Position);
        if (Position == door)
        {
            stateData.FreeWalking.DistanceX = stateData.FreeWalking.DistanceY = 0;
            stateData.FreeWalking.Flags = 8;
            return false;
        }
        if (PartyStep(door, out bool blocked) || blocked) return true;
        JoinParty();
        Counter = 0;
        return true;
    }

    // One step on the shortest way. False: he waits, or blocked is false and there is no way at all.
    bool PartyStep(uint goal, out bool blocked)
    {
        var map = Game.Map;
        var route = SiegeOrder.Route(map, Player, Position, goal);
        blocked = route is { Count: > 0 };
        if (!blocked) return false;
        // Round somebody who stands in the way, unless that takes longer than waiting.
        if (map.HasSerf(map.Move(Position, route.Peek())) && SiegeOrder.Route(map, Player, Position, goal, avoidFirst: true) is { Count: > 0 } other &&
            other.Count <= route.Count + 2) route = other;
        var step = route.Peek();
        if (map.BridgeEdges.ContainsKey((Position, step))) { blocked = false; return false; }
        if (map.HasSerf(map.Move(Position, step)))
        {
            Animation = 82;
            Counter = 24;
            return false;
        }
        StartWalking(step, 32, true);
        return true;
    }

    void HandlePartyAshore()
    {
        Counter -= ElapsedWalkingTicks();
        if (Counter >= 0) return;
        var map = Game.Map;
        var ship = PartyShip;
        if (map.IsInWater(Position))
        {
            // Through the surf and over the plank.
            if (ship is not { Beaching: 2 }) { PickUp(); return; }
            Counter = 0;
            Game.RemoveSerfFromDrawing(this);
            Boat = 0;
            Board();
            ship.TakeAboard(this);
            return;
        }
        if (ship == null) Boat = Castaway;
        if (PartyGoal is { } goal && map.MoveDownRight(goal.Position) is var door &&
            (Position == door || SiegeOrder.Route(map, Player, Position, door) != null))
        {
            state.AssaultTarget = goal.Index;
            // One attack: archers and successors know the men of one ship by it.
            AssaultOrder = ship == null ? 0 : (long)ship.Index << 32 | int.MaxValue;
            SetState(State.KnightFreeWalking);
            stateData.FreeWalking.DistanceX = map.DistanceX(Position, door);
            stateData.FreeWalking.DistanceY = map.DistanceY(Position, door);
            stateData.FreeWalking.NegDistance1 = stateData.FreeWalking.NegDistance2 = 0;
            stateData.FreeWalking.Flags = 0;
            Counter = 0;
            return;
        }
        if (ship == null && Game.Ships.Find(s => s.Owner == Player && s.Beaching == 2 && !s.Recall && s.Free > 0 &&
            map.IsleAt(s.Shore) == map.IsleAt(Position)) is { } other)
        {
            // Another ship of his lord lies at this coast.
            ship = other;
            Boat = other.Index;
            other.Party.Add(Index);
        }
        if (ship is { Beaching: 2 })
        {
            if (Position == ship.Shore)
            {
                map.SetSerfIndex(Position, 0);
                StartWalking(SurfStep(map, ship), 32, false);
                return;
            }
            if (PartyStep(ship.Shore, out bool blocked)) { stateData.Walking.WaitCounter = 0; return; }
            if (blocked && ++stateData.Walking.WaitCounter < 120) return;
        }
        PickUp();
    }

    // Rule 75: who was called back before the duel began turns round at the gate.
    bool CalledBack(Building goal)
    {
        if (!Game.RulesV75 || goal.Player == Player || PartyShip is not { Recall: true }) return false;
        Counter = 0;
        SetLostState();
        return true;
    }

    // At the gate of a harbour, which is taken like a post.
    bool EnterHarbour(Building harbour)
    {
        if (CalledBack(harbour)) return true;
        if (harbour.IsColonySite)
        {
            if (Game.AreAllies(harbour.Player, Player)) return false;
            if (harbour.SiteGuards > 0) { Counter = 32; return true; }
            Game.TakeHarbour(harbour, Player);
            Counter = 0;
            SetLostState();
            return true;
        }
        if (harbour is not { BuildingType: Building.Type.Harbour, IsDone: true, IsBurning: false } || !harbour.HasInventory()) return false;
        if (harbour.Player != Player)
        {
            if (Game.AreAllies(harbour.Player, Player)) return false;
            // Rule 75: on the day it opens its guards may still be on their way inside.
            if (Game.RulesV75 && harbour.SiteGuards > 0) { Counter = 32; return true; }
            if (Game.StoredDefender(harbour) != null)
            {
                SetState(State.KnightEngagingBuilding);
                Animation = 167;
                Counter = 191;
                return true;
            }
            if (!Game.TakeHarbour(harbour, Player))
            {
                Counter = 0;
                SetLostState();
                return true;
            }
        }
        EnterBuilding(-2, false);
        return true;
    }

    // Without a ship of his own a fishing boat brings him to the nearest store, as the crew of a wreck.
    void PickUp()
    {
        PartyShip?.Party.Remove(Index);
        Boat = 0;
        Counter = 0;
        LeaveSite(Position);
    }

    // The porter of a conquered harbour flees, wherever he is between the gate and the flag.
    internal void LoseGate(uint gate)
    {
        if (Position == gate) { CastleDeleted(gate, true); return; }
        SerfType = Type.Transporter;
        SetState(State.Lost);
        stateData.Lost.FieldB = 0;
        Counter = 0;
    }

    internal void TakeGate(Building house)
    {
        SerfType = Type.TransporterInventory;
        Position = house.Position;
        SetState(State.WaitForResourceOut);
        state.Tick = Game.Tick;
        Counter = 63;
        house.RequestedSerfReached(this);
    }
}
