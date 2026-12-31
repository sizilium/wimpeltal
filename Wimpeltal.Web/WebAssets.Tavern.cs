using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    // The seating layer is small and independent of the hand gestures. Reuse
    // the actual figures while their source paintings are still in memory.
    const uint GuestStart = 55000;
    const int GuestWidth = 12, GuestHeight = 13;
    static readonly Serf.Type[] visitors = [Serf.Type.Lumberjack, Serf.Type.Forester,
        Serf.Type.Farmer, Serf.Type.Baker, Serf.Type.Miner];
    readonly Detail[,,] gestures = new Detail[2, 4, TavernScene.Steps];

    void AddTavernGuests(TextureAtlasManager atlas)
    {
        for (int person = 0; person < CharacterCount; person++)
        for (int side = 0; side < 2; side++)
        {
            int direction = side * 3;
            var figure = StandingFigure(person % 2, direction, TeamColor(person / 2));
            var seated = WorkerCanvas();
            seated.Blit(figure, 0, 0, copyZoom: true);
            seated.CoverRestingArm(direction, 0, person % 2 != 0);
            for (int job = 0; job < visitors.Length; job++)
            {
                var occupation = visitors[job];
                bool forester = occupation == Serf.Type.Forester;
                var clothes = forester ? PaintedHead(48 + direction, woman: person % 2 != 0)
                    : TradeGear(ferryOutfits[occupation], direction);
                var dressed = new Art(16, 18);
                dressed.Blit(seated, -10, 4, copyZoom: true);
                dressed.Blit(clothes, 0, forester ? 2 : 0, copyZoom: true);
                var guest = new Art(GuestWidth, GuestHeight);
                // Slightly larger foreground figures leave faces clear above the mugs.
                // The gesture layer supplies the bent legs below the belt.
                const int stride = GuestWidth * 4;
                var pixels = new byte[stride * GuestHeight * 16];
                for (int y = 0; y < GuestHeight * 4; y++)
                for (int x = 0; x < stride; x++)
                {
                    int src = (((y * 4 + 2) / 3) * 64 + (x * 4 + 2) / 3) * 4;
                    dressed.ZoomPixels.AsSpan(src, 4).CopyTo(pixels.AsSpan((y * stride + x) * 4));
                }
                guest.ApplyPainting(0, 0, stride, GuestHeight * 4, pixels, null, false, false, 4);
                if (compactAtlas) guest.CompactFrame(doubleSlot: false);
                atlas.AddSprite(Layer.Objects, GuestStart + (uint)((person * 2 + side) * visitors.Length + job), guest);
            }
        }
    }

    (uint Frame, int X, int Y, int Width, int Height) IBuildingMotion.Guest(Serf guest, bool left, bool hands,
        TavernScene.Action gesture, int frame)
    {
        int side = left ? 1 : 0;
        if (hands)
        {
            var detail = gestures[side, (int)gesture, frame];
            return (detail.Frame, detail.X - 10, detail.Y - 12, detail.Width, detail.Height);
        }
        int job = Math.Max(0, Array.IndexOf(visitors, guest.SerfType));
        int person = (int)guest.Player * 2 + (guest.IsFemale ? 1 : 0);
        bool lean = gesture == TavernScene.Action.Toast && frame is >= 4 and <= 12;
        bool sip = gesture == TavernScene.Action.Drink && frame is >= 4 and <= 12;
        int sway = lean ? 1 : sip ? -1 : 0;
        int rise = sip || gesture == TavernScene.Action.Play && frame is 2 or 3 or 10 or 11 ? 1 : 0;
        return (GuestStart + (uint)((person * 2 + side) * visitors.Length + job),
            -GuestWidth / 2 + (left ? -sway : sway), -GuestHeight - rise, GuestWidth, GuestHeight);
    }
}
