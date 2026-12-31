using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    // Positions on the 37 x 40 timber hut and 39 x 84 stone tower. The
    // lower edge of each portrait is behind a sill, never across the railing.
    static readonly (int X, int Y)[] hutWindows = [(4, 15), (18, 16), (11, 15)];
    // Open battlements on the 84 x 84 fortress. Leave the two masts clear.
    static readonly (int X, int Y)[] battlements = [(14, 21), (53, 27), (26, 4), (63, 9)];
    // Three front crenels and two on the receding eastern wall (68 x 109).
    static readonly (int X, int Y)[] castlePosts = [(17, 62), (32, 62), (52, 54), (24, 62), (59, 46)];
    enum Opening { Hut, Gallery, SideGallery, FrontSlit, RightSlit, LeftSlit }
    static readonly (int X, int Y, Opening Opening)[] towerWindows =
        [(15, 26, Opening.Gallery), (23, 25, Opening.Gallery), (7, 24, Opening.SideGallery),
         (15, 42, Opening.FrontSlit), (23, 50, Opening.RightSlit), (8, 49, Opening.LeftSlit)];

    static uint GuardFrame(uint player, bool female, int rank, int direction, Opening opening) =>
        GuardStart + ((((uint)opening * Game.PlayerCapacity + player) * 2 + (female ? 1u : 0u)) * 5 + (uint)rank) * 4 + (uint)direction;

    (uint Frame, int X, int Y, bool CanDrink) IBuildingMotion.WatchPost(Building.Type type, int slot, Serf knight, int tick, bool lookout)
    {
        var (x, y, opening) = type switch
        {
            Building.Type.Hut => (hutWindows[slot].X, hutWindows[slot].Y, Opening.Hut),
            // The new bastions take both front towers. Stand in the two
            // open crenels directly above the shield until the fire is out.
            Building.Type.Fortress when lookout && slot < 2 => (30 + slot * 7, 29, Opening.Gallery),
            Building.Type.Fortress => (battlements[slot].X, battlements[slot].Y, Opening.Hut),
            // Both side posts are behind the new turrets. The central
            // crenel stays free for its usual lookout above the gate.
            Building.Type.Castle when lookout && slot is 2 or 3 => (slot == 2 ? 35 : 26, 28, Opening.FrontSlit),
            Building.Type.Castle when lookout && slot == 4 => (24, 62, Opening.Gallery),
            Building.Type.Castle => (castlePosts[slot].X, castlePosts[slot].Y, Opening.Gallery),
            _ => towerWindows[slot]
        };
        // Stagger scans without consuming the simulation's random stream.
        int phase = (tick + (int)knight.Index * 149) & 511;
        int direction = phase switch
        {
            < 7 or >= 505 => 1,
            < 116 => 0,
            < 182 => 1,
            < 188 => 2,
            < 341 => 3,
            < 435 => 2,
            _ => 1
        };
        bool canDrink = opening is Opening.Gallery or Opening.Hut or Opening.SideGallery;
        if (canDrink && BrowserView.SipTime(knight.Game.SimulationTicks, knight.Index) < 2.6f) direction = 1;
        uint frame = GuardFrame(knight.Player, knight.IsFemale, knight.SerfType - Serf.Type.Knight0, direction, opening);
        return (frame, x, y, canDrink);
    }

    void AddWatchPosts(TextureAtlasManager atlas)
    {
        var kits = new byte[4, Game.PlayerCapacity * 5][];
        for (int player = 0; player < Game.PlayerCapacity; player++)
        for (int sex = 0; sex < 2; sex++)
        for (int direction = 0; direction < 4; direction++)
        {
            // Downsample the actual helmet and face worn on the road. Preserve
            // the same eye line while turning between profile and three-quarter.
            var figure = StandingFigure(2 + sex, direction, TeamColor(player));
            for (int rank = 0; rank < 5; rank++)
            {
                int row = player * 5 + rank;
                var kit = kits[direction, row] ??= BrowserInterop.GuardKit(direction, row);
                var pixels = new byte[24 * 16 * 4];
                for (int y = 0; y < 16; y++)
                for (int x = 0; x < 24; x++)
                {
                    int total = 0, r = 0, g = 0, b = 0;
                    for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int sx = WorkerWidth * 2 - 24 + 2 * x + dx;
                        int sy = y * 2 + dy;
                        int src = (sy * WorkerWidth * 4 + sx) * 4;
                        var source = figure.ZoomPixels;
                        int k = ((y * 2 + dy) * 48 + x * 2 + dx) * 4;
                        int cover = kit[k + 3];
                        int alpha = source[src + 3] * (255 - cover) / 255;
                        total += alpha + cover;
                        b += alpha * source[src] + cover * kit[k];
                        g += alpha * source[src + 1] + cover * kit[k + 1];
                        r += alpha * source[src + 2] + cover * kit[k + 2];
                    }
                    if (total == 0) continue;
                    int dst = (y * 24 + x) * 4;
                    pixels[dst] = (byte)(b / total);
                    pixels[dst + 1] = (byte)(g / total);
                    pixels[dst + 2] = (byte)(r / total);
                    pixels[dst + 3] = (byte)(total / 4);
                }
                foreach (var opening in Enum.GetValues<Opening>())
                {
                    var guard = new Art(6, 4);
                    var detail = opening == Opening.Hut ? pixels : TowerGuard(pixels, opening);
                    guard.ApplyPainting(0, 0, 24, 16, detail, null, false, false, 4);
                    atlas.AddSprite(Layer.Objects, GuardFrame((uint)player, sex == 1, rank, direction, opening), guard);
                }
            }
        }
    }

    // Clip each occupied lookout to its own facet at atlas resolution. The
    // original stonework stays intact in previews and at all vacant posts.
    static byte[] TowerGuard(byte[] face, Opening opening)
    {
        var pixels = new byte[24 * 16 * 4];
        bool stone = opening is Opening.FrontSlit or Opening.RightSlit or Opening.LeftSlit;
        var (centre, halfWidth, slope) = opening switch
        {
            Opening.SideGallery => (13, 8, .32),
            Opening.FrontSlit => (12, 9, 0.0),
            Opening.RightSlit => (13, 8, -.22),
            Opening.LeftSlit => (13, 6, .28),
            _ => (12, 11, 0.0)
        };
        for (int y = 0; y < 16; y++)
        for (int x = 0; x < 24; x++)
        {
            double dx = x + .5 - centre;
            double sill = (stone ? 13 : 15) + dx * slope;
            int offset = (y * 24 + x) * 4;
            if (stone && y >= sill && Math.Abs(dx) <= halfWidth + 1)
            {
                uint color = opening == Opening.RightSlit ? 0xab8e76u : 0xdcc3a2u;
                if (y >= sill + 1) color = 0x715443;
                pixels[offset] = (byte)color;
                pixels[offset + 1] = (byte)(color >> 8);
                pixels[offset + 2] = (byte)(color >> 16);
                pixels[offset + 3] = 235;
                continue;
            }
            double edge = Math.Max(Math.Abs(dx) - halfWidth, y - sill);
            if (stone) edge = Math.Max(edge, Math.Abs(dx) * .62 - y);
            if (edge >= 0) continue;
            // Keep the helmet at the same scale. The jambs hide its edges.
            int source = (y * 24 + x + 12 - centre) * 4;
            int alpha = face[source + 3];
            // Soft shade under the timber roof leaves the open gallery
            // translucent around the helmet. Stone apertures are recessed.
            int shadeAlpha = stone ? 255 : Math.Clamp(96 + 10 * y - (int)(dx * dx), 0, 255);
            int opacity = alpha + shadeAlpha * (255 - alpha) / 255;
            if (opacity == 0) continue;
            for (int channel = 0; channel < 3; channel++)
            {
                int shade = channel == 2 ? 47 : 30;
                pixels[offset + channel] = (byte)((face[source + channel] * alpha + shade * (opacity - alpha)) / opacity);
            }
            pixels[offset + 3] = (byte)(opacity * Math.Min(1, -edge));
        }
        return pixels;
    }
}
