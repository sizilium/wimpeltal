using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("drawNaps", Module)]
    internal static partial void DrawNaps(float scale, int height, [JSMarshalAs<JSType.MemoryView>] Span<byte> miners);
}

// A paused mine shows its miner asleep beside the entrance (miner-nap.js).
// RenderSerf hides the worker itself while the mine is paused.
internal sealed partial class BrowserView
{
    const int NapX = -15, NapY = 7;
    readonly List<float> naps = new();

    void AddNap(Building mine, RenderMap render, float scale)
    {
        // The pause belongs to the mine even before its worker arrives.
        // Never duplicate a miner who is carrying ore or visiting the inn.
        bool seated = mine.AssignedWorker is { SerfState: Serf.State.Mining, IsVisitingTavern: false };
        var screen = VirtualScreen.Size;
        var repeats = render.RepeatOffsets;
        var (x, y) = render.CoordinateSpace.ViewCoordinates(mine.Position);
        x += RoadCurve.FoundationX(mine.BuildingType) + NapX;
        y += RoadCurve.FoundationY(mine) + NapY;
        var color = RoadGame.GetPlayer(mine.Player).Color;
        for (int n = -1; n < repeats.Count; n++)
        {
            float wx = x + (n < 0 ? 0 : repeats[n].X), wy = y + (n < 0 ? 0 : repeats[n].Y);
            float sx = wx * scale + MapScreenX, sy = wy * scale + MapScreenY;
            if (sx < CropX - 30 * scale || sx > screen.Width - CropX + 30 * scale ||
                sy < CropY - 10 * scale || sy > screen.Height - CropY + 40 * scale) continue;
            naps.Add(sx);
            naps.Add(sy);
            naps.Add(.05f + (wy + 9) * .00001f);
            naps.Add((RoadGame.SimulationTicks + mine.Index * 97) % 36000 / 100f);
            naps.Add(seated ? color.Red << 16 | color.Green << 8 | color.Blue : -1);
        }
    }
}
