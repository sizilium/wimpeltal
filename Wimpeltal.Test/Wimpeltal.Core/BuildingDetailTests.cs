using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class BuildingDetailTests
{
    [TestMethod]
    public void WorkshopDetailsStayOnTheirBuildingDespiteChangesInHeight()
    {
        const int wall = 182;
        foreach (int y in new[] { -23, 0, 100, 161, 194 })
        foreach (int height in new[] { 4, 9, 13, 26, 48 })
        {
            int baseline = y + height + RenderBuilding.DetailOffset(wall, y, height);
            Assert.AreEqual(wall + 1, baseline);
        }
    }

    [TestMethod]
    public void MillSailsStopAtTheirCurrentAngleAndRestartWithoutSkipping()
    {
        var mill = new MillRotation();
        Assert.AreEqual(0, mill.At(425, false));
        Assert.AreEqual(0, mill.At(65525, true));
        Assert.AreEqual(7, mill.At(65532, true));
        Assert.AreEqual(12, mill.At(1, true));
        Assert.AreEqual(12, mill.At(3, false));
        Assert.AreEqual(12, mill.At(901, false));
        Assert.AreEqual(12, mill.At(928, true));
        Assert.AreEqual(15, mill.At(931, true));
        Assert.AreEqual(15, mill.At(931, true));
    }
}

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void HoistWaitsForTheMinerToReturnFromTheInn()
    {
        var scene = new Scenario();
        try
        {
            var inn = scene.PlaceReady(28, 24, Building.Type.Tavern);
            var mine = scene.PlaceReady(32, 24, Building.Type.CoalMine);
            scene.LinkToCastle(inn);
            scene.LinkBuildings(inn, mine);
            inn.SetInitialResourcesInStock(0, 1);
            scene.Advance(500, () => mine.AssignedWorker?.IsInsideTavern == true);
            Assert.IsTrue(mine.AssignedWorker?.IsInsideTavern == true);
            Assert.IsTrue(mine.IsActive);
            Assert.IsFalse(RenderBuilding.MineRunning(mine, mine.AssignedWorker));
            scene.Advance(500, () => mine.AssignedWorker?.IsVisitingTavern == false);
            Assert.IsTrue(RenderBuilding.MineRunning(mine, mine.AssignedWorker));
        }
        finally { scene.Game.Close(); }
    }
}
