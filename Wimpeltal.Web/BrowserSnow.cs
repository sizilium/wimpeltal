using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("drawGroundTracks", Module)]
    internal static partial void DrawGroundTracks(int count, [JSMarshalAs<JSType.MemoryView>] Span<byte> instances);
}

internal sealed partial class BrowserView
{
    sealed class GroundTrails
    {
        const int Capacity = 1536;
        const uint Lifetime = 41 * GameState.DEFAULT_GAME_SPEED * Global.TICKS_PER_SEC;
        readonly record struct Print(uint Tile, Vector2 Offset, int Sprite, uint Born, float Strength);
        readonly Print[] prints = new Print[Capacity];
        readonly float[] batch = new float[Capacity * 16];
        int next, count;

        public void Stamp(uint tile, Vector2 feet, int direction, int step, uint now, int cover)
        {
            // Feet alternate across the centreline. Perspective shortens north/south offsets.
            ReadOnlySpan<float> dx = [1, .5f, -.5f, -1, -.5f, .5f];
            ReadOnlySpan<float> dy = [0, .866f, .866f, 0, -.866f, -.866f];
            var side = new Vector2(-dy[direction], dx[direction] * .68f);
            Add(new(tile, feet + side * ((step & 1) == 0 ? .88f : -.88f),
                direction + (cover < 0 ? 6 : 0), now, Math.Abs(cover) == 2 ? .94f : .62f));
        }

        // Match the axle track and ground projection in siege-machine.js.
        readonly Dictionary<uint, (uint Tile, int Step)> last = new();
        public void Wheels(Map map, Tribock cart, uint now)
        {
            if (cart.Phase != SiegePhase.Moving || cart.Progress <= 0)
            {
                last.Remove(cart.Index);
                return;
            }
            // Sample by distance. Steering in place leaves no trail.
            var step = (cart.Position, (int)(cart.Progress * 36));
            if (last.TryGetValue(cart.Index, out var prev) && prev == step) return;
            last[cart.Index] = step;
            var (center, angle, _, _) = cart.DrivePose();
            var flat = cart.DrivePose(flat: true).Offset;
            var (sin, cos) = MathF.SinCos(angle);
            var rear = new Vector2(cos, sin * .625f) * -9.45f;
            var side = new Vector2(-sin, cos * .625f) * 6.4f;
            int sprite = 12 + ((int)MathF.Round(angle * 24 / MathF.PI) + 48) % 24;
            for (int s = -1; s <= 1; s += 2)
            {
                var contact = rear + s * side;
                // Unproject the tyre's contact point to the terrain triangle.
                // At a dune edge one wheel can still be on grass.
                var p = flat + contact;
                float row = p.Y / 20, col = p.X / 32 + row / 2;
                int x = (int)MathF.Floor(col), y = (int)MathF.Floor(row);
                uint tile = map.PositionAdd(cart.Position, x, y);
                if (Map.IsSand(col - x > row - y ? map.TypeDown(tile) : map.TypeUp(tile)))
                    Add(new(cart.Position, center + contact, sprite, now, .87f));
            }
        }

        void Add(Print print)
        {
            prints[next] = print;
            next = (next + 1) % Capacity;
            count = Math.Min(count + 1, Capacity);
        }

        public void Draw(BrowserView view, float scale, uint now)
        {
            var space = view.RoadGame.Map.RenderMap.CoordinateSpace;
            var size = view.VirtualScreen.Size;
            float width = 4 * scale;
            int used = 0;
            for (int i = 1; i <= count; i++)
            {
                ref readonly var print = ref prints[(next + Capacity - i) % Capacity];
                uint age = unchecked(now - print.Born);
                if (age >= Lifetime) { count = i - 1; break; }
                var anchor = space.ViewCoordinates(print.Tile);
                float x = (anchor.X + print.Offset.X - 2) * scale + view.MapScreenX;
                float y = (anchor.Y + print.Offset.Y - 2) * scale + view.MapScreenY;
                if (x < -width || y < -width || x > size.Width || y > size.Height) continue;
                float t = age / (float)Lifetime;
                int n = used++ * 16;
                batch[n] = x;
                batch[n + 1] = y;
                batch[n + 2] = batch[n + 3] = width;
                batch[n + 4] = print.Sprite * 4;
                batch[n + 8] = batch[n + 9] = 4;
                batch[n + 10] = .035f;
                batch[n + 12] = batch[n + 13] = batch[n + 14] = 1;
                // Keep slow tracks readable until they have cleared the cart.
                if (print.Sprite >= 12) t *= t;
                batch[n + 15] = print.Strength * (1 - t * t * (3 - 2 * t));
            }
            if (used > 0)
                BrowserInterop.DrawGroundTracks(used, MemoryMarshal.AsBytes(batch.AsSpan(0, used * 16)));
        }
    }

    GroundTrails groundTrails;

    void DrawGroundTrails(BrowserLayer workers, float scale)
    {
        var map = RoadGame.Map;
        uint now = RoadGame.SimulationTicks;
        foreach (var node in workers.Nodes)
        {
            if (node.Travel is < 0 or >= 81 || !node.Visible || node.Opacity < .5f ||
                node.Walker is not { } walker || node.Feet is not { } feet ||
                walker.SerfState is not (Serf.State.Walking or Serf.State.Transporting or Serf.State.FreeWalking
                    or Serf.State.KnightFreeWalking or Serf.State.StoneCutterFreeWalking or Serf.State.Ashore) ||
                walker.SerfType == Serf.Type.Sailor && walker.SerfState == Serf.State.Transporting) continue;

            int direction = node.Travel / 9 % 6;
            int steps = 2 * WebAssets.WalkingStrides(node.Travel % 9);
            float phase = (1 - (walker.Counter + 1f) / walker.AnimationDuration) * steps;
            int step = (int)phase;
            // Ignore missed contacts rather than drawing a line across a camera jump.
            if (phase < 0 || step >= steps || phase - step > .55f) continue;
            uint tile = walker.Position;
            var key = (tile, 1 + direction * 10 + step);
            if (node.LastFootfall == key) continue;
            node.LastFootfall = key;
            int cover = map.TrackCover(tile, ((Direction)direction).Reverse());
            if (cover == 0) continue;
            var origin = map.RenderMap.CoordinateSpace.ViewCoordinates(tile);
            var offset = new Vector2(feet.X - origin.X, feet.Y - origin.Y) + node.Subpixel + Lanes.Offset(node.WorkerId);
            (groundTrails ??= new()).Stamp(tile, offset, direction, step, now, cover);
        }
        foreach (var cart in RoadGame.Tribocks)
            (groundTrails ??= new()).Wheels(map, cart, now);
        groundTrails?.Draw(this, scale, now);
    }
}
