using System;
using System.Collections.Generic;
using System.Numerics;

namespace Wimpeltal.Render;

// Opt-in for renderers that can interpolate light over a masked tile.
internal interface ILitTriangle
{
    void SetLighting(Vector3 plane, bool meadow);
}

internal sealed class TerrainLighting(Map map)
{
    // Reuse the six-neighbour sample across all faces sharing a vertex.
    readonly Dictionary<uint, float> lights = new();
    public void Clear() => lights.Clear();

    float Light(uint point)
    {
        if (lights.TryGetValue(point, out float value)) return value;
        // Light from the lower left. Sample opposite points in the hex grid,
        // using map moves so the lighting also wraps at the world seam.
        uint west = map.MoveLeft(point), north = map.MoveUp(point), northWest = map.MoveUpLeft(point);
        int eastH = (int)map.GetHeight(map.MoveRight(point)), westH = (int)map.GetHeight(west);
        int northH = (int)(map.GetHeight(north) + map.GetHeight(northWest));
        int southH = (int)(map.GetHeight(map.MoveDown(point)) + map.GetHeight(map.MoveDownRight(point)));
        int dx = eastH - westH, dy = northH - southH;
        int curvature = 6 * (int)map.GetHeight(point) - eastH - westH - northH - southH;
        // Meadows follow the same sun as the mountains, only softer: bright where
        // the ground faces it, clearly darker where it falls away.
        value = Math.Clamp(1 + .034f * dx + .016f * dy - (dx * dx + .33f * dy * dy) * .0013f +
            Math.Clamp(.011f * curvature, -.11f, .07f), .62f, 1.17f);

        // Weight the relief by the six incident faces so the rock/grass boundary
        // shares the same light. Convex ridges catch light, gullies stay cool.
        static int Alpine(Map.Terrain terrain) => terrain >= Map.Terrain.Tundra0 ? 1 : 0;
        int rock = Alpine(map.TypeUp(point)) + Alpine(map.TypeDown(point)) +
            Alpine(map.TypeDown(west)) + Alpine(map.TypeUp(north)) +
            Alpine(map.TypeUp(northWest)) + Alpine(map.TypeDown(northWest));
        if (rock > 0)
        {
            float exposure = .045f * dx + .021f * dy;
            float incline = (dx * dx + .33f * dy * dy) * .0022f;
            float ridge = Math.Clamp(.017f * curvature, -.19f, .13f);
            float relief = Math.Clamp(1 + exposure - incline + ridge, .53f, 1.23f);
            value += (relief - value) * (rock / 6f);
        }
        lights.Add(point, value);
        return value;
    }

    // Solve L(x,y) = origin + dx*x + dy*y in local mask pixels. The apex
    // is at half width. The other two corners can have different heights.
    public Vector3 Plane(uint apex, uint left, int apexY, int leftY, int rightY)
    {
        float a = Light(apex), l = Light(left), r = Light(map.MoveRight(left));
        float dy = (l + r - 2 * a) / (leftY + rightY);
        float dx = (r - l - (rightY - leftY) * dy) / RenderMap.TILE_WIDTH;
        return new(a - dx * (RenderMap.TILE_WIDTH / 2) - dy * apexY, dx, dy);
    }
}
