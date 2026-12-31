using System.Collections.Generic;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class PlayerArtworkTests
{
    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void AdvancedCarrierBootsPreserveIdleHeadAndFootprint()
    {
        // Idle frames include hair in the torso. No second head or hat padding.
        byte[] pixels = [34, 85, 153, 255, 0, 0, 0, 0, 102, 102, 102, 255, 204, 204, 204, 255];
        var original = Data.Sprite.CreateFromData(2, 2, pixels);
        var boots = AdvancedCarrierSprites.CreateTorso(original);

        Assert.AreEqual(original.Width, boots.Width);
        Assert.AreEqual(original.Height, boots.Height);
        CollectionAssert.AreEqual(pixels, original.GetData());
        CollectionAssert.AreEqual(new byte[] { 34, 85, 153, 255, 0, 0, 0, 0, 130, 130, 0, 255, 227, 227, 0, 255 },
            boots.GetData());
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PaddockCallsOnlyFromOccupiedPensOnAdvancingTicks()
    {
        var calls = new PigCalls();
        Assert.IsFalse(calls.Due(0, 0, 23));
        Assert.IsFalse(calls.Due(20, 1, 23));
        Assert.IsTrue(calls.Due(120, 1, 23));
        Assert.IsFalse(calls.Due(120, 8, 23));
        Assert.IsFalse(calls.Due(300, 8, 23));
        Assert.IsTrue(calls.Due(640, 8, 23));
        Assert.IsFalse(calls.Due(2000, 0, 23));
        Assert.IsFalse(calls.Due(2001, 8, 23));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PigsKeepClearAndWanderIndependentlyAtAllStockLevels()
    {
        for (int count = 1; count <= 8; count++)
        {
            var pen = new Paddock((uint)(count * 57));
            var visited = new HashSet<System.Numerics.Vector2>();
            for (uint tick = 0; tick < 15000; tick += 3)
            {
                pen.Update(tick,count);
                var pose = pen.Pose(0);
                pen.Update(tick,count);
                Assert.AreEqual(pose, pen.Pose(0));
                visited.Add(pose.Position);
                for (int i = 0; i < count; i++)
                {
                    var (point, frame) = pen.Pose(i);
                    Assert.IsTrue(frame is >= 0 and < 128);
                    for (int j = 0; j < i; j++)
                    {
                        var gap = point - pen.Pose(j).Position;
                        Assert.IsTrue(System.Math.Abs(gap.X) >= 9.99f || System.Math.Abs(gap.Y) >= 6.99f);
                    }
                }
            }
            Assert.IsTrue(visited.Count > 50);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PromotionStarsRiseAndFadeBeforeDisappearing()
    {
        var frames = CustomSprites.LoadArenaPromotionFrames();
        Assert.IsTrue(frames.Length >= 24);
        (double Y, long Light) Sample(int frame)
        {
            var pixels = frames[frame].GetData();
            long total = 0, sum = 0;
            for (int i = 3; i < pixels.Length; i += 4)
            {
                total += pixels[i];
                sum += pixels[i] * (i / 4 / CustomSprites.ArenaPromotionSize);
            }
            return (sum / (double)System.Math.Max(1, total), total);
        }
        var peak = Sample(frames.Length / 3);
        var late = Sample(frames.Length * 3 / 4);
        Assert.IsTrue(peak.Y > late.Y + 4 && late.Light > 0);
        Assert.IsTrue(Sample(frames.Length - 2).Light < peak.Light / 10);
        Assert.AreEqual(0L, Sample(frames.Length - 1).Light);
    }

    [TestMethod]
    public void EveryPlayerHasDistinctWorkerFramesIncludingAdvancedCarriers()
    {
        Assert.AreEqual(Game.PlayerCapacity, PlayerInfo.PlayerColors.Length);
        // Shared shadow, combat flashes and promotion occupy the same atlas.
        var slots = new HashSet<uint> { 5000, 5197, 5198, 5199, 5200 };
        for (uint i = 0; i < CustomSprites.ArenaPromotionFrameCount; i++)
            slots.Add(CustomSprites.ArenaPromotionStart + i);
        for (uint i = 0; i < Data.Data.GetResourceCount(Data.Data.Resource.SerfHead); i++)
            slots.Add(i);

        for (uint player = 0; player < Game.PlayerCapacity; player++)
        for (uint i = 0; i < Data.Data.GetResourceCount(Data.Data.Resource.SerfTorso); i++)
        {
            uint slot = RenderSerf.TorsoIndex(player, i);
            Assert.IsTrue(slots.Add(slot), $"Duplicate worker sprite {slot}");
            if (AdvancedCarrierSprites.HasTorso(i))
                Assert.IsTrue(slots.Add(AdvancedCarrierSprites.TorsoAtlasOffset + slot),
                    $"Duplicate advanced carrier sprite for player {player}, frame {i}");
        }
    }
}
