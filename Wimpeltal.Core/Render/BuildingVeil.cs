using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal.Render;

/// <summary>
/// Fades the buildings that stand in front of the build cursor. Display only:
/// nothing here touches the simulation or the saved game.
/// </summary>
internal sealed class BuildingVeil
{
    internal const float Least = .3f;
    const float FadeMilliseconds = 220;

    readonly Dictionary<Building, float> shares = new();

    internal float Of(Building building) => shares.Count == 0 ? 1 : shares.GetValueOrDefault(building, 1);

    internal void Advance(IReadOnlyCollection<Building> hiding, float milliseconds, Func<Building, RenderBuilding> image)
    {
        if (shares.Count == 0 && hiding.Count == 0) return;
        foreach (var building in hiding) shares.TryAdd(building, 1);
        float step = (1 - Least) * milliseconds / FadeMilliseconds;
        foreach (var (building, share) in shares.ToArray())
        {
            float next = hiding.Contains(building) ? Math.Max(Least, share - step) : Math.Min(1, share + step);
            var picture = image(building);
            if (picture == null || next >= 1 && !hiding.Contains(building)) shares.Remove(building);
            else shares[building] = next;
            // Every frame, as flags, guards and goods come and go meanwhile.
            picture?.SetVeil(next);
        }
    }

    // A tile is hidden when its middle or a good part of its ring is covered.
    static readonly (int X, int Y)[] ring = [(0, 0), (-11, 0), (11, 0), (0, -6), (0, 6)];

    internal static bool Hides(RenderBuilding image, int x, int y)
    {
        int covered = 0;
        for (int i = 0; i < ring.Length; i++)
        {
            // Ground beside or in front of the foundation is never behind it.
            if (!image.HitTest(x + ring[i].X, y + ring[i].Y, out int foot) || y > foot - 10) continue;
            if (i == 0 || ++covered == 2) return true;
        }
        return false;
    }
}
