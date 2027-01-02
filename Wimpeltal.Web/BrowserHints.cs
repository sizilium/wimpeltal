using Wimpeltal.UI;
using Microsoft.JSInterop;

namespace Wimpeltal.Web;

public static partial class BrowserGame
{
    [JSInvokable]
    public static string SurveyAt(int x, int y) => view?.SurveyAt(x, y) ?? "blocked";
    [JSInvokable]
    public static bool CancelSurvey(int id) => view?.CancelSurvey(id) == true;
    [JSInvokable]
    public static object SelectedMonument() => view?.SelectedMonument();
    [JSInvokable]
    public static string ConstructionChoices() => view?.ConstructionChoices() ?? "";
    [JSInvokable]
    public static string TooltipKey(int x, int y) => view?.TooltipKey(x, y) ?? "";
}

internal sealed partial class BrowserView
{
    internal bool CanSaveBeforeLeaving => gui.ActiveViewer.MainInterface is
        { AccessRights: Viewer.Access.Player, PopupBox.ExternalMenu: "quit" };
    internal object SelectedMonument()
    {
        var ui = gui.ActiveViewer.MainInterface;
        // The carrier dialog keeps the previously selected object.
        if (ui?.Game?.Project == null || ui.Player == null || ui.PopupBox?.Box == PopupBox.Type.Carrier) return null;
        var place = ui.Game.GetBuilding(ui.Player.SelectedObjectIndex);
        return place?.Monument is { } m ? new { name = m.Name, cell = m.Cell, type = m.Type.ToString() } : null;
    }

    internal string ConstructionChoices()
    {
        var ui = gui.ActiveViewer.MainInterface;
        var choices = ui?.PopupBox?.ConstructionChoices() ?? "";
        // Check the actual cursor tile, never the camera centre or a nearby
        // resource. Re-evaluate only on opening this particular plot.
        if (choices.Length != 0 && trackedAdvice is { BuildType: not Building.Type.None } hint &&
            ui.MapCursorPosition == hint.Position &&
            TryGetAdvice(hint.Key, (int)hint.Position, hint.Zone, (int)hint.Subject, (int)hint.End, out var current) &&
            current.BuildType == hint.BuildType)
            choices += ",advice:" + current.BuildType;
        if (choices.Length != 0 && SeaUI != null) choices += PopupBox.ShipChoice(ui.Game, ui.Player, ui.MapCursorPosition);
        if (choices.Length != 0 && SiegeUI is { Game.TrebuchetUnlocked: true })
        {
            if (ui.Game.RulesV64) choices += ",fortressSiege";
            choices += ",siege:" + (!ui.Game.CanAddTribock(ui.Player) ? "full" :
                ui.Game.CanBuildTribock(ui.Player, ui.MapCursorPosition) ? ui.MapCursorPosition.ToString() : "locked");
        }
        return choices;
    }

    readonly List<Serf> surveys = new();
    Player surveyOwner;

    internal bool CancelSurvey(int id)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.PanelBar?.ExternalPanelVisible != true || ui.AccessRights != Viewer.Access.Player ||
            ui.IsBuildingRoad || ui.Player != surveyOwner)
            return false;
        var worker = surveys.Find(s => s.Index == id);
        if (worker == null || worker.Game != ui.Game) return false;
        if (ui.Game.Online is { } online)
        {
            online.QueueCancel(worker.Index);
            return false; // Keep the marker and defer "cancelled" until the relay echoes it.
        }
        if (!worker.CancelSurvey(ui.Player)) return false;
        surveys.Remove(worker);
        BrowserInterop.SurveyMarker(id, -1, -1, "");
        return true;
    }

    void UpdateSurveys(Game game, Player owner)
    {
        if (surveyOwner != owner)
        {
            foreach (var worker in surveys)
                BrowserInterop.SurveyMarker((int)worker.Index, -1, -1, "");
            surveys.Clear();
            surveyOwner = owner;
            if (owner != null)
                foreach (var worker in game.GetPlayerSerfs(owner))
                    if (worker.SerfType == Serf.Type.Geologist && worker.SurveyDestination != Global.INVALID_MAPPOS)
                        surveys.Add(worker);
        }
        for (int i = surveys.Count - 1; i >= 0; i--)
        {
            var worker = surveys[i];
            uint target = game != null && worker.Game == game && game.GetSerf(worker.Index) == worker
                ? worker.SurveyDestination : Global.INVALID_MAPPOS;
            if (target == Global.INVALID_MAPPOS)
            {
                BrowserInterop.SurveyMarker((int)worker.Index, -1, -1, "");
                surveys.RemoveAt(i);
                continue;
            }
            var point = game.Map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(target);
            float scale = 1 + Zoom * .5f;
            string stage = gui.IsGamePaused ? "paused" : worker.SerfState switch
            {
                Serf.State.ReadyToLeaveInventory => "waiting",
                Serf.State.SamplingGeoSpot => "sampling",
                _ => "walking"
            };
            BrowserInterop.SurveyMarker((int)worker.Index, MapScreenX + point.X * scale,
                MapScreenY + point.Y * scale, stage, scale);
        }
    }

    internal string SurveyAt(int x, int y)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.Viewport == null || ui.Game?.Map?.RenderMap == null || ui.Player?.HasCastle != true ||
            ui.AccessRights != Viewer.Access.Player || ui.IsBuildingRoad || ui.PopupBox?.Displayed == true ||
            ui.NotificationBox?.Displayed == true || ui.GameInitBox?.Displayed == true) return "blocked";
        float scale = 1 + Zoom * .5f;
        var target = ui.Viewport.PickTile((int)((x - 480) / scale + 480), (int)((y - 320) / scale + 320));
        if (ui.Game.Online is { } online)
        {
            var preview = online.QueueSurvey(target);
            return preview == Game.SurveyResult.Sent ? "" : preview.ToString().ToLowerInvariant();
        }
        var result = ui.Game.OrderSurvey(ui.Player, target, true, out var worker, spread: true);
        if (result != Game.SurveyResult.Sent) return result.ToString().ToLowerInvariant();
        surveys.Add(worker);
        if (gui.IsGamePaused) return "paused";
        return worker.SurveyDestination == target ? "sent" : "nearby";
    }

    internal string TooltipKey(int x, int y)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui == null) return "";
        var p = InterfaceScaling.ToGui(new Position(x, y));
        if (ui.PopupBox?.Displayed == true)
            return ui.PopupBox.TooltipKey(p.X, p.Y);
        if (ui.GameInitBox?.Displayed == true)
            return ui.GameInitBox.TooltipKey(p.X, p.Y);
        if (ui.Game?.Map?.RenderMap == null || ui.NotificationBox?.Displayed == true) return "";
        float scale = 1 + Zoom * .5f;
        if (ui.Viewport == null) return "";
        int px = (int)((x - 480) / scale + 480), py = (int)((y - 320) / scale + 320);
        var pos = ui.Viewport.PickObject(px, py);
        if (ui.Game.PickKnight(px, py, pos) is { } knight)
            return $"knight:{knight.SerfType - Serf.Type.Knight0}";
        if (ui.Game.Map.HasFlag(pos)) return "Flag";
        if (ui.Game.Map.HasBuilding(pos) && ui.Game.GetBuildingAtPosition(pos) is { } building)
        {
            if (building.BuildingType is Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress
                && building.HasKnight())
                return $"post:{building.BuildingType}:{building.GarrisonZone}";
            return building.BuildingType.ToString();
        }
        if (ui.Viewport?.ShowPossibleBuilds != true || ui.Player == null) return "";
        var site = Interface.ClassifyBuildSite(ui.Game, pos, ui.Player);
        return site == Interface.BuildPossibility.None ? "" : "Build" + site;
    }
}
