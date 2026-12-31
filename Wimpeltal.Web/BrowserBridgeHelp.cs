using System.Runtime.InteropServices.JavaScript;
using Microsoft.JSInterop;
using Wimpeltal.UI;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("bridgeQuestion", Module)]
    internal static partial void BridgeQuestion();
}

public static partial class BrowserGame
{
    [JSInvokable]
    public static void AdvisorListening(bool active) => view?.ListenForBridges(active);

    [JSInvokable]
    public static string BridgeAdvice() => view?.ReadBridgeAdvice() ?? "";
}

internal sealed partial class BrowserView
{
    // Keep gestures local to this view, never in the simulation or a save.
    // The span reference also distinguishes a new bridge at the same spot.
    readonly record struct CrossingTarget(uint Bank, Direction Direction, uint End, Bridge Span);
    readonly (CrossingTarget Target, long Time)[] bridgeTaps = new (CrossingTarget, long)[8];
    bool listenForBridges;
    int nextBridgeTap;
    CrossingTarget? pendingBridge;
    long bridgeUntil;

    internal void ListenForBridges(bool active)
    {
        listenForBridges = active;
        if (!active) ForgetBridgeTaps();
    }

    void ForgetBridgeTaps()
    {
        Array.Clear(bridgeTaps);
        nextBridgeTap = 0;
        pendingBridge = null;
        bridgeUntil = 0;
    }

    bool CanHearBridgeTap(Interface ui) =>
        listenForBridges && ui is { Ingame: true, AccessRights: Viewer.Access.Player,
            Player.HasCastle: true, IsBuildingRoad: false, PanelBar.ExternalPanelVisible: true,
            Viewport.Enabled: true, Game: { } game } && game == RoadGame &&
        ui.PopupBox?.Displayed != true && ui.NotificationBox?.Displayed != true &&
        game.GameTypeValue != (int)Game.GameType.Tutorial && game.WinningPlayer < 0 &&
        game.BridgeRules && game.Unlocked(Game.Lessons.Bridges) && game.TakesOrders(ui.Player);

    // browser-input.js emits one primary Click on release, after ruling out
    // pan, cursor drag, pinch and long press. Its DelayedClick is the same tap.
    void HearBridgeTap(int x, int y)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (!CanHearBridgeTap(ui) || FindCrossing(ui) is not { } target) return;
        var p = Gui.PositionToGame(new Position(x, y), this);
        if (ui.Viewport.PickObject(p.X, p.Y) != ui.MapCursorPosition ||
            ui.Game.GetCarrierAtViewPosition(p.X, p.Y, ui.Player) != null) return;

        long now = Environment.TickCount64;
        if (pendingBridge == target && now < bridgeUntil) return;
        bridgeTaps[nextBridgeTap] = (target, now);
        nextBridgeTap = (nextBridgeTap + 1) % bridgeTaps.Length;
        int hits = 0;
        foreach (var tap in bridgeTaps)
            if (tap.Target == target && now - tap.Time <= 12000) hits++;
        if (hits < 3) return;
        pendingBridge = target;
        bridgeUntil = now + 45000;
        Array.Clear(bridgeTaps);
        BrowserInterop.BridgeQuestion();
    }

    CrossingTarget? FindCrossing(Interface ui)
    {
        var game = ui.Game;
        var player = ui.Player;
        var map = game.Map;
        uint tile = ui.MapCursorPosition;
        if (tile >= map.TileCount || map.GetOwner(tile) != player.Index) return null;
        // The deck and either bank all refer to the same construction site.
        if (!map.BridgeDecks.TryGetValue(tile, out var span))
        {
            bool bank = false;
            for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
            {
                if (game.BridgeAt(tile, dir) is not { } other) continue;
                bank = true;
                if (other.Finished || other.Owner != player.Index) continue;
                if (span != null) return null; // Two sites share this bank. Wait for a precise tap.
                span = other;
            }
            if (span == null && !bank && !map.IsInWater(tile))
            {
                Road approach = null;
                for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
                {
                    if (!map.IsInWater(map.Move(tile, dir)) ||
                        !game.BridgeSite(tile, dir, player, out var end, out _)) continue;
                    if (game.CanBuildBridge(tile, dir, player, out _) ||
                        game.BridgeApproaches && game.CanApproach(approach ??= game.FindApproach(tile, player), dir, player, out _))
                        return new(tile, dir, end, null);
                }
            }
        }
        return span is { Finished: false } && span.Owner == player.Index
            ? new(span.Start, span.Direction, span.End, span) : null;
    }

    // Recheck the actual target rather than the current selection. The
    // player can tap away, receive a plank or cancel the order while listening.
    string BridgeKey(Interface ui, CrossingTarget target)
    {
        if (Environment.TickCount64 >= bridgeUntil || !CanHearBridgeTap(ui)) return "";
        var game = ui.Game;
        var player = ui.Player;
        if (target.Span == null)
        {
            // Some banks offer two crossings. Confirming either one answers
            // the question, even when the other direction is still legal.
            if (game.HasBridgeBank(target.Bank)) return "";
            if (game.CanBuildBridge(target.Bank, target.Direction, player, out var end) ||
                game.BridgeApproaches && game.BridgeSite(target.Bank, target.Direction, player, out _, out _) &&
                game.CanApproach(game.FindApproach(target.Bank, player), target.Direction, player, out end))
                return end == target.End ? "bridgePlan" : "";
            return "";
        }
        var stage = BridgeStage(ui, target);
        return stage.Length > 0 && Bridge.CanSupply(game, game.GetFlagAtPosition(target.Bank)) ? stage : "";
    }

    // Keep an active hint in sync with deliveries without running a supply search on every check.
    static string BridgeStage(Interface ui, CrossingTarget target)
    {
        if (target.Span is not { Finished: false } span || span.Owner != ui.Player.Index ||
            ui.Game.BridgeAt(target.Bank, target.Direction) != span) return "";
        return span.MissingPlanks switch { 0 => "bridgeWork", 1 => "bridgeOne", _ => "bridgeWait" };
    }

    internal string ReadBridgeAdvice()
    {
        if (pendingBridge is not { } target) return "";
        string key = BridgeKey(gui.ActiveViewer.MainInterface, target);
        return key.Length == 0 ? "" : $"{key},{target.Bank}";
    }

}
