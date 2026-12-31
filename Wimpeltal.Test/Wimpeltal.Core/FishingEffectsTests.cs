using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Cue = Wimpeltal.Audio.Audio.TypeSfx;

namespace Wimpeltal.Test.Core;

[TestClass]
public class FishingEffectsTests
{
    [TestMethod]
    [DataRow(131, 133)]
    [DataRow(132, 134)]
    [TestCategory("HeadlessSmoke")]
    public void RodStrokesShareEndpointsAndHoldThroughTheRestOfEachEnginePhase(int lower, int lift)
    {
        Assert.AreEqual(0, FishingPose.Frame(lower, 767));
        Assert.AreEqual(7, FishingPose.Frame(lower, 700));
        Assert.AreEqual(FishingPose.Frame(lower, 0), FishingPose.Frame(lift, 127));
        Assert.AreEqual(0, FishingPose.Frame(lift, 60));
        Assert.AreEqual(FishingPose.Frame(lift, 0), FishingPose.Frame(lower, 767));
    }

    [TestMethod]
    [DataRow(131, 133)]
    [DataRow(132, 134)]
    [TestCategory("HeadlessSmoke")]
    public void RodCuesPlayOnceOnCrossingEvenWithSkippedFrames(int lower, int lift)
    {
        Assert.IsNull(FishingPose.CrossedCue(lower, 752, lift, 3));
        Assert.IsNull(FishingPose.CrossedCue(lower, 728, lower, 752));
        Assert.AreEqual((Cue?)Cue.FishingRodLower, FishingPose.CrossedCue(lower, 712, lower, 728));
        Assert.IsNull(FishingPose.CrossedCue(lower, 696, lower, 712));
        Assert.IsNull(FishingPose.CrossedCue(lower, 500, -1, -1));
        Assert.IsNull(FishingPose.CrossedCue(lift, 112, lower, 0));
        Assert.AreEqual((Cue?)Cue.FishingRodReel, FishingPose.CrossedCue(lift, 96, lift, 112));
        Assert.IsNull(FishingPose.CrossedCue(lift, 80, lift, 96));
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void SplashOverlapsLastHundredMillisecondsOfDiveAndFadesThroughItsFinalFrame()
    {
        int landing = RenderFishJump.JumpDuration - 5 * GameState.DEFAULT_GAME_SPEED;
        Assert.AreEqual(-1, RenderFishJump.SplashFrameAt(landing - 1));
        Assert.AreEqual(0, RenderFishJump.SplashFrameAt(landing));
        Assert.AreEqual(RenderFishJump.SplashFrameCount - 1,
            RenderFishJump.SplashFrameAt(landing + RenderFishJump.SplashDuration - 1));
        Assert.AreEqual(-1, RenderFishJump.SplashFrameAt(landing + RenderFishJump.SplashDuration));
    }
}
