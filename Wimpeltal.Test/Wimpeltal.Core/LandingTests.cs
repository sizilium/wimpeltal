using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;
using static Wimpeltal.Test.Core.SeafaringTests;

namespace Wimpeltal.Test.Core;

// Rule 73: knights from a ship on an open beach.
[TestClass]
public class LandingTests
{
    internal static Building Post(Game game, uint at, int knights, uint owner = 1, Serf.Type rank = Serf.Type.Knight0, Building.Type type = Building.Type.Hut)
    {
        var post = Place(game, type, at, owner);
        post.SetOccupied();
        for (int i = 0; i < knights; i++)
        {
            var knight = game.CreateSerf();
            knight.InitDefendingKnight(post);
            knight.SerfType = rank;
            post.PlaceKnight(knight.Index);
            game.AddKnight(knight);
        }
        game.UpdateLandOwnership(at);
        return post;
    }

    internal static void Embark(Game game, Ship ship, int count, Serf.Type rank = Serf.Type.Knight4)
    {
        for (int i = 0; i < count; i++)
        {
            var knight = game.CreateSerf();
            knight.Player = ship.Owner;
            knight.SerfType = rank;
            knight.Position = ship.Position;
            game.AddKnight(knight);
            knight.Board();
            ship.Troops.Add(knight.Index);
        }
        ship.KnightsWanted = ship.Troops.Count;
    }

    // Both castles stand.
    internal static OnlineMatch Ready(int? rules = null)
    {
        var match = Match(rules: rules);
        Assert.IsTrue(Until(match, 3000, () => Castle(match.Game, 0).IsDone && Castle(match.Game, 1).IsDone));
        return match;
    }

    // Another device that has not begun yet.
    internal static OnlineMatch Guest(int? ruleset = null) => OnlineMatch.Create(1, Seed, null, null, 2, 0, 3, [40, 40], [], ruleset ?? SeafaringTests.Rules, archipelago: true);

    internal static uint HomeWater(Game game) => game.SeaFront(Coast(game, Isle(game, 0), 1, near: Castle(game, 0).Position)[0], null);

    // A ship of player 0 off the coast where a post of player 1 stands.
    internal static (OnlineMatch Match, Ship Ship, Building Post) Raid(int men, int guards, Serf.Type rank = Serf.Type.Knight0)
    {
        var match = Ready();
        var game = match.Game;
        var post = Post(game, Coast(game, Isle(game, 1), 1, near: Castle(game, 1).Position)[0], guards, rank: rank);
        var ship = Launch(game, HomeWater(game));
        Embark(game, ship, men);
        return (match, ship, post);
    }

    internal static bool Until(OnlineMatch match, int seconds, Func<bool> done)
    {
        for (int t = 0; t < seconds; t++)
        {
            if (done()) return true;
            match.Advance(50);
        }
        return done();
    }

    static string Where(Game game, IEnumerable<uint> men) => string.Join(", ", men.Select(id => game.GetSerf(id) is { } s ? $"{id} {s.SerfType} {s.SerfState} {s.Position} boat {s.Boat}" : $"{id} gone"));

    [TestMethod]
    public void KnightsLandTakeAPostAndComeBack()
    {
        var (match, ship, post) = Raid(6, 2);
        var game = match.Game;
        var men = ship.Troops.ToArray();
        Assert.IsFalse(match.Apply(1, [40, 13, ship.Index, post.Position, 0]), "Not his ship.");
        Assert.IsFalse(match.Apply(0, [40, 13, ship.Index, Castle(game, 0).Position, 0]), "His own castle.");
        Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, post.Position, 0]));
        Assert.IsTrue(Until(match, 400, () => ship.Beaching == 2), $"{ship.Phase} {ship.Beaching}");
        uint aground = game.GameTime;
        Assert.IsLessThan(4, game.Map.Distance(ship.Position, ship.Shore));
        Assert.IsTrue(Until(match, 200, () => ship.Party.Count > 0));
        Assert.AreEqual(6, ship.Party.Count + ship.Troops.Count);
        Assert.IsTrue(Until(match, 600, () => post.Player == 0), Where(game, men));
        Note($"post taken {game.GameTime - aground} s after running aground, {ship.Troops.Count} aboard, {ship.Party.Count} ashore");
        Assert.IsTrue(Until(match, 300, () => ship.Party.Count == 0), Where(game, men));
        match.Advance(200);
        int inside = game.Serfs.Count(s => s.Index != 0 && s.SerfState == Serf.State.DefendingHut && s.Player == 0);
        Note($"all back {game.GameTime - aground} s after running aground: {ship.Troops.Count} aboard, {inside} in the post");
        Assert.AreEqual(men.Count(id => game.GetSerf(id) is { SerfType: Serf.Type.Knight4 }), ship.Troops.Count + inside, Where(game, men));
        Assert.IsTrue(men.All(id => game.GetSerf(id) is not { } s || s.Boat == 0), Where(game, men));
        Assert.AreEqual(0u, ship.Foe);
        uint home = HomeWater(game);
        Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, home, 0]));
        Assert.IsTrue(Until(match, 400, () => ship.LiesAt(home) && ship.Phase == ShipPhase.Anchored), $"{ship.Phase} {ship.Position} {home}");
        game.Close();
    }

    [TestMethod]
    public void EveryCoastOffersALanding()
    {
        var (match, ship, post) = Raid(3, 1);
        var game = match.Game;
        Assert.IsNotNull(game.PlanLanding(ship, post.Position));
        var far = game.Map.Isles[Isle(game, 1)].Tiles;
        int found = far.Where((_, i) => i % 7 == 0).Count(p => game.PlanLanding(ship, p) != null);
        Note($"landing possible at {found} of {(far.Length + 6) / 7} places on the island of the enemy, castle {game.PlanLanding(ship, Castle(game, 1).Position) != null}");
        Assert.IsGreaterThan(0, found);
        Assert.IsNull(game.PlanLanding(ship, game.Map.Isles[FreeIsle(game)].Tiles[0]), "Nobody there.");
        game.Close();
    }

    [TestMethod]
    public void AnOrderToSailWaitsForEverybody()
    {
        var (match, ship, post) = Raid(5, 3, Serf.Type.Knight4);
        var game = match.Game;
        var men = ship.Troops.ToArray();
        uint home = HomeWater(game);
        Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, post.Position, 0]));
        Assert.IsTrue(Until(match, 500, () => ship.Party.Count >= 3));
        Assert.IsFalse(match.Apply(0, [40, 12, ship.Index, 1, 0]), "Nobody takes the helm while men are ashore.");
        Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, home, 0]));
        Assert.AreEqual(2, ship.Beaching);
        Assert.IsTrue(Until(match, 300, () => ship.Phase == ShipPhase.Sailing), Where(game, men));
        Assert.AreEqual(men.Count(id => game.GetSerf(id) is { IsKnight: true }), ship.Troops.Count, Where(game, men));
        Assert.IsTrue(Until(match, 400, () => ship.LiesAt(home)));
        game.Close();
    }

    [TestMethod]
    public void NobodyIsLeftWhenTheShipIsLost()
    {
        foreach (bool stands in new[] { true, false })
        {
            var (match, ship, post) = Raid(6, 2, Serf.Type.Knight3);
            var game = match.Game;
            var men = ship.Troops.ToArray();
            Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, post.Position, 0]));
            Assert.IsTrue(Until(match, 500, () => ship.Party.Count >= 4));
            ship.Hurt(3, 1);
            Assert.AreEqual(ShipPhase.Sinking, ship.Phase);
            // They fight on, or the post is gone as well.
            if (!stands) game.DemolishBuilding(post.Position, game.GetPlayer(post.Player));
            bool Settled() => men.All(id => game.GetSerf(id) is not { IsKnight: true } s || s.Boat == 0 &&
                s.SerfState is Serf.State.IdleInStock or Serf.State.DefendingHut or Serf.State.DefendingCastle);
            Assert.IsTrue(Until(match, 900, Settled), Where(game, men));
            Note($"ship lost: {men.Count(id => game.GetSerf(id)?.SerfState == Serf.State.IdleInStock)} home, {men.Count(id => game.GetSerf(id)?.SerfState == Serf.State.DefendingHut)} in the post, post belongs to {post.Player}");
            game.Close();
        }
    }

    [TestMethod]
    public void AHarbourIsDefendedAndChangesHands()
    {
        var match = Ready();
        var game = match.Game;
        uint place = Coast(game, FreeIsle(game), 1)[0];
        var harbour = Place(game, Building.Type.Harbour, place, 1);
        match.Advance(200);
        var store = harbour.Inventory;
        Assert.IsNotNull(store, "store"); Assert.IsNotNull(store.SpawnSerfGeneric(), "settler");
        store.SetCountOf(Good.Plank, 7);
        store.SetCountOf(Good.Sword, 2);
        store.SetCountOf(Good.Shield, 2);
        for (int i = 0; i < 2; i++) Assert.IsTrue(store.PromoteSerfToKnight(store.SpawnSerfGeneric()));
        var ship = Launch(game, HomeWater(game));
        Embark(game, ship, 5);
        Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, harbour.Position, 0]));
        bool fought = false;
        Assert.IsTrue(Until(match, 900, () =>
        {
            fought |= game.Serfs.Any(s => s.Index != 0 && s.Player == 1 && s.SerfState is Serf.State.KnightDefending or Serf.State.KnightPrepareDefending);
            return harbour.Player == 0;
        }), $"{ship.Phase} {ship.Beaching} {Where(game, ship.Party)}");
        Assert.IsTrue(fought);
        Assert.AreSame(store, harbour.Inventory);
        Assert.AreEqual(0u, store.Player);
        Assert.AreEqual(7u, store.GetCountOf(Good.Plank));
        Assert.AreEqual(0u, game.Map.GetOwner(harbour.Position));
        Assert.IsTrue(Until(match, 200, () => ship.Party.Count == 0), Where(game, ship.Party));
        int inside = game.UnassignedKnights(0).Count(k => k.IdleInStockInventoryIndex == store.Index);
        Note($"harbour taken, {ship.Troops.Count} aboard, {inside} inside");
        Assert.IsGreaterThan(0, inside);
        Assert.IsTrue(harbour.HasSerf, "A new porter runs it.");
        Assert.IsTrue(game.OpenHarbour(harbour.Index, 0));
        game.Close();
    }

    [TestMethod]
    public void ALandingContinuesAlikeFromASaveAndAWorld()
    {
        var (match, ship, post) = Raid(6, 2);
        var game = match.Game;
        Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, post.Position, 0]));
        Assert.IsTrue(Until(match, 400, () => ship.Beaching != 0));
        for (int part = 0; part < 14; part++)
        {
            var guest = Guest();
            Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)), $"world {part}");
            Assert.AreEqual(match.Checksum(), guest.Checksum(), $"{part}");
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            var copy = HeadlessGame.Load(new MemoryStream(save.ToArray()));
            CollectionAssert.AreEqual(game.SeaData(), copy.SeaData(), $"save {part}");
            copy.Close();
            match.Advance(300);
            guest.Advance(300);
            Assert.AreEqual(match.Checksum(), guest.Checksum(), $"{part} later");
            guest.Game.Close();
        }
        Note($"after all parts: post {post.Player}, {ship.Troops.Count} aboard, {ship.Party.Count} ashore");
        game.Close();
    }

    // A ship of player 1 that has just begun a harbour on a free island.
    static (OnlineMatch Match, Building Site, Ship Founder) Colony(int knights, Serf.Type rank)
    {
        var match = Ready(74);
        var game = match.Game;
        uint at = Coast(game, FreeIsle(game), 60, 1).First(p => game.PlanFounding(p, game.GetPlayer(1)) != null);
        var plan = game.PlanFounding(at, game.GetPlayer(1));
        var founder = Launch(game, plan.Water, plan.Course, 1);
        Embark(game, founder, knights, rank);
        founder.Cargo[(int)Good.Plank] = Game.FoundingPlanks;
        founder.Cargo[(int)Good.Stone] = Game.FoundingStones;
        founder.Landfall = at;
        game.Found(founder);
        var site = game.GetBuildingAtPosition(at);
        Assert.IsTrue(site is { Founded: true });
        return (match, site, founder);
    }

    // Rule 74: the knights walk round the site in full view until the harbour stands, then they go in.
    [TestMethod]
    public void KnightsPatrolRoundTheSiteOfANewHarbour()
    {
        var (match, site, founder) = Colony(6, Serf.Type.Knight1);
        var game = match.Game;
        var seen = new HashSet<uint>();
        int most = 0;
        // A wish for a harbour that has no store yet. Rivals give this order as well.
        Assert.IsTrue(match.Apply(1, [40, 7, site.Index, (uint)Good.Plank, 4]));
        for (int t = 0; t < 2000 && site.Founded; t++)
        {
            match.Advance(50);
            most = Math.Max(most, site.SiteGuards);
            foreach (var guard in game.Serfs.Where(s => s.Index != 0 && s.PatrolHome == site.Index))
            {
                seen.Add(guard.Position);
                Assert.IsLessThanOrEqualTo(Building.SitePatrolRadius + 2, game.Map.Distance(guard.Position, site.Position));
                Assert.AreNotEqual(game.Map.MoveDownRight(site.Position), guard.Position, "The gate stays free.");
            }
            if (t % 60 != 30) continue;
            var guest = Guest(74);
            Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)));
            guest.Advance(400);
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            var copy = HeadlessGame.Load(new MemoryStream(save.ToArray()));
            CollectionAssert.AreEqual(game.SeaData(), copy.SeaData());
            Assert.AreEqual(site.SiteGuards, copy.GetBuilding(site.Index).SiteGuards);
            copy.Close();
            match.Advance(400);
            Assert.AreEqual(match.Checksum(), guest.Checksum(), $"{t}");
            guest.Game.Close();
        }
        Note($"{most} guards, {seen.Count} fields");
        Assert.AreEqual(Building.MostSiteGuards, most);
        Assert.IsGreaterThan(8, seen.Count);
        Assert.IsTrue(Until(match, 300, () => game.StoredKnights(site).Count() == 6), $"{game.StoredKnights(site).Count()} inside, {founder.Troops.Count} aboard, {site.SiteGuards} outside");
        game.Close();
    }

    // The guards meet the landing party. Without them the site burns down.
    [TestMethod]
    [DataRow(6, 4, 2, 0, true)]
    [DataRow(1, 0, 4, 4, false)]
    [DataRow(3, 0, 0, 0, true)]
    public void TheSiteOfANewHarbourCanBeAttacked(int men, int rank, int guards, int guardRank, bool falls)
    {
        var (match, site, founder) = Colony(Math.Max(1, guards), (Serf.Type)((int)Serf.Type.Knight0 + guardRank));
        var game = match.Game;
        uint at = site.Position;
        Assert.IsTrue(Until(match, 200, () => site.SiteGuards == Math.Max(1, guards)));
        if (guards == 0)
            foreach (var guard in game.Serfs.Where(s => s.Index != 0 && s.PatrolHome == site.Index).ToArray())
            {
                game.Map.SetSerfIndex(guard.Position, 0);
                guard.Vanish();
            }
        var ship = Launch(game, HomeWater(game));
        Embark(game, ship, men, (Serf.Type)((int)Serf.Type.Knight0 + rank));
        Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, at, 0]));
        bool fought = false;
        Until(match, 900, () =>
        {
            fought |= game.Serfs.Any(s => s.Index != 0 && s.Player == 1 && s.SerfState is Serf.State.KnightAttackingFree or Serf.State.KnightDefendingFree);
            return site.IsBurning || !site.Founded || ship.Troops.Count + ship.Party.Count == 0;
        });
        Note($"burning {site.IsBurning}, founded {site.Founded}, done {site.IsDone}, guards {site.SiteGuards}, {ship.Troops.Count} aboard, ashore {Where(game, ship.Party)}");
        Assert.AreEqual(guards > 0, fought);
        Assert.AreEqual(falls, site.IsBurning);
        Assert.IsTrue(Until(match, 300, () => ship.Party.Count == 0), Where(game, ship.Party));
        if (falls)
        {
            Assert.IsGreaterThan(0, ship.Troops.Count);
            Assert.IsFalse(game.Map.HasOwner(at));
        }
        else Assert.IsTrue(Until(match, 1500, () => site.IsOpenHarbour));
        game.Close();
    }
}
