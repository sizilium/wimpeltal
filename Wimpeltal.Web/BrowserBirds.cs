using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("drawBirds", Module)]
    internal static partial void DrawBirds(double seconds, bool reset, float centerX, float centerY, float scale,
        int width, int height, int worldWidth, int worldHeight);
}

internal sealed partial class BrowserView
{
    void DrawBirds(float scale, bool newMap)
    {
        var map = RoadGame?.Map;
        if (map?.RenderMap == null) return;
        var size = VirtualScreen.Size;
        BrowserInterop.DrawBirds(RoadGame.SimulationTicks / (double)(Global.TICKS_PER_SEC * GameState.DEFAULT_GAME_SPEED),
            newMap, GroundOrigin.X + (size.Width / 2 - MapScreenX) / scale,
            GroundOrigin.Y + (size.Height / 2 - MapScreenY) / scale, scale, size.Width, size.Height,
            (int)map.Columns * RenderMap.TILE_WIDTH, (int)map.Rows * RenderMap.TILE_HEIGHT);
    }
}
