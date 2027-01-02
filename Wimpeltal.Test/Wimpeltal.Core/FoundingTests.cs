using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.SeafaringTests;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

// Rule 73: a ship carries knights and goods to a free coast and founds a harbour there.
[TestClass]
public class FoundingTests
{
    // A ship at the home quay with everything for a harbour and two knights.
    internal static (Ship Ship, Building Home) Colonists(OnlineMatch match)
    {
        var game = match.Game;
        var home = Place(game, Building.Type.Harbour, Coast(game, Isle(game, 0), 1, near: Castle(game, 0).Position)[0]);
        match.Advance(200);
        var store = home.Inventory;
        store.SetCountOf(Good.Plank, 10);
        store.SetCountOf(Good.Stone, 10);
        store.SetCountOf(Good.Sword, 2);
        store.SetCountOf(Good.Shield, 2);
        for (int i = 0; i < 2; i++) Assert.IsTrue(store.PromoteSerfToKnight(store.SpawnSerfGeneric()));
        var ship = Launch(game, game.SeaPlaceOf(home.Index).Water);
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, home.Index, 0]));
        foreach (var (kind, count) in new[] { ((uint)Good.Plank, 5u), ((uint)Good.Stone, 4u), ((uint)Ship.Knights, 2u), ((uint)Ship.Goods, 1u) })
            Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, kind, count]));
        Assert.IsFalse(match.Apply(0, [40, 5, ship.Index, (uint)Good.Bread, 2]), "Twelve places.");
        Assert.IsFalse(ship.CanFound);
        match.Advance(4000);
        Assert.AreEqual(11, ship.Loaded);
        Assert.IsTrue(ship.CanFound);
        return (ship, home);
    }

    static int Knights(Game game) => game.Serfs.Count(s => s.Index != 0 && s.Player == 0 && s.IsKnight);

    [TestMethod]
    [DataRow(73)]
    [DataRow(74)]
    public void AShipFoundsAHarbourOnAFreeIsland(int ruleset)
    {
        var match = Match(rules: ruleset);
        var game = match.Game;
        var player = game.GetPlayer(0);
        var (ship, home) = Colonists(match);
        int knights = Knights(game);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var sites = game.FoundingSites(ship);
        Note($"{sites.Count} places for a new harbour in {watch.ElapsedMilliseconds} ms, {sites.Count(s => game.Map.IsleAt(s) == Isle(game, 0))} on the own island");
        Assert.IsGreaterThan(5, sites.Count);
        uint site = sites.First(s => game.Map.IsleAt(s) != Isle(game, 0) && game.Map.IsleAt(s) != Isle(game, 1));
        Assert.IsFalse(match.Apply(1, [40, 10, ship.Index, site, 0]));
        Assert.IsFalse(match.Apply(0, [40, 10, ship.Index, home.Position, 0]), "Own land.");
        Assert.IsTrue(match.Apply(0, [40, 10, ship.Index, site, 0]));
        int boards = ship.Cargo[(int)Good.Plank];
        OnlineMatch guest = null;
        Building harbour = null;
        int t = 0, knightOnPlank = 0, builderOnPlank = 0;
        for (; t < 2000; t++)
        {
            match.Advance(50);
            if (harbour == null && (harbour = game.GetBuildingAtPosition(site)) != null)
            {
                Note($"landed after {t} s");
                Assert.AreEqual(0u, game.Map.GetOwner(site));
                Assert.IsTrue(ship.Supplying);
                Assert.IsFalse(match.Apply(0, [40, 1, ship.Index, game.SeaPlaceOf(home.Index).Water, 0]), "Not before the goods are ashore.");
            }
            // Rule 74: the knight and the builder are seen on the plank before they stand on the beach.
            if (harbour is { Founded: true } && ship.OnPlank(out int who) is >= 0 and < 1) (who >= 0 ? ref knightOnPlank : ref builderOnPlank)++;
            if (guest != null)
            {
                guest.Advance(50);
                Assert.AreEqual(match.Checksum(), guest.Checksum(), $"{t}");
            }
            // Every stage survives a save and a shared world.
            if (t % 40 == 0 || harbour is { Founded: true } && t % 7 == 0)
            {
                var copy = Reload(game);
                CollectionAssert.AreEqual(game.SeaData(), copy.SeaData(), $"save {t}");
                // The land of a colony counts from the founding on, long before its harbour is finished.
                foreach (uint tile in game.Map.Geometry)
                    Assert.AreEqual(game.Map.HasOwner(tile) ? (int)game.Map.GetOwner(tile) : -1, copy.Map.HasOwner(tile) ? (int)copy.Map.GetOwner(tile) : -1, $"land {t} {tile}");
                Assert.AreEqual(game.GetPlayer(0).LandArea, copy.GetPlayer(0).LandArea, $"land {t}");
                guest = OnlineMatch.Create(1, Seed, null, null, 2, 0, 3, [40, 40], [], ruleset, archipelago: true);
                Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)), $"world {t}");
            }
            if (harbour is { Founded: false, Inventory: not null }) break;
        }
        Note($"harbour after {t} s, {(harbour == null ? "-" : $"{harbour.IsDone} {harbour.Progress} {game.SeaPlaceOf(harbour.Index).Guard} {game.SeaPlaceOf(harbour.Index).Manned}")}");
        Assert.IsTrue(harbour is { IsDone: true, Founded: false });
        Note($"on the plank: knight {knightOnPlank} s, builder {builderOnPlank} s");
        Assert.AreEqual(ruleset >= 74, knightOnPlank > 1);
        Assert.AreEqual(ruleset >= 74, builderOnPlank > 1);
        Assert.IsTrue(game.OpenHarbour(harbour.Index, 0));
        match.Advance(4000);
        var store = harbour.Inventory;
        Assert.IsGreaterThanOrEqualTo(knights, Knights(game), "No knight is lost.");
        Assert.AreEqual(2, game.UnassignedKnights(0).Count(k => k.IdleInStockInventoryIndex == store.Index));
        Assert.AreEqual((uint)(boards - Game.FoundingPlanks), store.GetCountOf(Good.Plank));
        Assert.AreEqual(ship.Partner, harbour.Index, "The ship goes on supplying the new coast.");
        Assert.AreEqual(ship.Home, home.Index);
        Assert.IsTrue(harbour.HasSerf);

        // A house on the new island is built from what the ship brings.
        var beyond = SettlementAdvisor.Evaluate(game, player).Where(h => h.Key == "seaBeyond").ToArray();
        Assert.HasCount(1, beyond);
        Assert.AreEqual(site, beyond[0].Position);
        Assert.IsFalse(SettlementAdvisor.SeaHintDone(game, player, beyond[0]));
        uint gate = game.Map.MoveDownRight(site);
        Building hut = null;
        foreach (uint p in game.Map.Geometry.Where(p => game.CanBuildBuilding(p, Building.Type.Lumberjack, player) && game.Map.IsleAt(p) == game.Map.IsleAt(site))
            .OrderBy(p => game.Map.Distance(p, site)).ThenBy(p => p).ToArray())
        {
            uint flag = game.Map.MoveDownRight(p);
            if (!match.Apply(0, [2, p, (uint)Building.Type.Lumberjack])) continue;
            var house = game.GetBuildingAtPosition(p);
            if (AdvisorPlaythroughTests.RoadTo(game, player, flag, gate) is { } road && game.BuildRoad(road, player)) { hut = house; break; }
            match.Apply(0, [6, p, house.Index]);
        }
        Assert.IsNotNull(hut);
        Assert.IsFalse(SettlementAdvisor.Evaluate(game, player).Any(h => h.Key == "seaBeyond"));
        for (t = 0; t < 2500 && !(hut.IsDone && hut.HasSerf); t++)
        {
            match.Advance(50);
            foreach (var good in new[] { Good.Plank, Good.Stone }) home.Inventory.SetCountOf(good, Math.Max(4, home.Inventory.GetCountOf(good)));
        }
        Note($"first house over there after {t} s, settlers {store.AvailableWorkerCount}");
        Assert.IsTrue(hut.IsDone && hut.HasSerf);
    }

    [TestMethod]
    [DataRow(73)]
    [DataRow(74)]
    public void AFoundingThatIsGivenUpLosesNobody(int ruleset)
    {
        var match = Match(rules: ruleset);
        var game = match.Game;
        var (ship, _) = Colonists(match);
        uint site = game.FoundingSites(ship).First(s => game.Map.IsleAt(s) != Isle(game, 0) && game.Map.IsleAt(s) != Isle(game, 1));
        Assert.IsTrue(match.Apply(0, [40, 10, ship.Index, site, 0]));
        for (int t = 0; t < 900 && game.GetBuildingAtPosition(site) == null; t++) match.Advance(50);
        var harbour = game.GetBuildingAtPosition(site);
        Assert.IsNotNull(harbour);
        match.Advance(1500);
        var knights = game.Serfs.Where(s => s.Index != 0 && s.Player == 0 && s.IsKnight).Select(s => s.Index).ToList();
        Assert.IsTrue(match.Apply(0, [6, site, harbour.Index]));
        Assert.AreNotEqual(ShipPhase.Docked, ship.Phase);
        match.Advance(3000);
        Assert.IsTrue(knights.All(k => game.GetSerf(k) is { Player: 0, IsKnight: true }));
        Assert.IsFalse(game.Map.HasOwner(site));
        Assert.IsTrue(ship.Sail(game.SeaPlaces[0].Water));
        Assert.IsNotNull(Reload(game));
    }

    static Game Reload(Game game)
    {
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        return HeadlessGame.Load(new MemoryStream(save.ToArray()));
    }
}
