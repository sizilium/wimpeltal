using System.Numerics;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets
{
    // Only the face and tunic depend on the individual. The hand movements
    // share one layer across all teams, both sexes and both carrier grades.
    const int RestPoseCount = 5; // lean -1 through 3, including bending to pick a flower
    const int RestGradeStride = CharacterCount * RestPoseCount;
    const int RestViewStride = RestGradeStride * 2;
    const uint RestBody = 43000, RestArm = RestBody + 2 * RestViewStride;
    static uint RestFrame(int view, bool advanced, int person, int lean) =>
        RestBody + (uint)(view * RestViewStride + (advanced ? RestGradeStride : 0) + person * RestPoseCount + lean + 1);
    readonly int[] restLean = new int[80];

    public WorkMotion GetCarrierRest(Serf worker, int gesture, int phase)
    {
        int frame = gesture * 8 + phase;
        int person = (int)worker.Player * 2 + (worker.IsFemale ? 1 : 0);
        uint body = RestFrame(CarrierRest.FacesFront(gesture) ? 1 : 0, worker.IsAdvancedCarrier, person, restLean[frame]);
        return new WorkMotion(body, RestArm + (uint)frame,
            WorkerWidth, WorkerHeight, -13, -19, 0, default);
    }

    async Task AddCarrierGestures(TextureAtlasManager atlas, Func<Task> pause)
    {
        for (int view = 0; view < 2; view++)
        for (int person = 0; person < CharacterCount; person++)
        {
            await pause();
            uint team = TeamColor(person / 2);
            var source = StandingFigure(person & 1, view, team);
            if (view == 0) source = source.RestingTunic((person & 1) != 0);
            for (int lean = -1; lean < (view == 0 ? RestPoseCount : 3) - 1; lean++)
            {
                var stance = WorkerCanvas();
                stance.Lean(source, lean);
                var advanced = stance.PaintBoots();
                stance.SealPose();
                atlas.AddSprite(Layer.Serfs, RestFrame(view, false, person, lean), stance);
                advanced.SealPose();
                atlas.AddSprite(Layer.Serfs, RestFrame(view, true, person, lean), advanced);
            }
        }
        for (int frame = 0; frame < restLean.Length; frame++)
        {
            var arm = Art.RestLayer();
            restLean[frame] = arm.RestGesture(frame / 8, frame % 8);
            arm.SealPose();
            atlas.AddSprite(Layer.Serfs, RestArm + (uint)frame, arm);
        }
        AddPastimes(atlas);
    }

    internal sealed partial class Art
    {
        // Remove the original painted hand before leaning. Keep the belt
        // slightly curved and shade the tunic using the same cloth as the walk.
        public Art RestingTunic(bool woman)
        {
            var result = WorkerCanvas();
            for (int y = 0; y < WorkerHeight * 2; ++y)
            for (int x = 0; x < WorkerWidth * 2; ++x)
            {
                int side = x - WorkerWidth;
                int sample = y is >= 21 and <= 30 ? TunicSample(side, y, 0, woman) ?? side : side;
                if (sample != side && DetailedPixels[(y * WorkerWidth * 2 + x) * 4 + 3] < 128) continue;
                int row = sample != side && side < -3 && y is >= 23 and <= 27 ? y + 1 : y;
                result.CopySample(this, WorkerWidth + sample, row, x, y);
                if (sample == side || result.ZoomPixels == null) continue;
                // Blend the two samples from the cloth before repeating them,
                // otherwise a single bright thread becomes a striped shirt.
                for (int dy = 0; dy < 2; dy++)
                {
                    int p = ((2 * y + dy) * WorkerWidth * 4 + 2 * x) * 4;
                    for (int c = 0; c < 3; c++)
                    {
                        var pixels = result.ZoomPixels;
                        byte value = (byte)((pixels[p + c] + pixels[p + 4 + c]) * (.45f + side * .008f));
                        pixels[p + c] = pixels[p + 4 + c] = value;
                    }
                }
            }
            return result;
        }

        public static Art RestLayer() => new(WorkerWidth, WorkerHeight)
        {
            ZoomPixels = new byte[WorkerWidth * WorkerHeight * 64]
        };

        public int RestGesture(int gesture, int phase)
        {
            // A resting carrier spends more time watching the road than
            // gesturing. Front-facing poses retain the painted hands.
            if (CarrierRest.FacesFront(gesture))
            {
                return gesture switch
                {
                    2 when phase is 2 or 3 => -1,
                    3 when phase is >= 3 and <= 6 => 1,
                    6 when phase == 2 || phase == 5 => 1,
                    7 when phase is >= 1 and <= 4 => -1,
                    8 when phase is 2 or 3 => 1,
                    8 when phase is 5 or 6 => -1,
                    _ => 0
                };
            }
            // Rotate two bones from the sleeve. Interpolating a wrist target
            // through the shoulder let the elbow flip sides at the cap.
            var (upper, lower, tilt) = gesture switch
            {
                0 => (105, 169, 1),  // shade the eyes
                1 => (55, 166, 0),   // short greeting
                4 => (132, 177, -1), // brush the forehead
                5 => (-52, 83, 0),   // rest on hip
                _ => (53, 189, 1)    // cover a yawn
            };
            float t = phase switch { 1 or 6 => .22f, 2 or 5 => .67f, 3 or 4 => 1f, _ => 0f };
            int lean = t == 1 ? tilt : 0;
            static Vector2 Bone(float degrees)
            {
                float a = degrees * (MathF.PI / 180);
                return new Vector2(MathF.Sin(a), MathF.Cos(a)) * 2.9f;
            }
            var cuff = new Vector2(11.35f + lean * .5f, 11.25f + Math.Abs(lean) * .25f);
            var elbow = cuff + Bone(-12 + t * (upper + 12));
            var forearm = Bone(46 + t * (lower - 46));
            var fist = elbow + forearm;
            PaintArm(cuff, elbow, fist, fist + new Vector2(forearm.Y, -forearm.X) * .22f, false);
            return lean;
        }
    }
}
