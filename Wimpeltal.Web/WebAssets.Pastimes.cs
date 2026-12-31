using System.Numerics;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    const uint PastimeArms = 43400;
    const uint PastimeProps = PastimeArms + ((uint)Pastime.Mug + 1) * CarrierPastime.Frames;
    const int PropFrames = 8;

    public WorkMotion GetPastime(Serf worker, Pastime kind, int frame)
    {
        int person = (int)worker.Player * 2 + (worker.IsFemale ? 1 : 0);
        int lean = CarrierPastime.Pose(kind, frame).Lean;
        return new(RestFrame(0, worker.IsAdvancedCarrier, person, lean),
            PastimeArms + (uint)((int)kind * CarrierPastime.Frames + frame),
            WorkerWidth, WorkerHeight, -13, -19, 0, default);
    }

    void AddPastimes(TextureAtlasManager atlas)
    {
        foreach (var kind in Enum.GetValues<Pastime>())
        {
            for (int frame = 0; frame < CarrierPastime.Frames; ++frame)
            {
                var arm = Art.RestLayer();
                arm.PastimeArm(kind, frame);
                arm.SealPose();
                atlas.AddSprite(Layer.Serfs, PastimeArms + (uint)((int)kind * CarrierPastime.Frames + frame), arm);
            }
            for (int frame = 0; frame < PropFrames; frame++)
                atlas.AddSprite(Layer.Serfs, PastimeProps + (uint)((int)kind * PropFrames + frame),
                    Art.VergeDetail(kind, frame));
        }
    }

    public (uint Sprite, Vector2 Centre, float Alpha) GetPastimeProp(CarrierPastime visit)
    {
        const int flight = 21;
        int phase = visit.PropPhase;
        if (phase < 0 || phase >= CarrierPastime.Frames) return default;
        var kind = visit.Kind;
        int side = visit.Left ? -1 : 1;
        bool flower = kind is Pastime.Daisy or Pastime.Dandelion;
        int elapsed = visit.Active ? 0 : visit.ReleaseAge;
        int age = visit.Age;
        bool grounded = phase < 7 && kind != Pastime.Butterfly;
        int frame = 0;
        var centre = CarrierPastime.Pose(kind, grounded ? 6 : Math.Min(phase, flight)).Hand;
        float opacity = Math.Clamp(age / 32f, 0, 1);
        if (visit.PocketProp)
        {
            // Resolve the prop against the same hand as the arm layer.
            centre = CarrierPastime.Pose(kind, phase).Hand;
            opacity = Math.Clamp(Math.Min(phase, 31 - phase) / 3f, 0, 1);
            if (kind == Pastime.Apple)
            {
                float time = (age - CarrierPastime.Walk) / (float)visit.FrameTicks;
                float height = CarrierPastime.TossHeight(time);
                // Follow a shallow outward arc clear of the cap. The palm
                // relaxes below the flight path and rises to catch each throw.
                if (height > 0) centre = new Vector2(4.85f + .23f * height, -8.6f - height);
                centre.Y -= 1.55f;
                frame = (int)(height * .66f);
            }
            else
            {
                frame = Math.Clamp(Math.Min(phase - 8, 24 - phase), 0, 7);
                centre += new Vector2(1.35f, -.7f);
            }
        }
        else if (kind == Pastime.Butterfly && age < CarrierPastime.Walk + 6 * visit.FrameTicks)
        {
            float t = Math.Max(0, 1 - age / (float)(CarrierPastime.Walk + 6 * visit.FrameTicks));
            centre = CarrierPastime.Pose(kind, 6).Hand + new Vector2(6 * t, -5 * t + MathF.Sin(t * 9) * 1.5f);
        }
        if (!flower && !visit.PocketProp)
        {
            bool wings = kind == Pastime.Butterfly || phase >= flight || !visit.Active;
            frame = wings ? 1 + (age / 4) % 7 : 0;
            if (!grounded) centre.Y -= 1.25f;
        }
        if (!visit.PocketProp && grounded) opacity *= Math.Clamp(1 - elapsed / 60f, 0, 1);
        else if (!visit.PocketProp && (phase >= flight || !visit.Active))
        {
            int since = Math.Max(elapsed, age - CarrierPastime.Walk - flight * visit.FrameTicks);
            float t = Math.Clamp(since / 52f, 0, 1);
            if (flower)
            {
                frame = (int)(7 * t);
                centre.X += 1.7f * t;
                centre.Y += (1 - centre.Y) * t * t;
            }
            else centre += new Vector2(6 * t, -7 * t + MathF.Sin(t * 7));
            opacity *= Math.Clamp((76 - since) / 24f, 0, 1);
        }
        centre.X *= side;
        var offset = new Vector2(side * 4, 3.5f) + centre * BrowserNode.WorkerScale;
        return (PastimeProps + (uint)((int)kind * PropFrames + frame), offset, opacity);
    }

    internal sealed partial class Art
    {
        public void PastimeArm(Pastime kind, int frame)
        {
            var (lean, grip) = CarrierPastime.Pose(kind, frame);
            var cuff = new Vector2(11.35f + lean * .5f, 11.25f + lean * .25f);
            var hand = new Vector2(13, 19) + grip;
            var d = hand - cuff;
            float radius = MathF.Sqrt(Math.Max(0, 3.55f * 3.55f - d.LengthSquared() * .25f));
            var elbow = cuff + d * .5f + Vector2.Normalize(new Vector2(-d.Y, d.X)) * radius;
            PaintArm(cuff, elbow, hand, hand + new Vector2(-.5f, -.4f), false);
        }

        public static Art VergeDetail(Pastime kind, int frame)
        {
            var sprite = new Art(16, 16) { ZoomPixels = new byte[16 * 16 * 64] };
            var centre = new Vector2(8);
            void Dot(Vector2 p, float r, uint colour) => sprite.PaintLimb(p, p, r, r, colour);
            void Stem(Vector2 a, Vector2 b, float r, uint colour) => sprite.PaintLimb(a, b, r, r, colour);
            if (kind == Pastime.Apple)
            {
                var stem = new Vector2(MathF.Sin(frame * .37f), -MathF.Cos(frame * .37f));
                Stem(centre, centre + stem * 2.5f, .28f, 0x4b2816);
                Stem(centre + stem * 2, centre + stem * 2.4f + new Vector2(-stem.Y, stem.X), .44f, 0x9dc946);
                Dot(centre, 1.96f, 0x542318);
                Dot(centre, 1.64f, 0xc82e1c);
                Dot(centre - new Vector2(.45f), 1, 0xfe5932);
                Dot(centre - new Vector2(.72f), .38f, 0xffed97);
            }
            else if (kind == Pastime.Mug)
            {
                float a = frame * .125f;
                var across = new Vector2(MathF.Cos(a), -MathF.Sin(a));
                var up = new Vector2(across.Y, -across.X);
                var top = centre + up * 1.8f;
                var bottom = centre - up * 1.6f;
                Dot(centre + across * 1.7f, 1.14f, 0x5f341c);
                Dot(centre + across * 1.7f, .65f, 0xe7ae54);
                Stem(bottom, top, 1.88f, 0x442213);
                Stem(bottom, top, 1.59f, 0xb46023);
                Stem(bottom - across * .5f, top - across * .5f, .49f, 0xf6b351);
                foreach (float band in new[] { -1.45f, 1.5f })
                {
                    var pos = centre + up * band;
                    Stem(pos - across * 1.52f, pos + across * 1.52f, .48f, 0x563622);
                    Stem(pos - across * 1.32f, pos + across * 1.32f, .23f, 0xffe397);
                }
                Stem(top - across * 1.35f, top + across * 1.35f, .37f, 0xffedba);
            }
            else if (kind is Pastime.Daisy or Pastime.Dandelion)
            {
                float angle = .32f + frame * .18f;
                var direction = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
                var end = centre + direction * 2.75f;
                Stem(centre - direction * 1.85f, end, .4f, 0x264826);
                Stem(centre - direction * 1.85f, end, .19f, 0x94cf43);
                sprite.PaintLimb(centre + direction, centre + new Vector2(-1.1f, -1.55f), .51f, .09f, 0x75a534);
                for (int i = 0; i < 7; i++)
                {
                    float a = i * MathF.Tau / 7;
                    var petal = new Vector2(MathF.Cos(a), MathF.Sin(a));
                    if (kind == Pastime.Daisy)
                    {
                        Stem(end, end + petal * 1.42f, .61f, 0xb76b42);
                        Stem(end, end + petal * 1.38f, .45f, 0xfff6de);
                    }
                    else
                    {
                        var seed = end + petal * 1.42f + new Vector2(.42f + .08f * i, -.37f) * frame;
                        if (frame == 0) Stem(end, seed, .15f, 0xe9dbaf);
                        if (frame < 6) Dot(seed, .45f - .05f * frame, 0xfffce6);
                    }
                }
                Dot(end, .84f, 0x7d3b17);
                Dot(end - new Vector2(.1f), .58f, 0xffc535);
            }
            else
            {
                bool butterfly = kind == Pastime.Butterfly;
                float spread = .62f + .38f * MathF.Cos(frame * MathF.Tau / 7);
                for (int side = -1; side <= 1; side += 2)
                {
                    if (frame > 0)
                    {
                        var wing = centre + new Vector2(side * spread * (butterfly ? 2.2f : 1.3f), -1.35f);
                        sprite.PaintLimb(centre, wing, .42f, 1.06f, 0x412819);
                        sprite.PaintLimb(centre, wing, .21f, .75f, butterfly ? 0xff892du : 0xffe6abu);
                        Dot(wing - new Vector2(.1f, .24f), .27f, 0xfff6dd);
                    }
                    if (butterfly)
                    {
                        var lower = centre + new Vector2(side * spread * 1.25f, .32f);
                        Dot(lower, .92f, 0x412819);
                        Dot(lower, .62f, 0xffb32c);
                    }
                }
                if (!butterfly)
                {
                    Dot(centre, 1.32f, 0x321c22);
                    Dot(centre, 1.04f, 0xfa3824);
                    Dot(centre + new Vector2(.56f, -.25f), .27f, 0x261d22);
                    Dot(centre + new Vector2(-.56f, .25f), .27f, 0x261d22);
                }
                Stem(centre + new Vector2(0, -.94f), centre + new Vector2(0, .85f),
                    butterfly ? .4f : .15f, 0x281d2a);
                Dot(centre + new Vector2(0, -1.08f), .48f, 0x281d2a);
            }
            return sprite;
        }
    }
}
