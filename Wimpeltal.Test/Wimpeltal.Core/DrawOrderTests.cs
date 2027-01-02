using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Depths are measured from the ground line of the figure's own tile. Trees sort at
// PaintedFootDepth above theirs, one row further down is 20 units minus 4 per height step.
[TestClass]
public class DrawOrderTests
{
    const int Row = 20, Tree = RenderSerf.PaintedFootDepth;

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TreeFellersStayBehindTheTreesOfTheNextRow()
    {
        // The torso ends four units below the foot line.
        int feller = 4 + RenderSerf.LoggingBaseLine(true);
        Assert.IsTrue(feller >= Tree, "in front of the own log");
        for (int rise = 0; rise <= 4; rise++)
            Assert.IsTrue(feller < Row - 4 * rise + Tree, $"rise {rise}");
        Assert.AreEqual(12, RenderSerf.LoggingBaseLine(false), "the native art keeps its order");
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PeopleOnBridgesStayBetweenDeckAndRail()
    {
        // Passing lanes on a deck reach up to seven units to either side.
        const int lane = 7;
        Assert.IsTrue(RenderSerf.BridgeDeckDepth <= RenderSerf.BridgeWalkerDepth - lane);
        Assert.IsTrue(RenderSerf.BridgeRailDepth >= RenderSerf.BridgeWalkerDepth + lane);
        Assert.IsTrue(RenderSerf.BridgeRailDepth < Row + Tree, "behind the trees of the next row");
        Assert.IsTrue(RenderSerf.BridgeDeckDepth > Tree, "boats sort at their own water line and pass below");
        foreach (int dy in new[] { -8, -4, 0, 4, 8, 32, 40, 60, 68, -40, -68 })
            for (float t = 0; t <= 1; t += .05f)
            {
                float ground = dy * t, rise = RenderSerf.BridgeRise(t);
                int lift = (int)MathF.Round(rise);
                float depth = ground - lift + Tree + RenderSerf.BridgeRaise(dy, t, lift);
                float wood = Math.Abs(dy) <= 16 ? Math.Max(0, dy) : ground;
                Assert.AreEqual(wood + RenderSerf.BridgeWalkerDepth, depth, .51f, $"{dy} at {t}");
            }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FlagsAtABridgeStayInFrontOfTheRailOnly()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        uint left = map.Position(9, 9), right = map.MoveRightN(left, 2);
        var span = new Bridge { Start = left, End = right, Direction = Direction.Right };
        const int pole = RenderFlag.PoleDepth;
        foreach (uint above in new uint[] { 0, 1, 2 })
        {
            map.SetHeight(left, 5 + above);
            map.SetHeight(right, 5);
            // The wood of a level span sorts at its lower bank.
            int rail = 4 * (int)above + RenderSerf.BridgeRailDepth;
            Assert.IsTrue(RenderFlag.BankRaise(map, left, span) + pole > rail);
            Assert.AreEqual(RenderSerf.BridgeRailDepth + 1, RenderFlag.BankRaise(map, right, span) + pole);
            Assert.IsTrue(RenderFlag.BankRaise(map, right, span) + pole < Row + Tree, "behind the trees of the next row");
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FarmersPassInFrontOfCropsButNotOfTreesBetweenThem()
    {
        int own = 100 + Tree, crop = 128, tree = 120 + Tree;
        Assert.AreEqual(crop, RenderSerf.FarmerDepth(own, crop, int.MaxValue));
        Assert.AreEqual(tree - 1, RenderSerf.FarmerDepth(own, crop, tree));
        Assert.AreEqual(crop, RenderSerf.FarmerDepth(own, crop, crop + 1));
        Assert.AreEqual(own, RenderSerf.FarmerDepth(own, crop, own + 1), "never behind the own foot line");
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BridgeWoodUsesTheSameDepths()
    {
        string script = File.ReadAllText(Script());
        Assert.AreEqual(RenderSerf.BridgeDeckDepth, Number("DECK"));
        Assert.AreEqual(RenderSerf.BridgeRailDepth, Number("RAIL"));
        StringAssert.Contains(script, "Math.abs(dy)<=16", "the same limit as BridgeRaise");
        int Number(string name) => int.Parse(Regex.Match(script, @"\b" + name + @"=(\d+)").Groups[1].Value);
    }

    // Houses end seven units below their tile, and the ground lifts both them and the people.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void NobodyVanishesBehindTheHouseInFrontOfItsDoor()
    {
        foreach (var type in Enum.GetValues<Building.Type>())
            if (type != Building.Type.None && Building.IsAvailable(type))
                Assert.IsTrue(RoadCurve.PaintedDoor(type).Y + Tree >= (type == Building.Type.Castle ? 2 : 6), type.ToString());
        // Harbour and yard are painted in depth: there the slope of the shore has to be taken off.
        string web = Path.GetDirectoryName(Script());
        StringAssert.Contains(File.ReadAllText(Path.Combine(web, "ship-shaders.js")), ".625 * front - high");
        foreach (string file in new[] { "harbour.js", "shipyard.js" })
            StringAssert.Contains(File.ReadAllText(Path.Combine(web, file)), " land: [");
    }

    static string Script([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source), "../../Wimpeltal.Web/wwwroot/bridges.js"));
}
