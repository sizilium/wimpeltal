using Wimpeltal.UI;
using System.Runtime.InteropServices.JavaScript;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("renderTutorial", Module)]
    internal static partial void RenderTutorial(int chapter, string[] buildings, int[] results,
        string action, bool roads, bool sites, bool paused, bool done, bool popup, bool militaryAllowed,
        int fastFactor, float u, float v, int stone);

    [JSImport("tutorialPoint", Module)]
    internal static partial void TutorialPoint(double x, double y);
}

internal sealed partial class BrowserView
{
    long nextGuideUpdate;
    bool guideActive;
    long nextStoneCheck;
    (int State, uint Site) stoneStep = (0, Global.INVALID_MAPPOS);

    static bool StartTutorial(Interface ui)
    {
        if (!GameManager.Instance.StartGame(GameInfo.GetIntroduction(), ui.RenderView, ui.AudioInterface))
            return false;
        ui.CloseGameInit();
        ui.ClearTutorialSelection();
        // Offer a real site once. Subsequent map selections and restored
        // games remain under player control.
        if (ui.Player is { HasCastle: false } player && ui.Game is { } game)
        {
            var map = game.Map;
            uint origin = ui.MapCursorPosition, best = origin;
            int bestScore = -1;
            for (uint i = 0; i < 169; i++)
            {
                uint site = map.PositionAddSpirally(origin, i);
                if (!game.CanBuildCastle(site, player)) continue;
                int trees = 0, stones = 0;
                for (uint j = 7; j < 91; j++)
                {
                    uint tile = map.PositionAddSpirally(site, j);
                    if (map.GetObject(tile) is >= Map.Object.Tree0 and <= Map.Object.Pine7) trees++;
                    if (map.HasStonecuttingAccess(tile)) stones++;
                }
                int score = Math.Min(trees, 6) + 2 * Math.Min(stones, 3);
                if (score <= bestScore) continue;
                bestScore = score;
                best = site;
                if (score == 12) break;
            }
            if (bestScore >= 0)
            {
                ui.Viewport.MoveToMapPosition(best, true);
            }
        }
        return true;
    }

    static int[] Results(Game game, Player player)
    {
        int Count(Resource.Type type) => (int)Game.HistorySum(player, type);
        switch (game.TutorialLevel)
        {
            case 1: return [.. new[] { Building.Type.Hut, Building.Type.Tower, Building.Type.Fortress }
                .Select(type => (int)player.GetCompletedBuildingCount(type))];
            case 2: return [Count(Resource.Type.Plank), Count(Resource.Type.Stone)];
            case 3: return [Count(Resource.Type.Fish), Count(Resource.Type.Meat), Count(Resource.Type.Bread)];
            case 4: return [Count(Resource.Type.Steel), Count(Resource.Type.GoldBar)];
            case 5: return [Count(Resource.Type.Sword), Count(Resource.Type.Shield)];
            default: return [(int)(game.GetPlayer(1)?.LandArea ?? 0)];
        }
    }

    void UpdateTutorialGuide(Interface ui)
    {
        if (ui?.Game is not { TutorialLevel: >= 1 and <= GameInfo.IntroductionLevel } game || ui.Player == null)
        {
            if (guideActive)
                BrowserInterop.RenderTutorial(0, [], [], "", false, false, false, false, false, false, 1, -1, -1, 0);
            guideActive = false;
            stoneStep = (0, Global.INVALID_MAPPOS);
            nextStoneCheck = 0;
            return;
        }
        long now = Environment.TickCount64;
        if (now >= nextStoneCheck)
        {
            nextStoneCheck = now + 1500;
            var step = game.TutorialStone(ui.Player);
            if (step.State != 1 && stoneStep.State == 1) BrowserInterop.TutorialPoint(-10000, -10000);
            stoneStep = step;
        }
        if (stoneStep.State == 1 && guideActive)
        {
            // Only while the stonecutter is the current goal.
            var (px, py) = ScreenSpot(stoneStep.Site, 0, 0);
            BrowserInterop.TutorialPoint(px, py - 6 * (1 + Zoom * .5f));
        }
        if (guideActive && now < nextGuideUpdate) return;
        guideActive = true;
        nextGuideUpdate = now + 200;
        var connected = game.TutorialConnections(ui.Player);
        bool introduction = game.TutorialLevel == GameInfo.IntroductionLevel;
        IEnumerable<Building.Type> tasks = introduction ? Game.IntroductionSteps : connected.Keys;
        var states = tasks.Select(type => type + ":" +
            (!connected.TryGetValue(type, out bool linked) ? 0 : linked ? 2 : 1)).ToArray();
        string action = ui.PanelBar?.ExternalButton(0) ?? "";
        if (action == "BuildRoad" && ui.SelectedFlagBuilding is { } selected)
            action += ":" + selected.BuildingType;
        bool militaryAllowed = action is not ("BuildSmall" or "BuildLarge") || game.CanBuildMilitary(ui.MapCursorPosition, ui.Player);
        var map = game.Map;
        var (x, y) = ui.MapCursorPosition < map.TileCount
            ? OverviewSpot(map, ui.MapCursorPosition, OverviewOrigin(ui)) : (-1f, -1f);
        BrowserInterop.RenderTutorial(game.TutorialLevel, states, introduction ? [] : Results(game, ui.Player),
            action, ui.IsBuildingRoad, ui.Viewport.ShowPossibleBuilds,
            game.IsPaused, game.WinningPlayer == 0, ui.PopupBox?.Displayed == true, militaryAllowed, ui.FastForwardFactor, x / map.Columns, y / map.Rows, stoneStep.State);
    }
}
