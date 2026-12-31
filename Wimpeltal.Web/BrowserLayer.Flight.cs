using System.Numerics;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class BrowserLayer
{
    // All pieces share the runner's ground position and original depth. Keep
    // the two joints continuous even on cropped, compact and mirrored frames.
    void DrawFlight(BrowserNode node, float x, float y, float scale, float z, Vector4 colour)
    {
        var feet = node.Feet.Value;
        int viewIndex = node.KnightPose & 15;
        float shock = Math.Clamp(node.Panic - 1, 0, 1);
        float stride = MathF.Sin(node.RunPhase * MathF.Tau);
        float lean = node.RunLean * (1 - shock);
        float nod = (.18f * shock + .045f * MathF.Cos(node.RunPhase * 2 * MathF.Tau)) * node.Tangent.X;
        const int collar = WebAssets.Collar - 19, hem = WebAssets.Hem - 19;

        void Piece(Position at, int left, int top, int width, int height, int start, int end,
            float depth, bool mirrored = false, float spread = 1, bool head = false)
        {
            var crop = texture.CropAt(at);
            int first = Math.Max(top + crop.Top, start), last = Math.Min(top + height - crop.Bottom, end);
            int rows = last - first;
            int cols = width - crop.Horizontal;
            if (rows <= 0 || cols <= 0) return;
            int density = texture.SourceScale(at);
            float slant = head ? lean - nod : lean;
            float dx = (left + (mirrored ? crop.Right : crop.Left)) * spread - first * lean;
            if (head) dx += (first - collar) * nod;
            var src = new Vector4(at.X + (mirrored ? cols * density : 0),
                at.Y + (first - top - crop.Top) * density, 1 + slant, -202);
            var rect = new ScreenRect(x + dx * scale, y + first * scale, cols * spread * scale, rows * scale);
            AddSprite(items, rect, in src, mirrored ? -cols : cols, rows, depth,
                density == 4 ? 16 : density == 2 ? 4 : 0, in colour);
        }

        int left = node.X - feet.X, top = node.Y - feet.Y;
        void Band(int start, int end, bool head = false, float spread = 1) =>
            Piece(node.TextureAtlasOffset, left, top, node.Width, node.Height, start, end, z, node.Mirrored, spread, head);
        if (node.Walker is not { } runner)
        {
            // Trade headgear follows the head, the apron stays on the chest.
            Band(top, collar, head: true);
            Band(collar, top + node.Height);
            return;
        }
        var atlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Serfs);
        int person = (int)runner.Player * 2 + (runner.IsFemale ? 1 : 0);
        int pose = shock > 0 ? 7 + (int)MathF.Ceiling(4 * shock * (2 - shock)) : (int)(node.RunPhase * 8) & 7;
        void Arm(bool far) => Piece(atlas.GetOffset(WebAssets.FlightArm(viewIndex, pose, far)),
            -12, -16, 24, 16, -16, 0, z + (far ? -.000001f : .000001f));
        Arm(true);
        Band(hem, top + node.Height, spread: 1 + .26f * stride * stride);
        Piece(atlas.GetOffset(WebAssets.FlightShirt(viewIndex, person)), -9, collar, 18, hem - collar, collar, hem, z);
        Band(top, collar, head: true);
        Arm(false);
    }
}
