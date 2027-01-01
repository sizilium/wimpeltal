using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Effect = Wimpeltal.Audio.Audio.TypeSfx;

namespace Wimpeltal.Web;

internal static partial class BrowserInterop
{
    [JSImport("registerFieldSound", Module)]
    internal static partial void RegisterFieldSound(int id, int rate,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> samples);

    [JSImport("landscapeSound", Module)]
    internal static partial void LandscapeSound(float wind, float leaves, float water, float pan, float sand, float rain,
        float sea, float surf, float side);
}

internal sealed class WebAmbience
{
    const int Variants = 6;
    const int Rate = WebSound.Rate;
    const double Tau = Math.PI * 2;
    readonly Dictionary<Effect, int> last = new();
    readonly HashSet<int> registered = [];
    long nextSample, nextBird, nextBoil, nextBowl, nextPig, nextFeed, nextLute, nextClink;
    bool active;
    float birdGain = .65f;
    readonly Audio.ShoreAmbience shoreline = new();

    // Sample the visible terrain, not the entire world. Edge tiles contribute
    // less than nearby ones, and water on one side gently shifts the stereo image.
    public void Update(Map map, float gain, float rain = 0)
    {
        if (map?.RenderMap == null || gain <= 0)
        {
            if (active) BrowserInterop.LandscapeSound(0, 0, 0, 0, 0, 0, 0, 0, 0);
            active = false;
            return;
        }
        long now = Environment.TickCount64;
        if (active && now < nextSample) return;
        active = true;
        nextSample = now + 200;
        var center = map.RenderMap.GetCenteredPosition();
        float zoom = map.RenderMap.ZoomFactor;
        float sum = 0, water = 0, pan = 0, sea = 0, surf = 0, side = 0, woods = 0, exposed = 0, desert = 0;
        for (int y = -6; y <= 6; y++)
            for (int x = -6; x <= 6; x++)
            {
                int row = (int)Math.Round(y * 2.5f / zoom);
                var pos = map.PositionAdd(center, (int)Math.Round(x * 2.5f / zoom + row * .5f), row);
                float weight = (49 - x*x) * (49 - y*y);
                sum += weight;
                var up = map.TypeUp(pos);
                if (up is >= Map.Terrain.Desert0 and <= Map.Terrain.Desert2) desert += weight * .5f;
                if (map.TypeDown(pos) is >= Map.Terrain.Desert0 and <= Map.Terrain.Desert2) desert += weight * .5f;
                if (up <= Map.Terrain.Water3)
                {
                    // The sea has a sound of its own, loudest where it meets the land.
                    if (Sea(map, pos))
                    {
                        sea += weight;
                        if (!NearLand(map, pos)) continue;
                        surf += weight;
                        side += weight * x / 6f;
                        continue;
                    }
                    if (!shoreline.Audible(map, pos)) continue;
                    water += weight;
                    pan += weight * x / 6f;
                }
                else if (map.GetObject(pos) is >= Map.Object.Tree0 and <= Map.Object.Palm3)
                    woods += weight;
                else if (up >= Map.Terrain.Tundra0)
                    exposed += weight;
            }
        float trees = MathF.Min(1, 3 * woods / sum);
        float shore = MathF.Min(1, 3.5f * water / sum);
        birdGain = (.5f + .5f * trees) * (1 - (water + sea) / sum);
        BrowserInterop.LandscapeSound(gain * (.48f + .52f * exposed / sum), gain * trees,
            gain * shore, water > 0 ? pan / water : 0, gain * MathF.Min(1, 2 * desert / sum), gain * rain,
            gain * MathF.Min(1, 1.6f * sea / sum), gain * MathF.Min(1, 6 * surf / sum), surf > 0 ? side / surf : 0);
    }

    // Along the waterline only some corners of a water triangle lie in the sea.
    static bool Sea(Map map, uint pos) => map.Island &&
        (map.IsSalt(pos) || map.IsSalt(map.MoveDown(pos)) || map.IsSalt(map.MoveDownRight(pos)));

    static bool NearLand(Map map, uint pos)
    {
        for (int d = 0; d < 6; d++)
        {
            uint p = pos;
            for (int step = 0; step < 3; step++)
                if (map.TypeUp(p = map.Move(p, (Direction)d)) > Map.Terrain.Water3) return true;
        }
        return false;
    }

    public bool Play(Effect effect, float gain)
    {
        if (effect is Effect.SwordSwing or Effect.SwordSweep or Effect.ShieldBrace or Effect.BowShave or Effect.BowTap)
        {
            var (slot, amplitude, pitch) = effect switch
            {
                Effect.SwordSwing => (0,.54f,1.1f),
                Effect.SwordSweep => (0,.65f,.73f),
                Effect.ShieldBrace => (3,.75f,.89f),
                Effect.BowShave => (4,.78f,.94f),
                _ => (5,.62f,1.03f)
            };
            BrowserInterop.PlayFoley(slot, gain * amplitude, pitch);
            return true;
        }
        if (effect == Effect.CrossedBlades)
        {
            // The clash of the attack order, with the blades sliding along each other.
            BrowserInterop.PlayFoley(1, gain * .7f, 1);
            BrowserInterop.PlayFoley(2, gain * .55f, .9f);
            return true;
        }
        bool bird = effect is Effect.BirdChirp0 or Effect.BirdChirp1 or Effect.BirdChirp2 or Effect.BirdChirp3;
        bool tool = WebToolSounds.Supports(effect);
        bool steel = effect is Effect.Fight01 or Effect.Fight02 or Effect.Fight03 or Effect.Fight04 or Effect.BackswordBlow;
        if (steel)
        {
            bool bind = effect is Effect.Fight02 or Effect.Fight04;
            BrowserInterop.PlayFoley(bind ? 2 : 1, gain * .65f, effect switch
            {
                Effect.Fight01 => .94f, Effect.Fight02 => 1.16f, Effect.Fight03 => 1.18f,
                Effect.Fight04 => .78f, _ => .81f
            });
            gain *= .38f; // retain the original low, resonant layer
        }
        if (effect is Effect.KnightVictory or Effect.KnightVictoryHighVoice)
        {
            BrowserInterop.PlayFoley(effect == Effect.KnightVictory ? 6 : 7, gain * .74f, 1);
            return true;
        }
        if (!bird && !tool && !steel && effect is not (Effect.Rowing or Effect.FishingRodReel or Effect.FishingRodLower or
            Effect.FishSplash or Effect.Waves or Effect.WindBlowing or Effect.GoldBoils or Effect.Watering))
            return false;
        bool lute = effect is >= Effect.LuteD and <= Effect.LuteHighD;
        if (lute || effect == Effect.TavernClink)
        {
            ref long next = ref (lute ? ref nextLute : ref nextClink);
            long now = Environment.TickCount64;
            if (now < next || gain < .025f) return true;
            next = now + (lute ? 145 : 600);
            gain *= lute ? .48f : .65f;
        }
        if (effect is Effect.PigOink or Effect.FeedTrough)
        {
            ref long next = ref (effect == Effect.PigOink ? ref nextPig : ref nextFeed);
            long now = Environment.TickCount64;
            if (gain < .012f || now < next) return true;
            next = now + (effect == Effect.PigOink ? 1650 : 430);
        }
        if (effect == Effect.EmptyBowl)
        {
            long now = Environment.TickCount64;
            if (now < nextBowl || gain < .04f) return true;
            nextBowl = now + 14000;
        }
        if (effect == Effect.GoldBoils)
        {
            long now = Environment.TickCount64;
            if (now < nextBoil || gain < .01f) return true;
            nextBoil = now + 480;
        }
        if (effect is Effect.Waves or Effect.WindBlowing) return true; // Continuous Web Audio layers.
        if (bird)
        {
            long now = Environment.TickCount64;
            if (now < nextBird || birdGain < .05f) return true;
            nextBird = now + System.Random.Shared.Next(1300, 2600);
            gain *= birdGain;
        }

        // Lazy, bounded sample cache. The cosmetic RNG never advances the simulation.
        int variant = lute ? 0 : last.TryGetValue(effect, out int previous)
            ? (previous + System.Random.Shared.Next(1, Variants)) % Variants
            : System.Random.Shared.Next(Variants);
        last[effect] = variant;
        int id = 2048 + (int)effect * Variants + variant;
        if (registered.Add(id))
        {
            var rng = new System.Random(id * 293);
            float[] samples = tool ? WebToolSounds.Create(effect, rng)
                : steel ? WebSound.Combat(effect, rng)
                : bird ? Song(((int)effect - (int)Effect.BirdChirp0) / 4, rng)
                : effect == Effect.GoldBoils ? MoltenMetal(rng)
                : effect == Effect.Watering ? Watering(rng)
                : effect == Effect.Rowing ? Rowing(rng)
                : Fishing(effect, rng);
            BrowserInterop.RegisterFieldSound(id, Rate, MemoryMarshal.AsBytes(samples.AsSpan()));
        }
        BrowserInterop.Sound(id, gain);
        return true;
    }

    // A low furnace hiss under irregular clusters of rising bubbles. Smaller
    // pockets ring higher and die away faster when the surface breaks.
    static float[] MoltenMetal(System.Random rng)
    {
        var pcm = new float[Rate * 11 / 10];
        double slow = 0, fast = 0;
        for (int i = 0; i < pcm.Length; i++)
        {
            double white = rng.NextDouble() * 2 - 1;
            slow += .032 * (white - slow);
            fast += .32 * (white - fast);
            pcm[i] = (float)(.23 * slow + .034 * fast);
        }
        for (int start = Rate / 32; start < pcm.Length - Rate / 10; start += rng.Next(Rate / 52, Rate / 7))
        {
            double radius = rng.NextDouble(), phase = 0;
            double pitch = 155 + 425 * (1 - radius);
            double decay = Math.Exp(-1 / (Rate * (.012 + .03 * radius)));
            double level = .12 + .21 * radius;
            int end = Math.Min(pcm.Length, start + Rate / 5);
            for (int i = start; i < end; i++)
            {
                double t = (i - start) / (double)Rate;
                phase += Tau * pitch * (1 + Math.Min(.85, t * 16)) / Rate;
                pcm[i] += (float)(Math.Min(1, t * 300) * level *
                    (Math.Sin(phase) + .25 * Math.Sin(phase * 2.07) + .11 * (rng.NextDouble() * 2 - 1)));
                level *= decay;
            }
        }
        for (int i = 0; i < pcm.Length; i++)
            pcm[i] = Math.Clamp(pcm[i], -.88f, .88f) * Math.Min(1f, Math.Min(i, pcm.Length - 1 - i) / (Rate * .045f));
        return pcm;
    }

    // Separate phrase structures, not just a transposed oscillator. Each note
    // has a continuous pitch sweep, a curved trill, breath and a fading tail.
    static float[] Song(int voice, System.Random rng)
    {
        var pcm = new float[Rate * 2];
        double pitch = .89 + .22 * rng.NextDouble();
        int cursor = 0;
        void Note(double start, double end, double arch, double milliseconds, double gap, double level)
        {
            int count = (int)(milliseconds * (.91 + rng.NextDouble() * .18) * Rate / 1000);
            double phase = 0, flutter = 17 + rng.NextDouble() * 18;
            double scale = pitch * (.98 + rng.NextDouble() * .04);
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / count, seconds = (double)i / Rate;
                double vibrato = Math.Sin(Tau * seconds * flutter + t * t * 4);
                double frequency = start + (end - start) * t + arch * 4 * t * (1 - t);
                phase += Tau * scale * frequency * (1 + .012 * vibrato) / Rate;
                double envelope = Math.Min(1, seconds * 130) * Math.Min(1, (1 - t) * 4) * (1 - .27 * t);
                double tone = Math.Sin(phase) + .105 * Math.Sin(phase * 2.003) + (rng.NextDouble() - .5) * .033;
                pcm[cursor + i] = (float)(.18 * envelope * level * tone * (.92 + .08 * vibrato));
            }
            cursor += count + (int)(gap * (.72 + rng.NextDouble() * .56) * Rate / 1000);
        }
        switch (voice)
        {
            case 0: // Low, rounded flute call and short answer.
                Note(1650, 2050, 390, 175, 35, 1);
                Note(2070, 1560, 140, 124, 160, .85);
                if (rng.Next(2) == 1) Note(1850, 2610, -250, 103, 0, .6);
                break;
            case 1: // Repeated two-note call.
                int repeats = rng.Next(2, 4);
                for (int i = 0; i < repeats; i++)
                {
                    Note(3410, 3980, 290, 68, 31, .67);
                    Note(3020, 2450, -160, 110, 102, .8);
                }
                break;
            case 2: // Accelerating warble.
                Note(2380, 3470, 550, 119, 65, .87);
                int notes = rng.Next(5, 10);
                for (int i = 0; i < notes; i++)
                    Note(3470 - 65*i, 2400 + 50*i, 460, 58 - 2*i, 23 - i, .78 - .034*i);
                break;
            default: // Upward glissando with a broken descending tail.
                Note(2250, 3900, -480, 142, 68, .75);
                Note(3860, 2650, 180, 85, 42, .7);
                Note(2800, 2170, -130, 74, 130, .62);
                if (rng.Next(2) == 1) Note(3120, 2480, 430, 112, 0, .47);
                break;
        }
        // Two quiet, differently timed reflections suggest open woodland.
        int delay = Rate * rng.Next(42, 71) / 1000;
        for (int i = cursor - 1; i >= 0; --i)
        {
            pcm[i + delay] += pcm[i] * .115f;
            pcm[i + 2 * delay] += pcm[i] * .045f;
        }
        Array.Resize(ref pcm, cursor + 2 * delay);
        return pcm;
    }

    static float[] Fishing(Effect effect, System.Random rng)
    {
        bool impact = effect == Effect.FishSplash;
        bool lift = effect == Effect.FishingRodReel;
        var pcm = new float[(int)((impact ? .38 : lift ? .29 : .21) * Rate)];
        double low = 0, mid = 0, phase = 0;
        double pitch = .9 + .2 * rng.NextDouble();
        for (int i = 0; i < pcm.Length; i++)
        {
            double t = (double)i / Rate;
            double white = rng.NextDouble() * 2 - 1;
            low += .055 * (white - low);
            mid += .34 * (white - mid);
            double attack = Math.Min(1, t * 300);
            if (impact)
            {
                phase += Tau * pitch * (212 - 105 * Math.Exp(-t * 29)) / Rate;
                pcm[i] = (float)(1.26 * attack * (.47 * low * Math.Exp(-t * 17)
                    + .30 * (mid - low) * Math.Exp(-t * 24) + .22 * Math.Sin(phase) * Math.Exp(-t * 32)));
            }
            else if (lift)
            {
                // Light clicks and a rising line whisper as the tip comes up.
                phase += Tau * pitch * (430 + 3100 * t) / Rate;
                double clicks = .45 + .55 * Math.Pow(Math.Max(0, Math.Cos(Tau * 28 * t)), 8);
                pcm[i] = (float)(attack * clicks * Math.Exp(-t * 15)
                    * (.10 * (mid - low) + .061 * Math.Sin(phase)));
            }
            else
            {
                // Slack line slips out, then the float makes a tiny water contact.
                phase += Tau * pitch * (490 - 1000 * t) / Rate;
                double touch = Math.Max(0, t - .046);
                double plip = touch * 35 * Math.Exp(-touch * 37) * Math.Sin(Tau * 325 * pitch * touch);
                pcm[i] = (float)(attack * (.105 * (mid - low) * Math.Exp(-t * 23) + .154 * plip));
            }
            pcm[i] *= Math.Min(1, (pcm.Length - i) / (Rate * .04f));
        }
        return pcm;
    }

    // Fine spray on earth, with the last isolated drops after the can rises.
    static float[] Watering(System.Random rng)
    {
        var pcm = new float[Rate * 53 / 100];
        double low = 0, high = 0;
        for (int i = 0; i < pcm.Length; i++)
        {
            double pressure = rng.NextDouble() * 2 - 1;
            low += .08 * (pressure - low);
            high += .51 * (pressure - high);
            double swell = Math.Min(1, i * 25.0 / Rate) * Math.Clamp((.44 - i / (double)Rate) * 8, 0, 1);
            pcm[i] = (float)(swell * (.09 * (high - low) + .11 * low));
        }
        for (int n = 0; n < 70; n++)
        {
            int from = rng.Next(Rate * 46 / 100);
            double hz = rng.Next(580,2550), volume = .022 + rng.NextDouble() * .048;
            for (int i = 0; i < Rate / 15; i++)
            {
                double t = i / (double)Rate;
                pcm[from+i] += (float)(volume * Math.Sin(Tau * hz * t * (1 + 4*t)) * Math.Exp(-96*t));
            }
        }
        return pcm;
    }

    static float[] Rowing(System.Random rng)
    {
        var pcm = new float[(int)(.58 * Rate)];
        double low = 0, mid = 0, phase = 0;
        for (int i = 0; i < pcm.Length; i++)
        {
            double t = (double)i / pcm.Length;
            double white = rng.NextDouble() * 2 - 1;
            low += .056 * (white - low);
            mid += .41 * (white - mid);
            double attack = Math.Min(1, t * 22) * (1 - t) * (1 - t);
            phase += Tau * (145 - 70 * t) / Rate;
            double stroke = .65 * low + .21 * mid + .046 * Math.Sin(phase);
            pcm[i] = (float)(attack * stroke);
        }
        for (int n = 0; n < 28; n++)
        {
            int from = rng.Next(pcm.Length * 3 / 4);
            double hz = 490 + 2300 * rng.NextDouble();
            for (int i = 0; i < Rate / 15; i++)
            {
                double t = (double)i / Rate;
                pcm[from+i] += (float)(.049 * Math.Sin(Tau * hz * t * (1 + 3*t)) * Math.Exp(-89*t));
            }
        }
        return pcm;
    }
}
