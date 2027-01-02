using System;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// Goods for an ally over the sea: sent once by hand, or the same load on every voyage.
// Knights, archers and settlers are never given away.
internal sealed partial class Ship
{
    // What this ship brings to the harbour of an ally on every voyage, besides what is wanted there.
    internal readonly int[] Gift = new int[Goods];
    // The ally has had the letter about it.
    internal bool Announced;

    internal bool Gives => Auto && !Unrouted && game.GetBuilding(Partner) is { } there && there.Player != Owner;

    bool Serves(uint one, uint other) => Built && Auto && Phase != ShipPhase.Sinking &&
        (Home == one && Partner == other || Home == other && Partner == one);

    // At the quay of an ally whose own ship sails the same route, this one takes goods home too.
    internal bool MayLoad(Inventory store) => store.Player == Owner ||
        Auto && game.Ships.Exists(s => s.Owner == store.Player && s.Serves(Home, Partner));
    bool Lends(Inventory store) => (store.Player == Owner || House == Home || House == Partner) && MayLoad(store);

    // A new route keeps the load that was set for the same ally. What was planned by hand becomes the first one.
    internal void SetOut(uint home, uint partner)
    {
        bool ally = game.GetBuilding(partner).Player != Owner;
        if (!ally || partner != Partner)
        {
            Array.Clear(Gift);
            Announced = false;
        }
        if (ally && Gift.Sum() == 0 && (!Auto || Unrouted) && Phase == ShipPhase.Docked && House == home)
            for (int good = 0; good < Goods; good++) Gift[good] = Plan[good];
        Home = home;
        Partner = partner;
        Auto = true;
        Fresh = false;
        // Men who were taken aboard by hand go to the other end of the route, not ashore again.
        if (game.RulesV75 && !ally && Phase == ShipPhase.Docked && Troops.Count + Archers > 0 && House == home) Approach(partner);
        if (!Helm) return;
        // The mate takes over the wheel. Without a way to the quays the sails come down first.
        ApproachNext();
        if (!Helm) return;
        Helm = Loose = false;
        Sails = 0;
        Stopping = true;
    }

    internal bool SetGift(uint good, uint count)
    {
        if (good >= Goods || !Inventory.CanBlock((Good)good) || count > Hold || Gift.Sum() - Gift[good] + count > Hold) return false;
        Gift[good] = (int)count;
        return true;
    }

    // What is wanted at one end of the route, and what its ally at the other end sends there.
    internal int[] Wishes(uint to)
    {
        var demand = game.SeaDemand(to, this);
        uint from = to == Home ? Partner : Home;
        if (game.GetBuilding(from) is not { } giver || game.GetBuilding(to) is not { Inventory: { } store } taker) return demand;
        if (giver.Player == taker.Player)
        {
            // The other end sends it: as much as finds room here, after everything that is needed.
            if (game.RulesV74 && giver.IsOpenHarbour && giver.Inventory.Shared != 0)
                foreach (int good in Urgency)
                    if (game.Sends(giver.Inventory, (Good)good) && !store.Blocks((Good)good) && !game.Sends(store, (Good)good))
                        demand[good] += game.HarbourRoom(store, (Good)good, demand);
            return demand;
        }
        foreach (int good in Urgency)
        {
            int load = 0;
            foreach (var ship in game.Ships)
                if (ship.Gift[good] > load && ship.Owner == giver.Player && ship.Serves(from, to)) load = ship.Gift[good];
            if (load <= demand[good] || store.Blocks((Good)good)) continue;
            int most = demand[good];
            demand[good] = 0;
            demand[good] = Math.Max(most, Math.Min(load, game.HarbourRoom(store, (Good)good, demand)));
        }
        return demand;
    }

    // Alongside an ally: everything it was sent with goes ashore, and the ally gets a letter.
    void Deliver()
    {
        if (game.GetBuilding(House) is not { Inventory: { } store } || store.Player == Owner) return;
        if (!Auto)
        {
            // With men and boards for a new island on board it only calls.
            if (Equipping) return;
            Array.Clear(Plan);
            Announced = false;
        }
        if (Announced || Cargo.Sum() == 0) return;
        Announced = true;
        var ally = game.GetPlayer(store.Player);
        if (ally.IsAI || game.Online is { } online && online.Tick < online.ReplayUntil) return;
        ally.AddNotification(Notification.Type.NewStock, Position, 5,
            Enumerable.Range(0, Goods).SelectMany(good => Enumerable.Repeat((Good)good, Cargo[good])).ToArray());
    }

    // A quay has one berth. A ship without work does not block it for an ally: the guest sails
    // home, the ship of the house lies in the roads for a while and comes back by itself.
    void MakeWay()
    {
        if (Phase != ShipPhase.Docked || Lift >= 0 || Mend > 0 || game.GetBuilding(House) is not { Inventory: { } store }) return;
        bool guest = store.Player != Owner;
        if (!game.Ships.Exists(s => s != this && s.House == House && s.Phase == ShipPhase.Anchored && (guest || s.Owner != Owner)))
        {
            Stay = 0;
            return;
        }
        bool boarding = !guest && (Troops.Count < KnightsWanted || Settlers != SettlersWanted || Archers != ArchersWanted);
        if (++Stay < (boarding ? 120 : 30)) return;
        Stay = 0;
        if (guest)
        {
            var home = game.SeaPlaces.Where(p => p.Ship == 0 && game.OpenHarbour(p.House, Owner) && game.GetBuilding(p.House).Player == Owner &&
                game.Map.WatersAt(p.Water) == game.Map.WatersAt(Position)).OrderBy(p => game.Map.Distance(p.Water, Position)).ThenBy(p => p.House).ToList();
            if (home.Exists(p => Approach(p.House))) return;
        }
        uint roads = Roads(game.SeaPlaceOf(House));
        if (roads != None) Sail(roads, guest ? 0 : House);
    }
}
