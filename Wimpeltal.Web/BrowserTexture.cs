using Wimpeltal.Render;
using AssetSprite = Wimpeltal.Data.Sprite;

namespace Wimpeltal.Web;

internal readonly record struct FrameCrop(int Left, int Top, int Right, int Bottom)
{
    public int Horizontal => Left + Right;
    public int Vertical => Top + Bottom;
}

internal sealed class BrowserTexture : Texture
{
    static int nextId;
    public int Id { get; } = ++nextId;
    public override int Width => width;
    public override int Height => height;
    int width;
    int height;
    readonly int density;
    internal int Density => density;
    readonly Dictionary<Position, int> spriteScales;
    readonly Dictionary<Position, FrameCrop> crops;

    public FrameCrop CropAt(Position offset) =>
        crops != null && crops.TryGetValue(offset, out var crop) ? crop : default;

    public BrowserTexture(int width, int height, int density = 1, Dictionary<Position, int> spriteScales = null,
        Dictionary<Position, FrameCrop> crops = null)
    {
        this.density = density;
        this.spriteScales = spriteScales;
        this.crops = crops;
        Resize(width, height);
    }

    public int SourceScale(Position offset) =>
        spriteScales != null && spriteScales.TryGetValue(offset, out int scale) ? scale : 1;

    public void Resize(int newWidth, int newHeight) => (width, height) = (newWidth, newHeight);

    public void Upload(Span<byte> rgba, int firstRow = 0) =>
        BrowserInterop.Texture(Id, width * density, height * density, density, rgba, firstRow);

    internal static uint SwapRedBlue(uint pixel) =>
        (pixel & 0xff00ff00u) | ((pixel & 255u) << 16) | ((pixel >> 16) & 255u);

    byte[] rgba;
    public void UploadBgra(byte[] bgra)
    {
        if (rgba?.Length != bgra.Length) rgba = new byte[bgra.Length];
        var source = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bgra.AsSpan());
        var target = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rgba.AsSpan());
        for (int i = 0; i < source.Length; ++i)
            target[i] = SwapRedBlue(source[i]);
        Upload(rgba);
    }
}

internal sealed class BrowserAtlas : ITextureAtlas
{
    readonly Dictionary<uint, Position> offsets;
    public Texture Texture { get; }

    public BrowserAtlas(Texture texture, Dictionary<uint, Position> offsets) =>
        (Texture, this.offsets) = (texture, offsets);

    public Position GetOffset(uint spriteIndex) => offsets.TryGetValue(spriteIndex, out var position)
        ? new Position(position) : new Position();

    // F4: about 94,000 GetOffset calls per second in a large game (2.3.77
    // measurement), almost all for a picture the sprite already shows.
    public Position OffsetFor(Position current, uint spriteIndex) => offsets.TryGetValue(spriteIndex, out var position)
        ? AtlasOffset.Reuse(current, position.X, position.Y) : AtlasOffset.Reuse(current, 0, 0);
}

internal sealed class BrowserAtlasFactory : ITextureAtlasBuilderFactory, ITextureAtlasBuilder
{
    readonly Layer layer;
    readonly int limit;
    readonly bool fullFrames;
    bool halfPlans;

    public BrowserAtlasFactory(Layer layer = Layer.None)
    {
        this.layer = layer;
        if (layer == Layer.None) return;
        int detail = layer == Layer.Buildings ? BrowserInterop.BuildingDetail() : 2;
        // The compact building atlas stays at 1x. On medium reserve the source
        // resolution just for scaffolds, without doubling every facade and mask.
        limit = detail < 2 ? 1536 : BrowserInterop.AtlasLimit();
        fullFrames = detail == 1;
        halfPlans = layer == Layer.Buildings && limit >= 4096;
    }

    readonly Dictionary<uint, AssetSprite> sprites = new();
    Dictionary<(uint, uint, int, uint), AssetSprite> sealedPoses;
    byte[] sealedScratch;
    ITextureAtlasBuilder ITextureAtlasBuilderFactory.Create() => new BrowserAtlasFactory();
    ITextureAtlasBuilder ITextureAtlasBuilderFactory.Create(Layer target) => new BrowserAtlasFactory(target);
    public void AddSprite(uint index, AssetSprite sprite)
    {
        // Equipment poses are sealed before the next team is painted. Reuse
        // identical rasters now so duplicate pixels do not survive until upload.
        if (layer == Layer.Serfs && limit > 4096 && sprite is WebAssets.Art { PackedRows: true })
            sprite = SharedPose(sprite, sealedPoses ??= new(), ref sealedScratch);
        // These layers receive completed artwork. Their logical dimensions,
        // masks and offsets are retained, but only one raster needs uploading.
        if (layer is Layer.Buildings or Layer.Waves && sprite is WebAssets.Art art)
        {
            if (limit < 2048 && art.ZoomPixels != null && !art.PackedRows && !(fullFrames && art.IsScaffold))
                art.CompactFrame();
            art.SealPose();
        }
        // The compact layout always uses
        // density 1. Resolve completed 4x art with the very same filter
        // FillStrip would use and keep its 2x slot. No change to the UVs.
        else if (limit < 2048 && layer is Layer.Gui or Layer.Objects &&
                 sprite is WebAssets.Art { PackedRows: false, ZoomPixels: not null, DetailedPixels: not null } finished)
            finished.CompactFrame();
        sprites.Add(index, sprite);
    }

    // Different occupations, ranks and directions often share exactly the same
    // painted pose. Only the worker atlas can alias by pixels. In other layers
    // the texture offset can also identify a shadow anchor or a cursor state.
    static AssetSprite SharedPose(AssetSprite sprite, Dictionary<(uint, uint, int, uint), AssetSprite> poses,
        ref byte[] scratch)
    {
        if (poses == null || sprite is not WebAssets.Art art) return sprite;
        // The same frame can arrive as a finished pose or as an untrimmed
        // attachment. Compare pixels in logical order, never the storage format.
        var pixels = art.Raster(ref scratch);
        var words = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels);
        uint hash = 2166136261u;
        int step = Math.Max(1, words.Length / 96);
        for (int i = step / 2; i < words.Length; i += step)
            hash = unchecked((hash ^ words[i]) * 16777619u);
        var key = (sprite.Width, sprite.Height, pixels.Length, hash);
        if (!poses.TryGetValue(key, out var first))
            poses.Add(key, sprite);
        else if (first is WebAssets.Art match && match.DoubleSlot == art.DoubleSlot)
        {
            if (match.PackedRows == art.PackedRows)
            {
                if ((art.ZoomPixels ?? art.DetailedPixels).AsSpan().SequenceEqual(match.ZoomPixels ?? match.DetailedPixels))
                    return first;
            }
            else if (pixels.SequenceEqual(match.Raster(ref scratch)))
                return first;
        }
        return sprite;
    }

    int SlotScale(AssetSprite sprite)
    {
        if (sprite is not WebAssets.Art art) return 1;
        if (art.IsPlan) return halfPlans ? 1 : 2;
        if (fullFrames && art.IsScaffold)
            return art.ZoomPixels != null ? 4 : 2; // Procedural timber or painted monument.
        return art.ZoomPixels != null || art.DoubleSlot ? 2 : 1;
    }

    // Alpha-weight the box filter so transparent edges never bleed.
    internal static void Sample(byte[] bgra, int source, int stride, byte[] pixels, int target, bool swap)
    {
        int next = source + stride;
        int a = bgra[source + 3], b = bgra[source + 7], c = bgra[next + 3], d = bgra[next + 7];
        int sum = a + b + c + d;
        if (sum == 0)
        {
            pixels.AsSpan(target, 4).Clear();
            return;
        }
        for (int i = 0; i < 3; ++i)
            pixels[target + (swap ? 2 - i : i)] = (byte)((bgra[source + i] * a + bgra[source + i + 4] * b +
                bgra[next + i] * c + bgra[next + i + 4] * d + sum / 2) / sum);
        pixels[target + 3] = (byte)((sum + 2) / 4);
    }

    // Never crop terrain, masked tiles or effect sheets. These can use an
    // interior atlas offset, while worker frames are addressed by origin.
    FrameCrop CropOf(AssetSprite sprite)
    {
        if (sprite is not WebAssets.Art art) return default;
        // On eco, prefiltered 2x poses with a double slot already have one
        // source texel per atlas texel. Retain one transparent texel at the
        // edge, as at native density. Downsampled poses need the wider rim.
        bool native = limit >= 16384 || (limit < 2048 && art.DoubleSlot && art.ZoomPixels == null);
        return native ? art.NativeCrop : art.Crop;
    }

    public ITextureAtlas Create()
    {
        sealedPoses = null;
        sealedScratch = null;
        // Size the atlas from the unique footprints, including the second scale of HD sprites.
        long area = 0, originalArea = 0;
        var poses = layer == Layer.Serfs
            ? new Dictionary<(uint, uint, int, uint), AssetSprite>() : null;
        // Worker UVs are clamped to the first and last texel centres.
        // Pack those tightly to offset the extra resolution of diagonal poses.
        int gap = poses == null ? 1 : 0;
        var canonical = new Dictionary<AssetSprite, AssetSprite>(ReferenceEqualityComparer.Instance);
        var distinct = new List<AssetSprite>();
        byte[] poseScratch = null;
        foreach (var sprite in sprites.Values)
        {
            if (canonical.ContainsKey(sprite)) continue;
            // All hand, clothing and equipment variants are now complete.
            if (poses != null && sprite is WebAssets.Art art) art.SealPose();
            var pose = SharedPose(sprite, poses, ref poseScratch);
            canonical.Add(sprite, pose);
            if (!ReferenceEquals(sprite, pose)) continue;
            distinct.Add(sprite);
            int densityFactor = SlotScale(sprite);
            var crop = poses == null ? default : CropOf(sprite);
            originalArea += (sprite.Width * densityFactor + 1) * (sprite.Height * densityFactor + 1);
            area += (((int)sprite.Width - crop.Horizontal) * densityFactor + gap)
                * (((int)sprite.Height - crop.Vertical) * densityFactor + gap);
        }
        int width = Math.Clamp((int)Math.Ceiling(Math.Sqrt(area) / 256) * 256, 1024, 4096);
        // Keep the first few pixels transparent for missing resources.
        // Reserve just the blank corner, not an entire 4096-wide row.
        // The first shelf holds the tallest sprites alongside that corner.
        bool compact = this.limit is > 0 and < 2048 && poses == null;
        bool corner = poses != null || compact || layer == Layer.Buildings;
        int x = corner ? 64 : 0, y = corner ? 0 : 64, rowHeight = x;
        var uniqueSprites = new Dictionary<AssetSprite, Position>(distinct.Count, ReferenceEqualityComparer.Instance);
        var spriteScales = new Dictionary<Position, int>();
        var crops = poses == null ? null : new Dictionary<Position, FrameCrop>();
        FrameCrop Crop(AssetSprite sprite) => crops == null ? default : CropOf(sprite);
        var ordered = distinct.OrderByDescending(s => ((int)s.Height - Crop(s).Vertical) * SlotScale(s)).ToArray();
        // Compact devices have little spare texture memory. Try whole shelves
        // at several widths without changing the pixel data, scale or gutters.
        // On low-memory devices also fill the ends of worker rows. Measure only
        // a few widths on this large sheet and use the actual cropped footprints.
        bool packWorkers = poses != null && this.limit < 2048;
        (int X, int Y)[] packed = null;
        int packedHeightTotal = 0;
        // The small sheets (font, cursor, ground, roads, interface) would leave
        // much of a 1024-wide sheet empty. A width that keeps the double density
        // on this device always comes first.
        bool small = !compact && poses == null && layer is not (Layer.None or Layer.Buildings);
        if ((compact || packWorkers || small || layer == Layer.Buildings) && ordered.Length != 0)
        {
            int best = int.MaxValue;
            bool sharp = false;
            if (small) (x, rowHeight) = (64, 64);
            var sizes = ordered.Select(s => (((int)s.Width - Crop(s).Horizontal) * SlotScale(s),
                ((int)s.Height - Crop(s).Vertical) * SlotScale(s))).ToArray();
            int ceiling = Math.Max(compact ? 1536 : 2048, width);
            // Backfill the short ends of earlier shelves with smaller sprites.
            // Descending heights guarantee that the next item fits vertically.
            var shelves = new (int Left, int Top)[sizes.Length+1];
            var trial = new (int X, int Y)[sizes.Length];
            int maxHeight = packWorkers ? 4096 : 2048;
            for (int test = packWorkers ? Math.Max(256, ceiling - 192) : 256; test <= ceiling; test += packWorkers ? 64 : 32)
            {
                if ((long)test * maxHeight < area || x + sizes[0].Item1 > test) continue;
                shelves[0] = (x, 0);
                int last = 0, rows = rowHeight;
                for (int i = 0; i < sizes.Length; i++)
                {
                    var (w,h) = sizes[i];
                    if (w > test) { rows = int.MaxValue; break; }
                    int shelf = 0;
                    while (shelf <= last && shelves[shelf].Left + w > test) ++shelf;
                    if (shelf > last) shelves[++last] = (0, rows);
                    ref var slot = ref shelves[shelf];
                    trial[i] = slot;
                    slot.Left += w + gap;
                    rows = Math.Max(rows, slot.Top + h + gap);
                }
                bool fits = small && Math.Max(test, rows) * 2 <= this.limit;
                if (rows > maxHeight || sharp && !fits || fits == sharp && test * rows >= best) continue;
                sharp = fits;
                best = test * rows;
                width = test;
                packedHeightTotal = rows;
                packed ??= new (int, int)[sizes.Length];
                trial.CopyTo(packed, 0);
            }
        }
        if (small && packed == null) (x, rowHeight) = (0, 0);
        for (int i = 0; i < ordered.Length; ++i)
        {
            var sprite = ordered[i];
            int scale = SlotScale(sprite);
            var crop = Crop(sprite);
            int packedWidth = ((int)sprite.Width - crop.Horizontal) * scale;
            int packedHeight = ((int)sprite.Height - crop.Vertical) * scale;
            if (packed != null) (x,y) = packed[i];
            else if (x + packedWidth > width)
            {
                x = 0;
                y += rowHeight;
                rowHeight = 0;
            }
            var offset = new Position(x, y);
            uniqueSprites.Add(sprite, offset);
            if (crop != default) crops.Add(offset, crop);
            if (scale > 1)
                spriteScales.Add(offset, scale);
            x += packedWidth + gap;
            rowHeight = Math.Max(rowHeight, packedHeight + gap);
        }

        var offsets = new Dictionary<uint, Position>(sprites.Count);
        foreach (var (index, sprite) in sprites)
            offsets.Add(index, uniqueSprites[canonical[sprite]]);
        int height = packed == null ? y + rowHeight : packedHeightTotal;
        // Density is independent of the driver's physical texture limit.
        // The browser pages oversized sheets while uploading their strips.
        int limit = this.limit == 0 ? BrowserInterop.AtlasLimit() : this.limit;
        // A smaller layout must not accidentally quadruple the texture
        // allocation on 8192-limited GPUs that previously used one sample.
        int density = !compact && Math.Max(width, height) * 2 <= limit && originalArea * 4 <= (long)limit * limit ? 2 : 1;
        // A larger future building set may exceed the density ceiling.
        // Pack it again before upload so plan texels are never downsampled.
        if (halfPlans && density == 1)
        {
            halfPlans = false;
            return Create();
        }
        int rasterWidth = width * density;
        var texture = new BrowserTexture(width, height, density, spriteScales.Count == 0 ? null : spriteScales, crops);
        // WebAssembly linear memory cannot shrink after startup. Reuse at most
        // 4 MiB per side of the interop boundary, even for the largest atlas.
        int stride = rasterWidth * 4, rasterHeight = height * density;
        int stripBytes = (limit < 2048 ? 1 : 4) * 1024 * 1024;
        int rowsPerStrip = Math.Min(rasterHeight, stripBytes / stride);
        var pixels = new byte[rowsPerStrip * stride];
        for (int top = 0; top < rasterHeight; top += rowsPerStrip)
        {
            int rows = Math.Min(rowsPerStrip, rasterHeight - top);
            var strip = pixels.AsSpan(0, rows * stride);
            if (top != 0) strip.Clear(); // Empty corners and gutters must stay transparent.
            FillStrip(uniqueSprites, texture, density, rasterWidth, pixels, top, rows, ref poseScratch);
            texture.Upload(strip, top);
        }
        sprites.Clear();
        return new BrowserAtlas(texture, offsets);
    }

    static void FillStrip(Dictionary<AssetSprite, Position> uniqueSprites, BrowserTexture texture, int density, int rasterWidth,
        byte[] pixels, int top, int rows, ref byte[] poseScratch)
    {
        foreach (var (sprite, offset) in uniqueSprites)
        {
            int y = offset.Y * density - top;
            if (y >= rows) continue;
            int targetDensity = density * texture.SourceScale(offset);
            var crop = texture.CropAt(offset);
            int first = Math.Max(0, -y), end = Math.Min(((int)sprite.Height - crop.Vertical) * targetDensity, rows - y);
            if (first >= end) continue;
            var art = sprite as WebAssets.Art;
            var bgra = art?.PackedRows == true ? art.ExpandRows(ref poseScratch) :
                art?.ZoomPixels ?? art?.DetailedPixels ?? sprite.GetData();
            int sourceDensity = art == null ? 1 : art.ZoomPixels != null ? 4 : 2;
            int sourceWidth = (int)sprite.Width * sourceDensity;
            int origin = (crop.Top * sourceWidth + crop.Left) * sourceDensity;
            int columns = ((int)sprite.Width - crop.Horizontal) * targetDensity;
            if (sourceDensity == targetDensity)
            {
                // All browser builds run little-endian WebAssembly. Swap red/blue
                // once per texel without per-channel indexing or resampling.
                var sourcePixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bgra.AsSpan());
                var targetPixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
                for (int y0 = first; y0 < end; y0++)
                {
                    int dest = (y + y0) * rasterWidth + offset.X * density;
                    for (int j = 0; j < columns; j++)
                    {
                        uint pixel = sourcePixels[origin + y0 * sourceWidth + j];
                        targetPixels[dest + j] = BrowserTexture.SwapRedBlue(pixel);
                    }
                }
                continue;
            }
            for (int row = first; row < end; ++row)
            {
                int start = ((y + row) * rasterWidth + offset.X * density) * 4;
                for (int col = 0; col < columns; col++)
                {
                    int source = (origin + row * sourceDensity / targetDensity * sourceWidth + col * sourceDensity / targetDensity) * 4;
                    int target = start + col * 4;
                    if (sourceDensity > targetDensity)
                    {
                        Sample(bgra, source, sourceWidth * 4, pixels, target, swap: true);
                        continue;
                    }
                    pixels[target] = bgra[source + 2];
                    pixels[target + 1] = bgra[source + 1];
                    pixels[target + 2] = bgra[source];
                    pixels[target + 3] = bgra[source + 3];
                }
            }
        }
    }
}
