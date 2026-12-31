using Wimpeltal.Data;

namespace Wimpeltal.Render;

internal interface ICarrierArtwork
{
    Sprite WithBoots();
}

internal static class AdvancedCarrierSprites
{
    internal const uint TorsoAtlasOffset = 7000;

    // Walking with and without a load, plus the ten native idle frames.
    internal static bool HasTorso(uint index) => index < 96 || index is >= 192 and <= 201;

    internal static Sprite CreateTorso(Sprite source)
    {
        if (source is ICarrierArtwork artwork)
            return artwork.WithBoots();

        var pixels = (byte[])source.GetData().Clone();
        for (int offset = 0; offset < pixels.Length; offset += 4)
        {
            byte shade = pixels[offset];
            if (pixels[offset + 3] == 0 || pixels[offset + 1] != shade || pixels[offset + 2] != shade)
                continue;

            // These three neutral shades are the foot pixels in the carrier's native poses.
            // Keep each footprint and its shading, including lifted and overlapping feet.
            switch (shade)
            {
                case 102: SetColor(pixels, offset, 0, 130, 130); break;
                case 153: SetColor(pixels, offset, 0, 201, 201); break;
                case 204: SetColor(pixels, offset, 0, 227, 227); break;
            }
        }

        return Sprite.CreateFromData(source.Width, source.Height, pixels);
    }

    static void SetColor(byte[] pixels, int offset, byte red, byte green, byte blue)
    {
        pixels[offset] = blue;
        pixels[offset + 1] = green;
        pixels[offset + 2] = red;
        pixels[offset + 3] = 255;
    }
}
