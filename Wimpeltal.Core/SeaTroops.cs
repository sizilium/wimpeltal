using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Rule 75: knights and archers cross the sea like goods. Every harbour names how many shall stand
// ready in it, or sends its own away, and the ships on their routes take them along. Who goes first
// follows the choice of the military menu: the strong, the middle or the weak ones.
internal sealed partial class SeaPlace
{
    // Knights and archers that shall wait here, or SendOut.
    internal readonly int[] Garrison = new int[2];
    internal const int SendOut = 17;
    // A harbour is no barracks: at most six knights and three archers.
    internal static int MostMen(int kind) => kind == 0 ? 6 : 3;
    // How many of them are asked for.
    internal int Asked(int kind) => Garrison[kind] == SendOut ? 0 : Garrison[kind];
    // Rule 76: the knights who guard the harbour itself and never leave it for a post or a route.
    // Nothing set means a full watch. The harbours of the AI have none.
    internal const int FullWatch = 6;
    internal int? Watch;
    internal bool SendsMen(int kind) => Garrison[kind] == SendOut;
}

internal partial class Player
{
    // Archers have three ranks where knights have five.
    internal int ArcherPreference(int rank) => AttackPriority switch
    {
        AttackOrder.Strongest => -rank,
        AttackOrder.Middle => Math.Abs(rank - 1) * 5 + rank,
        _ => rank
    };
}

public partial class Game
{
    // What a harbour shall hold: kind 0 knights, 1 archers.
    internal bool SetGarrison(SeaPlace place, int kind, int count)
    {
        if (!RulesV75 || count != SeaPlace.SendOut && count > SeaPlace.MostMen(kind)) return false;
        place.Garrison[kind] = count == SeaPlace.SendOut || kind == 1 ? count : (count + 1) & ~1;
        return true;
    }

    internal int WatchOf(SeaPlace place) => !RulesV76 || GetBuilding(place.House) is not { } house || GetPlayer(house.Player).IsAI ? 0 : place.Watch ?? SeaPlace.FullWatch;

    internal bool SetWatch(SeaPlace place, int count)
    {
        if (!RulesV76 || count > SeaPlace.FullWatch) return false;
        place.Watch = count == SeaPlace.FullWatch ? null : count;
        return true;
    }

    // So many stay in the harbour: the watch, and those who are asked for on top of it.
    internal int Keep(SeaPlace place, int kind) => place.Asked(kind) + (kind == 0 ? WatchOf(place) : 0);

    // Does this store still give a knight to a post? The watch stays, unless the post stands empty.
    internal bool LetsKnightGo(Inventory store, Building post) => !RulesV76 || post.Deserted || SeaPlaceOf(store.Building) is not { } place ||
        WatchOf(place) is var watch && (watch == 0 || MenReady(GetBuilding(place.House), 0) > watch);

    // Knights whom the posts of this island are waiting for, without those who sit idle in its other stores:
    // a post that nobody can walk to must not draw one ship after the other.
    int PostsLack(Building harbour)
    {
        int isle = Map.IsleAt(harbour.Position);
        int lack = Buildings.Where(b => b.Player == harbour.Player && b.IsDone && !b.IsBurning && b.IsMilitary(false) && Map.IsleAt(b.Position) == isle).Sum(b => b.KnightsMissing);
        if (lack == 0) return 0;
        foreach (var store in Inventories)
            if (store.Player == harbour.Player && store != harbour.Inventory && GetBuilding(store.Building) is { IsBurning: false } b && Map.IsleAt(b.Position) == isle)
                lack -= Math.Max(0, UnassignedKnights(harbour.Player).Count(k => k.IdleInStockInventoryIndex == store.Index) - (SeaPlaceOf(b.Index) is { } quay ? Keep(quay, 0) : 0));
        return Math.Max(0, lack);
    }

    internal int MenReady(Building harbour, int kind) => harbour?.Inventory == null ? 0 :
        kind == 0 ? StoredKnights(harbour).Count() : harbour.AllArchers.Count(a => a.Boat == 0);

    // Knights who may leave by ship, in their order: those on the quay beyond what stays here, then those
    // whom the other stores of this island can spare. The castle's own guard comes first.
    internal List<Serf> KnightsFor(Building harbour, int keep, bool fromLand)
    {
        var lord = GetPlayer(harbour.Player);
        var store = harbour.Inventory;
        var idle = UnassignedKnights(harbour.Player).OrderBy(k => lord.AttackPreference(k.SerfType)).ThenBy(k => k.Index).ToList();
        var here = idle.Where(k => k.IdleInStockInventoryIndex == store.Index).ToList();
        var ready = here.Take(Math.Max(0, here.Count - keep)).ToList();
        if (!fromLand || GetFlag(store.Flag) is not { } bank) return ready;
        var near = new HashSet<uint>();
        int lack = 0;
        foreach (var other in SupplyStores(bank, out _, out _, staffedOnly: true))
        {
            if (other == store || SeaPlaceOf(other.Building) is { } quay && Keep(quay, 0) > 0) continue;
            near.Add(other.Index);
            if (GetBuilding(other.Building)?.BuildingType == Building.Type.Castle)
                lack = Math.Max(0, (int)lord.CastleKnightsWanted - (int)lord.CastleKnights);
        }
        var inland = idle.Where(k => near.Contains(k.IdleInStockInventoryIndex)).ToList();
        ready.AddRange(inland.Take(Math.Max(0, inland.Count - lack)));
        // Of two alike the one who is here already.
        return ready.OrderBy(k => lord.AttackPreference(k.SerfType)).ThenBy(k => k.IdleInStockInventoryIndex != store.Index).ThenBy(k => k.Index).ToList();
    }

    internal int ComingKnights(Building harbour) => knights[harbour.Player].Count(k => k.Joins(harbour.FlagIndex));

    // One knight from the land sets out for the harbour.
    internal bool CallKnight(Building harbour, Serf knight)
    {
        if (GetInventory(knight.IdleInStockInventoryIndex) is not { } store || store == harbour.Inventory || !store.CallOutSerf(knight)) return false;
        knight.GoOutFromInventory(store.Index, harbour.FlagIndex, -2);
        store.OfferNextKnight(knight.SerfType);
        return true;
    }

    // The castle's reserve when it stands on the island of this harbour.
    Player ReserveNear(Building harbour) => StandingCastle(GetPlayer(harbour.Player)) is { IsDone: true } castle &&
        Map.IsleAt(castle.Position) == Map.IsleAt(harbour.Position) ? GetPlayer(harbour.Player) : null;

    // Archers of inland posts can be spared. Those at the border stay.
    List<Bowman> InlandArchers(Building harbour)
    {
        var lord = GetPlayer(harbour.Player);
        int isle = Map.IsleAt(harbour.Position);
        return Buildings.Where(b => b.Player == harbour.Player && !b.IsBurning && b.AllArchers.Count != 0 && b.IsMilitary(false) && b.GarrisonZone == 0 &&
                Map.IsleAt(b.Position) == isle).SelectMany(b => b.AllArchers).Where(a => a.CanLeaveWatch)
            .OrderBy(a => lord.ArcherPreference(a.Rank)).ThenBy(a => Map.Distance(a.Home.Position, harbour.Position)).ThenBy(a => a.Home.Index).ToList();
    }

    internal int ArchersToSpare(SeaPlace place)
    {
        var harbour = GetBuilding(place.House);
        int here = MenReady(harbour, 1) - Keep(place, 1);
        return Math.Max(0, place.SendsMen(1) && !RulesV76 ? here : here + (ReserveNear(harbour)?.BowReserveCount ?? 0) + InlandArchers(harbour).Count);
    }

    // So many are still missing in this harbour itself. They come before the other end of a route.
    internal int MenShort(SeaPlace place, int kind)
    {
        var harbour = GetBuilding(place.House);
        return Math.Max(0, Keep(place, kind) - MenReady(harbour, kind) - (kind == 0 ? ComingKnights(harbour) : 0));
    }

    // One more archer sets out for the harbour: from the reserve of the castle, otherwise from an inland post.
    internal bool CallArcher(Building harbour)
    {
        if (harbour.AllArchers.Count >= Building.MaxBowmen) return false;
        if (ReserveNear(harbour) is { HasArmedReserve: true } lord)
        {
            var castle = StandingCastle(lord);
            harbour.TakeIn(lord.DrawReserve(byChoice: true)).LandAt(castle.Position, Map.MoveDownRight(castle.Position), 0);
            return true;
        }
        if (InlandArchers(harbour).FirstOrDefault() is not { } bow) return false;
        harbour.TakeOver(bow).LandAt(bow.Home.Position, Map.MoveDownRight(bow.Home.Position), 0);
        return true;
    }

    // Once in two seconds every harbour looks after its men: it fills up from the land, and sends
    // archers on to the posts of its island, the rest to the castle.
    void UpdateGarrisons()
    {
        if (!RulesV75) return;
        foreach (var place in SeaPlaces)
        {
            if (place.Kind != Building.Type.Harbour || GetBuilding(place.House) is not { IsOpenHarbour: true, Inventory: not null } harbour ||
                (GameTime + place.House) % 2 != 0) continue;
            if (Keep(place, 0) > 0 && MenReady(harbour, 0) + ComingKnights(harbour) < Keep(place, 0) &&
                KnightsFor(harbour, int.MaxValue, true).FirstOrDefault() is { } knight) CallKnight(harbour, knight);
            if (Keep(place, 1) > 0 && MenReady(harbour, 1) < Keep(place, 1)) CallArcher(harbour);
            SendKnightsOn(place, harbour);
            if (harbour.AllArchers.Count == 0 || place.SendsMen(1)) continue;
            var bow = harbour.AllArchers.Where(a => a.CanLeaveWatch).OrderByDescending(a => a.Rank).FirstOrDefault();
            if (bow == null) continue;
            // Whoever was called for the harbour or for a ship at its quay is not sent away again.
            int due = 0;
            foreach (var ship in Ships)
                if (ship.Built && ship.Owner == harbour.Player && ship.House == harbour.Index && ship.Phase == ShipPhase.Docked) due += Math.Max(0, ship.ArchersWanted - ship.Archers);
            var lord = ReserveNear(harbour);
            bool spare = MenReady(harbour, 1) > Keep(place, 1) + due;
            if (!spare && (due > 0 || lord != null)) continue;
            var post = PostForArcher(harbour, inland: spare);
            if (post == null && spare && lord != null) post = StandingCastle(lord);
            if (post != null && post.AllArchers.Count < Building.MaxBowmen)
                post.TakeOver(bow).LandAt(harbour.Position, Map.MoveDownRight(harbour.Position), 0);
        }
    }

    // More knights than a harbour holds go on to the castle, otherwise to a warehouse of this island.
    // Without either they stay. Nobody is sent away from a ship that is taking men aboard.
    void SendKnightsOn(SeaPlace place, Building harbour)
    {
        if (place.SendsMen(0) || MenReady(harbour, 0) <= Math.Max(SeaPlace.MostMen(0), Keep(place, 0)) || GetFlag(harbour.FlagIndex) is not { } bank) return;
        foreach (var ship in Ships)
            if (ship.Built && ship.Owner == harbour.Player && ship.House == harbour.Index && ship.Phase == ShipPhase.Docked && ship.KnightsWanted > ship.Troops.Count) return;
        var house = SupplyStores(bank, out _, out _, staffedOnly: true).Select(s => GetBuilding(s.Building))
            .Where(b => b is { BuildingType: not Building.Type.Harbour }).OrderBy(b => b.BuildingType != Building.Type.Castle).ThenBy(b => b.Index).FirstOrDefault();
        if (house != null && StoredKnights(harbour).OrderBy(k => k.Index).FirstOrDefault() is { } knight) CallKnight(house, knight);
    }

    // The nearest gallery of this island with a free seat. The castle fills its own from its reserve.
    Building PostForArcher(Building harbour, bool inland)
    {
        int isle = Map.IsleAt(harbour.Position);
        return Buildings.Where(b => b.Player == harbour.Player && b.BuildingType != Building.Type.Castle && b.SeatFree && (inland || b.GarrisonZone > 0) && Map.IsleAt(b.Position) == isle)
            .OrderBy(b => Map.Distance(b.Position, harbour.Position)).ThenBy(b => b.Index).FirstOrDefault();
    }

    // How many men the harbour `to` is to get from the harbour `from`, without those on other ships.
    internal int MenWanted(SeaPlace from, SeaPlace to, int kind, Ship asking)
    {
        int keep = Keep(to, kind);
        if (to.SendsMen(kind) && keep == 0) return 0;
        // Rule 76: whoever is in the house goes in any case. From the land come as many as the other harbour asks for.
        int sent = !from.SendsMen(kind) || to.SendsMen(kind) ? 0 : !RulesV76 ? Ship.Hold : Math.Max(0, MenReady(GetBuilding(from.House), kind) - Keep(from, kind)) +
            (asking?.House != from.House || asking.Phase != ShipPhase.Docked ? 0 : kind == 0 ? asking.Troops.Count : asking.Archers);
        if (sent == Ship.Hold) return sent;
        return Math.Max(sent, MenLacking(to, kind, asking));
    }

    // How many men the harbour still lacks, without those who are on other ships to it.
    internal int MenLacking(SeaPlace to, int kind, Ship asking)
    {
        int keep = Keep(to, kind);
        var harbour = GetBuilding(to.House);
        // The posts over there are manned from the harbour, so what they lack comes along.
        if (RulesV76 && kind == 0 && !to.SendsMen(0) && !GetPlayer(harbour.Player).IsAI && LacksPeople(to.House)) keep += PostsLack(harbour);
        if (keep == 0) return 0;
        int ready = MenReady(harbour, kind) + (kind == 0 ? ComingKnights(harbour) : 0);
        foreach (var ship in Ships)
            if (ship != asking && ship.Built && ship.Owner == harbour.Player && ship.Auto && ship.House == to.House)
                ready += kind == 0 ? ship.Troops.Count : ship.Archers;
        return Math.Max(0, keep - ready);
    }

    internal int MenToSpare(SeaPlace place, int kind) => kind == 1 ? ArchersToSpare(place) :
        Math.Max(0, KnightsFor(GetBuilding(place.House), Keep(place, 0), RulesV76 || !place.SendsMen(0)).Count - MenShort(place, 0));
}

internal partial class Building
{
    // A finished post without a knight, and nobody on his way.
    internal bool Deserted => IsMilitary(false) && state.Stock[0].Available + state.Stock[0].Requested == 0;
    internal int KnightsMissing => Math.Max(0, (int)OccupantsAt((Game.GetPlayer(Player).GetKnightOccupation(state.ThreatLevel) >> 4) & 0xf) - (int)(state.Stock[0].Available + state.Stock[0].Requested));
    uint OccupantsAt(uint level) => BuildingType switch
    {
        Type.Hut => HutOccupantsFromLevel[level],
        Type.Tower => TowerOccupantsFromLevel[level],
        Type.Fortress => FortressOccupantsFromLevel[level],
        _ => 0
    };

    // Those who cross the sea belong to a harbour or wait to be taken into the reserve, beside the seats of a gallery.
    internal const int MaxBowmen = 24;
    internal bool SeatFree => BowCapacity > TrainedArchers && BowGuardEnabled && ignition == 0 && bowWorker == 0 && BowTrainingSeconds <= 0 && !IsBurning;

    internal Bowman TakeIn(BowKit kit)
    {
        var bow = new Bowman(Game, this, kit);
        (archers ??= new(MaxBowSeats)).Add(bow);
        return bow;
    }

    // He changes his home and keeps rank and quiver.
    internal Bowman TakeOver(Bowman bow)
    {
        bow.Home.archers.Remove(bow);
        return TakeIn(bow.Kit);
    }

    // The harbour falls while its archers are at sea: the other end of their route takes them in.
    void RehomeArchersAtSea()
    {
        if (!Game.RulesV75 || archers == null) return;
        foreach (var bow in archers.Where(a => a.Aboard).ToList())
            if (Game.Ships.Find(s => s.Index == bow.Boat) is { } ship && Game.GetBuilding(ship.Home == Index ? ship.Partner : ship.Home) is { Inventory: not null } other &&
                other != this && other.Player == Player && !other.IsBurning && other.AllArchers.Count < MaxBowmen)
                other.TakeOver(bow).StayAboard(bow);
    }
}

internal sealed partial class Ship
{
    const int MostMen = 8;
    bool Ferries => game.RulesV75 && Auto && !Unrouted && (House == Home || House == Partner) &&
        game.OpenHarbour(Home, Owner) && game.OpenHarbour(Partner, Owner) &&
        game.GetBuilding(Home).Player == Owner && game.GetBuilding(Partner).Player == Owner;

    // Everybody aboard who is not wanted on the other side goes ashore here. Places for a few goods remain.
    void PlanMen(uint other)
    {
        if (!Ferries) return;
        SeaPlace here = game.SeaPlaceOf(House), there = game.SeaPlaceOf(other);
        KnightsWanted = Math.Min(MostMen, game.MenWanted(here, there, 0, this));
        if (game.MenShort(here, 0) is > 0 and var lack) KnightsWanted = Math.Min(KnightsWanted, Math.Max(0, Troops.Count - lack));
        if (KnightsWanted > Troops.Count) KnightsWanted = Math.Min(KnightsWanted, Troops.Count + game.MenToSpare(here, 0) + ComingAboard(here));
        ArchersWanted = Math.Min(MostMen - KnightsWanted, game.MenWanted(here, there, 1, this));
        if (game.MenShort(here, 1) is > 0 and var few) ArchersWanted = Math.Min(ArchersWanted, Math.Max(0, Archers - few));
        if (ArchersWanted > Archers) ArchersWanted = Math.Min(ArchersWanted, Archers + game.ArchersToSpare(here));
    }

    // Those on their way to the quay who are not meant to stay there.
    int ComingAboard(SeaPlace here)
    {
        var harbour = game.GetBuilding(here.House);
        return Math.Max(0, game.ComingKnights(harbour) - Math.Max(0, game.Keep(here, 0) - game.MenReady(harbour, 0)));
    }

    bool MenMissing => Ferries && (Troops.Count != KnightsWanted || Archers != ArchersWanted || Archers > 0 && Crew.Any(a => !a.Aboard));

    int MenToFetch(uint other)
    {
        if (!Ferries) return 0;
        SeaPlace here = game.SeaPlaceOf(House), there = game.SeaPlaceOf(other);
        int men = 0;
        for (int kind = 0; kind < 2; kind++)
            if (game.MenWanted(there, here, kind, this) is > 0 and var wanted) men += Math.Min(wanted, game.MenToSpare(there, kind));
        return men;
    }

    // Rule 75: the next knight by the choice of the military menu, from the quay or from the land.
    void BoardKnight(Inventory store, int missing)
    {
        var harbour = game.GetBuilding(House);
        var place = game.SeaPlaceOf(House);
        bool route = Auto && !Unrouted;
        // Those already on their way have their places.
        int coming = ComingAboard(place);
        var next = game.KnightsFor(harbour, route ? game.Keep(place, 0) : 0, !route || game.RulesV76 || !place.SendsMen(0));
        if (game.RulesV76 && route && place.SendsMen(0))
        {
            // Everyone on the quay goes. From the land only those follow whom the other harbour still lacks,
            // otherwise the castle would empty itself over the sea.
            var quay = next.Where(k => k.IdleInStockInventoryIndex == store.Index).ToList();
            int lack = game.SeaPlaceOf(House == Home ? Partner : Home) is { } there ? game.MenLacking(there, 0, this) : 0;
            next = quay.Concat(next.Where(k => k.IdleInStockInventoryIndex != store.Index).Take(Math.Max(0, lack - Troops.Count - coming - quay.Count))).ToList();
            coming = 0;
        }
        next = next.Take(missing - coming).ToList();
        if (next.Find(k => k.IdleInStockInventoryIndex == store.Index) is { } knight)
        {
            store.CallInternal(knight);
            knight.Board();
            Troops.Add(knight.Index);
            store.OfferNextKnight(knight.SerfType);
        }
        else
            foreach (var k in next)
                if (game.CallKnight(harbour, k)) break;
    }

    // Archers come aboard from the quay, and on a route others follow from the land.
    // Whoever goes ashore on another island than his own stays there.
    void BoardArcher(Building harbour)
    {
        uint gate = game.Map.MoveDownRight(harbour.Position);
        var lord = game.GetPlayer(Owner);
        bool route = Auto && !Unrouted;
        if (Archers > ArchersWanted)
        {
            var away = Crew.OrderBy(a => a.Aboard).ThenBy(a => lord.ArcherPreference(a.Rank)).First();
            bool inside = away.Aboard;
            if (inside && !away.LivesOn(gate) && harbour.AllArchers.Count < Building.MaxBowmen) away = harbour.TakeOver(away);
            else if (inside && !away.LivesOn(gate)) return;
            away.Boat = 0;
            if (inside) away.LandAt(gate, gate, 0);
        }
        else if (Archers < ArchersWanted && Free > 0)
        {
            var place = game.SeaPlaceOf(House);
            var quay = harbour.AllArchers.Where(a => a.CanLeaveWatch).ToList();
            var next = route ? quay.Count > game.Keep(place, 1) || place.SendsMen(1) ? quay : [] : quay.Concat(ArchersNear(harbour)).ToList();
            if (next.OrderBy(a => lord.ArcherPreference(a.Rank)).ThenBy(a => game.Map.Distance(a.Home.Position, gate)).ThenBy(a => a.Home.Index).FirstOrDefault() is { } bow) bow.GoToSea(this);
            else if (route && (game.RulesV76 || !place.SendsMen(1)) && game.MenReady(harbour, 1) < game.Keep(place, 1) + ArchersWanted - Archers) game.CallArcher(harbour);
        }
        CountArchers();
    }
}
