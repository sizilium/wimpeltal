using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AttackerHoldsFlagWhileDefendersAreOnPatrol()
    {
        var scene = new Scenario();
        try
        {
            var tower = scene.AddTower(36, 24, 4);
            uint flag = scene.Map.MoveDownRight(tower.Position);
            scene.AddAttacker(tower, scene.Move(tower.Position, Direction.Right, 5), wait: true);
            scene.Advance(30, () => tower.HasActiveDefensivePatrol && !scene.Map.HasSerf(flag));
            Assert.IsTrue(tower.HasActiveDefensivePatrol && !scene.Map.HasSerf(flag));
            // Start exactly at the end of a leftward step. Starting on the
            // neighbouring tile lets the patrol intercept the attacker first.
            var knight = scene.AddAttacker(tower, flag);
            typeof(Serf).GetProperty(nameof(Serf.Animation)).SetValue(knight, 9 * (int)Direction.Left + 4);
            scene.Game.SetSpeed(1);
            int previous = 0, polls = 0, frames = 0;
            scene.Advance(15, () =>
            {
                if (knight.SerfState != Serf.State.KnightOccupyEnemyBuilding) return false;
                Assert.AreEqual(flag, knight.Position);
                Assert.IsTrue(knight.Animation < 81, "The last step is still the simulation animation.");
                if (knight.Counter > previous) polls++;
                previous = knight.Counter;
                frames++;
                Assert.AreEqual(new DuelPose(0, true), DuelPose.Transition(scene.Game, knight));
                return polls >= 4;
            });
            Assert.IsTrue(polls >= 4, $"Observed {polls} patrol checks in {frames} frames, {knight.SerfState}.");
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(167, 191, DuelPose.Stance)]
    [DataRow(179, 127, 0)]
    public void GateStepDoesNotRestartOnPatrolChecks(int animation, int duration, int end)
    {
        var scene = new Scenario();
        try
        {
            var tower = scene.AddTower(36, 24, 4);
            var knight = scene.AddAttacker(tower, scene.Map.MoveDownRight(tower.Position));
            var state = animation == 167 ? Serf.State.KnightEngagingBuilding : Serf.State.KnightOccupyEnemyBuilding;
            typeof(Serf).GetProperty(nameof(Serf.SerfState)).SetValue(knight, state);
            typeof(Serf).GetProperty(nameof(Serf.Animation)).SetValue(knight, animation);
            var timer = typeof(Serf).GetProperty(nameof(Serf.Counter));
            int x = DuelPose.Stance - end;
            for (int remaining = duration; remaining >= -66; remaining--)
            {
                int counter = (remaining + 66) % 33;
                timer.SetValue(knight, remaining > 32 ? remaining : counter);
                var pose = DuelPose.Transition(scene.Game, knight).Value;
                if (remaining <= 32) Assert.AreEqual(new DuelPose(end, true), pose);
                Assert.IsTrue((pose.X - x) * (end == 0 ? -1 : 1) is 0 or 1);
                x = pose.X;
            }
        }
        finally { scene.Game.Close(); }
    }
}
