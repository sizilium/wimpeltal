using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("drawSquirrel", Module)]
    internal static partial void DrawSquirrel(double age, float x, float y, float zoom, int facing, float depth, int height, bool nibble);
}

internal sealed partial class BrowserView
{
    ForestRun? squirrel;
    bool nibble;
    double nextRun, runStart;

    void DrawSquirrel(float zoom, bool newMap)
    {
        var map = RoadGame?.Map;
        if (map?.RenderMap == null) return;
        double time = RoadGame.SimulationTicks / (double)(Global.TICKS_PER_SEC * GameState.DEFAULT_GAME_SPEED);
        if (newMap)
        {
            squirrel = null;
            nextRun = time + 6;
        }
        if (squirrel == null && time >= nextRun)
        {
            var center = map.RenderMap.GetCenteredPosition();
            squirrel = ForestRun.Find(map, center, System.Random.Shared.Next(1302));
            nibble = squirrel is { } run && map.TypesWithin(run.Middle, Map.Terrain.Grass0, Map.Terrain.Grass3)
                && System.Random.Shared.Next(3) == 0;
            runStart = time;
            nextRun = time + (squirrel == null ? 5 : System.Random.Shared.Next(26, 49));
        }
        if (squirrel is not { } route) return;
        // Keep ground speed, bounds, tail and fades on the same clip clock.
        double age = (time - runStart) * .82;
        // Stretch only the middle pause. Both running legs retain their stride.
        if (nibble && age > .9)
            age = age < 2.7 ? .9 + (age - .9) / 3 : age - 1.2;
        if (age >= 2.4 || !route.Clear(map))
        {
            squirrel = null;
            return;
        }

        // Project both legs from the middle tile, including across a map seam.
        // A brief sniff in the clearing separates two bursts of three bounds.
        float t = (float)(age < .9 ? age / .9 - 1 : Math.Max(0, (age - 1.5) / .9));
        var dir = t < 0 ? route.Direction.Reverse() : route.Direction;
        var point = map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(route.Middle);
        int rise = (int)map.GetHeight(map.Move(route.Middle, dir)) - (int)map.GetHeight(route.Middle);
        ReadOnlySpan<int> dx = [32, 16, -16, -32, -16, 16];
        ReadOnlySpan<int> dy = [0, 20, 20, 0, -20, -20];
        float x = point.X + Math.Abs(t) * dx[(int)dir];
        float y = point.Y + Math.Abs(t) * (dy[(int)dir] - 4 * rise);
        var screen = VirtualScreen.Size;
        float sx = x * zoom + MapScreenX, sy = y * zoom + MapScreenY;
        if (sx < -10 * zoom || sy < 0 || sx > screen.Width + 10 * zoom || sy > screen.Height + 10 * zoom) return;
        BrowserInterop.DrawSquirrel(age, sx, sy, zoom, Math.Sign(dx[(int)route.Direction]),
            .05f + y * .00001f, screen.Height, nibble);
    }
}
