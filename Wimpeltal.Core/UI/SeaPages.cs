using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.UI;

// The pages of harbour and yard, read by sea-pages.js. Orders go through Game.SeaOrder.
internal partial class PopupBox
{
    bool SeaOrders => interf.AccessRights == Viewer.Access.Player && interf.Game.TakesOrders(interf.Player) && interf.Game.SeafaringUnlocked;

    int[] SeaPage(Building house, int kind)
    {
        var game = interf.Game;
        if (game.SeaPlaceOf(house.Index) is not { } place)
        {
            interf.ClosePopup();
            return [];
        }
        int portrait = house.HasSerf ? PortraitNumber(BuildingPortrait(MapBuildingSerfSprite[kind], house)) : 0;
        int staff = house.HasSerf ? 2 : house.SerfRequested ? 1 : 0;
        if (place.Kind == Building.Type.Shipyard)
        {
            var ship = game.Ships.FirstOrDefault(s => !s.Built && s.House == house.Index);
            var (boards, steel) = ship?.Works?.Stock() ?? default;
            return [10, kind, portrait, staff, SeaOrders ? (int)house.Index : -1, game.ShipObstacle(interf.Player),
                (int)(ship?.Index ?? 0), ship == null ? 0 : ship.Works?.Work ?? 100,
                boards, ship?.Works?.Boards ?? 0, steel, ship?.Works?.Steel ?? 0, ship?.Works?.Priority == true ? 1 : 0,
                // A harbour that is still being built counts too: no advice to build one.
                game.SeaPlaces.Exists(p => game.OpenHarbour(p.House, interf.Player.Index) || p.Kind == Building.Type.Harbour &&
                    game.GetBuilding(p.House) is { IsBurning: false } own && own.Player == interf.Player.Index) ? 1 : 0,
                game.Ships.Count(s => s.Owner == interf.Player.Index && s.Built && s.Phase != ShipPhase.Sinking),
                game.Ships.Count(s => s.Owner == interf.Player.Index && !s.Built && s.Phase != ShipPhase.Sinking), game.ShipLimit(interf.Player),
                .. game.Ships.Where(s => s.Owner == interf.Player.Index && s.Built && s.Phase != ShipPhase.Sinking).Select(s => (int)s.Index)];
        }
        var store = house.HasInventory() ? house.Inventory : null;
        var data = new List<int> { 11, kind, portrait, staff, SeaOrders ? (int)house.Index : -1, 0, Game.HarbourSpace, Game.HarbourPile, 0, 0, 0, 0, 0 };
        // The knights who wait inside and defend the harbour, by rank.
        foreach (var knight in game.StoredKnights(house)) data[8 + (int)knight.SerfType - (int)Serf.Type.Knight0]++;
        for (int i = 0; i < Ship.Goods; i++)
        {
            if (!Inventory.CanBlock((Good)i)) continue;
            int count = (int)(store?.GetCountOf((Good)i) ?? 0);
            data[5] += count;
            // Accept, refuse or send, as in the castle. An older online match and a harbour still being built know no choice here.
            data.AddRange([i, count, place.Wanted[i], !game.RulesV74 || store == null ? -1 : store.Blocks((Good)i) ? 1 : store.Shares((Good)i) ? 2 : 0]);
        }
        // Knights and archers: ready, how many shall be, and whether the harbour takes or sends them.
        bool ferry = game.RulesV75 && store != null && house.IsDone;
        for (int men = 0; men < 2; men++)
            data.AddRange([Ship.Knights + men, store == null ? 0 : Math.Max(0, game.MenReady(house, men) - (men == 0 ? game.WatchOf(place) : 0)), place.Asked(men), !ferry ? -1 : place.SendsMen(men) ? 2 : 0]);
        // The watch: inside, and how many shall always stay.
        if (ferry && game.RulesV76) data.AddRange([Ship.Watch, game.MenReady(house, 0), game.WatchOf(place), 0]);
        return data.ToArray();
    }

    // Where the tile of the build menu lays down a ship: the nearest free yard, or why there is none.
    internal static string ShipChoice(Game game, Player player, uint position)
    {
        if (!game.SeafaringUnlocked) return "";
        int obstacle = game.ShipObstacle(player);
        if (obstacle != 0) return ",seafaring,ship:!" + obstacle;
        var yard = game.SeaPlaces.Where(p => game.YardFree(p) && game.GetBuilding(p.House).Player == player.Index)
            .OrderBy(p => game.Map.Distance(game.GetBuilding(p.House).Position, position)).ThenBy(p => p.House).First();
        return ",seafaring,ship:" + yard.House;
    }
}
