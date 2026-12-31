using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass]
public class VillageLifeTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ABriefShowerOnlySometimesLeavesARainbow()
    {
        for (uint seed = 0; seed <= 31; seed++)
        {
            int bows = 0;
            for (int window = 0; window < 64; window++)
            {
                int rainSeconds = 0, bowSeconds = 0;
                for (int i = 0; i < 240; i++)
                {
                    float time = window * 240 + i + .5f;
                    var (rain, bow) = VillageWeather.At(time, seed);
                    Assert.IsTrue(rain is >= 0 and <= 1 && bow is >= 0 and <= 1);
                    if (rain > 0) rainSeconds++;
                    if (bow <= 0) continue;
                    Assert.AreEqual(0f, rain);
                    Assert.IsTrue(VillageWeather.At(time - 15, seed).Rain > 0);
                    bowSeconds++;
                }
                Assert.AreEqual(16, rainSeconds);
                if (bowSeconds == 0) continue;
                Assert.AreEqual(14, bowSeconds);
                bows++;
            }
            Assert.IsTrue(bows is >= 10 and <= 22);
        }
    }
}
