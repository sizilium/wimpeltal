using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod]
    [DataRow(4,12)]
    [DataRow(3,9)]
    [DataRow(2,6)]
    [DataRow(1,3)]
    public void CapturedFortressKeepsAttackersUpToWatchTarget(int level, int expected)
    {
        var scene = new Scenario();
        var fort = scene.AddTower(34, 24, 0, Building.Type.Fortress, scene.Invader);
        for (int i = 0; i < 4; ++i) scene.Defender.SetKnightOccupation(i, (byte)(level << 4));
        var knights = new[] {4, 8}.SelectMany(radius => DirectionCycleCW.CreateDefault()
            .Select(d => scene.AddAttacker(fort, scene.Move(fort.Position, d, radius), owner: scene.Defender))).ToArray();
        scene.Advance(360);
        Assert.AreEqual(scene.Defender.Index, fort.Player);
        Assert.AreEqual(expected, (int)fort.KnightCount, string.Join(", ", knights.Select(k => k.SerfState)));
    }
}

