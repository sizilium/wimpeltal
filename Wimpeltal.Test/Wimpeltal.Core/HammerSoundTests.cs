using System.Linq;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class HammerSoundTests
{
    [TestMethod]
    [DataRow(0x80)]
    [DataRow(0x88)]
    public void BuilderPlaysOneSoundForEachHammerSwing(int baseFrame)
    {
        int[] frames = [0, 3, 4, 4, 4, 5, 5, 6, 7, 3, 4, 5, 6];
        var sounds = frames.Select((frame, i) => RenderSerf.GetHammerCue(
            Serf.Type.Builder, i == 0 ? -1 : baseFrame + frames[i - 1], baseFrame + frame)).ToArray();

        CollectionAssert.AreEqual(new[] {2, 10},
            Enumerable.Range(0, sounds.Length).Where(i => sounds[i] == Audio.Audio.TypeSfx.HammerBlow).ToArray());
    }

    [TestMethod]
    public void BuildingSoundUsesOneCuePerCycleEvenWithFastUpdatesAndRollover()
    {
        int lastCycle = -1;
        Assert.IsTrue(RenderBuilding.StartsSoundCycle(ref lastCycle, 2, 64, true));
        Assert.IsFalse(RenderBuilding.StartsSoundCycle(ref lastCycle, 2, 64, true));
        Assert.IsFalse(RenderBuilding.StartsSoundCycle(ref lastCycle, 6, 64, true));
        Assert.IsFalse(RenderBuilding.StartsSoundCycle(ref lastCycle, 46, 64, true));
        Assert.IsTrue(RenderBuilding.StartsSoundCycle(ref lastCycle, 86, 64, true));
        Assert.IsFalse(RenderBuilding.StartsSoundCycle(ref lastCycle, 90, 64, false));

        Assert.IsFalse(RenderBuilding.StartsSoundCycle(ref lastCycle, 65530, 64, true));
        Assert.IsTrue(RenderBuilding.StartsSoundCycle(ref lastCycle, 2, 64, true));
        Assert.IsFalse(RenderBuilding.StartsSoundCycle(ref lastCycle, 4, 64, true));
    }

    [TestMethod]
    public void GeologistCheersOnceOnlyForRichSeams()
    {
        foreach (var sign in System.Enum.GetValues<Map.Object>())
            Assert.AreEqual(sign is Map.Object.SignLargeGold or Map.Object.SignLargeIron or
                Map.Object.SignLargeCoal or Map.Object.SignLargeStone, DiscoveryPose.Celebrate(sign));
        int[] heights = [0,0,2,3,2,0,0,0];
        for (int tick = 0; tick < 64; tick++)
        {
            int phase = DiscoveryPose.Phase(63 - tick);
            Assert.AreEqual(tick / 8, phase);
            Assert.AreEqual(heights[phase], DiscoveryPose.Lift(phase));
        }
    }

    [TestMethod]
    public void GeologistKeepsSuccessiveStrikesAndPlaysDiscoverySeparately()
    {
        int[] frames = [0x82, 0x83, 0x83, 0x84, 0x86, 0x86, 0x83, 0x83, 0x85, 0x86, 0x86, 0x8c, 0x8c, 0x8d, 0x8e];
        var sounds = frames.Select((frame, i) => RenderSerf.GetHammerCue(
            Serf.Type.Geologist, i == 0 ? -1 : frames[i - 1], frame)).ToArray();

        CollectionAssert.AreEqual(new[] {1, 6, 9},
            Enumerable.Range(0, sounds.Length).Where(i => sounds[i] == Audio.Audio.TypeSfx.GeologistSampling).ToArray());
        CollectionAssert.AreEqual(new[] {11},
            Enumerable.Range(0, sounds.Length).Where(i => sounds[i] == Audio.Audio.TypeSfx.ResourceFound).ToArray());
    }
}
