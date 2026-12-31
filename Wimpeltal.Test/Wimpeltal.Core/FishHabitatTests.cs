using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class FishHabitatTests
{
    const string Seed = "2576638844855422";

    [TestMethod]
    public void NewWatersVaryAndRiversDoNotMultiplyTheFoodSupply()
    {
        var rng = new Random("4835227678513462");
        long before = 0, after = 0;
        int[] counts = new int[8];
        for (int i = 0; i < 48; i++)
        {
            var seed = new Random(rng.Next(), rng.Next(), rng.Next());
            var info = new GameInfo(seed, false) { MapSize = 3 };
            var game = info.Instantiate(null, null, new Random(seed));
            var old = info.Instantiate(null, null, new Random(seed), fisheries: false);
            try
            {
                var map = game.Map;
                Assert.IsTrue(map.HasFishHabitat);
                Assert.IsFalse(old.Map.HasFishHabitat);
                foreach (uint p in map.Geometry)
                {
                    if (!map.IsInWater(p)) continue;
                    int cap = map.FishCapacity(p);
                    counts[cap]++;
                    before += old.Map.GetResourceFish(p);
                    after += map.GetResourceFish(p);
                    Assert.IsTrue(map.GetResourceFish(p) <= cap);
                    if (cap == 0)
                    {
                        map.UpdateFish(p, 0);
                        Assert.AreEqual(0u, map.GetResourceFish(p));
                    }
                }
            }
            finally { old.Close(); game.Close(); }
        }
        Console.WriteLine($"48 maps: {before} -> {after}. Tiles by capacity: {string.Join(",", counts)}");
        Assert.IsTrue(counts[0] > 0 && counts[1] > 0 && counts[7] > 0);
        Assert.IsTrue(after < before && after > before / 2);
    }

    [TestMethod]
    public void FishingPressureRestAndSavePreserveHabitat()
    {
        var game = OnlineMatch.Create(0, Seed, null, null, mapSize: 4, ruleset: 30).Game;
        try
        {
            var map = game.Map;
            var water = map.Geometry.Where(map.IsInWater).ToArray();
            var capacity = water.Select(map.FishCapacity).ToArray();
            Assert.IsTrue(capacity.Contains(1));
            var rng = new Random(Seed);
            long Stock() => water.Sum(p => (long)map.GetResourceFish(p));
            void Cycle(int rounds, bool fish)
            {
                for (int i = 0; i < rounds; i++)
                    foreach (uint p in water)
                    {
                        map.UpdateFish(p, rng.Next());
                        if (fish && map.GetResourceFish(p) > 0 && (rng.Next() & 3) == 0)
                            map.RemoveFish(p, 1);
                        Assert.IsTrue(map.GetResourceFish(p) <= map.FishCapacity(p));
                    }
            }
            long start = Stock();
            Cycle(30, true);
            long depleted = Stock();
            Assert.IsTrue(depleted < start / 2);
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            save.Position = 0;
            game.Close();
            game = HeadlessGame.Load(save);
            map = game.Map;
            CollectionAssert.AreEqual(capacity, water.Select(map.FishCapacity).ToArray());
            Assert.AreEqual(depleted, Stock());
            Cycle(80, false);
            Console.WriteLine($"Stock at start {start}, heavy catches {depleted}, after rest {Stock()}.");
            Assert.IsTrue(Stock() > depleted);
            Assert.IsTrue(water.Where(p => map.FishCapacity(p) == 0).All(p => map.GetResourceFish(p) == 0));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void JumpFrequencySignalsActualStock()
    {
        Assert.AreEqual(0, RenderFishJump.JumpWeight(0));
        for (uint count = 1; count <= 7; ++count)
        {
            Assert.IsTrue(RenderFishJump.JumpWeight(count) > RenderFishJump.JumpWeight(count - 1));
            Assert.IsTrue(RenderFishJump.JumpDelay(count) <= RenderFishJump.JumpDelay(count - 1));
        }
    }
}
