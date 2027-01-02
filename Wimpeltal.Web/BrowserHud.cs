using Wimpeltal.UI;
using Wimpeltal.Render;
using Microsoft.JSInterop;

namespace Wimpeltal.Web;

public static partial class BrowserGame
{
    [JSInvokable]
    public static bool HudAction(string action) => view?.HandleHudAction(action) == true;

    [JSInvokable]
    public static bool TouchPan(double dx, double dy) => view?.PanUnderFinger(dx, dy) == true;

    [JSInvokable]
    public static int CursorDrag(int x, int y, bool start) => view?.DragCursor(x, y, start) ?? -1;

    [JSInvokable]
    public static void TouchZoom(double x, double y, double nextX, double nextY, double ratio) =>
        view?.ZoomUnderFingers(x, y, nextX, nextY, ratio);
}

internal sealed partial class BrowserView
{
    readonly record struct HudState(string Build, string Secondary, string Map, string Stats, string Settings,
        int Speed, int Seconds, bool Sites, bool Castle, int Messages, bool CanReturn, bool CanToggleSites,
        bool AwayFromHome, int FastFactor, bool Reading = false, bool Watching = false, Flag MergeTarget = null,
        bool Founding = false);

    HudState hud;
    Notification currentMessage;
    long nextTerritoryCheck;

    bool AwayFromHome(Interface ui)
    {
        if (ui.Player is not { HasCastle: true } player || ui.AccessRights != Viewer.Access.Player ||
            !ui.Game.TakesOrders(player) || ui.Game.Map.RenderMap is not { } map || player.HomePosition >= ui.Game.Map.TileCount)
            return false;
        long now = Environment.TickCount64;
        if (now < nextTerritoryCheck) return hud.AwayFromHome;
        nextTerritoryCheck = now + 100;
        var size = VirtualScreen.Size;
        var view = new Render.TerritoryView(MapScreenX, MapScreenY, 1 + Zoom * .5, size.Width, size.Height,
            CropX, CropY, BrowserInterop.MapOccluders(), map.RepeatOffsets);
        var castle = map.CoordinateSpace.TileSpaceToViewSpace(player.HomePosition);
        return !view.Visible(castle.X, castle.Y) && !ui.Game.HasVisibleTerritory(player.Index, view);
    }

    internal bool PanUnderFinger(double dx, double dy)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.CanZoom != true || ui.PanelBar?.Enabled != true ||
            !double.IsFinite(dx) || !double.IsFinite(dy))
            return false;
        // Keep the terrain anchored under the finger, independent of mouse preferences.
        double scale = 1 + Zoom * .5;
        followShip = false;
        ui.Viewport.ScrollMapByPixels(-dx / scale, -dy / scale);
        return true;
    }

    internal int DragCursor(int x, int y, bool start)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.PanelBar?.ExternalPanelVisible != true || ui.Viewport == null || ui.Viewport.SiegeSelected || ui.NotificationBox?.Displayed == true ||
            ui.Game?.Map?.RenderMap == null) return -1;
        double scale = 1 + Zoom * .5;
        return (int?)ui.Viewport.DragCursor((int)((x - 480) / scale + 480), (int)((y - 320) / scale + 320), start) ?? -1;
    }

    internal void ZoomUnderFingers(double x, double y, double nextX, double nextY, double ratio)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.CanZoom != true || ui.PanelBar?.Enabled != true ||
            !double.IsFinite(x + y + nextX + nextY + ratio) || ratio < 0)
            return;
        double from = 1 + Zoom * .5;
        // Keep the same world point under the midpoint while the fingers move apart.
        SetZoom((float)(2 * (from * ratio - 1)));
        double to = 1 + Zoom * .5;
        double cx = VirtualScreen.Size.Width * .5, cy = VirtualScreen.Size.Height * .5;
        ui.Viewport.ScrollMapByPixels((x - cx) / from - (nextX - cx) / to,
                                     (y - cy) / from - (nextY - cy) / to);
    }

    static Flag MergeCandidate(Interface ui)
    {
        if (ui?.PanelBar?.ExternalPanelVisible != true || ui.IsBuildingRoad ||
            ui.AccessRights != Viewer.Access.Player || ui.MapCursorPosition >= ui.Game.Map.TileCount ||
            !ui.Game.Map.HasFlag(ui.MapCursorPosition)) return null;
        var flag = ui.Game.GetFlagAtPosition(ui.MapCursorPosition);
        return flag != null && flag.Player == ui.Player?.Index && flag.CanMergeNearbyPaths() ? flag : null;
    }

    internal bool HandleHudAction(string action)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (action == "locate-letter")
        {
            if (ui?.NotificationBox is not { Displayed: true, CurrentNotification: { HasLocation: true } letter }) return false;
            if (letter.AttackedTribock(ui.Game, ui.Player.Index) is { } wagon && !ui.IsBuildingRoad)
                ui.Viewport.MoveToMapPosition(wagon.Footprint, true);
            SelectAttackedTribock(ui, letter);
            Blink(ui, letter, once: true);
            return true;
        }
        if (action != "game") GameManager.Instance.ContinuePlaying();
        if (action == "merge")
        {
            if (hud.MergeTarget is not { } flag || !ReferenceEquals(flag, MergeCandidate(ui)) ||
                !(ui.Game.Online?.Queue(10, flag.Position, flag.Index) ?? flag.MergeNearbyPaths())) return false;
            ui.UpdateMapCursorPosition(flag.Position);
            UpdateHud(ui);
            return true;
        }
        if (action == "world" && ui?.PanelBar is { ExternalPanelVisible: true })
        {
            // Castle sites are automatic until founding. Keep the road preview
            // and playback state independent of the temporary map overlays.
            if (ui.Player.HasCastle) ui.ResetPossibleBuilds();
            return true;
        }
        if (action == "read" && ui?.NotificationBox?.Displayed == true)
        {
            ui.ReadMessage();
            return true;
        }
        if (action == "secondary" && hud.Secondary == "DestroySite" && ui?.SelectedFlagBuilding == null)
            return false;
        if (action == "home") nextTerritoryCheck = 0;
        if (ui?.PanelBar?.HandlePanelAction(action) != true) return false;
        // Replace the letter and its dismissal timer before the next input event.
        if (action is "messages" or "discard") UpdateHud(ui);
        return true;
    }

    Game foundingGame;
    uint foundingPosition;

    void UpdateHud(Interface ui)
    {
        var message = ui?.NotificationBox?.Displayed == true ? ui.NotificationBox : null;
        // Without a text there is nothing to read, and nobody could close it: the panel would stay away.
        if (message != null && string.IsNullOrEmpty(message.Message))
        {
            ui.CloseMessage();
            message = null;
        }
        if (currentMessage != message?.CurrentNotification)
        {
            currentMessage = message?.CurrentNotification;
            if (currentMessage != null)
            {
                // Don't let an already held Tab accelerate the next frame.
                tabClock.Reset();
                SelectAttackedTribock(ui, currentMessage);
                Blink(ui, currentMessage, once: true);
            }
            var portrait = message?.LetterSender ?? message?.BattleWinner;
            BrowserInterop.ShowLetter(message?.Message ?? "", message?.MessageKind ?? "",
                portrait == null ? -1 : Portrait(portrait, ui.Player), portrait == null ? "" : Rgb(portrait),
                portrait == null ? "" : Name(portrait, ui.Player),
                message?.MessageKind == nameof(Notification.Type.MissionLesson)
                    ? [ui.Game.MissionLevel + 1, ui.Game.IsMissionLandmark(ui.Player.Index, Building.Type.Baker) ? 1 : 0] :
                currentMessage?.Cargo?.Select(g => (int)g).ToArray() ?? [],
                message?.LetterSender is { } sender ? (int)sender.Index : -1);
        }
        if (currentMessage is { HasLocation: true } notice && ui.Game?.Map is { RenderMap: not null } map &&
            notice.Position < map.TileCount)
        {
            var wagon = notice.AttackedTribock(ui.Game, ui.Player.Index);
            var building = wagon == null ? LetterBuilding(ui.Game, notice.Position) : null;
            var point = map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(wagon?.Footprint ?? building?.Position ?? notice.Position);
            if (building != null)
            {
                point.X += RoadCurve.FoundationX(building.BuildingType);
                point.Y += RoadCurve.FoundationY(building);
            }
            float scale = 1 + Zoom * .5f;
            BrowserInterop.MarkLetter(MapScreenX + point.X * scale, MapScreenY + point.Y * scale,
                scale * (building?.BuildingType is Building.Type.Castle or Building.Type.Fortress ? 78 : building != null ? 48 : 26));
        }
        var bar = ui?.PanelBar;
        // The own castle fell: the person watches, without build controls (TakesOrders).
        bool watching = ui?.Game != null && ui.AccessRights == Viewer.Access.Player && !ui.Game.TakesOrders(ui.Player);
        var next = bar?.ExternalPanelVisible == true
            ? new HudState(bar.ExternalButton(0),
                ui.SelectedFlagBuilding != null ? "DestroySite" :
                bar.ExternalButton(1) == "Destroy" && ui.MapCursorType == Interface.CursorType.Building
                    ? "DestroyBuilding" : bar.ExternalButton(1), bar.ExternalButton(2),
                bar.ExternalButton(3), bar.ExternalButton(4), (int)ui.CurrentPlayback, (int)ui.Game.GameTime,
                ui.Viewport.ShowPossibleBuilds, ui.Player.HasCastle, ui.PendingMessageCount, ui.GetMsgFlag(3),
                !ui.IsBuildingRoad && ui.AccessRights == Viewer.Access.Player && !watching, AwayFromHome(ui),
                ui.FastForwardFactor, Watching: watching, MergeTarget: MergeCandidate(ui),
                Founding: ui.ChoosingCastle)
            : bar?.ExternalMailVisible == true && message != null
                ? default(HudState) with { Messages = ui.PendingMessageCount, Reading = true, Founding = ui.ChoosingCastle }
                : default;
        var candidate = !next.Castle && next.Build == "BuildCastle" ? ui.Game : null;
        if (candidate != foundingGame || candidate != null && foundingPosition != ui.MapCursorPosition)
        {
            foundingGame = candidate;
            foundingPosition = candidate == null ? 0 : ui.MapCursorPosition;
            BrowserInterop.RenderDeposits(candidate == null ? [] : PopupBox.SurveyLevels(candidate, foundingPosition));
        }
        if (next == hud)
            return;
        hud = next;
        var color = ui?.Player?.Color;
        BrowserInterop.RenderHud(hud.Build == null ? [] : [hud.Build, hud.Secondary, hud.Map, hud.Stats,
                hud.Stats.EndsWith("Inactive") ? "MilitaryInactive" : "Military"],
            hud.Speed, hud.Seconds, hud.Sites, hud.Castle, hud.Messages, hud.CanReturn, hud.CanToggleSites,
            hud.AwayFromHome, hud.FastFactor, color == null ? -1 : color.Red << 16 | color.Green << 8 | color.Blue, hud.Reading,
            hud.Watching, hud.MergeTarget != null, hud.Founding);
    }
}
