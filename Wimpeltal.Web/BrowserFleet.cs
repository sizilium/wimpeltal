using System.Linq;
using Microsoft.JSInterop;

namespace Wimpeltal.Web;

public static partial class BrowserGame
{
    [JSInvokable] public static string Fleet() => view?.Fleet() ?? "";
    [JSInvokable] public static bool ShowWagon(uint id) => view?.ShowWagon(id) == true;
}

// What the two buttons beside the toolbar leaf through: "s3,s8,t2".
internal sealed partial class BrowserView
{
    internal string Fleet() => string.Join(",", (SeaUI is { IsBuildingRoad: false } sea
            ? sea.Game.Ships.Where(s => OwnShip(sea, s.Index) != null).Select(s => "s" + s.Index) : [])
        .Concat(SiegeUI is { IsBuildingRoad: false } siege
            ? siege.Game.Tribocks.Where(t => t.Owner == siege.Player.Index && t.Built && !t.Burning).Select(t => "t" + t.Index) : []));

    internal bool ShowWagon(uint id)
    {
        if (SiegeUI is not { IsBuildingRoad: false } ui || ui.Game.Tribocks.Find(t => t.Index == id && t.Owner == ui.Player.Index && t.Built) is not { } wagon) return false;
        ui.ClosePopup();
        ui.CenterCamera(wagon.Position);
        return true;
    }
}
