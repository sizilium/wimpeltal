using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    // Waves use atlas entries 0..18. Each shoreline has three axes,
    // two sides and six variations. See landscapePixels in landscape.js.
    internal const int ShoreWidth = 38, ShoreHeight = 42;
    internal const uint ShoreStart = 32, ShoreVariants = 6;
    internal const uint BendStart = ShoreStart + 6 * ShoreVariants, BendVariants = 2;

    internal static void AddShoreArtwork(TextureAtlasManager atlas)
    {
        for (int i = 0; i < 6 * ShoreVariants; i++)
            atlas.AddSprite(Layer.Waves, ShoreStart + (uint)i,
                Landscape(-100 - i, ShoreWidth, ShoreHeight, 0, 0));
        // Six starting rays, each bordering one to five wet triangles.
        for (int i = 0; i < 6 * 5 * BendVariants; i++)
            atlas.AddSprite(Layer.Waves, BendStart + (uint)i,
                Landscape(-300 - i, ShoreWidth, ShoreHeight, 0, 0));
    }
}

internal sealed partial class BrowserView
{
    readonly List<BrowserNode> shore = new();
    RenderMap shoreMap;
    uint shoreOrigin, shoreRevision;
    bool roundedShore;

    // Like the waves, these nodes cover the virtual viewport, including
    // wrapped edges. Sub-tile pan and zoom use the normal layer transform.
    void UpdateShore(Map map, bool rounded)
    {
        var render = map?.RenderMap;
        var origin = render?.GetMapOffset() ?? 0;
        uint revision = map?.TerrainRevision ?? 0;
        if (shoreMap == render && shoreOrigin == origin && shoreRevision == revision && roundedShore == rounded) return;
        roundedShore = rounded;
        shoreRevision = revision;
        if (shoreMap != render)
        {
            // The new map attaches a fresh set of waves. Draw plants last.
            foreach (var old in shore) old.Delete();
            shore.Clear();
            shoreMap = render;
        }
        if (render == null) return;
        shoreOrigin = origin;
        int count = 0;
        var atlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Waves);
        var waves = layers[Layer.Waves];
        const int width = RenderMap.TILE_WIDTH, height = RenderMap.TILE_HEIGHT;
        int parity = (int)(render.ScrollY & 1);
        for (int row = -1; row <= VirtualScreen.Size.Height / height + 2; row++)
        {
            int skew = (row + parity) >> 1;
            uint pos = map.PositionAdd(origin, skew - 1, row);
            int startX = -width - ((row + parity) & 1) * width / 2;
            for (int x = startX; x <= VirtualScreen.Size.Width + 2 * width; x += width, pos = map.MoveRight(pos))
            {
                bool up = Wet(map.TypeUp(pos)), down = Wet(map.TypeDown(pos));
                // The two triangles sharing each positive edge, as in Map.RoadSegmentInWater.
                bool above = Wet(map.TypeUp(map.MoveUp(pos)));
                bool left = Wet(map.TypeDown(map.MoveLeft(pos)));
                // Land meets land in the ground shader (landShares). The sea brings its own beaches and surf, see sea.js.
                bool sea = map.IsSalt(pos);
                if (rounded && !sea) Bends(pos, x, row * height, down, up, left, above);
                if (rounded) continue;
                if (down != above) Bank(pos, x, row * height, 0, down);
                if (up != down) Bank(pos, x, row * height, 1, up);
                if (up != left) Bank(pos, x, row * height, 2, left);
            }
        }
        for (int i = count; i < shore.Count; i++) shore[i].Visible = false;

        static bool Wet(Map.Terrain type) => type <= Map.Terrain.Water3;

        void Bends(uint tile, int x, int y, bool down, bool up, bool left, bool above)
        {
            // Clockwise from the right ray. Each wet run owns the two adjacent
            // half-edges, even when lakes touch at a point.
            uint back = map.MoveUpLeft(tile);
            int wet = (down ? 1 : 0) | (up ? 2 : 0) | (left ? 4 : 0) |
                (map.TypeUp(back) <= Map.Terrain.Water3 ? 8 : 0) |
                (map.TypeDown(back) <= Map.Terrain.Water3 ? 16 : 0) | (above ? 32 : 0);
            if (wet is 0 or 63) return;
            for (int ray = 0; ray < 6; ++ray)
            {
                if (!Water(ray) || Water(ray + 5)) continue;
                int span = 1;
                while (Water(ray + span)) ++span;
                uint bend = (uint)(ray * 5 + span - 1);
                Place(tile, x, y, (uint)ray,
                    WebAssets.BendStart + bend * WebAssets.BendVariants, WebAssets.BendVariants);
            }
            bool Water(int sector) => (wet & (1 << (sector % 6))) != 0;
        }

        void Bank(uint tile, int x, int y, uint axis, bool wetSide)
        {
            int dx = axis == 0 ? width : axis == 1 ? width / 2 : -width / 2;
            int dy = axis == 0 ? 0 : height;
            if (map.IsSalt(tile) || map.IsSalt(map.Move(tile, (Direction)axis))) return;
            uint edge = 2 * axis + (wetSide ? 1u : 0u);
            Place(tile, x + dx / 2, y + dy / 2, axis,
                WebAssets.ShoreStart + edge * WebAssets.ShoreVariants, WebAssets.ShoreVariants);
        }

        void Place(uint tile, int x, int y, uint axis, uint start, uint variants)
        {
            uint hash = unchecked(tile * 2654435761u + axis * 2246822519u);
            uint variant = ((hash >> 13) ^ hash) % variants;
            if (count == shore.Count)
                shore.Add(new BrowserNode(WebAssets.ShoreWidth, WebAssets.ShoreHeight) { Layer = waves });
            var node = shore[count++];
            node.TextureAtlasOffset = atlas.GetOffset(start + variant);
            node.X = x - WebAssets.ShoreWidth / 2;
            node.Y = y - 4 * (int)map.GetHeight(tile) - WebAssets.ShoreHeight / 2;
            node.Visible = true;
        }
    }
}
