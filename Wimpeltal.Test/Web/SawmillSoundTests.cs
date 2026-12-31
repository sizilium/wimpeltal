using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Web;
using Effect = Wimpeltal.Audio.Audio.TypeSfx;

namespace Wimpeltal.Test.Web;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class SawmillSoundTests
{
    [TestMethod]
    public void SawCutsStayQuietAndVaryWithFeedPressure()
    {
        Assert.IsTrue(WebToolSounds.Supports(Effect.Sawing));
        const int variants = 6, window = WebSound.Rate / 10;
        for (int variant = 0; variant < variants; variant++)
        {
            // Exercise all six seeds registered by WebAmbience.Play.
            int id = 2048 + (int)Effect.Sawing * variants + variant;
            var cut = WebToolSounds.Create(Effect.Sawing, new System.Random(id * 293));
            Assert.IsTrue(cut.Length >= 11 * window && cut.Length < 1.28 * WebSound.Rate);
            Assert.AreEqual(0f, cut[^1]);
            Assert.IsTrue(cut.All(sample => Math.Abs(sample) < .30));
            double rms = Math.Sqrt(cut.Average(sample => (double)sample * sample));
            Assert.IsTrue(rms is > .012 and < .026, $"Cut {variant}, RMS {rms}");

            // Compare 100 ms of light feed and heavy cutting, excluding the
            // initial contact and the board landing. Reject a steady drone
            // even when it has simply been turned down.
            var energy = new double[9];
            for (int i = window; i < 10 * window; ++i)
                energy[i / window - 1] += cut[i] * cut[i];
            Assert.IsTrue(energy.Min() < .25 * energy.Max(), $"Cut {variant} lacks dynamic range");
        }
    }
}
