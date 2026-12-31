namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    internal sealed partial class Art
    {
        // Coordinates on the three right-facing 104 × 92 paintings. A single
        // mask runs from the lower edge of the pauldron to the blade point.
        static bool IsSwordPixel(int px, int y, int facing, int depth)
        {
            int x = facing > 0 ? px : 103 - px;
            return depth switch
            {
                0 => y is >= 39 and <= 71 && (y < 54 ? x <= 48 - (y - 39) / 4 :
                    x <= 51 && y <= 65 || x >= 42 && y >= 54 + (x - 50) * .38f && y <= 65 + (x - 50) * .38f),
                1 => y is >= 39 and <= 75 && (y < 53 ? x <= 39 - (y - 39) / 3 :
                    x <= 37 && y <= 62 || x >= 31 && x <= 57 && y >= 55 + (x - 35) * .63f && y <= 64 + (x - 35) * .63f),
                _ => y is >= 40 and <= 71 && (y < 53 ? x >= 54 + (y - 40) / 4 :
                    x >= 59 && y <= 64 || x >= 67 && y >= 57 + (x - 70) * .6f)
            };
        }

        void March(Art source, int facing, int depth, float swing)
        {
            if (source.ZoomPixels == null) { Blit(source, 0, 0); return; }
            const int width = WorkerWidth * 4;
            ZoomPixels ??= new byte[width * WorkerHeight * 16];
            int Index(int x, int y) => (y * width + (facing > 0 ? x : width - 1 - x)) * 4;
            void Copy(int x, int y, int sx, int sy)
            {
                int read = Index(sx, sy);
                if (source.ZoomPixels[read + 3] == 0) return;
                int write = Index(x, y);
                var pixel = source.ZoomPixels.AsSpan(read, 4);
                pixel.CopyTo(ZoomPixels.AsSpan(write, 4));
                int u = facing > 0 ? x : width - 1 - x;
                if ((u & 1) == 0 && (y & 1) == 0)
                    pixel.CopyTo(DetailedPixels.AsSpan((y * (width / 2) + u) * 2, 4));
                if ((u & 3) == 0 && (y & 3) == 0)
                    pixel.CopyTo(data.AsSpan((y / 4 * WorkerWidth + u / 4) * 4, 4));
            }

            // Fill only the exposed part of the tabard from the neighbouring
            // fold at the same height. Keep the belt and hem level.
            int pivot = depth switch { 0 => 39, 1 => 33, _ => 60 };
            int shieldShift = (int)MathF.Round(-swing * 2);
            int rim = depth switch { 0 => 63, 1 => 67, _ => 31 };
            for (int y = 0; y < 70; y++)
            for (int x = 18; x < 86; x++)
            {
                bool shield = y is >= 36 and < 65 && (depth < 0 ? x <= rim : x >= rim);
                if (shield)
                {
                    // Keep the inner rim attached, including at maximum swing.
                    if (x == rim && (depth < 0 ? shieldShift < 0 : shieldShift > 0))
                        for (int k = 0; k < Math.Abs(shieldShift); k++)
                            Copy(x + Math.Sign(shieldShift) * k, y, x, y);
                    Copy(x + shieldShift, y, x, y);
                }
                else if (!IsSwordPixel(x, y, 1, depth)) Copy(x, y, x, y);
                else if (y < 68 && x >= (depth == 0 ? 36 : 35) - Math.Max(0, y - 52) / 3
                    && x <= (depth < 0 ? 61 : 62))
                {
                    int fold = (int)(3 * MathF.Sin((x - 31) * .34f + y * .08f));
                    int donor = depth switch { 0 => 55, 1 => 47, _ => 51 };
                    int row = y switch { >= 65 => 52, > 55 => 43 + (y - 56) / 2, _ => y };
                    Copy(x, y, donor + fold, row);
                }
            }

            // Rotate the mail sleeve, fist, grip and blade as one rigid part.
            // Travel into the image shortens the projected swing.
            float angle = swing * (depth == 0 ? .30f : .19f);
            float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
            for (int y = 39; y < 90; y++)
            for (int x = 6; x < width - 6; x++)
            {
                int sx = pivot + (int)MathF.Round((x - pivot) * cos - (y - 39) * sin);
                int sy = 39 + (int)MathF.Round((y - 39) * cos + (x - pivot) * sin);
                if ((uint)sx >= width || !IsSwordPixel(sx, sy, 1, depth)) continue;
                Copy(x, y, sx, sy);
            }
        }
    }
}
