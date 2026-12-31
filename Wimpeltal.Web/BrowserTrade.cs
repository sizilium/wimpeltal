using Microsoft.JSInterop;
using Wimpeltal.UI;

namespace Wimpeltal.Web;

public static partial class BrowserGame
{
    [JSInvokable]
    public static object MerchantView(int id) => view?.MerchantView(id);

    [JSInvokable]
    public static int[] MerchantDestination(int id, int seat) => view?.MerchantDestination(id, seat) ?? [];

    [JSInvokable]
    public static bool ChoosePartner(int id, int seat) => view?.ChoosePartner(id, seat) == true;

    [JSInvokable]
    public static string SendShipment(int id, int target, int position, int[] goods) =>
        view?.SendShipment(id, target, position, goods, false) ?? "Invalid";

    [JSInvokable]
    public static string RepeatShipment(int id, int target, int position, int[] goods) =>
        view?.SendShipment(id, target, position, goods, true) ?? "Invalid";

    [JSInvokable]
    public static string StopShipment(int id) => view?.StopShipment(id) ?? "Invalid";
}

internal sealed partial class BrowserView
{
    Building SelectedMerchant(int id)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.AccessRights != Viewer.Access.Player || ui.PopupBox?.Box != PopupBox.Type.BuildingStock ||
            ui.Game?.IsCoop != true || ui.Player?.SelectedObjectIndex != id ||
            ui.Game.Online?.Seat != ui.Player.Index) return null;
        var source = ui.Game.GetBuilding((uint)id);
        return ui.Game.ReadyMerchant(source) && source.Player == ui.Player.Index ? source : null;
    }

    internal object MerchantView(int id)
    {
        if (SelectedMerchant(id) is not { } source) return null;
        var game = source.Game;
        var targets = game.Buildings.Where(b => b.BuildingType == Building.Type.Merchant && b.Player != source.Player &&
                game.AreAllies(source.Player, b.Player) && game.ReadyMerchant(b))
            .Select(b => b.Player).Distinct().Order().Select(seat => new { seat }).ToArray();
        var trips = game.Caravans.Where(c => c.Source == source ||
                (c.Destination == source && (!c.Returning || c.Backhaul)))
            .Select(c => new
            {
                id = c.Id, own = c.Source == source, backhaul = c.Backhaul,
                seat = c.Source == source ? c.Recipient : c.Owner,
                target = c.Source == source ? c.Destination.Index : c.Source.Index,
                incoming = c.Backhaul ? c.Source == source : c.Source != source,
                returning = c.Returning && !c.Backhaul,
                goods = c.Delivered ? Array.Empty<int>() : c.Load.Select(g => (int)g).ToArray(),
                progress = (int)(100 * (c.Leg + c.Progress) / Math.Max(1, c.Path.Length - 1))
            }).ToArray();
        var stores = game.TradeOffer(source, out var stock, out var limit);
        var active = game.TradeOrderFor(source);
        // The one-off button may use the last planks. A standing order must
        // wait for additional stock if only the sawmill reserve remains.
        bool Shortage(Resource.Type good, int slot) =>
            active.State[slot] == TradeOrder.Waiting && (stock[(int)good] == 0 ||
                (active.Repeat && good == Resource.Type.Plank &&
                 stores.All(s => s.GetCountOf(good) == 0 || game.GetPlayer(source.Player).HasOnlyReservePlanks(s))));
        var order = active == null ? null : new
        {
            seat = active.Recipient, target = active.Destination.Index,
            repeat = active.Repeat, paused = active.Paused,
            shortage = active.Load.Where(Shortage).Any(),
            goods = active.Load.Select(g => (int)g).ToArray(),
            state = active.State.Select(s => (int)s).ToArray()
        };
        return new
        {
            targets, partner = source.TradePartner, trips, order, position = source.Position, planning = game.TeamPlanning, preorder = game.TradePreorder(source.Player),
            free = (game.TeamPlanning ? Game.DonkeysPerPost : 1) - trips.Count(t => t.own),
            limit,
            connected = !game.TeamPlanning || stores.Length > 0, stock
        };
    }

    internal int[] MerchantDestination(int id, int seat)
    {
        if (SelectedMerchant(id) is not { } source || seat < 0 ||
            source.Game.NearestMerchant(source, (uint)seat, out _) is not { } post) return [];
        return [(int)post.Index, (int)post.Position];
    }

    internal bool ChoosePartner(int id, int seat) =>
        SelectedMerchant(id) is { } source && seat >= 0 && source.TradePartner != seat &&
        source.Game.CanTradeWith(source, (uint)seat) && source.Game.Online.Queue(37, source.Index, source.Position, (uint)seat);

    internal string SendShipment(int id, int target, int position, int[] goods, bool repeat)
    {
        if (SelectedMerchant(id) is not { } source || target < 0 || position < 0 ||
            goods is not { Length: >= 1 and <= Caravan.Capacity } || goods.Any(g => g < 0))
            return "Invalid";
        return QueueShipment(source, [repeat ? 27u : 26u, source.Index, source.Position,
            (uint)target, (uint)position, .. goods.Select(g => (uint)g)]);
    }

    internal string StopShipment(int id) => SelectedMerchant(id) is { } source ?
        QueueShipment(source, [28, source.Index, source.Position]) : "Invalid";

    static string QueueShipment(Building source, uint[] cmd)
    {
        var game = source.Game;
        // Preview only. The relay can still order another expenditure before
        // this command. The same validation runs again on every client.
        var status = game.Trade(game.GetPlayer(source.Player), cmd, false);
        if (status == Game.TradeStatus.Sent && !game.Online.Queue(cmd)) return "Busy";
        return status.ToString();
    }
}
