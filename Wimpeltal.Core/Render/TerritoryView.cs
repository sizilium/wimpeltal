using System;
using System.Collections.Generic;

namespace Wimpeltal.Render;

// Same map transform and crop as the renderer. Each opaque HUD rectangle
// is given in logical screen coordinates (left, top, right, bottom).
internal readonly record struct TerritoryView(double OriginX, double OriginY, double Scale,
    int Width, int Height, int CropX, int CropY, double[] Overlays, IReadOnlyList<Position> Repeats)
{
    internal bool Visible(int x, int y, int width = 1, int height = 1)
    {
        if (Intersects(x, y, width, height)) return true;
        for (int i = 0; i < Repeats.Count; i++)
            if (Intersects(x + Repeats[i].X, y + Repeats[i].Y, width, height)) return true;
        return false;
    }

    bool Intersects(int x, int y, int width, int height)
    {
        double left = Math.Max(CropX, OriginX + x * Scale);
        double right = Math.Min(Width - CropX, OriginX + (x + width) * Scale);
        double top = Math.Max(CropY, OriginY + y * Scale);
        double bottom = Math.Min(Height - CropY, OriginY + (y + height) * Scale);
        if (left >= right || top >= bottom) return false;
        for (int i = 0; i + 3 < Overlays.Length; i += 4)
            if (left >= Overlays[i] && top >= Overlays[i+1] && right <= Overlays[i+2] && bottom <= Overlays[i+3])
                return false;
        return true;
    }
}
