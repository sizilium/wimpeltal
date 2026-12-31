using System.Numerics;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    internal sealed partial class Art
    {
        // The forester braces four map pixels left of the planting spot.
        // Blade, hole, root ball and the real sapling share that axis.
        public int Planting(int frame)
        {
            const float stem = 13 - PlantingPose.StanceX / IWorkerPart.Scale;
            const float soil = 20.25f;
            ReadOnlySpan<int> bends = [0,0,1,1,1,2,3,3,3,2,2,2,2,3,3,2,1,2,2,3,3,3,2,0];
            int lean = bends[frame];
            void Clod(float x, float y, float r)
            {
                var middle = new Vector2(x, y);
                PaintLimb(middle, middle, r, r, 0x60351e);
                PaintLimb(middle - new Vector2(.12f,.18f), middle, r*.64f, r*.6f, 0xb77b40);
            }

            if (frame is >= PlantingPose.Strike and < 23)
            {
                float depth = frame < 8 ? .63f : frame < 18 ? 1 : (23 - frame) / 5f;
                var ground = new Vector2(stem, soil);
                PaintLimb(ground - new Vector2(1.7f,0), ground + new Vector2(1.8f,0), 1.15f, 1, 0x895536);
                if (depth > 0)
                    PaintLimb(ground - new Vector2(1.25f,0), ground + new Vector2(1.25f,0),
                        depth*.9f, depth*.8f, 0x3c291b);
                Clod(stem - 2, soil + .3f, .62f);
                Clod(stem + 2.25f, soil - .25f, .73f);
            }

            if (frame <= 13)
            {
                // Lift vertically, put weight on the blade, then prise a
                // little soil free. The lower hand follows the shaft.
                ReadOnlySpan<float> y = [12,11,10,9,10,13.25f,14.1f,14.1f,14,13.25f,12.1f,12.2f,13.5f,15.2f];
                ReadOnlySpan<float> angle = [50,70,83,90,90,90,90,90,81,69,55,43,33,23];
                ReadOnlySpan<float> x = [16.4f,17.4f,18.75f,stem,stem,stem,stem,stem,18.7f,17.5f,16.9f,17.3f,17.6f,17.8f];
                var grip = new Vector2(x[frame],y[frame]);
                float radians = angle[frame] * MathF.PI / 180;
                var shaft = new Vector2(MathF.Cos(radians),MathF.Sin(radians));
                var lower = grip + shaft * 2.3f;
                var shoulder = new Vector2(15.6f + .5f * lean,11.4f);
                var elbow = Vector2.Lerp(shoulder,lower,.45f) + new Vector2(.4f,1.3f);
                PaintArm(shoulder,elbow,lower,lower + new Vector2(.4f,-.2f),true);
                PlantingSpade(grip, radians);
                WorkArm(lean,1,grip.X,grip.Y);
                if (frame is >= 6 and <= 8)
                    Clod(stem, soil + .75f, .99f);
                if (frame is >= 9 and <= 13)
                {
                    float t = (frame - 9) / 4f;
                    Clod(stem + 1 + 3*t, soil - .3f - 10*t*(1-t), .82f);
                    Clod(stem + 2 + 3*t, soil + .2f - 7*t*(1-t), .49f);
                }
            }
            else
            {
                // Rest the spade beyond the pit. Steady the stem with one
                // hand and support the earth around its roots with the other.
                PlantingSpade(new(17.7f,frame == 23 ? 13 : 16.3f),
                    (frame == 23 ? 43 : 17) * MathF.PI / 180);
                float lift = PlantingPose.Lift(127 - (frame - 16)*16 - 8) / IWorkerPart.Scale;
                if (frame is >= 16 and <= 20)
                {
                    var roots = new Vector2(stem, soil - lift);
                    PaintLimb(roots - new Vector2(.55f,0), roots + new Vector2(.55f,0), 1.35f, 1.27f, 0x533321);
                    Clod(stem + .45f, roots.Y - .3f, .94f);
                    Clod(stem - .75f, roots.Y, .72f);
                }
                ReadOnlySpan<float> palms = [17.6f,17.9f,18.2f,18.35f,18.35f,18.2f,17.6f,18.15f,17.4f,17.7f];
                ReadOnlySpan<float> levels = [16.3f,14,12.6f,14.1f,16.4f,17.6f,18.1f,17.6f,16.4f,13];
                float hand = palms[frame-14], height = levels[frame-14];
                if (frame is >= 15 and <= 21)
                {
                    var far = new Vector2(stem + .5f, height - 2.3f);
                    PaintArm(new(16.2f,11.9f),new(17.1f,height-.8f),far,far + new Vector2(.45f,-.3f),true);
                }
                WorkArm(lean,1,hand,height);
            }
            return lean;
        }
    }
}
