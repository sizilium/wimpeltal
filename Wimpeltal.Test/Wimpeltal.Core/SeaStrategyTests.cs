using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

// Rule 73: rivals take to the sea when their island is not enough, and only then.
[TestClass]
public partial class SeaStrategyTests
{
    static Game World(string seed, uint size = 3, bool isles = true, bool island = true, uint skill = 40, int realms = 2, int? rules = null)
    {
        var faces = new[] { PlayerFace.LadyAmalie, PlayerFace.Kallina, PlayerFace.Balduin };
        var roster = Enumerable.Range(0, realms).Select(i => new PlayerInfo(faces[i], PlayerInfo.PlayerColors[i], skill, 20)).ToArray();
        var random = new Random(seed);
        var game = new GameInfo(random, size, roster) { Island = island, Archipelago = isles }.Instantiate(null, null, random);
        game.RulesV73 = (rules ?? SeafaringTests.Rules) >= 73;
        game.RulesV74 = (rules ?? SeafaringTests.Rules) >= 74;
        game.RulesV75 = (rules ?? SeafaringTests.Rules) >= 75;
        game.RulesV76 = (rules ?? SeafaringTests.Rules) >= 76;
        return game;
    }

    const string Seed = "4518273645182736";

    static void Run(Game game, int minutes, Func<bool> until = null)
    {
        uint end = game.GameTime + (uint)minutes * 60;
        while (game.GameTime < end && until?.Invoke() != true) game.Update();
    }

    static byte[] Bytes(Game game)
    {
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        return save.ToArray();
    }

    // The first lines in which two saves differ.
    static string Difference(Game a, Game b)
    {
        string[] x = System.Text.Encoding.ASCII.GetString(Bytes(a)).Split('\n'), y = System.Text.Encoding.ASCII.GetString(Bytes(b)).Split('\n');
        return string.Join(" ", x.Zip(y).Where(p => p.First != p.Second).Take(6).Select(p => $"[{p.First.Trim()} | {p.Second.Trim()}]")) + (x.Length == y.Length ? "" : " length");
    }

    static int Home(Game game, uint owner) => SeaStrategy.HomeIsle(game.GetPlayer(owner));
    static IEnumerable<Building> Houses(Game game, uint owner) => game.Buildings.Where(b => b.Index != 0 && b.Player == owner && b.IsDone && !b.IsBurning);
    static Building Colony(Game game, uint owner) => Houses(game, owner)
        .FirstOrDefault(b => b.BuildingType == Works.Harbour && game.Map.IsleAt(b.Position) != Home(game, owner));
    static Building HomeHarbour(Game game, uint owner) => Houses(game, owner)
        .FirstOrDefault(b => b.BuildingType == Works.Harbour && game.Map.IsleAt(b.Position) == Home(game, owner));

    // The harbour rounds to pairs. Every order has to change something, or it would be sent again at every review.
    [TestMethod]
    public void AStockIsAskedForOnlyOnce()
    {
        var random = new Random("4518273645182736");
        var roster = new[] { PlayerFace.Frollin, PlayerFace.Kallina }.Select((face, i) => new PlayerInfo(face, PlayerInfo.PlayerColors[i], i == 0 ? 40u : 25u, 20)).ToArray();
        var game = new GameInfo(random, 4, roster) { Island = true, Archipelago = true }.Instantiate(null, null, random);
        SeaStrategy.StockOrders = 0;
        int orders = 0;
        string Stocks() => string.Join(" ", game.SeaPlaces.Select(p => $"{p.House}:{string.Join(",", p.Wanted)}"));
        string before = Stocks();
        while (game.GameTime < 110 * 60)
        {
            game.Update();
            if (SeaStrategy.StockOrders == orders) { if (game.SeaPlaces.Count != 0) before = Stocks(); continue; }
            orders = SeaStrategy.StockOrders;
            string now = Stocks();
            Assert.AreNotEqual(before, now, $"order {orders} in minute {game.GameTime / 60} changed nothing");
            before = now;
        }
        Assert.IsGreaterThan(3, orders);
        Assert.IsTrue(game.SeaPlaces.All(p => p.Wanted.All(n => n % 2 == 0)));
        game.Close();
    }

    [TestMethod]
    public void TheBetterAndTheKeenerGoToSeaFirst()
    {
        foreach (var face in new[] { PlayerFace.Kallina, PlayerFace.HomenDoublehorn })
            for (int skill = 5; skill <= 40; skill += 5)
            {
                Assert.IsLessThanOrEqualTo(SeaStrategy.FirstMinute(skill - 5, face), SeaStrategy.FirstMinute(skill, face));
                Assert.IsGreaterThanOrEqualTo(SeaStrategy.MostColonies(skill - 5, face, 7200), SeaStrategy.MostColonies(skill, face, 7200));
            }
        Assert.IsLessThan(SeaStrategy.FirstMinute(30, PlayerFace.HomenDoublehorn), SeaStrategy.FirstMinute(30, PlayerFace.Kallina));
        Assert.IsGreaterThan(30, SeaStrategy.FirstMinute(5, PlayerFace.Balduin), "A beginner is left alone for a while.");
    }

    [TestMethod]
    public void NobodyBuildsAtTheSeaWhereRoadsLeadEverywhere()
    {
        foreach (bool island in new[] { false, true })
        {
            var game = World(Seed, 4, isles: false, island: island);
            Run(game, 45);
            Assert.IsFalse(SeaStrategy.Sails(game));
            Assert.IsEmpty(game.SeaPlaces);
            Assert.IsEmpty(game.Ships);
            Assert.IsEmpty(game.SeaPlans);
            game.Close();
        }
    }

    [TestMethod]
    public void AnOlderMatchKnowsNoPlansForTheSea()
    {
        var game = World(Seed, rules: 72);
        Run(game, 30);
        Assert.IsEmpty(game.SeaPlans);
        Assert.IsFalse(game.HasSeafaring);
        game.Close();
    }

    [TestMethod]
    public void FromTheYardToASecondIsland()
    {
        var game = World(Seed);
        Run(game, 120, () => Colony(game, 0) != null && Colony(game, 1) != null);
        for (uint p = 0; p < 2; p++)
        {
            Assert.IsNotNull(HomeHarbour(game, p), $"{p} harbour");
            Assert.IsNotNull(Colony(game, p), $"{p} colony");
            Assert.IsTrue(game.Ships.Exists(s => s.Owner == p && s.Built), $"{p} ship");
        }
        SeafaringTests.Note($"both realms hold a second island after {game.GameTime / 60} minutes");
        Run(game, 60, () => Houses(game, 0).Any(b => b.IsMilitary(false) && game.Map.IsleAt(b.Position) != Home(game, 0)));
        Assert.IsTrue(Houses(game, 0).Any(b => b.IsMilitary(false) && game.Map.IsleAt(b.Position) != Home(game, 0)), "A post over there.");
        game.Close();
    }

    [TestMethod]
    public void ALostShipIsReplaced()
    {
        var game = World(Seed);
        Run(game, 90, () => game.Ships.Exists(s => s.Owner == 0 && s.Built));
        var ship = game.Ships.First(s => s.Owner == 0 && s.Built);
        ship.Hurt(Ship.Wrecked, 0);
        Run(game, 3);
        Assert.IsFalse(game.Ships.Contains(ship));
        Run(game, 60, () => game.Ships.Exists(s => s.Owner == 0 && s.Built));
        Assert.IsTrue(game.Ships.Exists(s => s.Owner == 0 && s.Built));
        game.Close();
    }

    [TestMethod]
    public void ALostHarbourAndALostColonyAreBuiltAgain()
    {
        var game = World(Seed);
        Run(game, 120, () => Colony(game, 0) != null);
        Assert.IsTrue(game.DemolishBuilding(HomeHarbour(game, 0).Position, game.GetPlayer(0)));
        Run(game, 60, () => HomeHarbour(game, 0) != null);
        Assert.IsNotNull(HomeHarbour(game, 0));
        foreach (var house in Houses(game, 0).Where(b => game.Map.IsleAt(b.Position) != Home(game, 0)).ToList())
            if (!house.IsBurning) Assert.IsTrue(game.DemolishBuilding(house.Position, game.GetPlayer(0)));
        Run(game, 1);
        Assert.IsNull(Colony(game, 0));
        Run(game, 120, () => Colony(game, 0) != null);
        Assert.IsNotNull(Colony(game, 0));
        game.Close();
    }

    [TestMethod]
    public void TwoRunsAreTheSameAndASaveLosesNothing()
    {
        Game a = World(Seed), b = World(Seed);
        Run(a, 48);
        Run(b, 48);
        Assert.IsNotEmpty(a.SeaPlans);
        Assert.AreEqual("", Difference(a, b));
        // Rivals keep a few thoughts that no save contains, in every world. What they plan at sea is not among them.
        var loaded = HeadlessGame.Load(new MemoryStream(Bytes(a)));
        Assert.AreEqual("", Difference(a, loaded));
        CollectionAssert.AreEqual(a.SeaData(), loaded.SeaData());
        foreach (var game in new[] { a, b, loaded }) game.Close();
    }

    [TestMethod]
    public void AGuestWhoJoinsLaterSeesTheSameRivalsAtSea()
    {
        var match = SeafaringTests.Match(coop: true);
        match.Advance(50 * 60 * 50);
        Assert.IsTrue(match.Game.SeaPlans.Exists(p => p.Called));
        Assert.IsTrue(match.Game.SeaPlaces.Exists(p => match.Game.GetPlayer(match.Game.GetBuilding(p.House).Player).IsAI));
        var guest = OnlineMatch.Create(1, Seed, null, null, 2, 2, 5, [40, 40, 30, 30], [30, 30], SeafaringTests.Rules, true, archipelago: true);
        Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)));
        Assert.AreEqual(match.Checksum(), guest.Checksum());
        for (int i = 0; i < 30; i++)
        {
            match.Advance(50 * 60);
            guest.Advance(50 * 60);
            Assert.AreEqual(match.Checksum(), guest.Checksum(), $"{i}");
        }
    }

    [TestMethod, DataRow("8667715887436237"), DataRow("5413236713783156"), DataRow("5278846786153165"), DataRow("4254711521627476")]
    public void AShipIsLoadedThoughTheCastleGateIsBusy(string seed)
    {
        var game = World(seed);
        var me = game.GetPlayer(0);
        Ship Waiting() => game.Ships.Find(s => s.Owner == 0 && s.Phase == ShipPhase.Docked && s.Equipping);
        Run(game, 120, () => Waiting() != null);
        var ship = Waiting();
        Assert.IsNotNull(ship);
        // From here on nobody gives orders, and everything has yet to come: what is on the
        // quay or on its way there goes elsewhere.
        me.AI = null;
        var place = game.SeaPlaceOf(ship.House);
        var harbour = game.GetBuilding(place.House);
        var castle = game.Buildings.First(b => b.Index != 0 && b.Player == 0 && b.BuildingType == Works.Castle);
        var store = castle.Inventory;
        uint quay = harbour.FlagIndex, mill = game.Buildings.First(b => b.Index != 0 && b.Player == 0 && b.BuildingType == Works.Sawmill).FlagIndex;
        var goods = new[] { Good.Plank, Good.Stone };
        int Aboard() => goods.Sum(g => ship.Cargo[(int)g]);
        foreach (var good in goods)
        {
            ship.Cargo[(int)good] = 0;
            place.Wanted[(int)good] = 0;
            harbour.Inventory.SetCountOf(good, 0);
        }
        int plan = goods.Sum(g => ship.Plan[(int)g]), under = goods.Sum(g => game.Incoming(quay, g));
        int others = 0, most = 0;
        uint end = game.GameTime + 45 * 60;
        while (game.GameTime < end && Aboard() < plan)
        {
            // Logs for the sawmill take every place at the gate and at the flag again and again.
            var flag = game.GetFlag(castle.FlagIndex);
            while (flag.FreeSlots > 1 && flag.DropResource(Good.Lumber, mill)) { }
            if (!store.IsQueueFull()) { store.SetCountOf(Good.Lumber, 5); store.AddToQueue(Good.Lumber, mill); others++; }
            foreach (var good in goods) store.SetCountOf(good, 12);
            game.Update();
            most = Math.Max(most, goods.Sum(g => game.Incoming(quay, g)));
        }
        Assert.AreEqual(plan, Aboard(), $"{string.Join("/", ship.Cargo)}, {ship.Phase}");
        // The gate is not handed over to the ship: the others go on, and only a few goods for the ship are on the road at once.
        Assert.IsGreaterThan(10, others);
        Assert.IsLessThanOrEqualTo(Math.Max(under, 4), most, $"{under} at the beginning");
        game.Close();
    }

    // The captain does not leave behind what is on its way to the quay already.
    [TestMethod, DataRow("8667715887436237"), DataRow("5413236713783156"), DataRow("5278846786153165"), DataRow("4254711521627476")]
    public void AShipWaitsForWhatIsOnItsWay(string seed)
    {
        var game = World(seed);
        var docked = new Dictionary<uint, (uint Since, uint Quay)>();
        int sailed = 0;
        uint end = game.GameTime + 90 * 60;
        while (game.GameTime < end)
        {
            game.Update();
            foreach (var ship in game.Ships)
            {
                if (ship.Phase == ShipPhase.Docked && ship.Equipping) { docked.TryAdd(ship.Index, (game.GameTime, game.GetBuilding(ship.House).FlagIndex)); continue; }
                if (!docked.Remove(ship.Index, out var stay) || ship.Phase != ShipPhase.Sailing || ship.Landfall == Ship.None) continue;
                sailed++;
                var (began, quay) = stay;
                foreach (var good in new[] { Good.Plank, Good.Stone })
                    Assert.IsTrue(ship.Cargo[(int)good] >= ship.Plan[(int)good] || game.Incoming(quay, good) == 0 || game.GameTime - began >= 9 * 60,
                        $"{good}: {ship.Cargo[(int)good]} of {ship.Plan[(int)good]}, {game.Incoming(quay, good)} under way after {game.GameTime - began} s");
            }
        }
        Assert.IsGreaterThan(0, sailed);
        game.Close();
    }

    [TestMethod]
    public void AFreshBarGoesToTheShipAndNotToTheSmith()
    {
        var game = World(Seed);
        bool Lacking(Ship s) => s.Owner == 0 && s.Works is { Steel: > 0 };
        Run(game, 120, () =>
        {
            // Nothing in the stores: only what comes straight from the smelter.
            foreach (var b in game.Buildings) if (b.Index != 0 && b.Player == 0 && b.Inventory is { } store) store.SetCountOf(Good.Steel, 0);
            return game.Ships.Exists(Lacking);
        });
        var ship = game.Ships.Find(Lacking);
        Assert.IsNotNull(ship);
        int before = ship.Works.Steel;
        uint yard = game.GetBuilding(ship.House).FlagIndex;
        var gate = game.GetFlag(game.Buildings.First(b => b.Index != 0 && b.Player == 0 && b.BuildingType == Works.Castle).FlagIndex);
        for (int minute = 0; minute < 20 && game.Incoming(yard, Good.Steel) == 0 && ship.Works?.Steel == before; minute++)
        {
            if (gate.FreeSlots > 0) gate.DropResource(Good.Steel, 0);
            Run(game, 1);
        }
        Assert.IsTrue(game.Incoming(yard, Good.Steel) > 0 || ship.Works == null || ship.Works.Steel < before, "The bar went elsewhere.");
        game.Close();
    }

    // All plans note in one list what they leave alone for a while. Two alike would hide each other's notes.
    [TestMethod]
    public void EveryKeyOfThePlanIsItsOwn()
    {
        var keys = typeof(SeaStrategy).GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
            .Where(f => f.IsLiteral && f.FieldType == typeof(uint) && f.Name.EndsWith("Key")).Select(f => (f.Name, Value: (uint)f.GetRawConstantValue())).ToArray();
        Assert.IsGreaterThan(8, keys.Length);
        foreach (var (name, value) in keys) Assert.IsTrue(value >= 0xF0000000 && (value & 0xFFFFFF) == 0, name);
        Assert.HasCount(keys.Length, keys.Select(k => k.Value).Distinct().ToArray(), string.Join(", ", keys));
    }

    // Few castles have a place for a yard inside their first border. An early post on the way to the nearest one opens it.
    [TestMethod]
    public void ARivalWithoutAShoreOfItsOwnGoesThereEarly()
    {
        int checkedRealms = 0;
        foreach (string seed in new[] { Seed, "3141592653589793", "2718281828459045", "1123581321345589" })
        {
            var game = World(seed);
            Run(game, 2);
            bool Plot(uint p) => game.Map.Isles[Home(game, p)].Tiles.Any(at => game.Map.HasOwner(at) && game.Map.GetOwner(at) == p &&
                game.CanBuildBuilding(at, Works.Shipyard, game.GetPlayer(p)));
            var inland = new uint[] { 0, 1 }.Where(p => !Plot(p)).ToList();
            Run(game, 48, () => inland.All(p => game.Buildings.Any(b => b.Index != 0 && b.Player == p && b.BuildingType == Works.Shipyard)));
            foreach (uint p in inland)
            {
                Assert.IsTrue(game.Buildings.Any(b => b.Index != 0 && b.Player == p && b.BuildingType == Works.Shipyard), $"{seed} {p} has no yard after {game.GameTime / 60} minutes");
                checkedRealms++;
            }
            game.Close();
        }
        SeafaringTests.Note($"{checkedRealms} realms without a place at first");
        Assert.IsGreaterThan(1, checkedRealms);
    }

    // The yard needs a flat and straight shore, a harbour finds room almost anywhere.
    [TestMethod]
    public void TheHarbourLeavesThePlaceOfTheYardFree()
    {
        int both = 0;
        foreach (string seed in new[] { Seed, "3141592653589793", "2718281828459045" })
        {
            var game = World(seed);
            Run(game, 60, () => new uint[] { 0, 1 }.All(p => new[] { Works.Shipyard, Works.Harbour }.All(w => game.Buildings.Any(b => b.Index != 0 && b.Player == p && b.BuildingType == w))));
            for (uint p = 0; p < 2; p++)
                if (new[] { Works.Shipyard, Works.Harbour }.All(w => game.Buildings.Any(b => b.Index != 0 && b.Player == p && b.BuildingType == w))) both++;
            game.Close();
        }
        Assert.IsGreaterThanOrEqualTo(5, both);
    }
}
