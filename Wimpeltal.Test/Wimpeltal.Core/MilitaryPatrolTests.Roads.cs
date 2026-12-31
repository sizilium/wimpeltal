using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void RoadBetweenSawmillAndResidenceClearsTheEndPosts()
    {
        var s = new Scenario();
        try
        {
            var mill = s.PlaceReady(27, 24, Building.Type.Sawmill);
            var home = s.PlaceReady(29, 24, Building.Type.Residence);
            var back = s.PlaceReady(26, 21, Building.Type.Baker);
            s.LinkToCastle(mill);
            s.LinkBuildings(mill, home);
            LinkPost(s, mill, back, Direction.Up, Direction.Up, Direction.UpLeft);
            if (System.Environment.GetEnvironmentVariable("WIMPELTAL_MILL_LANE") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
            var side = s.Map.MoveRight(mill.Position);
            Assert.AreEqual(4, RoadCurve.RecordedCentre(s.Game, side));
            foreach (bool round in new[] { false, true })
            {
                s.Game.RoundRoadCorners = round;
                foreach (var d in new[] { Direction.Down, Direction.Up })
                {
                    var forward = RoadCurve.Between(s.Game, side, d);
                    var reverse = RoadCurve.Between(s.Game, s.Map.Move(side, d), d.Reverse());
                    Assert.AreEqual(RoadCurve.Anchor(s.Game, side), forward.Offset(0));
                    for (int i = 0; i <= 64; ++i)
                    {
                        float t = i / 64f;
                        Assert.AreEqual(forward.Offset(t), reverse.Offset(1 - t));
                        float x = 32 + (d == Direction.Down ? -16 : 16) * t + forward.Offset(t).X;
                        // End of the 70px shed at x=37. The house begins at x=46.
                        if (i <= 16) Assert.IsTrue(x >= 41, $"Mill {d} {t}: {x}");
                        if (i <= 8) Assert.IsTrue(x <= 44, $"Residence {d} {t}: {x}");
                    }
                }
            }
        }
        finally { s.Game.Close(); }
    }
}

