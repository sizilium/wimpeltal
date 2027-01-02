using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.SeafaringTests;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

// Rule 73: what an independent review of the seafaring found.
[TestClass]
public class SeaReviewTests
{
    static Game Reload(Game game)
    {
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        return HeadlessGame.Load(new MemoryStream(save.ToArray()));
    }

    static OnlineMatch Guest(OnlineMatch match)
    {
        var guest = OnlineMatch.Create(1, Seed, null, null, 2, 0, 3, [40, 40], [], SeafaringTests.Rules, archipelago: true);
        Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)));
        return guest;
    }

    static int People(Game game) => game.Serfs.Count(s => s.Index != 0 && s.Player == 0);

    static uint FreeSite(Game game, Ship ship) => game.FoundingSites(ship).First(s => game.Map.IsleAt(s) != Isle(game, 0) && game.Map.IsleAt(s) != Isle(game, 1));

    [TestMethod]
    public void TheSlipOfAYardIsTheSameAfterLoadingAndInASharedWorld()
    {
        var match = Match();
        var game = match.Game;
        var map = game.Map;
        int yards = 0;
        foreach (uint p in map.Geometry)
        {
            if (yards == 41) break;
            if (!game.CanBuildLarge(p) || game.GetLevelingHeight(p) < 0 || game.PlanSeaHouse(p, Building.Type.Shipyard, null) == null) continue;
            uint level = (uint)game.GetLevelingHeight(p);
            if (game.PlaceBuilding(p, Building.Type.Shipyard, game.GetPlayer(0)) is not { } yard || game.SeaPlaceOf(yard.Index) == null) continue;
            yards++;
            // The digger changes the ground beside the slip.
            for (uint i = 0; i < 7; i++) map.SetHeight(map.PositionAddSpirally(p, i), level);
        }
        string Quays(Game g) => string.Join(" ", g.Map.Quays.OrderBy(q => q.Key));
        Assert.IsGreaterThan(20, yards);
        Assert.AreEqual(Quays(game), Quays(Reload(game)));
        var guest = Guest(match);
        Assert.AreEqual(Quays(game), Quays(guest.Game));
        Assert.AreEqual(match.Checksum(), guest.Checksum());
        game.Map.Quays.Remove(game.Map.Quays.Keys.First());
        game.SeaPlaces[0].Course ^= 1;
        Assert.AreNotEqual(match.Checksum(), guest.Checksum());
    }

    [TestMethod]
    public void KnightsAtSeaStayAboardWhenTheirHarbourIsGone()
    {
        foreach (bool fire in new[] { false, true })
        {
            var match = Match();
            var game = match.Game;
            var (ship, home) = FoundingTests.Colonists(match);
            var troops = ship.Troops.ToArray();
            Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, SailingTests.OpenSea(game).Tile, 0]));
            match.Advance(600);
            if (fire) home.BurnUp(); else Assert.IsTrue(match.Apply(0, [6, home.Position, home.Index]));
            for (int t = 0; t < 120; t++)
            {
                match.Advance(50);
                CollectionAssert.AreEqual(troops, ship.Troops);
                Assert.IsTrue(troops.All(k => game.GetSerf(k).SerfState == Serf.State.Aboard), $"{t} {fire}");
            }
        }
    }

    [TestMethod]
    public void TheDamageOfAQuayIsSavedAndShared()
    {
        var match = Match();
        var game = match.Game;
        var (home, _) = TwoHarbours(game);
        string before = match.Checksum();
        game.RamHouse(home.Index, 2, 1);
        int damage = home.SiegeDamage;
        Assert.IsGreaterThan(0, damage);
        Assert.AreNotEqual(before, match.Checksum());
        Assert.AreEqual(damage, Reload(game).GetBuilding(home.Index).SiegeDamage);
        var guest = Guest(match);
        Assert.AreEqual(damage, guest.Game.GetBuilding(home.Index).SiegeDamage);
        // Also while it is being repaired.
        Assert.IsTrue(match.Apply(0, [39, 10, home.Index, home.Position]));
        Assert.IsTrue(guest.Apply(0, [39, 10, home.Index, home.Position]));
        Assert.AreEqual(damage, Reload(game).GetBuilding(home.Index).SiegeDamage);
        for (int t = 0; t < 60; t++)
        {
            match.Advance(50);
            guest.Advance(50);
            Assert.AreEqual(match.Checksum(), guest.Checksum(), $"{t}");
        }
    }

    [TestMethod]
    public void AnotherShipGoesOnWhereTheFirstWentDown()
    {
        var match = Match();
        var game = match.Game;
        var (ship, home) = FoundingTests.Colonists(match);
        uint site = FreeSite(game, ship);
        Assert.IsTrue(match.Apply(0, [40, 10, ship.Index, site, 0]));
        for (int t = 0; t < 900 && game.GetBuildingAtPosition(site) == null; t++) match.Advance(50);
        match.Advance(100);
        var harbour = game.GetBuildingAtPosition(site);
        ship.Hurt(3, 0);
        match.Advance(50 * 60);
        Assert.IsTrue(harbour.Founded);
        var lost = game.SeaPlaceOf(harbour.Index);
        Note($"stranded: ship {lost.Ship}, hints {string.Join(" ", SettlementAdvisor.Evaluate(game, game.GetPlayer(0)).Select(h => h.Key))}");
        Assert.IsTrue(SettlementAdvisor.Evaluate(game, game.GetPlayer(0)).Any(h => h.Key == "seaStranded"));
        var store = home.Inventory;
        foreach (var good in new[] { Good.Plank, Good.Stone }) store.SetCountOf(good, 12);
        foreach (var good in new[] { Good.Sword, Good.Shield }) store.SetCountOf(good, 2);
        for (int i = 0; i < 2; i++) store.PromoteSerfToKnight(store.SpawnSerfGeneric());
        var other = Launch(game, game.SeaPlaceOf(home.Index).Water);
        Assert.IsTrue(match.Apply(0, [40, 9, other.Index, home.Index, 0]));
        match.Advance(100);
        Assert.IsTrue(match.Apply(0, [40, 11, other.Index, 0, 0]));
        for (int t = 0; t < 400 && !other.CanFound; t++) match.Advance(50);
        Assert.IsTrue(other.CanFound);
        match.Advance(3000);
        Assert.Contains(site, game.FoundingSites(other));
        Assert.IsTrue(match.Apply(0, [40, 10, other.Index, site, 0]));
        for (int t = 0; t < 2000 && harbour.Founded; t++)
        {
            match.Advance(50);
            if (t % 200 == 0) Note($"{t}: {other.Phase} at {other.Position} house {other.House}, landfall {other.Landfall}, site {harbour.IsBurning} {harbour.IsDone} {harbour.Progress}, place ship {lost.Ship} guard {lost.Guard} manned {lost.Manned}, planks {harbour.Outstanding(0)}, {string.Join(",", game.Serfs.Where(s => s.Index != 0 && s.Player == 0 && game.Map.IsleAt(s.Position) == game.Map.IsleAt(site)).Select(s => s.SerfType + "/" + s.SerfState))}");
        }
        Assert.IsTrue(harbour is { IsDone: true, Founded: false });
        Assert.IsNotNull(Reload(game));
    }

    [TestMethod]
    public void TheFirstTwoShipsNeedNoFinishedHarbour()
    {
        var match = Match();
        var game = match.Game;
        var player = game.GetPlayer(0);
        var coast = Coast(game, Isle(game, 0), 6, near: Castle(game, 0).Position);
        var yard = Place(game, Building.Type.Shipyard, coast.First(p => game.PlanSeaHouse(p, Building.Type.Shipyard, null) != null));
        Assert.AreEqual(0, game.ShipObstacle(player), "No harbour at all.");
        bool Jost(string key) => SettlementAdvisor.Evaluate(game, player).Any(h => h.Key == key);
        // The castle has to stand before Jost says anything.
        match.Advance(3000);
        Assert.IsTrue(Jost("seaOrder"));
        Ship Build()
        {
            Assert.IsTrue(match.Apply(0, [40, 0, yard.Index, 0, 0]));
            var ship = game.Ships[^1];
            ship.Works.Boards = ship.Works.Steel = 0;
            ship.Works.Work = 100;
            for (int t = 0; t < 120 && !ship.Built; t++) match.Advance(50);
            Assert.IsTrue(ship.Built);
            return ship;
        }
        var first = Build();
        match.Advance(3000);
        Assert.AreEqual(ShipPhase.Anchored, first.Phase);
        Assert.IsFalse(Jost("seaFirst"), "There is no quay to equip it at.");
        Assert.AreEqual(2, game.ShipObstacle(player), "One ship for every harbour.");
        var harbour = Place(game, Building.Type.Harbour, coast.First(p => game.Map.Distance(p, yard.Position) >= 9 && game.PlanSeaHouse(p, Building.Type.Harbour, null) != null));
        for (int t = 0; t < 400 && first.Phase != ShipPhase.Docked; t++) match.Advance(50);
        Assert.AreEqual(ShipPhase.Docked, first.Phase, "It moors by itself as soon as there is a quay.");
        Assert.AreEqual(harbour.Index, first.House);
        Assert.AreEqual(2, game.ShipObstacle(player), "The first harbour belongs to the first ship.");
        // The second harbour brings the second ship, and a ship on the slip counts.
        var other = Place(game, Building.Type.Harbour, Coast(game, FreeIsle(game), 1)[0]);
        Assert.AreEqual(0, game.ShipObstacle(player));
        Assert.IsTrue(match.Apply(0, [40, 0, yard.Index, 0, 0]));
        Assert.AreEqual(2, game.ShipObstacle(player));
        Assert.IsTrue(match.Apply(0, [40, 6, game.Ships[^1].Index, 0, 0]));
        var second = Build();
        // Whoever loses a harbour keeps the ships and builds no new one.
        Assert.IsTrue(game.DemolishBuilding(other.Position, player));
        match.Advance(50);
        Assert.AreEqual(2, game.ShipCount(player.Index));
        Assert.AreEqual(2, game.ShipObstacle(player));
        // What has sunk can always be replaced.
        second.Hurt(3, 0);
        Assert.AreEqual(2, game.ShipObstacle(player));
        first.Hurt(3, 0);
        Assert.AreEqual(0, game.ShipObstacle(player));
    }

    [TestMethod]
    public void GoldOnTheSeabedCountsNoMore()
    {
        var match = Match();
        var game = match.Game;
        var (home, _) = TwoHarbours(game);
        var ship = Launch(game, game.SeaPlaceOf(home.Index).Water);
        uint before = game.GoldTotal;
        game.AddGoldTotal(6);
        ship.Cargo[(int)Good.GoldBar] = 6;
        ship.Hurt(3, 0);
        // Half of it floats for a while, and only the other half is lost at once.
        Assert.AreEqual(before + 3, game.GoldTotal);
        foreach (var other in game.Ships) Assert.AreSame(ship, other);
        match.Advance(50 * (Game.FloatSeconds + 3));
        Assert.AreEqual(before, game.GoldTotal);
    }

    [TestMethod]
    public void LoadingAndUnloadingPeopleMakesNobody()
    {
        var match = Match();
        var game = match.Game;
        var (home, _) = TwoHarbours(game);
        match.Advance(5);
        var ship = Launch(game, game.SeaPlaceOf(home.Index).Water);
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, home.Index, 0]));
        var same = Guest(match);
        for (int i = 0; i < 10; i++)
        {
            Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, 32, 3]));
            match.Advance(600);
            Assert.AreEqual(3, ship.Settlers);
            Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, 32, 0]));
            match.Advance(600);
            Assert.AreEqual(0, ship.Settlers);
        }
        same.Advance(12000);
        Note($"people after ten times aboard and ashore {People(game)}, without a ship {People(same.Game)}");
        Assert.IsLessThanOrEqualTo(People(same.Game) + 3, People(game));
    }

    [TestMethod]
    public void NobodyStaysAboardAWreckWhenThereIsNoStoreLeft()
    {
        var match = Match();
        var game = match.Game;
        var (ship, home) = FoundingTests.Colonists(match);
        var troops = ship.Troops.ToArray();
        Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, SailingTests.OpenSea(game).Tile, 0]));
        match.Advance(600);
        foreach (var house in game.Buildings.Where(b => b.Index != 0 && b.Player == 0 && b.Inventory != null).ToArray()) house.BurnUp();
        Assert.IsNull(game.NearestStore(0, ship.Position));
        ship.Hurt(3, 0);
        match.Advance(50 * 30);
        Assert.IsFalse(game.Serfs.Any(s => s.Index != 0 && s.Player == 0 && s.SerfState == Serf.State.Aboard));
        Assert.IsTrue(troops.All(k => !game.Ships.Any(s => s.Troops.Contains(k))));
        Assert.IsNotNull(Reload(game));
    }

    [TestMethod]
    public void AShipDoesNotWaitForEverForATakenBerth()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(5);
        foreach (var good in new[] { Good.Plank, Good.Stone }) home.Inventory.SetCountOf(good, 14);
        Assert.IsTrue(match.Apply(0, [40, 7, away.Index, (uint)Good.Plank, 9]));
        // Somebody leaves a ship at the far quay and never comes back for it.
        var idle = Launch(game, game.SeaPlaceOf(away.Index).Water);
        Assert.IsTrue(match.Apply(0, [40, 9, idle.Index, away.Index, 0]));
        match.Advance(200);
        idle.Auto = false;
        var ship = Launch(game, game.SeaPlaceOf(home.Index).Water);
        bool told = false;
        for (int t = 0; t < 900 && !told; t++)
        {
            match.Advance(50);
            if (t % 5 == 0) told = SettlementAdvisor.Evaluate(game, game.GetPlayer(0)).Any(h => h.Key == "seaQueue" && h.Subject == ship.Index && h.Position == ship.Position);
        }
        Assert.AreEqual(away.Index, ship.Partner);
        Assert.IsTrue(told, "The player learns why nothing moves.");
        // A second harbour on the same island solves it without a word.
        Note($"away {away.Position}, isle {game.Map.IsleAt(away.Position)}");
        var second = Place(game, Building.Type.Harbour, Coast(game, game.Map.IsleAt(away.Position), 1, near: game.Map.Geometry
            .Where(p => game.Map.IsleAt(p) == game.Map.IsleAt(away.Position)).OrderByDescending(p => game.Map.Distance(p, away.Position)).First())[0]);
        Assert.AreNotEqual(away.Index, second.Index);
        match.Advance(5);
        for (int t = 0; t < 900 && second.Inventory.GetCountOf(Good.Plank) == 0; t++) match.Advance(50);
        Assert.AreEqual(second.Index, ship.Partner);
        Assert.IsGreaterThan(0u, second.Inventory.GetCountOf(Good.Plank));
    }

    [TestMethod]
    public void ABerthCanBeMadeForAlongTheQuay()
    {
        int berths = 0, closed = 0, lanes = 0;
        double worst = 0;
        foreach (int size in new[] { 3, 5 })
        {
            var game = OnlineMatch.Create(0, Seed, null, null, 2, 0, size, [40, 40], [], SeafaringTests.Rules, archipelago: true).Game;
            var map = game.Map;
            var deep = map.Geometry.Where(p => map.IsDeep(p) && map.WatersAt(p) == map.LargestWaters).ToArray();
            foreach (uint p in map.Geometry)
            {
                if (p % 23 != 0 || !game.CanBuildLarge(p) || game.PlanSeaHouse(p, Building.Type.Harbour, null) is not { } site) continue;
                berths++;
                uint lane = game.LaneOf(p, site.Water, site.Course);
                if (lane != Ship.None && map.IsDeep(lane)) lanes++;
                if (Fairway.Open(map, site.Water, site.Course)) continue;
                closed++;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Assert.IsNull(Fairway.Find(map, deep[deep.Length / 2], 0, site.Water, null, site.Course));
                worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds);
            }
        }
        Note($"{berths} berths, {lanes} with a lane beside them, {closed} closed along the quay, worst search in vain {worst:0.0} ms");
        Assert.IsLessThan(berths / 5, closed);
        Assert.IsLessThan(2.0, worst);
    }
}
