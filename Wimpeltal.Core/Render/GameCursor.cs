using System;
using Wimpeltal.Data;

namespace Wimpeltal.Render;

public static class GameCursor
{
    internal const int Scale = 2;

    public static Sprite Create(DataSource dataSource)
    {
        var original = dataSource.GetSprite(Data.Data.Resource.Cursor, 0, Sprite.Color.Transparent);
        int sourceWidth = (int)original.Width;
        int width = sourceWidth * Scale;
        int height = (int)original.Height * Scale;
        var source = original.GetData().AsSpan();
        var scaled = new byte[width * height * 4];

        // Duplicate pixels so that the original shape and sharp edges stay intact.
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                int sourceOffset = (y / Scale * sourceWidth + x / Scale) * 4;
                source.Slice(sourceOffset, 4).CopyTo(scaled.AsSpan((y * width + x) * 4, 4));
            }
        }

        return Sprite.CreateFromData((uint)width, (uint)height, scaled);
    }
}
