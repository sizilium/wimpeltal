using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    // A real garrison and a real attack order. Hold the knight outside the
    // gate so a duel cannot decide the outcome of the bowmen's engagement.
    static (Scenario Scene, Building Target, Serf Knight) FireScene(int attackers)
    {
        var s = new Scenario();
        ArmCastle(s, attackers);
        var target = PrepareArcherAssault(s);
        var knight = s.AddAttacker(target, s.Map.Position(30, 25), true, s.Defender);
        for (int i = 0; i < attackers; ++i)
        {
            var bow = s.Castle.Archers[i];
            uint p = i == 2 ? s.Map.Position(32, 28) : s.Map.Position((uint)(28 + i), (uint)(24 + i));
            bow.Restore(new SaveReaderTextValue($"{p},{p},0,0,0,0,{knight.Index},0,6,0,0"));
        }
        return (s, target, knight);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FireVolleyGroup()
    {
        var (s, target, knight) = FireScene(3);
        var guard = target.Archers.Single();
        var bows = s.Castle.Archers.ToArray();
        s.Advance(2, () => guard.Drawing);
        Assert.IsFalse(knight.DuelRunning);
        Assert.IsTrue(guard.Drawing);
        Assert.IsTrue(bows.All(b => b.Drawing && b.FireArrow && b.Target == target.Position),
            string.Join(", ", bows.Select(b => $"{b.Position} leader {b.State[6]} distance {s.Map.Distance(b.Position, target.Position)} clear {b.ClearShot(target.Position)} draw {b.DrawingFor}")));
        Assert.AreEqual(1, bows.Count(b => b.FirePartner == guard));
        Assert.AreEqual(guard, guard.FirePartner.FirePartner);
        if (Environment.GetEnvironmentVariable("WIMPELTAL_FIRE_GROUP") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
        s.Game.SetSpeed(1);
        var copy = ReloadGame(s.Game);
        copy.SetSpeed(1);
        for (int tick = 1; tick < Bowman.ThirdImpact; ++tick)
        {
            s.Game.Update();
            copy.Update();
            if (tick == Bowman.SecondDraw)
            {
                copy.Close();
                copy = ReloadGame(s.Game);
                copy.SetSpeed(1);
            }
            foreach (var bow in bows.Append(guard))
            {
                Assert.AreEqual(tick < Bowman.ReleaseTick ? 6 : 5, bow.Ammo);
                Assert.AreEqual(0u, bow.State[7]);
                if (tick % Bowman.SecondDraw == Bowman.ReleaseTick)
                    Assert.AreEqual(Bowman.ReleaseTick, bow.VisualShotAge);
            }
            Assert.IsTrue(target.FireReady);
            Assert.AreEqual(3, s.Castle.ArcherCount);
            Assert.IsFalse(knight.DuelRunning);
            var restored = copy.GetBuilding(target.Index).Archers.Single();
            Assert.AreEqual(guard.VisualShotAge, restored.VisualShotAge);
            Assert.AreEqual(guard.SalvoPair, restored.SalvoPair);
            Assert.IsNotNull(restored.FirePartner);
        }
        for (int i = 0; i < 500; ++i)
        {
            s.Game.Update();
            copy.Update();
        }
        var savedHome = copy.GetBuilding(s.Castle.Index);
        Assert.AreEqual(s.Castle.ArcherCount, savedHome.ArcherCount);
        Assert.AreEqual(target.BowBurnSeconds, copy.GetBuilding(target.Index).BowBurnSeconds);
        for (int i = 0; i < savedHome.ArcherCount; ++i)
            CollectionAssert.AreEqual(s.Castle.Archers[i].State, savedHome.Archers[i].State);
        copy.Close();
        s.Game.Close();
    }

    [TestMethod]
    public void FireVolleyWaitsForArrivalInRange()
    {
        var (s, target, knight) = FireScene(1);
        var bow = s.Castle.Archers.Single();
        uint far = s.Map.Position(27, 24), near = s.Map.Position(28, 24);
        Assert.AreEqual(5, s.Map.Distance(far, target.Position));
        Assert.AreEqual(4, s.Map.Distance(near, target.Position));
        foreach (var (position, previous) in new[] { (far, far), (near, far), (near, near) })
        {
            bow.Restore(new SaveReaderTextValue($"{position},{previous},0,0,{s.Game.SimulationTicks},0,{knight.Index},0,6,0,0"));
            Assert.IsTrue(bow.Advance());
            Assert.AreEqual(previous == near, bow.InFireExchange);
            Assert.AreEqual(bow.InFireExchange, target.Archers.Single().InFireExchange);
            Assert.AreEqual(6, bow.Ammo);
        }
        s.Game.Close();
    }

    [TestMethod]
    [DataRow((int)Building.Type.Hut, 25, 9)]
    [DataRow((int)Building.Type.Tower, 24, 8)]
    [DataRow((int)Building.Type.Fortress, 12, 4)]
    [DataRow((int)Building.Type.Castle, 8, 3, false)]
    [DataRow((int)Building.Type.Castle, 4, 1, true)]
    public void FireVolleyBattlementsProtectTheGallery(int building, int first, int later, bool current = true)
    {
        var type = (Building.Type)building;
        foreach (bool legacy in new[] { false, true })
        foreach (bool fresh in new[] { false, true })
        {
            var s = new Scenario();
            try
            {
                s.Game.RulesV58 = !legacy;
                s.Game.RulesV64 = current && !legacy;
                var post = type == Building.Type.Castle ? s.Castle : s.AddTower(30, 24, 1, type, guards: 1);
                if (post == s.Castle) ArmCastle(s, 1);
                else
                {
                    s.LinkToCastle(post);
                    s.Castle.Inventory.SetCountOf(Resource.Type.Plank, 28);
                    s.Castle.Inventory.SetCountOf(Resource.Type.Stone, 16);
                    Assert.IsTrue(post.TryBuildBowTower());
                    s.Advance(900, () => post.BowCapacity > 0);
                }
                Assert.IsTrue(post.FireReady);
                int limit = legacy ? (fresh ? 17695 : 6554) : ((fresh ? first : later) * 65536 + 50) / 100;
                post.TryIgniteGallery((ushort)limit, fresh);
                Assert.IsTrue(post.FireReady);
                post.TryIgniteGallery((ushort)(limit - 1), fresh);
                Assert.IsFalse(post.FireReady);
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod]
    public void FireVolleySimultaneousHits()
    {
        var (s, target, _) = FireScene(3);
        var guard = target.Archers.Single();
        var bows = s.Castle.Archers.Append(guard).ToArray();
        s.Game.SetSpeed(1);
        s.Advance(10, () => guard.ShotAge == Bowman.ThirdImpact - 1);
        Assert.AreEqual(Bowman.ThirdImpact - 1, guard.ShotAge);
        // Another volley has just ignited the gallery this tick. Arrows
        // already in flight must still hit, including the guard's reply.
        target.TryIgniteGallery(0, fresh: true);
        Assert.IsFalse(target.FireReady);
        s.Game.Update();
        foreach (var bow in bows) Assert.AreEqual(1u, bow.State[7]);
        s.Game.Close();
    }

    [TestMethod]
    [DataRow(55), DataRow(56)]
    public void FireVolleyOnline(int rules)
    {
        OnlineMatch Match(int seat) => OnlineMatch.Create(seat, Scenario.Seed, null, null, ruleset: rules);
        var host = Match(0);
        var guest = Match(1);
        var game = host.Game;
        try
        {
            Assert.IsTrue(host.Apply(0, [1, host.Sites[0]]));
            Assert.IsTrue(host.Apply(1, [1, host.Sites[1]]));
            host.Advance(2500);
            var source = game.GetBuildingAtPosition(host.Sites[0]);
            var tower = game.GetBuildingAtPosition(host.Sites[1]);
            Assert.IsTrue(source.TryBuildBowTower());
            Assert.IsTrue(tower.TryBuildBowTower());
            host.Advance(12000);
            Assert.IsTrue(source.AddArcher());
            Assert.IsTrue(tower.AddArcher());
            var bow = source.Archers.Single();
            var knight = game.CreateSerf();
            knight.Player = source.Player;
            knight.SerfType = Serf.Type.Knight0;
            knight.Position = source.Position;
            game.AddKnight(knight);
            knight.SendOffToFight(game.Map.DistanceX(source.Position, tower.Position),
                game.Map.DistanceY(source.Position, tower.Position), tower);
            var p = Enumerable.Range(7, 30).Select(i => game.Map.PositionAddSpirally(tower.Position, (uint)i))
                .First(tile => Serf.CanPatrolStand(game.Map, tile) && tower.Archers.Single().ClearShot(tile));
            bow.Restore(new SaveReaderTextValue($"{p},{p},0,0,0,0,{knight.Index},0,6,0,0"));
            Assert.IsTrue(bow.Advance());
            Assert.AreEqual(rules == 56, bow.InFireExchange);
            host.Advance(35);
            Assert.AreEqual(rules == 56 ? 5 : 6, bow.Ammo);
            var snapshot = MatchSnapshot.Write(host);
            Assert.IsTrue(MatchSnapshot.Restore(guest, snapshot));
            var copy = guest.Game.GetBuilding(source.Index).Archers.Single();
            Assert.AreEqual(bow.SalvoPair, copy.SalvoPair);
            Assert.AreEqual(rules == 56, copy.FirePartner != null);
            CollectionAssert.AreEqual(snapshot, MatchSnapshot.Write(guest));
            host.Advance(510);
            guest.Advance(510);
            Assert.AreEqual(host.Checksum(), guest.Checksum());
            Assert.AreEqual(bow.State[7], copy.State[7]);
            Assert.AreEqual(rules == 56, copy.State[7] > 0);
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod]
    [DataRow(false), DataRow(true)]
    public void FireVolleyRecall(bool afterRelease)
    {
        var (s, target, _) = FireScene(1);
        var bow = s.Castle.Archers.Single();
        var guard = target.Archers.Single();
        s.Advance(2, () => guard.Drawing);
        Assert.IsTrue(guard.Drawing);
        if (afterRelease) s.Advance(2, () => bow.PendingSalvo);
        Assert.IsTrue(s.Castle.TryRecallArchers());
        s.Advance(8);
        Assert.IsFalse(bow.PendingSalvo || guard.PendingSalvo || bow.Drawing || guard.Drawing);
        Assert.AreEqual(afterRelease ? 5 : 6, bow.Ammo);
        Assert.AreEqual(bow.Ammo, guard.Ammo);
        Assert.AreEqual(0u, bow.State[7]);
        Assert.AreEqual(0u, guard.State[7]);
        Assert.AreEqual(0, target.BowBurnSeconds);
        Assert.IsTrue(target.FireReady);
        s.Game.Close();
    }

    [TestMethod]
    [DataRow(1), DataRow(2), DataRow(3)]
    public void FireVolleyMarch(int count)
    {
        var s = new Scenario();
        s.Defender.SetKnightOccupations(0x44, 0x44, 0x44);
        var posts = new[] { s.AddTower(28, 24, 2), s.AddTower(32, 24, 2), s.AddTower(36, 24, 2) };
        var target = s.AddTower(42, 24, 1);
        var before = s.Castle;
        s.Castle.Inventory.SetCountOf(Resource.Type.Plank, 30);
        s.Castle.Inventory.SetCountOf(Resource.Type.Stone, 18);
        foreach (var post in posts.Append(target))
        {
            s.LinkBuildings(before, post);
            before = post;
            Assert.IsTrue(post.TryBuildBowTower());
            s.Advance(1300, () => post.BowCapacity > 0);
            Assert.IsTrue(post.AddArcher(), $"post {post.Index}");
            s.Map.SetOwner(post.Position, s.Defender.Index);
        }
        target.Player = s.Invader.Index;
        target.ThreatLevel = Building.Front;
        s.Map.SetOwner(target.Position, s.Invader.Index);
        Assert.IsTrue(target.AddArcher());
        for (var id = target.FirstKnight; id != 0;)
        {
            var guard = s.Game.GetSerf(id);
            s.Game.RemoveKnight(guard);
            guard.SerfType = Serf.Type.Knight4;
            s.Defender.DecreaseSerfCount(guard.SerfType);
            guard.Player = s.Invader.Index;
            s.Invader.IncreaseSerfCount(guard.SerfType);
            s.Game.AddKnight(guard);
            id = guard.NextKnight;
        }
        s.Defender.SetKnightOccupations(0x41, 0x41, 0x41);
        Assert.IsTrue(s.Defender.PrepareAttack(target.Position, 6));
        var selected = s.Defender.EscortPlan().Select(e => e.Id).ToArray();
        Assert.AreEqual(3, selected.Length, string.Join(",", posts.Select(p => p.KnightCount)));
        s.Defender.StartAttack(selected.Take(count).ToArray());
        var escort = posts.SelectMany(p => p.Archers).Where(b => b.Away).ToArray();
        Assert.AreEqual(count, escort.Length);
        s.Game.SetSpeed(GameState.DEFAULT_GAME_SPEED);
        s.Advance(120, () => escort.Any(b => b.FireArrow && b.Drawing));
        Assert.IsFalse(s.Game.Serfs.Any(k => k.DuelRunning));
        Assert.IsTrue(escort.Any(b => b.FireArrow && b.Drawing));
        using var initial = new MemoryStream();
        GameSave.Write(initial, s.Game);
        s.Game.Close();
        int runs = int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_FIRE_MARCH"), out int n) ? n : 4;
        int burned = 0, lost = 0, attempts = 0;
        for (int trial = 0; trial < runs; ++trial)
        {
            initial.Position = 0;
            var game = HeadlessGame.Load(initial);
            game.SetSpeed(GameState.DEFAULT_GAME_SPEED);
            var tower = game.GetBuilding(target.Index);
            var bows = posts.Select(p => game.GetBuilding(p.Index).AllArchers.Single()).ToArray();
            for (int j = 0; j < trial * 17; ++j) game.RandomInt();
            uint end = game.GameTime + 145;
            game.ArcherFell += _ => lost++;
            while (game.GameTime < end && tower.BowBurnSeconds == 0 && tower.Player == s.Invader.Index)
                game.Update();
            if (tower.BowBurnSeconds > 0) burned++;
            attempts += bows.Sum(b => (int)b.State[7]);
            game.Close();
        }
        Console.WriteLine($"{count} vs 1 on march: burned {burned}/{runs}, lost {lost}, salvos {attempts}");
        if (count == 3 && runs >= 256) Assert.IsTrue(2 * burned >= runs);
    }

    [TestMethod]
    public void FireVolleyBalance()
    {
        int runs = int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_FIRE_RUNS"), out int n) ? n : 8;
        for (int count = 1; count <= 3; ++count)
        {
            var (s, target, _) = FireScene(count);
            using var initial = new MemoryStream();
            GameSave.Write(initial, s.Game);
            s.Game.Close();
            int burned = 0, losses = 0, repeated = 0;
            for (int trial = 0; trial < runs; ++trial)
            {
                initial.Position = 0;
                var game = HeadlessGame.Load(initial);
                game.SetSpeed(10);
                var post = game.GetBuilding(target.Index);
                var home = game.GetBuilding(s.Castle.Index);
                var guard = post.Archers.Single();
                for (int j = 0; j < trial * 17; ++j) game.RandomInt();
                uint end = game.GameTime + 55;
                while (game.GameTime < end && post.BowBurnSeconds == 0)
                    game.Update();
                if (post.BowBurnSeconds > 0) burned++;
                if (guard.Ammo < 5) repeated++;
                losses += count - home.ArcherCount;
                game.Close();
            }
            Console.WriteLine($"{count} vs 1: burned {burned}/{runs}, attackers lost {losses}/{runs * count}, repeated {repeated}");
            Assert.IsTrue(repeated > 0);
            if (runs >= 256)
            {
                if (count == 1) Assert.IsTrue(burned < losses);
                if (count == 3) Assert.IsTrue(2 * burned >= runs);
            }
        }
    }
}
