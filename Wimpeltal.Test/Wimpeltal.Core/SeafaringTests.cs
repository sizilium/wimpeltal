using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

// Rule 73: fairway, yard, ships and harbours.
[TestClass]
public class SeafaringTests
{
    internal static void Note(string text)
    {
        Console.WriteLine(text);
        if (Environment.GetEnvironmentVariable("SEA_NOTES") is { } file) File.AppendAllText(file, text + "\n");
    }

    internal const string Seed = "4518273645182736";

    // The sea is tested with the newest rules. SEA_RULES=73 runs the same tests with older ones.
    internal static readonly int Rules = int.TryParse(Environment.GetEnvironmentVariable("SEA_RULES"), out int rules) ? rules : 75;

    internal static OnlineMatch Match(int seat = 0, int? rules = null, bool coop = false, string seed = Seed, int[] faces = null)
    {
        int ruleset = rules ?? Rules;
        var match = OnlineMatch.Create(seat, seed, null, null, 2, coop ? 2 : 0, coop ? 5 : 3, coop ? [40, 40, 30, 30] : [40, 40], coop ? [30, 30] : [], ruleset, coop,
            characters: faces == null ? null : new int[faces.Length], faces: faces, archipelago: true);
        Assert.IsNotNull(match);
        for (uint i = 0; i < 2; i++)
        {
            uint site = ruleset >= 73 ? match.Game.HomeSite(match.Game.GetPlayer(i)) : match.Sites[(int)i];
            Assert.IsTrue(match.Apply((int)i, [1, site]));
        }
        match.Advance(50);
        return match;
    }

    internal static Building Place(Game game, Building.Type type, uint at, uint owner = 0)
    {
        var house = game.PlaceBuilding(at, type, game.GetPlayer(owner));
        Assert.IsNotNull(house);
        house.DoneLeveling();
        while (!house.IsDone) house.BuildProgress();
        for (uint i = 0; i < 7; i++) game.Map.SetOwner(game.Map.PositionAddSpirally(at, i), owner);
        return house;
    }

    // Places for a house at the sea on one island, each apart from the others.
    internal static List<uint> Coast(Game game, int isle, int count, int apart = 9, uint near = Ship.None)
    {
        var found = new List<uint>();
        foreach (uint p in game.Map.Isles[isle].Tiles.OrderBy(p => near == Ship.None ? 0 : game.Map.Distance(p, near)).ThenBy(p => p))
        {
            if (!game.CanBuildLarge(p) || game.Map.GetObject(p) != Map.Object.None || game.Map.Paths(p) != 0 ||
                !game.Map.CanBuildFlagGround(game.Map.MoveDownRight(p)) ||
                found.Any(f => game.Map.Distance(f, p) < apart) || game.SeaFront(p, null) == Ship.None) continue;
            found.Add(p);
            if (found.Count == count) break;
        }
        return found;
    }

    internal static Building Castle(Game game, uint owner) => game.Buildings.First(b => b.Index != 0 && b.Player == owner && b.BuildingType == Building.Type.Castle);
    internal static int Isle(Game game, uint owner) => game.Map.IsleAt(Castle(game, owner).Position);
    internal static int FreeIsle(Game game) => game.Map.Isles.Where(i => Enumerable.Range(0, 2).All(o => Isle(game, (uint)o) != i.Id))
        .OrderByDescending(i => i.Tiles.Length).First(i => Coast(game, i.Id, 1).Count == 1).Id;

    internal static (Building Home, Building Away) TwoHarbours(Game game)
    {
        var castle = Castle(game, 0);
        var home = Place(game, Building.Type.Harbour, Coast(game, Isle(game, 0), 1, near: castle.Position)[0]);
        var away = Place(game, Building.Type.Harbour, Coast(game, FreeIsle(game), 1)[0]);
        Assert.IsNotNull(game.SeaPlaceOf(home.Index), "home");
        Assert.IsNotNull(game.SeaPlaceOf(away.Index), "away");
        return (home, away);
    }

    internal static Ship Launch(Game game, uint at, int course = 0, uint owner = 0)
    {
        // At a berth a ship lies along the quay.
        if (game.SeaPlaces.Find(p => p.Water == at) is { } place) course = place.Course;
        var ship = game.AddShip(owner, at, course);
        return ship;
    }

    internal static int Total(Game game, Good good) => game.Inventories.Sum(s => (int)s.GetCountOf(good)) + game.Ships.Sum(s => s.Cargo[(int)good]);

    [TestMethod]
    public void JostFindsTheWayToTheSeaFromEveryCastle()
    {
        int coast = 0, hut = 0, far = 0, most = 0;
        for (int size = 3; size <= 7; size++)
            for (int n = 0; n < 4; n++)
            {
                var match = OnlineMatch.Create(0, $"86677158874362{size}{n + 1}", null, null, 2, 0, size, [40, 40], [], 73, archipelago: true);
                var game = match.Game;
                var player = game.GetPlayer(0);
                uint home = game.HomeSite(player);
                Assert.IsTrue(game.BuildCastle(home, player));
                if (SettlementAdvisor.Coast(game, player, Building.Type.Harbour, home) is { } quay)
                {
                    coast++;
                    far = System.Math.Max(far, game.Map.Distance(home, quay));
                }
                else
                {
                    hut++;
                    // Each hut of his advice brings the border closer, and soon there is room for a harbour.
                    int huts = 0;
                    for (; SettlementAdvisor.Coast(game, player, Building.Type.Harbour, home) == null; huts++)
                    {
                        Assert.IsLessThan(3, huts, $"{size} {n}: no coast");
                        var at = SettlementAdvisor.Outpost(game, player, home);
                        Assert.IsNotNull(at, $"{size} {n}");
                        LandingTests.Post(game, at.Value, 1, 0);
                    }
                    most = System.Math.Max(most, huts);
                }
                game.Close();
            }
        Note($"harbour at once {coast}, guard hut first {hut}, at most {most}, farthest {far}");
        // At least three castles of four have a place for a harbour from the beginning.
        Assert.IsGreaterThan(14, coast);
    }

    [TestMethod]
    public void TheFairwayLeadsRoundEveryIsland()
    {
        var game = Match().Game;
        var map = game.Map;
        int checkedWays = 0;
        foreach (var a in map.Isles)
            foreach (var b in map.Isles)
            {
                if (a.Id >= b.Id || Coast(game, a.Id, 1) is not [var p] || Coast(game, b.Id, 1) is not [var q]) continue;
                uint from = game.SeaFront(p, null), to = game.SeaFront(q, null);
                if (from == to) continue;
                var way = Fairway.Find(map, from, 0, to);
                Assert.IsNotNull(way, $"{a.Id} {b.Id}");
                Assert.AreEqual(to, way[^1]);
                uint at = from;
                int course = 0, sharp = 0;
                foreach (uint next in way)
                {
                    int d = Fairway.CourseTo(map, at, next);
                    Assert.IsTrue(d >= 0 && map.IsDeep(next));
                    Assert.IsFalse(map.AcrossTheSea(at, next));
                    if (Math.Abs(Fairway.Turn(course, d)) > 1) sharp++;
                    course = d;
                    at = next;
                }
                Assert.IsLessThanOrEqualTo(2, sharp, $"{a.Id} {b.Id}");
                checkedWays++;
            }
        Assert.IsGreaterThan(5, checkedWays);
    }

    [TestMethod]
    public void TheQuayTakesOnlyWhatFits()
    {
        var game = Match().Game;
        var (home, _) = TwoHarbours(game);
        game.Update();
        var store = home.Inventory;
        Assert.IsNotNull(store);
        Assert.AreEqual(16, game.HarbourRoom(store, Good.Plank));
        store.SetCountOf(Good.Plank, 16);
        Assert.AreEqual(0, game.HarbourRoom(store, Good.Plank));
        store.SetCountOf(Good.Coal, 16);
        store.SetCountOf(Good.IronOre, 16);
        // Eight places stay free for building materials and food.
        Assert.AreEqual(0, game.HarbourRoom(store, Good.GoldOre));
        store.SetCountOf(Good.IronOre, 8);
        Assert.AreEqual(8, game.HarbourRoom(store, Good.GoldOre));
        store.SetCountOf(Good.IronOre, 16);
        store.SetCountOf(Good.Plank, 8);
        Assert.AreEqual(8, game.HarbourRoom(store, Good.Plank));
        Assert.AreEqual(8, game.HarbourRoom(store, Good.Stone));
    }

    [TestMethod]
    public void TheAutopilotSuppliesAnIslandAndBringsGoodsBack()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(5);
        Assert.IsTrue(game.IsOutpost(away.Index));
        Assert.IsFalse(game.IsOutpost(home.Index));
        home.Inventory.SetCountOf(Good.Plank, 12);
        home.Inventory.SetCountOf(Good.Stone, 12);
        away.Inventory.SetCountOf(Good.IronOre, 10);
        Assert.IsTrue(match.Apply(0, [40, 7, away.Index, (uint)Good.Plank, 10]));
        Assert.IsTrue(match.Apply(0, [40, 7, away.Index, (uint)Good.Stone, 6]));
        Assert.IsTrue(match.Apply(0, [40, 7, home.Index, (uint)Good.IronOre, 8]));
        Assert.IsFalse(match.Apply(0, [40, 7, home.Index, (uint)Good.IronOre, 17]));
        int boards = Total(game, Good.Plank), ore = Total(game, Good.IronOre);
        var ship = Launch(game, game.SeaPlaceOf(home.Index).Water);
        int voyages = 0, most = 0;
        uint house = 0;
        for (int t = 0; t < 60000; t++)
        {
            match.Advance(1);
            most = Math.Max(most, ship.Loaded);
            Assert.IsLessThanOrEqualTo(Ship.Hold, ship.Loaded);
            Assert.AreEqual(ore, Total(game, Good.IronOre));
            if (ship.Phase == ShipPhase.Docked && ship.House != house) { voyages++; house = ship.House; }
        }
        Note($"{ship.Phase} at {ship.House} of {home.Index},{away.Index} waiting {ship.Waiting} stay {ship.Stay} settlers {ship.Settlers}/{ship.SettlersWanted} lift {ship.Lift} route {ship.Route.Count} cargo {string.Join(",", ship.Cargo)} plan {string.Join(",", ship.Plan)}");
        Note($"{voyages} landings, most aboard {most}; away {away.Inventory.GetCountOf(Good.Plank)} boards, settlers {away.Inventory.AvailableWorkerCount}");
        Assert.AreEqual(boards, Total(game, Good.Plank));
        Assert.AreEqual(10u, away.Inventory.GetCountOf(Good.Plank));
        Assert.AreEqual(6u, away.Inventory.GetCountOf(Good.Stone));
        Assert.AreEqual(10u, home.Inventory.GetCountOf(Good.IronOre), "Eight are wanted, and nobody over there needs the other two.");
        Assert.IsGreaterThan(0u, away.Inventory.AvailableWorkerCount);
        // Everything is delivered: the ship rests instead of sailing to and fro.
        Assert.IsLessThanOrEqualTo(6, voyages);
    }

    [TestMethod]
    public void TwoFullHarboursDoNotBlockEachOther()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(5);
        foreach (var (store, goods) in new[] { (home.Inventory, new[] { Good.Plank, Good.Stone, Good.Bread }), (away.Inventory, new[] { Good.Fish, Good.Meat, Good.Steel }) })
            foreach (var good in goods) store.SetCountOf(good, 16);
        foreach (var good in new[] { Good.Plank, Good.Stone }) Assert.IsTrue(match.Apply(0, [40, 7, away.Index, (uint)good, 10]));
        foreach (var good in new[] { Good.Fish, Good.Meat }) Assert.IsTrue(match.Apply(0, [40, 7, home.Index, (uint)good, 10]));
        Launch(game, game.SeaPlaceOf(home.Index).Water);
        match.Advance(150000);
        Assert.AreEqual(10u, away.Inventory.GetCountOf(Good.Plank));
        Assert.AreEqual(10u, away.Inventory.GetCountOf(Good.Stone));
        Assert.AreEqual(10u, home.Inventory.GetCountOf(Good.Fish));
        Assert.AreEqual(10u, home.Inventory.GetCountOf(Good.Meat));
        Assert.IsLessThanOrEqualTo(Game.HarbourSpace, Game.HarbourStock(home.Inventory, out _));
        Assert.IsLessThanOrEqualTo(Game.HarbourSpace, Game.HarbourStock(away.Inventory, out _));
    }

    static Game Reload(Game game)
    {
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        return HeadlessGame.Load(new MemoryStream(save.ToArray()));
    }

    [TestMethod]
    public void ASaveAndASharedWorldContinueAlike()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        var yard = Place(game, Building.Type.Shipyard, Coast(game, Isle(game, 0), 40, 3).First(p => game.Map.Distance(p, home.Position) >= 9 && game.PlanSeaHouse(p, Building.Type.Shipyard, null) != null));
        match.Advance(5);
        foreach (var good in new[] { Good.Plank, Good.Stone, Good.Bread }) home.Inventory.SetCountOf(good, 14);
        match.Apply(0, [40, 7, away.Index, (uint)Good.Plank, 9]);
        match.Apply(0, [40, 7, away.Index, (uint)Good.Bread, 9]);
        Launch(game, game.SeaPlaceOf(home.Index).Water);
        Assert.IsTrue(match.Apply(0, [40, 0, yard.Index, 0, 0]));
        Assert.IsFalse(match.Apply(0, [40, 0, yard.Index, 0, 0]), "One ship at a time.");
        for (int part = 0; part < 12; part++)
        {
            match.Advance(700);
            var bytes = game.SeaData();
            CollectionAssert.AreEqual(bytes, Reload(game).SeaData(), $"save {part}");
            var guest = OnlineMatch.Create(1, Seed, null, null, 2, 0, 3, [40, 40], [], Rules, archipelago: true);
            Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)), $"world {part}");
            CollectionAssert.AreEqual(bytes, guest.Game.SeaData());
            Assert.AreEqual(match.Checksum(), guest.Checksum());
            if (part % 4 != 1) continue;
            var host = OnlineMatch.Create(0, Seed, null, null, 2, 0, 3, [40, 40], [], Rules, archipelago: true);
            Assert.IsTrue(MatchSnapshot.Restore(host, MatchSnapshot.Write(match)));
            host.Advance(3000);
            guest.Advance(3000);
            Assert.AreEqual(host.Checksum(), guest.Checksum(), $"{part}");
        }
    }

    static Building Order(OnlineMatch match, Building.Type type, uint near = Ship.None)
    {
        var game = match.Game;
        var player = game.GetPlayer(0);
        var castle = Castle(game, 0);
        uint gate = game.Map.MoveDownRight(castle.Position);
        if (near == Ship.None) near = castle.Position;
        foreach (uint p in game.Map.Geometry.Where(p => game.CanBuildBuilding(p, type, player)).OrderBy(p => game.Map.Distance(p, near)).ThenBy(p => p))
        {
            if (!match.Apply(0, [2, p, (uint)type])) continue;
            var house = game.GetBuildingAtPosition(p);
            if (AdvisorPlaythroughTests.RoadTo(game, player, game.Map.MoveDownRight(p), gate) is { } road && game.BuildRoad(road, player)) return house;
            Assert.IsTrue(match.Apply(0, [6, p, house.Index]));
            match.Advance(3000);
        }
        return null;
    }

    [TestMethod]
    public void AYardBuildsAndLaunchesAShipFromGoodsOfTheCastle()
    {
        {
            var match = Match();
            var game = match.Game;
            var player = game.GetPlayer(0);
            var castle = Castle(game, 0);
            // The land of the castle reaches a place for a harbour. Guard huts make room for the yard.
            Assert.IsTrue(game.Map.Geometry.Any(p => game.CanBuildBuilding(p, Building.Type.Harbour, player)));
            var shores = Coast(game, Isle(game, 0), 2, 13, castle.Position);
            var hut = Order(match, Building.Type.Hut, shores[0]);
            Assert.IsNotNull(hut, "hut");
            Assert.IsNotNull(Order(match, Building.Type.Hut, shores[1]), "second hut");
            for (uint o = 0; o < 2; o++)
            {
                var home = Castle(game, o).Position;
                var tiles = game.Map.Isles[Isle(game, o)].Tiles.Where(p => game.CanBuildLarge(p)).ToArray();
                foreach (var type in new[] { Building.Type.Harbour, Building.Type.Shipyard })
                {
                    var good = tiles.Where(p => game.PlanSeaHouse(p, type, null) != null).ToArray();
                    Note($"  realm {o}: {tiles.Length} large plots, {good.Length} for a {type}, by course {string.Join(" ", good.GroupBy(p => game.PlanSeaHouse(p, type, null).Course).OrderBy(g => g.Key).Select(g => g.Key + ":" + g.Count()))}, nearest {string.Join(" ", good.Select(p => game.Map.Distance(p, home)).Order().Take(6))}");
                }
            }
            int t = 0;
            while (!hut.IsActive && t++ < 1500) match.Advance(50);
            Note($"hut after {t} s, {game.Map.Geometry.Count(p => game.CanBuildBuilding(p, Building.Type.Harbour, player))} places for a harbour");
            for (t = 0; t < 1500 && game.GetPlayerBuildings(player).Any(b => b.BuildingType == Building.Type.Hut && !b.IsActive); t++) match.Advance(50);
            Note($"second hut after {t} s, {game.Map.Geometry.Count(p => game.CanBuildBuilding(p, Building.Type.Harbour, player))} places for a harbour, {game.Map.Geometry.Count(p => game.CanBuildBuilding(p, Building.Type.Shipyard, player))} for a yard");
            // The yard needs the rarer ground.
            var yard = Order(match, Building.Type.Shipyard);
            Note($"{game.Map.Geometry.Count(p => game.CanBuildBuilding(p, Building.Type.Harbour, player))} places for a harbour remain");
            var harbour = Order(match, Building.Type.Harbour);
            Assert.IsNotNull(yard, "yard");
            Assert.IsNotNull(harbour, "harbour");
            Assert.IsFalse(match.Apply(0, [40, 0, yard.Index, 0, 0]));
            t = 0;
            while ((!yard.IsDone || !harbour.IsDone || !yard.HasSerf || harbour.Inventory == null) && t++ < 2000) match.Advance(50);
            Note($"both houses after {t} s");
            Assert.AreEqual(0, game.ShipObstacle(player), $"{yard.IsDone} {harbour.IsDone}");
            uint boards = game.GetResourceAmountInInventories(player, Good.Plank), steel = game.GetResourceAmountInInventories(player, Good.Steel);
            Assert.IsTrue(match.Apply(0, [40, 0, yard.Index, 0, 0]));
            var ship = game.Ships[0];
            var said = new List<string>();
            void Listen() { foreach (var h in SettlementAdvisor.Evaluate(game, game.GetPlayer(0))) if (SettlementAdvisor.IsSeaHint(h.Key) && !said.Contains(h.Key)) { said.Add(h.Key); Assert.IsFalse(SettlementAdvisor.SeaHintDone(game, game.GetPlayer(0), h), h.Key); } }
            int Letters() { int n = 0; while (game.GetPlayer(0).HasAnyNotification) if (game.GetPlayer(0).PopNotification() is { NotificationType: Notification.Type.NewStock, Data: 3 }) n++; return n; }
            Letters();
            for (t = 0; ship.Phase == ShipPhase.Building && t < 3000; t++)
            {
                match.Advance(50);
                if (t % 5 == 0) Listen();
                if (t % 60 == 0 && ship.Works != null) Note($"  {t} s: {ship.Works.Boards} boards and {ship.Works.Steel} steel missing, {ship.Works.Work} %");
            }
            Note($"ship after {t} s");
            Assert.AreEqual(ShipPhase.Launching, ship.Phase);
            // The letter came while the last piece was being built in, in time to watch.
            Assert.IsTrue(Letters() is 1);
            Assert.AreEqual(boards - 12, game.GetResourceAmountInInventories(player, Good.Plank));
            Assert.AreEqual(steel - 3, game.GetResourceAmountInInventories(player, Good.Steel));
            for (t = 0; ship.Phase == ShipPhase.Launching && t < 60; t++) { match.Advance(50); if (t % 5 == 0) Listen(); }
            Assert.IsTrue(ship.Built);
            Assert.AreEqual(2, game.ShipObstacle(player), "One harbour, one ship.");
            // A new ship moors at the only quay by itself and can be equipped there with one order.
            for (t = 0; ship.Phase != ShipPhase.Docked && t < 300; t++) match.Advance(50);
            Assert.AreEqual(ShipPhase.Docked, ship.Phase);
            Listen();
            Note("Jost says " + string.Join(", ", said));
            CollectionAssert.AreEqual(new[] { "seaLaunch", "seaFirst" }, said);
            Assert.IsTrue(match.Apply(0, [40, 11, ship.Index, 0, 0]));
            for (t = 0; !(ship.CanFound && ship.Loaded == Ship.Hold) && t < 900; t++) match.Advance(50);
            Note($"equipped for a new island after {t} s: {ship.Cargo[(int)Good.Plank]} boards, {ship.Cargo[(int)Good.Stone]} stones, {ship.Troops.Count} knights, {ship.Settlers} settlers, lies at {ship.Position}, next foreign coast {game.FoundingSites(ship).First(s => game.Map.IsleAt(s) != Isle(game, 0))}");
            Assert.HasCount(2, ship.Troops);
            match.Advance(3000);
            Assert.HasCount(2, ship.Troops);
            Assert.IsFalse(game.UnassignedKnights(0).Any(k => k.IdleInStockInventoryIndex == harbour.Inventory.Index), "No knight too many sets out.");
            Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, Ship.Knights, 0]));
            match.Advance(500);
            Assert.IsEmpty(ship.Troops);
            Assert.AreEqual(2, game.UnassignedKnights(0).Count(k => k.IdleInStockInventoryIndex == harbour.Inventory.Index));
            // The yard burns: a finished ship sails on, its slip is free ground again.
            Assert.IsTrue(match.Apply(0, [6, yard.Position, yard.Index]));
            Assert.IsNull(game.SeaPlaceOf(yard.Index));
            Assert.HasCount(1, game.Ships);
            Assert.AreEqual(1, game.ShipObstacle(player));
        }
    }

    [TestMethod]
    public void EarlierRulesKnowNoSeafaring()
    {
        var match = OnlineMatch.Create(0, Seed, null, null, 2, 0, 3, [40, 40], [], 72, island: true);
        Assert.IsTrue(match.Apply(0, [1, match.Sites[0]]));
        Assert.IsFalse(match.Game.SeafaringUnlocked);
        foreach (uint kind in new[] { (uint)Building.Type.Harbour, (uint)Building.Type.Shipyard })
            foreach (uint p in match.Game.Map.Geometry)
                Assert.IsFalse(match.Apply(0, [2, p, kind]));
        Assert.IsFalse(match.Apply(0, [40, 0, 1, 0, 0]));
        Assert.IsFalse(match.Game.HasSeafaring);
    }
}
