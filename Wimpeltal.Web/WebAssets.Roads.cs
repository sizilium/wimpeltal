using System.Numerics;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    // RenderRoadSegment anchors the upper endpoint two units below its origin.
    // Let both caps overlap adjoining segments without changing the map grid.
    internal const int RoadMarginX = 4, RoadMarginY = 2;
    const int RoadWidth = 32, RoadHeight = 41, RoadDensity = 4;
    const int RoadPixelsX = RoadWidth * RoadDensity, RoadPixelsY = RoadHeight * RoadDensity;

    static Art RoadRaster(byte[] pixels)
    {
        var art = new Art(RoadWidth, RoadHeight);
        art.ApplyPainting(0, 0, RoadPixelsX, RoadPixelsY, pixels, null, false, false, RoadDensity);
        return art;
    }

    static Art RoadGround(int id)
    {
        uint earth = id switch { 9 => 0x449eac, >= 6 => 0xd8cfc0, >= 3 => 0xd9ae77, _ => 0xc49b63 };
        int light = id == 9 ? 0 : (id % 3 - 1) * 13;
        var noise = new System.Random(402 + id / 3);
        var pixels = new byte[RoadPixelsX * RoadPixelsY * 4];
        for (int y = 0; y < RoadPixelsY; y++)
        {
            for (int x = 0; x < RoadPixelsX; x++)
            {
                int grain = noise.Next(-6, 7) + (int)(4 * Math.Sin(x * .13 + y * .24) + 4 * Math.Sin(x * .38 - y * .4));
                grain += (int)(6 * Math.Sin(2 * Math.PI * (2.0 * x / RoadPixelsX - 3.0 * y / RoadPixelsY)));
                Put(x, y, grain);
            }
        }

        // Inset stones have a sunlit lip and a small contact shadow.
        if (id != 9)
        {
            for (int i = 0; i < 125; i++)
            {
                int x = noise.Next(3, RoadPixelsX - 3), y = noise.Next(2, RoadPixelsY - 2);
                int span = noise.Next(1, id >= 6 ? 5 : 4);
                for (int j = -span; j <= span; j++)
                {
                    Put(x + j, y, 20 - Math.Abs(j) * 3);
                    Put(x + j, y + 1, -24 + Math.Abs(j) * 3);
                }
                Put(x, y - 1, 10);
            }
        }
        if (id < 9)
        {
            // Half-buried, irregular flat stones. Vary the proportion of
            // stone to sand, and shade each lip from the same sun direction.
            for (int i = 0; i < (id >= 6 ? 83 : id >= 3 ? 19 : 42); i++)
            {
                int cx = noise.Next(6,RoadPixelsX - 6), cy = noise.Next(4,RoadPixelsY - 4);
                int radius = noise.Next(2,6), tint = noise.Next(-18, 17);
                for (int y = -2; y <= 2; y++)
                for (int x = -radius; x <= radius; x++)
                {
                    if (Math.Abs(x) + Math.Abs(y) * 1.35 > radius + noise.NextDouble()) continue;
                    Put(cx+x, cy+y, tint + (y < 0 ? 31 : y == 2 ? -51 : -6) + noise.Next(-6,7));
                }
            }
        }
        // Patches of exposed cobble alternate with compacted loam. Wrap
        // clusters at texture boundaries because each link samples its own crop.
        if (id < 9)
        {
            uint rock = id >= 6 ? 0xbcb9b6u : id >= 3 ? 0xbf9368u : 0xad9674u;
            for (int patch = 0; patch < 16; patch++)
            {
                int cx = noise.Next(RoadPixelsX), cy = noise.Next(RoadPixelsY);
                for (int stone = 0; stone < 6; stone++)
                {
                    int sx = cx + noise.Next(-15, 16), sy = cy + noise.Next(-10, 11);
                    int rx = noise.Next(3, 8), ry = noise.Next(2, 5);
                    float tilt = noise.NextSingle() * .6f - .3f;
                    int tone = noise.Next(-14, 18);
                    for (int y = -ry - 2; y <= ry + 2; y++)
                    for (int x = -rx; x <= rx; x++)
                    {
                        float u = (float)x / rx, v = (y + tilt * x) / ry;
                        float edge = u * u + v * v + .25f * Math.Abs(u * v);
                        if (edge >= 1.2f) continue;
                        float mix = Math.Clamp(1.2f - edge, 0, .78f);
                        // Light catches the exposed upper edge; the lower edge
                        // sinks into the packed surface.
                        int shade = tone + (int)(-u * 16 - v * 42) + noise.Next(-6, 7);
                        shade += v < -.4f && edge > .55f ? 10 : 0;
                        uint rgb = Shade(rock, shade);
                        int i = (((sy + y + RoadPixelsY) % RoadPixelsY) * RoadPixelsX
                            + (sx + x + RoadPixelsX) % RoadPixelsX) * 4;
                        for (int c = 0; c < 3; c++)
                            pixels[i + c] = (byte)(pixels[i + c] * (1 - mix) + (byte)(rgb >> (8 * c)) * mix);
                    }
                }
            }
        }
        return RoadRaster(pixels);

        void Put(int x, int y, int grain)
        {
            int i = (y * RoadPixelsX + x) * 4;
            uint color = Shade(earth, light + grain);
            pixels[i] = (byte)color;
            pixels[i + 1] = (byte)(color >> 8);
            pixels[i + 2] = (byte)(color >> 16);
            pixels[i + 3] = 255;
        }
    }

    static Art RoadMask(int id)
    {
        int slope = 4 * (id % 9 - 4);
        int direction = id / 9;
        Vector2 start = new(direction == 2 ? 16 : 0, 2 + (direction == 0 ? Math.Max(-slope, 0) : 0));
        Vector2 delta = new(direction switch { 0 => 32, 1 => 16, _ => -16 }, direction == 0 ? slope : 20 + slope);
        float lengthSquared = delta.LengthSquared();
        var pixels = new byte[RoadPixelsX * RoadPixelsY * 4];
        var noise = new System.Random(732 + id);
        for (int y = 0; y < RoadPixelsY; y++)
        {
            float py = (y + .5f) * (RoadHeight + 2 * RoadMarginY) / RoadPixelsY - RoadMarginY;
            for (int x = 0; x < RoadPixelsX; x++)
            {
                float px = (x + .5f) * (RoadWidth + 2 * RoadMarginX) / RoadPixelsX - RoadMarginX;
                var local = new Vector2(px, py) - start;
                float progress = Math.Clamp(Vector2.Dot(local, delta) / lengthSquared, 0, 1);
                float distance = (local - progress * delta).Length();
                if (distance >= 4f) continue;
                float verge = .17f * MathF.Sin(px * 1.3f + py * .8f) + .12f * MathF.Sin(px * .6f - py * 2.1f)
                    + noise.NextSingle() * .38f - .19f;
                float taper = 4 * progress * (1 - progress);
                float shoulder = taper * (.24f * MathF.Sin(progress * 13 + id) + .12f * MathF.Sin(progress * 31));
                float cover = Math.Clamp((3.1f + verge + shoulder - distance) / 1.45f, 0, 1);
                int i = (y * RoadPixelsX + x) * 4;
                // Keep the centre sunlit. The dusty border fades into the
                // underlying terrain, also on sand, rock and snow.
                float rut = Math.Clamp(1 - Math.Abs(distance - 1.12f + verge * .43f) * 2.4f, 0, 1);
                float wear = .57f + taper * .34f * MathF.Sin(17 * progress + id);
                byte shade = (byte)(255 - 46 * Math.Clamp((distance - .6f) / 1.8f, 0, 1) - 37 * rut * wear);
                pixels[i] = pixels[i + 1] = pixels[i + 2] = shade;
                pixels[i + 3] = (byte)(255 * cover * cover * (3 - 2 * cover));
            }
        }
        return RoadRaster(pixels);
    }
}
