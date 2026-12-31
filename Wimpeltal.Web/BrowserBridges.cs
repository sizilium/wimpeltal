using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Microsoft.JSInterop;
using Wimpeltal.UI;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("drawBridges", Module)]
    internal static partial void DrawBridges(float zoom, int height, bool shadows,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> spans);

    [JSImport("bridgeCursor", Module)]
    internal static partial void BridgeCursor(int start, float zoom,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> markers);
}

public static partial class BrowserGame
{
    [JSInvokable]
    public static bool BridgeAction(uint start, int direction, uint end, bool remove) =>
        view?.BridgeAction(start, direction, end, remove) == true;
}

internal sealed partial class BrowserView
{
    readonly record struct BridgePose(float X, float Y, float Dx, float Dy, float Depth, float Progress);
    readonly record struct BridgeMarker(float X, float Y, float Dx, float Dy, float Direction, float End, float Mode);
    readonly List<BridgePose> bridgePoses = new();
    readonly List<BridgeMarker> bridgeMarkers = new();

    static bool AtBank(Interface ui) =>
        ui?.PanelBar?.ExternalPanelVisible == true && ui.AccessRights == Viewer.Access.Player &&
        ui.Player != null && ui.Game.TakesOrders(ui.Player) && ui.PopupBox?.Displayed != true &&
        ui.MapCursorPosition < ui.Game.Map.TileCount && ui.Game.Map.GetOwner(ui.MapCursorPosition) == ui.Player.Index &&
        !ui.Game.Map.IsInWater(ui.MapCursorPosition);

    Game approachGame;
    uint approachBank, approachTick;
    Road autoRoad;

    bool Crossing(Interface ui, Direction dir, out uint end, out Road approach, bool pressed = false)
    {
        var game = ui.Game;
        uint bank = ui.MapCursorPosition;
        approach = null;
        end = Global.INVALID_MAPPOS;
        if (!game.Unlocked(Game.Lessons.Bridges) || !game.Map.IsInWater(game.Map.Move(bank, dir))) return false;
        var draft = ui.IsBuildingRoad && ui.GetBuildingRoad().Length > 0;
        if (!draft && game.CanBuildBridge(bank, dir, ui.Player, out end)) return true;
        if (!game.BridgeApproaches || !game.BridgeSite(bank, dir, ui.Player, out _, out _)) return false;
        // Bound pathfinding while holding the cursor still. Recheck the
        // actual path and both banks before an order leaves the client.
        if (!draft && (pressed || game != approachGame || bank != approachBank || game.ConstTick - approachTick >= 15))
        {
            approachGame = game;
            approachBank = bank;
            approachTick = game.ConstTick;
            autoRoad = game.FindApproach(bank, ui.Player);
        }
        approach = draft ? ui.GetBuildingRoad() : autoRoad;
        return game.CanApproach(approach, dir, ui.Player, out end);
    }

    // Revalidate both ends after the press. The far flag or even the selected
    // game may have changed between the last painted frame and activation.
    (Game Game, uint Start, Direction Direction, uint End, bool ContinueRoad)? bridgeCursorOrder;

    // A queued crossing has no far flag yet. Only follow our own confirmed
    // order, and never take the cursor back after the player has moved on.
    bool FollowBridge(Interface ui)
    {
        if (bridgeCursorOrder is not { } order || ui.Game != order.Game ||
            ui.Game.BridgeAt(order.Start, order.Direction) is not { } span ||
            span.Owner != ui.Player.Index || span.End != order.End) return false;
        bridgeCursorOrder = null;
        if (ui.MapCursorPosition != order.Start || ui.IsBuildingRoad) return false;
        ui.UpdateMapCursorPosition(order.End);
        if (order.ContinueRoad) ui.BuildRoadBegin();
        return true;
    }

    internal bool BridgeAction(uint start, int direction, uint end, bool remove)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (direction is < 0 or > 5 || !AtBank(ui) || ui.Game != RoadGame ||
            ui.MapCursorPosition != start) return false;
        var dir = (Direction)direction;
        GameManager.Instance.ContinuePlaying();
        if (remove)
            return ui.Game.BridgeAt(start, dir) is { } span && span.Owner == ui.Player.Index &&
                (span.Start == start ? span.End : span.Start) == end && ui.DemolishBridge(dir);
        bool continueRoad = ui.IsBuildingRoad;
        bool built = Crossing(ui, dir, out uint target, out var approach, pressed: true) && target == end &&
            (approach == null ? ui.BuildBridge(dir) : ui.BuildApproach(approach, dir, end));
        if (built)
        {
            bridgeCursorOrder = (ui.Game, start, dir, end, continueRoad);
            if (ui.Game.Online == null) FollowBridge(ui);
            ui.PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
        }
        return built;
    }

    // Project the whole span from one bank, including when it crosses a map seam.
    static (int X, int Y) BridgeDelta(Map map, uint from, uint to)
    {
        int row = map.DistanceY(from, to);
        return (32 * map.DistanceX(from, to) - 16 * row,
            20 * row + 4 * ((int)map.GetHeight(from) - (int)map.GetHeight(to)));
    }

    void UpdateBridgeCursor(Interface ui, float scale)
    {
        if (bridgeCursorOrder is { } order && (order.Game != RoadGame ||
            ui?.MapCursorPosition != order.Start || ui.IsBuildingRoad)) bridgeCursorOrder = null;
        if (approachGame != RoadGame) { approachGame = null; autoRoad = null; }
        bool clear = bridgeMarkers.Count != 0;
        bridgeMarkers.Clear();
        if (AtBank(ui) && ui.Game.Map.RenderMap is { } map)
        {
            uint from = ui.MapCursorPosition;
            bool approachShown = false;
            var (x, y) = map.CoordinateSpace.ViewCoordinates(from);
            for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
            {
                var existing = ui.Game.BridgeAt(from, dir);
                uint to;
                Road approach = null;
                if (existing != null)
                {
                    if (existing.Owner != ui.Player.Index || ui.IsBuildingRoad && ui.GetBuildingRoad().Length > 0) continue;
                    to = existing.Start == from ? existing.End : existing.Start;
                }
                else if (!Crossing(ui, dir, out to, out approach)) continue;
                var (dx, dy) = BridgeDelta(ui.Game.Map, from, to);
                for (int n = -1; n < map.RepeatOffsets.Count; ++n)
                {
                    float sx = (x + (n < 0 ? 0 : map.RepeatOffsets[n].X)) * scale + MapScreenX;
                    float sy = (y + (n < 0 ? 0 : map.RepeatOffsets[n].Y)) * scale + MapScreenY;
                    if (sx < CropX || sy < CropY || sx > VirtualScreen.Size.Width - CropX ||
                        sy > VirtualScreen.Size.Height - CropY) continue;
                    if (!approachShown && approach != null && !ui.IsBuildingRoad)
                    {
                        uint p = approach.StartPosition;
                        foreach (var step in approach.Directions.Reverse())
                        {
                            uint q = ui.Game.Map.Move(p, step);
                            var (ax, ay) = BridgeDelta(ui.Game.Map, from, p);
                            var (bx, by) = BridgeDelta(ui.Game.Map, p, q);
                            bridgeMarkers.Add(new(sx + ax * scale, sy + ay * scale, bx, by, -1, q, 0));
                            p = q;
                        }
                    }
                    bridgeMarkers.Add(new(sx, sy, dx, dy, (int)dir, to, existing != null ? 1 : ui.IsBuildingRoad && ui.GetBuildingRoad().Length > 0 ? 2 : 0));
                }
                if (approach != null) approachShown = true;
            }
        }
        if (clear || bridgeMarkers.Count != 0)
            BrowserInterop.BridgeCursor((int)(ui?.MapCursorPosition ?? 0), scale,
                MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(bridgeMarkers)));
    }

    void DrawBridges(float scale)
    {
        if (RoadGame?.Map.RenderMap is not { } map || RoadGame.Bridges.Count == 0) return;
        bridgePoses.Clear();
        foreach (var span in RoadGame.Bridges)
        {
            var (x, y) = map.CoordinateSpace.ViewCoordinates(span.Start);
            var (dx, dy) = BridgeDelta(RoadGame.Map, span.Start, span.End);
            for (int n = -1; n < map.RepeatOffsets.Count; ++n)
            {
                float px = x + (n < 0 ? 0 : map.RepeatOffsets[n].X);
                float py = y + (n < 0 ? 0 : map.RepeatOffsets[n].Y);
                float sx = px * scale + MapScreenX, sy = py * scale + MapScreenY;
                if (sx + (Math.Max(0, dx) + 18) * scale < CropX ||
                    sy + (Math.Max(0, dy) + 18) * scale < CropY ||
                    sx + (Math.Min(0, dx) - 18) * scale > VirtualScreen.Size.Width - CropX ||
                    sy + (Math.Min(0, dy) - 26) * scale > VirtualScreen.Size.Height - CropY) continue;
                bridgePoses.Add(new(sx, sy, dx, dy, .05f + (py + Math.Max(0, dy)) * .00001f, span.Progress));
            }
        }
        if (bridgePoses.Count > 0) BrowserInterop.DrawBridges(scale, VirtualScreen.Size.Height, ShowShadows,
            MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(bridgePoses)));
    }
}

