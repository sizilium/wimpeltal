using System.Runtime.InteropServices.JavaScript;
using Microsoft.JSInterop;
using Wimpeltal.UI;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("advisorState", Module)]
    internal static partial void AdvisorState(int serial, int mission, bool founded, bool waiting, int siege);

    [JSImport("mapAdvice", Module)]
    internal static partial void MapAdvice(float u, float v, bool follow, bool secondary = false);

    [JSImport("advisorPoint", Module)]
    internal static partial void AdvisorPoint(double x, double y, bool end = false);
}

public static partial class BrowserGame
{
    [JSInvokable]
    public static string[] AdvisorHints() => view?.ReadAdvice() ?? [];

    [JSInvokable]
    public static string[] SiegeAdvice(int stage, int elapsed) =>
        view?.SiegeHint(stage, elapsed) is { } h
            ? [h.Key, h.Position.ToString(), h.Subject.ToString(), h.Key == "tribockTrapped"
                ? Localization.Strings.ResourceManager.GetString("Advisor_tribockTrapped", Localization.Strings.Culture) : null]
            : stage == TribockAdvice.Yard && view?.RoadGame?.LocalTribockAdvice.CheckingExit == true ? [] : null;

    [JSInvokable]
    public static bool VisitAdvice(string key, int position, int zone, int subject, int end) =>
        view?.FocusAdvice(key, position, zone, subject, end) == true;

    [JSInvokable]
    public static bool CenterAdvice(bool secondary) => view?.CenterAdvice(secondary) == true;

    [JSInvokable]
    public static int AdvisorProgress() => view?.AdviceProgress() ?? 0;

    [JSInvokable]
    public static int AdvisorSites() => view?.AdviceSites() ?? 0;

    [JSInvokable]
    public static bool AdvisorUnderAttack() => view?.AdviceBlocked() != false;

    [JSInvokable]
    public static void SeaRefused() => view?.SeaRefused();

    [JSInvokable]
    public static void AdvisorSpeaking() => view?.AdvisorSpeaking();

    [JSInvokable]
    public static void ClearAdvice() => view?.ClearAdvice();
}

internal sealed partial class BrowserView
{
    internal void AdvisorSpeaking()
    {
        // Both the persistent speed button and a held Tab can be active.
        if (gui.ActiveViewer?.MainInterface is not { IsFastForwarding: true } ui) return;
        tabClock.Reset();
        UpdateKeyboard(0);
        ui.SetPlayback(Interface.Playback.Play);
    }

    int advisorSerial;
    (int Serial, int Mission, bool Founded, bool Waiting, int Siege) lastAdviceState;
    AdvisorHint? trackedAdvice;
    uint? firstStockAt;

    internal AdvisorHint? SiegeHint(int stage, int elapsed = 0, uint subject = 0) =>
        gui.ActiveViewer.MainInterface is { Ingame: true, AccessRights: Viewer.Access.Player, Game: { } game, Player: { } player } &&
        game == RoadGame && game.WinningPlayer < 0 ? game.LocalTribockAdvice.Check(game, player, stage, elapsed, subject) : null;

    IReadOnlyList<AdvisorHint> Advice()
    {
        var ui = gui.ActiveViewer.MainInterface;
        return ui is { Ingame: true, AccessRights: Viewer.Access.Player, Game: { } game } &&
            game == RoadGame && !ui.IsBuildingRoad ? RefusedCoast(ui, SettlementAdvisor.Evaluate(game, ui.Player, firstStockAt)) : [];
    }

    Building.Type refusedSeaHouse;
    long refusedUntil;

    // The tab for seafaring was opened where neither harbour nor yard can stand.
    internal void SeaRefused()
    {
        if (SeaUI is not { } ui) return;
        bool harbour = ui.Game.SeaPlaces.Exists(p => p.Kind == Building.Type.Harbour && ui.Game.GetBuilding(p.House).Player == ui.Player.Index);
        refusedSeaHouse = harbour ? Building.Type.Shipyard : Building.Type.Harbour;
        refusedUntil = Environment.TickCount64 + 60000;
    }

    IReadOnlyList<AdvisorHint> RefusedCoast(Interface ui, IReadOnlyList<AdvisorHint> hints)
    {
        if (refusedSeaHouse == Building.Type.None || Environment.TickCount64 > refusedUntil ||
            !ui.Game.SeafaringUnlocked || SettlementAdvisor.Coast(ui.Game, ui.Player, refusedSeaHouse, ui.MapCursorPosition) is not { } place) return hints;
        return [new AdvisorHint("seaSite", place, 95, BuildType: refusedSeaHouse), .. hints];
    }

    internal bool AdviceBlocked() => gui.ActiveViewer.MainInterface?.Player?.UnderAttackForAdvice() != false;

    internal string[] ReadAdvice() => Advice().Select(h =>
        $"{h.Key},{h.Position},{h.Priority},{h.Zone},{h.Subject},{(int)h.End},{(int)h.Resource},{h.ResourceType}").ToArray();

    uint adviceBuilding;
    PathConnectionFlags? advicePaths, adviceEndPaths;

    // Cheap change detection during a quiet period. No path search or settlement scan per frame.
    internal int AdviceSites()
    {
        if (gui.ActiveViewer.MainInterface is not { Game: { } game, Player: { } player }) return 0;
        int stamp = 0;
        foreach (var b in game.GetPlayerBuildings(player))
            if (!b.IsDone && !b.IsBurning)
                stamp = unchecked(stamp * 31 + (int)b.Position + 1);
        // A launch and a refused place on the coast do not wait for the next ordinary slot.
        foreach (var ship in game.Ships)
            if (ship.Owner == player.Index && ship.Works is { Missing: 0, Work: >= 80 }) stamp = unchecked(stamp * 31 + 7);
        if (Environment.TickCount64 < refusedUntil) stamp = unchecked(stamp + (int)refusedSeaHouse);
        return stamp;
    }

    void MarkAdvice(uint position, bool follow = false, bool secondary = false)
    {
        var ui = gui.ActiveViewer.MainInterface;
        var map = ui.Game.Map;
        if (position >= map.TileCount) return;
        var (x, y) = OverviewSpot(map, position, OverviewOrigin(ui));
        BrowserInterop.MapAdvice(x / map.Columns, y / map.Rows, follow, secondary);
    }

    void TrackAdvice(AdvisorHint hint)
    {
        trackedAdvice = hint;
        MarkAdvice(hint.Position);
        var game = RoadGame;
        uint destination = hint.End < game.Map.TileCount ? hint.End : hint.Resource;
        if (destination != hint.Position) MarkAdvice(destination, secondary: true);
        adviceBuilding = game.GetBuildingAtPosition(hint.Position)?.Index ?? 0;
        // Include boat routes. A player can also start the shortcut at the second flag.
        advicePaths = game.GetFlagAtPosition(hint.Position)?.Paths();
        adviceEndPaths = hint.End < game.Map.TileCount ? game.GetFlagAtPosition(hint.End)?.Paths() : null;
    }

    // 0 = still relevant, 1 = action taken or target gone, 2 = its own panel is open.
    internal int AdviceProgress()
    {
        if (trackedAdvice is not { } h || RoadGame is not { } game) return 0;
        var ui = gui.ActiveViewer.MainInterface;
        if (SettlementAdvisor.IsSeaHint(h.Key)) return SettlementAdvisor.SeaHintDone(game, ui.Player, h) ? 1 : 0;
        if (h.Key == "depotTip")
            return game.Depots.Any(d => d.Owner == ui.Player.Index) || !game.CanDepot(ui.Player, h.Position) ? 1 : 0;
        if (h.Key is "tribockTip" or "tribockTrapped")
        {
            var wagon = game.Tribocks.Find(w => w.Index == h.Subject && w.Owner == ui.Player.Index && !w.Burning);
            if (wagon == null) return 1;
            if (h.Key == "tribockTrapped")
            {
                if (!game.LocalTribockAdvice.Trapped(game, wagon, recheck: true)) return 1;
                return ui.PopupBox?.ShowingWagonSite(wagon) == true ? 2 : 0;
            }
            if (!wagon.Built) return 1;
            if (wagon.Footprint != h.Position)
            {
                MarkAdvice(wagon.Footprint, follow: true);
                trackedAdvice = h with { Position = wagon.Footprint };
            }
            return 0;
        }
        if (h.Subject != 0)
        {
            if (game.GetSerf(h.Subject) is not { TakesCarrierClicks: true, IsWaitingForTraining: false,
                IsAdvancedCarrier: false } carrier || carrier.Player != ui.Player.Index) return 1;
            if (carrier.Position != h.Position)
            {
                MarkAdvice(carrier.Position, follow: true);
                trackedAdvice = h with { Position = carrier.Position };
            }
            return 0;
        }
        if (h.Key is "road" or "shortcut" or "boatShortcut")
            return game.GetFlagAtPosition(h.Position)?.Paths() != advicePaths ||
                h.End < game.Map.TileCount && game.GetFlagAtPosition(h.End)?.Paths() != adviceEndPaths ? 1 : 0;
        if (h.Key == "bridgePlan") return game.HasBridgeBank(h.Position) ? 1 : 0;
        if (h.Key is "bridgeWait" or "bridgeOne" or "bridgeWork")
            return pendingBridge is { } target && target.Bank == h.Position && BridgeStage(ui, target) == h.Key ? 0 : 1;
        if (h.Key is "clearRoadSawmill" or "clearRoadFarm")
            return game.Map.Paths(h.Position) == 0 || game.Map.HasFlag(h.Position) ? 1 : 0;
        if (h.Key == "geologist") return surveys.Count != 0 ? 1 : 0;
        if (h.Key == "expand" && h.ResourceType == Building.Type.Stonecutter &&
            (game.Map.HasOwner(h.Resource) || !Map.IsRock(game.Map.GetObject(h.Resource)) ||
             !game.CanBuildBuilding(h.Position, Building.Type.Hut, ui.Player))) return 1;
        var b = game.GetBuildingAtPosition(h.Position);
        if (adviceBuilding == 0) return b == null ? 0 : 1;
        if (b == null || b.Index != adviceBuilding || b.IsBurning) return 1;
        bool resolved = h.Key switch
        {
            "prioritize" => b.IsDone || b.ConstructionPriority,
            "cancelHouse" or "cancelExtra" => b.IsDone || b.FrameFinished || b.ConstructionPriority,
            "pauseMine" or "megaJam" => b.MinePaused,
            "resumeMine" => !b.MinePaused,
            "feedMine" => b.MinePaused || ui.Player.GetFoodForBuilding(b.BuildingType) > 0,
            "hungryMine" => b.MinePaused || b.GetResourceCountInStock(0) > 0 || b.GetRequestedInStock(0) > 0,
            "rotate" => ui.Player.ExchangingGuards(b) || b.ReliefOrders != 0,
            _ => false
        };
        if (resolved) return 1;
        return ui.PopupBox?.ExternalMenu == "workplace" && ui.Player.SelectedObjectIndex == b.Index ? 2 : 0;
    }

    internal void ClearAdvice()
    {
        if (trackedAdvice != null) BrowserInterop.MapAdvice(-1, -1, false);
        trackedAdvice = null;
    }

    // Jump to the tapped marker itself, including the far end of a route.
    // Do not change the current zoom or interrupt a road being laid.
    internal bool CenterAdvice(bool secondary)
    {
        if (RoadGame is not { } game || gui.ActiveViewer.MainInterface is not { Ingame: true } ui ||
            ui.Game != game || AdviceProgress() == 1 || trackedAdvice is not { } h) return false;
        uint tile = !secondary ? h.Position : h.End < game.Map.TileCount ? h.End : h.Resource;
        if (tile >= game.Map.TileCount) return false;
        if (ui.IsBuildingRoad || secondary || h.Subject != 0) ui.CenterCamera(tile);
        else ui.GotoMapPosition(tile);
        return true;
    }

    internal bool FocusAdvice(string key, int position, int zone, int subject, int end)
    {
        if (!TryGetAdvice(key, position, zone, subject, end, out var hint)) return false;
        var ui = gui.ActiveViewer.MainInterface;
        var map = ui.Game.Map;
        uint center = hint.Position;
        uint other = hint.End < map.TileCount ? hint.End : hint.Resource;
        if (other < map.TileCount)
        {
            int dx = map.DistanceX(center, other), dy = map.DistanceY(center, other);

            float fit = Math.Min(ViewColumns / (Math.Abs(dx - dy * .5f) + 2.5f),
                ViewRows / (Math.Abs(dy) + 5));
            if (fit >= 1) center = map.PositionAdd(center, dx / 2, dy / 2);
            if (fit < 1 + Zoom * .5f) SetZoom(2 * (fit - 1));
        }
        ui.GotoMapPosition(center);
        if (other < map.TileCount) ui.UpdateMapCursorPosition(hint.Position);
        TrackAdvice(hint);
        return true;
    }

    void UpdateAdvisor(Interface ui, bool changed)
    {
        if (changed)
        {
            advisorSerial++;
            firstStockAt = null;
            ClearAdvice();
        }
        var game = RoadGame;
        bool playing = game != null && ui.AccessRights == Viewer.Access.Player &&
            game.GameTypeValue != (int)Game.GameType.Tutorial && game.WinningPlayer < 0;
        var state = (Serial: advisorSerial, Mission: game == null ? -1 : Mission(game),
            Founded: playing && ui.Player is { HasCastle: true },
            Waiting: !playing || gui.IsGamePaused || ui.IsBuildingRoad && trackedAdvice?.Key is not ("shortcut" or "boatShortcut" or "road"),
            Siege: playing && ui.Player is { HasCastle: true } player ? TribockAdvice.Stage(game, player) : 0);
        // Local time of the first completed warehouse, including in a loaded game.
        // Never put advisor state into a save or the shared simulation.
        if (!state.Founded || ui.Player.GetCompletedBuildingCount(Building.Type.Stock) == 0)
            firstStockAt = null;
        else firstStockAt ??= game.GameTime;
        if (lastAdviceState != state)
        {
            lastAdviceState = state;
            BrowserInterop.AdvisorState(state.Serial, state.Mission, state.Founded, state.Waiting, state.Siege);
        }
        if (!playing || trackedAdvice is not { } target) return;
        float scale = 1 + Zoom * .5f;
        if (target.Key is "tribockTip" or "tribockTrapped")
        {
            foreach (var wagon in game.Tribocks)
                if (wagon.Index == target.Subject && !wagon.Burning)
                {
                    int rise = wagon.Built ? 34 : 8 + (int)(26 * wagon.PhaseProgress);
                    Mark(wagon.Position, rise, false, wagon);
                    return;
                }
            BrowserInterop.AdvisorPoint(-10000, -10000);
            return;
        }
        if (target.Subject != 0) return;
        bool pair = target.End < game.Map.TileCount;
        Mark(target.Position, pair ? 20 : 6, false);
        if (pair || target.Resource < game.Map.TileCount)
            Mark(pair ? target.End : target.Resource, 20, true);

        void Mark(uint tile, int rise, bool secondary, Tribock wagon = null)
        {
            float ox = 0, oy = 0;
            if (wagon != null && wagon.To < game.Map.TileCount)
            {
                var offset=wagon.DrivePose().Offset;
                ox=offset.X;
                oy=offset.Y;
            }
            var (x, y) = ScreenSpot(tile, ox, oy);
            BrowserInterop.AdvisorPoint(x, y - rise * scale, secondary);
        }
    }

    // The copy of a tile on the wrapped map that is nearest to the middle of the screen.
    (float X, float Y) ScreenSpot(uint tile, float ox, float oy)
    {
        var render = RoadGame.Map.RenderMap;
        var point = render.CoordinateSpace.TileSpaceToViewSpace(tile);
        float scale = 1 + Zoom * .5f, best = float.MaxValue, x = 0, y = 0;
        for (int i = -1; i < render.RepeatOffsets.Count; ++i)
        {
            float sx = MapScreenX + (point.X + ox + (i < 0 ? 0 : render.RepeatOffsets[i].X)) * scale;
            float sy = MapScreenY + (point.Y + oy + (i < 0 ? 0 : render.RepeatOffsets[i].Y)) * scale;
            float dx = sx - VirtualScreen.Size.Width / 2f, dy = sy - VirtualScreen.Size.Height / 2f;
            float d = dx * dx + dy * dy;
            if (d >= best) continue;
            best = d;
            x = sx;
            y = sy;
        }
        return (x, y);
    }

    // Use the rendered feet after lane resolution, not the tile reserved at the start of a step.
    void TrackCarrier(BrowserNode node, float scale)
    {
        if (node?.Feet is not { } feet || !node.Walker.TakesCarrierClicks)
        {
            BrowserInterop.AdvisorPoint(-10000, -10000);
            return;
        }
        var delta = node.Subpixel + Lanes.Offset(node.WorkerId);
        BrowserInterop.AdvisorPoint(MapScreenX + (feet.X + delta.X) * scale,
            MapScreenY + (feet.Y + delta.Y - 23) * scale);
    }
}
