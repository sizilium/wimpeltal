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
                game.SeaPlaces.Exists(p => game.OpenHarbour(p.House, interf.Player.Index)) ? 1 : 0,
                game.Ships.Count(s => s.Owner == interf.Player.Index && s.Built && s.Phase != ShipPhase.Sinking),
                game.Ships.Count(s => s.Owner == interf.Player.Index && !s.Built && s.Phase != ShipPhase.Sinking), game.ShipLimit(interf.Player),
                .. game.Ships.Where(s => s.Owner == interf.Player.Index && s.Built && s.Phase != ShipPhase.Sinking).Select(s => (int)s.Index)];
        }
        var store = house.HasInventory() ? house.Inventory : null;
        var data = new List<int> { 11, kind, portrait, staff, SeaOrders ? (int)house.Index : -1, 0, Game.HarbourSpace, Game.HarbourPile };
        for (int i = 0; i < Ship.Goods; i++)
        {
            if (!Inventory.CanBlock((Good)i)) continue;
            int count = (int)(store?.GetCountOf((Good)i) ?? 0);
            data[5] += count;
            data.AddRange([i, count, place.Wanted[i]]);
        }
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
