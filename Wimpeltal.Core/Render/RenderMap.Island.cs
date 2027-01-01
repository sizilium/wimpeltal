using System;

namespace Wimpeltal.Render;

// The camera of an island ends where the map ends. An endless world is never clamped.
internal partial class RenderMap
{
    double visibleWidth, visibleHeight;

    // The part of the virtual screen that is really shown, in map units.
    internal void ShowArea(double width, double height)
    {
        if (!map.Island || width == visibleWidth && height == visibleHeight) return;
        visibleWidth = width;
        visibleHeight = height;
        MoveCamera(0, 0);
    }

    // The upper left corner of the virtual screen in the picture of the whole
    // map, which begins at 0, 0. It may lie outside: a zoomed view is smaller.
    internal (double X, double Y) PictureOrigin()
    {
        var (x, y) = CameraCentre();
        return (x - viewportSize.Width / 2, y - viewportSize.Height / 2);
    }

    (double X, double Y) CameraCentre() => PictureCentre(
        ScrollX * (double)TILE_WIDTH + pan.X + viewportSize.Width / 2, ScrollY * (double)TILE_HEIGHT + pan.Y + viewportSize.Height / 2,
        (int)map.Columns, (int)map.Rows);

    // One map height further down the rows are staggered by half of their number.
    internal static (double X, double Y) PictureCentre(double x, double y, int columns, int rows)
    {
        double width = columns * TILE_WIDTH, height = rows * TILE_HEIGHT, turns = Math.Floor(y / height);
        x += turns * rows * TILE_WIDTH / 2;
        return (x - Math.Floor(x / width) * width, y - turns * height);
    }

    // A view wider than the map shows its middle.
    internal static double KeepInside(double centre, double length, double visible) =>
        visible >= length ? length / 2 : Math.Clamp(centre, visible / 2, length - visible / 2);

    bool MoveCamera(double dx, double dy)
    {
        var (x, y) = CameraCentre();
        double zoom = Math.Max(1, ZoomFactor);
        x = KeepInside(x + dx, map.Columns * TILE_WIDTH, visibleWidth > 0 ? visibleWidth : viewportSize.Width / zoom);
        y = KeepInside(y + dy, map.Rows * TILE_HEIGHT, visibleHeight > 0 ? visibleHeight : viewportSize.Height / zoom);
        uint column = ScrollX, row = ScrollY;
        pan = default;
        var (columns, rows) = pan.Move(x - viewportSize.Width / 2, y - viewportSize.Height / 2);
        SetScrollPosition(columns, rows);
        return ScrollX != column || ScrollY != row;
    }
}
