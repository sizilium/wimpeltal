using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// 2.4.4, all four seen in one saved game.
public partial class MilitaryPatrolTests
{
    // A knight reaching his wagon lost his picture until the game was loaded again.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void KnightKeepsHisPictureWhenHeJoinsAWagon()
    {
        var s = new Scenario();
        try
        {
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 6);
            var wagon = EngineInField(s, 0, 29, 2);
            s.Game.SetSpeed(1);
            for (int i = 0; i < 9000 && !wagon.Party.Any(o => o.Guard); i++) s.Game.Update();
            var knight = wagon.Party.First(o => o.Guard).Knight;
            var type = typeof(Render.RenderSerf);
            var field = typeof(Game).GetField("renderSerfs", BindingFlags.NonPublic | BindingFlags.Instance);
            var pictures = (System.Collections.IDictionary)field.GetValue(s.Game);
            pictures[knight] = RuntimeHelpers.GetUninitializedObject(type);
            for (int i = 0; i < 9000 && knight.SiegeTask?.Aboard != true; i++)
                try { s.Game.Update(); }
                catch (NullReferenceException) { Assert.Fail("The picture was deleted."); }
            Assert.IsTrue(knight.SiegeTask?.Aboard == true);
            Assert.IsTrue(pictures.Contains(knight));
            pictures.Clear();
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FewerKnightsAreSentTheFartherAWagonStands()
    {
        Assert.AreEqual(12, Tribock.SortieLimit(3));
        Assert.AreEqual(4, Tribock.SortieLimit(32));
        for (int d = 1; d <= 32; d++) Assert.IsTrue(Tribock.SortieLimit(d) <= Tribock.SortieLimit(d - 1));
        foreach (bool current in new[] { false, true })
        {
            var s = new Scenario();
            try
            {
                s.Game.RulesV62 = current;
                s.AddCastleGarrison(1);
                AddSiegeReserve(s, 40);
                var wagon = EngineInField(s, 1, 30, 0);
                wagon.Phase = SiegePhase.Ready;
                int limit = Tribock.SortieLimit(s.Map.Distance(s.Castle.Position, wagon.Position));
                int ready = wagon.AvailableAttackers(0);
                if (!current) { Assert.IsTrue(ready >= 40, $"{ready}"); continue; }
                Assert.AreEqual(limit, ready);
                Assert.IsFalse(wagon.Attack(0, limit + 1));
                Assert.IsTrue(wagon.Attack(0, 3));
                // The men on their way count. A second order cannot exceed the limit.
                Assert.AreEqual(limit - 3, wagon.AvailableAttackers(0));
                Assert.IsTrue(wagon.Attack(0, limit - 3));
                Assert.AreEqual(0, wagon.AvailableAttackers(0));
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void WagonStopsWithoutAGuardAndGoesOnWithTheNext()
    {
        foreach (bool current in new[] { false, true })
        {
            var s = new Scenario();
            try
            {
                s.Game.RulesV62 = current;
                var wagon = WagonBeforeAi(s, 1);
                wagon.Phase = SiegePhase.Idle;
                uint start = wagon.Position;
                uint end = Enumerable.Range(0, (int)s.Map.TileCount).Select(p => (uint)p)
                    .First(p => s.Map.Distance(p, start) == 6 && wagon.CanStand(p) && wagon.Path(p) != null);
                Assert.IsTrue(wagon.StartRoute(end));
                s.Game.SetSpeed(1);
                for (int i = 0; i < 20; i++) s.Game.Update();
                Assert.AreEqual(SiegePhase.Moving, wagon.Phase);
                wagon.ReleaseWatch();
                Assert.AreEqual(0, wagon.Guards);
                for (int i = 0; i < 3000; i++) s.Game.Update();
                Assert.AreEqual(current, wagon.Position == start, $"{wagon.Position}");
            }
            finally { s.Game.Close(); }
        }
    }

    // Until 2.4.3 only a player's yard became a depot. The AI used the bare flag.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void YardOfTheAiBecomesADepotAsWell()
    {
        foreach (bool current in new[] { false, true })
        {
            var s = new Scenario();
            var game = s.Game;
            try
            {
                game.RulesV62 = current;
                foreach (var p in s.Map.Geometry) s.Map.SetOwner(p, 0);
                foreach (var good in new[] { Resource.Type.Plank, Resource.Type.Steel, Resource.Type.Stone })
                    s.Castle.Inventory.SetCountOf(good, 40);
                s.PlaceReady(24, 30, Building.Type.Fortress);
                s.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KumpyOnefinger);
                Assert.IsTrue(s.Defender.IsAI);
                uint foot = s.Map.Position(29, 25);
                Assert.IsTrue(game.BuildFlag(foot, s.Defender));
                var road = new Road();
                road.Start(s.Map.Position(25, 25));
                for (int i = 0; i < 4; ++i) road.Extend(s.Map, Direction.Right);
                Assert.IsTrue(game.BuildRoad(road, s.Defender));
                Assert.IsTrue(game.SiegeOrder(s.Defender, 0, s.Map.MoveUpLeft(foot), 0));
                Assert.AreEqual(current ? 1 : 0, game.Depots.Count(d => d.Position == foot));
            }
            finally { game.Close(); }
        }
    }

    // Two ordinary goods kept both places at the gate of a busy castle.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AmmunitionGetsAPlaceAtAFullGate()
    {
        var s = NeighbourFlagScene();
        try
        {
            var stock = s.Castle.Inventory;
            foreach (var good in new[] { Resource.Type.Stone, Resource.Type.Coal }) stock.SetCountOf(good, 20);
            var bank = s.Game.GetFlagAtPosition(s.Map.Position(29, 25));
            uint busy = s.Castle.FlagIndex;
            void Fill() { while (!stock.IsQueueFull()) stock.AddToQueue(Resource.Type.Coal, busy); }
            bool Queued() => stock.GetQueuedResources().Any(q => q.Resource == Resource.Type.Stone);
            Fill();
            s.Game.RulesV62 = false;
            s.Game.SendSiegeGood(bank, Resource.Type.Stone, 6, ammunition: true);
            Assert.IsFalse(Queued());
            s.Game.RulesV62 = true;
            s.Game.SendSiegeGood(bank, Resource.Type.Stone, 6);
            Assert.IsFalse(Queued());
            s.Game.SendSiegeGood(bank, Resource.Type.Stone, 6, ammunition: true);
            Assert.IsTrue(Queued());
            Assert.AreEqual(19u, stock.GetCountOf(Resource.Type.Coal));
            Assert.AreEqual(19u, stock.GetCountOf(Resource.Type.Stone));
            // The first stone is not sent back for the second one.
            s.Game.SendSiegeGood(bank, Resource.Type.Stone, 6, ammunition: true);
            Assert.AreEqual(19u, stock.GetCountOf(Resource.Type.Stone));
        }
        finally { s.Game.Close(); }
    }
}
