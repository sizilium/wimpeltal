using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

internal sealed partial class Ship
{
    // The crane moves one good after the other: first ashore what is not wanted
    // aboard, then the rest. What does not fit stays where it is.
    void Work(int ticks)
    {
        if (!game.OpenHarbour(House, Owner) || game.GetBuilding(House).Inventory is not { } store) return;
        if (game.GetBuilding(House).SiegeDamage >= Wrecked - 1)
        {
            // The broken quay stands still. Every good stays where it was.
            Lift = -1;
            LiftTicks = 0;
            return;
        }
        bool own = Lends(store);
        if (Lift < 0)
        {
            Lift = NextLift(store, own, out LiftAboard);
            LiftTicks = 0;
            if (Lift < 0) return;
        }
        LiftTicks += ticks;
        if (LiftTicks < CraneTime) return;
        LiftTicks = 0;
        int good = Lift;
        // The world went on while the good was in the air.
        if (LiftAboard)
        {
            if (own && Free > 0 && store.GetCountOf((Good)good) > 0)
            {
                store.PopResource((Good)good);
                ++Cargo[good];
                game.RecordShipped(this, good, aboard: true);
            }
        }
        else if (Cargo[good] > 0 && !StaysAboard(store, (Good)good))
        {
            bool room = game.HarbourRoom(store, (Good)good) > 0;
            var inland = room ? null : Inland(store, (Good)good);
            if (room || inland != null)
            {
                --Cargo[good];
                store.PushResource((Good)good);
                game.RecordShipped(this, good, aboard: false);
                if (inland != null) game.SendInland(store, (Good)good, inland);
            }
        }
        Lift = NextLift(store, own, out LiftAboard);
    }

    // Rule 75: what this quay refuses, or sends away itself, a ship on its route does not put down here
    // as long as the other end takes it.
    bool StaysAboard(Inventory store, Good good)
    {
        if (!game.RulesV75 || !Auto || Unrouted || House != Home && House != Partner) return false;
        uint other = House == Home ? Partner : Home;
        if (!game.OpenHarbour(other, Owner) || game.GetBuilding(other).Inventory is not { } there || there.Blocks(good)) return false;
        return store.Blocks(good) || game.Sends(store, good) && !game.Sends(there, good);
    }

    // Rule 76: what the player unloads by hand does not wait for a place on a full quay. A carrier takes it
    // straight on to a store of the same island, one piece at a time.
    Inventory Inland(Inventory store, Good good) => game.RulesV76 && (!Auto || Unrouted) && store.Player == Owner ? game.InlandStore(store, good) : null;

    int NextLift(Inventory store, bool own, out bool aboard)
    {
        aboard = false;
        for (int good = 0; good < Goods; good++)
            if (Cargo[good] > Plan[good] && !StaysAboard(store, (Good)good) && (game.HarbourRoom(store, (Good)good) > 0 || Inland(store, (Good)good) != null)) return good;
        if (!own || Free <= 0) return -1;
        aboard = true;
        // The good that is missing most, so that no pile waits for another one.
        int best = -1, missing = 0;
        for (int good = 0; good < Goods; good++)
            if (Plan[good] - Cargo[good] > missing && store.GetCountOf((Good)good) > 0)
            {
                best = good;
                missing = Plan[good] - Cargo[good];
            }
        return best;
    }

    internal bool Ready => Phase == ShipPhase.Docked && game.SeaPlaceOf(House) is { } place && Alongside(place.Course);

    // At the quay with nothing in hand: the autopilot waits for these goods, the scarcest first.
    internal List<Good> WaitsFor()
    {
        if (!Auto || Unrouted || !Ready || House != Home && House != Partner || Mend > 0 || Lift >= 0 || game.GetBuilding(House).Inventory is not { } store ||
            NextLift(store, Lends(store), out _) >= 0) return null;
        uint other = House == Home ? Partner : Home;
        if (!game.OpenHarbour(other, Owner)) return null;
        var demand = Wishes(other);
        return Enumerable.Range(0, Goods).Where(g => demand[g] > Cargo[g]).OrderByDescending(g => demand[g] - Cargo[g]).ThenBy(g => Array.IndexOf(Urgency, g)).Select(g => (Good)g).ToList();
    }

    // One letter when everything for a new island is aboard.
    internal bool Told;
    void Report()
    {
        if (!Equipping) Told = false;
        else if (!Told && Phase == ShipPhase.Docked && !Landing && Lift < 0 && Troops.Count >= KnightsWanted && Settlers >= SettlersWanted &&
            Enumerable.Range(0, Goods).All(g => Cargo[g] >= Plan[g]))
        {
            Told = true;
            game.GetPlayer(Owner).AddNotification(Notification.Type.NewStock, Position, 4);
        }
    }

    // Nobody loads or unloads anything any more.
    internal void KeepCargo()
    {
        Array.Copy(Cargo, Plan, Goods);
        SettlersWanted = Settlers;
        KnightsWanted = Troops.Count;
        ArchersWanted = Archers;
    }

    internal void LeaveHarbour()
    {
        House = 0;
        if (Phase != ShipPhase.Docked) return;
        Lift = -1;
        LiftTicks = 0;
        Phase = ShipPhase.Anchored;
    }

    // Once a second: settlers over the plank, then the decision what comes next.
    void Think()
    {
        if (Beaching == 1 || MenAshore || Beaching == 2 && Assaults && Troops.Count > 0) return;
        if (Phase == ShipPhase.Docked && !Landing && !game.OpenHarbour(House, Owner))
        {
            if (Berth is { } lost) lost.Ship = 0;
            LeaveHarbour();
        }
        if (Ready && game.GetBuilding(House).Inventory is { } store && store.Player == Owner && game.GameTime % 2 == 0)
        {
            if (Settlers > SettlersWanted && store.SpawnSerfGeneric() != null) --Settlers;
            else if (Settlers < SettlersWanted && !Peopleless(House))
            {
                // Whoever waits in the store goes first. Otherwise somebody comes along for the work over there.
                if (store.AvailableWorkerCount > 0 && store.CallOutSerf(Serf.Type.Generic) is { } settler)
                {
                    store.SerfAway();
                    settler.Vanish();
                }
                ++Settlers;
            }
            MoveKnights(store);
            MoveArchers(game.GetBuilding(House));
        }
        if (Ready && game.GetBuilding(House).Inventory is { } timber && timber.Player == Owner) MendHull(timber);
        if (!Auto || Unrouted) MakeWay();
        if (!Auto)
        {
            // Sent to a quay that was taken: it goes in as soon as the other ship has left.
            // Also if it had to give way on the last stretch and lies still with its berth kept free.
            if (House != 0 && (Berth == null || Phase == ShipPhase.Anchored) && (Phase is ShipPhase.Anchored or ShipPhase.Sailing) && !Helm && Landfall == None &&
                game.SeaPlaceOf(House) is { } quay && game.OpenHarbour(quay.House, Owner))
            {
                if (quay.Ship == 0 || quay.Ship == Index) Approach(quay.House);
                else if (Phase == ShipPhase.Anchored) ++Stay;
            }
            return;
        }
        if (Fresh && (Home == 0 || Partner == 0)) ChooseRoute();
        if (Unrouted) { Moor(); return; }
        if (!game.OpenHarbour(Home, Owner) || !game.OpenHarbour(Partner, Owner))
        {
            // Without an order of its own the ship looks for another route. Otherwise it waits.
            if (Fresh) Home = Partner = 0;
            return;
        }
        if (Phase == ShipPhase.Anchored)
        {
            // The berth is taken. After a while another own quay on the same island will do.
            if (House != 0 && Berth == null && ++Stay > Patience && Fresh) ChangeQuay();
            ApproachNext();
        }
        else if (Ready && (House == Home || House == Partner)) PlanCargo();
        else if (Ready) Approach(Home);
        // The berth has become free while the ship was on its way to the roads.
        else if (Phase == ShipPhase.Sailing && House != 0 && Berth == null && game.SeaPlaceOf(House) is { Ship: 0 }) Approach(House);
    }

    // A new ship goes to the nearest quay of its own and waits there for orders.
    void Moor()
    {
        if (!Fresh || Phase != ShipPhase.Anchored) return;
        var quay = game.SeaPlaces.Where(p => p.Ship == 0 && game.OpenHarbour(p.House, Owner) && game.GetBuilding(p.House).Player == Owner &&
            game.Map.WatersAt(p.Water) == game.Map.WatersAt(Position)).OrderBy(p => game.Map.Distance(p.Water, Position)).ThenBy(p => p.House).FirstOrDefault();
        if (quay != null) Approach(quay.House);
    }

    void ChooseRoute()
    {
        var own = game.SeaPlaces.Where(p => game.OpenHarbour(p.House, Owner) && game.GetBuilding(p.House).Player == Owner &&
            game.Map.WatersAt(p.Water) == game.Map.WatersAt(Position)).ToList();
        if (own.Count < 2) return;
        var home = own.OrderBy(p => game.IsOutpost(p.House)).ThenBy(p => game.Map.Distance(p.Water, Position)).ThenBy(p => p.House).First();
        var away = own.Where(p => p != home).OrderBy(p => game.Ships.Count(s => s.Owner == Owner && s.Partner == p.House))
            .ThenByDescending(p => game.IsOutpost(p.House)).ThenBy(p => game.Map.Distance(p.Water, home.Water)).ThenBy(p => p.House).First();
        Home = home.House;
        Partner = away.House;
    }

    internal const int Patience = 180;
    internal bool Queueing => Phase == ShipPhase.Anchored && House != 0 && Stay > Patience;

    // On its way to or in front of a quay where another ship lies.
    internal bool QuayTaken => Phase is ShipPhase.Anchored or ShipPhase.Sailing && House != 0 && Berth == null && !Helm &&
        game.SeaPlaceOf(House) is { Ship: not 0 };

    void ChangeQuay()
    {
        if (House != Home && House != Partner || game.SeaPlaceOf(House) is not { } taken || taken.Ship == 0) return;
        int isle = game.Map.IsleAt(game.GetBuilding(House).Position);
        var other = game.SeaPlaces.Where(p => p.Ship == 0 && p.House != Home && p.House != Partner && game.OpenHarbour(p.House, Owner) &&
            game.GetBuilding(p.House).Player == Owner && game.Map.IsleAt(game.GetBuilding(p.House).Position) == isle &&
            game.Map.WatersAt(p.Water) == game.Map.WatersAt(Position)).OrderBy(p => game.Map.Distance(p.Water, Position)).ThenBy(p => p.House).FirstOrDefault();
        if (other == null) return;
        if (House == Home) Home = other.House;
        else Partner = other.House;
        House = other.House;
    }

    void ApproachNext()
    {
        uint goal = House;
        if (goal != Home && goal != Partner)
        {
            // With something aboard go where it is wanted, otherwise fetch some.
            goal = Loaded + Settlers > 0 ? Partner : Home;
            var wanted = Wishes(Home);
            for (int good = 0; good < Goods; good++)
                if (Cargo[good] > 0 && wanted[good] > 0) { goal = Home; break; }
        }
        Approach(goal);
    }

    // To the jetty if it is free, otherwise to the roads, out of everybody's way.
    internal bool Approach(uint house)
    {
        if (game.SeaPlaceOf(house) is not { } place) return false;
        var map = game.Map;
        if (place.Ship == 0 || place.Ship == Index)
        {
            if (LiesAt(place.Water) && Phase == ShipPhase.Anchored && Alongside(place.Course))
            {
                House = house;
                Arrive();
                return Phase == ShipPhase.Docked;
            }
            if (!Sail(place.Water, house)) return false;
            place.Ship = Index;
            return true;
        }
        if (Phase == ShipPhase.Anchored && map.Distance(Position, place.Water) is >= 6 and <= 10 && !Crowded(Position))
        {
            House = house;
            return true;
        }
        if (Phase == ShipPhase.Sailing && House == house) return true;
        uint roads = Roads(place);
        if (roads != None && Sail(roads, house)) return true;
        // No room in the roads: it waits where it lies.
        if (Phase != ShipPhase.Anchored || map.WatersAt(place.Water) != map.WatersAt(Position)) return false;
        House = house;
        return true;
    }

    bool Crowded(uint at) => game.Ships.Exists(s => s != this && s.Built &&
        (game.Map.Distance(s.Position, at) < 4 || s.Destination != None && game.Map.Distance(s.Destination, at) < 4));

    // Open water in front of a quay, out of everybody's way.
    uint Roads(SeaPlace place) => Fairway.Nearest(game.Map, place.Water, 9, at => game.Map.Distance(at, place.Water) >= 6 &&
        game.Map.WatersAt(at) == game.Map.WatersAt(Position) && !Crowded(at));

    // The good at the crane counts for where it is going.
    internal int Aboard(int good) => Cargo[good] + (Lift == good ? LiftAboard ? 1 : -1 : 0);

    // Between two islands without a castle the one with a warehouse gives the settlers, as ever.
    bool Peopleless(uint house) => game.LacksPeople(house) && (game.IsOutpost(house) || !game.LacksPeople(house == Home ? Partner : Home));

    // What the other harbour needs is loaded, everything else belongs ashore.
    void PlanCargo()
    {
        uint other = House == Home ? Partner : Home;
        var store = game.GetBuilding(House).Inventory;
        bool own = store.Player == Owner, lends = Lends(store), outpost = game.IsOutpost(House);
        var demand = Wishes(other);
        var spare = lends ? game.SpareGoods(House, other, guest: own ? null : this) : null;
        PlanMen(other);
        int room = Hold - (Ferries ? Math.Max(Troops.Count, KnightsWanted) + Math.Max(Archers, ArchersWanted) : Troops.Count + Archers);
        for (int good = 0; good < Goods; good++)
        {
            Plan[good] = Math.Min(demand[good], Aboard(good));
            // What finds no room ashore stays aboard and takes its place there.
            if (Cargo[good] > Plan[good] && (game.HarbourRoom(store, (Good)good) <= 0 || StaysAboard(store, (Good)good))) Plan[good] = Cargo[good];
            room -= Plan[good];
        }
        for (bool more = lends; more && room > 0;)
        {
            more = false;
            foreach (int good in Urgency)
            {
                int ashore = spare[good] - Math.Max(0, Plan[good] - Cargo[good]);
                if (room <= 0 || Plan[good] >= demand[good] || ashore <= 0) continue;
                ++Plan[good];
                --room;
                more = true;
            }
        }
        SettlersWanted = !own || Peopleless(House) || !Peopleless(other) || game.GetBuilding(other).Player != Owner ? 0 :
            game.SettlersNeeded(other, this);

        ++Stay;
        // The hull first, as long as boards and steel can come.
        if (Mend > 0 || Damage > 0 && own && !outpost && Stay < (Damage > 1 ? 600 : 90)) return;
        if (Lift >= 0 || NextLift(store, lends, out _) >= 0 || Settlers != SettlersWanted && Stay < 240) return;
        if (MenMissing && Stay < 120) return;
        int useful = 0, men = Ferries ? Troops.Count + Archers : 0, guard = MenToFetch(other);
        for (int good = 0; good < Goods; good++)
            useful += Cargo[good] > 0 && StaysAboard(store, (Good)good) ? Cargo[good] : Math.Min(Cargo[good], demand[good]);
        // Rule 76: an island without people gets nothing carried and nothing built, so the ship goes for them too.
        int people = game.RulesV76 && own && Peopleless(House) && !Peopleless(other) && game.GetBuilding(other).Player == Owner ? game.SettlersNeeded(House, null) : 0;
        int fetch = game.Fetchable(other, House, this) + guard + people;
        bool queue = game.Ships.Exists(s => s != this && s.House == House && s.Phase is ShipPhase.Anchored or ShipPhase.Sailing);
        // An idle ship waits again from the first good on, so that it does not sail for every single one.
        if (useful + Settlers + fetch == 0) Stay = Math.Min(Stay, 30);
        // Nobody keeps soldiers waiting.
        if (men > 0 || guard + people > 0 && Stay >= 30 || useful >= 6 || Settlers >= 3 || useful + fetch >= 6 || Stay >= 75 && useful + Settlers + fetch > 0 || queue && Stay >= 30)
            Approach(other);
    }

    // Building materials and food first.
    internal static readonly int[] Urgency = [.. new[] { Good.Plank, Good.Stone, Good.Steel, Good.Bread, Good.Fish, Good.Meat }.Select(g => (int)g)
        .Concat(Enumerable.Range(0, Goods).Where(g => !Game.IsHarbourStaple((Good)g) && Inventory.CanBlock((Good)g)))];
}

public partial class Game
{
    internal const int HarbourSpace = 48, HarbourPile = 16, HarbourReserve = 8;
    internal static bool IsHarbourStaple(Good good) => good is Good.Plank or Good.Stone or Good.Steel or Good.Bread or Good.Fish or Good.Meat;

    bool IsHarbour(Inventory store) => GetBuilding(store.Building)?.BuildingType == Building.Type.Harbour;

    internal static int HarbourStock(Inventory store, out int bulk)
    {
        int sum = 0;
        bulk = 0;
        foreach (int good in Ship.Urgency)
        {
            int count = (int)store.GetCountOf((Good)good);
            sum += count;
            if (!IsHarbourStaple((Good)good)) bulk += count;
        }
        return sum;
    }

    // Places on the quay that are free for more of this good.
    internal int HarbourRoom(Inventory store, Good good, int[] incoming = null)
    {
        int sum = HarbourStock(store, out int bulk), pile = (int)store.GetCountOf(good);
        if (incoming != null)
            for (int i = 0; i < incoming.Length; i++)
            {
                sum += incoming[i];
                if (!IsHarbourStaple((Good)i)) bulk += incoming[i];
                if (i == (int)good) pile += incoming[i];
            }
        int room = Math.Min(HarbourSpace - sum, HarbourPile - pile);
        if (!IsHarbourStaple(good)) room = Math.Min(room, HarbourSpace - HarbourReserve - bulk);
        return Math.Max(0, room);
    }

    // The store that takes a good from this quay now, if the gate is free.
    internal Inventory InlandStore(Inventory quay, Good good) =>
        quay.HasResourceInQueue() || quay.ResourceMode == Inventory.Mode.Out || IsOutpost(quay.Building) || GetFlag(quay.Flag) is not { FreeSlots: >= 3 } bank ? null :
            SupplyStores(bank, out _, out _, staffedOnly: true).FirstOrDefault(s => s != quay && !IsHarbour(s) && GetFlag(s.Flag).Accepts(good));

    internal void SendInland(Inventory quay, Good good, Inventory taker)
    {
        quay.AddToQueue(good, taker.Flag);
        if (Resource.Goods.IsBowCargo(good)) GetBuilding(taker.Building).TrackFreight(good, 1);
    }

    // Goods that carriers, flags and gates already have on their way to this flag.
    int[] IncomingGoods(uint flag)
    {
        var incoming = new int[Ship.Goods];
        VisitShipments((good, destination) =>
        {
            if (destination == flag && (int)good is >= 0 and < Ship.Goods) ++incoming[(int)good];
        });
        return incoming;
    }

    // For the tests.
    internal int Incoming(uint flag, Good good) => IncomingGoods(flag)[(int)good];

    // Goods without a customer go to the castle or a warehouse. Only an island
    // without one collects them on its quay, as long as there is room.
    internal bool TakesSurplus(Flag flag, Good good) => flag.Building?.Inventory is { } store &&
        HarbourRoom(store, good, IncomingGoods(flag.Index)) > 0;

    // No castle and no warehouse of its owner on this island.
    internal bool IsOutpost(uint house)
    {
        if (GetBuilding(house) is not { } harbour) return false;
        int isle = Map.IsleAt(harbour.Position);
        foreach (var store in Inventories)
            if (store.Player == harbour.Player &&
                GetBuilding(store.Building) is { IsBurning: false, BuildingType: not Building.Type.Harbour } b &&
                b.Inventory == store && Map.IsleAt(b.Position) == isle) return false;
        return true;
    }

    // Settlers are born in the castle alone. Every island without it gets its people by ship, also when it has
    // a warehouse of its own. Before rule 76 a warehouse ended that.
    internal bool LacksPeople(uint house) => GetBuilding(house) is { } harbour &&
        (RulesV76 && StandingCastle(GetPlayer(harbour.Player)) is { } castle ? Map.IsleAt(castle.Position) != Map.IsleAt(harbour.Position) : IsOutpost(house));

    internal bool OpenHarbour(uint house, uint owner) => house != 0 && SeaPlaceOf(house) != null && GetBuilding(house) is
        { BuildingType: Building.Type.Harbour, IsDone: true, IsBurning: false } b && b.HasInventory() && (b.Player == owner || AreAllies(b.Player, owner));

    // Boards, stones and steel that the sites on this island still lack.
    internal int[] SiteNeeds(uint house)
    {
        var needs = new int[Ship.Goods];
        if (GetBuilding(house) is not { } harbour) return needs;
        int isle = Map.IsleAt(harbour.Position);
        foreach (var site in Buildings)
        {
            if (site.Index == 0 || site.Player != harbour.Player || site.IsDone || site.IsBurning || Map.IsleAt(site.Position) != isle) continue;
            needs[(int)Good.Plank] += (int)Player.GetMaterialsToDeliver(site, 0);
            needs[(int)Good.Stone] += (int)Player.GetMaterialsToDeliver(site, 1);
        }
        foreach (var ship in Ships)
            if (ship.Works is { } works && ship.Owner == harbour.Player && GetBuilding(ship.House) is { } yard && Map.IsleAt(yard.Position) == isle)
            {
                needs[(int)Good.Plank] += works.Boards;
                needs[(int)Good.Steel] += works.Steel;
            }
        return needs;
    }

    // An island without a castle of its owner lives by the ships, also with a warehouse on it.
    internal bool IsColony(uint house)
    {
        if (GetBuilding(house) is not { } harbour) return false;
        int isle = Map.IsleAt(harbour.Position);
        foreach (var b in Buildings)
            if (b.Index != 0 && b.Player == harbour.Player && b.BuildingType == Building.Type.Castle && !b.IsBurning &&
                Map.IsleAt(b.Position) == isle) return false;
        return true;
    }

    // What a colony shall have: for its sites, and a small stock for every workshop there.
    // It keeps more than is brought to it, so nothing ever goes to and fro.
    int[] ColonyStock(uint house, bool keep)
    {
        int each = keep ? 8 : 4, most = keep ? 12 : 8;
        var goods = SiteNeeds(house);
        var harbour = GetBuilding(house);
        int isle = Map.IsleAt(harbour.Position), food = 0;
        var work = new int[Ship.Goods];
        foreach (var b in Buildings)
        {
            if (b.Index == 0 || b.Player != harbour.Player || !b.IsDone || b.IsBurning || b.HasInventory() || b.IsMilitary() ||
                Map.IsleAt(b.Position) != isle) continue;
            for (int i = 0; i < Building.MaxStock; i++)
            {
                var good = b.HasSerf ? b.GoodInStock(i) : b.LaterGood(i);
                if (good == Good.GroupFood) food += each;
                else if ((int)good is >= 0 and < Ship.Goods) work[(int)good] += each;
            }
        }
        for (int good = 0; good < Ship.Goods; good++) goods[good] += Math.Min(work[good], most);
        food = Math.Min(food, most);
        Good[] foods = [Good.Bread, Good.Fish, Good.Meat];
        if (keep)
        {
            foreach (var good in foods) goods[(int)good] += food;
            // Enough to start the next house with.
            goods[(int)Good.Plank] += 4;
            goods[(int)Good.Stone] += 4;
        }
        else if (food > 0)
        {
            // One food is as good as another, so the ship brings what there is most of.
            var isleStock = IsleStocks(house);
            int there = foods.Sum(good => isleStock[(int)good]);
            // What a ship of this harbour already has aboard stays the choice, or the crane would swap one for the other.
            var kind = foods.OrderByDescending(good => Ships.Where(s => s.Owner == harbour.Player && s.Auto && (s.Home == house || s.Partner == house)).Sum(s => Math.Max(0, s.Aboard((int)good))))
                .ThenByDescending(good => Inventories.Where(s => s.Player == harbour.Player).Sum(s => (int)s.GetCountOf(good)) - isleStock[(int)good]).First();
            if (there < food) goods[(int)kind] += food - there + isleStock[(int)kind];
        }
        return goods;
    }

    // On the quay and in the warehouses of the same island. From rule 75 on only where a road leads to:
    // what lies in a warehouse behind a gap helps nobody here, and the ships must bring it.
    int[] IsleStocks(uint house)
    {
        var harbour = GetBuilding(house);
        int isle = Map.IsleAt(harbour.Position);
        var sums = new int[Ship.Goods];
        void Add(Inventory store) { foreach (int good in Ship.Urgency) sums[good] += (int)store.GetCountOf((Good)good); }
        if (RulesV75 && harbour.Inventory is { } own && GetFlag(harbour.FlagIndex) is { } bank)
        {
            Add(own);
            foreach (var store in SupplyStores(bank, out _, out _))
                if (store != own) Add(store);
            return sums;
        }
        foreach (var store in Inventories)
            if (store.Player == harbour.Player && GetBuilding(store.Building) is { IsBurning: false } b && b.Inventory == store &&
                Map.IsleAt(b.Position) == isle) Add(store);
        return sums;
    }

    // What may leave a harbour for another one. The wish of the player there comes before
    // the stock that the island would like to keep, but never before what it needs at once.
    internal int[] SpareGoods(uint from, uint to, bool inland = false, Ship guest = null)
    {
        var spare = new int[Ship.Goods];
        if (GetBuilding(from)?.Inventory is not { } store || SeaPlaceOf(from) is not { } here) return spare;
        bool colony = IsColony(from);
        var keep = colony ? ColonyStock(from, true) : null;
        var least = colony ? ColonyStock(from, false) : null;
        // Rule 75: at home as well the sites come first, and a ship gets what is left on an accepting quay.
        bool sitesFirst = RulesV75 && guest == null && !GetPlayer(store.Player).IsAI;
        if (!colony && sitesFirst) least = SiteNeeds(from);
        var land = colony || sitesFirst ? IsleStocks(from) : null;
        var wanted = SeaPlaceOf(to)?.Wanted;
        var there = GetBuilding(to)?.Inventory;
        foreach (int good in Ship.Urgency)
        {
            int count = (int)store.GetCountOf((Good)good);
            // A guest leaves what the ally wants to keep, and what it has just brought.
            if (guest != null && (count = guest.Gift[good] > 0 ? 0 : Math.Max(0, count - here.Wanted[good])) == 0) continue;
            if (Sends(store, (Good)good) && (colony || sitesFirst))
            {
                // What lies on the quay already is the ship's. From the warehouse only what the sites can do without.
                spare[good] = !inland ? count : Math.Min(HarbourPile, RulesV75 ? Math.Max(count, land[good] - least[good]) : land[good]);
                continue;
            }
            if (!colony) { spare[good] = sitesFirst ? Math.Clamp(land[good] - least[good], 0, count) : count; continue; }
            bool wish = wanted != null && there != null && wanted[good] > there.GetCountOf((Good)good);
            int left = land[good] - here.Wanted[good] - (wish ? least : keep)[good];
            spare[good] = Math.Clamp(left, 0, inland ? HarbourPile : count);
        }
        return spare;
    }

    // What this ship can bring from the colony at the other end of its route, or has aboard from there.
    int[] ComingHome(uint house, Ship asking)
    {
        if (asking is not { Auto: true } || asking.Owner != GetBuilding(house).Player) return null;
        uint other = asking.Home == house ? asking.Partner : asking.Partner == house ? asking.Home : 0;
        if (other == 0 || !OpenHarbour(other, asking.Owner) || GetBuilding(other).Player != asking.Owner || !IsColony(other)) return null;
        var goods = SpareGoods(other, house, inland: true);
        // Another ship at that quay, or on its way there, takes its share first.
        int taken = Ships.Count(s => s != asking && s.Auto && s.House == other && (s.Home == house || s.Partner == house) &&
            SeaPlaceOf(other).Ship == s.Index) * Ship.Hold;
        int[] keep = asking.House == other ? ColonyStock(other, true) : null, land = keep == null ? null : IsleStocks(other);
        foreach (int good in Ship.Urgency)
        {
            int less = Math.Min(taken, goods[good]);
            goods[good] -= less;
            taken -= less;
            // At the quay of the colony the cargo may still be meant for it.
            if (asking.House == house) goods[good] += Math.Max(0, asking.Aboard(good));
            else if (keep != null) goods[good] += Math.Clamp(land[good] + asking.Aboard(good) - SeaPlaceOf(other).Wanted[good] - keep[good],
                0, Math.Max(0, asking.Aboard(good)));
        }
        return goods;
    }

    // What ships shall still bring to a harbour: the wanted stock and the needs of the sites
    // and workshops, less what lies there and what other ships have aboard for it.
    // To the castle's island they also bring home what a colony has left over.
    internal int[] SeaDemand(uint house, Ship asking = null)
    {
        var demand = new int[Ship.Goods];
        if (SeaPlaceOf(house) is not { } place || GetBuilding(house) is not { IsBurning: false } harbour || harbour.Inventory is not { } store) return demand;
        var needs = IsColony(house) ? ColonyStock(house, false) : null;
        var surplus = needs == null ? ComingHome(house, asking) : null;
        int space = HarbourSpace - HarbourStock(store, out int bulk), bulky = HarbourSpace - HarbourReserve - bulk;
        // Two full quays must not block each other: what the ship takes along makes room.
        if (asking != null && space < Ship.Hold)
        {
            uint other = asking.Home == house ? asking.Partner : asking.Home;
            int swap = 0;
            if (SeaPlaceOf(other) is { } far && harbour.Player == asking.Owner)
                foreach (int good in Ship.Urgency) swap += Math.Min(far.Wanted[good], (int)store.GetCountOf((Good)good));
            space = Math.Max(space, Math.Min(Ship.Hold - 1, swap));
            bulky = Math.Max(bulky, space);
        }
        // A rival asks for what its plan needs on the quay itself.
        bool fetched = RulesV75 && !GetPlayer(harbour.Player).IsAI && Array.Exists(place.Wanted, n => n > 0) && !IsOutpost(house);
        var land = needs != null || fetched ? IsleStocks(house) : null;
        var incoming = fetched ? IncomingGoods(harbour.FlagIndex) : null;
        // First what is asked for, then the surplus of a colony in the room that is left.
        for (int pass = 0; pass < (surplus == null ? 1 : 2); pass++)
        foreach (int good in Ship.Urgency)
        {
            int coming = (int)store.GetCountOf((Good)good), inland = land == null ? 0 : land[good] - coming;
            foreach (var ship in Ships)
                if (ship != asking && ship.Auto && ship.Cargo[good] > 0 && ship.House == house) coming += ship.Cargo[good];
            if (incoming != null) coming += incoming[good];
            // Rule 75: what the warehouse beside the quay can give for the wish comes from there, not also by sea.
            int need = needs?[good] ?? 0, wanted = place.Wanted[good] - (fetched ? Math.Min(place.Wanted[good], Math.Max(0, inland - need)) : 0);
            int wish = Math.Min(HarbourPile, wanted + Math.Max(0, need - inland)) - coming;
            if (pass == 1) wish = Math.Max(wish, Math.Min(HarbourPile - coming, surplus[good])) - demand[good];
            wish = Math.Min(wish, IsHarbourStaple((Good)good) ? space : Math.Min(space, bulky));
            if (wish <= 0 || store.Blocks((Good)good) || Sends(store, (Good)good)) continue;
            demand[good] += wish;
            space -= wish;
            if (!IsHarbourStaple((Good)good)) bulky -= wish;
        }
        return demand;
    }

    // Goods at one harbour that the other would like to have.
    internal int Fetchable(uint from, uint to, Ship ship)
    {
        if (GetBuilding(from) is not { Inventory: { } store } b || !ship.MayLoad(store)) return 0;
        var demand = ship.Wishes(to);
        var spare = SpareGoods(from, to, guest: b.Player == ship.Owner ? null : ship);
        int count = 0;
        for (int good = 0; good < Ship.Goods; good++)
            if (demand[good] > 0) count += Math.Min(spare[good], demand[good]);
        return Math.Min(Ship.Hold, count);
    }

    // People for the work on an island. They come by ship, nobody is born on the quay.
    internal int SettlersNeeded(uint house, Ship asking)
    {
        if (GetBuilding(house) is not { } harbour || harbour.Inventory is not { } store) return 0;
        int isle = Map.IsleAt(harbour.Position), jobs = 2;
        foreach (var b in Buildings)
            if (b.Index != 0 && b.Player == harbour.Player && !b.IsBurning && b != harbour && !b.HasSerf && Map.IsleAt(b.Position) == isle)
                jobs += !b.IsDone ? 2 : b.IsMilitary() || Building.Requests[(int)b.BuildingType].SerfType == Serf.Type.None ? 0 : 1;
        foreach (var flag in Flags)
            if (flag.Index != 0 && flag.Player == harbour.Player && Map.IsleAt(flag.Position) == isle)
                foreach (var d in DirectionCycleCW.CreateDefault())
                    if (flag.HasPath(d) && !flag.HasTransporter(d) && flag.GetOtherEndFlag(d) is { } other && other.Index > flag.Index) ++jobs;
        foreach (var ship in Ships)
            if (ship != asking && ship.House == house) jobs -= ship.Settlers;
        int free = (int)store.AvailableWorkerCount;
        if (RulesV76)
            foreach (var near in Inventories)
                if (near != store && near.Player == harbour.Player && GetBuilding(near.Building) is { IsBurning: false } b && Map.IsleAt(b.Position) == isle) free += (int)near.AvailableWorkerCount;
        return Math.Clamp(jobs - free, 0, Ship.MaxSettlers);
    }

    // The ship that lies at this quay to be loaded by hand, for a colony as well as by an order.
    Ship LoadingAt(SeaPlace place, uint owner) => Ships.Find(s => s.House == place.House && s.Phase == ShipPhase.Docked && s.Owner == owner && (!s.Auto || s.Unrouted));

    // Most goods under way at a time that went ahead of others for a ship.
    const int ShipFirst = 3;

    // A busy gate does not hold up a ship that waits for its load. Like the goods of a promoted site these
    // leave first, and an ordinary delivery goes back inside. Few at a time, so that roads and sites go on.
    bool CallForShip(Inventory[] stores, SeaPlace place, Flag bank, Good good, int have, int[] incoming)
    {
        if (have + incoming[(int)good] >= place.Freight[(int)good] || incoming.Sum() >= ShipFirst || !ShipCargo(bank.Player, good, bank.Index) ||
            HarbourRoom(bank.Building.Inventory, good, incoming) <= 0 || !bank.Accepts(good)) return false;
        // What is on the way for this ship is enough: the next good it waits for.
        if (LoadingAt(place, bank.Player) is { } ship && !(ship.WaitsForCarpenter && good is (Good.Plank or Good.Steel)) && have + incoming[(int)good] >= ship.Plan[(int)good] - ship.Cargo[(int)good]) return false;
        foreach (var store in stores)
            if (CanSpare(store, good) && (!store.IsQueueFull() || store.MakeRoomInQueue()))
            {
                store.AddToQueue(good, bank.Index);
                return true;
            }
        return false;
    }

    // Rule 74: what shall be sent belongs to the ships alone. What is accepted goes to the sites, workshops and
    // stone depots first, and only what a ship is being loaded with by hand, or mended with, stays for it.
    int KeptForShips(SeaPlace quay, Inventory store, Good good)
    {
        if (!RulesV74 || GetPlayer(store.Player).IsAI) return quay.Freight[(int)good];
        if (Sends(store, good)) return int.MaxValue;
        int kept = LoadingAt(quay, store.Player) is { } ship ? Math.Max(0, ship.Plan[(int)good] - ship.Cargo[(int)good]) : 0;
        if (good is Good.Plank or Good.Steel)
            foreach (var hull in Ships)
                if (hull.Owner == store.Player && hull.MendsAt(quay.House)) kept += good == Good.Plank ? Ship.MendBoards : Ship.MendSteel;
        return kept;
    }

    // Goods on the way to a quay where a ship waits for them, or to a yard whose ship was given priority.
    internal bool ShipCargo(uint owner, Good good, uint destination)
    {
        if (Ships.Count == 0 || (int)good is < 0 or >= Ship.Goods || destination == 0 ||
            GetFlag(destination) is not { HasBuilding: true, Building: { } house } || house.Player != owner) return false;
        if (house.BuildingType == Building.Type.Shipyard)
            return good is Good.Plank or Good.Steel && Ships.Exists(s => s.House == house.Index && s.Works is { Priority: true });
        if (house.BuildingType != Building.Type.Harbour || SeaPlaceOf(house.Index) is not { } place) return false;
        // Boards and steel for its hull are on no loading list. Without this the bar turned round for a smith at the next flag.
        if (LoadingAt(place, owner) is { } ship && !(ship.WaitsForCarpenter && good is (Good.Plank or Good.Steel))) return ship.Plan[(int)good] > ship.Cargo[(int)good];
        // Building materials for the sites on another island, which a ship on its route fetches here.
        return good is Good.Plank or Good.Stone or Good.Steel && house.Inventory is { } quay && (!RulesV74 || GetPlayer(owner).IsAI || Sends(quay, good)) && place.Freight[(int)good] > quay.GetCountOf(good);
    }

    // Fresh bars go straight from the smelter to a smith and never see a store. A ship needs three
    // of them once, and would wait for ever beside a smith who takes every one.
    internal bool ShipWantsSteel(Flag bank)
    {
        if (!HasSeafaring || !bank.HasBuilding || bank.Building is not { IsDone: true, IsBurning: false } yard) return false;
        // The smiths take every bar from the smelter, so none ever lies in store for a damaged hull either.
        if (yard.BuildingType == Building.Type.Harbour)
            return yard.Inventory is { } store && !IsOutpost(yard.Index) && Ships.Exists(s => s.Owner == yard.Player && s.MendsAt(yard.Index)) &&
                (int)store.GetCountOf(Good.Steel) + Bridge.Incoming(this, bank, Good.Steel) < Ship.MendSteel;
        if (yard.BuildingType != Building.Type.Shipyard) return false;
        foreach (var ship in Ships)
            if (ship.House == yard.Index && ship.Works is { Steel: > 0 } works) return Bridge.Incoming(this, bank, Good.Steel) < works.Steel;
        return false;
    }

    // A ship on its route takes this good away from here, and the other end lets it ashore.
    bool Collected(SeaPlace place, uint owner, Good good)
    {
        foreach (var ship in Ships)
        {
            if (ship.Owner != owner || !ship.Auto || ship.Home != place.House && ship.Partner != place.House) continue;
            uint other = ship.Home == place.House ? ship.Partner : ship.Home;
            if (OpenHarbour(other, owner) && GetBuilding(other).Inventory is { } there && !there.Blocks(good) && !Sends(there, good)) return true;
        }
        return false;
    }

    // Everything that yards and harbours ask of the roads, once per pass of the stores.
    void ServeHarbours()
    {
        if (!HasSeafaring) return;
        if (RulesV74) CallOutHiddenGuards();
        foreach (var ship in Ships)
            if (ship.Works is { } works && GetBuilding(ship.House) is { } yard && GetFlag(yard.FlagIndex) is { } slip) works.Request(this, slip);
        foreach (var place in SeaPlaces)
        {
            if (place.Kind != Building.Type.Harbour || GetBuilding(place.House) is not { IsDone: true, IsBurning: false } harbour ||
                !harbour.HasInventory() || harbour.Inventory is not { } store || GetFlag(harbour.FlagIndex) is not { } bank ||
                (SimulationTicks / 64 + place.House) % 2 != 0) continue;
            Array.Clear(place.Freight);
            foreach (var ship in Ships)
            {
                if (ship.Owner != harbour.Player || !ship.Auto || ship.Home != place.House && ship.Partner != place.House) continue;
                uint other = ship.Home == place.House ? ship.Partner : ship.Home;
                if (!OpenHarbour(other, ship.Owner)) continue;
                var demand = ship.Wishes(other);
                // Rule 74: a colony sets aside only what the ship will really take. Before, boards that
                // the castle wished for lay on the quay, and the sites beside it waited for them.
                var spare = RulesV74 && IsColony(place.House) ? SpareGoods(place.House, other, inland: true) : null;
                for (int good = 0; good < Ship.Goods; good++)
                    place.Freight[good] = Math.Max(place.Freight[good], Math.Min(demand[good] - ship.Cargo[good], spare?[good] ?? int.MaxValue));
            }
            // What shall be sent lies ready for the next ship.
            if (RulesV74 && store.Shared != 0)
            {
                // Rule 75: the warehouse gives only what the sites of the island can do without, and only for a ship that takes it.
                // What lies on the quay stays there. The stock inland is not emptied for a route that does not exist.
                var land = RulesV75 ? IsleStocks(place.House) : null;
                var needs = land == null ? null : IsColony(place.House) ? ColonyStock(place.House, false) : SiteNeeds(place.House);
                for (int good = 0; good < Ship.Goods; good++)
                    if (Sends(store, (Good)good))
                        place.Freight[good] = land == null ? HarbourPile : Math.Min(HarbourPile, Math.Max((int)store.GetCountOf((Good)good),
                            Collected(place, harbour.Player, (Good)good) ? land[good] - needs[good] : 0));
            }
            bool outpost = IsOutpost(place.House);
            if (outpost) continue;
            // A stock that the owner wishes for on this quay is fetched as well.
            for (int good = 0; good < Ship.Goods; good++) place.Freight[good] = Math.Max(place.Freight[good], place.Wanted[good]);
            // What a ship at this quay shall load by hand comes from the other stores too.
            if (LoadingAt(place, harbour.Player) is { } loading)
                for (int good = 0; good < Ship.Goods; good++) place.Freight[good] = Math.Max(place.Freight[good], loading.Plan[good] - loading.Cargo[good]);
            foreach (var ship in Ships)
                if (ship.Owner == harbour.Player && ship.MendsAt(place.House))
                {
                    place.Freight[(int)Good.Plank] = Math.Min(HarbourPile, place.Freight[(int)Good.Plank] + Ship.MendBoards);
                    place.Freight[(int)Good.Steel] = Math.Min(HarbourPile, place.Freight[(int)Good.Steel] + Ship.MendSteel);
                }
            var incoming = IncomingGoods(bank.Index);
            var stores = SupplyStores(bank, out _, out _, staffedOnly: true).Where(s => s != store && !IsHarbour(s)).ToArray();
            if (stores.Length == 0) continue;
            bool fetched = false, sent = store.HasResourceInQueue() || bank.FreeSlots < 3;
            foreach (int index in Ship.Urgency)
            {
                var good = (Good)index;
                int have = (int)store.GetCountOf(good);
                if (!fetched && have + incoming[index] < place.Freight[index] && HarbourRoom(store, good, incoming) > 0 && bank.Accepts(good) &&
                    stores.FirstOrDefault(s => !s.IsQueueFull() && GetFlag(s.Flag).FreeSlots >= 3 && CanSpare(s, good)) is { } giver)
                {
                    giver.AddToQueue(good, bank.Index);
                    if (Resource.Goods.IsBowCargo(good)) harbour.TrackFreight(good, 1);
                    fetched = true;
                }
                else if (!fetched && CallForShip(stores, place, bank, good, have, incoming)) fetched = true;
                // The quay is no warehouse. What nobody waits for goes on inland.
                else if (!sent && have > place.Freight[index] && store.ResourceMode != Inventory.Mode.Out &&
                    stores.FirstOrDefault(s => GetFlag(s.Flag).Accepts(good)) is { } taker)
                {
                    SendInland(store, good, taker);
                    sent = true;
                }
            }
        }
    }
}
