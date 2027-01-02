using System;
using System.Collections.Generic;
using System.Numerics;

namespace Wimpeltal.Render;

// Opt-in for renderers that can interpolate light over a masked tile.
internal interface ILitTriangle
{
    void SetWater();
    // `corners` and `edges` describe the surfaces around the face, `shape` its
    // corners in the mask, see TerrainLighting.Surfaces.
    void SetLand(Vector3 plane, float corners, float edges, float shape);
}

internal sealed class TerrainLighting(Map map)
{
    // Reuse the six-neighbour sample across all faces sharing a vertex.
    readonly Dictionary<uint, (float Light, uint Land)> points = new();
    public void Clear() => points.Clear();

    // Land surfaces in the order of the shaders; 4 is water.
    internal static int Surface(Map.Terrain terrain) => terrain switch
    {
        <= Map.Terrain.Water3 => 4,
        <= Map.Terrain.Grass3 => 0,
        <= Map.Terrain.Desert2 => 1,
        <= Map.Terrain.Tundra2 => 2,
        _ => 3
    };

    // The light at a map point, and how many of its six faces are meadow,
    // sand, rock and snow (three bits each).
    (float Light, uint Land) Sample(uint point)
    {
        if (points.TryGetValue(point, out var known)) return known;
        // Light from the lower left. Sample opposite points in the hex grid,
        // using map moves so the lighting also wraps at the world seam.
        uint west = map.MoveLeft(point), north = map.MoveUp(point), northWest = map.MoveUpLeft(point);
        int eastH = (int)map.GetHeight(map.MoveRight(point)), westH = (int)map.GetHeight(west);
        int northH = (int)(map.GetHeight(north) + map.GetHeight(northWest));
        int southH = (int)(map.GetHeight(map.MoveDown(point)) + map.GetHeight(map.MoveDownRight(point)));
        int dx = eastH - westH, dy = northH - southH;
        int curvature = 6 * (int)map.GetHeight(point) - eastH - westH - northH - southH;
        // Meadows follow the same sun as the mountains: a little brighter where the
        // ground faces it, clearly darker where it falls away. The wider sample
        // draws the hill as a whole and keeps single bumps quiet.
        uint east2 = map.MoveRight(map.MoveRight(point)), west2 = map.MoveLeft(west);
        uint north2 = map.MoveUp(northWest), south2 = map.MoveDown(map.MoveDownRight(point));
        float hillX = .6f * dx + .2f * ((int)map.GetHeight(east2) - (int)map.GetHeight(west2));
        float hillY = .6f * dy + .4f * ((int)map.GetHeight(north2) - (int)map.GetHeight(south2));
        float value = .052f * hillX + .024f * hillY + Math.Clamp(.009f * curvature, -.09f, .05f);
        value = value > 0 ? Math.Min(1 + .85f * value, 1.24f) : Math.Max(1 + value - .6f * value * value, .5f);

        // Weight the relief by the six incident faces so the rock/grass boundary
        // shares the same light. Convex ridges catch light, gullies stay cool.
        static uint One(Map.Terrain terrain) => terrain <= Map.Terrain.Water3 ? 0 : 1u << 3 * Surface(terrain);
        uint land = One(map.TypeUp(point)) + One(map.TypeDown(point)) +
            One(map.TypeDown(west)) + One(map.TypeUp(north)) +
            One(map.TypeUp(northWest)) + One(map.TypeDown(northWest));
        uint rock = (land >> 6 & 7) + (land >> 9);
        if (rock > 0)
        {
            float exposure = .045f * dx + .021f * dy;
            float incline = (dx * dx + .33f * dy * dy) * .0022f;
            float ridge = Math.Clamp(.017f * curvature, -.19f, .13f);
            float relief = Math.Clamp(1 + exposure - incline + ridge, .53f, 1.23f);
            value += (relief - value) * (rock / 6f);
        }
        points.Add(point, (value, land));
        return (value, land);
    }

    // What the shader needs to let surfaces meet along a soft, weathered line:
    // the faces around the three corners, its own surface and the three across
    // the edges. Both faces at an edge derive the same mixture there, so there
    // is no seam. Whole numbers below 2^24 pass through a float unchanged.
    public (float Corners, float Edges) Surfaces(uint apex, uint left, Map.Terrain own,
        Map.Terrain acrossLeft, Map.Terrain acrossRight, Map.Terrain acrossBase)
    {
        uint self = (uint)Surface(own);
        // A bank keeps its own surface to the waterline.
        uint Near(Map.Terrain terrain) => terrain <= Map.Terrain.Water3 ? self : (uint)Surface(terrain);
        return (Sample(apex).Land | Sample(left).Land << 12,
            Sample(map.MoveRight(left)).Land | self << 12 | Near(acrossLeft) << 15 |
            Near(acrossRight) << 18 | Near(acrossBase) << 21);
    }

    // Solve L(x,y) = origin + dx*x + dy*y in local mask pixels. The apex
    // is at half width. The other two corners can have different heights.
    public Vector3 Plane(uint apex, uint left, int apexY, int leftY, int rightY)
    {
        float a = Sample(apex).Light, l = Sample(left).Light, r = Sample(map.MoveRight(left)).Light;
        float dy = (l + r - 2 * a) / (leftY + rightY);
        float dx = (r - l - (rightY - leftY) * dy) / RenderMap.TILE_WIDTH;
        return new(a - dx * (RenderMap.TILE_WIDTH / 2) - dy * apexY, dx, dy);
    }
}
