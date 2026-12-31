using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    // One knight on the castle flag marches out over the very tile where
    // another waits to come home. Before rule 60 neither could ever move.
    [TestMethod]
    public void SiegeKnightsTradePlacesAtTheCastleFlag()
    {
        foreach (bool current in new[] { true, false })
        {
            var s = new Scenario();
            try
            {
                s.Game.RulesV60 = current;
                var t = EngineInField(s, 0, 36, 1);
                uint gate = s.Map.MoveDownRight(s.Castle.Position);
                uint beside = SiegeOrder.Route(s.Map, 0, gate, t.Position).Peek() is var d ? s.Map.Move(gate, d) : 0;
                // One narrow way in and out, so nobody can walk around the other.
                foreach (var side in DirectionCycleCW.CreateDefault())
                    if (s.Map.Move(gate, side) is var tile && tile != beside && tile != s.Castle.Position)
                        s.Map.SetObject(tile, Map.Object.Stone0, -1);
                Serf Knight(uint tile, Tribock engine)
                {
                    var k = s.Game.CreateSerf();
                    k.Player = 0;
                    k.SerfType = Serf.Type.Knight2;
                    s.Game.AddKnight(k);
                    k.SiegeTask = new SiegeOrder(k, engine, s.Castle.FlagIndex);
                    engine?.Attach(k.SiegeTask);
                    typeof(Serf).GetMethod("StepOffEngine", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(k, [tile]);
                    return k;
                }
                var home = Knight(beside, null);
                var guard = Knight(gate, t);
                s.Advance(120, () => home.SerfState == Serf.State.IdleInStock && guard.SiegeTask?.Aboard == true);
                Assert.AreEqual(current, home.SerfState == Serf.State.IdleInStock, PartyStatus(s));
                Assert.AreEqual(current, guard.SiegeTask?.Aboard == true, PartyStatus(s));
            }
            finally { s.Game.Close(); }
        }
    }

    // Two engines side by side: each attacker stands on the tile of the
    // engine the other one came for. Before rule 60 both stood there for good.
    [TestMethod]
    public void AttackersOfNeighbouringEnginesTradePlaces()
    {
        foreach (bool current in new[] { true, false })
        {
            var s = new Scenario();
            try
            {
                s.Game.RulesV60 = current;
                AddSiegeReserve(s, 6);
                var engines = new[] { 34u, 35u }.Select((x, i) =>
                {
                    var t = new Tribock(s.Game, (uint)i + 1, 0, s.Map.Position(x, 25)) { Phase = SiegePhase.Idle, GuardTarget = 2 };
                    s.Game.Tribocks.Add(t);
                    return t;
                }).ToArray();
                s.Advance(300, () => engines.All(t => t.Guards == 2));
                Assert.IsTrue(engines.All(t => t.Guards == 2), PartyStatus(s));
                s.Map.SetOwner(s.Map.Position(38, 25), 1); // the attackers' border
                for (int i = 0; i < 2; ++i)
                {
                    var k = s.Game.CreateSerf();
                    k.Player = 1;
                    k.SerfType = Serf.Type.Knight2;
                    s.Game.AddKnight(k);
                    k.SiegeTask = new SiegeOrder(k, engines[i], 0) { Goal = engines[i].Position };
                    engines[i].Attach(k.SiegeTask);
                    typeof(Serf).GetMethod("StepOffEngine", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(k, [engines[1 - i].Position]);
                }
                bool Duel() => engines.Any(t => t.Fighting);
                s.Advance(60, Duel);
                Assert.AreEqual(current, Duel(), PartyStatus(s));
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod]
    public void WagonBurnsWhereItWasSetAlight()
    {
        foreach (int elapsed in new[] { 120, 260, 520, 700 })
        {
            var s = new Scenario();
            try
            {
                var t = EngineInField(s, 0, 30, 0);
                Assert.IsTrue(t.StartRoute(s.Map.Position(37, 25)));
                t.Update(elapsed, false);
                Assert.AreEqual(SiegePhase.Moving, t.Phase);
                Vector2 At(bool flat)
                {
                    int x = s.Map.DistanceX(s.Map.Position(30, 25), t.Position), y = s.Map.DistanceY(s.Map.Position(30, 25), t.Position);
                    int rise = flat ? 0 : (int)s.Map.GetHeight(s.Map.Position(30, 25)) - (int)s.Map.GetHeight(t.Position);
                    return new Vector2(32 * x - 16 * y, 20 * y + 4 * rise) + t.DrivePose(flat).Offset;
                }
                var (before, ground, pose) = (At(false), At(true), t.DrivePose());
                t.Ignite(1);
                Assert.IsTrue(Vector2.Distance(before, At(false)) < .01f, $"{elapsed}: {before} {At(false)}");
                Assert.IsTrue(Vector2.Distance(ground, At(true)) < .01f);
                Assert.AreEqual(pose.Bearing, t.DrivePose().Bearing);
                Assert.AreEqual(pose.WheelAngle, t.DrivePose().WheelAngle);
            }
            finally { s.Game.Close(); }
        }
    }

    static int StonesOf(Scenario s) => (int)s.Castle.Inventory.GetCountOf(Resource.Type.Stone) +
        s.Game.Tribocks.Sum(t => t.Stones + (t.WaitingLoad?.Stones ?? 0)) + s.Game.Depots.Sum(d => d.Stones) +
        s.Game.Serfs.Count(w => w.StoneRun?.Loaded == true);

    [TestMethod]
    public void PullingDownAStoneFlagKeepsItsStones()
    {
        foreach (bool current in new[] { true, false })
        {
            var (s, wagon, depot) = StoneRunScene();
            try
            {
                s.Game.RulesV60 = current;
                int before = StonesOf(s), waiting = depot.Stones;
                Assert.IsTrue(waiting > 0);
                Assert.IsTrue(s.Game.DemolishRoad(s.Map.Position(27, 25), s.Defender));
                Assert.IsTrue(s.Game.DemolishFlag(depot.Position, s.Defender));
                s.Advance(600);
                Assert.AreEqual(current ? before : before - waiting, StonesOf(s));
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod]
    public void AStonePorterLostInThisTickDoesNotBreakTheSave()
    {
        var (s, wagon, _) = StoneRunScene();
        try
        {
            s.Advance(100, () => s.Game.Serfs.Any(w => w.StoneRun?.Loaded == true));
            s.Game.DeleteSerf(s.Game.Serfs.Single(w => w.StoneRun?.Loaded == true));
            ReloadGame(s.Game).Close();
        }
        finally { s.Game.Close(); }
    }

    [TestMethod]
    public void AiGivesUpEnginesThatCanNeverFight()
    {
        foreach (bool closed in new[] { true, false })
        {
            var s = new Scenario();
            try
            {
                s.AddTower(44, 25, 1, owner: s.Invader);
                var t = EngineInField(s, 0, 30, 0);
                if (closed)
                    foreach (var side in DirectionCycleCW.CreateDefault())
                        s.Map.SetObject(s.Map.Move(t.Position, side), Map.Object.Stone0, -1);
                Assert.AreEqual(closed, s.Game.WalledIn(t));
                s.Advance(1200, () => s.Game.GameTime >= 600 && s.Game.GameTime % 300 == 0);
                s.Game.GiveUpUselessEngines(s.Defender, [t]);
                Assert.AreEqual(closed ? 0 : 1, s.Game.Tribocks.Count);
            }
            finally { s.Game.Close(); }
        }
    }

    // The store always had stone, but its two-slot exit was always full.
    [TestMethod]
    public void ABusyStoreStillSendsTheFirstStones()
    {
        var seed = new global::Wimpeltal.Random("1234567812345678");
        var game = new GameInfo(seed, 4, [PlayerInfo.Create(0, PlayerFace.KingRolph, 30, 30),
            PlayerInfo.Create(1, PlayerFace.HomenDoublehorn, 30, 30)])
            { CustomTribock = true, Rivers = (RiverAmount)1 }.Instantiate(null, null, seed);
        try
        {
            game.SetSpeed(10);
            var asked = new System.Collections.Generic.Dictionary<uint, uint>();
            uint longest = 0;
            while (game.GameTime < 5400 && game.WinningPlayer < 0)
            {
                game.Update();
                foreach (var t in game.Tribocks)
                {
                    if (t.Built && !t.Burning && t.Stones == 0 && t.LoadFlag < game.Map.TileCount) asked.TryAdd(t.Index, game.GameTime);
                    else asked.Remove(t.Index);
                    if (asked.TryGetValue(t.Index, out uint since)) longest = Math.Max(longest, game.GameTime - since);
                }
            }
            Assert.IsTrue(longest < 900, $"{longest} seconds without a stone");
        }
        finally { game.Close(); }
    }
}
