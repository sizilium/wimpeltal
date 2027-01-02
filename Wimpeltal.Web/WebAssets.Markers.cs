using System.Runtime.InteropServices.JavaScript;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    // The core reserves game objects 31..52 for the build layer. Slot 45,
    // between road undo and the flag, is unused by the tile lookup.
    internal const int CursorFrameIndex = 45;
    internal const int CursorFrameMarginX = 5, CursorFrameMarginY = 4;
    internal const int CursorFrameWidth = 16 + 2 * CursorFrameMarginX;
    internal const int CursorFrameHeight = 16 + 2 * CursorFrameMarginY;

    Art BuildMarker(int id)
    {
        var marker = id switch
        {
            CursorFrameIndex => new Art(CursorFrameWidth, CursorFrameHeight),
            32 => new Art(5, 5, -2, -2),
            _ => new Art(16, 16, -8, -13)
        };

        // The same pole, folds and light as the actual map flag. Use warm
        // cloth to distinguish a proposed entrance from a team's flag.
        // Occupied tiles already show the real object. Keep only the
        // selection ring so it cannot hide a carrier at the flag.
        if (id == 50) return marker;
        if (id == 46 && Paint(marker, 10, 1, team: 0xe44c23u,
            area: (14, 0, 18, 28)))
            return marker;

        const int density = 4;
        int width = (int)marker.Width * density, height = (int)marker.Height * density;
        marker.ApplyPainting(0, 0, width, height, BrowserInterop.MarkerPixels(id, width, height),
            null, false, false, density);
        return marker;
    }
}

internal static partial class BrowserInterop
{
    [JSImport("fishFrame", Module)]
    internal static partial byte[] FishFrame(int size, double angle);

    [JSImport("markerPixels", Module)]
    internal static partial byte[] MarkerPixels(int id, int width, int height);
}
