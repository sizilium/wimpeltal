using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Web;
using Effect = Wimpeltal.Audio.Audio.TypeSfx;

namespace Wimpeltal.Test.Web;

[TestClass, TestCategory("HeadlessSmoke")]
public class TextureSoundTests
{
    [TestMethod]
    [DataRow(Effect.CastleFanfare)]
    [DataRow(Effect.CastleDrums)]
    public void CastleSignalsHaveDistinctRegistersAndClearAttacks(Effect effect)
    {
        var wave = WebSound.CastleFire(effect);
        double rms = Math.Sqrt(wave.Average(x => x * x));
        double peak = wave.Max(Math.Abs);
        double crossings = wave.Zip(wave.Skip(1), (a, b) => a < 0 && b >= 0).Count(x => x) / 2.0;
        Console.WriteLine($"{effect} RMS {rms:F3} peak {peak:F3} crossings/s {crossings:F0}");
        Assert.IsTrue(rms is > .055 and < .21 && peak < .95);
        Assert.AreEqual(0f, wave[0]);
        Assert.AreEqual(0f, wave[^1]);
        Assert.IsTrue(effect == Effect.CastleDrums ? crossings < 230 : crossings > 320);
        if (Environment.GetEnvironmentVariable("WIMPELTAL_CASTLE_AUDIO") is { } path)
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(path, effect + ".f32"),
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(wave.AsSpan()).ToArray());
    }

    [TestMethod]
    public void TreeCuesFollowTheLeaningAndGroundFrames()
    {
        Assert.AreEqual(Effect.TreeSplit, Render.OutdoorWorkPose.TreeCue(116, 117));
        Assert.AreEqual(Effect.TreeFall, Render.OutdoorWorkPose.TreeCue(117, 118));
        Assert.AreEqual(Effect.TreeFall, Render.OutdoorWorkPose.TreeCue(116, 118));
        Assert.IsNull(Render.OutdoorWorkPose.TreeCue(117, 117));
        Assert.IsNull(Render.OutdoorWorkPose.TreeCue(118, 118));
        Assert.IsNull(Render.OutdoorWorkPose.TreeCue(-1, 118));
        Assert.IsTrue(WebToolSounds.Supports(Effect.TreeSplit));
        for (int n = 0; n < 6; n++)
        {
            var split = WebToolSounds.Create(Effect.TreeSplit,
                new System.Random((2048 + (int)Effect.TreeSplit * 6 + n) * 293));
            Assert.IsTrue(split.Max(Math.Abs) is > .2f and < .9f);
            Assert.AreEqual(0f, split[^1]);
        }
    }

    [TestMethod]
    public void TreeLandingHasWeightAndSettlingBranches()
    {
        Assert.IsTrue(WebToolSounds.Supports(Effect.TreeFall));
        for (int n = 0; n < 6; n++)
        {
            var wave = WebToolSounds.Create(Effect.TreeFall, new System.Random((2048 + (int)Effect.TreeFall * 6 + n) * 293));
            double Rms(int from, int to) => Math.Sqrt(wave.Skip(from * 32).Take((to - from) * 32)
                .Average(x => x * (double)x));
            Assert.IsTrue(wave.Length >= WebSound.Rate);
            Assert.IsTrue(wave.Max(Math.Abs) is > .25f and < .9f);
            Assert.IsTrue(Rms(0, 125) > 2 * Rms(320, 500));
            Assert.IsTrue(Rms(320, 500) > .003 && Rms(900, 1000) < .005);
            Assert.AreEqual(0f, wave[^1]);
        }
    }

    [TestMethod]
    public void ExtraDeliveryHasTwoDistinctSoftContacts()
    {
        Assert.IsTrue(WebToolSounds.Supports(Effect.BonusDelivery));
        for (int n = 0; n < 6; n++)
        {
            var pcm = WebToolSounds.Create(Effect.BonusDelivery, new System.Random((2048 + 118 * 6 + n) * 293));
            double Energy(int ms) => pcm.Skip(ms * WebSound.Rate / 1000).Take(WebSound.Rate / 50).Sum(x => x * x);
            Assert.IsTrue(pcm.Max(Math.Abs) is > .1f and < .9f);
            Assert.IsTrue(Energy(0) > Energy(60) && Energy(83) > Energy(60) && Energy(83) > 10 * Energy(300));
            Assert.AreEqual(0f, pcm[^1]);
            if (n == 0 && Environment.GetEnvironmentVariable("WIMPELTAL_BONUS_PCM") is { } path)
                System.IO.File.WriteAllBytes(path, System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm.AsSpan()).ToArray());
        }
    }

    [TestMethod]
    public void TavernNotesAreDistinctAndDecayBeforeTheNextPhrase()
    {
        float[] previous = null;
        for (Effect cue = Effect.TavernClink; cue <= Effect.LuteHighD; cue++)
        {
            Assert.IsTrue(WebToolSounds.Supports(cue));
            var samples = WebToolSounds.Create(cue, new System.Random(42));
            Assert.IsTrue(samples.Max(Math.Abs) is > .06f and < .96f);
            Assert.IsTrue(samples.Take(2000).Sum(x => x*x) > 5 * samples.TakeLast(2000).Sum(x => x*x));
            Assert.AreEqual(0f, samples[^1]);
            if (previous != null) Assert.IsFalse(samples.SequenceEqual(previous));
            previous = samples;
        }
    }

    [TestMethod]
    [DataRow(Effect.FeedTrough)]
    [DataRow(Effect.PigOink)]
    public void PaddockHasDistinctNonClippingVariations(Effect effect)
    {
        Assert.IsTrue(WebToolSounds.Supports(effect));
        float[] previous = null;
        for (int n = 0; n < 6; n++)
        {
            var wave = WebToolSounds.Create(effect, new System.Random((2048 + (int)effect * 6 + n) * 293));
            double rms = Math.Sqrt(wave.Average(s => s * s));
            double delta = wave.Zip(wave.Skip(1), (a,b) => (a-b)*(a-b)).Average() / (rms*rms);
            string detail = $"{effect} {n} RMS {rms:F4} diff {delta:F3}";
            Console.WriteLine(detail);
            Assert.IsTrue(rms > .015 && rms < .21, detail);
            Assert.IsTrue(wave.Max(Math.Abs) < .95 && Math.Abs(wave[0]) < .01 && wave[^1] == 0, detail);
            Assert.IsTrue(effect == Effect.PigOink ? delta < .08 : delta > .09, detail);
            if (previous != null) Assert.IsFalse(previous.SequenceEqual(wave));
            previous = wave;
        }
    }

    [TestMethod]
    [DataRow(Effect.Burning)]
    [DataRow(Effect.GrainPour)]
    [DataRow(Effect.Sowing)]
    [DataRow(Effect.FurnaceBellows)]
    public void AudibleDetailsWithoutContinuousWidebandHiss(Effect effect)
    {
        var samples = WebSound.CreateEffect(effect).Select(x => unchecked((sbyte)x) / 128.0).ToArray();
        double energy = samples.Sum(x => x * x);
        double rms = Math.Sqrt(energy / samples.Length);
        double difference = samples.Zip(samples.Skip(1), (a, b) => (a-b)*(a-b)).Sum() / energy;
        double crest = samples.Max(Math.Abs) / rms;
        string detail = $"{effect} RMS {rms:F4}, difference {difference:F3}, crest {crest:F1}";
        Console.WriteLine(detail);
        Assert.IsTrue(rms is > .009 and < .040, detail);
        Assert.IsTrue(difference < .37, detail);
        Assert.IsTrue(Math.Abs(samples[0]) < .01 && Math.Abs(samples[^1]) < .01, detail);
        if (effect == Effect.Burning)
            Assert.IsTrue(crest > 6, detail);
    }
}
