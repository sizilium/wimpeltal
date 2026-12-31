using System;
using Effect = Wimpeltal.Audio.Audio.TypeSfx;

namespace Wimpeltal.Web;

// Modal resonances of the struck material, excited by a short contact transient.
// Generated once per variation in WebAmbience's float sample cache.
internal static class WebToolSounds
{
    const int Rate = WebSound.Rate;

    public static bool Supports(Effect effect) => effect is
        Effect.BonusDelivery or Effect.HammerBlow or Effect.MetalHammering or Effect.WoodHammering or Effect.AxeBlow or
        Effect.GeologistSampling or Effect.PickBlow or Effect.Digging or Effect.Planting or Effect.EmptyBowl or
        >= Effect.TavernClink and <= Effect.LuteHighD or
        Effect.FeedTrough or Effect.PigOink or Effect.TreeSplit or Effect.TreeFall or
        Effect.Sawing or Effect.Mowing or Effect.BoatWork or Effect.ChoppingBlock;

    public static float[] Create(Effect effect, System.Random rng)
    {
        int duration = effect switch
        {
            Effect.MetalHammering => 950,
            Effect.BoatWork => 1060,
            Effect.TreeSplit => 420,
            Effect.TreeFall => 1250,
            Effect.Sawing => 1220,
            Effect.Mowing => 630,
            _ => 490
        };
        var pcm = new float[Rate * duration / 1000];
        double pitch = .965 + .07 * rng.NextDouble();

        // Each mode decays independently. Use a damped recurrence to keep
        // first playback inexpensive in WASM, even for a long anvil tail.
        void Mode(double hz, double ms, double level, double delay = 0)
        {
            double angle = Math.Tau * hz * pitch / Rate;
            double decay = Math.Exp(-1000 / (Rate * ms));
            double a = 2 * decay * Math.Cos(angle), b = decay * decay;
            double last = 0, current = Math.Sin(angle) * level * (.82 + .36 * rng.NextDouble());
            int start = (int)(delay * Rate / 1000);
            int end = Math.Min(pcm.Length, start + (int)(ms * Rate * .007));
            for (int i = start; i < end; i++)
            {
                pcm[i] += (float)current;
                (last, current) = (current, a * current - b * last);
            }
        }

        // Band-limited friction. Separate attack and decay for the edge,
        // splinters, grains of soil and the air passing a moving blade.
        void Noise(double delay, double attack, double ms, double level, double filter)
        {
            double smooth = 0, bass = 0, gain = level;
            double decay = Math.Exp(-1000 / (Rate * ms));
            int start = (int)(delay * Rate / 1000);
            int end = Math.Min(pcm.Length, start + (int)((attack + ms * 6) * Rate / 1000));
            double rise = Math.Max(1, Rate * attack / 1000);
            for (int i = start; i < end; i++)
            {
                smooth += filter * (rng.NextDouble() * 2 - 1 - smooth);
                bass += filter * .19 * (smooth - bass);
                double ramp = (i - start) / rise;
                if (ramp >= 1) gain *= decay;
                pcm[i] += (float)((smooth - bass) * gain * Math.Min(1, ramp));
            }
        }

        switch (effect)
        {
            case Effect.TreeSplit:
                // Fibres yield in accelerating clusters as the hinge tears.
                Mode(128, 48, .13);
                Noise(0, 35, 80, .48, .085);
                for (double t = 0; t < 245; t += rng.Next(9, 39) * (1 - t / 330))
                {
                    double force = .35 + .65 * rng.NextDouble();
                    Noise(t, .4, 7, .55 * force, .65);
                    Mode(rng.Next(240, 490), 14, .19 * force, t);
                    Mode(rng.Next(730, 1710), 6, .105 * force, t + 1);
                }
                Noise(60, 196, 65, .38, .22);
                break;
            case Effect.TreeFall:
                // Crown first, then the weight of the trunk on soft ground.
                Noise(0, 13, 102, .63, .32);
                Noise(7, 14, 131, 1.28, .042);
                int hit = rng.Next(21, 42);
                Mode(69, 62, .34, hit);
                Mode(117, 39, .22, hit + 3);
                Mode(210, 24, .14, hit + 1);
                Noise(hit, 3, 54, .82, .135);
                Mode(93, 40, .12, hit + rng.Next(96, 145));
                // Branches buckle and the remaining leaves settle unevenly.
                Noise(43, 85, 240, .26, .41);
                for (double t = 0; t < 790; t += rng.Next(4, 18) + t * rng.NextDouble() * .32)
                {
                    double force = (.38 + .62 * rng.NextDouble()) / (1 + t / 105);
                    Noise(t, .6, 13, .64 * force, .75);
                    Mode(rng.Next(350, 1220), 10, .17 * force, t);
                }
                break;
            case Effect.BonusDelivery:
                // Double contact on the flag board, with a bright brass overtone.
                Noise(0, .6, 8, .14, .75);
                Mode(356, 24, .26);
                Mode(836, 43, .22);
                Noise(83, .4, 6, .11, .71);
                Mode(530, 22, .21, 83);
                Mode(1256, 83, .24, 83);
                Mode(2515, 47, .07, 83);
                break;
            case Effect.TavernClink:
                Noise(0, .5, 9, .22, .85);
                Mode(472, 26, .29);
                Mode(1042, 65, .19);
                Mode(1840, 82, .12);
                Mode(1210, 53, .22, 12);
                Mode(2300, 44, .09, 13);
                break;
            case >= Effect.LuteD and <= Effect.LuteHighD:
                ReadOnlySpan<double> tuning = [293.665, 349.228, 391.995, 440, 523.251, 587.33];
                double note = tuning[effect - Effect.LuteD];
                pitch = 1;
                Noise(0, .4, 8, .056, .67);
                Mode(note, 130, .29);
                Mode(note * 1.003, 116, .16, 4);
                Mode(note * 2, 84, .13);
                Mode(note * 3.001, 55, .075);
                Mode(note * 4.006, 31, .05);
                Mode(146.832, 121, .085, 7);
                break;
            case Effect.FeedTrough:
                // Short wooden knock followed by a widening shower of grain.
                Mode(228, 26, .11, 18);
                Mode(495, 14, .06, 21);
                Noise(0, 55, 100, .19, .51);
                Noise(80, 50, 80, .19, .66);
                for (int i = 0; i < 75; i++)
                {
                    double at = 8 + 170 * (rng.NextDouble() + rng.NextDouble());
                    Noise(at, .14, 1 + rng.NextDouble() * 3, .08 + .17 * rng.NextDouble(), .78);
                    Mode(800 + rng.Next(2600), 2, .025, at);
                }
                break;
            case Effect.PigOink:
                // Uneven throat pulses excite the nasal resonances of a snout.
                void Grunt(double start, double length, double hz, double volume)
                {
                    Noise(start, 24, 66, .34 * volume, .13);
                    Noise(start + length * .52, 40, 35, .29 * volume, .21);
                    for (double t = 4; t < length;)
                    {
                        double u = t / length;
                        double bend = Math.Sin(Math.PI * Math.Pow(u, .73));
                        double gain = volume * Math.Min(1, t / 20) * Math.Min(1, (length - t) / 45);
                        Mode(210 + 48 * bend, 6, .19 * gain, start + t);
                        Mode(480 + 95 * bend, 4, .36 * gain, start + t);
                        Mode(930 + 130 * bend, 2.5, .17 * gain, start + t);
                        t += (850 + rng.Next(300)) / (hz * (.83 + .44 * bend - .14 * u));
                    }
                }
                Grunt(0, 167 + rng.Next(72), 77 + rng.Next(42), 1);
                if (pitch < 1) Grunt(280 + rng.Next(35), 136, 116 + rng.Next(30), .74);
                break;
            case Effect.EmptyBowl:
                // Two hollow taps against the rim, then a low stomach rumble.
                foreach (double at in new[] { 0d, 124d })
                {
                    Mode(394, 38, .28, at);
                    Mode(705, 24, .18, at);
                    Noise(at, 1, 12, .28, .56);
                }
                for (int k = 0; k < 11; k++)
                    Mode(92 + rng.Next(65), 40, .085, 175 + 19*k);
                break;
            case Effect.MetalHammering:
                Noise(0,.12,5,.67,.92);
                Mode(192,23,.24); Mode(682,56,.13); Mode(1284,126,.14);
                Mode(1300,108,.065); Mode(2538,82,.11); Mode(4021,37,.09);
                Mode(6134,14,.06);
                break;
            case Effect.PickBlow:
            case Effect.GeologistSampling:
                pitch *= effect == Effect.PickBlow ? 1 : 1.34;
                Noise(0,.14,8,.68,.96);
                Mode(285,14,.22); Mode(974,28,.18); Mode(2321,62,.13); Mode(3497,32,.09);
                for (int i = 0; i < 12; i++)
                    Noise(rng.Next(7,155),.2,rng.Next(1,6),.13,.8);
                break;
            case Effect.ChoppingBlock:
                // Soft contact first, then the weight reaches the worktop.
                // The cut damps the ringing overtones of a bare wooden block.
                Noise(0,.35,7,.47,.59);
                Noise(1,1.8,17,.76,.32);
                Noise(8,.7,12,.42,.49);
                Mode(162,12,.24,1);
                Mode(91,31,.31,5);
                Mode(213,18,.14,6);
                Noise(7,3,28,.33,.13);
                break;
            case Effect.AxeBlow:
            case Effect.WoodHammering:
            case Effect.HammerBlow:
                pitch *= effect switch
                {
                    Effect.AxeBlow => .73, Effect.WoodHammering => 1.33,
                    _ => 1
                };
                Noise(0,.18,4,.7,.97);
                Noise(1,.6,22,.52,.37);
                Mode(146,31,.26); Mode(351,23,.22); Mode(760,19,.16); Mode(1697,9,.12);
                if (effect == Effect.HammerBlow) Mode(3280,26,.075); // Nail
                if (effect == Effect.AxeBlow)
                    for (int i = 0; i < 9; i++) Noise(rng.Next(5,90),.3,5,.24,.72);
                break;
            case Effect.Digging:
            case Effect.Planting:
                Noise(0,.5,44,.73,.24);
                Mode(103,28,.23);
                if (effect == Effect.Digging) Mode(932,32,.09);
                for (int i = 0; i < 30; i++) Noise(rng.Next(3,230),.35,7,.17,rng.NextDouble()*.6+.16);
                break;
            case Effect.Sawing:
                // A single pass through the log. The audible grains tear in
                // clusters as the feed bears down and eases off. Triggering
                // an identical ringing tooth every 5 ms produced a drone.
                double knot = rng.Next(370, 720);
                double stroke = rng.Next(310, 390);
                Mode(168, 24, .088, 18);
                Mode(423, 13, .065, 18);
                Noise(18, 2, 22, .13, .25);
                for (double time = 35; time < 1100; time += rng.Next(5, 16))
                {
                    double feed = Math.Min(1, (time - 35) / 120) * Math.Min(1, (1100 - time) / 140);
                    double grain = Math.Max(0, 1 - Math.Abs(time - knot) / 115);
                    double push = .68 + .32 * Math.Sin(Math.Tau * (time - 88) / stroke);
                    double bite = feed * (push + .36 * grain) * (.58 + .68 * rng.NextDouble());
                    Noise(time, 3, 17, .10 * bite, .16);
                    Noise(time, .5, 7, .074 * bite, .41 + .25 * grain);
                    Mode(rng.Next(190, 345), 5, .025 * bite, time);
                    Mode(rng.Next(570, 870) + 285 * push, 5, .046 * bite, time);
                    Mode(rng.Next(1520, 2130) + 325 * push, 3, .034 * bite, time);
                    if (rng.Next(5) == 0)
                    {
                        Noise(time, .2, 2, .15 * bite, .72);
                        Mode(rng.Next(480, 800), 3, .036 * bite, time);
                    }
                }
                // The board settles on the wooden outfeed table.
                Mode(152, 19, .10, 1095);
                Mode(466, 10, .078, 1096);
                Noise(1095, .7, 8, .16, .37);
                Mode(282, 13, .040, 1141);
                Noise(1141, 1, 9, .08, .35);
                float offset = 0;
                for (int i = 0; i < pcm.Length; i++)
                {
                    offset += .012f * (pcm[i] - offset);
                    pcm[i] -= offset;
                }
                break;
            case Effect.Mowing:
                Noise(0,95,64,.72,.4);
                for (int i = 0; i < 22; i++) Noise(rng.Next(55,225),1,10,.16,.85);
                break;
            // Buildings only supply a quiet background. All impacts come
            // from the worker's contact frame, never a second building clock.
            case Effect.BoatWork:
                Noise(0,120,195,.21,.24);
                for (int i = 0; i < 23; i++) Mode(207 + i*3,19,.035,60+i*i);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(effect));
        }

        float peak = .91f;
        foreach (float sample in pcm) peak = Math.Max(peak, Math.Abs(sample));
        float scale = (.72f + .14f * rng.NextSingle()) / peak;
        for (int i = 0; i < pcm.Length; i++)
            pcm[i] *= scale * Math.Min(1f, (pcm.Length - i - 1) / 320f);
        return pcm;
    }
}
