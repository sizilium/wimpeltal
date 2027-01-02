using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using Microsoft.JSInterop;
using Wimpeltal.UI;
using Wimpeltal.Render;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("shipPins", Module)]
    internal static partial void ShipPins(string markers, bool reset);
}

public static partial class BrowserGame
{
    [JSInvokable] public static void SelectShip(uint id) => view?.SelectShip(id);
    [JSInvokable] public static string ShipTap(int x, int y, int mode, uint id) => view?.ShipTap(x, y, mode, id) ?? "";
    [JSInvokable] public static bool SeaAction(uint action, uint id, uint value, uint extra) => view?.SeaAction(action, id, value, extra) == true;
    [JSInvokable] public static string ShipInfo(uint id) => view?.ShipInfo(id) ?? "";
    [JSInvokable] public static bool PickShip(uint id) => view?.PickShip(id) == true;
    [JSInvokable] public static bool ShowShip(uint id) => view?.ShowShip(id) == true;
}

// Selecting and steering a ship by hand, in the manner of the trebuchet. The map owns
// all places and ways, ship-ui.js only the pending order.
internal sealed partial class BrowserView
{
    Interface SeaUI => gui.ActiveViewer.MainInterface is { Ingame: true, Player: not null, AccessRights: Viewer.Access.Player } ui &&
        ui.Game?.Map?.RenderMap != null && ui.Game.SeafaringUnlocked && ui.Game.TakesOrders(ui.Player) &&
        ui.GameInitBox?.Displayed != true ? ui : null;

    internal bool SeaAction(uint action, uint id, uint value, uint extra)
    {
        if (SeaUI is not { } ui) return false;
        if (action == 12) followShip = true;
        // The rule for one good at a harbour is the order that the castle and the warehouses know.
        if (action == 34)
            return ui.Game.RulesV74 && ui.Game.GetBuilding(id) is { IsOpenHarbour: true } harbour && harbour.Player == ui.Player.Index && value < 32 && extra <= 2 &&
                (ui.Game.Online?.Queue(34, harbour.Inventory.Index, value, extra) ?? ui.Game.SetGoodMode(harbour.Inventory, (Resource.Type)value, (int)extra));
        return ui.Game.Online is { } online ? online.Queue(40, action, id, value, extra) : ui.Game.SeaOrder(ui.Player, action, id, value, extra);
    }

    // From the page of a yard: go to this ship.
    internal bool ShowShip(uint id)
    {
        if (SeaUI is not { } ui || OwnShip(ui, id) is not { } ship) return false;
        ui.ClosePopup();
        ui.CenterCamera(ship.Position);
        return true;
    }

    // Jost speaks about this ship: select it where it is seen, without taking anything else out of the player's hands.
    internal bool PickShip(uint id) => selectedShip == 0 && selectedSiege == 0 && SeaUI is { IsBuildingRoad: false } ui && ui.PopupBox?.Displayed != true &&
        OwnShip(ui, id) is { } ship && ui.Viewport.IsMapPositionVisible(ship.Position);

    static Ship OwnShip(Interface ui, uint id) => ui.Game.Ships.Find(s => s.Index == id && s.Owner == ui.Player.Index && s.Built && s.Phase != ShipPhase.Sinking);

    // Head: id, phase, can stop, autopilot, lies at an own or allied quay, both ends of its route,
    // settlers aboard and wanted, harbours in reach, knights aboard, wanted and ashore, can found a
    // harbour, can be equipped for it (2: it is), is just doing so. Then a row for every good aboard, planned or on the quay.
    internal string ShipInfo(uint id)
    {
        if (SeaUI is not { } ui || ui.IsBuildingRoad || ui.PopupBox?.Displayed == true || OwnShip(ui, id) is not { } ship) return "";
        var game = ui.Game;
        bool docked = ship.Phase == ShipPhase.Docked && game.OpenHarbour(ship.House, ui.Player.Index);
        var store = docked ? game.GetBuilding(ship.House).Inventory : null;
        var text = new StringBuilder($"{id},{(int)ship.Phase},{(ship.CanStop ? 1 : 0)},{(ship.Auto && !ship.Unrouted ? 1 : 0)},{(docked ? 1 : 0)},{ship.Home},{ship.Partner},{ship.Settlers},{ship.SettlersWanted},{ShipHarbours(ui, ship).Count}");
        bool home = docked && store.Player == ui.Player.Index && !game.IsOutpost(ship.House);
        text.Append($",{ship.Troops.Count},{ship.KnightsWanted},{(docked && store.Player == ui.Player.Index ? ship.KnightsAshore(store) : 0)},{(ship.CanFound ? 1 : 0)},{(!home ? 0 : ship.Equipping ? 2 : 1)},{(ship.Supplying ? 1 : 0)}");
        // Steering by hand: at the helm, sails set, heading in 128 points; steps of damage, 1 while it is
        // being mended or 2 while boards or steel are missing at its own quay, and the nearest own harbour that could do it.
        text.Append($",{(ship.Helm ? 1 : 0)},{ship.Sails},{ship.Heading * 128 / Ship.Circle},{ship.Damage},{(ship.Damage > 0 && docked && store.Player == ui.Player.Index ? ship.Mend > 0 || ship.CanMend(store) ? 1 : 2 : 0)},{RepairHarbour(ui, ship)}");
        // Landing: 1 running up, 2 aground; men ashore; called back; has somebody to send and somebody to fight.
        text.Append($",{ship.Beaching},{ship.Party.Count},{(ship.Recall ? 1 : 0)},{(ship.Troops.Count + ship.Party.Count > 0 && !ship.Supplying && game.Buildings.Any(b => game.HostileHouse(b.Index, ship.Owner) != null) ? 1 : 0)}");
        // Archers aboard, wanted, and those on this island who could come along.
        text.Append($",{ship.Archers},{ship.ArchersWanted},{(docked && store.Player == ui.Player.Index ? ship.ArchersNear(game.GetBuilding(ship.House)).Count() : 0)}");
        // The quay it is sent to is taken. What the autopilot waits for: -1 nothing in particular, else up to three goods, each with 1 added, in base 64.
        var waits = ship.WaitsFor();
        text.Append($",{(ship.QuayTaken ? 1 : 0)},{(waits == null ? 0 : waits.Count == 0 ? -1 : waits.Take(3).Reverse().Aggregate(0, (sum, g) => sum * 64 + (int)g + 1))}");
        // Its route ends at the harbour of an ally: 1 with a load of its own choice, 2 without.
        bool gives = ship.Gives && game.GetBuilding(ship.Home) is { } from && from.Player == ui.Player.Index && from.HasInventory();
        text.Append($",{(!gives ? 0 : ship.Gift.Sum() > 0 ? 1 : 2)}");
        // An attack under way: 1 sailing there, 2 going ashore, 3 fighting, 4 coming back, and how far:
        // the fields still to sail, or how many of a hundred are where they should be.
        int men = ship.Troops.Count + ship.Party.Count;
        int stage = ship.Beaching == 2 && ship.MenAshore && ship.Recall ? 4 : ship.Beaching == 2 && ship.Assaults ? ship.Troops.Count > 0 ? 2 : 3 :
            ship.Beaching == 2 && ship.MenAshore ? 4 : ship.Assaults && ship.Shore != Ship.None ? 1 : 0;
        text.Append($",{stage},{(stage switch { 1 => (int)game.Map.Distance(ship.Position, ship.Shore), 2 => 100 * ship.Party.Count / Math.Max(1, men), 4 => 100 * ship.Troops.Count / Math.Max(1, men), _ => 0 })}");
        // What lies in the stores on the same roads comes to the quay when it is wanted.
        // An ally's quay gives nothing away by hand.
        var bank = gives ? game.GetBuilding(ship.Home).Inventory : store?.Player == ui.Player.Index ? store : null;
        var stores = bank != null && (home || gives) ? game.SupplyStores(game.GetFlag(bank.Flag), out _, out _, staffedOnly: true).Append(bank).Distinct().ToArray() : bank == null ? [] : [bank];
        for (int good = 0; good < Ship.Goods; good++)
        {
            if (!Inventory.CanBlock((Good)good)) continue;
            if (gives)
            {
                // The load of every voyage. What is not there yet can be promised too.
                if (ship.Cargo[good] + ship.Gift[good] > 0 || stores.Any(s => s.GetCountOf((Good)good) > 0))
                    text.Append($";{good},{ship.Cargo[good]},{ship.Gift[good]},{Ship.Hold - ship.Cargo[good]}");
                continue;
            }
            // Only what lies here is offered. Boards, stones and steel, without which nothing begins over there, come from inland.
            bool inland = (Good)good is Good.Plank or Good.Stone or Good.Steel || ship.Cargo[good] + ship.Plan[good] > 0;
            int quay = (int)Math.Min(99, inland ? stores.Sum(s => s.GetCountOf((Good)good)) : bank?.GetCountOf((Good)good) ?? 0);
            if (ship.Cargo[good] + ship.Plan[good] + quay > 0) text.Append($";{good},{ship.Cargo[good]},{ship.Plan[good]},{quay}");
        }
        return text.ToString();
    }

    static uint RepairHarbour(Interface ui, Ship ship) => ship.Damage == 0 ? 0 : ShipHarbours(ui, ship)
        .Where(p => ui.Game.GetBuilding(p.House) is var b && b.Player == ui.Player.Index)
        // The home island has boards and steel, a young harbour over the sea seldom.
        .OrderBy(p => ui.Game.IsOutpost(p.House)).ThenBy(p => p.Ship != 0 && p.Ship != ship.Index).ThenBy(p => ui.Game.Map.Distance(p.Water, ship.Position)).ThenBy(p => p.House).FirstOrDefault()?.House ?? 0;

    // Every harbour the ship may call at.
    static List<SeaPlace> ShipHarbours(Interface ui, Ship ship) => ui.Game.SeaPlaces.Where(p => p.Kind == Building.Type.Harbour &&
        ui.Game.OpenHarbour(p.House, ui.Player.Index) && ui.Game.Map.WatersAt(p.Water) == ui.Game.Map.WatersAt(ship.Position)).ToList();

    uint selectedShip, hoveredWater = Global.INVALID_MAPPOS;
    bool choosingHarbour;
    // Free coasts where the chosen ship could found a harbour, and the one picked.
    List<uint> landingSites = [];
    uint landingSite = Ship.None;
    // Houses of the enemy that men from the chosen ship could take.
    List<uint> raidGoals = [];
    string lastShipPins = "";
    readonly List<uint> shipTrail = [];

    internal void SelectShip(uint id)
    {
        selectedShip = id;
        shipTrail.Clear();
        choosingHarbour = false;
        landingSites = [];
        raidGoals = [];
        hoveredWater = Global.INVALID_MAPPOS;
        if (gui.ActiveViewer.MainInterface?.Viewport is { } viewport) viewport.SiegeSelected = id != 0 || selectedSiege != 0;
    }

    // The camera goes with a ship that is steered by hand, a little ahead of it, until somebody moves the map.
    bool followShip;
    double followed;
    // Before anything of this picture is laid out. In the middle of it the map would jump by a field for one picture.
    void FollowShip()
    {
        if (!followShip || selectedShip == 0 || gui.ActiveViewer.MainInterface is not { Ingame: true, Player: not null } ui || ui.Game != RoadGame ||
            ui.Game.Map?.RenderMap == null || OwnShip(ui, selectedShip) is not { } ship) return;
        AlignMap();
        double now = Environment.TickCount64 / 1000.0, step = Math.Min(.1, now - followed);
        followed = now;
        if (!ship.Helm) return;
        var (offset, heading, speed) = ship.Pose();
        var ahead = new Vector2(MathF.Cos(heading), .625f * MathF.Sin(heading)) * speed * 1.3f;
        var (x, y) = SiegePoint(ship.Position);
        float scale = 1 + Zoom * .5f;
        if (x == -10000) { gui.ActiveViewer.MainInterface.CenterCamera(ship.Position); return; }
        var way = new Vector2((x - 480) / scale, (y - 320) / scale) + offset * new Vector2(1, .625f) + ahead;
        float part = (float)(1 - Math.Exp(-2.6 * step));
        if (way.LengthSquared() > 1) gui.ActiveViewer.MainInterface.Viewport.ScrollMapByPixels(way.X * part, way.Y * part);
    }

    uint forecastAt;
    List<(int X, int Y)> forecast = [];
    bool forecastCrash;

    (int X, int Y) ShipPoint(Ship ship)
    {
        var (offset, _, _) = ship.Pose();
        return SiegePoint(ship.Position, offset: offset * new Vector2(1, .625f));
    }

    Ship ShipAt(Interface ui, int x, int y) => ShipAt(ui, x, y, s => s.Owner == ui.Player.Index);
    Ship ShipAt(Interface ui, int x, int y, Predicate<Ship> wanted)
    {
        float scale = 1 + Zoom * .5f;
        Ship best = null;
        int front = int.MinValue;
        foreach (var ship in ui.Game.Ships)
        {
            if (!ship.Built || ship.Phase == ShipPhase.Sinking || !wanted(ship)) continue;
            var (sx, sy) = ShipPoint(ship);
            var (_, heading, _) = ship.Pose();
            float dx = (x - sx) / scale, dy = (y - sy) / scale, wide = 16 + 34 * Math.Abs(MathF.Cos(heading)), deep = 8 + 20 * Math.Abs(MathF.Sin(heading));
            // The hull and, narrower, the sails above it.
            bool hit = Math.Abs(dx) < wide && dy > -14 - deep && dy < deep || Math.Abs(dx) < .7f * wide && dy > -76 && dy <= 0;
            if (hit && sy > front) { best = ship; front = sy; }
        }
        return best;
    }

    // 0 pick a ship, 1 plan a voyage, 2 choose the other end of its route, 4 a free coast for a harbour, 6 a landing, 15 pointing at the sea, -1 drop the plan.
    internal string ShipTap(int x, int y, int mode, uint id)
    {
        bool hover = mode == 15;
        if (!hover)
        {
            shipTrail.Clear();
            hoveredWater = Global.INVALID_MAPPOS;
            choosingHarbour = mode == 2;
            landingSite = Ship.None;
            if (mode != 4) landingSites = [];
            // The targets stay in view while the ship is on its way to one of them.
            if (mode != 6 && mode != -2) raidGoals = [];
            if (mode == -1)
            {
                coastTurn = 0;
                coastGoals.Clear();
            }
        }
        if (mode < 0 || SeaUI is not { } ui || ui.IsBuildingRoad || ui.PopupBox?.Displayed == true || ui.Game != RoadGame) return "";
        if (mode == 0) return ShipAt(ui, x, y) is { } found ? ShipInfo(found.Index) : "";
        if (OwnShip(ui, id) is not { } ship) return "";
        if (mode == 6) return RaidTap(ui, ship, x, y);
        if (x == -2) return NextCoast(ui, ship, mode);
        if (mode == 4) return LandingTap(ui, ship, x, y);
        var harbours = ShipHarbours(ui, ship);
        uint start = mode == 2 ? RouteStart(ui, ship, harbours) : 0;
        // With a single other harbour there is nothing to choose.
        if (x < 0) return start != 0 && harbours.Where(p => p.House != start).ToList() is [var only] ? $"{start},{only.House}" : "";
        var map = ui.Game.Map;
        float scale = 1 + Zoom * .5f;
        int px = (int)((x - 480) / scale + 480), py = (int)((y - 320) / scale + 320);
        uint tile = ui.Viewport.PickTile(px, py), hit = ui.Viewport.PickObject(px, py);
        if (hover && hoveredWater == tile) return "";
        hoveredWater = tile;
        // The house, its jetty and the berth all mean the harbour.
        uint house = map.HasBuilding(hit) ? map.GetObjectIndex(hit) : map.Quays.GetValueOrDefault(tile);
        var port = harbours.Find(p => p.House == house) ?? harbours.Where(p => map.Distance(p.Water, tile) <= 2 && (mode == 2 || ship.Phase != ShipPhase.Docked || ship.House != p.House)).MinBy(p => map.Distance(p.Water, tile));
        shipTrail.Clear();
        if (mode == 2) return port == null || start == 0 || start == port.House ? "" : $"{start},{port.House}";
        if (port != null)
        {
            if (ship.Phase == ShipPhase.Docked && ship.House == port.House || ship.FindWay(port.Water) is not { } there) return "";
            shipTrail.AddRange(there);
            return "h" + port.House;
        }
        // A tap beside deep water means the nearest place that carries the ship.
        uint goal = Ship.None;
        for (uint i = 0; i < 19 && goal == Ship.None; i++)
            if (map.PositionAddSpirally(tile, i) is var at && map.IsDeep(at)) goal = at;
        if (goal == Ship.None || ship.FindWay(goal) is not { Count: > 0 } way) return "";
        shipTrail.AddRange(way);
        return goal.ToString();
    }

    int coastTurn;
    // The harbours in the order of the first look. Under way the nearest one changes.
    readonly List<uint> coastGoals = [];
    uint coastStart;
    // On a small screen the far shore is out of sight: show one goal after the other, the
    // nearest first and islands without an own harbour before the others.
    string NextCoast(Interface ui, Ship ship, int mode)
    {
        var game = ui.Game;
        var map = game.Map;
        var harbours = ShipHarbours(ui, ship);
        if (mode == 4)
        {
            if (landingSites.Count == 0) LandingTap(ui, ship, -1, -1);
            var own = harbours.Select(h => map.IsleAt(game.GetBuilding(h.House).Position)).ToHashSet();
            var shores = landingSites.GroupBy(map.IsleAt).Select(g => g.MinBy(p => map.Distance(p, ship.Position)))
                .OrderBy(p => own.Contains(map.IsleAt(p))).ThenBy(p => map.Distance(p, ship.Position)).ToList();
            if (shores.Count == 0) return "";
            uint shore = shores[coastTurn++ % shores.Count];
            ui.CenterCamera(shore);
            shipTrail.Clear();
            uint berth = game.FoundingWater(shore, ui.Player);
            if (berth == Ship.None) return "";
            if (berth != ship.Position)
            {
                if (ship.FindWay(berth) is not { } way) return "";
                shipTrail.AddRange(way);
            }
            landingSite = shore;
            return "f" + shore;
        }
        if (coastGoals.Count == 0)
        {
            coastStart = mode == 2 ? RouteStart(ui, ship, harbours) : 0;
            coastGoals.AddRange(harbours.Where(p => p.House != coastStart).OrderBy(p => map.Distance(p.Water, ship.Position)).ThenBy(p => p.House).Select(p => p.House));
        }
        uint start = coastStart;
        SeaPlace goal = null;
        // A harbour may have burnt down since, and where the ship lies there is no voyage to make.
        for (int i = 0; i < coastGoals.Count && goal == null; i++)
        {
            uint next = coastGoals[coastTurn++ % coastGoals.Count];
            if (mode == 2 || ship.Phase != ShipPhase.Docked || ship.House != next) goal = harbours.Find(p => p.House == next);
        }
        if (goal == null || mode == 2 && start == 0) return "";
        ui.CenterCamera(goal.Water);
        shipTrail.Clear();
        if (mode == 2) return $"{start},{goal.House}";
        if (ship.FindWay(goal.Water) is not { } there) return "";
        shipTrail.AddRange(there);
        return "h" + goal.House;
    }

    // Negative: show every free coast and answer how many there are.
    string LandingTap(Interface ui, Ship ship, int x, int y)
    {
        var game = ui.Game;
        if (x < 0 || landingSites.Count == 0) landingSites = ship.CanFound ? game.FoundingSites(ship, 60) : [];
        if (x < 0) return landingSites.Count == 0 ? "" : landingSites.Count.ToString();
        float scale = 1 + Zoom * .5f;
        uint tile = ui.Viewport.PickTile((int)((x - 480) / scale + 480), (int)((y - 320) / scale + 320));
        uint site = game.FoundingWater(tile, ui.Player) != Ship.None ? tile :
            landingSites.Where(p => game.Map.Distance(p, tile) <= 4).OrderBy(p => game.Map.Distance(p, tile)).Cast<uint?>().FirstOrDefault() ?? Ship.None;
        uint berth = site == Ship.None ? site : game.FoundingWater(site, ui.Player);
        if (berth == Ship.None) return "";
        var way = berth == ship.Position ? [] : ship.FindWay(berth);
        if (way == null) return "";
        shipTrail.AddRange(way);
        landingSite = site;
        return "f" + site;
    }

    // -1: mark what can be attacked from the sea, -2: the next of them. The answer names the field for the order.
    string RaidTap(Interface ui, Ship ship, int x, int y)
    {
        var game = ui.Game;
        var map = game.Map;
        if (x < 0 && (x == -1 || raidGoals.Count == 0))
            raidGoals = game.LandingGoals(ship, 9);
        if (x == -2)
        {
            for (int i = 0; i < raidGoals.Count; i++)
            {
                uint next = raidGoals[coastTurn++ % raidGoals.Count];
                // Taken, burnt down or already on the way there.
                if (!map.HasBuilding(next) || map.GetObjectIndex(next) == ship.Foe && raidGoals.Count > 1 || !Reach(next)) continue;
                ui.CenterCamera(next);
                return "a" + next;
            }
            return "";
        }
        if (x < 0) return raidGoals.Count == 0 ? "" : raidGoals.Count.ToString();
        float scale = 1 + Zoom * .5f;
        int px = (int)((x - 480) / scale + 480), py = (int)((y - 320) / scale + 320);
        uint tile = ui.Viewport.PickTile(px, py), hit = ui.Viewport.PickObject(px, py);
        if (map.HasBuilding(hit)) tile = hit;
        // The sign above a house means the house.
        float closest = 20 * 20;
        foreach (uint goal in raidGoals)
        {
            var (gx, gy) = SiegePoint(goal);
            float dx = x - gx, dy = y - gy + 44 * scale;
            if (dx * dx + dy * dy >= closest) continue;
            closest = dx * dx + dy * dy;
            tile = goal;
        }
        return Reach(tile) ? "a" + tile : "";

        bool Reach(uint at) => game.PlanLanding(ship, at) is { } plan && (plan.Water == ship.Position || ship.FindWay(plan.Water) != null);
    }

    // The own harbour a new route begins at: where the ship lies, else the nearest.
    static uint RouteStart(Interface ui, Ship ship, List<SeaPlace> harbours)
    {
        var own = harbours.Where(p => ui.Game.GetBuilding(p.House).Player == ui.Player.Index).ToList();
        return own.Find(p => ship.Phase == ShipPhase.Docked && p.House == ship.House)?.House ??
            own.OrderBy(p => ui.Game.Map.Distance(p.Water, ship.Position)).ThenBy(p => p.House).FirstOrDefault()?.House ?? 0;
    }

    readonly GoalRing goalRing = new();
    bool restRing;

    // From the ship to a place on the screen, in pixels of the map.
    (Vector2 Way, float Heading, float Speed) Towards(Ship ship, int x, int y)
    {
        var (_, heading, speed) = ship.Pose();
        var (sx, sy) = ShipPoint(ship);
        return (new Vector2(x - sx, y - sy) / (1 + Zoom * .5f), heading, speed);
    }

    void UpdateShipPins(Interface ui, bool reset)
    {
        if ((reset || ui == null || ui.IsBuildingRoad || ui.PopupBox?.Displayed == true) && (selectedShip != 0 || reset)) SelectShip(0);
        string pins = "";
        if (selectedShip != 0 && ui?.Player != null && ui.Game == RoadGame && ui.Game.Map.RenderMap != null && OwnShip(ui, selectedShip) is { } ship)
        {
            var list = new StringBuilder();
            void Pin(char kind, uint at, int rise = 0, string tint = "")
            {
                var (x, y) = SiegePoint(at);
                if (x != -10000) list.Append($"{kind},{at},{x},{y - (int)(rise * (1 + Zoom * .5f))}{tint};");
            }
            if (ship.Helm && ship.Speed > 0)
            {
                // Where it comes to rest if the sails go down now.
                if (forecastAt != ui.Game.SeaClock / 3) { forecastAt = ui.Game.SeaClock / 3; forecast = ship.Forecast(out forecastCrash); }
                var map = ui.Game.Map;
                for (int i = 0; i < forecast.Count; i++)
                {
                    uint tile = Ship.TileAt(map, forecast[i].X, forecast[i].Y);
                    var (tx, ty) = Ship.PlaceOf(map, tile);
                    var (x, y) = SiegePoint(tile, offset: new Vector2(forecast[i].X - tx, (forecast[i].Y - ty) * .625f) / Ship.Unit);
                    char kind = i == forecast.Count - 1 ? forecastCrash ? 'X' : 'r' : forecastCrash ? 'x' : 'w';
                    if (x == -10000) continue;
                    bool faint = false;
                    if (i == forecast.Count - 1)
                    {
                        // A little more room before it comes back, so that it does not flicker.
                        var (to, heading, _) = Towards(ship, x, y);
                        faint = !(restRing = !GoalRing.Covers(to, heading, restRing ? 12 : 22));
                    }
                    list.Append($"{kind},{i},{x},{y}{(faint ? ",1" : "")};");
                }
            }
            bool plan = shipTrail.Count != 0;
            var way = plan ? shipTrail : ship.Route;
            for (int i = plan ? 1 : 2; i < way.Count - 1; i += 2) Pin('p', way[i]);
            // At a quay the goal is the berth, not the lane beside it.
            uint end = way.Count == 0 ? Ship.None : !plan && ship.Quay != Ship.None ? ship.Quay : way[^1];
            if (end != Ship.None && SiegePoint(end) is var (gx, gy) && gx != -10000)
            {
                var (to, heading, speed) = Towards(ship, gx, gy);
                // At the berth of a harbour the ring goes as soon as the ship swings in.
                bool seen = goalRing.Visible(ship.Index, end, plan, to, heading, speed, !plan && end == ship.Position, Environment.TickCount64 / 1000.0);
                list.Append($"t,{end},{gx},{gy}{(seen ? "" : ",1")};");
            }
            foreach (uint site in landingSites) if (site != landingSite) Pin('l', site, 6);
            uint goal = landingSite != Ship.None ? landingSite : ship.Landfall;
            if (goal != Ship.None) Pin('f', goal, 6);
            // The target of the landing stands out among the others.
            uint aim = ship.Foe != 0 && !ship.Recall ? ui.Game.HostileHouse(ship.Foe, ship.Owner)?.Position ?? Ship.None : Ship.None;
            foreach (uint house in raidGoals) if (house != aim) Pin('e', house, 44);
            if (aim != Ship.None) Pin('a', aim, 50);
            // The harbours stand out while a place is being chosen, the ends of a route always.
            foreach (var port in ShipHarbours(ui, ship))
                if (plan || choosingHarbour || ship.Auto && (port.House == ship.Home || port.House == ship.Partner))
                {
                    var house = RoadGame.GetBuilding(port.House);
                    var c = house.Player == ui.Player.Index ? null : PlayerInfo.PlayerColors[house.Player];
                    // The harbour of an ally wears the colour of that realm.
                    Pin('h', house.Position, 44, c == null ? "" : $",,rgb({c.Red} {c.Green} {c.Blue})");
                }
            pins = list.ToString();
        }
        if (reset || pins != lastShipPins) BrowserInterop.ShipPins(lastShipPins = pins, reset);
    }
}
