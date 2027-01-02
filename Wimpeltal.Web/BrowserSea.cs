using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("seaMap", Module)]
    internal static partial void SeaMap(int columns, int rows, int level,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> tiles);
    [JSImport("drawSea", Module)]
    internal static partial void DrawSea(double x, double y, double panX, double panY, double scale, bool paused);
    // Between the shadows and the houses, and once more for the smoke above them.
    [JSImport("drawShips", Module)]
    internal static partial void DrawShips(bool smoke);
}

// The sea around an island: one pass over the ground, drawn in sea.js.
internal sealed partial class BrowserView
{
    WeakReference<Map> seaMap;

    void KeepOnIsland()
    {
        if (gui?.ActiveViewer?.MainInterface?.Game?.Map is not { Island: true, RenderMap: { } map }) return;
        float scale = 1 + Zoom * .5f;
        map.ZoomFactor = scale;
        map.ShowArea((VirtualScreen.Size.Width - 2 * CropX) / scale, (VirtualScreen.Size.Height - 2 * CropY) / scale);
    }

    void DrawSea(float scale)
    {
        var map = RoadGame.Map;
        if (seaMap == null || !seaMap.TryGetTarget(out var known) || !ReferenceEquals(known, map))
        {
            seaMap = new(map);
            int columns = (int)map.Columns, rows = (int)map.Rows;
            // Row by row as in the picture: the height, then bit 7 for the sea and the land behind the coast.
            var tiles = new byte[2 * columns * rows];
            for (int row = 0, i = 0; row < rows; row++)
            {
                var pos = map.WrappedPosition(row / 2, row);
                for (int column = 0; column < columns; column++, pos = map.MoveRight(pos))
                {
                    tiles[i++] = (byte)map.GetHeight(pos);
                    tiles[i++] = (byte)((map.IsSalt(pos) ? 128 : 0) | (int)map.TypeUp(pos) << 3 & 0x78 |
                        (map.TypeUp(pos) <= Map.Terrain.Water3 ? 2 : 0) | (map.TypeDown(pos) <= Map.Terrain.Water3 ? 1 : 0));
                }
            }
            BrowserInterop.SeaMap(columns, rows, (int)map.GetHeight(0), tiles);
        }
        var (x, y) = map.RenderMap.PictureOrigin();
        var (panX, panY) = map.RenderMap.ScrollRemainder;
        // MapScreen holds the pan already, aligned to whole pixels.
        BrowserInterop.DrawSea(x - panX, y - panY, MapScreenX, MapScreenY, scale, gui.IsGamePaused);
    }
}
