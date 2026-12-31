using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

// Rule 39: archers shoot at merchants of the enemy, and capable computer
// players lead theirs around them.
[TestClass, DoNotParallelize, TestCategory("HeadlessSmoke")]
public class MerchantHuntTests
{
    const string Seed = "8667715887436237";
    static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    // Two humans on one side, two computer players on the other.
    static OnlineMatch Start(int ruleset)
    {
        var match = OnlineMatch.Create(0, Seed, null, null, 2, 2, 5, ruleset: ruleset, coop: true);
        for (int i = 0; i < 2; i++) Assert.IsTrue(match.Apply(i, [1, match.Sites[i]]));
        for (int i = 0; i < 100 && match.Game.StandingCastle(match.Game.GetPlayer(2)) is not { IsDone: true }; i++) match.Advance(50);
        return match;
    }

    static Building Arm(Game game, uint player, int archers = 1)
    {
        var castle = game.StandingCastle(game.GetPlayer(player));
        Assert.IsTrue(castle.IsDone);
        typeof(Building).GetField("bowSteps", Any).SetValue(castle, 24);
        for (int i = 0; i < archers; i++) Assert.IsTrue(castle.AddArcher());
        return castle;
    }

    static Building Post(OnlineMatch match, int seat)
    {
        var game = match.Game;
        var player = game.GetPlayer((uint)seat);
        for (uint i = 7; i < 127; i++)
        {
            uint site = game.Map.PositionAddSpirally(player.CastlePosition, i);
            if (!game.CanBuildBuilding(site, Building.Type.Merchant, player) ||
                !match.Apply(seat, [2, site, (uint)Building.Type.Merchant])) continue;
            var post = game.GetBuildingAtPosition(site);
            while (!post.IsDone) post.BuildProgress();
            return post;
        }
        throw new AssertFailedException("Expected a legal trading site.");
    }

    // On his way home from beside the castle of the enemy.
    static Caravan Send(OnlineMatch match, Building castle, params Good[] load)
    {
        var game = match.Game;
        var (a, b) = (Post(match, 0), Post(match, 1));
        uint goal = game.Map.MoveDownRight(a.Position);
        for (uint i = 19; i < 61; i++)
        {
            uint start = game.Map.PositionAddSpirally(castle.Position, i);
            if (game.TradePath(start, goal) is not { Length: > 8 } path) continue;
            var bow = castle.Archers.FirstOrDefault();
            if (bow != null && !path.Take(3).All(bow.ClearShot)) continue;
            var trip = new Caravan(900, a, b, load, path) { Returning = true };
            ((List<Caravan>)typeof(Game).GetField("caravans", Any).GetValue(game)).Add(trip);
            return trip;
        }
        throw new AssertFailedException("Expected an open way beside the castle.");
    }

    [TestMethod, DataRow(38, 2u, false), DataRow(39, 2u, true), DataRow(39, 1u, false)]
    public void ArcherOnATowerKillsAnEnemyMerchant(int ruleset, uint shooter, bool dies)
    {
        var match = Start(ruleset);
        var game = match.Game;
        try
        {
            var castle = Arm(game, shooter);
            var trip = Send(match, castle, Good.GoldBar, Good.Plank);
            uint gold = game.GoldTotal;
            Caravan seen = null;
            game.CaravanFell += c => seen = c;
            for (int i = 0; i < 120 && game.Caravans.Contains(trip); i++) match.Advance(1);
            Assert.AreEqual(!dies, game.Caravans.Contains(trip));
            Assert.AreEqual(dies ? trip : null, seen);
            Assert.AreEqual(dies ? gold - 1 : gold, game.GoldTotal);
            var bow = castle.Archers.Single();
            Assert.AreEqual(dies ? 5 : 6, bow.Ammo);
            var letters = new List<Notification>();
            while (game.GetPlayer(0).HasAnyNotification) letters.Add(game.GetPlayer(0).PopNotification());
            letters.RemoveAll(l => l.NotificationType != Notification.Type.TradeLost);
            Assert.AreEqual(dies ? 1 : 0, letters.Count);
            if (!dies) return;
            CollectionAssert.AreEqual(trip.Load, letters[0].Cargo);
            // One arrow only, and no second salvo before he has recovered.
            match.Advance(260);
            Assert.IsTrue(bow.VisualShotAge > Bowman.ShotEnd);
            Assert.AreEqual(5, bow.Ammo);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void ArcherOnHisWayShootsToo()
    {
        var match = Start(39);
        var game = match.Game;
        try
        {
            var castle = Arm(game, 2);
            var bow = castle.Archers.Single();
            var trip = Send(match, castle, Good.Beer);
            // Put him beside the way, two or three fields from the merchant's next steps.
            void Stand(uint tile)
            {
                foreach (var name in new[] { "Position", "Previous" }) typeof(Bowman).GetProperty(name, Any).SetValue(bow, tile);
            }
            Assert.IsTrue(Enumerable.Range(7, 30).Select(i => game.Map.PositionAddSpirally(trip.Path[1], (uint)i)).Any(tile =>
            {
                Stand(tile);
                return Serf.CanPatrolStand(game.Map, tile) && trip.Path.Take(3).All(p => bow.CanShoot(p, wandering: true));
            }));
            Assert.IsTrue(bow.InField && bow.Returning);
            for (int i = 0; i < 250 && game.Caravans.Contains(trip); i++) match.Advance(1);
            Assert.IsFalse(game.Caravans.Contains(trip));
            Assert.AreEqual(5, bow.Ammo);
            Assert.AreNotEqual(castle.Position, bow.Origin);
        }
        finally { game.Close(); }
    }

    // The arrow is on the string when the other device joins.
    [TestMethod]
    public void SnapshotDuringTheDrawContinuesTheSame()
    {
        var match = Start(39);
        OnlineMatch copy = null;
        try
        {
            var castle = Arm(match.Game, 2);
            Send(match, castle, Good.Beer);
            var bow = castle.Archers.Single();
            for (int i = 0; i < 120 && !bow.AimsAtMerchant; i++) match.Advance(1);
            Assert.IsTrue(bow.AimsAtMerchant);
            copy = OnlineMatch.Create(1, Seed, null, null, 2, 2, 5, ruleset: 39, coop: true);
            Assert.IsTrue(MatchSnapshot.Restore(copy, MatchSnapshot.Write(match)));
            foreach (int ticks in new[] { 5, 20, 400 })
            {
                match.Advance(ticks);
                copy.Advance(ticks);
                Assert.AreEqual(match.Checksum(), copy.Checksum());
            }
            Assert.AreEqual(0, match.Game.Caravans.Count);
        }
        finally { match.Game.Close(); copy?.Game.Close(); }
    }

    [TestMethod]
    public void CapableTraderWalksAroundTheArchers()
    {
        var match = Start(39);
        var game = match.Game;
        try
        {
            var castle = Arm(game, 0);
            var trader = game.GetPlayer(2);
            trader.SetAIIntelligence(19);
            Assert.IsNull(game.TradeDanger(2));
            trader.SetAIIntelligence(20);
            Assert.IsNull(game.TradeDanger(0));
            Assert.IsNull(game.TradeDanger(1));
            var danger = game.TradeDanger(2);
            Assert.AreEqual(61, danger.Count);
            int around = 0, crossed = 0;
            foreach (var start in game.Map.Geometry.Where(p => game.Map.Distance(p, castle.Position) == 8))
            {
                uint end = game.Map.PositionAdd(castle.Position, -game.Map.DistanceX(castle.Position, start),
                    -game.Map.DistanceY(castle.Position, start));
                if (game.TradePath(start, end) is not { } shortest || !shortest.Any(danger.Contains)) continue;
                crossed++;
                var careful = game.TradePath(start, end, out _, danger);
                Assert.AreEqual(end, careful[^1]);
                if (!careful.Any(danger.Contains)) around++;
            }
            Console.WriteLine($"{around} of {crossed} ways lead around the castle.");
            Assert.IsTrue(around > 0 && around * 2 > crossed);
            game.RulesV39 = false;
            Assert.IsNull(game.TradeDanger(2));
        }
        finally { game.Close(); }
    }
}
