using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// A new harbour on a free coast. The ship brings boards, stones and at least one knight.
// He takes the land, then one of the crew digs, builds and stays as the harbour master.
internal sealed partial class Ship
{
    // The place where the next harbour shall stand.
    internal uint Landfall = None;
    internal int KnightsWanted;

    // Aboard with everything that a harbour takes.
    internal bool CanFound => Built && Phase != ShipPhase.Sinking && Troops.Count > 0 && !Landing &&
        Cargo[(int)Good.Plank] >= Game.FoundingPlanks && Cargo[(int)Good.Stone] >= Game.FoundingStones;

    // Lies at the site of its own new harbour.
    internal bool Landing => Phase == ShipPhase.Docked && game.SeaPlaceOf(House) is { Founded: true };
    // The goods are still being set ashore. Until then the ship stays.
    internal bool Supplying => Landing && Needed(game.GetBuilding(House)) >= 0;

    static int Needed(Building site) => site.Outstanding(0) > 0 ? (int)Good.Plank : site.Outstanding(1) > 0 ? (int)Good.Stone : -1;

    void Supply(int ticks)
    {
        var place = game.SeaPlaceOf(House);
        var site = game.GetBuilding(House);
        // The knight first, then the builder, and meanwhile the goods.
        if (place.Guard == 0)
        {
            if (Troops.Count != 0 && game.GetSerf(Troops[0]) is { } guard && guard.GoAshore(site))
            {
                place.Guard = guard.Index;
                Troops.RemoveAt(0);
                KnightsWanted = Math.Min(KnightsWanted, Troops.Count);
            }
        }
        else if (!place.Manned && game.GetSerf(place.Guard)?.SerfState == Serf.State.Aboard)
            place.Manned = game.LandBuilder(site);
        Lift = Needed(site);
        LiftAboard = false;
        if (Lift < 0) return;
        LiftTicks += ticks;
        if (LiftTicks < CraneTicks) return;
        LiftTicks = 0;
        --Cargo[Lift];
        --Plan[Lift];
        site.LandMaterial(Lift == (int)Good.Plank ? 0 : 1);
        Lift = Needed(site);
    }

    // Boards, stones and knights for a new coast, and some boards for the first house there.
    internal const int FirstBoards = 2, Founders = 2;

    internal bool Equip()
    {
        if (Phase != ShipPhase.Docked || game.GetBuilding(House).Player != Owner || !game.OpenHarbour(House, Owner) || game.IsOutpost(House)) return false;
        Array.Clear(Plan);
        Plan[(int)Good.Plank] = Game.FoundingPlanks + FirstBoards;
        Plan[(int)Good.Stone] = Game.FoundingStones;
        KnightsWanted = Founders;
        ArchersWanted = 0;
        SettlersWanted = 3;
        return true;
    }

    // Equipped or on the way to it.
    internal bool Equipping => KnightsWanted > 0 && Plan[(int)Good.Plank] >= Game.FoundingPlanks && Plan[(int)Good.Stone] >= Game.FoundingStones;

    // Knights that could still come aboard here.
    internal int KnightsAshore(Inventory store) => Math.Max(game.UnassignedKnights(Owner).Count(k => k.IdleInStockInventoryIndex == store.Index),
        game.GetFreeKnightCount(game.GetPlayer(Owner)));

    // Once in two seconds one knight over the plank, either way.
    void MoveKnights(Inventory store)
    {
        if (Troops.Count > KnightsWanted)
        {
            var knight = game.GetSerf(Troops[^1]);
            Troops.RemoveAt(Troops.Count - 1);
            knight?.Muster(store, game.GetBuilding(House).Position);
            return;
        }
        int missing = KnightsWanted - Troops.Count;
        if (missing <= 0 || Free <= 0) return;
        var lord = game.GetPlayer(Owner);
        var ready = game.UnassignedKnights(Owner).OrderBy(k => lord.AttackPreference(k.SerfType)).ThenBy(k => k.Index).ToList();
        foreach (var knight in ready)
            if (knight.IdleInStockInventoryIndex == store.Index)
            {
                store.CallInternal(knight);
                knight.Board();
                Troops.Add(knight.Index);
                store.OfferNextKnight(knight.SerfType);
                return;
            }
        // None at the harbour: the other stores send those they can spare.
        if (game.GetFlag(store.Flag) is not { } bank || game.GetFreeKnightCount(lord) <= 0) return;
        foreach (var serf in game.Serfs) if (serf.Player == Owner && serf.Joins(bank.Index)) --missing;
        if (missing <= 0) return;
        foreach (var other in game.SupplyStores(bank, out _, out _, staffedOnly: true))
            if (other != store && ready.Find(k => k.IdleInStockInventoryIndex == other.Index) is { } knight && other.CallOutSerf(knight))
            {
                knight.GoOutFromInventory(other.Index, bank.Index, -2);
                other.OfferNextKnight(knight.SerfType);
                return;
            }
    }
}

public partial class Game
{
    internal static int FoundingPlanks => (int)Building.RecipeFor(null, Building.Type.Harbour).Planks;
    internal static int FoundingStones => (int)Building.RecipeFor(null, Building.Type.Harbour).Stones;

    // Free coast that nobody owns, with room for the house, its flag and the jetty.
    internal SeaSite PlanFounding(uint position, Player player)
    {
        if (!SeafaringUnlocked || position >= Map.TileCount || Map.IsInWater(position) || Map.IsReef(position)) return null;
        uint door = Map.MoveDownRight(position);
        for (uint i = 0; i < 7; i++)
            if (Map.HasOwner(Map.PositionAddSpirally(position, i))) return null;
        if (Map.Paths(position) != 0 || Map.Paths(door) != 0 || Map.IsInWater(door) || Map.IsQuay(position) || Map.IsQuay(door) ||
            OccupiedByTribock(position) || OccupiedByTribock(door) || Map.MapSpaceFromObject[(int)Map.GetObject(position)] != Map.Space.Open ||
            Map.MapSpaceFromObject[(int)Map.GetObject(door)] != Map.Space.Open || !CanBuildLarge(position)) return null;
        return PlanSeaHouse(position, Building.Type.Harbour, player);
    }

    // Free places for a new harbour, the nearest to the ship first and well apart.
    internal List<uint> FoundingSites(Ship ship, int most = 40, int apart = 5)
    {
        var sites = new List<uint>();
        var player = GetPlayer(ship.Owner);
        int waters = Map.WatersAt(ship.Position);
        foreach (var place in SeaPlaces)
            if (GetBuilding(place.House) is { } begun && Stranded(begun.Position, ship.Owner) != null && Map.WatersAt(place.Water) == waters) sites.Add(begun.Position);
        foreach (uint at in Map.Geometry.Where(p => !Map.IsInWater(p) && !Map.HasOwner(p) && NearSea(p))
            .OrderBy(p => Map.Distance(p, ship.Position)).ThenBy(p => p))
        {
            if (sites.Exists(s => Map.Distance(s, at) < apart)) continue;
            if (PlanFounding(at, player) is not { } site || Map.WatersAt(site.Water) != waters) continue;
            sites.Add(at);
            if (sites.Count == most) break;
        }
        return sites;
    }

    bool NearSea(uint position)
    {
        for (uint i = 19; i < 91; i++)
            if (Map.IsDeep(Map.PositionAddSpirally(position, i))) return true;
        return false;
    }

    // A new harbour whose ship went down. Another one may bring what is missing.
    internal SeaPlace Stranded(uint position, uint owner) => position < Map.TileCount && GetBuildingAtPosition(position) is { Founded: true, IsBurning: false } site &&
        site.Player == owner && SeaPlaceOf(site.Index) is { Ship: 0 } place ? place : null;

    // Where a ship lies to found or to finish a harbour here.
    internal uint FoundingWater(uint position, Player player) =>
        Stranded(position, player.Index)?.Water ?? PlanFounding(position, player)?.Water ?? Ship.None;

    internal bool SailToFound(Ship ship, uint position)
    {
        if (!ship.CanFound) return false;
        uint water = FoundingWater(position, GetPlayer(ship.Owner));
        if (water == Ship.None || Map.WatersAt(water) != Map.WatersAt(ship.Position) ||
            Ships.Exists(s => s != ship && s.Landfall != Ship.None && Map.Distance(s.Landfall, position) < 5)) return false;
        int course = Stranded(position, ship.Owner)?.Course ?? PlanFounding(position, GetPlayer(ship.Owner)).Course;
        bool there = ship.LiesAt(water) && ship.Phase != ShipPhase.Sailing && ship.Heading == Ship.AngleOfCourse(Ship.Nearer(course, ship.Heading));
        if (!there && !ship.Sail(water, 0, course, LaneOf(position, water, course))) return false;
        ship.Landfall = position;
        ship.Auto = ship.Fresh = false;
        if (there) Found(ship);
        return true;
    }

    // The ship has arrived. Somebody may have been faster: then everything stays aboard.
    internal void Found(Ship ship)
    {
        uint position = ship.Landfall;
        ship.Landfall = Ship.None;
        var player = GetPlayer(ship.Owner);
        if (ship.CanFound && Stranded(position, ship.Owner) is { } left && ship.LiesAt(left.Water))
        {
            left.Ship = ship.Index;
            ship.Dock(left.House);
            return;
        }
        if (!ship.CanFound || PlanFounding(position, player) is not { } site || !ship.LiesAt(site.Water)) return;
        uint door = Map.MoveDownRight(position);
        foreach (uint at in new[] { position, door })
            if (Map.GetObject(at) != Map.Object.None) Map.SetObject(at, Map.Object.None, -1);
        if (PlaceBuilding(position, Building.Type.Harbour, player) is not { } harbour) return;
        if (SeaPlaceOf(harbour.Index) is not { } place) { DemolishBuilding(position, player); return; }
        place.Founded = true;
        place.Ship = ship.Index;
        ship.Dock(harbour.Index);
        UpdateLandOwnership(position);
    }

    // The ground next to the water on which people from the ship set foot.
    internal uint ShoreOf(Building site)
    {
        uint best = Map.MoveDownRight(site.Position);
        if (SeaPlaceOf(site.Index) is not { } place) return best;
        foreach (var (at, house) in Map.Quays)
            if (house == site.Index && !Map.IsInWater(at) &&
                (Map.Distance(at, place.Water), at).CompareTo((Map.Distance(best, place.Water), best)) < 0) best = at;
        return best;
    }

    internal bool LandBuilder(Building site)
    {
        if (Map.HasSerf(ShoreOf(site)) || GetPlayer(site.Player).SpawnSerfGeneric() is not { } settler) return false;
        settler.SerfType = Serf.Type.Digger;
        // One of those aboard, or else a man of the crew.
        if (Ships.Find(s => s.House == site.Index && s.Phase == ShipPhase.Docked) is { Settlers: > 0 } ship)
        {
            --ship.Settlers;
            ship.SettlersWanted = Math.Min(ship.SettlersWanted, ship.Settlers);
        }
        return settler.GoAshore(site);
    }

    // The store stands: the builder runs it from now on, and his knight guards it.
    internal void FinishFounding(SeaPlace place, Inventory store)
    {
        place.Founded = false;
        if (GetSerf(place.Guard) is { SerfState: Serf.State.Aboard } guard) guard.Muster(store, GetBuilding(place.House).Position);
        place.Guard = 0;
        if (Ships.Find(s => s.House == place.House && s.Phase == ShipPhase.Docked) is not { } ship) return;
        // Everything aboard was meant for this coast. Afterwards the ship supplies it.
        Array.Clear(ship.Plan);
        ship.SettlersWanted = ship.KnightsWanted = 0;
        ship.Lift = -1;
        ship.Home = ship.Partner = 0;
        ship.Auto = ship.Fresh = true;
    }
}

internal partial class Building
{
    // What the site still has to get. Everything comes from the ship, nothing is ordered by road.
    internal int Outstanding(int stock) => IsDone ? 0 : state.Stock[stock].Maximum - state.Stock[stock].Available;
    internal void LandMaterial(int stock) => ++state.Stock[stock].Available;

    internal bool Founded => BuildingType == Type.Harbour && Game.SeaPlaces.Count != 0 && Game.SeaPlaceOf(Index)?.Founded == true;
}

internal partial class Serf
{
    // At a new harbour over the sea the crew lends a hand: half as much work again.
    // Counted by crossed boundaries, so that the length of a step does not matter.
    int CrewHelp(uint site, ushort elapsed, ushort? from = null) => elapsed == 0 || Game.Ships.Count == 0 || Game.GetBuilding(site)?.Founded != true ? 0 :
        (((from ?? (ushort)(Game.Tick - elapsed)) & 1) + elapsed) / 2;

    // On a ship or on guard inside a site: no place on the map, no work, not drawn.
    internal void Board() => SetState(State.Aboard);

    internal bool Joins(uint flag) => IsKnight && (
        SerfState == State.Walking && stateData.Walking.Direction1 == -2 && stateData.Walking.Destination == flag ||
        SerfState == State.ReadyToLeaveInventory && stateData.ReadyToLeaveInventory.Mode == -2 && stateData.ReadyToLeaveInventory.Destination == flag ||
        SerfState == State.LeavingBuilding && stateData.LeavingBuilding.FieldB == -2 && stateData.LeavingBuilding.Destination == flag ||
        SerfState == State.ReadyToEnter && Game.GetFlag(flag)?.Position == Position ||
        SerfState == State.EnteringBuilding && Game.GetBuildingAtPosition(Position)?.FlagIndex == flag);

    internal void Muster(Inventory store, uint position)
    {
        Position = position;
        StayIdleInStock(store.Index);
        store.SerfIdleInStock(this);
    }

    // Over the plank and on foot to the site.
    internal bool GoAshore(Building site)
    {
        if (!StepOut(Game.ShoreOf(site))) return false;
        SetState(State.Ashore);
        stateData.Walking.Resource = Resource.Type.None;
        stateData.Walking.Destination = site.Index;
        Game.AddSerfForDrawing(this, Position);
        return true;
    }

    // The site he guarded is gone. Back aboard if a ship of his own lies there,
    // otherwise the next boat takes him home. Without any store he stays ashore.
    internal void LeaveSite(uint door)
    {
        if (Game.Map.GetSerfIndex(Position) == Index) Game.Map.SetSerfIndex(Position, 0);
        if (Game.Ships.Find(s => s.Owner == Player && s.Built && s.Phase != ShipPhase.Sinking && s.Free > 0 &&
            Game.Map.Distance(s.Position, door) <= 8) is { } ship)
        {
            Game.RemoveSerfFromDrawing(this);
            Board();
            ship.Troops.Add(Index);
            ship.KnightsWanted = Math.Max(ship.KnightsWanted, ship.Troops.Count);
            return;
        }
        if (Game.NearestStore(Player, door) is { } store)
        {
            Game.RemoveSerfFromDrawing(this);
            Muster(store, Game.GetBuilding(store.Building).Position);
            return;
        }
        for (uint i = 0; i < 61; i++)
        {
            uint at = Game.Map.PositionAddSpirally(door, i);
            if (Game.Map.IsInWater(at) || Map.MapSpaceFromObject[(int)Game.Map.GetObject(at)] >= Map.Space.Semipassable || !StepOut(at)) continue;
            SetState(State.Lost);
            stateData.Lost.FieldB = 0;
            Game.AddSerfForDrawing(this, Position);
            return;
        }
        Vanish();
    }

    // Nobody is left who could take him in, or a settler becomes one of a number aboard.
    internal void Vanish()
    {
        SerfType = Type.Dead;
        Game.DeleteSerf(this);
    }

    bool StepOut(uint at)
    {
        if (Game.Map.HasSerf(at)) return false;
        Position = at;
        Game.Map.SetSerfIndex(at, (int)Index);
        state.Tick = Game.Tick;
        Animation = 82;
        Counter = 0;
        return true;
    }

    void HandleSerfAshoreState()
    {
        if (stateData.Walking.Destination == 0) { HandlePartyAshore(); return; }
        Counter -= ElapsedWalkingTicks();
        var map = Game.Map;
        while (Counter < 0)
        {
            if (Game.GetBuilding(stateData.Walking.Destination) is not { IsBurning: false } site || site.Player != Player || !site.Founded)
            {
                Counter = 0;
                if (IsKnight) { LeaveSite(Position); return; }
                SetState(State.Lost);
                stateData.Lost.FieldB = 0;
                return;
            }
            uint door = map.MoveDownRight(site.Position);
            if (Position == site.Position)
            {
                // Only the knight comes here: he keeps watch inside the site.
                map.SetSerfIndex(Position, 0);
                Counter = 0;
                Board();
                return;
            }
            var step = Position != door ? StepAshore(door, site.Position) : map.HasSerf(site.Position) ? Direction.None : Direction.UpLeft;
            if (step == Direction.None)
            {
                Animation = 82;
                Counter = 63;
                return;
            }
            if (Position == door && !IsKnight)
            {
                site.RequestedSerfReached(this);
                EnterBuilding(-1, false);
                return;
            }
            StartWalking(step, 32, true);
        }
    }

    // The first step of the shortest way over free ground near the site.
    Direction StepAshore(uint door, uint house)
    {
        var map = Game.Map;
        var seen = new HashSet<uint> { door };
        var open = new Queue<uint>();
        open.Enqueue(door);
        while (open.Count != 0 && seen.Count < 300)
        {
            uint at = open.Dequeue();
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(at, (Direction)d);
                if (next == Position) return map.HasSerf(at) ? Direction.None : ((Direction)d).Reverse();
                if (next == house || map.IsInWater(next) ||
                    Map.MapSpaceFromObject[(int)map.GetObject(next)] >= Map.Space.Semipassable || !seen.Add(next)) continue;
                open.Enqueue(next);
            }
        }
        return Direction.None;
    }

    // True while the founder has still something to do here.
    bool StayAtFounding()
    {
        if (Game.SeaPlaces.Count == 0 || GetBuildingAtPosition() is not { Founded: true, IsBurning: false } site) return false;
        if (!site.IsDone)
        {
            SerfType = Type.Builder;
            site.RequestedSerfReached(this);
            StartConstruction();
        }
        else if (SerfType == Type.Builder && site.HasInventory() && site.Inventory is { } store)
        {
            SerfType = Type.Transporter;
            site.RequestedSerfReached(this);
            SetState(State.EnteringBuilding);
            stateData.EnteringBuilding.FieldB = -1;
            stateData.EnteringBuilding.SlopeLength = 0;
            state.Tick = Game.Tick;
            Counter = 0;
            Game.FinishFounding(Game.SeaPlaceOf(site.Index), store);
        }
        return true;
    }
}
