using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Web;

namespace Wimpeltal.Test.Web;

[TestClass, TestCategory("HeadlessSmoke")]
public class MineSoundTests
{
    [TestMethod]
    public void MineHasTwoDampedImpactsWithAQuietGap()
    {
        var audio = WebSound.MineKnocks();
        double Rms(int ms) => Math.Sqrt(audio.Skip(ms * WebSound.Rate / 1000)
            .Take(WebSound.Rate / 20).Average(x => (double)x * x));
        Assert.IsTrue(audio.All(x => Math.Abs(x) < .9));
        Assert.IsTrue(Rms(0) > .04 && Rms(390) > .03);
        Assert.IsTrue(Rms(0) > Rms(390));
        Assert.IsTrue(Rms(280) < .005 && Rms(840) < .001);
        // High frequencies are attenuated by the shaft wall.
        double energy = 0, difference = 0;
        for (int i = 1; i < audio.Length; i++)
        {
            energy += audio[i] * audio[i];
            difference += Math.Pow(audio[i] - audio[i - 1], 2);
        }
        Assert.IsTrue(difference / energy < .006);
        Console.WriteLine($"Mine {Rms(0):F4}, {Rms(390):F4}, treble {difference/energy:F6}");
        Sample("mine",audio);
    }

    [TestMethod]
    public void ButcherStrikesAreDampedByTheCut()
    {
        for (int seed = 0; seed < 12; seed++)
        {
            var chop = WebToolSounds.Create(Audio.Audio.TypeSfx.ChoppingBlock, new System.Random(seed));
            var wood = WebToolSounds.Create(Audio.Audio.TypeSfx.WoodHammering, new System.Random(seed));
            static double Brightness(float[] s) => s.Zip(s.Skip(1), (a,b) => Math.Pow(a-b,2)).Sum() /
                                                    s.Sum(x => (double)x*x);
            Assert.IsTrue(Brightness(chop) < Brightness(wood));
            Assert.IsTrue(chop.Max(Math.Abs) is > .5f and < .9f);
            Assert.IsTrue(chop.Skip(WebSound.Rate/6).All(x => Math.Abs(x)<.01));
            if (seed == 0) Sample("butcher",chop);
        }
    }

    static void Sample(string name, float[] samples)
    {
        if (Environment.GetEnvironmentVariable("WIMPELTAL_IMPACT_AUDIO") is { } folder)
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder,name+".f32"),
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()).ToArray());
    }
}
