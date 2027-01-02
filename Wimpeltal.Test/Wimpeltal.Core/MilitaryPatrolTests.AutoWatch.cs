using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// The wagon looks after its own watch (rule 73, TribockAutoWatch.cs).
public partial class MilitaryPatrolTests
{
    // A castle with idle knights and a wagon six tiles away. Nobody else owns land.
    static (Scenario, Tribock) WatchScene(int knights, uint x = 31)
    {
        var s = new Scenario();
        // Nobody is trained while the test counts heads.
        foreach (var arm in new[] { Resource.Type.Sword, Resource.Type.Shield }) s.Castle.Inventory.SetCountOf(arm, 0);
        s.AddCastleGarrison(1);
        foreach (var idle in s.Game.UnassignedKnights(0).ToArray())
        {
            s.Castle.Inventory.CallInternal(idle);
            s.Game.DeleteSerf(idle);
        }
        AddSiegeReserve(s, knights);
        var wagon = EngineInField(s, 0, x, 2);
        wagon.SetAutoWatch(true);
        return (s, wagon);
    }

    static Building EnemyPost(Scenario s, uint x, uint y, Building.Type type, int knights, Serf.Type rank = Serf.Type.Knight2, uint land = 0)
    {
        var post = s.AddTower(x, y, knights, type, s.Invader);
        for (uint i = 0; i <= land; ++i) s.Map.SetOwner(s.Map.PositionAddSpirally(post.Position, i), s.Invader.Index);
        for (int zone = 0; zone < 4; ++zone) s.Invader.SetKnightOccupation(zone, 0x41);
        for (uint id = post.FirstKnight; id != 0; id = s.Game.GetSerf(id).NextKnight) s.Game.GetSerf(id).SerfType = rank;
        return post;
    }

    static int AtHome(Scenario s) => s.Game.GetFreeKnightCount(s.Defender);
    static int Called(Tribock wagon) => wagon.Party.Count(o => o.Guard);

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchBelongsToNewWagonsOfPeople()
    {
        foreach (bool current in new[] { true, false })
        foreach (bool ai in new[] { false, true })
        {
            var s = new Scenario();
            try
            {
                s.Game.RulesV73 = current;
                s.PlaceReady(24, 30, Building.Type.Fortress);
                uint yard = s.Map.Geometry.First(p => s.Game.CanBuildTribock(s.Defender, p));
                if (ai) s.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
                if (ai && !s.Game.CanBuildTribock(s.Defender, yard)) continue;
                Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 0, yard, 0));
                var wagon = s.Game.Tribocks.Single();
                Assert.AreEqual(current && !ai, wagon.AutoWatch);
                Assert.AreEqual(2, wagon.GuardTarget);
                Assert.AreEqual(current, s.Game.SiegeOrder(s.Defender, 20, wagon.Index, 1));
                Assert.AreEqual(current, wagon.AutoWatch);
                Assert.IsFalse(s.Game.SiegeOrder(s.Defender, 20, wagon.Index, 2));
                Assert.IsFalse(s.Game.SiegeOrder(s.Invader, 20, wagon.Index, 0));
                // The player's own number ends it. Switched off, the last number stays.
                Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 5, wagon.Index, 4));
                Assert.IsFalse(wagon.AutoWatch);
                Assert.AreEqual(4, wagon.GuardTarget);
                Assert.AreEqual(current, s.Game.SiegeOrder(s.Defender, 20, wagon.Index, 1));
                Assert.AreEqual(current, s.Game.SiegeOrder(s.Defender, 20, wagon.Index, 0));
                Assert.IsFalse(wagon.AutoWatch);
                Assert.AreEqual(4, wagon.GuardTarget);
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchGrowsNearEnemiesAndShrinksAfterALongCalm()
    {
        var (s, wagon) = WatchScene(9);
        try
        {
            s.Advance(150, () => wagon.Guards == 2);
            s.Advance(60);
            Assert.AreEqual((2, 2), (wagon.GuardTarget, Called(wagon)), PartyStatus(s));

            int rank = 0;
            foreach (var knight in s.Game.UnassignedKnights(0).ToArray()) knight.SerfType = (Serf.Type)((int)Serf.Type.Knight0 + rank++ % 5);
            var hut = EnemyPost(s, 39, 25, Building.Type.Hut, 1);
            s.Advance(2);
            Assert.AreEqual(4, wagon.GuardTarget);
            var tower = EnemyPost(s, 38, 30, Building.Type.Tower, 1);
            s.Advance(200, () => wagon.Guards == 6);
            Assert.AreEqual((6, 6), (wagon.GuardTarget, wagon.Guards), PartyStatus(s));
            // The strongest came first.
            CollectionAssert.AreEquivalent(new[] { 4, 3, 2, 1 }, wagon.Party.Skip(2).Select(o => (int)o.Knight.SerfType - (int)Serf.Type.Knight0).ToArray());

            // A short break changes nothing.
            void Land(uint owner)
            {
                foreach (var post in new[] { hut, tower })
                    if (owner == 9) s.Map.DeleteOwner(post.Position);
                    else s.Map.SetOwner(post.Position, owner);
            }
            Land(9);
            s.Advance(60);
            Assert.AreEqual(6, wagon.GuardTarget);
            Land(1);
            s.Advance(60);
            Land(9);
            uint calm = s.Game.GameTime;
            s.Advance(200, () => wagon.GuardTarget == 2);
            Assert.AreEqual(2, wagon.GuardTarget);
            Assert.IsTrue(s.Game.GameTime - calm >= 85, $"after {s.Game.GameTime - calm}s");
            var left = wagon.Party.Where(o => o.Guard).Select(o => (int)o.Knight.SerfType - (int)Serf.Type.Knight0).ToArray();
            CollectionAssert.AreEquivalent(new[] { 4, 3 }, left);
            s.Advance(180, () => AtHome(s) == 7);
            Assert.AreEqual(7, AtHome(s), PartyStatus(s));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchReplacesFallenGuards()
    {
        var (s, wagon) = WatchScene(12);
        try
        {
            EnemyPost(s, 39, 25, Building.Type.Hut, 1);
            s.Advance(200, () => wagon.Guards == 4);
            Assert.AreEqual(4, wagon.Guards);
            var fallen = wagon.Party[^1].Knight;
            wagon.Detach(wagon.Party[^1]);
            fallen.SiegeTask = null;
            fallen.SerfType = Serf.Type.Dead;
            s.Game.DeleteSerf(fallen);
            Assert.AreEqual(3, wagon.Guards);
            s.Advance(150, () => wagon.Guards == 4);
            Assert.AreEqual(4, wagon.Guards, PartyStatus(s));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchAnswersTheStrengthOfASortie()
    {
        foreach (var (count, rank, expected) in new[] { (1, Serf.Type.Knight0, 3), (3, Serf.Type.Knight2, 4), (6, Serf.Type.Knight4, 6) })
        {
            var (s, wagon) = WatchScene(12);
            try
            {
                // The post stands beyond the twelve tiles, only its land comes near.
                EnemyPost(s, 47, 25, Building.Type.Fortress, 9, rank);
                s.Map.SetOwner(s.Map.Position(39, 25), 1);
                s.Advance(150, () => wagon.Guards == 3);
                Assert.AreEqual((3, 3), (wagon.GuardTarget, wagon.Guards));
                Assert.IsTrue(wagon.Attack(1, count));
                s.Advance(1);
                Assert.AreEqual(expected, wagon.GuardTarget);
                s.Advance(300, () => wagon.Burning || !wagon.UnderAttack(1) && !wagon.Fighting);
                Console.WriteLine($"{count} x {rank}: burnt {wagon.Burning}, guards {wagon.Guards} of {wagon.GuardTarget}");
                // Three equal men may win by luck, one recruit does not.
                if (count == 1)
                {
                    Assert.IsFalse(wagon.Burning);
                    s.Advance(150, () => wagon.Guards >= 3);
                    Assert.IsTrue(wagon.Guards >= 3, PartyStatus(s));
                }
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchLooksAheadOnTheWay()
    {
        var (s, wagon) = WatchScene(9);
        try
        {
            s.Advance(150, () => wagon.Guards == 2);
            EnemyPost(s, 58, 25, Building.Type.Tower, 2);
            uint goal = s.Map.Position(49, 25);
            s.Advance(30);
            Assert.AreEqual(2, wagon.GuardTarget);
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 1, wagon.Index, goal));
            s.Advance(8);
            Assert.AreEqual(5, wagon.GuardTarget);
            Assert.IsTrue(s.Map.Distance(wagon.Position, goal) > 14);
            s.Advance(900, () => wagon.Guards == 5);
            Assert.IsTrue(s.Map.Distance(wagon.Position, goal) > 9, "before the border");
            s.Advance(900, () => wagon.Phase == SiegePhase.Idle);
            Assert.AreEqual((goal, 5), (wagon.Position, wagon.Guards), PartyStatus(s));
            // And home again.
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 1, wagon.Index, s.Map.Position(31, 25)));
            s.Advance(1400, () => wagon.Phase == SiegePhase.Idle);
            s.Advance(120, () => wagon.GuardTarget == 2);
            Assert.AreEqual(2, wagon.GuardTarget);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchNeverEmptiesTheCastle()
    {
        foreach (var (idle, expected) in new[] { (0, 0), (1, 1), (2, 2), (4, 2), (5, 3), (9, 6) })
        {
            var (s, wagon) = WatchScene(idle);
            try
            {
                EnemyPost(s, 39, 25, Building.Type.Fortress, 1);
                s.Advance(120);
                Assert.AreEqual(6, wagon.GuardTarget);
                Assert.AreEqual(expected, Called(wagon), $"{idle} idle");
                Assert.AreEqual(1u, s.Defender.CastleKnights);
                Assert.AreEqual(idle - expected, AtHome(s));
                if (idle != 9) continue;
                // A stronger castle watch is respected at once.
                wagon.ReleaseWatch();
                s.Advance(1);
                s.Defender.SetCastleKnightsWanted(6);
                wagon.ReleaseWatch();
                s.Advance(150);
                Assert.IsTrue(Called(wagon) <= 2, $"{Called(wagon)} called, {s.Defender.CastleKnights} in the castle");
            }
            finally { s.Game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchLeavesTheLastManAndWaitsWhileTheCastleIsAttacked()
    {
        var (s, wagon) = WatchScene(2);
        try
        {
            s.Defender.SetCastleKnightsWanted(0);
            s.Advance(40);
            int total = s.Game.Serfs.Count(k => k.IsKnight);
            Assert.AreEqual(3, total);
            Assert.AreEqual(2, Called(wagon));
            Assert.AreEqual(1, AtHome(s) + (s.Defender.CastleKnights > 0 && AtHome(s) == 0 ? 1 : 0), "one stays");
        }
        finally { s.Game.Close(); }

        (s, wagon) = WatchScene(6);
        try
        {
            s.Defender.WarnOfAttack(s.Castle.Position, 1);
            Assert.IsTrue(s.Defender.CastleUnderSiege);
            s.Advance(15);
            Assert.AreEqual(0, Called(wagon));
            s.Advance(20);
            Assert.AreEqual(2, Called(wagon));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchSharesScarceKnightsByDanger()
    {
        var (s, calm) = WatchScene(4, 29);
        try
        {
            var front = new Tribock(s.Game, 2, 0, s.Map.Position(36, 25)) { Phase = SiegePhase.Idle };
            s.Game.Tribocks.Add(front);
            front.SetAutoWatch(true);
            s.Advance(200, () => calm.Guards == 2 && front.Guards == 2);
            Assert.AreEqual((2, 2), (calm.Guards, front.Guards), PartyStatus(s));
            // Both would like more, the front more urgently. Two stay at home.
            s.Map.SetOwner(s.Map.Position(38, 25), 1);
            EnemyPost(s, 47, 25, Building.Type.Tower, 3);
            AddSiegeReserve(s, 5);
            s.Advance(6);
            Assert.AreEqual((3, 5), (calm.GuardTarget, front.GuardTarget));
            s.Advance(40);
            Assert.AreEqual((2, 5), (Called(calm), Called(front)), PartyStatus(s));
            Assert.AreEqual(2, AtHome(s));
            AddSiegeReserve(s, 1);
            s.Advance(10);
            Assert.AreEqual(3, Called(calm));

            // An attacked wagon comes first, even if the other one lacks a man as well.
            EnemyPost(s, 39, 31, Building.Type.Tower, 5);
            s.Advance(1);
            Assert.AreEqual(6, front.GuardTarget);
            Assert.IsTrue(calm.GuardTarget is > 3 and < 6);
            Assert.IsTrue(calm.Attack(1, 1));
            AddSiegeReserve(s, 1);
            s.Advance(5);
            Assert.AreEqual((4, 5), (Called(calm), Called(front)), PartyStatus(s));
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchContinuesAfterASaveInTheMiddleOfAnAttack()
    {
        var (s, wagon) = WatchScene(12);
        try
        {
            EnemyPost(s, 41, 25, Building.Type.Fortress, 9, land: 36);
            s.Advance(40);
            Assert.IsTrue(wagon.Attack(1, 6));
            s.Advance(60, () => wagon.Fighting);
            Assert.IsTrue(wagon.Fighting);
            var copies = new[] { ReloadGame(s.Game), ReloadGame(s.Game) };
            try
            {
                CollectionAssert.AreEqual(s.Game.SiegeData(), copies[0].SiegeData());
                Assert.IsTrue(copies[0].Tribocks.Single().AutoWatch);
                foreach (var copy in copies) copy.SetSpeed(1);
                for (int i = 0; i < 12000; i++)
                {
                    foreach (var copy in copies) copy.Update();
                    if (i % 500 == 0) CollectionAssert.AreEqual(copies[0].SiegeData(), copies[1].SiegeData(), $"step {i}");
                }
            }
            finally { foreach (var copy in copies) copy.Close(); }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void AutoWatchRunsAlikeOnEveryDeviceAndStaysOutOfOlderRooms()
    {
        foreach (int rule in new[] { 72, 73 })
        {
            OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null, mapSize: 5, ruleset: rule, tribock: true);
            var host = Create(0);
            var guest = Create(1);
            try
            {
                Assert.IsTrue(host.Apply(0, [1, host.Sites[0]]));
                Assert.IsTrue(host.Apply(1, [1, host.Sites[1]]));
                var game = host.Game;
                var you = game.GetPlayer(0);
                var castle = game.Map.Geometry.First(p => game.CanBuildBuilding(p, Building.Type.Fortress, you));
                var fort = game.PlaceBuilding(castle, Building.Type.Fortress, you);
                while (!fort.IsDone) fort.BuildProgress();
                uint yard = game.Map.Geometry.First(p => game.CanBuildTribock(you, p));
                Assert.IsTrue(host.Apply(0, [39, 0, yard, 0]));
                var wagon = game.Tribocks.Single();
                wagon.Works.Close(game, false);
                wagon.Works = null;
                wagon.Phase = SiegePhase.Idle;
                // Foreign land beside the wagon, so that its watch has something to decide.
                game.Map.SetOwner(game.Map.PositionAdd(yard, 5, 0), 1);
                host.Advance(200);
                Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(host)));
                foreach (var match in new[] { host, guest })
                {
                    var own = match.Game.Tribocks.Single();
                    Assert.AreEqual(rule == 73, own.AutoWatch);
                    match.Advance(4000);
                    Assert.AreEqual(rule == 73 ? 3 : 2, own.GuardTarget);
                    Assert.AreEqual(rule == 73, match.Apply(0, [39, 20, own.Index, 0]));
                    match.Advance(500);
                    Assert.AreEqual(rule == 73, match.Apply(0, [39, 20, own.Index, 1]));
                    Assert.IsFalse(match.Apply(1, [39, 20, own.Index, 0]));
                    match.Advance(4000);
                }
                Assert.AreEqual(host.Checksum(), guest.Checksum());
                CollectionAssert.AreEqual(game.SiegeData(), guest.Game.SiegeData());
            }
            finally { host.Game.Close(); guest.Game.Close(); }
        }
    }

    // The same siege with the automatic watch, two guards and six. Prints a table.
    [TestMethod]
    public void AutoWatchComparedWithFixedNumbers()
    {
        int trials = int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_WATCH_TRIALS"), out int n) ? n : 6;
        var burnt = new Dictionary<(int, int), int>();
        foreach (int attackers in new[] { 0, 2, 4, 6, 8 })
        foreach (int mode in new[] { 0, 2, 6 })
        {
            int lost = 0, fallen = 0, foes = 0, shots = 0;
            long away = 0, seconds = 0, quiet = 0, quietSeconds = 0;
            for (int trial = 0; trial < trials; ++trial)
            {
                var (s, wagon) = WatchScene(12);
                try
                {
                    if (mode != 0) Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 5, wagon.Index, (uint)mode));
                    wagon.Stones = 6;
                    for (int i = 0; i < trial * 7; ++i) s.Game.RandomInt();
                    bool Count(bool front)
                    {
                        int gone = Called(wagon);
                        if (front) { away += gone; seconds++; } else { quiet += gone; quietSeconds++; }
                        return false;
                    }
                    uint last = 0;
                    bool Watch(bool front)
                    {
                        if (s.Game.GameTime != last) { last = s.Game.GameTime; Count(front); }
                        return wagon.Burning;
                    }
                    // Four quiet minutes at home, then the siege, then the way home.
                    s.Advance(240, () => Watch(false));
                    var post = EnemyPost(s, 50, 25, Building.Type.Fortress, 11, land: 90);
                    int own = s.Game.Serfs.Count(k => k.IsKnight && k.Player == 0), other = s.Game.Serfs.Count(k => k.IsKnight && k.Player == 1);
                    Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 1, wagon.Index, s.Map.Position(40, 25)));
                    s.Advance(900, () => Watch(true) || wagon.Phase == SiegePhase.Idle);
                    Assert.AreEqual(SiegePhase.Idle, wagon.Phase);
                    Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 3, wagon.Index, post.Position));
                    s.Advance(30, () => Watch(true));
                    if (attackers > 0 && !wagon.Burning) Assert.IsTrue(wagon.Attack(1, attackers));
                    s.Advance(300, () => Watch(true) || post.IsBurning);
                    shots += 6 - wagon.Stones;
                    if (wagon.Burning) lost++;
                    fallen += own - s.Game.Serfs.Count(k => k.IsKnight && k.Player == 0);
                    foes += other - s.Game.Serfs.Count(k => k.IsKnight && k.Player == 1);
                }
                finally { s.Game.Close(); }
            }
            burnt[(attackers, mode)] = lost;
            Console.WriteLine($"{attackers} attackers, {(mode == 0 ? "auto" : mode.ToString())}: lost {lost}/{trials}, own dead {fallen / (double)trials:F1}, " +
                $"enemy dead {foes / (double)trials:F1}, stones {shots / (double)trials:F1}, away at home {quiet / (double)quietSeconds:F1}, at the front {away / (double)seconds:F1}");
        }
        foreach (int attackers in new[] { 2, 4, 6 }) Assert.IsTrue(burnt[(attackers, 0)] <= burnt[(attackers, 2)]);
    }

    // Time and memory of the look around, alone and as part of a whole step.
    [TestMethod]
    public void AutoWatchCostsNoObjectsAndHardlyAnyTime()
    {
        var (s, wagon) = WatchScene(9);
        try
        {
            s.Advance(150, () => wagon.Guards == 2);
            long Look(int times)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < times; i++) wagon.WatchAt(wagon.Position);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
            foreach (bool near in new[] { false, true })
            {
                if (near) EnemyPost(s, 39, 25, Building.Type.Hut, 1);
                Look(2000);
                var clock = Stopwatch.StartNew();
                long bytes = Look(5000);
                Console.WriteLine($"look around, enemy near {near}: {clock.Elapsed.TotalMicroseconds / 5000:F2} us, {bytes / 5000d:F1} bytes");
                Assert.AreEqual(0, bytes / 5000);
            }
            s.Game.SetSpeed(1);
            foreach (bool on in new[] { false, true, false, true })
            {
                if (on) wagon.SetAutoWatch(true); else Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 5, wagon.Index, 4));
                s.Advance(60);
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < 20000; i++) s.Game.Update();
                Console.WriteLine($"whole step, automatic {on}: {clock.Elapsed.TotalMicroseconds / 20000:F2} us, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 20000d:F0} bytes");
            }
        }
        finally { s.Game.Close(); }
    }
}
