using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;
using RenderColor = Wimpeltal.Render.Color;

namespace Wimpeltal.Web;

internal sealed class BrowserNode(int width, int height) : IMaskedLayerSprite, ITriangle, ILitTriangle, IColoredRect, IHorizontallyMirroredSprite, ITreeWindSprite, IWorkerPart, IRoadSurface, IWorldGood, ISceneEffect, IWatchDetail
{
    public uint? CatHome { get; set; }
    public Building Facade { get; set; }
    public uint DrinkingGuard { get; set; }
    public int ReplacedRoofRows { get; set; }
    public (int Front, float Depth) ShadowBase { get; set; }
    public float Light { get; set; } = 1;
    public float Opacity { get; set; } = 1;
    public float Veil { get; set; } = 1;
    public int Effect { get; private set; }
    public Vector4 EffectParameters { get; private set; }

    // RenderMap calls one of these for every changed triangle, including
    // terrain edits with an unchanged light plane.
    public void SetWater()
    {
        layer?.InvalidateGround();
        Effect = 14;
        EffectParameters = Vector4.UnitX;
    }

    internal Vector2 Surfaces { get; private set; }
    public void SetLand(Vector3 plane, float corners, float edges, float shape)
    {
        layer?.InvalidateGround();
        Effect = 9;
        EffectParameters = new(plane, shape);
        Surfaces = new(corners, edges);
    }

    public void SetFire(float phase, float seconds, float seed, float wall)
    {
        Effect = 11;
        EffectParameters = new(phase, seconds, seed, wall);
    }

    public Vector2 EntranceProfile { get; private set; }
    public void SetEntrance(float x, float y, float width, float opening, float height = 0, float arch = 0)
    {
        Effect = opening > 0 ? 12 : 0;
        EffectParameters = new(x, y, width, opening);
        EntranceProfile = new(height, arch);
    }

    // Atlas properties of the frame at LookupX/LookupY, see BrowserLayer.AddInstances.
    internal int LookupX = int.MinValue, LookupY = int.MinValue, Inset, SourceScale;
    internal int Landmark = -1;
    internal bool Casts, Plume;
    internal FrameCrop Crop;

    BrowserLayer layer;
    bool deleted;
    public int X { get; set; } = short.MaxValue;
    public int Y { get; set; } = short.MaxValue;
    public int Width { get; private set; } = width;
    public int Height { get; private set; } = height;
    public bool Visible { get; set; }
    public Position TextureAtlasOffset { get; set; } = new();
    public Position MaskTextureAtlasOffset { get; set; } = new();
    public int BaseLineOffset { get; set; }
    public byte DisplayLayer { get; set; }
    public RenderColor Color { get; set; } = RenderColor.White;
    public bool Masked { get; init; }
    public bool Colored { get; init; }
    public bool Mirrored { get; set; }
    public (int X, int Y)? Feet { get; private set; }
    public uint WorkerId { get; private set; }
    public uint SurfaceSeed { get; private set; }
    public uint RoadTile { get; private set; }
    public Direction RoadDirection { get; private set; }
    public void SetSurface(uint tile, Direction direction)
    {
        RoadTile = tile;
        RoadDirection = direction;
        SurfaceSeed = unchecked(tile * 2654435761u + (uint)direction * 2246822519u);
    }
    public const float WorkerScale = IWorkerPart.Scale;
    public bool IsWorldGood { get; set; }

    public Vector2 Subpixel { get; set; }
    public bool BehindCounter { get; private set; }
    // Keep the top 17 rows of the padded worker and hand layers. The
    // counter front covers the apron hem, legs and boots.
    const int CounterRows = 17;
    public int VisibleRows => BehindCounter ? Math.Min(Height, CounterRows) : Height;
    // Stamp, pass and draw at the animated position, but sort and select at
    // ground level. The cosmetic bounce must never cross a trunk six times.
    internal float StepLift { get; private set; }
    public float WorkerDepthOffset => Feet.HasValue && !BehindCounter
        ? RenderSerf.WalkDepth((layer?.WorkerOffset(WorkerId).Y ?? 0) + Subpixel.Y, StepLift) : 0;

    public bool ContainsWorkerPoint(int x, int y)
    {
        if (Feet is not { } feet)
            return x >= X && x < X + Width && y >= Y && y < Y + Height;
        var lane = BehindCounter ? default : (layer?.WorkerOffset(WorkerId) ?? default) + Subpixel;
        float dx = x - lane.X - X - (feet.X - X) * (1 - WorkerScale);
        float dy = y - lane.Y - Y - (feet.Y - Y) * (1 - WorkerScale);
        if (dy < 0 && Walker is { IsKnight: true } knight && knight.SerfType >= Serf.Type.Knight2)
            return dy >= -5 * WorkerScale && Math.Abs(dx - Width * WorkerScale / 2) <= 7 * WorkerScale;
        return dx >= 0 && dx < Width * WorkerScale && dy >= 0 && dy < VisibleRows * WorkerScale;
    }

    public Vector2 LaneShift => Feet.HasValue ? layer?.WorkerOffset(WorkerId) ?? default : default;
    internal Vector2 Tangent { get; private set; }
    internal float Bend { get; private set; }
    internal float RunLean { get; private set; }
    internal float Panic { get; private set; }
    internal float RunPhase { get; private set; }
    // So far he stands in the water.
    internal float Sink { get; private set; }
    public int Travel { get; private set; }
    // Only the body can stamp a print, never its separate head, shadow or load.
    internal Serf Walker { get; private set; }
    internal (uint Tile, int Frame) LastFootfall;
    internal int KnightPose { get; private set; }
    public void SetFootAnchor(int x, int y, uint id, int travel, Vector2 subpixel, Serf walker = null, int view = 0, int lean = 0, bool behindCounter = false, Vector2 tangent = default, float bend = 0, float stepLift = 0, float runLean = 0, float panic = 0, float runPhase = 0, float sink = 0)
    {
        Sink = sink;
        Tangent = tangent;
        Bend = bend;
        RunLean = runLean;
        Panic = panic;
        RunPhase = runPhase;
        BehindCounter = behindCounter;
        KnightPose = view + 16 * (lean + 4);
        Walker = walker;
        Feet = (x, y);
        Subpixel = subpixel;
        StepLift = stepLift;
        WorkerId = id;
        Travel = travel;
    }

    // One repeatable gust table shared across all trees, continuous over
    // the 16-bit simulation clock wrap and stationary while paused.
    static readonly float[] breeze = Enumerable.Range(0, 2048).Select(i =>
    {
        double a = Math.Tau * i / 2048;
        double gust = 0.55 + 0.28 * Math.Sin(4 * a) + 0.17 * Math.Sin(7 * a + 1);
        return (float)(gust * (1.2 * Math.Sin(15 * a) + 0.38 * Math.Sin(24 * a + 2)
            + 0.13 * Math.Sin(42 * a)));
    }).ToArray();
    public float Wind { get; private set; }
    public void ClearWind() => Wind = 0;
    public void SetWind(uint tick, uint tile, uint species)
    {
        uint phase = tick - 5 * tile + ((tile * 2654435761u) >> 27);
        if (species < 8 && WebAssets.BirchAt(tile))
        {
            // The finer secondary branches trail the main gust.
            Wind = breeze[phase & 2047] * 1.16f + breeze[(phase * 2 - 31) & 2047] * .29f;
            return;
        }
        Wind = breeze[phase & 2047] * (species switch { < 8 => 1f, < 16 => 0.74f, < 20 => 1.25f, _ => 0.85f });
    }

    public IRenderLayer Layer
    {
        get => layer;
        set
        {
            if (deleted || ReferenceEquals(layer, value))
                return;
            layer?.InvalidateGround();
            layer?.Nodes.Remove(this);
            layer = (BrowserLayer)value;
            LookupX = LookupY = int.MinValue;
            layer?.Nodes.Add(this);
            layer?.InvalidateGround();
        }
    }

    public void Resize(int width, int height) => (Width, Height) = (width, height);

    public void Delete()
    {
        Layer = null;
        Visible = false;
        deleted = true;
    }
}

internal sealed partial class BrowserLayer(BrowserView view, Layer layer, BrowserTexture texture, RenderColor tint) : IRenderLayer
{
    internal Vector2 WorkerOffset(uint id) => view.Lanes.Offset(id);
    // Keep this slot layout in sync with the four instanced vec4 attributes in wimpeltal.js.
    [StructLayout(LayoutKind.Sequential)]
    readonly record struct ScreenRect(float X, float Y, float Width, float Height);

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct DrawItem(ScreenRect Rectangle, Vector4 Source, Vector4 Details, Vector4 Color);

    readonly List<DrawItem> items = new();
    readonly List<DrawItem> shadows = new();
    readonly List<DrawItem> translucentItems = new();
    readonly HashSet<Position> plumes = layer == Layer.Objects ? WebAssets.PlumeOffsets() : null;
    readonly Dictionary<Position, int> groundOffsets = ShadowAnchors(layer);
    readonly int buildingMaskBottom = layer == Layer.Buildings
        ? TextureAtlasManager.Instance.GetOrCreate(layer).GetOffset(5000).Y + RenderBuilding.BuildMaskHeight : 0;
    readonly Dictionary<Position, Position> buildingPlans = layer == Layer.Buildings
        ? ((WebAssets)view.DataSource).PlanOffsets() : null;
    readonly Dictionary<Position, int> landmarks = layer == Layer.Buildings ? LandmarkOffsets() : null;
    readonly Position sails = layer == Layer.Buildings
        ? TextureAtlasManager.Instance.GetOrCreate(layer).GetOffset(WebAssets.LandmarkSails) : null;

    static Dictionary<Position, int> LandmarkOffsets()
    {
        var atlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Buildings);
        var offsets = new Dictionary<Position, int>();
        for (int cell = 0; cell < CampaignProject.Count; cell++)
            offsets[atlas.GetOffset(CampaignProject.ArtIndex + (uint)cell)] = cell;
        return offsets;
    }

    // Identify casters once, by atlas location. Exclude flat crops, embedded
    // shadows on felled trunks, airborne effects, interface and marker layers.
    const int LegacyShadow = -1;
    static Dictionary<Position, int> ShadowAnchors(Layer layer)
    {
        if (layer is not (Layer.Objects or Layer.Buildings)) return null;
        var atlas = TextureAtlasManager.Instance.GetOrCreate(layer);
        var anchors = new Dictionary<Position, int>();
        void Add(uint id, int bottomInset)
        {
            var at = atlas.GetOffset(id);
            if (at.Y != 0) anchors[at] = bottomInset;
        }
        if (layer == Layer.Buildings)
        {
            for (uint id = 144; id <= CustomSprites.BowyerIndex; id++)
                Add(1000 + id, LegacyShadow);
        }
        else
        {
            Add(WebAssets.Birch, 3);
            Add(WebAssets.Birch + 1, 3);
            for (uint i = 0; i < 9; i++) Add(WebAssets.Sandstone + i, 3);
            for (uint id = 0; id < 144; id++) Add(1000 + id, LegacyShadow);
            for (uint id = 0; id < 119; id++)
                if (id < 24 || id is >= 63 and <= 84 or 89 or 94 or 95 or 96 or >= 104 and <= 112)
                    Add(id, id is 75 or 89 or 94 ? 2 : 3);
            for (uint player = 0; player < Game.PlayerCapacity; player++)
            {
                for (uint frame = 0; frame < 4; frame++) Add(128 + player * 16 + frame, 5);
                for (uint frame = 0; frame < WebAssets.FlagFrames; frame++)
                {
                    Add(WebAssets.RoadFlagStart + player * WebAssets.FlagFrames + frame, 5);
                    Add(WebAssets.DepotFlagStart + player * WebAssets.FlagFrames + frame, 5);
                }
                for (uint shape = 0; shape < 10; shape++) Add(RenderBorderSegment.AtlasIndex(player, shape), 1);
            }
        }
        return anchors;
    }
    readonly Position occupiedTile = layer == Layer.Builds
        ? TextureAtlasManager.Instance.GetOrCreate(Layer.Builds).GetOffset(50) : null;
    readonly Position cursorFrame = layer == Layer.Builds
        ? TextureAtlasManager.Instance.GetOrCreate(Layer.Builds).GetOffset(WebAssets.CursorFrameIndex) : null;
    public readonly List<BrowserNode> Nodes = new();
    IReadOnlyList<Position> repeats = Array.Empty<Position>();
    public Layer Layer => layer;
    public RenderColor ColorKey { get; set; }
    public bool Visible { get; set; } = true;
    public PositionTransformation PositionTransformation { get; set; }
    public SizeTransformation SizeTransformation { get; set; }
    public void SetMapRepeatOffsets(IReadOnlyList<Position> offsets)
    {
        repeats = offsets;
        InvalidateGround();
    }
    bool groundReady;
    (float Zoom, int Width, int Height, int CropX, int CropY, (int, int) Origin) groundCamera;
    float groundX, groundY;
    internal void InvalidateGround() => groundReady = false;
    bool World => layer < Layer.Gui;

    public void Render()
    {
        // Waves and shoreline details have separate layers. The ground
        // instance buffer stays on the GPU until the map or camera changes.
        if (layer == Layer.Landscape)
        {
            if (!Visible) return;
            // The mesh changes on a tile crossing. Between crossings move the
            // buffered mesh in the shader by the same pixel-aligned pan as actors.
            var size = view.VirtualScreen.Size;
            var camera = (view.Zoom, size.Width, size.Height, view.CropX, view.CropY, view.GroundOrigin);
            if (!groundReady || groundCamera != camera)
            {
                float scale = 1 + view.Zoom * .5f;
                groundX = (1 - scale) * size.Width / 2;
                groundY = (1 - scale) * size.Height / 2;
                Prepare();
                if (items.Count > 0)
                    BrowserInterop.UploadGround(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(items)));
                groundCamera = camera;
                groundReady = true;
            }
            if (items.Count > 0) BrowserInterop.DrawGround(texture.Id, items.Count,
                view.MapScreenX - groundX, view.MapScreenY - groundY);
            return;
        }
        Prepare();
        DrawShadows();
        DrawSprites();
    }

    // Atlas offsets and seeds stay on the node. Cache the camera-independent
    // projection only until a road, building, flag, height or device class changes.
    readonly Dictionary<(uint, Direction), Vector4> roadParameters = new();
    // Compare the map by identity. A tuple would call Map.Equals, which
    // compares every tile, once per drawn frame.
    Map roadMap;
    (uint, uint, bool) roadState;

    Vector4 RoadParameters(BrowserNode node)
    {
        var game = view.RoadGame;
        if (game == null) return default;
        var key = (node.RoadTile, node.RoadDirection);
        if (roadParameters.TryGetValue(key, out var cached)) return cached;
        var map = game.Map;
        Vector4 parameters;
        var curve = map.RoadSegmentInWater(node.RoadTile, node.RoadDirection)
            ? RoadCurve.Waterway(game, node.RoadTile, node.RoadDirection)
            : RoadCurve.Between(game, node.RoadTile, node.RoadDirection);
        if (curve.Doorway)
        {
            // The path layer draws only forward edges (building to flag).
            // Marker 128 is outside the possible bow and packed corner ranges.
            return new Vector4(curve.StartInset, 128, curve.Drop);
        }
        if (curve.StartInset != Vector2.Zero || curve.EndInset != Vector2.Zero)
        {
            // Store each planar offset as two biased 8-bit components
            // at 1/16 tile-pixel precision, leaving z,w for the slope.
            static float Pack(Vector2 p) => (128 + p.Y * 16) * 256 + 128 + p.X * 16;
            var next = map.Move(node.RoadTile, node.RoadDirection);
            int rise = 4 * ((int)map.GetHeight(node.RoadTile) - (int)map.GetHeight(next));
            int run = node.RoadDirection switch { Direction.Right => 32, Direction.Down => -16, _ => 16 };
            // A negative second code extends the turn to both midpoints on water.
            parameters = new Vector4(Pack(curve.StartInset), (curve.Water ? -1 : 1) * Pack(curve.EndInset),
                run, run == 32 ? rise : 20 + rise);
        }
        else
        {
            // Sign tells the shader which diagonal to use when preserving width.
            parameters = new Vector4(curve.Start, curve.End, curve.Bow,
                node.RoadDirection == Direction.Down ? -curve.Drop : curve.Drop);
        }
        // Scaffolding becomes a doorway without a change of map object.
        if (node.RoadDirection != Direction.DownRight || !map.HasBuilding(node.RoadTile))
            roadParameters[key] = parameters;
        return parameters;
    }

    internal void Prepare()
    {
        items.Clear();
        shadows.Clear();
        translucentItems.Clear();
        if (!Visible) return;
        if (layer == Layer.Paths)
        {
            var game = view.RoadGame;
            var map = game?.Map;
            var state = (map?.RoadRevision ?? 0, map?.TerrainRevision ?? 0, game?.RoundRoadCorners ?? false);
            if (!ReferenceEquals(roadMap, map) || roadState != state)
            {
                roadMap = map;
                roadState = state;
                roadParameters.Clear();
            }
        }
        AddInstances(0, 0);
        foreach (var offset in repeats)
            AddInstances(offset.X, offset.Y);
    }

    internal void DrawShadows()
    {
        if (shadows.Count != 0)
            BrowserInterop.DrawShadows(texture.Id, shadows.Count, (int)layer, layer == Layer.Buildings, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(shadows)));
    }

    int TextureId => texture.Id;

    internal static void DrawTranslucent(BrowserLayer buildings, BrowserLayer objects)
    {
        // Merge back to front across both atlases, batching consecutive
        // sprites from the same texture. Depth testing still protects actors
        // standing in front of the fire.
        static Span<DrawItem> Sorted(BrowserLayer layer)
        {
            var effects = layer.translucentItems;
            if (effects.Count > 1)
                effects.Sort(static (a, b) => a.Details.Z.CompareTo(b.Details.Z));
            return CollectionsMarshal.AsSpan(effects);
        }
        var walls = Sorted(buildings);
        var puffs = Sorted(objects);
        while (!walls.IsEmpty || !puffs.IsEmpty)
        {
            bool wall = puffs.IsEmpty || (!walls.IsEmpty && walls[0].Details.Z <= puffs[0].Details.Z);
            var batch = wall ? walls : puffs;
            var other = wall ? puffs : walls;
            int count = 1;
            while (count < batch.Length && (other.IsEmpty || batch[count].Details.Z <= other[0].Details.Z))
                count++;
            BrowserInterop.DrawSmoke((wall ? buildings : objects).TextureId, count, MemoryMarshal.AsBytes(batch[..count]));
            if (wall) walls = walls[count..];
            else puffs = puffs[count..];
        }
    }

    static DrawItem Glint(float x, float y, float diameter, float z, float opacity) =>
        new(new ScreenRect(x - diameter / 2, y - diameter / 2, diameter, diameter),
            new Vector4(0, 0, -.75f, 0), new Vector4(1, 1, z, 2), new Vector4(1, 1, 1, opacity));

    internal void DrawBonusGood(Resource.Type good, float x, float y, float scale, float z, float t)
    {
        var tex = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects).GetOffset(2000u + (uint)good);
        var size = RenderFlag.ResourceSize(good);
        float pop = MathF.Sin(MathF.PI * Math.Min(1, t * 3));
        float unit = scale * (.68f + .19f * pop);
        float w = size.Width * unit, h = size.Height * unit;
        float alpha = Math.Min(1, (1 - t) * 3);
        float cy = y - scale * (6 + 25 * t * (2 - t));
        float cx = x + scale * (3 + 6 * t);
        int density = texture.SourceScale(tex);
        translucentItems.Add(new(new ScreenRect(cx - w / 2, cy - h / 2, w, h),
            new(tex.X, tex.Y, 0, 0), new(size.Width, size.Height, z, density == 4 ? 16 : density == 2 ? 4 : 0),
            new(1, 1, 1, alpha)));
        for (int i = 0; i < (view.LowDetail ? 2 : 5); ++i)
        {
            float a = i * 2.4f + t * 1.2f;
            float radius = scale * (5 + t * 9);
            translucentItems.Add(Glint(cx + radius * MathF.Cos(a), cy + radius * MathF.Sin(a),
                scale * (5 + 5 * pop), z + .000001f, alpha * (1 - t)));
        }
    }

    internal void DrawSprites()
    {
        if (items.Count != 0)
            BrowserInterop.Draw(texture.Id, items.Count, view.VirtualScreen.Size.Height,
                (int)layer, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(items)));
    }

    // Keep terrain packing independent of the sprite path. On a warmed WASM
    // loop the second half of a source vector could spill into Details, so
    // the shader saw the tile height (41) instead of material 14 or 15.
    void AddTerrain(BrowserNode node, ScreenRect rect, float z)
    {
        var mask = node.MaskTextureAtlasOffset;
        // Land is painted from its place in the world, only water from a tile.
        bool land = node.Effect == 9;
        var origin = view.GroundOrigin;
        var tex = node.TextureAtlasOffset;
        float material = land ? 9 : node.SourceScale > 1 ? 15 : 14;
        items.Add(new DrawItem(rect,
            new Vector4(land ? node.X + origin.X : tex.X, land ? node.Y + origin.Y : tex.Y, mask.X, mask.Y),
            new Vector4(land ? node.Surfaces.X : node.Width, land ? node.Surfaces.Y : node.Height, z, material),
            node.EffectParameters));
    }

    // Keep the two Vector4 locals by reference across the call boundary.
    // In the hot WebAssembly loop a by-value Source followed by a newly
    // constructed Details could otherwise duplicate Source.zw in the stream.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void AddSprite(List<DrawItem> batch, ScreenRect rectangle, in Vector4 source,
        float width, float height, float z, float style, in Vector4 color)
    {
        batch.Add(new DrawItem(rectangle, source, new Vector4(width, height, z, style), color));
    }

    void AddInstances(int offsetX, int offsetY)
    {
        float scale = World ? 1 + view.Zoom * 0.5f : 1;
        bool ground = layer == Layer.Landscape;
        float translateX = ground ? groundX : World ? view.MapScreenX : 0;
        float translateY = ground ? groundY : World ? view.MapScreenY : 0;
        bool layered = layer is Layer.Gui or Layer.GuiBuildings or Layer.GuiFont or Layer.Minimap;
        bool worldDepth = layer is Layer.Objects or Layer.Buildings or Layer.Serfs;
        float baseZ = Global.LayerBaseZ[BitOperations.TrailingZeroCount((uint)layer)];
        int viewportWidth = view.VirtualScreen.Size.Width, viewportHeight = view.VirtualScreen.Size.Height;
        // MapPan keeps the two remainders nonnegative. Include the next
        // tile along the far edges, plus one pixel for camera rounding.
        float right = viewportWidth + (ground ? RenderMap.TILE_WIDTH * scale + 1 : 0);
        float bottom = viewportHeight + (ground ? RenderMap.TILE_HEIGHT * scale + 1 : 0);
        var positionTransform = PositionTransformation;
        var sizeTransform = SizeTransformation;
        foreach (var node in Nodes)
        {
            if (!node.Visible || node.Width <= 0 || node.Height <= 0)
                continue;

            int px = node.X + offsetX, py = node.Y + offsetY, width = node.Width, height = node.Height;
            if (layered && layer != Layer.GuiFont && positionTransform != null)
            {
                // Adjacent panels share the same rounded screen edge.
                var origin = positionTransform(new Position(px, py));
                var end = positionTransform(new Position(px + width, py + height));
                (px, py, width, height) = (origin.X, origin.Y, end.X - origin.X, end.Y - origin.Y);
            }
            else
            {
                if (positionTransform != null)
                {
                    var position = positionTransform(new Position(px, py));
                    (px, py) = (position.X, position.Y);
                }
                if (sizeTransform != null)
                {
                    var size = sizeTransform(new Size(width, height));
                    (width, height) = (size.Width, size.Height);
                }
            }
            float x = px * scale + translateX;
            float y = py * scale + translateY;
            float w = width * scale, h = height * scale;
            Vector2 lane = default;
            if (node.Feet is { } feet)
            {
                // A 21-unit adult fits a 14–16 unit cottage doorway. Apply
                // the same transform to bodies, tools, cargo and shadows at the feet.
                const float workerScale = BrowserNode.WorkerScale;
                x += (feet.X - node.X) * scale * (1 - workerScale);
                y += (feet.Y - node.Y) * scale * (1 - workerScale);
                lane = node.BehindCounter ? default : view.Lanes.Offset(node.WorkerId) + node.Subpixel;
                x += lane.X * scale;
                y += (lane.Y + node.Sink) * scale;
                w *= workerScale;
                h *= workerScale;
            }
            else if (layer == Layer.Objects && node.Subpixel != default)
            {
                lane = node.Subpixel;
                x += lane.X * scale;
                y += lane.Y * scale;
            }
            else if (node.IsWorldGood)
            {
                // Match carried cargo while preserving the slot's ground
                // contact and original depth at flags and building sites.
                x += w * .5f * (1 - BrowserNode.WorkerScale);
                y += h * (1 - BrowserNode.WorkerScale);
                w *= BrowserNode.WorkerScale;
                h *= BrowserNode.WorkerScale;
            }
            if (layer == Layer.Paths)
            {
                // Extend the road caps past the tile so connected bends meet.
                x -= WebAssets.RoadMarginX * scale;
                y -= WebAssets.RoadMarginY * scale;
                w += 2 * WebAssets.RoadMarginX * scale;
                h += 2 * WebAssets.RoadMarginY * scale;
            }
            // The top of a tall offscreen object can still cast onto the screen.
            float margin = ground ? view.RichGround ? 40 * scale : 1 : worldDepth ? h * .5f + 12 * scale : layer == Layer.Paths ? 24 * scale : 0;
            if (x + w + margin <= view.CropX || y + h + margin <= view.CropY ||
                x - margin >= right - view.CropX || y - margin >= bottom - view.CropY)
                continue;

            // Only passive site hints stop at panel height. Beside the floating
            // web toolbar the selected tile is still visible and actionable.
            bool selected = layer == Layer.Builds && node.DisplayLayer is 2 or 3;
            if (layer == Layer.Builds && !selected && y + h > view.BuildMarkerClipBottom) continue;
            float z = baseZ;
            if (worldDepth)
                z += (py + height + node.BaseLineOffset + RenderSerf.WalkDepth(lane.Y, node.StepLift)) * 0.00001f;
            if (layered || layer == Layer.Builds)
                z += node.DisplayLayer * 0.00001f;

            if (node.Walker is { IsKnight: true } cutter && node.Feet is { } boots &&
                (cutter.SerfState == Serf.State.Logging || cutter.CarryingSiegeLog))
            {
                view.TimberKnight(cutter, node.KnightPose & 15, (boots.X + offsetX + lane.X) * scale + translateX,
                    (boots.Y + offsetY + lane.Y) * scale + translateY, z);
                continue;
            }

            if (selected)
            {
                float frameX = x - WebAssets.CursorFrameMarginX * scale;
                float frameY = y - WebAssets.CursorFrameMarginY * scale;
                float frameWidth = WebAssets.CursorFrameWidth * scale;
                float frameHeight = WebAssets.CursorFrameHeight * scale;
                // Keep the open ring at the foot of the pole, but draw it as
                // selection UI so goods and nearby trees cannot bury both ends.
                bool grounded = node.TextureAtlasOffset.Equals(occupiedTile);
                if (grounded)
                {
                    frameHeight *= .48f;
                    frameY = y + 13 * scale - frameHeight / 2;
                }
                items.Add(new DrawItem(new ScreenRect(frameX, frameY, frameWidth, frameHeight),
                    new Vector4(cursorFrame.X, cursorFrame.Y, 0, 0),
                    new Vector4(WebAssets.CursorFrameWidth, WebAssets.CursorFrameHeight, z, 4), Vector4.One));
            }

            var color = node.Colored ? node.Color : tint;
            var tex = node.TextureAtlasOffset;
            var mask = node.MaskTextureAtlasOffset;
            int inset = 0;
            // The atlas never moves a finished sprite. Look its properties up
            // again only when the node shows another frame.
            if (node.LookupX != tex.X || node.LookupY != tex.Y)
            {
                node.LookupX = tex.X;
                node.LookupY = tex.Y;
                node.Casts = groundOffsets != null && groundOffsets.TryGetValue(tex, out node.Inset);
                node.Crop = texture.CropAt(tex);
                node.SourceScale = texture.SourceScale(tex);
                if (landmarks != null) node.Landmark = landmarks.GetValueOrDefault(tex, -1);
                node.Plume = plumes != null && plumes.Contains(tex);
            }
            bool casts = node.Casts;
            if (casts) inset = node.Inset;
            if (casts && inset == LegacyShadow) continue;
            if (ground && node.Effect is 9 or 14)
            {
                AddTerrain(node, new ScreenRect(x, y, w, h), z);
                continue;
            }
            // Crop after world positioning and depth sorting. Keep the original
            // foot pivot and mirror the transparent margins with the torso.
            var crop = node.Crop;
            if (node.BehindCounter)
                crop = crop with { Bottom = Math.Max(crop.Bottom, node.Height - node.VisibleRows) };
            if (node.Sink > 0 && node.Feet is { } wet)
                crop = crop with { Bottom = Math.Max(crop.Bottom, node.Height - (int)MathF.Round(wet.Y - node.Y - node.Sink / BrowserNode.WorkerScale)) };
            int sourceWidth = node.Width - crop.Horizontal;
            int sourceHeight = node.Height - crop.Vertical;
            if (crop != default)
            {
                if (sourceWidth <= 0 || sourceHeight <= 0) continue;
                float unitX = w / node.Width, unitY = h / node.Height;
                x += (node.Mirrored ? crop.Right : crop.Left) * unitX;
                y += crop.Top * unitY;
                w = sourceWidth * unitX;
                h = sourceHeight * unitY;
            }
            int sourceOffset = node.Mirrored ? sourceWidth : 0;
            if (node.Mirrored) sourceWidth = -sourceWidth;
            int sourceScale = node.Colored ? 1 : node.SourceScale;
            bool zoomPixels = sourceScale > 1;
            // Only a partially built sprite needs a plan. The mask offset
            // still carries the original timing, including the first hammer
            // stroke, the frame-to-facade handover and the founding castle.
            int cut = layer == Layer.Buildings && node.Masked ? Math.Max(0, buildingMaskBottom - mask.Y) : 0;
            if (cut >= node.Height) continue;
            Position plan = null;
            if (cut > 0) buildingPlans.TryGetValue(tex, out plan);
            // Odd styles carry plans in half-size slots on a double-density
            // sheet. The fractional part is progress in the present phase.
            float built = plan == null ? 0 : texture.Density - 1 + (node.Height - cut) / (float)node.Height;
            if (view.ShowShadows && node.Sink == 0 && !node.Colored && !node.BehindCounter && node.Effect != 11 && (casts || layer == Layer.Buildings || node.Feet.HasValue || node.IsWorldGood))
            {
                float pivot = node.Feet is { } anchor ? anchor.Y - node.Y : node.Height - inset;
                var foundation = node.ShadowBase;
                if (foundation.Depth > 0) pivot = foundation.Front;
                else if (layer == Layer.Buildings) pivot -= Math.Min(4, node.Height * .1f);
                pivot -= crop.Top;
                shadows.Add(new DrawItem(new ScreenRect(x, y, w, h),
                    new Vector4(tex.X + sourceOffset * sourceScale, tex.Y, plan?.X ?? cut, plan?.Y ?? node.Wind),
                    new Vector4(sourceWidth, sourceHeight, .04f, plan == null ? 10 : 20 + built),
                    new Vector4(pivot, sourceScale, node.Opacity * node.Veil, foundation.Depth)));
            }
            if (!ground && layer != Layer.Paths && (x + w <= 0 || y + h <= 0 || x >= right)) continue;
            int mode = node.Colored ? 2 : node.Masked ? 1 : node.Wind != 0 && !view.LowDetail ? 3 : 0;
            bool road = layer == Layer.Paths && node.Masked && zoomPixels && texture.SourceScale(mask) > 1;
            float style = mode + (sourceScale == 4 ? 16 : zoomPixels ? 4 : 0);
            Vector4 parameters = new Vector4(color.R, color.G, color.B, color.A) / 255f;
            // A see-through house keeps its door shut: the swinging leaf has no opacity.
            bool veiled = node.Veil < 1 && node.Effect != 11;
            int effect = veiled && node.Effect == 12 ? 0 : node.Effect;
            if (effect != 0)
            {
                // Keep the actual atlas slot width during a door swing. A
                // landmark and its ordinary counterpart can have different UVs.
                style = effect == 12 ? 12 + sourceScale * .125f : effect;
                parameters = node.EffectParameters;
            }
            else if (road)
            {
                // Keep each segment's grain in place while the camera moves.
                style = 8 + (node.SurfaceSeed >> 22) / 1024f;
                parameters = RoadParameters(node);
            }
            else if (node.Light != 1 || node.Opacity != 1 || veiled)
                parameters *= new Vector4(node.Light, node.Light, node.Light, node.Opacity * node.Veil);
            // Fire and fading ruins need the same depth-read-only pass as smoke.
            bool translucent = layer == Layer.Buildings && (node.Effect == 11 || node.Opacity < 1) ||
                veiled && layer is (Layer.Buildings or Layer.Objects);
            bool plume = node.Plume;
            var batch = translucent || plume ? translucentItems : items;
            if (view.VillageActive)
            {
                if (node.CatHome is uint home && !veiled) view.AddHouseCat(home);
                if (node.DrinkingGuard != 0 && !veiled) view.DrawTankard(node.DrinkingGuard, x, y, scale, z);
                if (node.WorkerId != 0 && node.Feet is { } pivotFeet && !node.BehindCounter)
                {
                    float foot = (pivotFeet.Y + offsetY + lane.Y) * scale + translateY;
                    view.AnimateVillager(node, (pivotFeet.X + offsetX + lane.X) * scale + translateX,
                        foot, scale, z, ref y, ref h);
                }
            }
            var source = new Vector4(tex.X + sourceOffset * sourceScale, tex.Y,
                effect == 12 ? node.EntranceProfile.X : mode == 3 ? node.Wind : mask.X + sourceOffset * (road ? 2 : 1),
                effect == 12 ? node.EntranceProfile.Y : mask.Y);
            if (plan != null)
            {
                style = 18 + built;
                source.Z = plan.X;
                source.W = plan.Y;
                parameters.Y = sourceScale;
            }
            // Trim the old eaves under a painted lookout. Preserve the full
            // shadow and measure the swinging door from the new top edge.
            if (node.ReplacedRoofRows > crop.Top)
            {
                int rows = node.ReplacedRoofRows - crop.Top;
                float trim = h * rows / sourceHeight;
                y += trim;
                h -= trim;
                source.Y += rows * sourceScale;
                sourceHeight -= rows;
                if (effect == 12) parameters.Y -= rows;
            }
            if (plume)
            {
                source.Z = 1 + view.VillageWind;
                source.W = -200;
            }
            if (node.RunLean != 0 && node.Feet is { } runner && mode == 0 && node.Effect == 0)
            {
                // Every cropped piece (including its load) leans from the
                // same planted foot. The vertex shader subtracts the row.
                x += (runner.Y - node.Y - crop.Top) * BrowserNode.WorkerScale * scale * node.RunLean;
                source.Z = 1 + node.RunLean;
                source.W = -202;
            }
            if (node.Walker is { HasTavernBadge: true } guest && node.Feet is { } basePoint &&
                mode == 0 && node.Effect == 0)
            {
                // Small enamel pin at the shoulder, at the worker's own depth.
                // Use the same subpixel offset, crop and occlusion as the body.
                float pin = scale * BrowserNode.WorkerScale;
                float shoulder = (basePoint.X + offsetX + lane.X) * scale + translateX + 10 * pin * node.RunLean;
                float collar = (basePoint.Y + offsetY + lane.Y) * scale + translateY;
                batch.Add(new DrawItem(new ScreenRect(shoulder - 4.6f * pin, collar - 11 * pin, 4.5f * pin, 4.5f * pin),
                    new Vector4(0, 0, -.5f, 0), new Vector4(1, 1, z + .000002f, 2), parameters));
                // Each worker follows a different phase on the simulation clock.
                float beat = ((guest.Game.SimulationTicks + guest.Index * 31) % 93) * (MathF.Tau / 93);
                float shine = .5f + .5f * MathF.Sin(beat);
                float crown = collar - (24 + shine * 2) * pin;
                batch.Add(Glint(shoulder - 2 * pin, crown, (11 + shine * 5) * pin, z + .000003f, .8f + .2f * shine));
                if (!view.LowDetail)
                    batch.Add(Glint(shoulder + 4 * pin, crown + 2 * pin, (11 - shine * 5) * pin, z + .000004f, .94f - .5f * shine));
                if (!view.LowDetail && guest.SerfState is Serf.State.Logging or Serf.State.Planting or
                    Serf.State.Farming or Serf.State.Mining or Serf.State.Baking)
                    source.Z = -.5f;
            }
            if (node.Walker is { IsKnight: true } knight && mode == 0 && node.Effect == 0)
            {
                // Unmasked body. Keep the armour in the same 26x23 coordinate
                // system after transparent margins are removed or mirrored.
                // Preserve the integer rank and death range. Eighths carry the team.
                source.Z = -1 - (knight.SerfType - Serf.Type.Knight0) - knight.Player / 8f;
                source.W = node.KnightPose;
                parameters = new(crop.Left, crop.Top, node.Light, parameters.W);
            }
            else if (node.Walker is { SerfType: Serf.Type.Dead, Animation: >= 169 and <= 178 } fallen)
            {
                var frame = WebAssets.Art.FallFrames[DuelPose.Knockback(fallen).Frame];
                source.Z = -6 - (fallen.Animation - 169) % 5 - fallen.Player / 8f;
                source.W = frame.Radians;
                parameters = new(crop.Left - frame.X, crop.Top - frame.Y, 1, parameters.W);
            }
            int landmark = node.Landmark;
            bool animate = landmark >= 0 && cut == 0 && !translucent && node.Light == 1;
            if (animate)
            {
                // Landmark arches are semicircles. The unused second profile
                // value carries simulation time, freezing with the game clock.
                style = 22 + landmark + sourceScale * .125f;
                if (node.Effect != 12) parameters = Vector4.Zero;
                source.W = (view.RoadGame?.SimulationTicks ?? 0) /
                    (float)(Global.TICKS_PER_SEC * GameState.DEFAULT_GAME_SPEED);
            }
            if (node.Panic > 0 && node.Feet is { } anchorFeet && mode == 0 && node.Effect == 0)
            {
                DrawFlight(node, (anchorFeet.X + offsetX + lane.X) * scale + translateX,
                    (anchorFeet.Y + offsetY + lane.Y) * scale + translateY, BrowserNode.WorkerScale * scale, z, parameters);
                continue;
            }
            if (node.Facade is { SiegeDamage: > 0 } hit && node.Opacity > 0)
                view.DamagedFacade(hit, x, y, z, scale, node, ref sourceWidth, ref sourceHeight, ref style);
            if (node.Facade is { BuildingType: Building.Type.Castle, IsMonument: false })
            {
                // Split the keep into two touching quads in the same draw. Both
                // use the full texture, door, construction mask and damage UVs.
                // Height's upper bits carry the corner. Negative width selects
                // the side, whose far edge is CastleRecess units behind the gate.
                int corner = RenderBuilding.CastleCorner - crop.Left;
                int splitHeight = -sourceHeight - corner * 65536;
                var rect = new ScreenRect(x, y, w, h);
                AddSprite(batch, rect, in source, sourceWidth, splitHeight, z, style, in parameters);
                AddSprite(batch, rect, in source, -sourceWidth, splitHeight, z, style, in parameters);
                continue;
            }
            AddSprite(batch, new ScreenRect(x, y, w, h), in source, sourceWidth, sourceHeight, z, style, in parameters);
            if (animate && landmark is 1 or 13)
            {
                // Centre the rotating plane on the end of the painted axle.
                // The smaller observatory mill is turned towards the right.
                bool crown = landmark == 1;
                float cx = x + w * (crown ? 134 : 332) / 384f;
                float cy = y + h * (crown ? 179 : 201) / 384f;
                float rw = w * (crown ? 198 : 119) / 384f, rh = h * (crown ? 227 : 154) / 384f;
                float phase = source.W * (crown ? 1.06f : 1.48f);
                float angle = (phase + .16f * MathF.Sin(phase * .82f)) % MathF.Tau;
                batch.Add(new DrawItem(new ScreenRect(cx-rw/2, cy-rh/2, rw, rh),
                    new Vector4(sails.X, sails.Y, angle, -203),
                    new Vector4(44, 44, z, texture.SourceScale(sails) > 1 ? 4 : 0), Vector4.One));
            }
        }
    }
}

internal static partial class BrowserInterop
{
    [JSImport("drawSmoke", Module)]
    internal static partial void DrawSmoke(int texture, int count,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> instances);

    [JSImport("drawShadows", Module)]
    internal static partial void DrawShadows(int texture, int count, int layer, bool buildings,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> instances);
}


