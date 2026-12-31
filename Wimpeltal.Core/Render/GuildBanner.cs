using System;

namespace Wimpeltal.Render;

internal static class GuildBanner
{
    internal const uint Wheat = 5301, Crown = 5302;
    internal const int Width = 13, Height = 16;

    // The same embroidered device at native resolution and at web atlas density.
    internal static byte[] Pixels(bool wheat, int scale)
    {
        var pixels = new byte[Width * Height * scale * scale * 4];
        for (int y = 0; y < Height * scale; y++)
        for (int x = 0; x < Width * scale; x++)
        {
            float u = (x + .5f) / scale - Width * .5f;
            float v = (y + .5f) / scale;
            uint rgb = Stitch(MathF.Abs(u), v, wheat);
            if (rgb == 0) continue;
            float light = .83f + .1f * MathF.Cos(u * 1.6f + .6f) - .012f * u;
            int i = (y * Width * scale + x) * 4;
            pixels[i] = (byte)((rgb & 255) * light);
            pixels[i + 1] = (byte)(((rgb >> 8) & 255) * light);
            pixels[i + 2] = (byte)((rgb >> 16) * light);
            pixels[i + 3] = 255;
        }
        return pixels;
    }

    static uint Stitch(float x, float y, bool wheat)
    {
        const uint ink = 0x3d1c11, gold = 0xffad34, silk = 0xffefaa;
        float stud = (x - 5.25f) * (x - 5.25f) + (y - 1.4f) * (y - 1.4f);
        if (stud < 1.34f) return stud > .71f ? ink : y < 1.3f ? silk : gold;
        if (y < .6f) return 0;
        if (y < 2.3f) return y is < 1 or > 1.9f ? ink : y < 1.4f ? silk : gold;
        float hem = Math.Min(5.1f - x, 15.8f - y - .59f * x);
        if (hem < 0) return 0;
        if (hem < .46f) return ink;
        if (hem < 1.1f || y < 2.9f) return gold;
        if (hem < 1.32f) return silk;
        if (wheat)
        {
            if (x < .28f && y is > 5 and < 12.5f) return gold;
            if (x*x*4 + (y-5)*(y-5) < 1.18f) return silk;
            for (int row = 0; row < 3; ++row)
            {
                float dx = x - 1.13f, dy = y - 6.6f - 1.86f * row;
                if ((dx+dy)*(dx+dy)*1.8f + (dx-dy)*(dx-dy)*.305f < 1)
                    return dx + dy < .21f ? silk : gold;
            }
            return y > 12 ? 0x114439u : 0x167461u;
        }
        float jewel = (x - 2.92f) * (x - 2.92f) + (y - 6) * (y - 6);
        if (jewel < .27f || x*x + (y-5)*(y-5) < .32f) return silk;
        if (x < 2.35f && y is > 10.25f and < 11) return gold;
        if (y < 9.9f && x < 4 - .18f * y && y > Math.Min(5 + x*1.9f, 9.7f - x*1.3f))
            return y < 9 ? silk : gold;
        return y > 12 ? 0x611635u : 0xa32947u;
    }
}
