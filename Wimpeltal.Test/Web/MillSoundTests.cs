using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Web;

namespace Wimpeltal.Test.Web;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class MillSoundTests
{
    [TestMethod]
    public void MillstonesGrindQuietlyWithoutPulsingAcrossTheLoopSeam()
    {
        var samples = WebSound.MillGrinding();
        Assert.IsTrue(samples.Length >= WebSound.Rate * 3);
        Assert.IsTrue(samples.All(sample => Math.Abs(sample) < .15));
        Assert.IsTrue(Math.Abs(samples[^1] - samples[0]) < .01);

        // Short enough to catch the previous 7 Hz pulse. Include windows
        // straddling the loop seam to detect a fade-out or a silent patch.
        const int window = WebSound.Rate / 20;
        double rms = Math.Sqrt(samples.Average(sample => (double)sample * sample));
        Assert.IsTrue(rms is > .010 and < .017, $"Mill RMS {rms}");
        double variance = 0;
        int count = 0;
        for (int start = 0; start < samples.Length; start += window / 2)
        {
            double energy = 0;
            for (int i = 0; i < window; ++i)
            {
                double sample = samples[(start + i) % samples.Length];
                energy += sample * sample;
            }
            double relative = Math.Sqrt(energy / window) / rms;
            Assert.IsTrue(relative is > .6 and < 1.6, $"Relative level at {start}: {relative}");
            variance += (relative - 1) * (relative - 1);
            ++count;
        }
        Assert.IsTrue(Math.Sqrt(variance / count) < .15);
    }
}
