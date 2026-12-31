using Microsoft.JSInterop;
using Wimpeltal.UI;

namespace Wimpeltal.Web;

public static partial class BrowserGame
{
    [JSInvokable]
    public static bool PointAdvice(string key, int position, int zone, int subject, int end) =>
        view?.PointAdvice(key, position, zone, subject, end) == true;
}

internal sealed partial class BrowserView
{
    // Recheck after the caption and portrait have loaded. A carrier can have
    // moved in the meantime, so only stationary targets must match the tile.
    bool TryGetAdvice(string key, int position, int zone, int subject, int end, out AdvisorHint hint)
    {
        hint = default;
        if (string.IsNullOrEmpty(key)) return false;
        int stage = key switch
        {
            "tribockTip" => TribockAdvice.Intro,
            "depotTip" => TribockAdvice.Depot,
            "tribockTrapped" => TribockAdvice.Yard,
            _ => 0
        };
        if (stage != 0)
        {
            if (SiegeHint(stage, subject: (uint)subject) is not { } current ||
                current.Subject != subject || subject == 0 && current.Position != position) return false;
            hint = current;
            return true;
        }
        if (key.StartsWith("bridge", StringComparison.Ordinal))
        {
            if (zone != -1 || subject != 0 || end != -1 || pendingBridge is not { } target ||
                target.Bank != position || BridgeKey(gui.ActiveViewer.MainInterface, target) != key) return false;
            hint = new AdvisorHint(key, target.Bank, 0);
            return true;
        }
        foreach (var current in Advice())
        {
            if (current.Key != key || current.Subject != subject || current.Zone != zone ||
                current.End != (uint)end || subject == 0 && current.Position != position) continue;
            hint = current;
            return true;
        }
        return false;
    }

    internal bool PointAdvice(string key, int position, int zone, int subject, int end)
    {
        if (!TryGetAdvice(key, position, zone, subject, end, out var hint)) return false;
        if (key == "tribockTrapped") RoadGame.LocalTribockAdvice.Warned(hint.Subject);
        TrackAdvice(hint);
        SetAdviceCursor(gui.ActiveViewer.MainInterface, hint);
        return true;
    }

    void SetAdviceCursor(Interface ui, AdvisorHint hint)
    {
        if (hint.Subject != 0 || hint.End != Global.INVALID_MAPPOS ||
            hint.Key is "road" or "clearRoadSawmill" or "clearRoadFarm" or "rotate" or "garrison" or "feedMine")
            return;
        if (ui.IsBuildingRoad || ui.AwaitingTutorialSite || !ui.CanZoom || ui.NotificationBox?.Displayed == true ||
            ui.PanelBar is not { ExternalPanelVisible: true, Enabled: true } || ui.Game.Map.RenderMap == null ||
            hint.Position >= ui.Game.Map.TileCount || hint.Position == ui.MapCursorPosition) return;

        // The viewport accounts for repeated map edges, zoom, phone crop and HUD.
        // Only a deliberate visit may move the camera or change the zoom.
        if (ui.Viewport.IsMapPositionVisible(hint.Position))
            ui.UpdateMapCursorPosition(hint.Position);
    }
}
