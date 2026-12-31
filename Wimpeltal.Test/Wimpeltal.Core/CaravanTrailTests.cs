using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class CaravanTrailTests
{
    [TestMethod]
    public void TravellerAndPackCrossMapSeamsWithoutChangingFeetOrStride()
    {
        var template = new Map(new MapGeometry(3), null);
        template.InitTiles(new FlatGrassMapGenerator(template));
        var game = new Game(template);
        var map = game.Map;
        try
        {
            uint flag = map.Position(0, 0);
            for (int i = 0; i < 6; ++i)
            for (int j = 0; j < 6; ++j)
            for (int grade = -4; grade <= 4; ++grade)
            {
                var incoming = (Direction)i;
                var outgoing = (Direction)j;
                var from = map.Move(flag, incoming.Reverse());
                var to = map.Move(flag, outgoing);
                map.SetHeight(from, 5);
                map.SetHeight(to, 5);
                map.SetHeight(flag, (uint)(5 + grade));
                var run = default(RoadCurve).WalkTangent(incoming, 0, grade);
                var end = CaravanTrail.Project(game, from, from, flag, to, 1, 0);
                var waiting = CaravanTrail.Project(game, from, flag, flag, flag, 0, 1);
                var start = CaravanTrail.Project(game, from, flag, to, to, 0, 1);
                Assert.AreEqual(end.Stride, start.Stride);
                Assert.IsTrue(Vector2.Distance(end.Leader.Feet - run, start.Leader.Feet) < .001f);
                Assert.IsTrue(Vector2.Distance(end.Donkey.Feet - run, start.Donkey.Feet) < .001f);
                Assert.AreEqual(start.Leader.Feet, waiting.Leader.Feet);
                Assert.AreEqual(start.Donkey.Feet, waiting.Donkey.Feet);
                var prior = start;
                for (int tick = 1; tick <= 50; ++tick)
                {
                    var step = CaravanTrail.Project(game, from, flag, to, to, tick / 50f, 1);
                    Assert.IsTrue(Vector2.Distance(step.Leader.Feet, prior.Leader.Feet) < 1.2f);
                    Assert.IsTrue(Vector2.Distance(step.Donkey.Feet, prior.Donkey.Feet) < 1.2f);
                    if (grade == 0 && outgoing == incoming.Reverse())
                        Assert.IsTrue(Vector2.Distance(step.Leader.Feet, step.Donkey.Feet) > 9);
                    Assert.IsTrue(step.Stride > prior.Stride);
                    prior = step;
                }
            }
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void TraderAndDonkeyTurnThroughTwelveViewsAndFreezeDuringPause()
    {
        for (int i = 0; i < 12; ++i)
        {
            var turn = new WorkerTurn();
            float angle = i * System.MathF.Tau / 12;
            var heading = new Vector2(System.MathF.Cos(angle), System.MathF.Sin(angle));
            Assert.AreEqual(i, turn.Facing(50, heading, new(2,10)));
            for (uint frame = 3; frame <= 100; frame++)
                Assert.AreEqual(i, turn.Facing(50, -heading, new(frame, (int)frame * 7)));
            Assert.AreEqual((i + 1) % 12, turn.Facing(58, -heading, new(101, 760)));
        }
    }

    [TestMethod]
    public void MerchantHasItsOwnFootprintAndConstructionArt()
    {
        var type = Building.Type.Merchant;
        Assert.AreEqual(CustomSprites.MerchantIndex, RenderBuilding.MapBuildingSprite[(int)type]);
        Assert.AreEqual(CustomSprites.MerchantFrameIndex, RenderBuilding.FrameIndex(type, true));
        Assert.AreEqual((3,5), RoadCurve.PaintedDoor(type));
        Assert.AreEqual(4, RoadCurve.FoundationY(type));
        Assert.AreEqual(44u, CustomSprites.Merchant.Width);
        Assert.AreEqual(40u, CustomSprites.Merchant.Height);
    }
}
