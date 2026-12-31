using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static Tribock GuardedWagon(Scenario s, int count)
    {
        s.AddCastleGarrison(1);
        AddSiegeReserve(s, count);
        var wagon = EngineInField(s, 0, 31, count);
        wagon.Stones = 6;
        s.Advance(120, () => wagon.Guards == count);
        Assert.AreEqual(count, wagon.Guards);
        return wagon;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockSpareWalksOutToInterceptAndReturnsAfterVictory()
    {
        var s = new Scenario();
        try
        {
            var wagon = GuardedWagon(s, 3);
            var foe = s.AddAttacker(s.Castle, s.Map.Position(34, 25), wait: true);
            s.Advance(3, () => wagon.Guards == 2);
            Assert.AreEqual(2, wagon.Guards);
            var guard = s.Game.Serfs.Single(k => k.SiegeTask?.Intercepting == true);
            guard.SerfType = Serf.Type.Knight4;
            Assert.AreEqual(1, s.Map.Distance(wagon.Position, guard.Position));
            Assert.AreEqual(Serf.State.KnightFreeWalking, guard.SerfState);
            Assert.AreSame(guard, s.Game.GetSerfAtPosition(guard.Position));
            Assert.IsFalse(s.Map.HasSerf(wagon.Position));
            var copy = ReloadGame(s.Game);
            try
            {
                var saved = copy.GetSerf(guard.Index);
                Assert.IsTrue(saved.SiegeTask.Intercepting);
                copy.SetSpeed(10);
                for (int i = 0; i < 200 && !saved.SiegeTask.Duelling; ++i) copy.Update();
                Assert.IsTrue(saved.SiegeTask.Duelling);
                Assert.AreEqual(2, copy.Tribocks.Single().Guards);
            }
            finally { copy.Close(); }
            s.Advance(30, () => guard.SiegeTask.Duelling);
            Assert.IsTrue(guard.SiegeTask.Duelling);
            Assert.AreEqual(2, s.Map.Distance(wagon.Position, guard.Position));
            Assert.AreNotEqual(Serf.State.KnightFreeWalking, foe.SerfState);
            s.Advance(120, () => wagon.Guards == 3);
            Assert.AreEqual(3, wagon.Guards, PartyStatus(s));
            Assert.AreSame(guard, s.Game.GetSerf(guard.Index));
            Assert.IsTrue(guard.SiegeTask.Aboard);
            Assert.IsFalse(s.Map.HasSerf(wagon.Position));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(2, 3, false)]
    [DataRow(3, 4, false)]
    [DataRow(3, 3, true)]
    public void TribockOnlySpareKnightsLeaveAStationaryWagonWithinThreeSteps(int crew, int distance, bool moving)
    {
        var s = new Scenario();
        try
        {
            var wagon = GuardedWagon(s, crew);
            if (moving) Assert.IsTrue(wagon.StartRoute(s.Map.Position(31, 30)));
            s.AddAttacker(s.Castle, s.Map.Position((uint)(31 + distance), 25), wait: true);
            s.Advance(3);
            Assert.AreEqual(crew, wagon.Guards);
            Assert.IsFalse(wagon.Fighting);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockTwoSpareGuardsFightOutsideWhileTheSameTwoOperatorsAim()
    {
        var s = new Scenario();
        try
        {
            var wagon = GuardedWagon(s, 4);
            var target = s.AddTower(38, 24, 1, owner: s.Invader);
            wagon.Phase = SiegePhase.Ready;
            Assert.IsTrue(wagon.Aim(target.Position));
            s.AddAttacker(s.Castle, s.Map.Position(33, 25), wait: true);
            s.AddAttacker(s.Castle, s.Map.Position(31, 27), wait: true);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_TRIBOCK_GUARDS") is { Length: > 0 } file)
            {
                s.Game.SetSpeed(1);
                using var stream = new MemoryStream();
                GameSave.Write(stream, s.Game);
                File.WriteAllBytes(file, stream.ToArray());
                s.Game.SetSpeed(10);
            }
            int Duels() => s.Game.Serfs.Count(k => k.SiegeTask is { Guard: true, Duelling: true });
            s.Advance(20, () => Duels() == 2);
            Assert.AreEqual(2, Duels(), PartyStatus(s));
            Assert.AreEqual(2, wagon.Guards);
            var operators = s.Game.Serfs.Where(k => k.SiegeTask?.Aboard == true).ToArray();
            Assert.AreEqual(2, operators.Length);
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 5, wagon.Index, 2));
            int elapsed = wagon.Elapsed;
            s.Advance(1);
            Assert.IsTrue(operators.All(k => k.SiegeTask?.Aboard == true));
            Assert.IsTrue(wagon.Phase == SiegePhase.Winding && wagon.Elapsed > elapsed);
            s.Advance(90, () => Duels() == 0 && wagon.Stones == 5);
            Assert.AreEqual(5, wagon.Stones);
            Assert.AreEqual(2, wagon.Guards);
            Assert.IsTrue(operators.All(k => k.SiegeTask?.Aboard == true));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockGuardIgnoresAnAllyAndCannotWalkThroughWater()
    {
        var s = new Scenario((map, tiles) =>
        {
            foreach (var pos in map.Geometry)
                if (map.PositionColumn(pos) == 32)
                    tiles[pos].TypeUp = tiles[pos].TypeDown = Map.Terrain.Water2;
        }, coop: true);
        try
        {
            var wagon = GuardedWagon(s, 3);
            var friend = s.Game.GetPlayer(1);
            Assert.IsTrue(s.Game.AreAllies(wagon.Owner, friend.Index));
            s.AddAttacker(s.Castle, s.Map.Position(30, 25), wait: true, owner: friend);
            s.AddAttacker(s.Castle, s.Map.Position(34, 25), wait: true);
            s.Advance(8);
            Assert.AreEqual(3, wagon.Guards);
            Assert.IsFalse(wagon.Fighting);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockGuardStopsWhenTheWagonMovesAndRejoinsAtNewTile()
    {
        var s = new Scenario();
        try
        {
            var wagon = GuardedWagon(s, 3);
            s.AddAttacker(s.Castle, s.Map.Position(34, 25), wait: true);
            s.Advance(3, () => wagon.Guards == 2);
            var guard = s.Game.Serfs.Single(k => k.SiegeTask?.Intercepting == true);
            var target = s.Map.Position(31, 29);
            Assert.IsTrue(wagon.StartRoute(target));
            s.Advance(120, () => wagon.Position == target && wagon.Guards == 3);
            Assert.AreEqual(target, wagon.Position);
            Assert.AreEqual(3, wagon.Guards);
            Assert.IsTrue(guard.SiegeTask.Aboard);
        }
        finally { s.Game.Close(); }
    }
}
