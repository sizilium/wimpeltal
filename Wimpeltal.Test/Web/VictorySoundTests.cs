using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.IO;

namespace Wimpeltal.Test.Web;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class VictorySoundTests
{
    [TestMethod]
    public void BothVictoryCuesHaveAnImpactAVoiceAndASoftLanding()
    {
        using var audio = typeof(VictorySoundTests).Assembly.GetManifestResourceStream("duel-craft.wav");
        using var reader = new BinaryReader(audio);
        audio.Position = 24;
        int rate = reader.ReadInt32();
        Assert.AreEqual(32000, rate);
        int length = rate * 8 / 10;
        Assert.AreEqual(44L + 8 * length * 2, audio.Length);
        audio.Position = 44 + 6 * length * 2;
        for (int slot = 6; slot <= 7; slot++)
        {
            var samples = new short[length];
            for (int i = 0; i < length; i++) samples[i] = reader.ReadInt16();
            double Peak(double start, double end)
            {
                int peak = 0;
                for (int i = (int)(start * rate); i < (int)(end * rate); i++)
                    peak = Math.Max(peak, Math.Abs((int)samples[i]));
                return peak / 32768.0;
            }
            Assert.IsTrue(Peak(.16,.27) > .1 && Peak(.28,.49) > .2);
            Assert.IsTrue(Peak(.61,.74) > .05 && Peak(.61,.74) < Peak(.28,.49));
            Assert.IsTrue(Peak(0,.8) < .85 && Peak(.789,.8) < .01);
        }
    }
}
