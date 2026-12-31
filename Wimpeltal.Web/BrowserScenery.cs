using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("scenery", Module)]
    internal static partial void Scenery(float x, float y, float scale, bool paused);
    [JSImport("sceneryMaterials", Module)]
    internal static partial void SceneryMaterials(double[] places);
    [JSImport("sceneryPlants", Module)]
    internal static partial void SceneryPlants([JSMarshalAs<JSType.MemoryView>] Span<byte> plants);
}

// What the high graphics level (splendour.js) needs to know about the map.
// Nothing here runs on eco, medium or a weak device.
internal sealed partial class BrowserView
{
    // The buffered ground reaches further beyond the edges of the view, so
    // that banks and borders keep their shape while the map pans.
    internal bool RichGround { get; private set; }
    Dictionary<Position, uint> bankPlants;
    float[] plantBatch = [];
    (RenderMap Map, uint Origin, uint Revision) plantView;

    void UpdateScenery(bool rich, float scale)
    {
        rich &= RoadGame?.Map.RenderMap != null;
        if (rich != RichGround)
        {
            RichGround = rich;
            ((BrowserLayer)layers[Layer.Landscape]).InvalidateGround();
            plantView = default;
        }
        if (!rich) return;
        if (bankPlants == null)
        {
            // Neutral rock, snow, sand and water, see RenderMap.LightTile.
            var ground = TextureAtlasManager.Instance.GetOrCreate(Layer.Landscape);
            ReadOnlySpan<uint> sprites = [12, 20, 28, 32];
            var places = new double[8];
            for (int i = 0; i < 4; i++)
            {
                var offset = ground.GetOffset(sprites[i]);
                places[2 * i] = offset.X;
                places[2 * i + 1] = offset.Y;
            }
            BrowserInterop.SceneryMaterials(places);
            var banks = TextureAtlasManager.Instance.GetOrCreate(Layer.Waves);
            bankPlants = new();
            for (uint i = 0; i < 30 * WebAssets.BendVariants; i++)
                bankPlants[banks.GetOffset(WebAssets.BendStart + i)] = i;
        }
        BrowserInterop.Scenery(GroundOrigin.X, GroundOrigin.Y, scale, gui.IsGamePaused);
        // UpdateShore has just placed the banks of this view.
        var state = (shoreMap, shoreOrigin, shoreRevision);
        if (plantView == state) return;
        plantView = state;
        if (plantBatch.Length < shore.Count * 4) plantBatch = new float[shore.Count * 4];
        int used = 0;
        foreach (var node in shore)
        {
            if (!node.Visible || !bankPlants.TryGetValue(node.TextureAtlasOffset, out uint variant)) continue;
            plantBatch[used++] = node.X;
            plantBatch[used++] = node.Y;
            plantBatch[used++] = variant;
            // Neighbours bend one after another; a tile keeps its phase while panning.
            plantBatch[used++] = (node.X + GroundOrigin.X) % 1024 * .031f + (node.Y + GroundOrigin.Y) % 1280 * .017f;
        }
        BrowserInterop.SceneryPlants(MemoryMarshal.AsBytes(plantBatch.AsSpan(0, used)));
    }
}
