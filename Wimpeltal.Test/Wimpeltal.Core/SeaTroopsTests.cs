using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.SeafaringTests;
using static Wimpeltal.Test.Core.LandingTests;
using Good = Wimpeltal.Resource.Type;
using House = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

// Rule 75: knights and archers cross the sea on the routes of the ships, by the choice of the military menu.
[TestClass]
public class SeaTroopsTests
{
    static (OnlineMatch M, Building Home, Building Away, Ship Ship) Route(int rules = 75)
    {
        var m = Match(rules: rules);
        var g = m.Game;
        var (home, away) = TwoHarbours(g);
        Assert.IsTrue(Until(m, 60, () => home.Inventory != null && away.Inventory != null));
        var ship = Launch(g, g.SeaPlaceOf(home.Index).Water);
        ship.SetOut(home.Index, away.Index);
        return (m, home, away, ship);
    }

    static Serf[] Barracks(Game g, Building harbour, params int[] ranks) => ranks.Select(rank =>
    {
        var knight = g.CreateSerf();
        knight.Player = harbour.Player;
        g.AddKnight(knight);
        knight.SerfType = (Serf.Type)((int)Serf.Type.Knight0 + rank);
        knight.Muster(harbour.Inventory, harbour.Position);
        return knight;
    }).ToArray();

    static int[] Ranks(Game g, Building harbour) => g.StoredKnights(harbour).Select(k => (int)k.SerfType - (int)Serf.Type.Knight0).OrderBy(r => r).ToArray();

    static string State(Game g, Ship s, Building a, Building b) =>
        $"{s.Phase} house {s.House} stay {s.Stay} troops {s.Troops.Count}/{s.KnightsWanted} archers {s.Archers}/{s.ArchersWanted} home {g.MenReady(a, 0)},{g.MenReady(a, 1)} away {g.MenReady(b, 0)},{g.MenReady(b, 1)}";

    // Rule 76: "send away" at home also brings the knights of the castle to a harbour that asks for them, and no more than that.
    [TestMethod]
    [DataRow(75, 0)]
    [DataRow(76, 4)]
    public void AHarbourThatSendsAwayIsFilledFromTheCastle(int rules, int arrive)
    {
        var (m, home, away, ship) = Route(rules);
        var g = m.Game;
        var castle = g.StandingCastle(g.GetPlayer(0));
        g.GetPlayer(0).SetCastleKnightsWanted(1);
        foreach (var k in g.UnassignedKnights(0).ToArray()) { k.SerfType = Serf.Type.Dead; g.DeleteSerf(k); }
        foreach (var b in new[] { home, away }) Assert.AreEqual(rules == 76, m.Apply(0, [40, 7, b.Index, Ship.Watch, 0]));
        IslandWarehouseTests.Connect(m, castle, home);
        Barracks(g, castle, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4);
        Assert.IsTrue(m.Apply(0, [40, 7, home.Index, Ship.Knights, SeaPlace.SendOut]));
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Knights, 4]));
        Until(m, 900, () => g.MenReady(away, 0) >= 4);
        m.Advance(60000);
        Assert.AreEqual(arrive, g.MenReady(away, 0), State(g, ship, home, away));
        Assert.AreEqual(0, ship.Troops.Count, State(g, ship, home, away));
        g.Close();
    }

    // Rule 76: six knights guard every harbour unless the player says otherwise. Nobody has to ask for them,
    // no ship takes them, and a post with a man in it does not get them either.
    [TestMethod]
    public void TheWatchStaysInTheHarbour()
    {
        var (m, home, away, ship) = Route(76);
        var g = m.Game;
        var castle = g.StandingCastle(g.GetPlayer(0));
        Barracks(g, castle, Enumerable.Repeat(1, 20).ToArray());
        IslandWarehouseTests.Connect(m, castle, home);
        Assert.IsTrue(Until(m, 1500, () => g.MenReady(away, 0) == 6 && g.MenReady(home, 0) == 6), State(g, ship, home, away));
        m.Advance(60000);
        Assert.AreEqual(6, g.MenReady(away, 0), State(g, ship, home, away));
        var post = Place(g, House.Tower, Enumerable.Range(3, 400).Select(i => g.Map.PositionAddSpirally(away.Position, (uint)i))
            .First(p => g.Map.IsleAt(p) == g.Map.IsleAt(away.Position) && g.CanBuildBuilding(p, House.Tower, g.GetPlayer(0))));
        Assert.IsTrue(post.Deserted && g.LetsKnightGo(away.Inventory, post), "an empty post comes first");
        post.KnightRequestGranted();
        Assert.IsFalse(g.LetsKnightGo(away.Inventory, post), "the watch stays");
        Barracks(g, away, 2);
        Assert.IsTrue(g.LetsKnightGo(away.Inventory, post), "whoever is more goes to the post");
        Assert.IsFalse(m.Apply(0, [40, 7, away.Index, Ship.Watch, 7]));
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Watch, 2]));
        Assert.AreEqual(2, g.WatchOf(g.SeaPlaceOf(away.Index)));
        byte[] sea = g.SeaData();
        g.RestoreSea(sea);
        Assert.AreEqual(2, g.WatchOf(g.SeaPlaceOf(away.Index)));
        Assert.AreEqual(6, g.WatchOf(g.SeaPlaceOf(home.Index)));
        CollectionAssert.AreEqual(sea, g.SeaData());
        g.Close();
    }

    // Rule 76: a ship on its route goes for settlers as soon as the island lacks them, without any goods to carry.
    [TestMethod]
    public void TheShipFetchesSettlersByItself()
    {
        var (m, home, away, ship) = Route(76);
        var g = m.Game;
        foreach (var k in g.UnassignedKnights(0).ToArray()) { k.SerfType = Serf.Type.Dead; g.DeleteSerf(k); }
        Assert.IsTrue(Until(m, 900, () => ship.Phase == ShipPhase.Docked && ship.House == away.Index && ship.Settlers == 0), State(g, ship, home, away));
        // Nobody is left here: everyone has found work.
        while (away.Inventory.CallOutSerf(Serf.Type.Generic) is { } man)
        {
            man.SerfType = Serf.Type.Dead;
            g.DeleteSerf(man);
        }
        Assert.IsGreaterThan(0, g.SettlersNeeded(away.Index, null));
        Assert.IsTrue(Until(m, 600, () => away.Inventory.AvailableWorkerCount > 0), State(g, ship, home, away));
        g.Close();
    }

    [TestMethod]
    [DataRow(AttackOrder.Strongest, 3, 4)]
    [DataRow(AttackOrder.Middle, 1, 2)]
    [DataRow(AttackOrder.Weakest, 0, 1)]
    public void TheMilitaryMenuSaysWhoGoes(object order, int low, int high)
    {
        var (m, home, away, ship) = Route();
        var g = m.Game;
        g.GetPlayer(0).AttackPriority = (AttackOrder)order;
        // The castle has nobody to spare, so the choice is among these five.
        foreach (var k in g.UnassignedKnights(0).ToArray()) { k.SerfType = Serf.Type.Dead; g.DeleteSerf(k); }
        Barracks(g, home, 0, 1, 2, 3, 4);
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Knights, 2]));
        Assert.IsTrue(Until(m, 900, () => g.MenReady(away, 0) == 2), State(g, ship, home, away));
        // The castle may let go of another strong one meanwhile.
        var ranks = Ranks(g, away);
        Assert.IsTrue(ranks[0] >= low && ranks[1] <= high, string.Join(",", ranks));
        m.Advance(20000);
        Assert.AreEqual(2, g.MenReady(away, 0), State(g, ship, home, away));
        g.Close();
    }

    [TestMethod]
    public void AHarbourHoldsSixKnightsAndThreeArchers()
    {
        var (m, home, away, ship) = Route();
        var g = m.Game;
        Assert.IsFalse(m.Apply(0, [40, 7, away.Index, Ship.Knights, 7]));
        Assert.IsFalse(m.Apply(0, [40, 7, away.Index, Ship.Bows, 4]));
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Knights, 6]));
        foreach (uint n in new uint[] { 1, 3 })
        {
            Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Bows, n]));
            Assert.AreEqual((int)n, g.SeaPlaceOf(away.Index).Garrison[1], "one by one");
        }
        var castle = g.Buildings.First(b => b.Player == 0 && b.BuildingType == Building.Type.Castle);
        Assert.IsTrue(g.BuildRoad(AdvisorPlaythroughTests.RoadTo(g, g.GetPlayer(0), g.Map.MoveDownRight(home.Position), g.Map.MoveDownRight(castle.Position)), g.GetPlayer(0)));
        // Nine come home: six stay in the harbour, the others walk on to the castle. Nobody is lost.
        Barracks(g, home, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Knights, 0]));
        int all = g.UnassignedKnights(0).Count();
        Assert.IsTrue(Until(m, 1500, () => g.MenReady(home, 0) == 6), State(g, ship, home, away));
        Assert.IsTrue(Until(m, 1500, () => g.UnassignedKnights(0).Count() >= all), $"{all} {g.UnassignedKnights(0).Count()}");
        m.Advance(5000);
        Assert.AreEqual(6, g.MenReady(home, 0));
        g.Close();
    }

    [TestMethod]
    public void AHarbourSendsItsKnightsBack()
    {
        var (m, home, away, ship) = Route();
        var g = m.Game;
        int AtHome() => g.UnassignedKnights(0).Count(k => g.Map.IsleAt(g.GetBuilding(g.GetInventory(k.IdleInStockInventoryIndex).Building).Position) == Isle(g, 0));
        int before = AtHome();
        Barracks(g, away, 1, 2, 3);
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Knights, SeaPlace.SendOut]));
        Assert.IsTrue(Until(m, 1200, () => g.MenReady(away, 0) == 0 && ship.Troops.Count == 0), State(g, ship, home, away));
        Assert.IsTrue(AtHome() >= before + 3, $"{before} {AtHome()}");
        g.Close();
    }

    [TestMethod]
    public void ArchersOfTheReserveManAGalleryOverThere()
    {
        var (m, home, away, ship) = Route();
        var g = m.Game;
        var lord = g.GetPlayer(0);
        for (int i = 0; i < 4; i++) lord.ReturnGuard(new BowKit((uint)(i * 4), 0));
        int reserve = lord.BowReserveCount;
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Bows, 2]));
        int seen = 0;
        Assert.IsTrue(Until(m, 1500, () => { seen = System.Math.Max(seen, ship.Crew.Count(a => a.Aboard)); return g.MenReady(away, 1) == 2 && away.AllArchers.All(a => a.AtHome); }), State(g, ship, home, away));
        Assert.AreEqual(2, seen);
        Assert.AreEqual(reserve - 2, lord.BowReserveCount);
        // Nobody is lost or doubled by a save, and both copies go on alike.
        var guest = Guest(75);
        Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(m)));
        Assert.AreEqual(2, guest.Game.SeaPlaceOf(away.Index).Garrison[1]);
        for (int i = 0; i < 40; i++) { m.Advance(50); guest.Advance(50); }
        Assert.AreEqual(m.Checksum(), guest.Checksum());
        guest.Game.Close();
        // Sent home again they join the reserve of the castle.
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Bows, SeaPlace.SendOut]));
        Assert.IsTrue(Until(m, 1800, () => lord.BowReserveCount == reserve), State(g, ship, home, away) + " reserve " + lord.BowReserveCount);
        g.Close();
    }

    [TestMethod]
    public void MenLoadedByHandGoToTheOtherEndOfTheRoute()
    {
        var (m, home, away, ship) = Route();
        var g = m.Game;
        Barracks(g, home, 2, 2, 2);
        Assert.IsTrue(Until(m, 300, () => ship.Ready), State(g, ship, home, away));
        Assert.IsTrue(m.Apply(0, [40, 4, ship.Index, 0, 0]));
        Assert.IsTrue(m.Apply(0, [40, 5, ship.Index, Ship.Knights, 3]));
        Assert.IsTrue(Until(m, 300, () => ship.Troops.Count == 3), State(g, ship, home, away));
        Assert.IsTrue(m.Apply(0, [40, 3, ship.Index, home.Index, away.Index]));
        Assert.IsTrue(Until(m, 900, () => g.MenReady(away, 0) == 3), State(g, ship, home, away));
        g.Close();
    }

    [TestMethod]
    public void TooFewMenForBothEndsDoNotTravelForEver()
    {
        var (m, home, away, ship) = Route();
        var g = m.Game;
        foreach (var k in g.UnassignedKnights(0).ToArray()) { k.SerfType = Serf.Type.Dead; g.DeleteSerf(k); }
        Barracks(g, home, 1, 1, 1, 1);
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Knights, 4]));
        Assert.IsTrue(Until(m, 900, () => ship.Troops.Count > 0), State(g, ship, home, away));
        Assert.IsTrue(m.Apply(0, [40, 7, home.Index, Ship.Knights, 4]));
        Assert.IsTrue(Until(m, 1200, () => ship.Troops.Count == 0 && g.MenReady(home, 0) + g.MenReady(away, 0) >= 4), State(g, ship, home, away));
        int aboard = 0;
        Until(m, 600, () => { aboard += ship.Troops.Count; return false; });
        Assert.AreEqual(0, aboard, State(g, ship, home, away));
        g.Close();
    }

    [TestMethod]
    public void ArchersAtSeaOutliveTheirHarbour()
    {
        var (m, home, away, ship) = Route();
        var g = m.Game;
        var lord = g.GetPlayer(0);
        for (int i = 0; i < 4; i++) lord.ReturnGuard(new BowKit((uint)(i * 4), 0));
        Assert.IsTrue(m.Apply(0, [40, 7, away.Index, Ship.Bows, 2]));
        Assert.IsTrue(Until(m, 1500, () => ship.Phase == ShipPhase.Sailing && ship.Crew.Count(a => a.Aboard) == 2), State(g, ship, home, away));
        home.BurnUp();
        Assert.AreEqual(2, ship.Crew.Count(a => a.Aboard));
        Assert.IsTrue(ship.Crew.All(a => a.Home == away));
        g.Close();
    }

    [TestMethod]
    public void OlderMatchesKnowNoGarrison()
    {
        var (m, home, away, ship) = Route(74);
        var bytes = m.Game.SeaData();
        Assert.AreEqual(8, bytes[0]);
        Assert.IsFalse(m.Apply(0, [40, 7, away.Index, Ship.Knights, 2]));
        CollectionAssert.AreEqual(bytes, m.Game.SeaData());
        m.Game.Close();
    }
}
