using System;
using Effect = Wimpeltal.Audio.Audio.TypeSfx;

namespace Wimpeltal.Web;

internal static class WebSound
{
    public const int Rate = 32000;
    const double Tau = 2 * Math.PI;

    public static byte[] CreateEffect(Effect effect)
    {
        if (effect == Effect.BattleHorn) return BattleHorn();
        if (effect == Effect.Message) return MailChime();
        if (effect is Effect.Burning or Effect.GrainPour or Effect.Sowing or Effect.FurnaceBellows)
            return MaterialSound(effect);
        var (duration, frequency, drop, tone, noise, pulse) = effect switch
        {
            Effect.Click or Effect.PathScrolling => (.07, 390.0, .42, .30, .14, 0.0),
            Effect.Accepted or Effect.ResourceFound => (.32, 440.0, 1.9, .42, .02, 9.0),
            Effect.NotAccepted => (.23, 196.0, .55, .40, .02, 8.0),
            Effect.Kneading => (.36, 102.0, .39, .23, .19, 6.0),
            Effect.Oven => (.59, 124.0, .72, .08, .27, 11.0),
            Effect.Crush => (.42, 87.0, .42, .08, .52, 4.0),
            Effect.Hmpf or Effect.Ahhh => (.26, 155.0, .6, .31, .11, 15.0),
            _ => (.19, 205.0 + (int)effect, .67, .11, .33, 0.0)
        };

        var random = new System.Random(81 + (int)effect);
        var bytes = new byte[(int)(duration * Rate)];
        double oscillation = 0, smooth = 0;
        for (int i = 0; i < bytes.Length; i++)
        {
            double time = (double)i / Rate;
            double progress = time / duration;
            double envelope = Math.Min(1, time * 350) * Math.Pow(1 - progress, 2.6);
            smooth += (random.NextDouble() * 2 - 1 - smooth) * (effect == Effect.Oven ? .26 : .61);
            oscillation += Tau * frequency * (1 + (drop - 1) * progress) / Rate;
            double rhythm = pulse == 0 ? 1 : .59 + .41 * Math.Cos(Tau * time * pulse);
            double ring = .7 * Math.Sin(oscillation) + .3 * Math.Sin(oscillation * 2.73);
            double output = envelope * rhythm * (tone * ring + noise * smooth);
            bytes[i] = unchecked((byte)(sbyte)Math.Clamp(Math.Round(output * 127), -127, 127));
        }
        return bytes;
    }

    // Discrete seed impacts and popping wood over a soft, low-frequency bed.
    // Use the same deterministic signed PCM format as the other short effects.
    static byte[] MaterialSound(Effect effect)
    {
        bool fire = effect == Effect.Burning, air = effect == Effect.FurnaceBellows;
        bool pour = effect == Effect.GrainPour;
        double seconds = fire ? 3.2 : air ? .86 : pour ? .71 : .42;
        var bytes = new byte[(int)(seconds * Rate)];
        var random = new System.Random(81 + (int)effect);
        double low = 0, soft = 0, previous = 0, mode = 0, factor = 0, decay = 0;
        int next = 0;
        double snap = 0, edgeNoise = 0;
        for (int i = 0; i < bytes.Length; i++)
        {
            double t = (double)i / Rate;
            double progress = t / seconds;
            double swell = Math.Sin(Math.PI * progress);
            double pressure = random.NextDouble()*2-1;
            low += (air || fire ? .082 : .21) * (pressure-low);
            edgeNoise += .58 * (pressure-edgeNoise);
            soft += (air || fire ? .06 : .24) * (low-soft);
            if (i == next)
            {
                double hz = fire ? random.Next(380,1240) : air ? random.Next(135,175) :
                    pour ? random.Next(880,2560) : random.Next(1400,3100);
                snap = fire ? .22 + random.NextDouble()*.25 : air ? 0 : .061;
                double angle = Tau * hz / Rate;
                decay = air ? .99945 : fire ? .983 : .979;
                factor = 2 * decay * Math.Cos(angle);
                previous = 0;
                mode = Math.Sin(angle) * (.45 + .55*random.NextDouble()) *
                    (fire ? .12 : air ? .061 : pour ? .098 : .08);
                next += fire ? random.Next(180,8750) : air ? Rate/2 :
                    pour ? random.Next(55,420) : random.Next(110,670);
            }
            (previous,mode) = (mode,factor*mode-decay*decay*previous);
            snap *= fire ? .978 : .966;
            double sample = fire ? mode + snap*edgeNoise + soft*(.185+.065*Math.Sin(3*Tau*progress)) :
                air ? swell*(mode + .23*soft)*(.72+.28*Math.Cos(2*Tau*progress)) :
                swell*(mode + .105*soft + snap*edgeNoise);
            double edge = Math.Min(1, Math.Min(i, bytes.Length-1-i) / 180.0);
            bytes[i] = unchecked((byte)(sbyte)Math.Clamp(Math.Round(sample*edge*127), -127, 127));
        }
        return bytes;
    }

    // Two pick strikes heard through rock. Short, fixed resonances replace
    // the pitch sweep. Low-pass the reflections more strongly than the attack.
    public static float[] MineKnocks()
    {
        var samples = new float[Rate * 9 / 10];
        var random = new System.Random(3801);
        Strike(0, 1, 1);
        Strike(Rate * 39 / 100, .77, 1.07);
        return samples;

        void Strike(int offset, double gain, double pitch)
        {
            double grit = 0, stone = 0, depth = 0, shaft = 0;
            for (int i = 0; i < Rate / 2; i++)
            {
                double t = i / (double)Rate;
                grit += .17 * (random.NextDouble() * 2 - 1 - grit);
                stone += .095 * (grit - stone);
                depth += .035 * (stone - depth);
                double attack = Math.Min(1, t * 550);
                double modes = .19 * Math.Sin(Tau * 101 * pitch * t) * Math.Exp(-31 * t)
                    + .14 * Math.Sin(Tau * 184 * pitch * t) * Math.Exp(-49 * t)
                    + .07 * Math.Sin(Tau * 327 * pitch * t) * Math.Exp(-88 * t);
                double impact = modes + .46 * grit * Math.Exp(-102 * t)
                    + .57 * stone * Math.Exp(-30 * t);
                double tail = depth * .38 * Math.Exp(-10 * t) * Math.Min(1, (0.5 - t) * 30);
                // The high click dies in the shaft before reaching the surface.
                shaft += .066 * (attack * (impact + tail) - shaft);
                samples[offset + i] += (float)(.86 * gain * shaft);
            }
        }
    }

    // Continuous friction of the stones, with small grains cracking in the gap.
    // Run the filters over the end first so they settle before the loop seam.
    public static float[] MillGrinding()
    {
        var random = new System.Random(5341);
        var samples = new float[Rate * 4];
        for (int i = 0; i < samples.Length; i++)
        {
            double pressure = random.NextDouble() * 2 - 1;
            samples[i] = (float)(random.NextDouble() < .007 ? pressure * 7 : pressure);
        }
        double low = 0, stone = 0, rumble = 0, edge = 0, grit = 0;
        double crack = 0, previous = 0;
        for (int i = -Rate / 10; i < samples.Length; ++i)
        {
            double pressure = samples[i < 0 ? samples.Length + i : i];
            low += .061 * (pressure - low);
            stone += .055 * (low - stone);
            rumble += .022 * (stone - rumble);
            edge += .32 * (pressure - edge);
            grit += .23 * (edge - grit);
            // A short, damped resonance around 1 kHz for individual grains.
            double impact = Math.Abs(pressure) > 1 ? pressure : 0;
            (previous, crack) = (crack, 1.895 * crack - .94 * previous + impact);
            if (i >= 0)
                samples[i] = (float)(.20 * (stone - rumble) + .035 * (grit - low) + .0009 * crack);
        }
        return samples;
    }

    // Brief heralds, distinct from the low warning horn and the full victory page.
    public static float[] CastleFire(Effect effect)
    {
        var samples = new float[Rate * 2];
        var random = new System.Random(752);
        if (effect == Effect.CastleDrums)
        {
            Drum(0, 84, .75);
            Drum(.40, 80, .48);
            Drum(.55, 82, .59);
            Drum(.86, 76, .34);
            Drum(.97, 75, .51);
            Drum(1.1, 67, .85);
        }
        else
        {
            Brass(0, 294, .24, .18);
            Brass(.018, 146, .22, .085);
            Brass(.26, 294, .14, .16);
            Brass(.42, 440, .32, .18);
            Brass(.439, 294, .29, .085);
            Brass(.75, 587, .92, .17);
            Brass(.77, 369, .88, .105);
            Brass(.79, 220, .84, .10);
            Brass(.80, 146, .78, .09);
        }
        // Early reflections from stone, then the quieter return across the valley.
        for (int i = samples.Length - 1; i >= 2144; --i)
            samples[i] = Math.Min(1, (samples.Length - 1 - i) / 2700f) * (samples[i] + .19f * samples[i - 2144]
                        + (i >= 3517 ? .14f * samples[i - 3517] : 0)
                        + (i >= 5984 ? .09f * samples[i - 5984] : 0)
                        + (i >= 9019 ? .07f * samples[i - 9019] : 0));
        return samples;

        void Brass(double start, double hz, double duration, double gain)
        {
            double phase = 0, flutter = random.NextDouble() * Tau;
            int offset = (int)(Rate * start);
            for (int i = 0; i < duration * Rate; ++i)
            {
                double t = i / (double)Rate;
                double air = (1 - Math.Exp(-85 * t)) * Math.Min(1, (duration - t) / (.31 * duration))
                    * (.88 + .12 * Math.Exp(-8 * t) + .045 * Math.Sin(20 * t + flutter));
                phase += Tau * hz / Rate * (1 - .045 * Math.Exp(-48 * t) + .004 * Math.Sin(32 * t + flutter));
                double tone = Math.Sin(phase) + .57 * Math.Sin(2 * phase)
                    + air * (.34 * Math.Sin(3 * phase) + .21 * Math.Sin(4 * phase) + .12 * Math.Sin(5 * phase));
                samples[offset + i] += (float)(gain * air * (tone + .038 * (random.NextDouble() - .5)));
            }
        }

        void Drum(double start, double hz, double gain)
        {
            double skin = 0, phase = 0;
            int offset = (int)(Rate * start);
            for (int i = 0; i < Rate * .68; ++i)
            {
                double t = i / (double)Rate;
                skin += .28 * (2 * random.NextDouble() - 1 - skin);
                phase += Tau * hz / Rate * (1 + .73 * Math.Exp(-46 * t));
                double body = .49 * Math.Sin(phase) * Math.Exp(-6 * t)
                    + .30 * Math.Sin(1.59 * phase) * Math.Exp(-9 * t)
                    + .19 * Math.Sin(2.14 * phase) * Math.Exp(-15 * t)
                    + .09 * Math.Sin(3.16 * phase) * Math.Exp(-25 * t);
                double edge = Math.Min(1, Math.Min(t * 380, (.68 - t) * 14));
                samples[offset + i] += (float)(gain * edge * (body + .52 * skin * Math.Exp(-37 * t)));
            }
        }
    }

    static byte[] BattleHorn()
    {
        // Short call and sustained answer. Integrate pitch while the brass
        // settles, then allow two quiet hillside reflections to die away.
        var bytes = new byte[Rate * 2];
        var direct = new double[bytes.Length];
        double phase = 0;
        var breath = new System.Random(917);
        for (int i = 0; i < bytes.Length; i++)
        {
            double t = (double)i / Rate;
            bool answer = t >= .42;
            double age = answer ? t - .42 : t;
            double tail = (answer ? 1.32 : .39) - age;
            double air = (1 - Math.Exp(-40 * age)) * Math.Clamp(tail / (answer ? .35 : .12), 0, 1);
            phase += Tau / Rate * (answer ? 196 : 130.81) *
                (1 - .067 * Math.Exp(-27 * age) + .004 * Math.Sin(29 * age));
            double voice = Math.Sin(phase) + .56 * Math.Sin(2 * phase + .1)
                + air * (.34 * Math.Sin(3 * phase) + .19 * Math.Sin(4 * phase + .3)
                + .09 * Math.Sin(5 * phase) + .05 * Math.Sin(7 * phase));
            direct[i] = air * (voice + .035 * (breath.NextDouble() - .5));
            double sample = direct[i] + (i >= 4800 ? .16 * direct[i - 4800] : 0)
                + (i >= 9900 ? .08 * direct[i - 9900] : 0);
            bytes[i] = unchecked((byte)(sbyte)Math.Round(104 * Math.Tanh(.8 * sample)));
        }
        return bytes;
    }

    static byte[] MailChime()
    {
        var bytes = new byte[Rate * 3 / 4];
        static double Note(double t, double hz)
        {
            if (t <= 0) return 0;
            double a = Tau * hz * t;
            return (1 - Math.Exp(-480*t)) * Math.Exp(-8*t) *
                (Math.Sin(a) + .25*Math.Sin(2.014*a) + .09*Math.Sin(3.98*a));
        }
        for (int i = 0; i < bytes.Length; ++i)
        {
            double t = i / (double)Rate;
            bytes[i] = unchecked((byte)(sbyte)Math.Round(62 * (Note(t, 659.25) + Note(t - .128, 987.77))));
        }
        return bytes;
    }

    // A low impact under a glancing scrape and rapidly damped blade modes.
    public static float[] Combat(Effect effect, System.Random random)
    {
        var (pitch, ring, body, slide, bounce) = effect switch
        {
            Effect.Fight01 => (1.03, .050, .34, .028, .009),
            Effect.Fight02 => (.90, .038, .47, .018, .015),
            Effect.Fight03 => (1.12, .064, .24, .069, .006),
            Effect.Fight04 => (.95, .047, .40, .036, .020),
            _ => (.82, .030, .50, .023, .014)
        };
        pitch *= .93 + .14 * random.NextDouble();
        slide *= .8 + .4 * random.NextDouble();
        bounce *= .8 + .4 * random.NextDouble();
        var samples = new float[(int)(Rate * (bounce + 5 * ring))];
        double slow = 0, fast = 0, impactPhase = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double t = (double)i / Rate;
            double noise = random.NextDouble() * 2 - 1;
            slow += .13 * (noise - slow);
            fast += .72 * (noise - fast);
            double contact = .74 * Math.Exp(-t * 380) + .32 * Math.Exp(-Math.Abs(t - bounce) * 620);
            double grit = .32 * Math.Exp(-t / slide) * (.64 + .36 * Math.Sin(Tau * (83 * t + 570 * t * t)));
            impactPhase += Tau / Rate * pitch * (112 + 126 * Math.Exp(-t * 112));
            samples[i] = (float)((fast - slow) * (contact + grit) +
                body * (Math.Sin(impactPhase) + .32 * Math.Sin(2.07 * impactPhase)) * Math.Exp(-t * 93));
        }

        void BladeMode(double hz, double level, double decaySeconds, double startSeconds = 0)
        {
            double angle = Tau * hz * pitch / Rate;
            double decay = Math.Exp(-1 / (Rate * decaySeconds));
            double recurrence = 2 * decay * Math.Cos(angle), decaySquared = decay * decay;
            double previous = 0, current = level * (.84 + .32 * random.NextDouble()) * Math.Sin(angle);
            for (int i = (int)(startSeconds * Rate); i < samples.Length; i++)
            {
                samples[i] += (float)previous;
                (previous, current) = (current, recurrence * current - decaySquared * previous);
            }
        }

        BladeMode(1381, .095, ring * .48);
        BladeMode(2249, .11, ring);
        BladeMode(3176, .088, ring * .75);
        BladeMode(4214, .072, ring * .46);
        BladeMode(5867, .049, ring * .26);
        BladeMode(2848, .078, ring * .58, bounce);
        BladeMode(4631, .049, ring * .33, bounce);
        for (int i = 0; i < samples.Length; i++)
        {
            double envelope = Math.Min(1, i / 12.0) * Math.Min(1, (samples.Length - i) / 320.0);
            samples[i] = (float)(.76 * envelope * Math.Tanh(1.5 * samples[i]));
        }
        return samples;
    }
}
