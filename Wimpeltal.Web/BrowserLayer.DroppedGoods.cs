using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class BrowserLayer
{
    internal void DrawDroppedGood(Resource.Type good, float x, float y, float scale, float z, uint age, int side)
    {
        var tex = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects).GetOffset(2000u + (uint)good);
        var size = RenderFlag.ResourceSize(good);
        float t = Math.Min(1, age / 24f);
        float rebound = Math.Clamp((age - 24f) / 12f, 0, 1);
        float lift = 10 * (1 - t * t) + 1.8f * (4 * rebound * (1 - rebound));
        float w = size.Width * scale * BrowserNode.WorkerScale, h = size.Height * scale * BrowserNode.WorkerScale;
        float cx = x + side * scale * (3 + 5 * t + 1.5f * rebound);
        float floor = y + scale * (2 - lift);
        int density = texture.SourceScale(tex);
        translucentItems.Add(new(new ScreenRect(cx - w / 2, floor - h, w, h),
            new(tex.X, tex.Y, 0, 0), new(size.Width, size.Height, z, density == 4 ? 16 : density == 2 ? 4 : 0),
            new(1, 1, 1, Math.Clamp((Game.DropDuration - age) / 24f, 0, 1))));
    }
}
