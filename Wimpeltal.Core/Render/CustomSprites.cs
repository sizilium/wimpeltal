using Wimpeltal.Data;
using System;

namespace Wimpeltal.Render;

class CustomSprites
{
    // Desktop PNGs are not embedded in the browser assembly. Do not allow
    // the AOT compiler to hoist their initialization across a platform check.
    static CustomSprites() { }

    public const uint LargeBuildingMarkerIndex = 52;
    public const uint ResidenceIndex = 194;
    public const uint ResidenceOccupiedIndex = 195;
    public const uint AlternatePortraitBase = 90000;
    public const uint ArenaIndex = 197;
    public const uint ArenaFrameIndex = 198;
    public const uint LumberjackFrameIndex = 199;
    public const uint ForesterFrameIndex = 200;
    public const uint BreweryIndex = 201;
    public const uint TavernIndex = 202;
    public const uint MerchantIndex = 203;
    public const uint MerchantFrameIndex = 204;
    public const uint BowyerIndex = 205;
    public const uint ArenaAwayIconIndex = 607;
    public const uint BeerIconIndex = 608;
    public const uint BeerHand = 12100;
    public const uint BowHand = 12200;
    public const uint TavernBadge = 12124;
    public const uint WheatHand = 12137;
    public const uint PairGrips = 12125;
    public const uint ArenaPromotionStart = 12000;
    public const int ArenaPromotionSize = 26;
    public const int ArenaPromotionFrameCount = 48;

    public static readonly Sprite Brewery = Load("brewery", -32, -47);
    public static readonly Sprite Tavern = Load("tavern", -31, -58);
    public static readonly Sprite Merchant = Load("merchant", -22, -33);
    public static readonly Sprite BeerIcon = Load("beer", 0, 0);
    public static readonly Sprite BeerLoad = Load("beer-load", -4, -6);
    public static readonly Sprite BonusBadge = Create(7, 7,
        [new(0, 0, 0, 0), new(17, 36, 63, 255), new(54, 189, 253, 255), new(68, 151, 25, 255), new(157, 241, 255, 255)],
        [0,0,0,1,0,0,0, 0,0,1,4,1,0,0, 0,1,4,3,2,1,0, 1,4,3,3,3,2,1, 0,1,2,3,2,1,0, 0,0,1,2,1,0,0, 0,0,0,1,0,0,0]);

    public static readonly Sprite Arena = Load("arena", -32, -35);
    public static readonly Sprite ArenaShadow = Load("arena-shadow", -32, -35);
    public static readonly Sprite ArenaFrame = Load("arena-frame", -32, -35);
    public static readonly Sprite ArenaFrameShadow = Load("arena-frame-shadow", -32, -35);
    public static readonly Sprite ArenaAwayIcon = Load("arena-away", 0, 0);

    public static Sprite[] LoadArenaPromotionFrames()
    {
        var frames = new Sprite[ArenaPromotionFrameCount];
        for (int frame = 0; frame < frames.Length; ++frame)
            frames[frame] = Sprite.CreateFromData(ArenaPromotionSize, ArenaPromotionSize, Promotion.Pixels(frame, 1));
        return frames;
    }

    // Native copy of the seated figures and work-Tavern gestures. The two
    // layers use the same anchor, with the table behind the guests.
    internal const uint GuestBase = 55000;
    internal const uint Table = GuestBase + 160;

    internal static void AddTavernGuests(TextureAtlasManager atlas)
    {
        var sheet = Load("tavern-guests", 0, 0);
        var data = sheet.GetData();
        for (int i = 0; i <= 160; i++)
        {
            if (i is >= 20 and < 32) continue;
            int w = i == 160 ? 70 : 20;
            var pixels = new byte[w * 20 * 4];
            for (int y = 0; y < 20; y++)
                Array.Copy(data, 4 * ((i / 16 * 20 + y) * (int)sheet.Width + i % 16 * 20),
                    pixels, 4 * y * w, 4 * w);
            atlas.AddSprite(Layer.Objects, GuestBase + (uint)i, Sprite.CreateFromData((uint)w, 20, pixels));
        }
    }

    internal static (uint Frame, int X, int Y, int Width, int Height) NativeGuest(Serf guest,
        bool left, bool hands, TavernScene.Action gesture, int frame)
    {
        int job = guest.SerfType switch
        {
            Serf.Type.Forester => 1, Serf.Type.Farmer => 2, Serf.Type.Baker => 3, Serf.Type.Miner => 4, _ => 0
        };
        int side = left ? 1 : 0;
        int cell = hands ? 32 + (2 * (int)gesture + side) * TavernScene.Steps + frame
            : (guest.IsFemale ? 10 : 0) + job * 2 + side;
        return (GuestBase + (uint)cell, -10, -12, 20, 20);
    }

    // Keep procedural art independent of desktop-only embedded sprites.
    internal static class Promotion
    {
        // Precompute the little shower once. Its age follows simulation time,
        // so pausing or loading mid-flight preserves the same stars.
        internal static byte[] Pixels(int frame, int density)
        {
            int width = ArenaPromotionSize * density;
            var pixels = new byte[width * width * 4];
            float time = frame / (ArenaPromotionFrameCount - 1f);
            ReadOnlySpan<(float Delay, float Drift, float Radius)> stars =
                [(0, 0, 3.9f), (.08f, -8, 2.7f), (.15f, 8, 3), (.25f, -4, 2), (.32f, 4, 1.8f)];
            foreach (var (delay, drift, radius) in stars)
            {
                float t = (time - delay) / .68f;
                if (t <= 0 || t >= 1) continue;
                float rise = t * (2 - t);
                float cx = 13 + drift * (.35f + .65f * rise) + .7f * MathF.Sin(7 * t + drift);
                float cy = 22 - 17 * rise;
                float opacity = Math.Min(1, t * 8) * Math.Min(1, (1 - t) * 2.1f);
                float size = radius * (.84f + .16f * MathF.Sin(14 * t));
                for (int y = Math.Max(0, (int)((cy - 5) * density)); y < Math.Min(width, (cy + 5) * density); y++)
                for (int x = Math.Max(0, (int)((cx - 5) * density)); x < Math.Min(width, (cx + 5) * density); x++)
                {
                    float dx = Math.Abs((x + .5f) / density - cx) / size;
                    float dy = Math.Abs((y + .5f) / density - cy) / size;
                    float ray = dx + dy + 3 * dx * dy;
                    float glow = Math.Max(0, 1 - dx * dx - dy * dy);
                    float cover = Math.Clamp(.5f + (1 - ray) * size * density, 0, 1);
                    byte alpha = (byte)(255 * opacity * Math.Max(cover, .38f * glow));
                    int k = (y * width + x) * 4;
                    if (alpha <= pixels[k+3]) continue;
                    pixels[k] = ray < .57f ? (byte)210 : (byte)38;
                    pixels[k+1] = ray < .57f ? (byte)255 : (byte)181;
                    pixels[k+2] = 255;
                    pixels[k+3] = alpha;
                }
            }
            return pixels;
        }
    }

    static readonly Sprite ResidenceBase = Load("residence", -16, -19);
    public static readonly Sprite Residence = CreateResidence(occupied: false);
    public static readonly Sprite ResidenceOccupied = CreateResidence(occupied: true);
    public static readonly Sprite ResidenceShadow = Load("residence-shadow", -14, -1);

    static Sprite CreateResidence(bool occupied)
    {
        var pixels = (byte[])ResidenceBase.GetData().Clone();
        if (!occupied)
        {
            DrawDetail(16, 17,
            [
                "###",
                "#+-",
                "#+-",
                "#+-",
                "#+o",
                "#+-",
                "#+-",
                "#+-",
                "---"
            ]);
        }
        else
        {
            DrawDetail(6, 17,
            [
                "..R..y..",
                ".RrryYr.",
                "..grgrG.",
                ".GgGgGg.",
                ".o++++-.",
                "..####.."
            ]);
        }

        return new PositionedSprite(Sprite.CreateFromData(ResidenceBase.Width, ResidenceBase.Height, pixels),
            ResidenceBase.OffsetX, ResidenceBase.OffsetY);

        void DrawDetail(int left, int top, string[] rows)
        {
            for (int y = 0; y < rows.Length; ++y)
            for (int x = 0; x < rows[y].Length; ++x)
            {
                int rgb = rows[y][x] switch
                {
                    '#' => 0x552200,
                    '-' => 0x773300,
                    '+' => 0x995522,
                    'o' => 0xbb8855,
                    'R' => 0xee6655,
                    'r' => 0xbb3322,
                    'Y' => 0xffdd88,
                    'y' => 0xeeaa44,
                    'g' => 0x668833,
                    'G' => 0x334411,
                    _ => -1
                };
                if (rgb < 0)
                    continue;

                int offset = ((top + y) * (int)ResidenceBase.Width + left + x) * 4;
                pixels[offset] = (byte)rgb;
                pixels[offset + 1] = (byte)(rgb >> 8);
                pixels[offset + 2] = (byte)(rgb >> 16);
            }
        }
    }

    static Sprite Load(string name, int x, int y)
    {
        using var stream = typeof(CustomSprites).Assembly.GetManifestResourceStream($"Wimpeltal.assets.{name}.png");
        return new PositionedSprite(Sprite.CreateFromStream(stream), x, y);
    }

    sealed class PositionedSprite : Sprite
    {
        public PositionedSprite(Sprite original, int x, int y) : base(original)
        {
            offsetX = x;
            offsetY = y;
            data = original.GetData();
        }
    }

    static readonly Color[] SpeedButtonsColors =
    [
        new(84, 100, 124, 255),
        new(81, 89, 101, 255),
        new(73, 88, 112, 255),
        new(76, 83, 95, 255),
        new(74, 80, 92, 255),
        new(69, 82, 106, 255),
        new(59, 87, 135, 255),
        new(79, 86, 98, 255),
        new(79, 94, 118, 255),
        new(79, 111, 159, 255),
        new(91, 123, 171, 255),
        new(67, 99, 147, 255),
        new(239, 239, 239, 255),
        new(72, 79, 89, 255),
        new(57, 69, 90, 255),
        new(70, 76, 87, 255),
        new(65, 79, 100, 255),
        new(51, 79, 123, 255),
        new(53, 65, 84, 255),
        new(51, 61, 79, 255),
        new(84, 92, 103, 255),
        new(96, 114, 134, 255),
        new(110, 128, 146, 255),
        new(115, 151, 191, 255),
        new(27, 51, 91, 255),
        new(126, 142, 158, 255),
        new(94, 103, 112, 255),
        new(90, 99, 109, 255),
        new(143, 179, 215, 255),
        new(61, 73, 96, 255),
        new(43, 67, 115, 255),
    ];

    static readonly byte[] SpeedButtonsColorIndices =
    [
        0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x01, 0x00, 0x02, 0x03, 0x04, 0x05, 0x06, 0x06, 0x06, 0x06,
        0x02, 0x07, 0x08, 0x07, 0x07, 0x08, 0x09, 0x09, 0x08, 0x07, 0x08, 0x01, 0x01, 0x00, 0x01, 0x01,
        0x00, 0x0a, 0x0a, 0x08, 0x07, 0x08, 0x03, 0x04, 0x05, 0x04, 0x04, 0x02, 0x03, 0x03, 0x02, 0x0b,
        0x0b, 0x00, 0x0c, 0x0c, 0x00, 0x00, 0x0c, 0x0c, 0x08, 0x02, 0x0c, 0x0c, 0x03, 0x03, 0x0b, 0x0b,
        0x09, 0x00, 0x0c, 0x03, 0x04, 0x0c, 0x0d, 0x06, 0x09, 0x0e, 0x0c, 0x0f, 0x0d, 0x0c, 0x0d, 0x0f,
        0x0c, 0x04, 0x0b, 0x0b, 0x08, 0x0c, 0x04, 0x0d, 0x0c, 0x0d, 0x0d, 0x0c, 0x04, 0x04, 0x0c, 0x04,
        0x06, 0x06, 0x07, 0x0c, 0x0c, 0x01, 0x01, 0x0c, 0x0c, 0x01, 0x05, 0x0c, 0x0c, 0x0c, 0x0c, 0x03,
        0x07, 0x09, 0x05, 0x0c, 0x0c, 0x02, 0x0c, 0x0c, 0x08, 0x09, 0x05, 0x0c, 0x0c, 0x05, 0x0c, 0x0c,
        0x10, 0x0c, 0x0c, 0x10, 0x11, 0x05, 0x0c, 0x0c, 0x05, 0x0c, 0x0c, 0x10, 0x0c, 0x0c, 0x10, 0x0c,
        0x0c, 0x05, 0x06, 0x01, 0x0c, 0x0c, 0x04, 0x04, 0x0c, 0x0c, 0x04, 0x00, 0x0c, 0x0c, 0x0c, 0x0c,
        0x0c, 0x0c, 0x02, 0x12, 0x0c, 0x0c, 0x0c, 0x0c, 0x0c, 0x0c, 0x13, 0x02, 0x0c, 0x0c, 0x0c, 0x0c,
        0x0c, 0x0c, 0x0c, 0x0c, 0x0c, 0x02, 0x10, 0x0c, 0x0c, 0x0c, 0x0c, 0x0c, 0x0c, 0x0c, 0x0c, 0x0c,
        0x0c, 0x0c, 0x0c, 0x08, 0x14, 0x0c, 0x0c, 0x01, 0x07, 0x0c, 0x0c, 0x07, 0x02, 0x0c, 0x0c, 0x0c,
        0x0c, 0x04, 0x0d, 0x11, 0x15, 0x0c, 0x0c, 0x16, 0x0c, 0x0c, 0x16, 0x17, 0x0e, 0x0c, 0x0c, 0x0e,
        0x0c, 0x0c, 0x13, 0x0c, 0x0c, 0x13, 0x18, 0x02, 0x0c, 0x0c, 0x02, 0x0c, 0x0c, 0x02, 0x0c, 0x0c,
        0x02, 0x0c, 0x0c, 0x08, 0x09, 0x05, 0x0c, 0x0c, 0x05, 0x05, 0x0c, 0x0c, 0x05, 0x02, 0x0c, 0x0c,
        0x03, 0x03, 0x0b, 0x0b, 0x06, 0x05, 0x0c, 0x04, 0x04, 0x0c, 0x04, 0x11, 0x06, 0x19, 0x0c, 0x1a,
        0x1b, 0x0c, 0x1b, 0x1a, 0x0c, 0x1a, 0x1c, 0x1c, 0x05, 0x0c, 0x0d, 0x0d, 0x0c, 0x04, 0x0d, 0x0c,
        0x0d, 0x0d, 0x0c, 0x04, 0x06, 0x06, 0x05, 0x04, 0x0d, 0x05, 0x05, 0x04, 0x04, 0x05, 0x08, 0x07,
        0x07, 0x08, 0x09, 0x09, 0x09, 0x09, 0x02, 0x03, 0x02, 0x03, 0x03, 0x00, 0x0a, 0x0a, 0x00, 0x07,
        0x08, 0x07, 0x07, 0x08, 0x07, 0x07, 0x08, 0x09, 0x09, 0x10, 0x0d, 0x10, 0x0d, 0x0d, 0x10, 0x0d,
        0x0d, 0x10, 0x0f, 0x0f, 0x1d, 0x1e, 0x11,
    ];

    public static readonly Sprite SpeedButtons = Create(49, 7, SpeedButtonsColors, SpeedButtonsColorIndices);

    static Sprite Create(uint width, uint height, Color[] colors, byte[] colorIndices)
    {
        if (colorIndices.Length != width * height)
            throw new ArgumentException("Color indices length must match width times height");

        var data = new byte[width * height * 4];
        int index = 0;

        for (int i = 0; i < colorIndices.Length; i++)
        {
            var color = colors[colorIndices[i]];

            data[index++] = color.R;
            data[index++] = color.G;
            data[index++] = color.B;
            data[index++] = color.A;
        }

        return Sprite.CreateFromData(width, height, data);
    }
}
