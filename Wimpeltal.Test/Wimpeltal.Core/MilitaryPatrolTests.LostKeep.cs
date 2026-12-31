using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    // Every knight who strikes needs an opponent who fights back.
    static string LonelyDuel(Game game)
    {
        foreach (var a in game.Serfs)
        {
            if (a.IsKnight && a.SerfState == Serf.State.KnightPrepareAttacking &&
                game.GetBuildingAtPosition(game.Map.MoveUpLeft(a.Position)) is { IsBurning: true } &&
                game.GetSerf((uint)a.AttackingDefenderIndex)?.SerfState is Serf.State.KnightLeaveForFight or Serf.State.Lost or Serf.State.KnightFreeWalking)
                return $"{a.Index} waits for the garrison of a ruin";
            if (a.IsKnight && a.SerfState is Serf.State.KnightAttacking or Serf.State.KnightAttackingFree)
            {
                var d = game.GetSerf((uint)a.AttackingDefenderIndex);
                bool free = a.SerfState == Serf.State.KnightAttackingFree;
                if (d == null || d.SerfState != (free ? Serf.State.KnightDefendingFree : Serf.State.KnightDefending))
                    return $"{a.Index} {a.SerfState} against {d?.SerfState.ToString() ?? "nobody"}";
                if (!free && d.Position != a.Position) return $"{a.Index} {a.SerfState} against somebody elsewhere";
            }
        }
        return null;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BurningPostEndsTheDuelAtItsGate(bool castle)
    {
        var found = new SortedDictionary<string, int>();
        for (int delay = 0; delay < 60; ++delay)
        {
            var s = new Scenario();
            var game = s.Game;
            var post = castle ? s.Castle : s.AddTower(27, 24, 5);
            if (castle) s.AddCastleGarrison(5);
            var attacker = s.AddAttacker(post, s.Map.MoveDownRight(post.Position));
            s.Advance(60, () => attacker.SerfState is Serf.State.KnightEngagingBuilding or Serf.State.KnightPrepareAttacking);
            for (int i = 0; i < delay * 4; ++i) game.Update();
            if (attacker.IsKnight)
            {
                Assert.IsNull(LonelyDuel(game));
                Assert.IsTrue(game.DemolishBuilding(post.Position, s.Defender));
                game.Update();
                for (int i = 0; i < 1500; ++i)
                {
                    if (LonelyDuel(game) is { } lonely)
                    {
                        lonely = lonely[(lonely.IndexOf(' ') + 1)..];
                        found[lonely] = found.GetValueOrDefault(lonely) + 1;
                    }
                    game.Update();
                }
            }
            game.Close();
        }
        Assert.AreEqual(0, found.Count, string.Join("\n", found.Select(f => f.Key + " x" + f.Value)));
    }
}
