using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// Order as in ship-ui.js.
internal enum ShipPhase : byte { Building, Launching, Anchored, Sailing, Docked, Sinking }

// A yard or a harbour: the house, the water in front of it and, for a harbour,
// what its owner wants to have there.
internal sealed partial class SeaPlace
{
    public uint House, Water, Ship;
    public Building.Type Kind;
    // Course of a ship at the jetty, or the one a new ship slides in.
    public int Course;
    // See SeaSite.
    public int Side;
    // A new harbour on a free coast, until its store opens: the knight on guard, and
    // whether the builder has gone ashore.
    internal bool Founded, Manned;
    internal uint Guard;
    // Since rule 74 the guards walk round the site and are known by their PatrolHome.
    internal const uint Posted = uint.MaxValue;
    // The fields under the jetty or beside the slip. Levelling changes the heights, so they are never worked out again.
    internal List<uint> Ground = [];
    // Stock that ships shall bring here, by good. The needs of building sites come on top.
    internal readonly int[] Wanted = new int[Wimpeltal.Ship.Goods];
    // Goods set aside for the partner across the water. Counted anew, never saved.
    internal readonly int[] Freight = new int[Wimpeltal.Ship.Goods];
}

// A ship on the slip. Every board and every bar that arrives is built in.
internal sealed class ShipWork
{
    internal int Boards = Ship.Boards, Steel = Ship.Steel, Work;
    internal const int Total = Ship.Boards + Ship.Steel;
    internal int Missing => Boards + Steel;
    internal int Limit => 100 * (Total - Missing) / Total;
    // The last piece has come and is being built in: a few seconds are left until the launch.
    internal const int LastPiece = 100 * (Total - 1) / Total + 1;
    internal bool Priority;

    internal bool Receive(Good good)
    {
        if (good == Good.Plank && Boards > 0) --Boards;
        else if (good == Good.Steel && Steel > 0) --Steel;
        else return false;
        return true;
    }

    internal void Request(Game game, Flag bank)
    {
        if (Boards > 0 && game.SendSiegeGood(bank, Good.Plank, Boards, first: Priority)) Receive(Good.Plank);
        if (Steel > 0 && game.SendSiegeGood(bank, Good.Steel, Steel, first: Priority)) Receive(Good.Steel);
    }

    // Delivered and not built in yet.
    internal (int Boards, int Steel) Stock()
    {
        int used = (Work * Total + 99) / 100, boards = Ship.Boards - Boards, steel = Ship.Steel - Steel;
        int fromBoards = Math.Min(used, boards);
        return (boards - fromBoards, Math.Max(0, steel - used + fromBoards));
    }
}

internal sealed partial class Ship
{
    readonly Game game;
    internal const uint None = Global.INVALID_MAPPOS;
    public const int Hold = 12, Goods = 32, Knights = 33;
    internal const int Boards = 12, Steel = 3, MaxSettlers = 8;

    public uint Index, Owner, Destination = None;
    public ShipPhase Phase;
    // The yard while it is being built, afterwards the harbour it lies at or makes for.
    public uint House;
    internal ShipWork Works;
    internal int Elapsed, Waiting, Stay;
    // Corners of the way ahead, the next one first.
    internal List<uint> Route = new();

    // What is aboard, and what the crew wants to have aboard when it leaves the jetty.
    internal readonly int[] Cargo = new int[Goods], Plan = new int[Goods];
    internal int Settlers, SettlersWanted;
    // The good at the crane. Until it is set down it belongs to where it came from.
    internal int Lift = -1, LiftTicks;
    internal bool LiftAboard;

    // Autopilot between two harbours. Fresh: nobody has given an order yet.
    internal bool Auto = true, Fresh = true;
    // Nothing to sail between yet: the ship waits at the quay and obeys every order.
    internal bool Unrouted => Home == 0 || Partner == 0;
    internal uint Home, Partner;
    // The men aboard by their number.
    internal readonly List<uint> Troops = new();

    internal int Loaded => Cargo.Sum() + Troops.Count + Archers;
    internal int Free => Hold - Loaded - Party.Count;
    internal bool Built => Phase > ShipPhase.Launching;

    internal const int LaunchTicks = 1400, CraneTicks = 300;
    // A damaged quay works at half the speed, a badly damaged one not at all.
    internal int CraneTime => CraneTicks * (1 + Math.Min(1, game.GetBuilding(House)?.SiegeDamage ?? 0));

    public Ship(Game game, uint index, uint owner)
    {
        this.game = game;
        Index = index;
        Owner = owner;
    }

    // The berth belongs to the ship from the moment it makes for it.
    SeaPlace Berth => House != 0 && game.SeaPlaceOf(House) is { } place && place.Ship == Index ? place : null;

    // Two ships in a narrow passage: the one that lies idle, otherwise the younger
    // one, sails a few fields aside and then goes on to where it wanted to go.
    void MakeWay(Ship other)
    {
        if (Phase is not (ShipPhase.Anchored or ShipPhase.Sailing) || Helm || Speed > 0 || Beaching != 0) return;
        var map = game.Map;
        var lane = new HashSet<uint>();
        foreach (var (x, y, _) in other.WayAhead(12 * 32 * Unit))
            for (uint i = 0, at = TileAt(x, y); i < 7; i++) lane.Add(map.PositionAddSpirally(at, i));
        uint spot = None;
        for (uint i = 7; i < 295 && spot == None; i++)
        {
            uint at = map.PositionAddSpirally(Position, i);
            if (map.IsDeep(at) && !lane.Contains(at) && map.WatersAt(at) == map.WatersAt(Position) &&
                !game.Ships.Exists(s => s != this && s.Built && map.Distance(s.Position, at) < 3) &&
                FindWay(at, true) is { } way)
            {
                spot = at;
                Route = way;
            }
            // Searching the whole sea again and again would take too long.
            if (i > 90) break;
        }
        if (spot == None) return;
        if (Phase == ShipPhase.Anchored)
        {
            Phase = ShipPhase.Sailing;
            Destination = spot;
        }
        Waiting = 0;
    }

    // The corners of the way to a place, straight across open water. course: the one to arrive on, or -1.
    internal List<uint> FindWay(uint end, bool aroundShips = false, int course = -1) => FindWay(end, aroundShips, course, out _);

    // course: of the quay beside which it ends, arrival: the one of its two directions that suits better.
    internal List<uint> FindWay(uint end, bool aroundShips, int course, out int arrival)
    {
        arrival = course < 0 ? -1 : Nearer(course, Heading);
        if (!Afloat || end >= game.Map.TileCount) return null;
        var map = game.Map;
        // From a quay the voyage begins in the lane beside it.
        uint from = WayOut is var lane && lane != None ? lane : Position;
        // After a landing or a bump the ship may lie in shallow water.
        for (uint i = 0; i < 61 && !map.IsDeep(from); i++) from = map.PositionAddSpirally(Position, i);
        // Under way it cannot turn at once: the curve begins some way ahead.
        bool ahead = false;
        if (Speed > 500)
        {
            uint there = TileAt(X + Share(Speed * 30, Cos(Heading)), Y + Share(Speed * 30, Sin(Heading)));
            if (there != from && there != end && map.WatersAt(there) == map.WatersAt(from) && Fairway.Clear(map, from, there, null)) { from = there; ahead = true; }
        }
        var held = game.QuayWater();
        held.Remove(end);
        held.Remove(from);
        if (aroundShips)
        {
            foreach (var other in game.Ships)
                if (other != this && other.Afloat && Math.Abs(other.X - X) + Math.Abs(other.Y - Y) < 700 * Unit)
                    for (int i = -Girth; i <= Girth; i += Girth)
                        for (uint k = 0, at = TileAt(other.X + Share(i, Cos(other.Heading)), other.Y + Share(i, Sin(other.Heading))); k < 7; k++)
                            if (map.PositionAddSpirally(at, k) is var near && near != end && near != from) held.Add(near);
        }
        Func<uint, bool> avoid = held.Count == 0 ? null : held.Contains;
        if (from == end) return [end];
        var narrow = game.QuayWater(60);
        var danger = SeaStrategy.WaterUnderFire(game, Owner);
        var way = (narrow.Count == 0 ? null : Fairway.Find(map, from, Course, end, avoid, course, narrow, danger)) ??
            Fairway.Find(map, from, Course, end, avoid, course, null, danger) ?? (course < 0 ? null : Fairway.Find(map, from, Course, end, avoid, -1, null, danger));
        if (way == null && !aroundShips && avoid != null) way = Fairway.Find(map, from, Course, end, avoid = null, course, null, danger);
        if (way == null) return null;
        if (course >= 0 && Fairway.CourseTo(map, way.Count > 1 ? way[^2] : from, end) is var last && last >= 0) arrival = Nearer(course, Angles[last]);
        // No corner is cut through water that the way goes round.
        var clear = avoid;
        way = Fairway.Straighten(map, from, way, danger == null ? avoid : at => danger.Contains(at) || clear != null && clear(at), course);
        if (ahead) way.Insert(0, from);
        return way;
    }

    // A new destination also counts under way: the ship turns to it in a curve.
    // quay and lane: of the berth at `end`, for a coast where nothing stands yet.
    internal bool Sail(uint end, uint house = 0, int quay = -1, uint lane = None)
    {
        if (!Afloat || Supplying || end >= game.Map.TileCount) return false;
        if (house != 0 && game.SeaPlaceOf(house) is { } place && place.Water == end) (quay, lane) = (place.Course, game.LaneOf(place));
        uint goal = quay >= 0 && lane != None ? lane : end;
        if (FindWay(goal, false, quay, out int arrival) is not { } way) return false;
        // Off the old quay first. It stays taken until the ship is clear of it.
        if (WayOut is var off && off != None) { if (SlideTo != off) Haul(off); }
        else { SlideTo = None; game.FreeBerths(this, end); }
        (Quay, Lane, QuayCourse) = quay >= 0 ? (end, goal, arrival) : (None, None, -1);
        if (Phase != ShipPhase.Sailing)
        {
            // What hangs at the crane was never handed over.
            Lift = -1;
            LiftTicks = 0;
        }
        Route = way;
        Landfall = None;
        ForgetBeach();
        Waiting = Stay = Ghost = 0;
        Clear = int.MaxValue;
        // The mate at the wheel knows the water: from now on it runs into nothing.
        Helm = Stopping = Loose = false;
        Destination = goal;
        Tries = Backing = 0;
        House = house;
        Phase = ShipPhase.Sailing;
        return true;
    }

    internal bool CanStop => Phase == ShipPhase.Sailing && !Stopping && SlideTo == None && (!Helm || Sails > 0);

    // The sails come down. The ship glides on for a while.
    internal bool Stop()
    {
        if (!CanStop) return false;
        if (Helm) { Sails = 0; return true; }
        Stopping = true;
        game.FreeBerths(this);
        House = 0;
        Landfall = None;
        ForgetBeach();
        return true;
    }

    internal void Update(int ticks, bool second)
    {
        switch (Phase)
        {
            case ShipPhase.Launching:
                Elapsed += ticks;
                if (Elapsed >= LaunchTicks)
                {
                    Elapsed = 0;
                    RunOut();
                    game.RecordLaunch(this);
                }
                break;
            case ShipPhase.Docked when Landing: Supply(ticks); break;
            case ShipPhase.Docked when Ready: Work(ticks); break;
            case ShipPhase.Anchored when Beaching == 2: LandParty(ticks); break;
            case ShipPhase.Sinking: Elapsed += ticks; break;
        }
        if (!second || !Afloat) return;
        Think();
        Report();
    }

    void Arrive()
    {
        Speed = Waiting = Stay = 0;
        Destination = None;
        Phase = ShipPhase.Anchored;
        if (House == 0)
        {
            if (Landfall != None) game.Found(this);
            else if (Shore != None) BeginRunUp();
            return;
        }
        if (!game.OpenHarbour(House, Owner) || game.SeaPlaceOf(House) is not { } harbour) { House = 0; return; }
        if (!LiesAt(harbour.Water) || harbour.Ship != 0 && harbour.Ship != Index) return;
        harbour.Ship = Index;
        Dock(House);
    }

    internal void Dock(uint house)
    {
        House = house;
        Phase = ShipPhase.Docked;
        if (game.RulesV74) Elapsed = 0;
        KeepCargo();
        Lift = -1;
        LiftTicks = 0;
        Deliver();
    }

}

public partial class Game
{
    internal bool RulesV73 { get; set; } = true;
    internal bool RulesV74 { get; set; } = true;
    internal bool RulesV75 { get; set; } = true;
    // A harbour that sends its men away sends on those from the land, and unloading by hand passes a full quay.
    internal bool RulesV76 { get; set; } = true;
    internal readonly List<Ship> Ships = [];
    internal readonly List<SeaPlace> SeaPlaces = [];
    uint shipSerial;
    // Steps sailed since the first ship, and the ticks left over.
    internal uint SeaClock;
    int seaTicks;
    internal float SeaPart => seaTicks / (float)Ship.StepTicks;
    internal bool HasSeafaring => shipSerial != 0 || SeaPlaces.Count != 0 || SeaPlans.Count != 0;
    // Harbours, yards and ships need open water around the land.
    // The missions of today do without ships, even on an island. Their seafaring ones get a world of islands.
    internal bool SeafaringUnlocked => RulesV73 && Map.Island && CustomShips != false && (gameType != (int)GameType.Mission || Map.Geometry.Archipelago);
    internal const int ShipsPerRealm = 6;

    internal SeaPlace SeaPlaceOf(uint house)
    {
        foreach (var place in SeaPlaces)
            if (place.House == house) return place;
        return null;
    }

    internal static bool IsSeaHouse(Building.Type type) => type is Building.Type.Harbour or Building.Type.Shipyard;

    // The course from the house to its water, as one of six.
    static int Towards(Map map, uint from, uint to)
    {
        var (x, y) = map.GroundStep(from, to);
        int best = 0;
        long most = long.MinValue;
        for (int d = 0; d < 6; d++)
        {
            var (dx, dy) = map.GroundStep(from, map.Move(from, (Direction)d));
            long dot = (long)x * dx + (long)y * dy;
            // A step to the lower left or upper right is longer on the ground.
            long share = dot * 1024 / (dx == 0 || dy == 0 ? 32 : 36);
            if (share > most) { most = share; best = d; }
        }
        return best;
    }

    // Burnt down, torn down or conquered together with the land.
    internal void CloseSeaPlace(Building house, bool removed = false)
    {
        if (SeaPlaceOf(house.Index) is not { } place) return;
        for (int i = Ships.Count - 1; i >= 0; i--)
        {
            var ship = Ships[i];
            if (ship.House != house.Index) continue;
            if (ship.Phase == ShipPhase.Building) Ships.RemoveAt(i);
            else if (ship.Phase != ShipPhase.Launching) ship.LeaveHarbour();
        }
        foreach (uint at in Map.Quays.Where(q => q.Value == house.Index).Select(q => q.Key).ToArray()) Map.Quays.Remove(at);
        SeaPlaces.Remove(place);
        if (HiddenGuard(place) is { } guard) guard.LeaveSite(Map.MoveDownRight(house.Position));
        // His flag claimed the land from the first day on.
        // A site that vanishes at once still stands on the map here: its land follows when it is gone.
        if (place.Founded && !(removed && RulesV74)) UpdateLandOwnership(house.Position);
    }

    // A finished ship, for tests and for the start of a mission.
    internal Ship AddShip(uint owner, uint water, int course)
    {
        var ship = new Ship(this, ++shipSerial, owner) { Heading = Ship.AngleOfCourse(course), Phase = ShipPhase.Anchored };
        ship.PutAt(water);
        Ships.Add(ship);
        return ship;
    }

    // One ship for every finished harbour of one's own. The first needs none.
    internal int ShipLimit(Player player) =>
        Math.Min(ShipsPerRealm, Math.Max(1, (int)player.GetCompletedBuildingCount(Building.Type.Harbour)));
    internal int ShipCount(uint owner) => Ships.Count(s => s.Owner == owner && s.Phase != ShipPhase.Sinking);

    // Why no ship can be laid down, in the order of the hints: 0 possible, 1 no yard,
    // 2 one for every harbour already, 3 realm has enough, 4 every yard is busy.
    internal int ShipObstacle(Player player)
    {
        var yards = SeaPlaces.Where(p => p.Kind == Building.Type.Shipyard && GetBuilding(p.House) is { IsDone: true, IsBurning: false } b && b.Player == player.Index);
        if (!yards.Any()) return 1;
        int count = ShipCount(player.Index);
        if (count >= ShipsPerRealm) return 3;
        if (count >= ShipLimit(player)) return 2;
        return yards.Any(YardFree) ? 0 : 4;
    }

    internal bool YardFree(SeaPlace yard) => yard.Kind == Building.Type.Shipyard &&
        GetBuilding(yard.House) is { IsDone: true, IsBurning: false } && !Ships.Exists(s => !s.Built && s.House == yard.House);

    // Numbers are part of online matches: append, never change.
    internal bool SeaOrder(Player player, uint action, uint id, uint value, uint extra = 0)
    {
        if (!SeafaringUnlocked || !TakesOrders(player)) return false;
        Ship ship;
        if (action == 0)
        {
            if (SeaPlaceOf(id) is not { } yard || GetBuilding(id)?.Player != player.Index || !YardFree(yard) ||
                ShipObstacle(player) != 0) return false;
            ship = new Ship(this, ++shipSerial, player.Index) { House = id, Heading = Ship.AngleOfCourse(yard.Course), Works = new ShipWork() };
            ship.PutAt(yard.Water);
            Ships.Add(ship);
            return true;
        }
        if (action == 7)
        {
            if (SeaPlaceOf(id) is not { Kind: Building.Type.Harbour } harbour || GetBuilding(id)?.Player != player.Index) return false;
            // Knights and archers that shall stand ready here.
            if (value is Ship.Knights or Ship.Bows) return SetGarrison(harbour, (int)value - Ship.Knights, (int)Math.Min(extra, 99));
            if (value == Ship.Watch) return SetWatch(harbour, (int)Math.Min(extra, 99));
            if (value >= Ship.Goods || !Inventory.CanBlock((Good)value) || extra > HarbourPile) return false;
            // Always an even number, for everybody.
            harbour.Wanted[value] = (int)(extra + 1) & ~1;
            // Whoever wants it here neither refuses it nor sends it away.
            if (RulesV74 && extra > 0) GetBuilding(id).Inventory?.Block((Good)value, false);
            return true;
        }
        ship = Ships.Find(s => s.Index == id);
        if (ship == null || ship.Owner != player.Index) return false;
        if (action is 6 or 8)
        {
            if (ship.Phase != ShipPhase.Building) return false;
            if (action == 8)
            {
                ship.Works.Priority = value != 0;
                return true;
            }
            var (boards, steel) = ship.Works.Stock();
            uint pos = GetBuilding(ship.House).Position;
            for (int i = 0; i < boards; i++) ReturnGoods(ship.Owner, pos, Good.Plank);
            for (int i = 0; i < steel; i++) ReturnGoods(ship.Owner, pos, Good.Steel);
            Ships.Remove(ship);
            return true;
        }
        if (!ship.Built || ship.Phase == ShipPhase.Sinking) return false;
        if (ship.MenAshore && action is 1 or 3 or 9 or 10 or 12) return action != 12 && ship.Postpone(action, value, extra);
        switch (action)
        {
            case 1:
                if (!ship.Sail(value)) return false;
                ship.Auto = ship.Fresh = false;
                return true;
            case 2:
                if (!ship.Stop()) return false;
                ship.Auto = ship.Fresh = false;
                return true;
            case 3:
                if (value == extra || !OpenHarbour(value, player.Index) || !OpenHarbour(extra, player.Index) ||
                    GetBuilding(value).Player != player.Index ||
                    Map.WatersAt(SeaPlaceOf(value).Water) != Map.WatersAt(ship.Position) ||
                    Map.WatersAt(SeaPlaceOf(extra).Water) != Map.WatersAt(ship.Position)) return false;
                ship.SetOut(value, extra);
                return true;
            case 4:
                if (!ship.Auto) return false;
                ship.Auto = ship.Fresh = false;
                ship.KeepCargo();
                return true;
            case 11:
                if (ship.Auto && !ship.Unrouted || !ship.Equip()) return false;
                ship.Auto = ship.Fresh = false;
                return true;
            case 5:
                // On a route to an ally: the load of every voyage.
                if (ship.Gives) return ship.SetGift(value, extra);
                // Good 32 stands for the settlers, 33 for the knights, 34 for the archers.
                if (ship.Phase != ShipPhase.Docked || ship.Auto && !ship.Unrouted || !OpenHarbour(ship.House, player.Index)) return false;
                ship.Auto = ship.Fresh = false;
                if (value == Ship.Goods)
                {
                    if (extra > Ship.MaxSettlers) return false;
                    ship.SettlersWanted = (int)extra;
                    return true;
                }
                if (value == Ship.Knights)
                {
                    if (ship.Plan.Sum() + extra + Math.Max(ship.ArchersWanted, ship.Archers) > Ship.Hold) return false;
                    ship.KnightsWanted = (int)extra;
                    return true;
                }
                if (value == Ship.Bows)
                {
                    if (GetBuilding(ship.House).Player != player.Index || ship.Plan.Sum() + extra + Math.Max(ship.KnightsWanted, ship.Troops.Count) > Ship.Hold) return false;
                    ship.ArchersWanted = (int)extra;
                    return true;
                }
                if (value > Ship.Goods || !Inventory.CanBlock((Good)value) ||
                    ship.Plan.Sum() - ship.Plan[value] + extra + Math.Max(ship.KnightsWanted, ship.Troops.Count) + Math.Max(ship.ArchersWanted, ship.Archers) > Ship.Hold) return false;
                ship.Plan[value] = (int)extra;
                return true;
            case 9:
                if (!OpenHarbour(value, player.Index) || ship.Phase == ShipPhase.Docked && ship.House == value || !ship.Approach(value)) return false;
                ship.Auto = ship.Fresh = false;
                return true;
            case 10: return SailToFound(ship, value);
            // The helm: the sails to set, 0 to 3, and the heading in 128 points.
            case 12:
                if (value > 3 || extra > 127 || !ship.TakeHelm((int)value, (int)extra * Ship.Circle / 128)) return false;
                ship.Auto = ship.Fresh = false;
                return true;
            // Knights ashore: an enemy house or a coast near one, and all men back aboard.
            case 13: return SailToLand(ship, value);
            case 14: return ship.CallBack();
            default: return false;
        }
    }

    void UpdateSea()
    {
        if (!HasSeafaring) return;
        bool second = state.GameTimeTicksOfSecond < tickDifference;
        for (int i = 0; i < Ships.Count; i++)
        {
            var ship = Ships[i];
            if (ship.Phase == ShipPhase.Building)
            {
                if (!second || GetBuilding(ship.House) is not { } yard) continue;
                // Every piece takes the shipwright about seven seconds.
                if (yard.HasSerf && ship.Works.Work < ship.Works.Limit && ++ship.Works.Work == ShipWork.LastPiece)
                    GetPlayer(ship.Owner).AddNotification(Notification.Type.NewStock, ship.Position, 3);
                if (ship.Works.Missing == 0 && ship.Works.Work >= 100)
                {
                    ship.Works = null;
                    ship.Phase = ShipPhase.Launching;
                    ship.Elapsed = 0;
                }
                continue;
            }
            if (second) ship.CountArchers();
            ship.Update(tickDifference, second);
            if (ship.Phase == ShipPhase.Sinking && ship.Elapsed >= Ship.SinkTicks) Ships.RemoveAt(i--);
        }
        if (second) UpdateGarrisons();
        if (second && Drift.Count != 0) UpdateDrift();
        // All ships move together, in steps that do not depend on the speed of the match.
        for (seaTicks += tickDifference; seaTicks >= Ship.StepTicks; seaTicks -= Ship.StepTicks)
        {
            SeaClock++;
            foreach (var ship in Ships) ship.Step();
        }
    }

    internal bool ReceiveSea(Flag flag, Good good)
    {
        if (Ships.Count == 0 || good is not (Good.Plank or Good.Steel) || flag.Building is not { BuildingType: Building.Type.Shipyard, IsDone: true } yard) return false;
        foreach (var ship in Ships)
            if (ship.House == yard.Index && ship.Works is { } works && ship.Owner == flag.Player && works.Receive(good)) return true;
        return false;
    }
}
