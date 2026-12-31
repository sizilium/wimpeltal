using Wimpeltal.Render;
using Cue = Wimpeltal.Audio.Audio.TypeSfx;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets : ICombatMotionSource
{
    public Dictionary<Serf, ArcherStrike> ArcherStrikes { get; } = new();
    public SiegeEscorts Escorts { get; } = new();
    public List<uint> Duels { get; } = new();
    const int Beats = Render.DuelPose.Frames, Pairs = Render.DuelPose.Techniques;
    readonly WorkMotion[,,] combatFrames = new WorkMotion[CharacterCount, 2 * Pairs, Beats];

    public WorkMotion GetCombatMotion(uint player, bool female, int variant, int phase) =>
        combatFrames[player * 2 + (female ? 1 : 0), variant, phase];

    // The tunic and the directional helmet move together. Legs and equipment
    // are shared between the sixteen team / character combinations.
    public async Task AddCombatArtwork(TextureAtlasManager atlas, Func<Task> pause)
    {
        const uint bodies = 50000, equipment = bodies + CharacterCount * 8;
        var tools = new Dictionary<(DuelFrame, int), uint>();
        var scratch = new Dictionary<int, byte[]>();
        for (int person = 0; person < CharacterCount; person++)
        for (int turn = 0; turn < 8; turn++)
        {
            int direction = DuelChoreography.Direction(turn);
            var figure = StandingFigure(2 + person % 2, direction, TeamColor(person / 2));
            var torso = Art.FightingTorso(figure, turn);
            torso.SealPose();
            atlas.AddSprite(Layer.Serfs, bodies + (uint)(person * 8 + turn), torso);
        }

        Cue[] sounds = [Cue.Fight01, Cue.Fight02, Cue.Fight03, Cue.Fight04, Cue.BackswordBlow, Cue.Fight02];
        for (int variant = 0; variant < 2 * Pairs; variant++)
        for (int phase = 0; phase < Beats; phase++)
        {
            if (phase == 0) await pause();
            DuelFrame f = DuelChoreography.At(variant, phase);
            int flash = variant < Pairs && phase is 10 or 11 ? phase - 9 : 0;
            if (!tools.TryGetValue((f, flash), out var tool))
            {
                var art = new Art(DuelChoreography.Width, DuelChoreography.Height);
                art.UsePoseScratch(scratch);
                if (variant < Pairs && phase is >= 6 and <= 10)
                    art.SwordArc(DuelChoreography.At(variant,phase-1), f);
                art.Equipment(f, flash);
                if (compactAtlas) art.CompactFrame(false);
                art.SealPose();
                tool = equipment + (uint)tools.Count;
                tools.Add((f, flash), tool);
                atlas.AddSprite(Layer.Serfs, tool, art);
            }
            for (int person = 0; person < CharacterCount; person++)
                combatFrames[person,variant,phase] = new WorkMotion(bodies + (uint)(person * 8 + f.View),
                    tool, WorkerWidth, WorkerHeight, -13, -19, Render.DuelPose.Contact, sounds[variant % Pairs]);
        }
    }

    internal sealed partial class Art
    {
        public static Art FightingTorso(Art figure, int view)
        {
            var torso = WorkerCanvas();
            // The profile already has the resting arm removed. The other
            // directions contribute the painted turns above the belt.
            var profile = DuelStance(figure);
            for (int y = 0; y < 29; y++)
            for (int x = 0; x < WorkerWidth * 2; x++)
            {
                var source = view == 0 || y >= 20 ? profile : figure;
                if (y >= 17 && (x < 17 || x > 32)) continue;
                torso.CopySample(source,x,y,x,y,true);
            }
            return torso;
        }

        // The glint sweeps only the outer edge, following the actual change
        // in blade angle. A level thrust never produces a circular trail.
        public void SwordArc(DuelFrame before, DuelFrame now)
        {
            double angle = Math.Atan2(now.TipY-now.HandY,now.TipX-now.HandX);
            double diff = Math.IEEERemainder(Math.Atan2(before.TipY-before.HandY,before.TipX-before.HandX)-angle, Math.Tau);
            if (Math.Abs(diff) < .54) return;
            for (int step=0; step<56; step++)
            {
                double t = step/56.0, a = angle + diff * t * .87;
                double x = DuelChoreography.Width/2 + now.HandX + (before.HandX-now.HandX)*t*.55;
                double y = DuelChoreography.Sole + now.HandY + (before.HandY-now.HandY)*t*.55;
                for (int i=0; i<10; i++)
                {
                    double radius = 8.6 - i*.24;
                    int px = (int)Math.Round((x + radius*Math.Cos(a))*4)+1;
                    int py = (int)Math.Round((y + radius*Math.Sin(a))*4)+1;
                    if ((uint)px >= Width*4 || (uint)py >= Height*4) continue;
                    byte alpha = (byte)((1-t)*(i < 2 ? 185 : 70-6*i));
                    Write(ZoomPixels,(int)Width*4,px,py,0xd7f3ff,alpha);
                }
            }
        }

        public void Equipment(DuelFrame f, int flash)
        {
            const int x = DuelChoreography.Width / 2, y = DuelChoreography.Sole;
            const uint edge = 0x321f1b;
            int side = f.View is 3 or 4 or 5 ? -1 : 1;
            int neck = x + f.Lean, shoulder = y - 9 + f.Crouch;
            int hip = x + f.Lean, belt = y - 6 + f.Crouch;
            for (int leg = -1; leg <= 1; leg += 2)
            {
                bool near = leg == -1;
                int foot = x + leg * (3 + f.Stride);
                int sole = y - 1 - (f.Lift > 0 && near ? Math.Min(f.Lift, 2) : 0);
                int knee = (hip + foot) / 2 + side * (f.Crouch / 2 + (f.Lift > 1 ? 2 : 0));
                int bend = Math.Min(sole-1, belt + 2 - f.Crouch / 2);
                // Fold the rear leg under the thigh on take-off. Keep the heel
                // grounded throughout the wide stance of a low block.
                Stroke(hip+leg, belt, knee, bend, edge,4);
                Stroke(knee,bend,foot,sole,edge,4);
                Stroke(hip+leg,belt,knee,bend,near ? 0x87523cu : 0x56372cu,3);
                Stroke(knee,bend,foot,sole,near ? 0x70412bu : 0x482b22u,3);
                Stroke(foot,sole,foot+side*2,sole,edge,3);
                Stroke(foot,sole,foot+side*2,sole,near ? 0x914f28u : 0x693a24u,2);
                Stroke(foot-1,sole-1,foot+1,sole-1,0xc17a40);
                Stroke(knee-1,bend,knee+1,bend,0x38211b,2);
                Stroke(knee-1,bend,knee,bend,0xb78a60);
            }
            int sx = x + f.ShieldX, sy = y + f.ShieldY;
            Stroke(neck+side,shoulder,sx,sy,edge,4);
            Stroke(neck+side,shoulder,sx,sy,0x865236,3);
            Buckler(sx,sy,side, f.View is 2 or 6);
            int ax = x + f.HandX, ay = y + f.HandY;
            Arm(neck-2*side,shoulder,ax,ay);
            Blade(ax, ay, x + f.TipX, y + f.TipY);
            if (flash == 0) return;
            int px = x + f.Distance;
            int py = ay + (int)Math.Round((px - ax) * (f.TipY - f.HandY) / (double)(f.TipX - f.HandX));
            int d = flash - 1;
            Stroke(px,py,px,py,0xfffdd8,flash == 1 ? 3 : 1);
            Stroke(px-1-d*2,py-2-d,px-2-d*3,py-4-d,0xffcb45);
            Stroke(px+1+d,py-1-d*2,px+3+2*d,py-2-2*d,0xffea81);
            Stroke(px-1-d*2,py+1+d,px-3-d*2,py+2+d,0xff9421);
        }

        // Turned oak shield, steel rim and boss. Render at the same density
        // as the blade, including the edge of the shield in a side-on guard.
        void Buckler(int x, int y, int side, bool full)
        {
            for (int v=-17; v<=17; v++)
            for (int u=-15; u<=15; u++)
            {
                double a = (u - side*v*.12)/(full ? 14 : 10), b = v/15.0;
                double r = Math.Sqrt(a*a + b*b);
                if (r > 1.06) continue;
                double light = -.57*a - b;
                uint steel = light > .4 ? 0xffebb2u : light > -.4 ? 0xb78853u : 0x704226u;
                uint oak = (u+15)%5 == 0 ? 0x542717u : light > .32 ? 0xba6231u : light > -.36 ? 0x893e22u : 0x622b19u;
                uint ink = r > .95 || r is > .73 and < .81 || r is > .25 and < .36 ? 0x361b16u :
                    r > .8 ? steel : r < .26 ? light > .04 ? 0xffedc3u : 0xa28466u : oak;
                int px=x*4+u+1, py=y*4+v+1;
                Write(ZoomPixels,(int)Width*4,px,py,ink,255);
                if ((px&1)==0 && (py&1)==0) HighDot(px/2,py/2,ink);
            }
        }

        public void Arm(int shoulderX, int shoulderY, int x, int y)
        {
            int dx = x - shoulderX, dy = y - shoulderY;
            double length = Math.Max(1,Math.Sqrt(dx*dx+dy*dy));
            double bend = Math.Clamp(4.5 - .45*length, .25, 3.3);
            int elbowX = (shoulderX + x) / 2 + (int)Math.Round(dy/length*bend);
            int elbowY = (shoulderY + y) / 2 + (int)Math.Round(Math.Abs(dx)/length*bend);
            Stroke(shoulderX, shoulderY, elbowX, elbowY, 0x382323, 4);
            Stroke(elbowX, elbowY, x, y, 0x382323, 4);
            Stroke(shoulderX, shoulderY, elbowX, elbowY, 0x877469, 3);
            Stroke(elbowX, elbowY, x, y, 0x877469, 3);
            Stroke(elbowX, elbowY - 1, x, y - 1, 0xe8d5b9);
            Stroke(shoulderX,shoulderY-1,shoulderX+1,shoulderY-1,0xcdb89e,2);
            Stroke(elbowX,elbowY,elbowX,elbowY,0x423330,2);
            Stroke(elbowX,elbowY-1,elbowX,elbowY-1,0xffdda1);
            Stroke(x, y, x, y, 0x573321, 3);
            Stroke(x, y, x, y, 0xf0a361, 2);
        }

        // Work at atlas density so the tip can taper to a point and the
        // guard stays perpendicular even on shallow diagonals.
        public void Blade(int x, int y, int tx, int ty, bool loose = false)
        {
            double dx = tx - x, dy = ty - y;
            double length = Math.Sqrt(dx * dx + dy * dy);
            for (int py = Math.Max(0, Math.Min(y, ty) - 3) * 4; py < Math.Min((int)Height, Math.Max(y, ty) + 3) * 4; py++)
            for (int px = Math.Max(0, Math.Min(x, tx) - 3) * 4; px < Math.Min((int)Width, Math.Max(x, tx) + 3) * 4; px++)
            {
                double u = (px - 1) * .25 - x, v = (py - 1) * .25 - y;
                double along = (u * dx + v * dy) / length;
                double across = (v * dx - u * dy) / length;
                double edge = Math.Abs(across);
                double radius = Math.Min(1.12, (length - along) * .46 + .24);
                uint ink;
                if (along is >= .5 and <= 1.65 && edge < 2.2)
                    ink = edge > 1.8 || along < .8 || along > 1.4 ? 0x603220u : 0xffce70u;
                else if (along > 1.65 && along <= length && edge <= radius)
                    ink = edge > radius - .33 ? 0x30222bu : across < 0 ? 0xfffbeau : 0x91a5b8u;
                else if (loose && along is >= -.8 and < .5 && edge < .6)
                    ink = edge > .35 ? 0x382323u : 0x9d5b36u;
                else if (along is >= -1.8 and < -.65 && edge < .64)
                    ink = edge > .41 ? 0x503127u : 0xd69a49u;
                else continue;
                Write(ZoomPixels, (int)Width * 4, px, py, ink, 255);
                if ((px & 1) == 0 && (py & 1) == 0) HighDot(px / 2, py / 2, ink);
                if ((px & 3) == 0 && (py & 3) == 0) Write(data, (int)Width, px / 4, py / 4, ink, 255);
            }
        }

        // The two directional sheets share the same ground line. Use the painted
        // face and braid under the helmet, preserving armour, heraldry and boots.
        // Compose once per view/team before generating walking and duel poses.
        public static Art ArmouredWoman(Art armour, Art woman, int view, bool mirror)
        {
            if (armour.ZoomPixels == null || woman.ZoomPixels == null) return armour;
            const int w = WorkerWidth * 4, h = WorkerHeight * 4;
            var pixels = (byte[])armour.ZoomPixels.Clone();
            int X(int x) => mirror ? w - 1 - x : x;
            for (int y = 10; y < 58; y++)
            for (int x = 20; x < 80; x++)
            {
                int offset = (y * w + X(x)) * 4;
                int brim = view == 0 ? 24 - (x - 28) * 11 / 43 : 22 - (x - 34) * 7 / 29;
                if (view != 2 && y >= brim && y < 31 && x >= 39 && (y < 29 || x >= 47))
                {
                    // Register the eye line under the brim. The profile
                    // helmet leans back further than the civilian head.
                    int faceX = view == 0 ? x + 5 : x + 2;
                    int source = ((y - 2) * w + X(faceX)) * 4;
                    if (woman.ZoomPixels[source + 3] != 0 && pixels[offset + 3] != 0)
                    {
                        int shade = Math.Min(255, 155 + (y - brim) * 32);
                        for (int c = 0; c < 3; ++c)
                            pixels[offset+c] = (byte)(woman.ZoomPixels[source+c] * shade / 255);
                    }
                    else if (view == 0 && x >= 60 && y > brim + 1)
                        pixels.AsSpan(offset, 4).Clear();
                }
                // Plait behind the shoulder in profile, in front on the other views.
                int shift = view == 0 ? 10 : view == 2 ? -3 : 0;
                int sx = x + shift;
                if (sx < 32 || sx > (view == 0 ? 46 : 51) || y < (view == 2 ? 25 : 22)) continue;
                if (view == 0 && pixels[offset + 3] != 0) continue;
                int hair = ((y - 1) * w + X(sx)) * 4;
                if (woman.ZoomPixels[hair + 3] >= 128 &&
                    woman.ZoomPixels[hair + 2] > woman.ZoomPixels[hair] + 12)
                    woman.ZoomPixels.AsSpan(hair, 4).CopyTo(pixels.AsSpan(offset, 4));
            }
            var result = WorkerCanvas();
            result.ApplyPainting(0, 0, w, h, pixels, null, false, false, 4);
            return result;
        }

        // Keep the painted helmet, shoulder, shield and boots. Reconstruct the
        // tabard behind the resting arm so the animated arm is the only one.
        public static Art DuelStance(Art source)
        {
            var target = WorkerCanvas();
            for (int y = 0; y < WorkerHeight * 2; y++)
            for (int x = 0; x < WorkerWidth * 2; x++)
            {
                int sx = x, sy = y;
                if (y is >= 19 and <= 33)
                {
                    if (x < 24 || (x > 31 && y >= 31) || y >= 27 && (y >= 29 || x <= 25)) continue;
                }
                if (y is 34 or 35 && x >= 33) continue;
                target.CopySample(source, sx, sy, x, y);
            }
            if (source.ZoomPixels == null) return target;
            // Shade a flared hem from the coloured fabric under the belt. Avoid
            // repeating the texture of one scan line over the entire uniform.
            const int stride = WorkerWidth * 4;
            int sample = (53 * stride + 54) * 4;
            for (int y = 38; y < 68; y++)
            {
                int left = 33 - Math.Max(0, y - 50) / 4, right = 60 + Math.Max(0, y - 50) / 5;
                for (int x = left; x <= right; x++)
                {
                    if (y < 54 && x >= 48 || y < 58 && x >= 54) continue;
                    float t = (float)(x - left) / (right - left);
                    float light = .49f + .61f * MathF.Sin(MathF.PI * t) + .09f * MathF.Cos(17 * t);
                    uint Tint(int channel) => (uint)Math.Min(255, source.ZoomPixels[sample + channel] * light);
                    uint ink = Tint(2) << 16 | Tint(1) << 8 | Tint(0);
                    if (x == left || x == right || y == 67 || y is 46 or 52) ink = 0x281918;
                    else if (y is > 46 and < 52) ink = y == 47 ? 0xb4764au : 0x65412au;
                    else if (y is 65 or 66) ink = 0xb5783e;
                    Write(target.ZoomPixels, stride, x, y, ink, 255);
                    if ((x & 1) == 0 && (y & 1) == 0) target.HighDot(x / 2, y / 2, ink);
                    if ((x & 3) == 0 && (y & 3) == 0) Write(target.data, WorkerWidth, x / 4, y / 4, ink, 255);
                }
            }
            return target;
        }
    }
}
