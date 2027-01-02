using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.LandingTests;
using static Wimpeltal.Test.Core.SeafaringTests;
using static Wimpeltal.Test.Core.SurplusTests;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

// Goods for an ally over the sea.
[TestClass]
public class SeaTradeTests
{
    static int Lies(Building harbour, Good good) => (int)harbour.Inventory.GetCountOf(good);

    // In the stores and on the ships of the two allies.
    static int Ours(Game game, Good good) => game.Inventories.Where(i => i.Player < 2).Sum(i => (int)i.GetCountOf(good)) + game.Ships.Sum(s => s.Cargo[(int)good]);

    static void AtQuay(OnlineMatch match, Ship ship, Building harbour)
    {
        if (!ship.Ready || ship.House != harbour.Index) Assert.IsTrue(match.Apply((int)ship.Owner, [40, 9, ship.Index, harbour.Index, 0]));
        Assert.IsTrue(Until(match, 900, () => ship.Ready && ship.House == harbour.Index));
    }

    // The letters to the ally about goods from a ship.
    static List<Notification> Gifts(Game game)
    {
        var all = new List<Notification>();
        while (game.GetPlayer(1).HasAnyNotification) all.Add(game.GetPlayer(1).PopNotification());
        return all.FindAll(n => n.NotificationType == Notification.Type.NewStock && n.Data == 5);
    }

    static OnlineMatch Copy(OnlineMatch match)
    {
        var guest = OnlineMatch.Create(1, Seed, null, null, 2, 2, 5, [40, 40, 30, 30], [30, 30], SeafaringTests.Rules, true, archipelago: true);
        Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)));
        return guest;
    }

    [TestMethod]
    public void ASingleLoadGoesAshoreAtTheAllysQuay()
    {
        var (match, harbours, ships) = Allies();
        var game = match.Game;
        var ship = ships[0];
        AtQuay(match, ship, harbours[0]);
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, (uint)Good.Steel, 5]));
        Assert.IsTrue(Until(match, 200, () => ship.Cargo[(int)Good.Steel] == 5));
        int steel = Ours(game, Good.Steel);
        AtQuay(match, ship, harbours[1]);
        var letter = Gifts(game).Single();
        Assert.AreEqual(5, letter.Cargo.Count(g => g == Good.Steel));
        Assert.HasCount(5, letter.Cargo);
        Assert.IsTrue(Until(match, 200, () => ship.Cargo.Sum() == 0), "Nobody has to unload by hand.");
        Assert.AreEqual(5, Lies(harbours[1], Good.Steel));
        Assert.AreEqual(steel, Ours(game, Good.Steel));
        // The goods of the ally are not for the guest.
        match.Apply(0, [40, 5, ship.Index, (uint)Good.GoldBar, 4]);
        match.Advance(50 * 60);
        Assert.AreEqual(0, ship.Cargo.Sum());
        Assert.AreEqual(14, Lies(harbours[1], Good.GoldBar));
        game.Close();
    }

    [TestMethod]
    public void TheSameLoadComesOnEveryVoyage()
    {
        var (match, harbours, ships) = Allies();
        var game = match.Game;
        var ship = ships[0];
        Assert.IsTrue(match.Apply(0, [40, 3, ship.Index, harbours[0].Index, harbours[1].Index]));
        Assert.IsTrue(ship.Gives);
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, (uint)Good.Steel, 4]));
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, (uint)Good.Coal, 8]));
        Assert.IsFalse(match.Apply(0, [40, 5, ship.Index, (uint)Good.Beer, 1]), "Twelve places.");
        Assert.IsFalse(match.Apply(0, [40, 5, ship.Index, Ship.Knights, 1]), "Nobody gives knights away.");
        harbours[0].Inventory.SetCountOf(Good.Coal, 16);
        int steel = Ours(game, Good.Steel), deliveries = 0, before = 0;
        OnlineMatch guest = null;
        for (int t = 0; t < 2400; t++)
        {
            if (guest == null && ship.Phase == ShipPhase.Sailing && ship.Loaded > 0) guest = Copy(match);
            match.Advance(50);
            if (guest != null)
            {
                guest.Advance(50);
                Assert.AreEqual(match.Checksum(), guest.Checksum(), $"{t}");
            }
            Assert.IsLessThanOrEqualTo(Ship.Hold, ship.Loaded);
            int now = Lies(harbours[1], Good.Steel);
            if (now > before && before % 4 == 0) deliveries++;
            before = now;
        }
        Note($"gifts: {deliveries} deliveries, {before} steel, {Lies(harbours[1], Good.Coal)} coal there");
        Assert.IsNotNull(guest);
        Assert.IsGreaterThan(1, deliveries);
        Assert.AreEqual(steel, Ours(game, Good.Steel));
        Assert.AreEqual(1, Gifts(game).Count, "One letter, not one for each voyage.");
        // Another route of its own: the promise is over.
        Assert.IsTrue(match.Apply(0, [40, 4, ship.Index, 0, 0]));
        int there = Lies(harbours[1], Good.Coal);
        match.Advance(50 * 300);
        Assert.IsFalse(ship.Gives);
        Assert.IsGreaterThanOrEqualTo(there, Lies(harbours[1], Good.Coal));
        game.Close();
    }

    [TestMethod]
    public void ThePlannedLoadBecomesTheFirstPromise()
    {
        var (match, harbours, ships) = Allies();
        var ship = ships[0];
        AtQuay(match, ship, harbours[0]);
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, (uint)Good.Steel, 6]));
        Assert.IsTrue(match.Apply(0, [40, 3, ship.Index, harbours[0].Index, harbours[1].Index]));
        Assert.AreEqual(6, ship.Gift[(int)Good.Steel]);
        Assert.IsTrue(Until(match, 900, () => Lies(harbours[1], Good.Steel) >= 6));
        // Off and on again for the same ally: the load is still known.
        Assert.IsTrue(match.Apply(0, [40, 4, ship.Index, 0, 0]));
        Assert.IsTrue(match.Apply(0, [40, 3, ship.Index, harbours[0].Index, harbours[1].Index]));
        Assert.AreEqual(6, ship.Gift.Sum());
        match.Game.Close();
    }

    [TestMethod]
    public void JostNamesTheHarbourOfTheAllyUntilThereIsARoute()
    {
        var (match, harbours, ships) = Allies();
        var game = match.Game;
        bool Told() => SettlementAdvisor.Evaluate(game, game.GetPlayer(0)).Any(h => h.Key == "seaAlly");
        // The castle has to stand first.
        Assert.IsTrue(Until(match, 600, Told));
        Note($"ally hint at {match.Tick}, done castle {game.StandingCastle(game.GetPlayer(0))?.IsDone}");
        Assert.IsTrue(match.Apply(0, [40, 3, ships[0].Index, harbours[0].Index, harbours[1].Index]));
        Assert.IsFalse(Told());
        game.Close();
    }

    // Both send something to each other. No ship sails home empty while there is something for its own realm.
    [TestMethod]
    public void AShipBringsTheLoadOfItsAllyHome()
    {
        var (match, harbours, ships) = Allies();
        var game = match.Game;
        Assert.IsTrue(match.Apply(0, [40, 3, ships[0].Index, harbours[0].Index, harbours[1].Index]));
        Assert.IsTrue(match.Apply(0, [40, 5, ships[0].Index, (uint)Good.Steel, 6]));
        Assert.IsTrue(Until(match, 1500, () => Lies(harbours[1], Good.Steel) == 6));
        match.Advance(50 * 20);
        Assert.AreEqual(14, Lies(harbours[1], Good.GoldBar), "Without an order of the ally nothing of theirs is taken.");
        Assert.IsTrue(match.Apply(1, [40, 3, ships[1].Index, harbours[1].Index, harbours[0].Index]));
        Assert.IsTrue(match.Apply(1, [40, 5, ships[1].Index, (uint)Good.GoldBar, 6]));
        int gold = Ours(game, Good.GoldBar), steel = Ours(game, Good.Steel), carried = 0;
        for (int t = 0; t < 1800; t++)
        {
            match.Advance(50);
            if (ships[0].Phase == ShipPhase.Sailing) carried = System.Math.Max(carried, ships[0].Cargo[(int)Good.GoldBar]);
        }
        Note($"both ways: gold carried home {carried}, {Lies(harbours[0], Good.GoldBar)} gold, {Lies(harbours[1], Good.Steel)} steel");
        Assert.IsGreaterThan(0, carried);
        Assert.IsGreaterThan(5, Lies(harbours[0], Good.GoldBar));
        Assert.AreEqual(gold, Ours(game, Good.GoldBar));
        Assert.AreEqual(steel, Ours(game, Good.Steel));
        game.Close();
    }

    [TestMethod]
    public void AGuestMakesWayForTheShipOfTheAlly()
    {
        var (match, harbours, ships) = Allies();
        var game = match.Game;
        AtQuay(match, ships[0], harbours[1]);
        Assert.IsTrue(match.Apply(1, [40, 9, ships[1].Index, harbours[1].Index, 0]));
        Assert.IsTrue(Until(match, 600, () => ships[1].Ready && ships[1].House == harbours[1].Index), "The only berth belongs to the ally.");
        game.Close();
    }

    // Own men may fight on the island of an ally. They stay own men.
    [TestMethod]
    public void OwnMenLandOnTheIslandOfAnAllyAndStayOwn()
    {
        var (match, harbours, ships) = Allies();
        var game = match.Game;
        var ship = ships[0];
        Embark(game, ship, 3);
        var men = ship.Troops.ToArray();
        int own = game.Serfs.Count(s => s.Index != 0 && s.Player == 0 && s.SerfType >= Serf.Type.Knight0 && s.SerfType <= Serf.Type.Knight4);
        // Calling at the quay of the ally leaves them on board.
        AtQuay(match, ship, harbours[1]);
        match.Advance(50 * 60);
        Assert.HasCount(3, ship.Troops);
        // An enemy post on the island of the ally.
        var post = Coast(game, Isle(game, 1), 2, near: harbours[1].Position)
            .Select(at => Post(game, at, 1, owner: 2)).First(b => b != null);
        match.Advance(50);
        Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, post.Position, 0]), "landing");
        Assert.IsTrue(Until(match, 900, () => ship.Party.Count > 0), "ashore");
        Assert.IsTrue(men.All(id => game.GetSerf(id)?.Player == 0));
        Assert.IsTrue(Until(match, 1500, () => !ship.MenAshore || post.Player == 0), "fought");
        Assert.AreNotEqual(1u, post.Player);
        Assert.IsGreaterThanOrEqualTo(own - 3, game.Serfs.Count(s => s.Index != 0 && s.Player == 0 && s.SerfType >= Serf.Type.Knight0 && s.SerfType <= Serf.Type.Knight4));
        game.Close();
    }
}
