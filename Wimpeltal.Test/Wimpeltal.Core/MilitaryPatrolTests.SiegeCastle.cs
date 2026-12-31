using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SiegeCastleOneOrderPerCompletedFortressAcrossSave()
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            foreach (var p in s.Map.Geometry) s.Map.SetOwner(p, 0);
            var road = new Road();
            road.Start(s.Map.Position(25, 25));
            for (int i = 0; i < 12; i++) road.Extend(s.Map, Direction.Right);
            Assert.IsTrue(game.BuildFlag(road.EndPosition, s.Defender));
            Assert.IsTrue(game.BuildRoad(road, s.Defender));
            uint Site(int i) => s.Map.Position((uint)(27 + 3*i), 24);
            Assert.IsFalse(game.SiegeOrder(s.Defender, 0, Site(0), 0), "The founding castle grants no wagon.");
            s.PlaceReady(18, 30, Building.Type.Stock);
            Assert.IsFalse(game.CanAddTribock(s.Defender), "A warehouse grants no wagon.");
            s.PlaceReady(18, 24, Building.Type.Fortress);
            Assert.IsFalse(game.CanAddTribock(s.Invader));
            Assert.IsTrue(game.SiegeOrder(s.Defender, 0, Site(0), 0));
            Assert.IsFalse(game.SiegeOrder(s.Defender, 0, Site(1), 0));
            Assert.IsFalse(s.Map.HasFlag(s.Map.MoveDownRight(Site(1))));
            var fortress = game.PlaceBuilding(s.Map.Position(24, 30), Building.Type.Fortress, s.Defender);
            Assert.IsNotNull(fortress);
            Assert.IsFalse(game.CanAddTribock(s.Defender));
            while (!fortress.IsDone) fortress.BuildProgress();
            Assert.IsTrue(game.SiegeOrder(s.Defender, 0, Site(1), 0));
            Assert.IsFalse(game.CanAddTribock(s.Defender));
            s.PlaceReady(30, 30, Building.Type.Fortress);
            Assert.IsTrue(game.SiegeOrder(s.Defender, 0, Site(2), 0));
            Assert.IsFalse(game.SiegeOrder(s.Defender, 0, Site(3), 0));
            s.PlaceReady(36, 30, Building.Type.Fortress);
            Assert.IsTrue(game.SiegeOrder(s.Defender, 0, Site(3), 0));
            Assert.IsTrue(game.DemolishBuilding(fortress.Position, s.Defender));
            Assert.IsFalse(game.CanAddTribock(s.Defender));
            var restored = ReloadGame(game);
            try
            {
                CollectionAssert.AreEqual(game.SiegeData(), restored.SiegeData());
                var owner = restored.GetPlayer(0);
                Assert.IsFalse(restored.CanAddTribock(owner));
                Assert.IsTrue(restored.SiegeOrder(owner, 8, 2, 0));
                Assert.IsFalse(restored.SiegeOrder(owner, 0, Site(1), 0));
                Assert.IsTrue(restored.SiegeOrder(owner, 8, 4, 0));
                Assert.IsTrue(restored.SiegeOrder(owner, 0, Site(1), 0));
                CollectionAssert.AreEqual(new uint[] { 1, 3, 5 }, restored.Tribocks.Select(t => t.Index).ToArray());
            }
            finally { restored.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SiegeCastleOneLauncherNeverWinsAndAFullRepairClearsBoth()
    {
        var s = new Scenario();
        try
        {
            var b = s.Castle;
            Assert.IsFalse(b.Strike(7));
            Assert.IsFalse(b.Strike(11));
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 10, b.Index, b.Position));
            s.Advance(130);
            Assert.IsTrue(b.RepairProgress is > 0 and < 100);
            Assert.AreEqual((7u, 11u), (b.FirstSiegeEngine, b.SecondSiegeEngine));
            s.Advance(110, () => b.SiegeDamage == 0);
            Assert.AreEqual((0, 0u, 0u), (b.SiegeDamage, b.FirstSiegeEngine, b.SecondSiegeEngine));
            for (int i = 0; i < 30; i++) Assert.IsFalse(b.Strike(11));
            Assert.AreEqual(b.SiegeLimit - 1, b.SiegeDamage);
            Assert.IsTrue(b.Strike(7));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SiegeCastleIdentitySurvivesLossOfTheFirstEngineAndSaveInFlight()
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            var castle = s.Castle;
            var t = EngineInField(s, 1, 32, 0);
            t.Target = castle.Position;
            t.Victim = castle.Index;
            t.Enemy = castle.Player;
            for (int i = 0; i < 8; ++i)
            {
                game.Launch(t);
                s.Advance(6);
                Assert.IsFalse(castle.IsBurning);
            }
            Assert.AreEqual(castle.SiegeLimit - 1, castle.SiegeDamage);
            Assert.AreEqual(1u, castle.FirstSiegeEngine);
            t.Ignite(0);
            var second = EngineInField(s, 1, 33, 0);
            second.Index = 15;
            second.Target = castle.Position;
            second.Victim = castle.Index;
            second.Enemy = castle.Player;
            game.Launch(second);
            second.Ignite(0);
            var copy = ReloadGame(game);
            try
            {
                CollectionAssert.AreEqual(game.SiegeData(), copy.SiegeData());
                var saved = copy.GetBuilding(castle.Index);
                Assert.AreEqual(1u, saved.FirstSiegeEngine);
                Assert.AreEqual(15u, copy.SiegeShots.Last().Engine);
                copy.SetSpeed(10);
                for (int i = 0; i < 60 && !saved.IsBurning; ++i) copy.Update();
                Assert.IsTrue(saved.IsBurning);
            }
            finally { copy.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SiegeCastleOldDamageAndCapturedFortressKeepTheOriginalRoll()
    {
        var s = new Scenario();
        try
        {
            var fortress = s.AddTower(35, 24, 3, Building.Type.Fortress);
            // Original format 11 ended after the repair list, without launcher IDs.
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes);
            writer.Write(10u);
            foreach (var time in s.Game.FirstTribockShots) writer.Write(time);
            for (int n = 0; n < 5; n++) writer.Write(0); // wagons, returns, porters, shots, depots
            writer.Write(s.Castle.Index); writer.Write(1); writer.Write(2);
            writer.Write(fortress.Index); writer.Write(2); writer.Write(3);
            writer.Write(0u); writer.Write(0);
            s.Game.RestoreSiege(bytes.ToArray());
            Assert.AreEqual((1, 5), (s.Castle.SiegeDamage, s.Castle.SiegeLimit));
            Assert.AreEqual((2, 4), (fortress.SiegeDamage, fortress.SiegeLimit));
            Assert.IsFalse(fortress.Strike(9));
            Assert.IsTrue(s.Game.CanAddTribock(s.Defender));
            Assert.IsFalse(s.Game.CanAddTribock(s.Invader));
            s.Invader.BuildingCaptured(fortress);
            Assert.AreEqual(1u, fortress.Player);
            Assert.IsFalse(s.Game.CanAddTribock(s.Defender));
            Assert.IsTrue(s.Game.CanAddTribock(s.Invader));
            var copy = ReloadGame(s.Game);
            try
            {
                var captured = copy.GetBuilding(fortress.Index);
                Assert.AreEqual((3, 4), (captured.SiegeDamage, captured.SiegeLimit));
                Assert.IsTrue(captured.Strike(9));
            }
            finally { copy.Close(); }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void SiegeCastleTwoRealCrewsCanBeatARepair(bool ai)
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            uint tile = s.Map.Position(48, 24);
            Assert.IsTrue(game.BuildCastle(tile, s.Invader));
            var target = game.GetBuildingAtPosition(tile);
            s.Advance(120, () => target.IsDone);
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 4);
            var a = EngineInField(s, 0, 38, 2);
            var b = EngineInField(s, 0, 39, 2);
            b.Index = 2;
            a.Stones = b.Stones = 4;
            s.Advance(240, () => a.Guards == 2 && b.Guards == 2);
            Assert.AreEqual(4, a.Guards + b.Guards, PartyStatus(s));
            if (ai)
            {
                s.Advance(2699 - game.GameTime);
                s.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
                s.Defender.SetAIIntelligence(40);
                s.Defender.AI = new AI(s.Defender, s.Defender.GetPlayerInfo());
            }
            uint first = game.GameTime;
            for (int round = 0; round < 4; round++)
            {
                if (!ai && round == 0) Assert.IsTrue(a.Aim(tile) && b.Aim(tile));
                s.Advance(105, () => target.IsBurning || target.SiegeDamage == 2*(round+1));
                if (round == 0)
                {
                    Assert.AreEqual(2, target.SiegeDamage);
                    first = game.GameTime;
                    Assert.IsTrue(game.SiegeOrder(s.Invader, 10, target.Index, tile));
                }
                // From rule 61 on the first new hit kills the builder and ends his repair.
                if (round == 1) Assert.IsTrue(target.RepairProgress <= 0);
                if (round < 3) s.Advance(12);
            }
            Assert.IsTrue(target.IsBurning);
            Assert.AreEqual(0, a.Stones + b.Stones);
            Assert.AreEqual(0, game.Repairs.Count);
            Console.WriteLine($"Castle fell {game.GameTime - first} s after the first pair, limit {target.SiegeLimit}.");
        }
        finally { game.Close(); }
    }
}
