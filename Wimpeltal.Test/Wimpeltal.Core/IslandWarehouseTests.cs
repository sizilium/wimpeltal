using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.SeafaringTests;
using static Wimpeltal.Test.Core.LandingTests;
using Good = Wimpeltal.Resource.Type;
using House = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

// Rule 75: a second island with a warehouse beside the harbour. The sites come first, the ship gets what is left.
[TestClass]
public class IslandWarehouseTests
{
    // Install a gate worker as on capture. Build real roads and let the simulation staff them.
    static void Staff(Game g, Building b)
    {
        b.Update(g.Tick);
        g.GetPlayer(b.Player).SpawnSerfGeneric().TakeGate(b);
        var f = g.GetFlag(b.FlagIndex);
        f.SetHasInventory();
        f.SetAcceptsResources(true);
        f.SetAcceptsSerfs(true);
    }

    static uint Inland(Game g, Building b) => g.Map.Isles[g.Map.IsleAt(b.Position)].Tiles
        .Where(p => g.Map.Distance(p, b.Position) is >= 4 and <= 25 && g.CanBuildLarge(p)
            && g.Map.GetObject(p) == Map.Object.None && g.Map.Paths(p) == 0
            && g.Map.CanBuildFlagGround(g.Map.MoveDownRight(p)))
        .OrderBy(p => g.Map.Distance(p, b.Position)).ThenBy(p => p).First();

    static (OnlineMatch m, Building home, Building q, Building w) Island(bool road = true, int rules = 75)
    {
        var m = Match(rules: rules);
        var g = m.Game;
        var (home, q) = TwoHarbours(g);
        Staff(g, home);
        Staff(g, q);
        Assert.IsTrue(g.IsOutpost(q.Index));
        var w = Place(g, House.Stock, Inland(g, q));
        Staff(g, w);
        Assert.IsFalse(g.IsOutpost(q.Index));
        Assert.IsTrue(g.IsColony(q.Index));
        if (road) Connect(m, q, w);
        return (m, home, q, w);
    }

    internal static void Connect(OnlineMatch m, Building a, Building b)
    {
        var g = m.Game;
        var map = g.Map;
        foreach (var p in map.Isles[map.IsleAt(a.Position)].Tiles)
            if (map.Distance(p, a.Position) < 24) map.SetOwner(p, 0);
        var road = AdvisorPlaythroughTests.RoadTo(g, g.GetPlayer(0), map.MoveDownRight(a.Position), map.MoveDownRight(b.Position));
        Assert.IsNotNull(road, $"road {a.Position} to {b.Position}");
        Assert.IsTrue(g.BuildRoad(road, g.GetPlayer(0)));
        Assert.IsTrue(Until(m, 150, () => g.SupplyStores(g.GetFlag(a.FlagIndex), out _, out _, staffedOnly: true)
            .Any(i => i == b.Inventory) || !b.HasInventory() && g.SupplyStores(g.GetFlag(b.FlagIndex), out _, out _, staffedOnly: true).Contains(a.Inventory)));
    }

    static void Mode(OnlineMatch m, Building b, Good good, int mode) =>
        Assert.IsTrue(m.Apply(0, [34, b.Inventory.Index, (uint)good, (uint)mode]));

    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)]
    public void TheSiteGetsItsBoardsBeforeTheShip(int warehouse)
    {
        // Sent from the quay, asked for at home, and a site beside it that needs three of them.
        var (m, home, q, w) = Island();
        var g = m.Game;
        var site = g.PlaceBuilding(Inland(g, q), House.Sawmill, g.GetPlayer(0));
        site.DoneLeveling();
        Connect(m, q, site);
        Mode(m, q, Good.Plank, 2);
        if (warehouse == 1) Mode(m, w, Good.Plank, 1);
        w.Inventory.SetCountOf(Good.Plank, 4);
        var ship = Launch(g, g.SeaPlaceOf(home.Index).Water);
        ship.SetOut(home.Index, q.Index);
        m.Advance(15000);
        Assert.AreEqual(0u, Player.GetMaterialsToDeliver(site, 0));
        g.Close();
    }

    [TestMethod]
    public void WithoutAShipNothingLeavesTheWarehouse()
    {
        var (m, home, q, w) = Island();
        var g = m.Game;
        Mode(m, q, Good.Coal, 2);
        q.Inventory.SetCountOf(Good.Coal, 2);
        w.Inventory.SetCountOf(Good.Coal, 9);
        m.Advance(8000);
        Assert.AreEqual(2u, q.Inventory.GetCountOf(Good.Coal));
        Assert.AreEqual(9u, w.Inventory.GetCountOf(Good.Coal));
        // With a route it goes home, all of it.
        var ship = Launch(g, g.SeaPlaceOf(home.Index).Water);
        ship.SetOut(home.Index, q.Index);
        Assert.IsTrue(Until(m, 1600, () => home.Inventory.GetCountOf(Good.Coal) == 11));
        g.Close();
    }

    // Rule 76: geologists idle in the castle over the sea do not keep the island from having its own.
    [TestMethod]
    [DataRow(75, false)]
    [DataRow(76, true)]
    public void TheWarehouseOfAnIslandSendsItsOwnGeologist(int rules, bool sent)
    {
        var (m, home, q, w) = Island(rules: rules);
        var g = m.Game;
        m.Advance(3000);
        var owner = g.GetPlayer(0);
        var castle = g.StandingCastle(owner);
        for (int i = g.GetPlayerSerfs(owner).Count(s => s.SerfType == Serf.Type.Geologist); i < g.GeologistLimit(owner); i++)
        {
            var man = castle.Inventory.SpawnSerfGeneric();
            man.SerfType = Serf.Type.Geologist;
        }
        uint site = Enumerable.Range(1, 90).Select(i => g.Map.PositionAddSpirally(w.Position, (uint)i)).First(p => g.OwnsSurveyStart(0, p) && g.CanSurvey(p));
        Assert.AreEqual(sent, g.OrderSurvey(owner, site, false, out var geologist) == Game.SurveyResult.Sent);
        if (sent) Assert.AreEqual(g.Map.IsleAt(w.Position), g.Map.IsleAt(geologist.Position));
        g.Close();
    }

    // Rule 76: settlers come from the castle alone, so an island with a warehouse needs the ship for them as well.
    [TestMethod]
    [DataRow(75, false)]
    [DataRow(76, true)]
    public void AnIslandWithAWarehouseStillGetsSettlers(int rules, bool come)
    {
        var (m, home, q, w) = Island(rules: rules);
        var g = m.Game;
        foreach (var store in new[] { q.Inventory, w.Inventory })
            while (store.CallOutSerf(Serf.Type.Generic) is { } man) { man.SerfType = Serf.Type.Dead; g.DeleteSerf(man); }
        var site = g.PlaceBuilding(Inland(g, q), House.Sawmill, g.GetPlayer(0));
        site.DoneLeveling();
        var road = AdvisorPlaythroughTests.RoadTo(g, g.GetPlayer(0), g.Map.MoveDownRight(q.Position), g.Map.MoveDownRight(site.Position));
        Assert.IsTrue(g.BuildRoad(road, g.GetPlayer(0)));
        Assert.IsGreaterThan(0, g.SettlersNeeded(q.Index, null));
        var ship = Launch(g, g.SeaPlaceOf(home.Index).Water);
        ship.SetOut(home.Index, q.Index);
        Assert.AreEqual(come, Until(m, 900, () => ship.Settlers > 0));
        g.Close();
    }

    // Rule 76: a tower that no road reaches lacks its knights for good. They come once and wait in the warehouse.
    [TestMethod]
    public void ATowerWithoutARoadDoesNotDrawKnightsForEver()
    {
        var (m, home, q, w) = Island(rules: 76);
        var g = m.Game;
        var tower = Place(g, House.Tower, Enumerable.Range(30, 900).Select(i => g.Map.PositionAddSpirally(q.Position, (uint)i))
            .First(p => g.Map.IsleAt(p) == g.Map.IsleAt(q.Position) && g.CanBuildBuilding(p, House.Tower, g.GetPlayer(0))));
        for (int i = 0; i < 45; i++) { var k = g.CreateSerf(); k.Player = 0; g.AddKnight(k); k.SerfType = Serf.Type.Knight0; k.Muster(home.Inventory, home.Position); }
        var ship = Launch(g, g.SeaPlaceOf(home.Index).Water);
        ship.SetOut(home.Index, q.Index);
        int Over() => g.UnassignedKnights(0).Count(k => k.IdleInStockInventoryIndex == q.Inventory.Index || k.IdleInStockInventoryIndex == w.Inventory.Index);
        m.Advance(60000);
        int then = Over();
        Assert.IsGreaterThanOrEqualTo(6, then);
        m.Advance(40000);
        Assert.AreEqual(then, Over(), $"tower lacks {tower.KnightsMissing}");
        Assert.IsLessThanOrEqualTo(6 + tower.KnightsMissing, then);
        g.Close();
    }

    // Rule 76: a site whose builder is gone for good asks again.
    [TestMethod]
    [DataRow(75, false)]
    [DataRow(76, true)]
    public void ASiteAsksAgainWhenItsBuilderIsGone(int rules, bool again)
    {
        var (m, home, q, w) = Island(rules: rules);
        var g = m.Game;
        var site = g.PlaceBuilding(Inland(g, q), House.Sawmill, g.GetPlayer(0));
        site.DoneLeveling();
        site.SerfRequestGranted();
        Connect(m, q, site);
        m.Advance(9000);
        Assert.AreEqual(again, site.HasSerf || !site.SerfRequested ||
            g.Serfs.Any(s => s.SerfType == Serf.Type.Builder && s.IsRelatedTo(site.FlagIndex, Direction.None)));
        g.Close();
    }

    // Rule 76: what is unloaded by hand goes past a full quay to the warehouse.
    [TestMethod]
    [DataRow(75, true)]
    [DataRow(76, true)]
    [DataRow(76, false)]
    public void WhatIsUnloadedByHandPassesAFullQuay(int rules, bool road)
    {
        var (m, home, q, w) = Island(road, rules);
        var g = m.Game;
        m.Advance(3000);
        var ship = Launch(g, g.SeaPlaceOf(q.Index).Water);
        ship.Auto = false;
        Assert.IsTrue(m.Apply(0, [40, 9, ship.Index, q.Index, 0]));
        for (int i = 0; i < 600 && !ship.Ready; i++) m.Advance(500);
        Assert.IsTrue(ship.Ready);
        foreach (var good in new[] { Good.Plank, Good.Stone, Good.Steel })
        {
            q.Inventory.SetCountOf(good, 16);
            Assert.IsTrue(m.Apply(0, [40, 7, q.Index, (uint)good, 16]));
        }
        ship.Cargo[(int)Good.Coal] = ship.Plan[(int)Good.Coal] = 4;
        uint before = w.Inventory.GetCountOf(Good.Coal);
        Assert.IsTrue(m.Apply(0, [40, 5, ship.Index, (uint)Good.Coal, 1]));
        for (int i = 0; i < 400; i++) m.Advance(500);
        bool passes = rules == 76 && road;
        Assert.AreEqual(passes ? 1 : 4, ship.Cargo[(int)Good.Coal]);
        if (passes) Assert.AreEqual(before + 3, w.Inventory.GetCountOf(Good.Coal), "all of it is in the warehouse");
        g.Close();
    }

    [TestMethod]
    public void AWarehouseWithoutARoadDoesNotCount()
    {
        var (m, home, q, w) = Island(false);
        var g = m.Game;
        var site = g.PlaceBuilding(Inland(g, q), House.Sawmill, g.GetPlayer(0));
        site.DoneLeveling();
        Connect(m, q, site);
        int need = g.SeaDemand(q.Index)[(int)Good.Plank];
        Assert.IsGreaterThan(0, need);
        w.Inventory.SetCountOf(Good.Plank, 20);
        Assert.AreEqual(need, g.SeaDemand(q.Index)[(int)Good.Plank]);
        g.Close();
    }

    [TestMethod]
    public void AWishComesFromTheWarehouseAndNotAlsoByShip()
    {
        var (m, home, q, w) = Island();
        var g = m.Game;
        w.Inventory.SetCountOf(Good.Coal, 6);
        home.Inventory.SetCountOf(Good.Coal, 6);
        Assert.IsTrue(m.Apply(0, [40, 7, q.Index, (uint)Good.Coal, 6]));
        var ship = Launch(g, g.SeaPlaceOf(home.Index).Water);
        ship.SetOut(home.Index, q.Index);
        for (int i = 0; i < 500; i++)
        {
            m.Advance(50);
            Assert.AreEqual(0, ship.Cargo[(int)Good.Coal]);
        }
        Assert.AreEqual(6u, q.Inventory.GetCountOf(Good.Coal));
        Assert.AreEqual(6u, home.Inventory.GetCountOf(Good.Coal));
        g.Close();
    }

    [TestMethod]
    public void WhatTheQuayRefusesGoesBackHome()
    {
        var m = Match(rules: 75);
        var g = m.Game;
        var (home, q) = TwoHarbours(g);
        m.Advance(5);
        var ship = Launch(g, g.SeaPlaceOf(q.Index).Water);
        ship.Dock(q.Index);
        ship.SetOut(home.Index, q.Index);
        ship.Cargo[(int)Good.Plank] = 1;
        ship.KeepCargo();
        Mode(m, q, Good.Plank, 1);
        uint before = home.Inventory.GetCountOf(Good.Plank);
        m.Advance(400);
        Assert.AreEqual(0u, q.Inventory.GetCountOf(Good.Plank));
        Assert.IsTrue(Until(m, 400, () => home.Inventory.GetCountOf(Good.Plank) > before || ship.Cargo[(int)Good.Plank] == 0));
        Assert.AreEqual(0u, q.Inventory.GetCountOf(Good.Plank));
        g.Close();
    }

    [TestMethod]
    public void AtHomeTheSiteKeepsTheLastStone()
    {
        var m = Match(rules: 75);
        var g = m.Game;
        var (h, q) = TwoHarbours(g);
        Staff(g, h);
        Staff(g, q);
        var site = g.PlaceBuilding(Inland(g, h), House.Sawmill, g.GetPlayer(0));
        site.DoneLeveling();
        Connect(m, h, site);
        Assert.IsTrue(m.Apply(0, [40, 7, q.Index, (uint)Good.Stone, 6]));
        var ship = Launch(g, g.SeaPlaceOf(h.Index).Water);
        ship.Dock(h.Index);
        ship.SetOut(h.Index, q.Index);
        foreach (var store in g.Inventories.Where(s => s.Player == 0)) store.SetCountOf(Good.Stone, 0);
        h.Inventory.SetCountOf(Good.Stone, 1);
        ship.Update(1, true);
        Assert.AreEqual(0, ship.Plan[(int)Good.Stone]);
        g.Close();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoIsCalledBackAtTheGateTurnsRound(bool guarded)
    {
        var m = Ready(75);
        var g = m.Game;
        var q = Place(g, House.Harbour, Coast(g, FreeIsle(g), 1)[0], 1);
        m.Advance(200);
        if (guarded)
        {
            q.Inventory.SetCountOf(Good.Sword, 1);
            q.Inventory.SetCountOf(Good.Shield, 1);
            Assert.IsTrue(q.Inventory.PromoteSerfToKnight(q.Inventory.SpawnSerfGeneric()));
        }
        var s = Launch(g, HomeWater(g));
        Embark(g, s, 1);
        var k = g.GetSerf(s.Troops.Single());
        Assert.IsTrue(m.Apply(0, [40, 13, s.Index, q.Position, 0]));
        var atGate = guarded ? Serf.State.KnightEngagingBuilding : Serf.State.KnightOccupyEnemyBuilding;
        for (int i = 0; i < 45000 && k.SerfState != atGate; i++) m.Advance(1);
        Assert.AreEqual(atGate, k.SerfState);
        Assert.AreEqual(1u, q.Player);
        Assert.IsTrue(m.Apply(0, [40, 14, s.Index, 0, 0]));
        Assert.IsTrue(s.Recall);
        Assert.IsTrue(Until(m, 400, () => s.Troops.Contains(k.Index)));
        Assert.AreEqual(1u, q.Player);
        g.Close();
    }
}
