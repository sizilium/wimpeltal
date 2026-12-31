using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class TerritoryViewTests
{
    [TestMethod]
    public void LastSliverOfBorderCountsUntilItLeavesThePhoneCrop()
    {
        var view = new TerritoryView(-480, -320, 2, 960, 640, 320, 0, [], []);
        Assert.IsFalse(view.Visible(393, 310));
        Assert.IsTrue(view.Visible(393, 310, 8, 10));
        Assert.IsFalse(view.Visible(392, 310, 8, 10));
        Assert.IsTrue(view.Visible(480, 320));
        Assert.IsFalse(view.Visible(560, 320));
    }

    [TestMethod]
    public void WrappedLandCountsUnlessCoveredByTheMinimap()
    {
        var view = new TerritoryView(0, 0, 1, 960, 640, 0, 0,
            [710, 330, 950, 520], [new Position(512, -1280)]);
        Assert.IsTrue(view.Visible(160, 1700));
        Assert.IsFalse(view.Visible(230, 1700));
        Assert.IsTrue(view.Visible(230, 1799, 8, 10));
        Assert.IsFalse(view.Visible(230, 1790, 8, 10));
    }
}
