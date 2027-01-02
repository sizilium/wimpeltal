using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;
using Wimpeltal.UI;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("mapCamera", Module)]
    internal static partial void MapCamera(bool visible, float x, float y, float width, float height);

    [JSImport("mapSiege", Module)]
    internal static partial void MapSiege([JSMarshalAs<JSType.MemoryView>] Span<byte> markers);

    [JSImport("mapBlink", Module)]
    internal static partial void MapBlink(float u, float v, bool alarm, bool once);

    [JSImport("mapOverview", Module)]
    internal static partial void MapOverview(int columns, int rows,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> cells, bool island);
}

internal sealed partial class BrowserView
{
    byte[] overview = [];
    uint overviewCenter;
    long nextOverviewUpdate;
    Map overviewMap;
    long overviewStart;
    int overviewRow;
    bool overviewChanged;
    long nextMarkerUpdate;
    float[] siegeMarkers = [];
    int markerLength;
    (bool Visible, float X, float Y, float W, float H) lastCamera;

    static Building LetterBuilding(Game game, uint position) =>
        game.GetBuildingAtPosition(position) ?? game.GetFlagAtPosition(position)?.Building;

    // The mini-map and the letter on the world point to the same building,
    // even for a notification sent from its flag.
    static void Blink(Interface ui, Notification letter, bool once = false)
    {
        if (!letter.HasLocation || ui.Game?.Map is not { } map || letter.Position >= map.TileCount) return;
        // A taunt about a lost post or incoming counterattack shares the
        // alert's tile. A second, yellow ring would erase the red warning.
        bool hostileLetter = letter.NotificationType == Notification.Type.RivalLetter &&
            RivalLetters.AccompaniesAlarm(ui.Game.GetPlayer(letter.Data).StrategyFace);
        if (hostileLetter && !once) return;
        var target = letter.AttackedTribock(ui.Game, ui.Player.Index)?.Footprint ?? LetterBuilding(ui.Game, letter.Position)?.Position ?? letter.Position;
        var (x, y) = OverviewSpot(map, target, OverviewOrigin(ui));
        BrowserInterop.MapBlink(x / map.Columns, y / map.Rows, hostileLetter || letter.NotificationType is
            Notification.Type.UnderAttack or Notification.Type.UnderSiege or Notification.Type.TribockUnderAttack or
            Notification.Type.LoseFight or Notification.Type.LostLand or Notification.Type.LostLandWithFire or Notification.Type.TradeLost, once);
    }

    static uint OverviewOrigin(Interface ui)
    {
        var map = ui.Game.Map;
        // An island is shown as it lies in its sea, never turned around a castle.
        if (map.Island) return map.PicturePosition(50, 50);
        return ui.Player is { HasCastle: true } player && player.HomePosition < map.TileCount
            ? player.HomePosition : map.Position(map.Columns / 2, map.Rows / 2);
    }

    // Invert OverviewPosition relative to the same anchor. Wrap the row
    // before applying the half-column offset at the top/bottom seam.
    static (float X, float Y) OverviewSpot(Map map, uint position, uint origin)
    {
        int rows = (int)map.Rows, columns = (int)map.Columns;
        int dy = (int)map.PositionRow(position) - (int)map.PositionRow(origin);
        int dx = (int)map.PositionColumn(position) - (int)map.PositionColumn(origin);
        float y = (dy + rows + rows / 2) % rows;
        return ((dx + columns / 2 - (y - rows / 2) * .5f + 2 * columns) % columns, y);
    }

    void UpdateOverview(Interface ui)
    {
        if (ui?.Ingame == true && ui.Player is { MessageArrived: null } reader)
        {
            BrowserInterop.MapBlink(-1, -1, false, false);
            reader.MessageArrived = letter => Blink(ui, letter);
        }
        if (ui?.Ingame != true || ui.Player == null || ui.PanelBar?.MiniMapVisible != true)
        {
            if (lastCamera.Visible) BrowserInterop.MapCamera(false, 0, 0, 0, 0);
            lastCamera = default;
            overviewMap = null;
            return;
        }
        var map = ui.Game.Map;
        var origin = OverviewOrigin(ui);
        if (!lastCamera.Visible || overviewCenter != origin) nextOverviewUpdate = nextMarkerUpdate = 0;
        overviewCenter = origin;
        RefreshOverview(ui);
        RefreshSiegeMarkers(ui.Game);
        var center = map.RenderMap.GetCenteredPosition();
        float zoom = map.RenderMap.ZoomFactor;
        var (x, y) = OverviewSpot(map, center, origin);
        // Portrait and wide landscape crop opposite sides of the virtual
        // screen symmetrically. The camera centre stays fixed on rotation.
        var next = (Visible: true, X: x, Y: y,
            W: (VirtualScreen.Size.Width - 2 * CropX) / zoom / RenderMap.TILE_WIDTH,
            H: (VirtualScreen.Size.Height - 2 * CropY) / zoom / RenderMap.TILE_HEIGHT);
        if (next == lastCamera) return;
        lastCamera = next;
        BrowserInterop.MapCamera(true, x, y, next.W, next.H);
    }

    // Independent of terrain sampling and camera motion. Follow the same rounded
    // turns as the world, but without lifting a marker uphill on the flat map.
    void RefreshSiegeMarkers(Game game)
    {
        if (game.Tribocks.Count + game.Ships.Count == 0 && markerLength == 0) return;
        long now = Environment.TickCount64;
        if (now < nextMarkerUpdate) return;
        nextMarkerUpdate = now + 80;
        int required = (game.Tribocks.Count + game.Ships.Count) * 3;
        if (siegeMarkers.Length < required) Array.Resize(ref siegeMarkers, required);
        int i = 0;
        bool changed = false;
        foreach (var wagon in game.Tribocks)
        {
            if (wagon.Burning || !wagon.Built) continue;
            var (x, y) = OverviewSpot(game.Map, wagon.Position, overviewCenter);
            if (wagon.Phase == SiegePhase.Moving)
            {
                var delta = wagon.DrivePose(flat: true).Offset;
                x += delta.X / RenderMap.TILE_WIDTH;
                y += delta.Y / RenderMap.TILE_HEIGHT;
            }
            changed |= siegeMarkers[i] != x || siegeMarkers[i+1] != y || siegeMarkers[i+2] != wagon.Owner;
            siegeMarkers[i++] = x;
            siegeMarkers[i++] = y;
            siegeMarkers[i++] = wagon.Owner;
        }
        foreach (var ship in game.Ships)
        {
            if (!ship.Built || ship.Phase == ShipPhase.Sinking) continue;
            var (x, y) = OverviewSpot(game.Map, ship.Position, overviewCenter);
            var (offset, _, _) = ship.Pose();
            x += offset.X / RenderMap.TILE_WIDTH;
            y += offset.Y / RenderMap.TILE_HEIGHT;
            // 100 and more: a ship, drawn as one.
            changed |= siegeMarkers[i] != x || siegeMarkers[i+1] != y || siegeMarkers[i+2] != 100 + ship.Owner;
            siegeMarkers[i++] = x;
            siegeMarkers[i++] = y;
            siegeMarkers[i++] = 100 + ship.Owner;
        }
        if (!changed && markerLength == i) return;
        markerLength = i;
        BrowserInterop.MapSiege(MemoryMarshal.AsBytes(siegeMarkers.AsSpan(0, i)));
    }

    // Project rows onto the same staggered lattice used for drawing roads.
    // Both sampling and clicks go through this transform, including at map seams.
    uint OverviewPosition(Map map, int column, int row) => OverviewPosition(map, overviewCenter, column, row);
    static uint OverviewPosition(Map map, uint origin, int column, int row)
    {
        int dy = row - (int)map.Rows / 2;
        return map.PositionAdd(origin, column - (int)map.Columns / 2 + (dy >> 1), dy);
    }

    // Centre and size in tiles at zoom 1 fit every screen shape.
    float ViewColumns => (VirtualScreen.Size.Width - 2 * CropX) / (float)RenderMap.TILE_WIDTH;
    float ViewRows => (VirtualScreen.Size.Height - 2 * CropY) / (float)RenderMap.TILE_HEIGHT;

    internal int[] CameraView()
    {
        if (gui.ActiveViewer.MainInterface is not { Ingame: true, Game.Map.RenderMap: { } shown }) return [];
        return [(int)shown.GetCenteredPosition(), (int)Math.Round(ViewColumns / shown.ZoomFactor), (int)Math.Round(ViewRows / shown.ZoomFactor)];
    }

    // As close as possible with the whole shared part still on this screen.
    internal bool ShowCameraView(int position, int width, int height)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui is not { Ingame: true, Game.Map: { } map } || (uint)position >= map.TileCount || width < 1 || height < 1) return false;
        SetZoom(2 * (Math.Min(ViewColumns / width, ViewRows / height) - 1));
        ui.GotoMapPosition((uint)position);
        return true;
    }

    public bool VisitMapTile(int column, int row)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.PanelBar is not { ExternalPanelVisible: true, MiniMapVisible: true } || !ui.Ingame)
            return false;
        var map = ui.Game.Map;
        if ((uint)column >= map.Columns || (uint)row >= map.Rows)
            return false;
        var position = OverviewPosition(map, column, row);
        ui.GotoMapPosition(position);
        return true;
    }

    // The whole map when it opens, turns or a window closes. Afterwards a few
    // rows per picture, so that a large world is read without a hitch.
    void RefreshOverview(Interface ui)
    {
        var map = ui.Game.Map;
        int width = (int)map.Columns, height = (int)map.Rows;
        long now = Environment.TickCount64;
        // Three RGB bytes per player, then four bytes per terrain sample.
        int palette = ui.Game.PlayerLimit * 3;
        int size = checked(palette + 4 * width * height);
        bool whole = nextOverviewUpdate == 0 || overview.Length != size || !ReferenceEquals(overviewMap, map);
        if (overview.Length != size) overview = new byte[size];
        if (whole)
        {
            overviewMap = map;
            overviewStart = now;
            overviewRow = 0;
            nextOverviewUpdate = 1;
        }
        long period = Math.Clamp(width * height / 64, 1000, 4000);
        int until = whole ? height : (int)Math.Min(height, (now - overviewStart) * height / period);
        if (until <= overviewRow) return;
        if (overviewRow == 0)
        {
            overviewChanged = whole;
            for (uint i = 0; i < ui.Game.PlayerLimit; i++)
            {
                var color = ui.Game.GetPlayer(i)?.Color;
                Note((int)(3 * i), color?.Red ?? 0);
                Note((int)(3 * i + 1), color?.Green ?? 0);
                Note((int)(3 * i + 2), color?.Blue ?? 0);
            }
        }
        var tiles = MemoryMarshal.Cast<byte, uint>(overview.AsSpan(palette));
        for (int row = overviewRow; row < until; row++)
            overviewChanged |= map.ReadOverview(ui.Game, OverviewPosition(map, 0, row), tiles.Slice(row * width, width));
        overviewRow = until;
        if (until < height) return;
        overviewRow = 0;
        overviewStart = now;
        if (overviewChanged) BrowserInterop.MapOverview(width, height, overview, map.Island);
    }

    void Note(int place, byte value)
    {
        if (overview[place] == value) return;
        overview[place] = value;
        overviewChanged = true;
    }
}
