using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockCannotStartWithOperatorsAlreadyRecalledInTheSameTick()
    {
        var s = new Scenario();
        try
        {
            var engine = SiegeAlarmCrew(s);
            var target = s.AddTower(38, 24, 1, owner: s.Invader);
            bool Order(uint action, uint value) => s.Game.SiegeOrder(s.Defender, action, engine.Index, value);
            Assert.IsTrue(Order(5, 1));
            Assert.AreEqual(2, engine.Guards);
            Assert.IsFalse(Order(2, 0));
            Assert.IsFalse(Order(3, target.Position));
            Assert.IsTrue(Order(5, 2));
            Assert.IsTrue(Order(2, 0));
            s.Advance(60, () => engine.Phase == SiegePhase.Ready);
            Assert.AreEqual(SiegePhase.Ready, engine.Phase);
            Assert.IsTrue(Order(5, 0));
            Assert.IsFalse(Order(3, target.Position));
            Assert.IsTrue(Order(5, 2));
            Assert.IsTrue(Order(3, target.Position));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockWatchFinishesTheLastStepBeforeBoarding()
    {
        var s = new Scenario();
        try
        {
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 1);
            var engine = EngineInField(s, 0, 30, 1);
            s.Advance(100, () => s.Map.HasSerf(engine.Position));
            var arriving = s.Game.GetSerfAtPosition(engine.Position);
            Assert.IsNotNull(arriving);
            Assert.IsTrue(arriving.SiegeTask?.Guard == true && arriving.Counter > 0);
            Assert.AreEqual(0, engine.Guards);
            var copy = ReloadGame(s.Game);
            try
            {
                var wagon = copy.Tribocks.Single();
                Assert.AreEqual(0, wagon.Guards);
                copy.SetSpeed(1);
                for (int i = 0; i < 400 && wagon.Guards == 0; i++) copy.Update();
                Assert.AreEqual(1, wagon.Guards);
                Assert.IsFalse(copy.Map.HasSerf(wagon.Position));
            }
            finally { copy.Close(); }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod]
    public void TribockWatchSortieBalance()
    {
        // Identical ranks and terrain. A reserve castle six fields away
        // must not make an actively defended engine impossible to defeat.
        for (int count = 1; count <= 4; ++count)
        {
            int burned = 0, contact = 0, end = 0;
            for (int trial = 0; trial < 24; ++trial)
            {
                var s = new Scenario();
                s.AddCastleGarrison(1);
                AddSiegeReserve(s, 2);
                var engine = EngineInField(s, 0, 31, 2);
                s.Advance(90, () => engine.Guards == 2);
                var tower = s.AddTower(38, 24, 6, owner: s.Invader);
                s.Map.SetOwner(tower.Position, 1);
                for (int zone = 0; zone < 4; ++zone) s.Invader.SetKnightOccupation(zone, 0x41);
                foreach (var knight in s.Game.Serfs)
                    if (knight.IsKnight) knight.SerfType = Serf.Type.Knight2;
                for (int i = 0; i < trial * 7; ++i) s.Game.RandomInt();
                uint start = s.Game.GameTime;
                Assert.IsTrue(engine.Attack(1, count));
                s.Advance(90, () => engine.Fighting);
                Assert.IsTrue(engine.Fighting);
                contact += (int)(s.Game.GameTime - start);
                s.Advance(250, () => engine.Burning || !engine.UnderAttack(1) && !engine.Fighting);
                if (engine.Burning) burned++;
                else Assert.IsFalse(engine.UnderAttack(1) || engine.Fighting, PartyStatus(s));
                end += (int)(s.Game.GameTime - start);
            }
            Console.WriteLine($"{count} attackers: {burned}/24 burnt, contact {contact / 24d:F1}s, end {end / 24d:F1}s");
            if (count == 4) Assert.IsTrue(burned >= 12);
        }
    }

    static Tribock EngineInField(Scenario s, uint owner, uint x, int guards)
    {
        var t = new Tribock(s.Game, 1, owner, s.Map.Position(x, 25)) { Phase = SiegePhase.Idle, GuardTarget = guards };
        s.Game.Tribocks.Add(t);
        return t;
    }

    static void AddSiegeReserve(Scenario s, int count, Building source = null)
    {
        source ??= s.Castle;
        for (int i = 0; i < count; ++i)
        {
            var k = s.Game.CreateSerf();
            k.Player = s.Defender.Index;
            k.Position = source.Position;
            k.StayIdleInStock(source.Inventory.Index);
            k.SerfType = Serf.Type.Knight2;
            source.Inventory.SerfIdleInStock(k);
            s.Game.AddKnight(k);
        }
    }

    static string PartyStatus(Scenario s) => string.Join(", ", s.Game.Serfs.Where(k => k.IsKnight)
        .Select(k => $"{k.Index} {k.SerfState} ({s.Map.PositionColumn(k.Position)},{s.Map.PositionRow(k.Position)})"));

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockSortieRequiresTheAttackersOwnBorder()
    {
        var s = new Scenario(coop: true);
        try
        {
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 3);
            var engine = EngineInField(s, s.Invader.Index, 48, 0);
            var map = s.Map;
            uint owner = s.Defender.Index;
            uint At(int dx) => map.PositionAdd(engine.Position,dx,0);
            Assert.IsTrue(map.Distance(s.Castle.Position,engine.Position) < 32);
            for(uint i=0;i<=264;i++)map.SetOwner(map.PositionAddSpirally(engine.Position,i),engine.Owner);
            map.SetOwner(At(-1),1); // partner's land does not open a second front
            map.SetOwner(At(-10),owner);
            Assert.IsFalse(engine.Attackable(owner));
            Assert.IsFalse(engine.CanPlanSortie(owner));
            Assert.AreEqual(0,engine.AvailableAttackers(owner));
            Assert.IsFalse(engine.EscortCandidates(owner, 1).Any());
            Assert.IsFalse(s.Game.SiegeOrder(s.Defender,9,engine.Index,1));
            Assert.IsFalse(engine.Attack(owner,1));
            Assert.IsFalse(s.Game.Serfs.Any(k=>k.SiegeTask!=null));
            map.SetOwner(At(-9),owner);
            Assert.IsTrue(engine.Attackable(owner));
            Assert.IsTrue(engine.AvailableAttackers(owner)>0);
            map.SetOwner(At(-9),engine.Owner);
            engine.Position=map.Position(1,25);
            foreach (int offset in new[] {-9,-1,0})
            {
                map.SetOwner(At(offset),owner);
                Assert.IsTrue(engine.Attackable(owner));
                map.DeleteOwner(At(offset));
                Assert.IsFalse(engine.Attackable(owner));
            }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockSortieReturnsIfTargetRetreatsBeyondTheFront()
    {
        var s = new Scenario();
        try
        {
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 2);
            var wagon=EngineInField(s,1,47,0);
            s.Map.SetOwner(s.Map.Position(38,25),0);
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender,9,wagon.Index,1));
            s.Advance(10);
            Assert.IsTrue(wagon.UnderAttack(0));
            wagon.Position=s.Map.MoveRight(wagon.Position);
            Assert.IsFalse(wagon.Attackable(0));
            Assert.IsFalse(wagon.CanPlanSortie(0));
            Assert.IsFalse(s.Game.SiegeOrder(s.Defender,9,wagon.Index,1));
            Assert.IsFalse(s.Game.SiegeOrder(s.Defender,14,wagon.Index,0));
            s.Advance(180,()=>!s.Game.Serfs.Any(k=>k.SiegeTask!=null));
            Assert.IsFalse(wagon.CanPlanSortie(0));
            Assert.IsFalse(wagon.Burning);
            Assert.IsFalse(s.Game.Serfs.Any(k=>k.SiegeTask!=null),PartyStatus(s));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void TribockWatchReservesMilitaryPostsForSorties(bool current)
    {
        var s = new Scenario();
        try
        {
            s.Game.RulesV63 = current;
            s.AddCastleGarrison(1);
            var hut = s.AddTower(30, 24, 3, Building.Type.Hut);
            var tower = s.AddTower(34, 24, 6);
            var fort = s.AddTower(38, 24, 12, Building.Type.Fortress);
            hut.ThreatLevel = Building.Interior;
            tower.ThreatLevel = Building.NearBorder;
            fort.ThreatLevel = Building.Front;
            for (int zone = 0; zone < 4; ++zone) s.Defender.SetKnightOccupation(zone, 0x41);
            foreach (var post in new[] { hut, tower, fort })
            {
                s.Map.SetOwner(post.Position, s.Defender.Index);
                Assert.IsTrue(s.Defender.AvailableAttackers(post) > 0);
            }
            foreach (var idle in s.Game.UnassignedKnights(s.Defender.Index).ToArray())
            {
                s.Castle.Inventory.CallInternal(idle);
                s.Game.DeleteSerf(idle);
            }
            var wagon = EngineInField(s, 0, 33, 2);
            wagon.UpdateWatch(false);
            Assert.AreEqual(current ? 0 : 2, s.Game.Serfs.Count(k => k.SiegeTask != null));
            if (!current) return;

            var stock = s.PlaceReady(28, 30, Building.Type.Stock);
            stock.Update(s.Game.Tick);
            AddSiegeReserve(s, 1, stock);
            AddSiegeReserve(s, 1);
            s.Advance(15, () => s.Game.Serfs.Count(k => k.SiegeTask != null) == 2);
            var guards = s.Game.Serfs.Where(k => k.SiegeTask != null).ToArray();
            CollectionAssert.AreEquivalent(new[] { stock.FlagIndex, s.Castle.FlagIndex },
                guards.Select(k => k.SiegeTask.Home).ToArray());
            Assert.AreEqual(0, wagon.Guards);
            s.Advance(120, () => wagon.Guards == 2);
            Assert.AreEqual(2, wagon.Guards, PartyStatus(s));
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 5, wagon.Index, 4));
            s.Advance(10);
            Assert.AreEqual(2, s.Game.Serfs.Count(k => k.SiegeTask != null));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockWatchGoesToTheWagonAndReturnsToStock()
    {
        var s = new Scenario();
        s.AddCastleGarrison(1);
        AddSiegeReserve(s, 6);
        var engine = EngineInField(s, 0, 31, 6);
        s.Advance(10);
        Assert.AreEqual(0, engine.Guards);
        var party = s.Game.Serfs.Where(k => k.SiegeTask != null).ToArray();
        Assert.AreEqual(6, party.Length, PartyStatus(s));
        s.Advance(120, () => engine.Guards == 6);
        Assert.AreEqual(6, engine.Guards, PartyStatus(s));
        Assert.AreEqual(1u, s.Defender.CastleKnights);
        Assert.IsFalse(s.Map.HasSerf(engine.Position));
        engine.GuardTarget = 1;
        s.Advance(2);
        Assert.AreEqual(1, engine.Guards);
        engine.ReleaseWatch();
        s.Game.Tribocks.Remove(engine);
        s.Advance(180, () => party.All(k => k.SerfState == Serf.State.IdleInStock));
        Assert.IsTrue(party.All(k => k.SerfState == Serf.State.IdleInStock && k.SiegeTask == null), PartyStatus(s));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void TribockWatchLastCastleCanInterceptOrReinforce(bool reinforce)
    {
        var s = new Scenario();
        s.AddCastleGarrison(1);
        AddSiegeReserve(s, 2);
        var engine = EngineInField(s, 1, 32, 0);
        Assert.IsFalse(engine.Attackable(1));
        Assert.IsTrue(engine.AvailableAttackers(0) >= 2);
        Assert.IsTrue(engine.Attack(0, reinforce ? 1 : 2, []));
        Assert.AreEqual(1u, s.Defender.CastleKnights);
        s.Advance(10);
        Assert.IsTrue(engine.UnderAttack(0));
        if (reinforce) Assert.IsTrue(engine.Attack(0, 1, []));
        else Assert.IsTrue(engine.StartRoute(s.Map.Position(36, 25)));
        s.Advance(110, () => engine.Burning);
        Assert.IsTrue(engine.Burning, PartyStatus(s));
        s.Advance(145);
        Assert.IsFalse(s.Game.Serfs.Any(k => k.SiegeTask != null), PartyStatus(s));
        Assert.AreEqual(1u, s.Defender.CastleKnights);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockCanFireWithTwoFreeOperatorsDuringDefence()
    {
        foreach (int count in new[] { 2, 3 })
        {
            var s = new Scenario();
            try
            {
                s.AddCastleGarrison(1);
                AddSiegeReserve(s, count);
                var enemy = s.AddTower(38, 24, 5, owner: s.Invader);
                s.Map.SetOwner(enemy.Position, 1);
                var engine = EngineInField(s, 0, 31, count);
                engine.Phase = SiegePhase.Ready;
                engine.Stones = 1;
                s.Advance(120, () => engine.Guards == count);
                Assert.IsTrue(engine.Attack(1, 1));
                s.Advance(90, () => engine.Fighting);
                Assert.IsTrue(engine.Fighting);
                Assert.AreEqual(count - 1, engine.Guards);
                Assert.IsFalse(engine.StartRoute(s.Map.Position(36, 25)));
                Assert.AreEqual(count == 3, s.Game.SiegeOrder(s.Defender, 3, engine.Index, enemy.Position));
                if (count == 2) continue;
                engine.Update(2700, false);
                engine.Update(24, false);
                Assert.AreEqual(0, engine.Stones);
                Assert.AreEqual(enemy.Position, s.Game.SiegeShots.Single().Target);
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockWatchDuelsUseActualKnights()
    {
        var s = new Scenario();
        s.AddCastleGarrison(1);
        AddSiegeReserve(s, 2);
        var enemy = s.AddTower(38, 24, 5, owner: s.Invader);
        s.Map.SetOwner(enemy.Position, 1);
        var engine = EngineInField(s, 0, 31, 2);
        s.Advance(90, () => engine.Guards == 2);
        Assert.AreEqual(2, engine.Guards, PartyStatus(s));
        Assert.IsTrue(engine.Attack(1, 1), $"Available {engine.AvailableAttackers(1)}");
        s.Advance(90, () => engine.Fighting);
        Assert.IsTrue(engine.Fighting, PartyStatus(s));
        Assert.AreEqual(1, engine.Guards);
        Assert.IsFalse(engine.StartRoute(s.Map.Position(36, 25)));
        s.Advance(140, () => engine.Burning || !engine.UnderAttack(1) && !engine.Fighting);
        Assert.IsTrue(engine.Burning || !engine.UnderAttack(1) && !engine.Fighting, PartyStatus(s));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockWatchOnlyCrossesOnFinishedBridge()
    {
        var s = new Scenario((map, tiles) =>
        {
            foreach (var pos in map.Geometry)
                if (map.PositionColumn(pos) is 28 or 29 or 52 or 53)
                    tiles[pos].TypeUp = tiles[pos].TypeDown = Map.Terrain.Water2;
        });
        s.AddCastleGarrison(1);
        AddSiegeReserve(s, 2);
        var engine = EngineInField(s, 1, 34, 0);
        Assert.AreEqual(0, engine.AvailableAttackers(0));
        uint start = s.Map.Position(28, 25);
        foreach (var p in s.Map.Geometry) s.Map.SetOwner(p, 0);
        Assert.IsTrue(s.Game.BuildFlag(start, s.Defender));
        var access = new Road();
        access.Start(s.Map.Position(25, 25));
        for (int i = 0; i < 3; i++) access.Extend(s.Map, Direction.Right);
        Assert.IsTrue(s.Game.BuildRoad(access, s.Defender));
        Assert.IsTrue(s.Game.BuildBridge(start, Direction.Right, s.Defender));
        Assert.AreEqual(0, engine.AvailableAttackers(0));
        s.Advance(350, () => s.Game.Bridges.Single().Finished);
        Assert.IsTrue(s.Game.Bridges.Single().Finished);
        Assert.IsTrue(engine.Attack(0, 1));
        s.Advance(100, () => s.Game.Serfs.Any(k => k.IsKnight && k.Deck != null));
        Assert.IsTrue(s.Game.Serfs.Any(k => k.IsKnight && k.Deck != null), PartyStatus(s));
        s.Advance(100, () => engine.Burning);
        Assert.IsTrue(engine.Burning, PartyStatus(s));
        s.Advance(150);
        Assert.IsFalse(s.Game.Serfs.Any(k => k.SiegeTask != null), PartyStatus(s));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockWatchRoundtripPreservesMarchAndDetachedReturns()
    {
        var s = new Scenario();
        s.AddCastleGarrison(1);
        AddSiegeReserve(s, 2);
        var engine = EngineInField(s, 0, 32, 2);
        s.Advance(15);
        engine.GuardTarget = 1;
        s.Advance(1);
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        engine.WriteWatch(writer);
        s.Game.WriteSiegeReturns(writer);
        var before = s.Game.Serfs.Where(k => k.SiegeTask != null).ToDictionary(k => k.Index, k => k.SiegeTask);
        Assert.AreEqual(2, before.Count);
        foreach (var k in s.Game.Serfs) k.SiegeTask = null;
        s.Game.Tribocks.Remove(engine);
        engine = EngineInField(s, 0, 32, 1);
        data.Position = 0;
        using var reader = new BinaryReader(data);
        engine.ReadWatch(reader);
        s.Game.ReadSiegeReturns(reader);
        foreach (var (id, order) in before)
        {
            var restored = s.Game.GetSerf(id).SiegeTask;
            Assert.AreEqual(order.Engine == null, restored.Engine == null);
            Assert.AreEqual(order.Home, restored.Home);
            Assert.IsTrue(order.Steps.SequenceEqual(restored.Steps));
        }
        s.Advance(80);
        Assert.AreEqual(1, engine.Guards, PartyStatus(s));
        Assert.AreEqual(1, s.Game.Serfs.Count(k => k.SiegeTask != null));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockWatchOnlyOneFireAttemptAndNoRollOnLostTarget()
    {
        var s = new Scenario();
        ArmCastle(s, 3);
        var engine = EngineInField(s, 1, 27, 0);
        s.Advance(2);
        var bow = s.Castle.Archers.Single(b => b.InEngineVolley);
        Assert.AreEqual(5, bow.Ammo);
        Assert.AreSame(engine, bow.EngineTarget);
        engine.Position = s.Map.Position(28, 25);
        s.Advance(1);
        Assert.AreEqual(engine.Position, bow.Target);
        engine.Position = s.Map.Position(29, 25);
        s.Advance(8);
        Assert.IsFalse(bow.InEngineVolley);
        Assert.IsFalse(engine.Burning);
        engine.Position = s.Map.Position(27, 25);
        s.Advance(40);
        Assert.AreEqual(17, s.Castle.Archers.Sum(b => b.Ammo));
        s.Advance(15);
        Assert.AreEqual(16, s.Castle.Archers.Sum(b => b.Ammo));
    }
}
