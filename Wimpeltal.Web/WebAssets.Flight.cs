using System.Numerics;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    // Keep the existing face, hat, boots and gait. Only the strip from
    // shoulder to hem needs a clean painting without the walking arms.
    internal const int Collar = 9, Hem = 16;
    const uint FlightShirts = 45000, FlightArms = FlightShirts + 12 * CharacterCount;
    const int ArmPoses = 12;
    internal static uint FlightShirt(int view, int person) => FlightShirts + (uint)(view * CharacterCount + person);
    internal static uint FlightArm(int view, int pose, bool far) =>
        FlightArms + (uint)((view * ArmPoses + pose) * 2 + (far ? 0 : 1));

    async Task AddFlightFrames(TextureAtlasManager atlas, Func<Task> pause)
    {
        void Store(uint key, Art art)
        {
            if (compactAtlas) art.CompactFrame(doubleSlot: atlasLimit > 1024);
            art.SealPose();
            atlas.AddSprite(Layer.Serfs, key, art);
        }
        for (int view = 0; view < (HasTurnArt ? 12 : 6); view++)
        {
            await pause();
            for (int person = 0; person < CharacterCount; person++)
            {
                var source = StandingFigure(person & 1, view, TeamColor(person / 2));
                var body = WorkerCanvas();
                if (view < 6) body.Walk(source, view, 0, false, true, (person & 1) != 0, bothHandsBusy: true);
                else body.WalkBetween(source, view, 0, false, true, bothHandsBusy: true);
                var shirt = new Art(18, Hem - Collar);
                shirt.Blit(body, 18 - WorkerWidth, -2 * Collar, copyZoom: true);
                Store(FlightShirt(view, person), shirt);
            }
            for (int pose = 0; pose < ArmPoses; pose++)
            for (int side = 0; side < 2; side++)
            {
                var arm = new Art(24, 16);
                arm.RunArm(view, pose, side == 0);
                Store(FlightArm(view, pose, side == 0), arm);
            }
        }
    }

    internal sealed partial class Art
    {
        internal void RunArm(int view, int pose, bool far)
        {
            int facing = view is 2 or 3 or 4 or 8 or 9 ? -1 : 1;
            int depth = view is 0 or 3 ? 0 : view is 4 or 5 or >= 9 ? -1 : 1;
            bool axial = view is 7 or 10;
            float along = axial ? 0 : view >= 6 ? .84f : depth == 0 ? 1 : .54f;
            float side = (far ? 1 : -1) * facing * (depth == 0 ? 1 : depth);
            float width = depth == 0 ? (far ? 1.65f : 1.25f) :
                axial ? 4.45f : view >= 6 ? (depth > 0 ? 3.85f : 3.5f) : far ? 4.15f : 4.5f;
            var cuff = new Vector2(12 + side * width, (view >= 6 ? 10.65f : far ? 10.25f : 11.35f) - 3);
            // At the first fright both arms fly out and up. The elbows then
            // drive back in opposition to each advancing knee. The wrists lag.
            float shock = Math.Max(0, pose - 7) / 4f;
            float cycle = (pose < 8 ? pose : 0) * MathF.PI / 4;
            float swing = side * MathF.Sin(cycle);
            float follow = side * MathF.Sin(cycle - .32f);
            Vector2 Segment(float angle, float length, float spread)
            {
                float reach = length * MathF.Sin(angle);
                return new Vector2(facing * along * reach + side * spread,
                    length * MathF.Cos(angle) + depth * reach * (axial ? .55f : .32f));
            }
            float upper = -.42f + 1.36f * swing;
            float lower = 1.45f + 1.27f * follow;
            var elbow = cuff + Vector2.Lerp(Segment(upper, 2.25f, .62f), new Vector2(side * 2.35f, -1.35f), shock);
            var hand = elbow + Vector2.Lerp(Segment(lower, 2.4f, .35f), new Vector2(side * 1.15f, -2.65f), shock);
            var palm = Vector2.Normalize(hand - elbow);
            var across = new Vector2(-palm.Y, palm.X);
            PaintArm(cuff, elbow, hand, hand + across * .93f * -side + palm * .2f, far);
            if (pose < 8 && follow < .2f) return;
            for (int finger = -1; finger <= 1; finger++)
            {
                var root = hand + across * (.61f * finger) + palm * .55f;
                var tip = root + palm * (finger == 0 ? 1.66f : 1.29f) + across * (.51f * finger);
                PaintLimb(root, tip, .49f, .39f, 0x583323);
                PaintLimb(root, tip, .32f, .21f, far ? 0xd0834eu : 0xffbc7du);
            }
        }
    }
}
