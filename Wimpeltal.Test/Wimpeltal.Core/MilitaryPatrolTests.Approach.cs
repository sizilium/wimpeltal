using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void MarchingKnightIsExposedOnlyAfterAnActualStep(bool modern)
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            ArmCastle(s, 1);
            game.RulesV56 = modern;
            game.RulesV64 = false;
            var guard = s.Castle.Archers.Single();
            var knight = s.AddAttacker(s.Castle, s.Map.Position(29, 25));
            game.SetSpeed(1);
            game.Update();
            Assert.AreEqual(4, s.Map.Distance(s.Castle.Position, knight.Position));
            Assert.IsFalse(guard.Drawing);
            s.Advance(7, () => s.Map.Distance(s.Castle.Position, knight.Position) == 3);
            Assert.AreEqual(3, s.Map.Distance(s.Castle.Position, knight.Position));
            Assert.AreEqual(modern, guard.Drawing);
            Assert.AreEqual(6, guard.Ammo);
            if (!modern)
            {
                s.Advance(8);
                Assert.AreEqual(6, guard.Ammo);
                Assert.IsTrue(knight.IsKnight);
                return;
            }
            Assert.IsFalse(guard.FireArrow);
            Assert.AreSame(knight, guard.Marcher);
            Assert.IsFalse(knight.DuelRunning);
            var restored = ReloadGame(game);
            try
            {
                restored.SetSpeed(1);
                for (int tick = 1; tick <= Bowman.ThirdImpact; ++tick)
                {
                    game.Update();
                    restored.Update();
                    if (tick == Bowman.SecondDraw)
                    {
                        restored.Close();
                        restored = ReloadGame(game);
                        restored.SetSpeed(1);
                    }
                    var saved = restored.GetBuilding(s.Castle.Index).Archers.Single();
                    Assert.AreEqual(tick < Bowman.ReleaseTick ? 6 : 5, guard.Ammo);
                    Assert.AreEqual(guard.Ammo, saved.Ammo);
                    Assert.AreEqual(guard.SalvoPair, saved.SalvoPair);
                    Assert.AreEqual(guard.VisualShotAge, saved.VisualShotAge);
                    Assert.AreEqual(guard.Marcher?.Index, saved.Marcher?.Index);
                    if (tick % Bowman.SecondDraw == Bowman.ReleaseTick)
                        Assert.AreEqual(Bowman.ReleaseTick, guard.VisualShotAge);
                    if (tick < Bowman.ThirdImpact)
                    {
                        Assert.IsTrue(knight.IsKnight);
                        Assert.AreEqual(0u, guard.State[7]);
                    }
                }
                Assert.AreEqual(1u, guard.State[7]);
                Assert.IsFalse(guard.PendingSalvo);
                Assert.AreEqual(knight.IsKnight, restored.GetSerf(knight.Index)?.IsKnight == true);
            }
            finally { restored.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CastleWatchFiresOnTheFifthFieldOnlyUnderTheNewRule()
    {
        var s = new Scenario();
        try
        {
            ArmCastle(s, 4);
            var guard = s.Castle.Archers[0];
            uint outer = s.Map.Position(29, 25);
            Assert.IsFalse(guard.CanShoot(s.Map.Position(30, 25)));
            s.Game.RulesV64 = false;
            Assert.IsFalse(guard.CanShoot(outer));
            s.Game.RulesV64 = true;
            Assert.IsTrue(guard.CanShoot(outer));
            var knight = s.AddAttacker(s.Castle, outer);
            s.Game.SetSpeed(1);
            s.Game.Update();
            Assert.AreSame(knight, guard.Marcher);
            Assert.IsTrue(guard.Drawing);
            Assert.AreEqual(4, s.Map.Distance(knight.Position, s.Castle.Position));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ABlockedLineOfSightEndsTheMarchVolley()
    {
        var s = new Scenario();
        try
        {
            ArmCastle(s, 1);
            var guard = s.Castle.Archers.Single();
            var knight = s.AddAttacker(s.Castle, s.Map.Position(28, 25));
            s.Advance(2, () => guard.PendingSalvo);
            Assert.AreSame(knight, guard.Marcher);
            Assert.AreEqual(5, guard.Ammo);
            s.Map.SetObject(s.Map.Position(26, 25), Map.Object.LargeBuilding, -1);
            Assert.IsFalse(guard.ClearShot(knight.Position));
            s.Game.Update();
            Assert.IsFalse(guard.InApproachVolley);
            Assert.AreEqual(0u, guard.State[7]);
            Assert.IsTrue(knight.IsKnight);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ASecondMarcherCannotDistractTheWatchDuringAGateDuel()
    {
        var s = new Scenario();
        try
        {
            ArmCastle(s, 2);
            var first = s.AddAttacker(s.Castle, s.Map.Position(26, 25));
            s.Advance(30, () => first.DuelRunning);
            Assert.IsTrue(first.DuelRunning);
            Assert.IsTrue(s.Castle.Archers.All(a => a.DuelInReach()));
            var second = s.AddAttacker(s.Castle, s.Map.Position(28, 25));
            s.Game.Update();
            Assert.AreEqual(s.Map.Position(27, 25), second.Position);
            Assert.IsTrue(first.DuelRunning);
            Assert.IsTrue(s.Castle.Archers.All(a => !a.InApproachVolley));
            Assert.IsTrue(s.Castle.Archers.Any(a => a.Target == first.Position && (a.Drawing || a.PendingSalvo)));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AGuardRemainsAvailableToAnswerAnArcherEscort()
    {
        var s = new Scenario();
        try
        {
            ArmCastle(s, 1);
            var origin = PrepareArcherAssault(s);
            var knight = s.AddAttacker(s.Castle, s.Map.Position(28, 25));
            origin.EscortAttack(knight, 0);
            var guard = s.Castle.Archers.Single();
            s.Game.Update();
            Assert.AreEqual(s.Map.Position(27, 25), knight.Position);
            Assert.IsTrue(origin.Archers.Single().Away);
            Assert.IsFalse(guard.InApproachVolley);
            Assert.AreEqual(6, guard.Ammo);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void MarchVolleyEndsWhenAnotherKnightEngagesTheTarget()
    {
        var s = new Scenario();
        try
        {
            ArmCastle(s, 1);
            var guard = s.Castle.Archers.Single();
            var target = s.AddAttacker(s.Castle, s.Map.Position(28, 25));
            s.Advance(2, () => guard.PendingSalvo);
            Assert.IsTrue(guard.PendingSalvo);
            Assert.AreEqual(5, guard.Ammo);
            s.AddAttacker(s.Castle, s.Map.MoveLeft(target.Position), wait: true, owner: s.Defender);
            s.Advance(8, () => !guard.PendingSalvo);
            Assert.AreNotEqual(Serf.State.KnightFreeWalking, target.SerfState);
            Assert.IsFalse(guard.PendingSalvo);
            Assert.AreEqual(0u, guard.State[7]);
            Assert.IsTrue(target.IsKnight);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(1, true)]
    [DataRow(3, true)]
    [DataRow(4, true)]
    public void MarchVolleyRarelyKillsBeforeTheGate(int guards, bool current)
    {
        var s = new Scenario();
        using var initial = new MemoryStream();
        uint id;
        try
        {
            ArmCastle(s, guards);
            id = s.AddAttacker(s.Castle, s.Map.Position(29, 25)).Index;
            GameSave.Write(initial, s.Game);
        }
        finally { s.Game.Close(); }
        int runs = int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_MARCH_RUNS"), out int n) ? n : 128;
        int losses = 0;
        for (int trial = 0; trial < runs; ++trial)
        {
            initial.Position = 0;
            var game = HeadlessGame.Load(initial);
            try
            {
                game.RulesV57 = current;
                game.RulesV64 = guards == 4;
                game.SetSpeed(10);
                for (int j = 0; j < trial * 17; ++j) game.RandomInt();
                var knight = game.GetSerf(id);
                var watch = game.GetBuilding(s.Castle.Index).Archers.ToArray();
                Assert.AreEqual(guards, watch.Length);
                for (int i = 0; i < 90 && watch[0].State[7] == 0 && knight.IsKnight; ++i)
                    game.Update();
                Assert.AreEqual(5, watch[0].Ammo);
                Assert.IsTrue(watch.Skip(1).All(guard => guard.Ammo == 6));
                Assert.IsFalse(knight.DuelRunning);
                if (knight.IsKnight) continue;
                Assert.IsNotNull(knight.ArrowFall);
                Assert.AreEqual(Serf.Type.Dead, knight.SerfType);
                ++losses;
                if (losses == 1)
                {
                    var duringFall = ReloadGame(game);
                    try
                    {
                        var loaded = duringFall.GetSerf(id);
                        Assert.IsNotNull(loaded.ArrowFall);
                        Assert.IsTrue((knight.ArrowFall.Value - loaded.ArrowFall.Value).Length() < .004f);
                        Assert.AreEqual(knight.Counter, loaded.Counter);
                        Assert.AreEqual(knight.BowAssaultTarget?.Index, loaded.BowAssaultTarget?.Index);
                    }
                    finally { duringFall.Close(); }
                }
                if (current && guards == 1 && losses == 1 && Environment.GetEnvironmentVariable("WIMPELTAL_MARCH_SAVE") is { } path)
                {
                    initial.Position = 0;
                    var preview = HeadlessGame.Load(initial);
                    try
                    {
                        for (int j = 0; j < trial * 17; ++j) preview.RandomInt();
                        Assert.IsTrue(GameStore.Instance.Save(path, preview));
                        var check = HeadlessGame.Load(path);
                        try
                        {
                            check.SetSpeed(GameState.DEFAULT_GAME_SPEED);
                            for (int i = 0; i < 450 && check.GetSerf(id).IsKnight; ++i) check.Update();
                            Assert.IsNotNull(check.GetSerf(id).ArrowFall);
                        }
                        finally { check.Close(); }
                    }
                    finally { preview.Close(); }
                }
                uint tile = knight.Position;
                for (int i = 0; i < 100; ++i) game.Update();
                Assert.AreNotEqual(id, game.Map.GetSerfIndex(tile));
            }
            finally { game.Close(); }
        }
        Console.WriteLine($"Killed on approach: {losses}/{runs} ({guards} guards, rule {(guards == 4 ? 64 : current ? 57 : 56)})");
        Assert.IsTrue(losses > 0 && losses * 4 < runs);
    }
}
