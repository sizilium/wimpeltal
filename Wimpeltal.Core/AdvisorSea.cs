using System;
using System.Collections.Generic;
using System.Linq;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// Jost on the coast: harbour, yard, first ship. Nothing here changes the simulation.
internal sealed partial class SettlementAdvisor
{
    internal static bool IsSeaHint(string key) => key.StartsWith("sea", StringComparison.Ordinal);

    void CheckSeafaring()
    {
        if (!game.SeafaringUnlocked || player.EmergencyProgramActive) return;
        var ships = game.Ships.Where(s => s.Owner == player.Index && s.Phase != ShipPhase.Sinking).ToList();
        if (game.IsFirstVoyage) GuideVoyage(ships);
        if (!Any(Works.Harbour))
        {
            if (!Basics || !CanExpand) { }
            else if (Coast(game, player, Works.Harbour, castle.Position) is { } place)
                Suggest("seaHarbour", place, 72, buildType: Works.Harbour);
            else if (TowardsTheSea() is { } hut) Suggest("seaCoast", hut, 71, buildType: Works.Hut);
            if (ships.Count == 0 && !Any(Works.Shipyard)) return;
        }
        foreach (var place in game.SeaPlaces)
            if (place is { Founded: true, Ship: 0 } && game.GetBuilding(place.House) is { IsBurning: false } begun && begun.Player == player.Index)
                Suggest("seaStranded", begun.Position, 90);
        // The yard may be ready first: it takes an order without a harbour too.
        var harbour = buildings.FirstOrDefault(b => b.BuildingType == Works.Harbour && b.IsDone);
        if (ships.Count == 0 && !Any(Works.Shipyard))
        {
            if (harbour != null && Coast(game, player, Works.Shipyard, harbour.Position) is { } place)
                Suggest("seaYard", place, 73, buildType: Works.Shipyard);
            return;
        }
        if (ships.Count == 0 && buildings.FirstOrDefault(b => b.BuildingType == Works.Shipyard && b.IsDone) is { } idle)
            Suggest("seaOrder", idle.Position, 74);
        foreach (var ship in ships)
        {
            if (ship.Damage > 0 && !ship.Helm) Suggest("seaBump", ship.Position, 92, subject: ship.Index);
            if (ship.Queueing) Suggest("seaQueue", ship.Position, 80, subject: ship.Index);
            if (Hunted(game, ship)) Suggest("seaTribock", ship.Position, 95, subject: ship.Index);
            else if (ReadyToLand(ship)) Suggest("seaLand", ship.Position, 77, subject: ship.Index);
            // Where boards are slow to arrive the last one is fitted in a few seconds: still said while the ship begins to slide.
            if (ship.Phase == ShipPhase.Launching && ship.Elapsed < Ship.LaunchTicks / 2 && game.GetBuilding(ship.House) is { } slip) Suggest("seaLaunch", slip.Position, 96);
            if (ship.Works is { } works && !ship.Built && game.GetBuilding(ship.House) is { IsDone: true } yard)
            {
                // Said shortly before, so that there is time to go and look.
                if (ship.Phase == ShipPhase.Building && works.Missing == 0 && works.Work >= 80) Suggest("seaLaunch", yard.Position, 96);
                else if (works.Steel > 0 && Stock(Good.Steel) == 0) Suggest("seaWaitSteel", yard.Position, 74);
                else if (works.Boards > 0 && Stock(Good.Plank) == 0) Suggest("seaWaitBoards", yard.Position, 74);
            }
            else if (harbour != null && ship.Built && ship.Auto && ship.Unrouted && ship.KnightsWanted == 0 && ship.Route.Count == 0 && ship.Plan.All(n => n == 0))
                Suggest("seaFirst", ship.Position, 78, subject: ship.Index);
            else if (ship is { Built: true, Auto: true, Unrouted: false } && Bare(ship) is { } shore)
                Suggest("seaBeyond", shore.Position, 76);
            else if (ship is { Built: true, Auto: true, Unrouted: false, Loaded: 0, Settlers: 0, Stay: > 180 } && Idle(ship))
                Suggest("seaEmpty", ship.Position, 58, subject: ship.Index);
        }
        if (harbour != null && !ships.Exists(s => s.Gives) && ships.Find(s => s is { Built: true, Helm: false, MenAshore: false } && AllyCoast(game, s)) is { } trader)
            Suggest("seaAlly", trader.Position, 60, subject: trader.Index);
        // Nobody fetches what lies on a full quay.
        foreach (var house in buildings)
            if (house.BuildingType == Works.Harbour && house.IsDone && house.Inventory is { } store &&
                Game.HarbourStock(store, out _) >= Game.HarbourSpace - 2 &&
                !ships.Any(s => s.Auto && !s.Unrouted && (s.Home == house.Index || s.Partner == house.Index)))
                Suggest("seaFull", house.Position, 62);
    }

    // The mission «The first voyage»: why one goes to sea, and what comes after each step.
    void GuideVoyage(List<Ship> ships)
    {
        if (buildings.Find(b => b.IsDone && game.IsVoyageHarbour(b)) is { } quay)
        {
            if (!buildings.Any(b => b.BuildingType == Works.Stonecutter && map.IsleAt(b.Position) == map.IsleAt(quay.Position)))
                Suggest("seaVoyageStone", quay.Position, 82);
        }
        else if (ships.Find(s => s.Built) is { } ship)
        {
            if (ship.Landfall == Ship.None && !ship.Landing && !ship.Equipping) Suggest("seaVoyageShip", ship.Position, 79, subject: ship.Index);
        }
        else if (ships.Count == 0 && !Any(Works.Harbour) && !Any(Works.Shipyard)) Suggest("seaVoyage", castle.Position, 75);
    }

    // An ally has a harbour that this ship can reach.
    static bool AllyCoast(Game game, Ship ship) => game.SeaPlaces.Exists(p => game.OpenHarbour(p.House, ship.Owner) &&
        game.GetBuilding(p.House).Player != ship.Owner && game.Map.WatersAt(p.Water) == game.Map.WatersAt(ship.Position));

    // A Tribock of the enemy aims at the ship.
    static bool Hunted(Game game, Ship ship) => game.Tribocks.Any(t => t.Prey == ship.Index && t.InSight(ship));

    // Knights wait on board of a ship that lies still without an order.
    static bool ReadyToLand(Ship ship) => ship is { Built: true, Helm: false, Beaching: 0, MenAshore: false, Phase: ShipPhase.Docked or ShipPhase.Anchored } &&
        ship.Troops.Count > 0 && ship.Crew.All(c => c.Aboard);

    // A harbour on another island with no house beside it yet.
    Building Bare(Ship ship) => new[] { ship.Home, ship.Partner }.Where(h => game.IsOutpost(h)).Select(game.GetBuilding)
        .FirstOrDefault(h => h is { IsBurning: false } && h.Player == player.Index && !buildings.Any(b => b != h && map.IsleAt(b.Position) == map.IsleAt(h.Position)));

    // Nothing is wanted on either shore: a ship without work.
    bool Idle(Ship ship) => game.GetBuilding(ship.Home) is { } home && game.GetBuilding(ship.Partner) != null &&
        new[] { home.Index, ship.Partner }.All(h => game.SeaPlaceOf(h) is { } place && place.Wanted.All(n => n == 0)) &&
        game.Fetchable(ship.Home, ship.Partner, ship) + game.Fetchable(ship.Partner, ship.Home, ship) == 0;

    // The nearest own plot where this house of the sea could stand.
    internal static uint? Coast(Game game, Player player, Works type, uint from)
    {
        var map = game.Map;
        uint? best = null;
        int nearest = int.MaxValue;
        foreach (uint at in map.Geometry)
            if (map.HasOwner(at) && map.GetOwner(at) == player.Index && map.Distance(from, at) is var far && far < nearest &&
                game.CanBuildBuilding(at, type, player)) (best, nearest) = (at, far);
        return best;
    }

    // No own coast yet: the guard hut that brings the border closest to open water.
    uint? TowardsTheSea()
    {
        if (!Affordable(Works.Hut) || planned[(int)Works.Hut] > posts.Count(p => p.BuildingType == Works.Hut)) return null;
        return Outpost(game, player, castle.Position);
    }

    internal static uint? Outpost(Game game, Player player, uint castle)
    {
        var map = game.Map;
        uint water = Ship.None;
        int nearest = int.MaxValue;
        foreach (uint at in map.Geometry)
            if (map.Distance(castle, at) is var far && far < nearest && map.IsDeep(at) && map.WatersAt(at) == map.LargestWaters)
                (water, nearest) = (at, far);
        if (water == Ship.None) return null;
        uint? best = null;
        foreach (uint at in map.Geometry)
            if (map.HasOwner(at) && map.GetOwner(at) == player.Index &&
                map.Distance(at, water) < map.Distance(best ?? castle, water) && game.CanBuildBuilding(at, Works.Hut, player)) best = at;
        return best;
    }

    // Is the reason for the sentence gone?
    internal static bool SeaHintDone(Game game, Player player, AdvisorHint hint)
    {
        bool Has(Works type) => game.SeaPlaces.Exists(p => p.Kind == type && game.GetBuilding(p.House) is { } b && b.Player == player.Index && !b.IsBurning);
        var house = game.GetBuildingAtPosition(hint.Position);
        var work = house == null ? null : game.Ships.Find(s => s.House == house.Index && !s.Built);
        // A hint about a ship is settled by this ship, not by another one.
        if (hint.Subject != 0 && !game.Ships.Exists(s => s.Index == hint.Subject && s.Owner == player.Index && s.Phase != ShipPhase.Sinking)) return true;
        bool Any(System.Predicate<Ship> still) => game.Ships.Exists(s => s.Owner == player.Index && (hint.Subject == 0 || s.Index == hint.Subject) && still(s));
        return hint.Key switch
        {
            "seaHarbour" => Has(Works.Harbour),
            "seaYard" => Has(Works.Shipyard),
            "seaOrder" => game.Ships.Exists(s => s.Owner == player.Index),
            "seaBeyond" => house == null || game.Buildings.Any(b => b.Index != 0 && b != house && b.Player == player.Index && !b.IsBurning && game.Map.IsleAt(b.Position) == game.Map.IsleAt(house.Position)),
            "seaCoast" or "seaSite" => !game.CanBuildBuilding(hint.Position, hint.BuildType, player),
            "seaLaunch" => work == null,
            "seaWaitBoards" => work?.Works is not { Boards: > 0 },
            "seaWaitSteel" => work?.Works is not { Steel: > 0 },
            "seaBump" => !Any(s => s.Damage > 0 && s.Phase != ShipPhase.Sinking),
            "seaFirst" => !Any(s => s.Built && s.Auto && s.Unrouted && s.KnightsWanted == 0),
            "seaVoyage" => Has(Works.Harbour) || Has(Works.Shipyard),
            "seaVoyageShip" => !Any(s => s.Built && !s.Equipping && !s.Landing && s.Landfall == Ship.None),
            "seaQueue" => !Any(s => s.Queueing),
            "seaAlly" => game.Ships.Exists(s => s.Owner == player.Index && s.Gives) || !Any(s => s.Built && AllyCoast(game, s)),
            "seaTribock" => !Any(s => Hunted(game, s)),
            "seaLand" => !Any(s => ReadyToLand(s)),
            "seaStranded" => game.Stranded(hint.Position, player.Index) == null,
            "seaEmpty" => !Any(s => s is { Built: true, Auto: true, Unrouted: false, Loaded: 0, Settlers: 0 }),
            "seaFull" => house?.Inventory is not { } store || Game.HarbourStock(store, out _) < Game.HarbourSpace - 6,
            _ => house == null || house.IsBurning
        };
    }
}
