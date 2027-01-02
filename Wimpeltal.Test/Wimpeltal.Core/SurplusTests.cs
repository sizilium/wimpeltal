using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.SeafaringTests;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

// Rule 73: without any setting a ship brings what a new island needs, and takes home what it has left over.
[TestClass]
public class SurplusTests
{
    static readonly Good[] All = Ship.Urgency.Select(i => (Good)i).ToArray();

    // Watches one ship: what it lands where, and how long goods wait while it lies idle.
    sealed class Log(Game game, Ship ship, Building home, Building away)
    {
        internal readonly int[] Out = new int[Ship.Goods], Back = new int[Ship.Goods];
        internal int Voyages, Empty, Longest;
        int waiting;
        uint house;
        bool sailing;
        readonly int[] aboard = new int[Ship.Goods];

        internal void Look()
        {
            if (ship.Phase == ShipPhase.Docked && ship.House != house) { house = ship.House; ++Voyages; }
            for (int i = 0; i < Ship.Goods; i++)
            {
                if (ship.Cargo[i] < aboard[i]) (house == away.Index ? Out : Back)[i] += aboard[i] - ship.Cargo[i];
                aboard[i] = ship.Cargo[i];
            }
            bool now = ship.Phase == ShipPhase.Sailing;
            if (now && !sailing && house == away.Index && ship.Loaded + ship.Settlers == 0) ++Empty;
            sailing = now;
            bool idle = ship.Phase == ShipPhase.Docked && ship.Lift < 0 && ship.Loaded < Ship.Hold;
            waiting = idle && game.SpareGoods(away.Index, home.Index).Any(n => n > 0) ? waiting + 1 : 0;
            Longest = Math.Max(Longest, waiting);
        }

        internal string Text => $"{Voyages} landings, {Empty} empty back, longest wait beside an idle ship {Longest} s, " +
            $"out {Say(Out)}, back {Say(Back)}";
        static string Say(int[] n) => string.Join(" ", All.Where(g => n[(int)g] > 0).Select(g => $"{g} {n[(int)g]}"));
    }

    static uint Inland(Game game, Building near) => game.Map.Isles[game.Map.IsleAt(near.Position)].Tiles
        .Where(p => game.Map.Distance(p, near.Position) is > 4 and < 30 && game.CanBuildLarge(p) && game.Map.GetObject(p) == Map.Object.None &&
            game.Map.Paths(p) == 0 && game.Map.CanBuildFlagGround(game.Map.MoveDownRight(p)))
        .OrderBy(p => game.Map.Distance(p, near.Position)).ThenBy(p => p).First();

    [TestMethod]
    public void WhatAColonyHasLeftOverComesHomeByItself()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(5);
        var ship = Launch(game, game.SeaPlaceOf(home.Index).Water);
        var log = new Log(game, ship, home, away);
        int made = 0;
        for (int t = 0; t < 2400; t++)
        {
            // A lumberjack over there, without any customer.
            if (t < 1800 && t % 45 == 0) { away.Inventory.SetCountOf(Good.Lumber, away.Inventory.GetCountOf(Good.Lumber) + 1); ++made; }
            // At home the porters carry them on to the sawmill.
            if (t % 20 == 0) home.Inventory.SetCountOf(Good.Lumber, 0);
            match.Advance(50);
            log.Look();
        }
        Note($"logs: {made} made, {log.Text}");
        Assert.AreEqual(made, log.Back[(int)Good.Lumber], "Everything has come home.");
        Assert.AreEqual(0, log.Out.Sum());
        Assert.IsLessThanOrEqualTo(60, log.Longest);
        Assert.IsLessThan(made, log.Voyages, "Several goods at once.");
    }

    // His save of 2027-01-02: the quay at home wished for ten boards, so those of the new island lay there
    // for a ship that did not want them, and the sites beside them got none.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheSitesOfAColonyGetWhatTheShipWillNotTake(bool rules)
    {
        var match = Match();
        var game = match.Game;
        game.RulesV74 = rules;
        var (home, away) = TwoHarbours(game);
        match.Advance(5);
        foreach (var port in new[] { home, away }) Assert.IsTrue(match.Apply(0, [40, 7, port.Index, (uint)Good.Plank, 10]));
        home.Inventory.SetCountOf(Good.Plank, 0);
        away.Inventory.SetCountOf(Good.Plank, 4);
        Launch(game, game.SeaPlaceOf(home.Index).Water);
        match.Advance(200);
        Assert.AreEqual(0, game.SpareGoods(away.Index, home.Index)[(int)Good.Plank]);
        Assert.AreEqual(rules ? 4u : 0u, game.LocalStock(away.Inventory, Good.Plank));
        if (rules)
        {
            away.Inventory.SetCountOf(Good.Plank, 9);
            Assert.IsTrue(match.Apply(0, [40, 7, away.Index, (uint)Good.Plank, 4]));
            match.Advance(200);
            Assert.AreEqual(9u, game.LocalStock(away.Inventory, Good.Plank), "Sites come first where goods are accepted.");
        }
        game.Close();
    }

    // His words: what a harbour sends is not for the sites beside it, what it accepts is for them first.
    [TestMethod]
    public void AHarbourSendsAcceptsOrRefusesEveryGood()
    {
        var match = Match(rules: 74);
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(5);
        var quay = game.SeaPlaceOf(home.Index);
        bool Rule(Building port, Good good, uint mode) => match.Apply(0, [34, port.Inventory.Index, (uint)good, mode]);

        Assert.IsTrue(match.Apply(0, [40, 7, home.Index, (uint)Good.Plank, 6]));
        home.Inventory.SetCountOf(Good.Plank, 6);
        match.Advance(200);
        Assert.AreEqual(home.Inventory.GetCountOf(Good.Plank), game.LocalStock(home.Inventory, Good.Plank), "Accepted: the sites come first.");

        Assert.IsTrue(Rule(home, Good.Plank, 2));
        Assert.AreEqual(0, quay.Wanted[(int)Good.Plank]);
        Assert.AreEqual(0u, game.LocalStock(home.Inventory, Good.Plank), "Sent: nothing for the sites here.");
        uint boards = home.Inventory.GetCountOf(Good.Plank);
        Assert.IsFalse(game.SendSiegeGood(game.GetFlag(home.FlagIndex), Good.Plank, 1, first: true), "Nor for a Tribock.");
        Assert.AreEqual(boards, home.Inventory.GetCountOf(Good.Plank));
        foreach (var food in new[] { Good.Fish, Good.Meat, Good.Bread }) home.Inventory.SetCountOf(food, 0);
        home.Inventory.SetCountOf(Good.Fish, 3);
        Assert.IsTrue(home.Inventory.HasFood());
        Assert.IsTrue(Rule(home, Good.Fish, 2));
        Assert.IsFalse(home.Inventory.HasFood(), "Nor for the mines.");

        // The ship takes it across although nobody over there asked for it.
        Launch(game, quay.Water);
        uint before = away.Inventory.GetCountOf(Good.Fish);
        for (int t = 0; t < 1500 && (away.Inventory.GetCountOf(Good.Fish) < before + 3 || away.Inventory.GetCountOf(Good.Plank) == 0); t++) match.Advance(50);
        Assert.AreEqual(before + 3, away.Inventory.GetCountOf(Good.Fish));
        Assert.IsGreaterThan(0u, away.Inventory.GetCountOf(Good.Plank));

        // A refused good stays where it is, and a wish ends both other rules.
        Assert.IsTrue(Rule(away, Good.Stone, 1));
        Assert.IsTrue(Rule(home, Good.Stone, 2));
        Assert.AreEqual(0, game.Ships[0].Wishes(away.Index)[(int)Good.Stone]);
        Assert.IsTrue(match.Apply(0, [40, 7, away.Index, (uint)Good.Stone, 2]));
        Assert.IsFalse(away.Inventory.Blocks(Good.Stone));
        Assert.IsGreaterThan(0, game.Ships[0].Wishes(away.Index)[(int)Good.Stone]);
        // Both ends send: nothing goes to and fro.
        Assert.IsTrue(Rule(away, Good.Fish, 2));
        Assert.AreEqual(0, game.Ships[0].Wishes(away.Index)[(int)Good.Fish] + game.Ships[0].Wishes(home.Index)[(int)Good.Fish]);
        game.Close();
    }

    [TestMethod]
    public void AWorkshopOverThereKeepsItsGoodsAndNothingGoesToAndFro()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(5);
        Place(game, Building.Type.Sawmill, Inland(game, away));
        Place(game, Building.Type.IronMine, Inland(game, away));
        var store = away.Inventory;
        store.SetCountOf(Good.Lumber, 14);
        store.SetCountOf(Good.IronOre, 10);
        var ship = Launch(game, game.SeaPlaceOf(home.Index).Water);
        var log = new Log(game, ship, home, away);
        for (int t = 0; t < 2400; t++)
        {
            foreach (var good in new[] { Good.Bread, Good.Fish }) home.Inventory.SetCountOf(good, 6);
            match.Advance(50);
            log.Look();
        }
        Note($"workshops: {log.Text}; over there {string.Join(" ", All.Where(g => store.GetCountOf(g) > 0).Select(g => $"{g} {store.GetCountOf(g)}"))}");
        foreach (var good in All) Assert.IsFalse(log.Out[(int)good] > 0 && log.Back[(int)good] > 0, $"{good} went both ways.");
        Assert.AreEqual(8u, store.GetCountOf(Good.Lumber), "The sawmill will need them.");
        Assert.AreEqual(6, log.Back[(int)Good.Lumber]);
        Assert.AreEqual(10, log.Back[(int)Good.IronOre]);
        Assert.IsGreaterThan(0, log.Out[(int)Good.Bread] + log.Out[(int)Good.Fish], "The miners eat.");
        Assert.IsLessThanOrEqualTo(6, log.Voyages, "Then the ship rests.");
        Assert.IsLessThanOrEqualTo(60, log.Longest);

        // What the player asks for comes first, but the sawmill keeps enough to go on.
        Assert.IsTrue(match.Apply(0, [40, 7, home.Index, (uint)Good.Lumber, 16]));
        for (int t = 0; t < 900; t++) { match.Advance(50); log.Look(); }
        Assert.AreEqual(4u, store.GetCountOf(Good.Lumber));
        Assert.AreEqual(0, log.Out[(int)Good.Lumber]);
    }

    [TestMethod]
    public void BoardsForASiteStayAndTheRestGoesHome()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(5);
        Assert.IsNotNull(game.PlaceBuilding(Inland(game, away), Building.Type.Stock, game.GetPlayer(0)));
        away.Inventory.SetCountOf(Good.Coal, 5);
        var ship = Launch(game, game.SeaPlaceOf(home.Index).Water);
        var log = new Log(game, ship, home, away);
        for (int t = 0; t < 1500; t++)
        {
            foreach (var good in new[] { Good.Plank, Good.Stone }) home.Inventory.SetCountOf(good, Math.Max(8, home.Inventory.GetCountOf(good)));
            match.Advance(50);
            log.Look();
        }
        Note("site: " + log.Text);
        var needs = game.SiteNeeds(away.Index);
        Assert.IsGreaterThan(0, needs[(int)Good.Plank]);
        Assert.AreEqual(needs[(int)Good.Plank], (int)away.Inventory.GetCountOf(Good.Plank));
        Assert.AreEqual(needs[(int)Good.Stone], (int)away.Inventory.GetCountOf(Good.Stone));
        Assert.AreEqual(5, log.Back[(int)Good.Coal]);
        Assert.AreEqual(0, log.Back[(int)Good.Plank] + log.Back[(int)Good.Stone]);
    }

    // Two allies, each on an island of its own with a harbour and a ship to the other one.
    internal static (OnlineMatch Match, Building[] Harbours, Ship[] Ships) Allies(int[] faces = null)
    {
        var match = Match(coop: true, faces: faces);
        var game = match.Game;
        Assert.IsTrue(game.AreAllies(0, 1));
        var harbours = new Building[2];
        for (uint i = 0; i < 2; i++)
            harbours[i] = Place(game, Building.Type.Harbour, Coast(game, Isle(game, i), 1, near: Castle(game, i).Position)[0], i);
        match.Advance(50);
        var ships = new Ship[2];
        for (uint i = 0; i < 2; i++) ships[i] = Launch(game, game.SeaPlaceOf(harbours[i].Index).Water, owner: i);
        match.Advance(50);
        harbours[0].Inventory.SetCountOf(Good.Steel, 14);
        harbours[1].Inventory.SetCountOf(Good.GoldBar, 14);
        return (match, harbours, ships);
    }

    internal static int[][] TradeOrders(Building[] harbours, Ship[] ships) =>
    [
        [0, 40, 3, (int)ships[0].Index, (int)harbours[0].Index, (int)harbours[1].Index],
        [1, 40, 3, (int)ships[1].Index, (int)harbours[1].Index, (int)harbours[0].Index],
        [1, 40, 7, (int)harbours[1].Index, (int)Good.Steel, 10],
        [0, 40, 7, (int)harbours[0].Index, (int)Good.GoldBar, 8],
    ];

    [TestMethod]
    public void AlliesTradeByShipAndSomebodyComesBackInTheMiddle()
    {
        var (match, harbours, ships) = Allies();
        var game = match.Game;
        foreach (var order in TradeOrders(harbours, ships))
            Assert.IsTrue(match.Apply(order[0], order[1..].Select(n => (uint)n).ToArray()), string.Join(",", order));
        OnlineMatch guest = null;
        int t = 0, returns = 0;
        for (; t < 1800; t++)
        {
            if (harbours[1].Inventory.GetCountOf(Good.Steel) >= 10 && harbours[0].Inventory.GetCountOf(Good.GoldBar) >= 8) break;
            // Leaves, and comes back while a ship is under way with goods aboard.
            if (ships.Any(s => s.Phase == ShipPhase.Sailing && s.Loaded > 0) && t % 20 == 0)
            {
                guest = OnlineMatch.Create(1, Seed, null, null, 2, 2, 5, [40, 40, 30, 30], [30, 30], SeafaringTests.Rules, true, archipelago: true);
                Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)));
                returns++;
            }
            match.Advance(50);
            if (guest == null) continue;
            guest.Advance(50);
            Assert.AreEqual(match.Checksum(), guest.Checksum(), $"{t}");
        }
        Note($"allies: {harbours[1].Inventory.GetCountOf(Good.Steel)} steel and {harbours[0].Inventory.GetCountOf(Good.GoldBar)} gold bars exchanged after {t} s, {returns} returns under way");
        Assert.AreEqual(10u, harbours[1].Inventory.GetCountOf(Good.Steel));
        Assert.AreEqual(8u, harbours[0].Inventory.GetCountOf(Good.GoldBar));
        Assert.IsGreaterThan(0, returns);
    }
}
