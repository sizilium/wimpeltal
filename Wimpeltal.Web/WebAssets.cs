using Wimpeltal.Data;
using Wimpeltal.Render;
using Asset = Wimpeltal.Data.Data.Resource;
using AssetBuffer = Wimpeltal.Data.Buffer;
using Pixel = Wimpeltal.Data.Sprite.Color;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets() : DataSource("web")
{
    const uint Ink = 0x192c3e;
    const uint Brass = 0xffc25a;
    const uint Linen = 0xfff1cb;
    const uint Night = 0x122940;
    const uint Wood = 0x853e2d;
    const uint PaleWood = 0xed9e60;
    const uint White = 0xffffff;

    public override string Name => "Wimpeltal Web";
    public override bool Check() => true;
    public override DataLoadResult Load()
    {
        loaded = true;
        return DataLoadResult.AllLoaded;
    }

    public override AssetBuffer GetSound(uint index) => null;
    public override AssetBuffer GetMusic(uint index) => null;

    public override int GetAnimationPhaseCount(int animation) => 8;
    public override bool AnimateIdleWorkers => true;

    public override Animation GetArenaSparringAnimation(int animation, int phase, bool left)
    {
        var pose = MakeAnimation(animation, phase);
        int stepTowardOpponent = ((phase >> 3) + animation) % 4;
        pose.X = (left ? -1 : 1) * (8 - stepTowardOpponent);
        pose.Y -= 3;
        return pose;
    }

    public override bool MirrorArenaSprite(uint index, bool head, bool facesLeft) =>
        facesLeft != (!head && index is >= 352 and < 401);

    // Immutable walking samples are shared by all workers at a given phase.
    // Arena poses are modified by the caller and must stay private.
    readonly Animation[][] steps = new Animation[81][];
    public override Animation GetAnimation(int animation, int phase)
    {
        if ((uint)animation < steps.Length)
        {
            var row = steps[animation] ??= new Animation[Serf.WalkingDuration(animation % 9 - 4)];
            if ((uint)phase < row.Length)
                return row[phase] ??= MakeAnimation(animation, phase);
        }
        return MakeAnimation(animation, phase);
    }

    internal static int WalkingStrides(int slope) => slope switch { <= 3 => 3, <= 5 => 4, _ => 5 };

    static Animation MakeAnimation(int animation, int phase)
    {
        // A miner approaches the hoist and comes back with the actual yield.
        // Stay in the walking frame range so RenderSerf attaches ore or tools.
        if (animation is >= 125 and <= 128)
        {
            int duration = animation is 125 or 128 ? 384 : 304;
            int passed = Math.Clamp(duration - phase - 1, 0, duration - 1);
            int distance = animation switch
            {
                125 => 0, 126 => passed * 5 / duration, 127 => 5, _ => 5 - passed * 5 / duration
            };
            int frameInStep = animation is 126 or 128 ? passed * 8 / duration : 0;
            return new Animation
            {
                Sprite = (byte)((animation <= 126 ? 24 : 0) + frameInStep),
                X = -distance, Y = frameInStep is 2 or 6 ? -1 : 0
            };
        }
        int slope = animation is >= 89 and <= 97 ? animation - 89 : animation % 9;
        // Shorter steps uphill, longer strides downhill. Finish each crossing on a planted foot.
        float remaining = Math.Clamp((phase + 1) / (float)Serf.WalkingDuration(slope - 4), 0, 1);
        // One stride covers two grounded steps. More time on a hill
        // slows the cadence without making the feet run in place.
        int strides = WalkingStrides(slope);
        int step = (int)((1 - remaining) * strides * 8) & 7;
        bool walking = animation < 81 || animation is >= 89 and <= 97;
        bool enteringDoor = animation is >= 89 and <= 97;
        int direction = enteringDoor ? 4 : animation < 81 ? animation / 9 % 6 :
            animation is >= 81 and <= 86 ? animation - 81 :
            animation is >= 110 and <= 115 ? animation - 110 : animation % 6;
        int frame = direction * 8 + (walking ? step : 0);
        if (!walking)
        {
            int workPose = (phase >> 4) & 7;
            frame = animation switch
            {
                98 or 100 => 0x80, // Waiting for the next plank or stone.
                >= 102 and <= 109 => 0x80 + (7 - workPose),
                87 or 88 or >= 116 and <= 123 => 0x80 + (7 - workPose),
                >= 125 and <= 130 or >= 135 and <= 146 => 0x80 + workPose,
                124 => 0xb0 + workPose,
                131 or 133 => 0x88 + workPose,
                132 or 134 => 0x80 + workPose,
                >= 157 and <= 166 => 0xc0 + (workPose + animation) % 8,
                >= 169 and <= 178 => (animation < 174 ? 0 : 8) + 7 - Math.Clamp(phase >> 5, 0, 7),
                >= 147 and <= 180 => 0x80 + (workPose + animation) % 8,
                _ => frame
            };
            // The work state ends one update before the first homeward
            // step. Let the normal walking code attach the actual harvest.
            if (animation is 120 or 135 or 136)
                return new Animation { Sprite = 0 };
            return new Animation { Sprite = (byte)frame };
        }

        ReadOnlySpan<int> dx = [32, 16, -16, -32, -16, 16];
        ReadOnlySpan<int> dy = [0, 20, 20, 0, -20, -20];
        float lift = .16f * (1 - MathF.Cos(MathF.Tau * 2 * strides * remaining));
        // A delivery starts at its flag. The normal return walk starts halfway to the door.
        float displacement = enteringDoor ? 0.5f - remaining : -remaining;
        var exact = new System.Numerics.Vector2(displacement * dx[direction],
            displacement * (dy[direction] - 4 * (slope - 4)) - lift);
        int x = (int)MathF.Round(exact.X), y = (int)MathF.Round(exact.Y);
        return new Animation
        {
            Sprite = (byte)frame,
            X = x, Y = y,
            Subpixel = exact - new System.Numerics.Vector2(x, y),
            StepLift = lift
        };
    }

    public override Sprite GetUiFont() => new Art(256, 256) { DetailedPixels = BrowserInterop.Font() };

    public override Sprite GetGuildBanner(bool wheat)
    {
        var art = new Art(GuildBanner.Width, GuildBanner.Height);
        art.ApplyPainting(0, 0, GuildBanner.Width * 4, GuildBanner.Height * 4,
            GuildBanner.Pixels(wheat, 4), null, false, false, 4);
        return art;
    }

    public override Sprite[] GetArenaPromotionFrames()
    {
        var frames = new Sprite[CustomSprites.ArenaPromotionFrameCount];
        for (int frame = 0; frame < frames.Length; frame++)
        {
            var art = new Art(CustomSprites.ArenaPromotionSize, CustomSprites.ArenaPromotionSize);
            const int width = CustomSprites.ArenaPromotionSize * 2;
            art.ApplyPainting(0, 0, width, width, CustomSprites.Promotion.Pixels(frame, 2), null, false, false, 2);
            frames[frame] = art;
        }
        return frames;
    }

    // Playback controls are drawn by the HTML panel.
    public override Sprite GetSpeedButtons() => new Art(1, 1);

    public override Tuple<Sprite, Sprite> GetSpriteParts(Asset resource, uint index) =>
        Tuple.Create<Sprite, Sprite>(null, GetSprite(resource, index, Pixel.Transparent));

    public override Sprite GetSprite(Asset resource, uint index, Pixel color)
    {
        uint team = color.Alpha == 0 ? 0x4a9ac5u : (uint)(color.Red << 16 | color.Green << 8 | color.Blue);
        int id = (int)index;
        Sprite sprite = resource switch
        {
            Asset.MapMaskUp or Asset.MapMaskDown => TerrainMask(id, resource == Asset.MapMaskUp),
            Asset.MapGround => Ground(id),
            Asset.PathGround => RoadGround(id),
            Asset.PathMask => RoadMask(id),
            Asset.MapWaves => Waves(id),
            Asset.MapBorder => BorderPost(id, team),
            Asset.MapObject => id >= 144 ? PaintedBuilding(id, team) : MapObject(id, team),
            Asset.MapShadow => MapShadow(id),
            Asset.SerfShadow => Shadow(18, 6, -8, -3),
            Asset.SerfHead => PaintedHead(id),
            Asset.SerfTorso => PaintedTorso(id, team),
            Asset.GameObject => GameObject(id),
            Asset.Cursor => Cursor(),
            _ => InterfaceSprite(resource, id)
        };
        // GetSpriteInfo must not repaint atlas sources during gameplay just
        // to recover a footprint. Keep the original unpadded dimensions.
        if (color.Alpha == 0 && sprite != null)
            CacheSpriteInfo(resource, index, sprite);
        return sprite;
    }

    static Art TerrainMask(int id, bool up)
    {
        int left = id % 9 - 4, right = id / 9 - 4;
        if (id >= 81 || Math.Abs(left - right) > 4)
            return null;

        int y1 = (up ? 20 : -20) + (up ? 4 : -4) * left;
        int y2 = (up ? 20 : -20) + (up ? 4 : -4) * right;
        int top = Math.Min(0, Math.Min(y1, y2));
        int bottom = Math.Max(0, Math.Max(y1, y2));
        var art = new Art(32, bottom - top + 1, 0, top);
        art.Triangle(White, (0, y1 - top), (16, -top), (32, y2 - top), joinEdges: true);
        return art;
    }

    readonly Dictionary<int, byte[]> materials = new();

    Art Ground(int id)
    {
        uint fill = id switch { < 8 => 0x63993eu, < 16 => 0x788587u, < 24 => 0xd8e6dfu, < 32 => 0xe1ad63u, _ => 0x187f91u };
        // The map supplies eight light levels per surface. Flat ground is level four.
        ReadOnlySpan<int> sunlight = [-42, -30, -19, -8, 0, 9, 18, 30];
        // Grass softens the edge between neighbouring faces. Keep full relief on rock and snow.
        int shade = id < 8 ? sunlight[id] * 3 / 5 : id < 32 ? sunlight[id % 8] : 0;
        var art = new Art(32, 41);
        for (int y = 0; y < 41; y++)
            art.Line(0, y, 31, y, Shade(fill, shade + (int)(5 * Math.Cos(y * Math.Tau / 40))));

        var random = new System.Random(674 + id / 8);
        for (int i = 0; i < 23; i++)
        {
            int x = random.Next(32), y = random.Next(41);
            uint highlight = Shade(fill, shade + 23);
            uint lowlight = Shade(fill, shade - 12);
            if (id < 8 && i % 3 == 0)
            {
                art.Line(x - 2, y - 1, x, y + 1, lowlight);
                art.Line(x, y + 1, x + 1, y - 2, highlight);
                if (i % 7 == 0)
                    art.Dot(x + 1, y - 2, 0xbeca6e);
            }
            else if (id is >= 8 and < 24 && i % 3 == 0)
            {
                art.Line(x - 2, y + 1, x + 2, y - 1, lowlight);
                art.Line(x, y + 1, x + 3, y, highlight);
            }
            else
                art.Rect(x, y, i % 4 == 0 ? 3 : 1, 1, i % 2 == 0 ? highlight : lowlight);
        }
        int material = id switch { < 8 => 0, < 24 => 1, < 32 => 2, _ => 3 };
        if (!materials.TryGetValue(material, out var detail))
        {
            detail = BrowserInterop.Material(material);
            materials.Add(material, detail);
        }
        art.TintGround(detail, id % 8);
        return art;
    }

    static Art Waves(int id)
    {
        var art = new Art(48, 19);
        // Subpixel water ribbons. The envelope and phase wrap at frame 16.
        const int width = 48 * 4, height = 19 * 4;
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < 6; i++)
        {
            double phase = Math.Tau * (id + i * 7) / 16;
            double crest = .5 - .5 * Math.Cos(phase);
            double cy = 2 + i * 5 % 14 + 1.45 * crest;
            // A full wave tile is a 32-wide parallelogram inside its 48-wide
            // quad. Follow the sloping banks even when both halves are wet.
            double cx = 16 - .8 * cy + 6 + i * 13 % 21 + 1.35 * Math.Sin(phase);
            double span = 2 + crest * (1.5 + i % 3);
            for (int x = Math.Max(0, (int)((cx - span) * 4)); x < Math.Min(width, (cx + span) * 4); x++)
            {
                double dx = (x + .5) / 4 - cx;
                double envelope = 1 - dx * dx / (span * span);
                if (envelope <= 0) continue;
                double ridge = cy + .52 * Math.Sin(dx * .74 + phase + i);
                for (int y = Math.Max(0, (int)((ridge - 1) * 4)); y < Math.Min(height, (ridge + 2) * 4); y++)
                {
                    double dy = (y + .5) / 4 - ridge;
                    double light = Math.Exp(-dy * dy * 5.5);
                    double dark = Math.Exp(-Math.Pow(dy - .74, 2) * 3.5);
                    int at = (y * width + x) * 4;
                    pixels[at] = (byte)(147 + 68 * light);
                    pixels[at + 1] = (byte)(124 + 107 * light);
                    pixels[at + 2] = (byte)(22 + 123 * light);
                    double lateral = (x + .5) / 4 + .8 * (y + .5) / 4 - 32;
                    double shoreFade = Math.Clamp((15.5 - Math.Abs(lateral)) * .5, 0, 1);
                    pixels[at + 3] = (byte)(shoreFade * crest * envelope * (161 * light + 70 * dark));
                }
            }
        }
        art.ApplyPainting(0, 0, width, height, pixels, null, false, false, 4);
        return art;
    }

    public override Sprite GetBorderPost(uint index, Sprite original, Pixel color) =>
        BorderPost((int)index, (uint)(color.Red << 16 | color.Green << 8 | color.Blue));

    Art BorderPost(int id, uint team)
    {
        var art = new Art(7, 10, -3, -8);
        if (id == 9)
        {
            art.Ellipse(3, 7, 3, 1, 0x598c90);
            art.Ellipse(3, 6, 2, 1, Wood);
            art.Triangle(Ink, (1, 6), (3, 0), (6, 6));
            art.Triangle(team, (2, 5), (3, 1), (5, 5));
            art.Dot(3, 2, Linen);
            Paint(art, 10, 5, team: team, area: (1, 1, 12, 17));
            return art;
        }

        uint stone = id < 3 ? 0xb9ab8f : id < 6 ? 0xc49867u : 0xc3d0d0;
        int crown = 1 + id % 3;
        art.Ellipse(3, 8, 3, 1, 0x514b3d);
        art.Triangle(0x494437, (0, 8), (2, crown), (6, 8));
        art.Triangle(0x494437, (2, crown), (5, crown - 1), (6, 8));
        art.Triangle(stone, (1, 7), (2, crown + 1), (5, crown));
        art.Triangle(Shade(stone, -26), (1, 7), (5, crown), (4, 8));
        art.Triangle(Shade(stone, -50), (5, crown), (6, 7), (4, 8));
        art.Line(2, crown + 2, 4, crown + 1, team);
        art.Dot(2, crown + 2, Shade(team, 48));
        art.Line(2, crown, 4, crown - 1, id >= 6 ? 0xf6eee0 : Shade(stone, 30));
        // Each inclination uses the same ground contact and a different exposed height.
        Paint(art, 10, id % 3 == 1 ? 3 : 4, team: team, area: (0, 2 * crown, 14, 20 - 2 * crown));
        return art;
    }

    static Art Cursor()
    {
        var art = new Art(16, 20);
        art.Triangle(Ink, (0, 0), (0, 17), (12, 12));
        art.Triangle(Linen, (2, 3), (2, 13), (9, 11));
        art.Line(6, 10, 10, 17, Linen, 2);
        return art;
    }

    static uint Shade(uint color, int amount)
    {
        int r = Math.Clamp((int)(color >> 16) + amount, 0, 255);
        int g = Math.Clamp((int)(color >> 8 & 255) + amount, 0, 255);
        int b = Math.Clamp((int)(color & 255) + amount, 0, 255);
        return (uint)(r << 16 | g << 8 | b);
    }

    internal sealed partial class Art : Sprite
    {
        public byte[] DetailedPixels { get; set; }
        internal byte[] ZoomPixels { get; private set; }

        public Art(int w, int h, int x = 0, int y = 0, int dx = 0, int dy = 0) : base((uint)w, (uint)h)
        {
            offsetX = x;
            offsetY = y;
            deltaX = dx;
            deltaY = dy;
            DetailedPixels = new byte[w * h * 16];
        }

        public override Sprite ClearTo(int height)
        {
            if (height <= Height)
                return base.ClearTo(height);

            var padded = new Art((int)Width, height, OffsetX, OffsetY, DeltaX, DeltaY);
            data.CopyTo(padded.data, 0);
            DetailedPixels.CopyTo(padded.DetailedPixels, 0);
            if (ZoomPixels != null)
            {
                padded.ZoomPixels = new byte[(int)Width * height * 64];
                ZoomPixels.CopyTo(padded.ZoomPixels, 0);
            }
            return padded;
        }

        public void Dot(int x, int y, uint rgb, byte alpha = 255)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height)
                return;
            Write(data, (int)Width, x, y, rgb, alpha);
            HighDot(x * 2, y * 2, rgb, alpha);
            HighDot(x * 2 + 1, y * 2, rgb, alpha);
            HighDot(x * 2, y * 2 + 1, rgb, alpha);
            HighDot(x * 2 + 1, y * 2 + 1, rgb, alpha);
        }

        void HighDot(int x, int y, uint rgb, byte alpha = 255)
        {
            if (x >= 0 && x < Width * 2 && y >= 0 && y < Height * 2)
                Write(DetailedPixels, (int)Width * 2, x, y, rgb, alpha);
        }

        static void Write(byte[] pixels, int w, int x, int y, uint rgb, byte alpha)
        {
            int i = (y * w + x) * 4;
            pixels[i] = (byte)rgb;
            pixels[i + 1] = (byte)(rgb >> 8);
            pixels[i + 2] = (byte)(rgb >> 16);
            pixels[i + 3] = alpha;
        }

        public void TintGround(byte[] detail, int variation)
        {
            int w = (int)Width * 4, h = (int)Height * 4;
            if (detail.Length != w * h * 4) return;
            ZoomPixels = new byte[detail.Length];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    int source = (((y + 34 * variation) % h) * w + (x + 22 * variation) % w) * 4;
                    int basePixel = ((y / 2) * (w / 2) + x / 2) * 4;
                    for (int channel = 0; channel < 3; channel++)
                        ZoomPixels[i + channel] = (byte)((DetailedPixels[basePixel + channel] * 3 + detail[source + channel]) / 4);
                    ZoomPixels[i + 3] = DetailedPixels[basePixel + 3];
                }
            }
        }

        public void Rect(int x, int y, int w, int h, uint rgb)
        {
            for (int row = y; row < y + h; row++)
                for (int column = x; column < x + w; column++)
                    Dot(column, row, rgb);
        }

        public void Ellipse(int x, int y, int rx, int ry, uint rgb, byte alpha = 255)
        {
            for (int j = -ry; j <= ry; j++)
                for (int i = -rx; i <= rx; i++)
                    if (i * i * ry * ry + j * j * rx * rx <= rx * rx * ry * ry &&
                        x + i >= 0 && x + i < Width && y + j >= 0 && y + j < Height)
                        Write(data, (int)Width, x + i, y + j, rgb, alpha);

            int radiusX = 4 * rx + 2, radiusY = 4 * ry + 2;
            int limit = radiusX * radiusX * radiusY * radiusY;
            for (int j = -ry * 2; j <= ry * 2 + 1; j++)
                for (int i = -rx * 2; i <= rx * 2 + 1; i++)
                    if ((2 * i - 1) * (2 * i - 1) * radiusY * radiusY +
                        (2 * j - 1) * (2 * j - 1) * radiusX * radiusX <= limit)
                        HighDot(2 * x + i, 2 * y + j, rgb, alpha);
        }

        public void Line(int x, int y, int endX, int endY, uint rgb, int thickness = 1)
        {
            int steps = Math.Max(Math.Abs(endX - x), Math.Abs(endY - y));
            for (int step = 0; step <= steps; step++)
            {
                int px = steps == 0 ? x : x + (int)Math.Round((endX - x) * (double)step / steps);
                int py = steps == 0 ? y : y + (int)Math.Round((endY - y) * (double)step / steps);
                Rect(px - thickness / 2, py - thickness / 2, thickness, thickness, rgb);
            }
        }

        public void Triangle(uint rgb, (int X, int Y) a, (int X, int Y) b, (int X, int Y) c, bool joinEdges = false)
        {
            static int Edge((int X, int Y) p, (int X, int Y) q, int x, int y) =>
                (2 * x + 1 - 2 * p.X) * (q.Y - p.Y) - (2 * y + 1 - 2 * p.Y) * (q.X - p.X);

            for (int y = Math.Max(0, Math.Min(a.Y, Math.Min(b.Y, c.Y))); y < Math.Min(Height, Math.Max(a.Y, Math.Max(b.Y, c.Y))); y++)
            {
                for (int x = Math.Max(0, Math.Min(a.X, Math.Min(b.X, c.X))); x < Math.Min(Width, Math.Max(a.X, Math.Max(b.X, c.X))); x++)
                {
                    int u = Edge(a, b, x, y), v = Edge(b, c, x, y), w = Edge(c, a, x, y);
                    if ((u <= 0 && v <= 0 && w <= 0) || (u >= 0 && v >= 0 && w >= 0))
                        Write(data, (int)Width, x, y, rgb, 255);
                }
            }

            var da = (a.X * 2, a.Y * 2);
            var db = (b.X * 2, b.Y * 2);
            var dc = (c.X * 2, c.Y * 2);
            for (int y = 2 * Math.Max(0, Math.Min(a.Y, Math.Min(b.Y, c.Y))); y < 2 * Math.Min(Height, Math.Max(a.Y, Math.Max(b.Y, c.Y))); y++)
                for (int x = 2 * Math.Max(0, Math.Min(a.X, Math.Min(b.X, c.X))); x < 2 * Math.Min(Width, Math.Max(a.X, Math.Max(b.X, c.X))); x++)
                {
                    int u = Edge(da, db, x, y), v = Edge(db, dc, x, y), w = Edge(dc, da, x, y);
                    // Neighbouring faces round their texture coordinates independently
                    // at fractional zoom. Overlap by half a mask texel to seal cracks.
                    int pad = joinEdges ? 32 : 0;
                    if ((u <= pad && v <= pad && w <= pad * 2) || (u >= -pad && v >= -pad && w >= -pad * 2))
                        HighDot(x, y, rgb);
                }
        }
    }
}

