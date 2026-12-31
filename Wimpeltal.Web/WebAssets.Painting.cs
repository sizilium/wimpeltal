using Wimpeltal.Render;
using Wimpeltal.Data;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    readonly Dictionary<(int Sheet, int Cell, int Width, int Height, bool Mirror), byte[]> paintedSprites = new();

    readonly Dictionary<uint, (int Width, byte[] Alpha)> buildingMasks = new();

    // Texture uploads own the final pixels. Keep only the compact hit masks.
    internal void ReleasePaintingCache()
    {
        paintedSprites.Clear();
        materials.Clear();
    }

    bool IBuildingMotion.BuildingPixel(uint image, int x, int y, int rowsMissing)
    {
        if (!buildingMasks.TryGetValue(image, out var mask)) return false;
        int offset = y * mask.Width + x;
        if ((uint)offset >= mask.Alpha.Length) return false;
        bool painted = mask.Alpha[offset] >= 96;
        if (rowsMissing <= 0) return painted;
        if (!siteSteps.TryGetValue(image, out var plan)) return painted && y >= rowsMissing;
        int height = mask.Alpha.Length / mask.Width;
        int progress = 255 * (height - rowsMissing);
        return plan.First[offset] * height <= progress &&
            (painted || plan.Until != null && progress < plan.Until[offset] * height);
    }

    // Each construction plan is shared by all sites, including the eight
    // recolourings of the keep. Only freestanding supports need an end
    // step for picking where they extend beyond the final silhouette.
    const uint PlanStart = 50000;
    readonly Dictionary<uint, (byte[] First, byte[] Until)> siteSteps = new();
    readonly Dictionary<uint, (uint Host, int X)> frameMasks = new();
    internal Dictionary<Position, Position> PlanOffsets()
    {
        var atlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings);
        var offsets = new Dictionary<Position, Position>();
        foreach (var id in siteSteps.Keys)
        {
            if (frameMasks.TryGetValue(id, out var slot))
            {
                var origin = atlas.GetOffset(PlanStart + slot.Host);
                offsets[atlas.GetOffset(id)] = new Position(origin.X + slot.X / ((BrowserTexture)atlas.Texture).Density, origin.Y);
            }
            else offsets[atlas.GetOffset(id)] = atlas.GetOffset(PlanStart + id);
        }
        for (uint player = 0; player < Game.PlayerCapacity; ++player)
            offsets[atlas.GetOffset(CastleStart + player)] = atlas.GetOffset(PlanStart + 0xb2);
        return offsets;
    }

    async Task AddConstructionPlans(TextureAtlasManager atlases, Func<Task> pause)
    {
        // A 2x interior below a 1x timing mask leaves its upper right
        // quadrant free. Put matching scaffold masks there before upload.
        var plans = new Dictionary<uint, Art>();
        var openings = new List<(uint Id, int X, int Width, int Height)>();
        void Plan(uint id, bool scaffold)
        {
            if (id == 0 || siteSteps.ContainsKey(id) || !buildingMasks.TryGetValue(id, out var mask)) return;
            int height = mask.Alpha.Length / mask.Width;
            var data = BrowserInterop.ConstructionPlan((int)id, mask.Width, height, scaffold);
            var steps = new byte[mask.Alpha.Length];
            // Native elevations sit to the right, double-size below the mask.
            // Empty parts of a truss do not catch a click.
            bool native = data.Length == steps.Length * 8;
            bool inside = data.Length > steps.Length * 4;
            // The blue channel identifies the native and 2x freestanding layouts.
            var until = data[0] is 72 or 144 ? new byte[steps.Length] : null;
            int width = inside ? mask.Width * 2 : mask.Width;
            for (int i = 0; i < steps.Length; i++)
            {
                int p = inside ? i + i / mask.Width * mask.Width : i;
                steps[i] = data[4*p+2];
                if (until != null) until[i] = steps[i];
                if (!inside) continue;
                if (native)
                {
                    if (data[(p + mask.Width) * 4 + 3] >= 96)
                        steps[i] = Math.Min(steps[i], data[4*p+1]);
                    continue;
                }
                int at = (height * width + 2*p) * 4 + 3;
                if (data[at] + data[at+4] + data[at+4*width] + data[at+4*width+4] >= 384)
                    steps[i] = Math.Min(steps[i], data[4*p+1]);
            }
            siteSteps.Add(id, (steps, until));
            // The arena frame owns a floor layer, not just a single mask.
            if (scaffold && !inside)
            {
                int slot = openings.FindIndex(s => s.Width >= width && s.Height >= height);
                if (slot >= 0)
                {
                    var free = openings[slot];
                    openings.RemoveAt(slot);
                    var host = plans[free.Id];
                    for (int row = 0; row < height; row++)
                        data.AsSpan(4 * row * width, 4 * width).CopyTo(host.DetailedPixels.AsSpan(
                            4 * (row * (int)host.Width * 2 + free.X)));
                    frameMasks.Add(id, (free.Id, free.X));
                    return;
                }
            }
            else if (!native)
            {
                int x = (mask.Width + 1) & ~1;
                openings.Add((id, x, width - x, height));
            }
            int rows = inside && !native ? 3 * height : height;
            // Store the plan at its native texel density, even when the
            // surrounding paintings are high resolution. Pad odd edges only.
            int stride = (width + 1) & ~1;
            var plan = new Art(stride / 2, (rows + 1) / 2) { IsPlan = true };
            for (int row = 0; row < rows; ++row)
                data.AsSpan(4 * row * width, 4 * width).CopyTo(plan.DetailedPixels.AsSpan(4 * row * stride));
            plans.Add(id, plan);
        }
        for (int type = 1; type < RenderBuilding.MapBuildingSprite.Length; ++type)
        {
            Plan(RenderBuilding.MapBuildingSprite[type], false);
            Plan(RenderBuilding.FrameIndex((Building.Type)type, true), true);
            await pause();
        }
        for (uint cell = 0; cell < CampaignProject.Count; ++cell)
        {
            Plan(CampaignProject.ArtIndex + cell, false);
            Plan(CampaignProject.ArtIndex + CampaignProject.Count + cell, true);
            await pause();
        }
        foreach (var (id, plan) in plans)
            atlases.AddSprite(Layer.Buildings, PlanStart + id, plan);
    }

    Art PaintedBuilding(int id, uint team)
    {
        var art = CreateBuildingPainting(id, team);
        return WithMask(id, art);
    }

    public override Sprite GetMonument(int cell)
    {
        var facade = MonumentFacade.For(cell);
        var art = new Art(facade.Width, facade.Height) { IsScaffold = cell >= CampaignProject.Count };
        Paint(art, 22, cell, area: (0, 0, facade.Width * 2, facade.Height * 2));
        return WithMask((int)CampaignProject.ArtIndex + cell, art);
    }

    Art WithMask(int id, Art art)
    {
        if (art != null && !buildingMasks.ContainsKey((uint)id))
        {
            int width = (int)art.Width;
            byte[] alpha = new byte[width * (int)art.Height];
            for (int i = 0; i < alpha.Length; i++)
            {
                int p = (i / width * width * 4 + i % width * 2) * 4 + 3;
                int q = p + 8 * width;
                var detail = art.DetailedPixels;
                alpha[i] = (byte)((detail[p] + detail[p+4] + detail[q] + detail[q+4]) / 4);
            }
            buildingMasks.Add((uint)id, (width, alpha));
        }
        return art;
    }

    Art CreateBuildingPainting(int id, uint team)
    {
        var art = MapObject(id, team);
        if (id is >= 0xbc and <= 0xbf)
        {
            PaintMill(art, (id - 0xbc) / 4.0);
            return art;
        }

        var painting = id switch
        {
            (int)CustomSprites.BreweryIndex => (21, 0), (int)CustomSprites.TavernIndex => (21, 1),
            (int)CustomSprites.MerchantIndex => (23, 0), (int)CustomSprites.MerchantFrameIndex => (13, id),
            (int)CustomSprites.BowyerIndex => (24, 0),
            0xb2 => (0, 0), 0x98 => (0, 1), 0x9e => (0, 2),
            (int)CustomSprites.ArenaIndex => (0, 3), (int)CustomSprites.ArenaFrameIndex => (13, id),
            0xc0 => (0, 5), (int)CustomSprites.ResidenceIndex => (0, 9), 0xab => (18, 0),
            (int)CustomSprites.ResidenceOccupiedIndex => (0, 6),
            // Slot 13 paints each timber frame directly at its atlas dimensions.
            >= 0xaf and <= 0xbb or 0xc1 or (int)CustomSprites.LumberjackFrameIndex or (int)CustomSprites.ForesterFrameIndex => (13, id),
            0xa7 => (1, 0), 0xa8 => (1, 1), 0xae => (1, 2), 0xa9 => (1, 3),
            0xa4 => (1, 4), 0xa6 => (1, 5), 0xa5 => (1, 6), 0xa3 => (1, 7), 0xaa => (1, 8),
            0x9a => (2, 0), 0x9b => (2, 1), 0xa2 => (2, 2), 0x9d => (2, 3), 0xa0 => (2, 4),
            0xa1 => (2, 5), 0x9f => (2, 8), 0x9c => (2, 7),
            _ => (-1, -1)
        };
        if (painting.Item1 >= 0)
        {
            // BuildingArt sets the footprint and ground anchor for each
            // scaffold. Empty margins would also delay its construction mask.
            art.IsScaffold = painting.Item1 == 13;
            Paint(art, painting.Item1, painting.Item2, area:
                (0, 0, (int)art.Width * 2, (int)art.Height * 2));
        }
        return art;
    }

    bool Paint(Art art, int sheet, int cell, bool mirror = false, uint? team = null,
        (int X, int Y, int Width, int Height)? area = null, bool keepExisting = false, bool muted = false)
    {
        var (x, y, w, h) = area ?? art.PaintBounds();
        if (w <= 0 || h <= 0)
            return false;
        // The very smallest atlas stays within budget by sampling the tall
        // towers and gatehouses near the compact sheet's native resolution.
        bool detailedMonument = sheet == 22 && !art.IsScaffold && (atlasLimit >= 2048 || art.Height < 84);
        int density = keepExisting || detailedMonument || sheet is 0 or 1 or 2 or 6 or 9 or 10 or 11 or 13 or 14 or 15 or 16 or 18 or 19 or 20 or 21 or 23 or 24 ? 4 : 2;
        int scale = density / 2;
        (x, y, w, h) = (x * scale, y * scale, w * scale, h * scale);
        // The civic atlas keeps slot 0 for the castle in both BuildingArt and
        // the team frames. Sample the dedicated master for both paths.
        bool castle = sheet == 0 && cell == 0;
        if (castle) sheet = 16;
        var key = (sheet, cell, w, h, mirror);
        if (!paintedSprites.TryGetValue(key, out var detail))
        {
            detail = BrowserInterop.PaintedSprite(sheet, cell, w, h, mirror);
            // Each landmark and frame is painted once. The atlas already
            // owns its pixels, so do not retain a second full sheet at boot.
            if (sheet != 22) paintedSprites.Add(key, detail);
        }
        if (detail.Length != w * h * 4)
            return false;
        art.ApplyPainting(x, y, w, h, detail, team, keepExisting, muted, density, castle);
        return true;
    }

    internal sealed partial class Art
    {
        internal bool IsScaffold { get; set; }
        internal bool IsPlan { get; init; }

        internal (int X, int Y, int Width, int Height) PaintBounds()
        {
            int w = (int)Width * 2, h = (int)Height * 2;
            int left = w, right = -1, top = h, bottom = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (DetailedPixels[(y * w + x) * 4 + 3] < 128)
                        continue;
                    left = Math.Min(x, left);
                    top = Math.Min(y, top);
                    right = Math.Max(x, right);
                    bottom = Math.Max(y, bottom);
                }
            }
            return (left, top, right - left + 1, bottom - top + 1);
        }

        internal void ApplyPainting(int x, int y, int w, int h, byte[] detail, uint? team, bool keepExisting, bool muted, int density, bool heraldry = false)
        {
            if (!keepExisting)
            {
                Array.Clear(DetailedPixels);
                Array.Clear(data);
            }

            int width = (int)Width * density;
            if (density == 4 && (!keepExisting || ZoomPixels == null))
                ZoomPixels = new byte[width * (int)Height * density * 4];
            for (int row = 0; row < h; row++)
            {
                for (int column = 0; column < w; column++)
                {
                    int source = (row * w + column) * 4;
                    byte alpha = detail[source + 3];
                    if (alpha == 0)
                        continue;
                    int blue = detail[source], green = detail[source + 1], red = detail[source + 2];
                    // Match the pennants, both hangings and the enamel on the crest.
                    // Coordinates are relative to the alpha crop of main-castle.webp.
                    if (team is uint teamColor && (heraldry
                        ? row >= h * .55 && (blue > red * 1.22 && blue > green + 7 ||
                          row >= h * .685 && row <= h * .86 &&
                          ((column >= w * .215 && column <= w * .286) ||
                           (column >= w * .512 && column <= w * .582)) &&
                          red - green > 54 && red > green * 2.1 && red > blue * 1.8)
                        : blue - green >= 10 && blue - red >= 22))
                        (red, green, blue) = MatchTeamLight(teamColor, red, green, blue);
                    else if (heraldry && red >= green && green > blue)
                    {
                        // Neutral limestone, preserving the red roof tiles, banners and ivy.
                        int weight = Math.Clamp(155 - (red - green), 24, 84);
                        int stone = (red + 2 * green + blue) / 4;
                        red = (red * (100 - weight) + stone * weight) / 100;
                        green = (green * (100 - weight) + stone * weight) / 100;
                        blue = (blue * (100 - weight) + stone * weight) / 100;
                    }
                    if (muted)
                    {
                        int grey = (red * 2 + green * 6 + blue * 2) / 15;
                        (red, green, blue) = (grey, grey + 8, grey + 12);
                    }

                    int dx = x + column, dy = y + row;
                    if (dx >= width || dy >= Height * density)
                        continue;
                    if (keepExisting && alpha < 255)
                    {
                        int dest = (dy * width + dx) * 4;
                        int Blend(int channel, int value) =>
                            (value * alpha + ZoomPixels[dest + channel] * (255 - alpha) + 127) / 255;
                        (red, green, blue) = (Blend(2, red), Blend(1, green), Blend(0, blue));
                        alpha = 255;
                    }
                    uint rgb = (uint)(red << 16 | green << 8 | blue);
                    if (density == 4)
                    {
                        Write(ZoomPixels, width, dx, dy, rgb, alpha);
                        if ((dx & 1) != 0 || (dy & 1) != 0)
                            continue;
                        dx /= 2;
                        dy /= 2;
                    }
                    HighDot(dx, dy, rgb, alpha);
                    if ((dx & 1) == 0 && (dy & 1) == 0)
                        Write(data, (int)Width, dx / 2, dy / 2, rgb, alpha);
                }
            }
        }

        static (int Red, int Green, int Blue) MatchTeamLight(uint team, int red, int green, int blue)
        {
            double brightness = (red * 2 + green * 6 + blue * 2) / 2550.0;
            int Channel(int shift)
            {
                double value = (team >> shift) & 255;
                return (int)Math.Clamp(brightness < .45
                    ? value * (.32 + 1.51 * brightness)
                    : value + (255 - value) * ((brightness - .45) * 1.15), 0, 255);
            }

            return (Channel(16), Channel(8), Channel(0));
        }
    }
}
