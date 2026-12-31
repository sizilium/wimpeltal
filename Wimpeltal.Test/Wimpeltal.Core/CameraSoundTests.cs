using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class CameraSoundTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(1f, 1f)]
    [DataRow(.5f, .25f)]
    [DataRow(.2f, .04f)]
    [DataRow(0f, 0f)]
    public void BuildingFalloffPreservesCentreAndSoftensEdges(float input, float expected)
        => Assert.AreEqual(expected, RenderMap.BuildingFalloff(input), .0001f);
}
