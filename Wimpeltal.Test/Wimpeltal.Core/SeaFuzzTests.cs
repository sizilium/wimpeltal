using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;
using static Wimpeltal.Test.Core.LandingTests;
using static Wimpeltal.Test.Core.SeafaringTests;

namespace Wimpeltal.Test.Core;

// Rule 73: orders at random and rare moments. Every device must see the same, and every moment can be saved.
[TestClass]
public class SeaFuzzTests
{
    static uint Pick(System.Random r, IEnumerable<uint> from, uint other = 0)
    {
        var list = from.ToList();
        return list.Count == 0 ? other : list[r.Next(list.Count)];
    }

    static uint[] RandomOrder(System.Random r, Game g, int seat)
    {
        uint ship = Pick(r, g.Ships.Where(s => s.Owner == seat || r.Next(9) == 0).Select(s => s.Index), 1);
        uint own = Pick(r, g.Ships.Where(s => s.Owner == seat).Select(s => s.Index), 1);
        uint port = Pick(r, g.SeaPlaces.Select(p => p.House)), other = Pick(r, g.SeaPlaces.Select(p => p.House));
        uint tile = (uint)r.Next((int)g.Map.TileCount);
        switch (r.Next(20))
        {
            case 0: return [40, 0, port, 0, 0];
            case 1: return [40, 1, ship, tile, 0];
            case 2: return [40, 2, ship, 0, 0];
            case 3 or 4: return [40, 3, own, port, other];
            case 5: return [40, 4, ship, 0, 0];
            case 6 or 7: return [40, 5, own, (uint)r.Next(35), (uint)r.Next(13)];
            case 8: return r.Next(4) == 0 ? [40, 6, ship, 0, 0] : [40, 8, ship, 1, 0];
            case 9: return [40, 7, port, (uint)r.Next(32), (uint)r.Next(17)];
            case 10 or 11: return [40, 9, own, port, 0];
            case 12: return [40, 10, own, Pick(r, g.Ships.Find(s => s.Index == own) is { } s ? g.FoundingSites(s, 10) : [], tile), 0];
            case 13: return [40, 11, own, 0, 0];
            case 14 or 15: return [40, 12, own, (uint)r.Next(4), (uint)r.Next(128)];
            case 16 or 17 or 18: return [40, 13, own, Pick(r, g.Buildings.Where(b => b.Index != 0 && b.Player != seat).Select(b => b.Position), tile), 0];
            default: return [40, 14, ship, 0, 0];
        }
    }

    // A second device takes over the world, and a save is read back.
    static OnlineMatch Copy(OnlineMatch match, string when, Func<OnlineMatch> device = null)
    {
        using var save = new MemoryStream();
        GameSave.Write(save, match.Game);
        var loaded = HeadlessGame.Load(new MemoryStream(save.ToArray()));
        CollectionAssert.AreEqual(match.Game.SeaData(), loaded.SeaData(), $"{when}: save");
        loaded.Close();
        var guest = (device ?? (() => Guest()))();
        Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)), $"{when}: world");
        Assert.AreEqual(match.Checksum(), guest.Checksum(), $"{when}: checksum");
        return guest;
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void OrdersAtRandomKeepAllDevicesEqual(int seed)
    {
        var r = new System.Random(seed);
        var match = Ready();
        var game = match.Game;
        // Both realms have harbours, goods, a post at the sea and ships, one of them with knights.
        for (uint o = 0; o < 2; o++)
        {
            var castle = Castle(game, o);
            foreach (uint at in Coast(game, Isle(game, o), 3, near: castle.Position))
            {
                var house = Place(game, Building.Type.Harbour, at, o);
                if (game.Ships.Count(s => s.Owner == o) == 0) Launch(game, game.SeaPlaceOf(house.Index).Water, owner: o);
            }
            foreach (var good in new[] { Good.Plank, Good.Stone, Good.Steel, Good.Sword, Good.Shield, Good.Coal }) castle.Inventory.SetCountOf(good, 60);
            for (int i = 0; i < 20; i++) castle.Inventory.PromoteSerfToKnight(castle.Inventory.SpawnSerfGeneric());
            Post(game, Coast(game, Isle(game, o), 6, 5, near: castle.Position)[^1], 3, o);
            Embark(game, Launch(game, game.SeaFront(Coast(game, Isle(game, o), 1, near: castle.Position)[0], null), owner: o), 8);
        }
        match.Advance(200);
        var guest = Copy(match, "start");
        int accepted = 0, sent = 0;
        var done = new SortedDictionary<uint, int>();
        for (int step = 0; step < Steps; step++)
        {
            int seat = r.Next(2);
            if (r.Next(3) != 0)
            {
                var order = RandomOrder(r, game, seat);
                string text = $"seed {seed} step {step}: {string.Join(",", order)}";
                bool taken = match.Apply(seat, order);
                Assert.AreEqual(taken, guest.Apply(seat, order), text);
                sent++;
                if (taken) { accepted++; done[order[1]] = done.GetValueOrDefault(order[1]) + 1; }
                Assert.IsFalse(game.Ships.Exists(s => s.Helm && s.Auto), $"{text}: two at the wheel");
            }
            int ticks = r.Next(4) == 0 ? r.Next(1, 20) : r.Next(20, 1500);
            match.Advance(ticks);
            // The other device computes in other portions.
            for (int left = ticks; left > 0;)
            {
                int part = Math.Min(left, r.Next(1, 700));
                guest.Advance(part);
                left -= part;
            }
            Assert.AreEqual(match.Checksum(), guest.Checksum(), $"seed {seed} step {step}");
            if (step % 12 != 0) continue;
            guest.Game.Close();
            guest = Copy(match, $"seed {seed} step {step}");
        }
        Note($"seed {seed}: {accepted}/{sent} orders ({string.Join(" ", done.Select(d => d.Key + ":" + d.Value))}), {game.GameTime / 60} min, {game.Ships.Count} ships");
        Assert.IsGreaterThan(sent / 5, accepted);
        game.Close();
        guest.Game.Close();
    }

    static int Steps => int.TryParse(Environment.GetEnvironmentVariable("SEA_FUZZ_STEPS"), out int n) ? n : 200;

    [TestMethod]
    public void TheAutopilotTakesOverTheHelm()
    {
        foreach (int seconds in new[] { 1, 6, 40 })
            foreach (uint sails in new uint[] { 0, 1, 3 })
            {
                var match = Ready();
                var game = match.Game;
                var (home, away) = TwoHarbours(game);
                var ship = Launch(game, HomeWater(game));
                ship.Auto = false;
                Assert.IsTrue(match.Apply(0, [40, 12, ship.Index, 2, 0]), "helm");
                match.Advance(50 * seconds);
                if (ship.Helm) match.Apply(0, [40, 12, ship.Index, sails, 0]);
                Assert.IsTrue(match.Apply(0, [40, 3, ship.Index, home.Index, away.Index]));
                Assert.IsTrue(ship.Auto);
                Assert.IsFalse(ship.Helm, $"{seconds} s, {sails} sails");
                Assert.IsTrue(Until(match, 900, () => ship.Phase == ShipPhase.Docked), $"{seconds} s, {sails} sails: {ship.Phase}");
                Assert.IsTrue(ship.Auto && (ship.House == home.Index || ship.House == away.Index));
                game.Close();
            }
    }

    // At the moment when a knight falls or moves into the post he is still on the list of his ship.
    [TestMethod]
    [DataRow(6, 3, (int)Serf.Type.Knight4)]
    [DataRow(5, 1, (int)Serf.Type.Knight0)]
    public void EveryMomentOfALandingCanBeSaved(int men, int guards, int rank)
    {
        var (match, ship, post) = Raid(men, guards, (Serf.Type)rank);
        var game = match.Game;
        Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, post.Position, 0]));
        Assert.IsTrue(Until(match, 400, () => ship.Party.Count > 0));
        int missing = 0, before = -1;
        OnlineMatch guest = null;
        for (int t = 0; t < 9000 && (ship.Party.Count > 0 || ship.Troops.Count > 0 && t < 3000); t++)
        {
            match.Advance(1);
            guest?.Advance(1);
            if (guest != null) Assert.AreEqual(match.Checksum(), guest.Checksum(), $"tick {t}");
            int there = ship.Party.Count(id => game.GetSerf(id) is { } man && man.Boat == ship.Index);
            if (there < before)
            {
                missing++;
                guest?.Game.Close();
                guest = Copy(match, $"tick {t}, {before} to {there} men");
            }
            before = there;
        }
        Assert.IsGreaterThan(0, missing);
        Assert.IsNotNull(guest);
        match.Advance(500);
        guest.Advance(500);
        Assert.AreEqual(match.Checksum(), guest.Checksum(), "afterwards");
        Note($"{missing} moments with a man less ashore");
        game.Close();
        guest.Game.Close();
    }

    // The harbour itself or a ship at its quay is being repaired when it falls.
    [TestMethod]
    public void AHarbourFallsInTheMiddleOfARepair()
    {
        var match = Ready();
        var game = match.Game;
        var at = Coast(game, Isle(game, 1), 2, near: Castle(game, 1).Position);
        var harbour = Place(game, Building.Type.Harbour, at[0], 1);
        var home = Place(game, Building.Type.Harbour, at[1], 1);
        match.Advance(200);
        var store = harbour.Inventory;
        store.SetCountOf(Good.Plank, Ship.MendBoards);
        store.SetCountOf(Good.Steel, Ship.MendSteel);
        var ship = Launch(game, game.SeaPlaceOf(harbour.Index).Water, owner: 1);
        Assert.IsTrue(match.Apply(1, [40, 9, ship.Index, harbour.Index, 0]));
        ship.Wounds.Add(1);
        Assert.IsTrue(Until(match, 60, () => ship.Mend > 3), $"{ship.Phase} {ship.Damage} {ship.Mend}");
        game.RamHouse(harbour.Index, 1, 0);
        Assert.IsTrue(game.SiegeOrder(game.GetPlayer(1), 10, harbour.Index, harbour.Position), "repair of the house");
        match.Advance(50);
        var guest = Copy(match, "before");
        foreach (var world in new[] { match, guest }) Assert.IsTrue(world.Game.TakeHarbour(world.Game.GetBuilding(harbour.Index), 0));
        Copy(match, "fallen").Game.Close();
        Assert.AreNotEqual(ShipPhase.Docked, ship.Phase);
        Assert.AreNotEqual(ship.Index, game.SeaPlaceOf(harbour.Index).Ship);
        Assert.AreEqual(1, ship.Damage);
        int work = ship.Mend;
        Assert.IsGreaterThan(0, work);
        match.Advance(50 * 30);
        guest.Advance(50 * 30);
        Assert.AreEqual(match.Checksum(), guest.Checksum());
        Assert.AreEqual(work, ship.Mend, "Nobody works on a ship at sea.");
        Assert.IsFalse(game.Repairs.Exists(x => x.House == harbour.Index && x.Owner != harbour.Player), "The old lord no longer repairs it.");
        // The boards are already on the hull: at home the crew goes on without new ones.
        home.Inventory.SetCountOf(Good.Steel, 0);
        foreach (var world in new[] { match, guest })
        {
            Assert.IsTrue(world.Apply(1, [40, 9, ship.Index, home.Index, 0]));
            world.Advance(50 * 400);
        }
        Assert.AreEqual(match.Checksum(), guest.Checksum());
        Assert.AreEqual(ShipPhase.Docked, ship.Phase);
        Assert.AreEqual(0, ship.Damage);
        game.Close();
        guest.Game.Close();
    }

    [TestMethod]
    public void TheShipsOfAFallenRealmHarmNobody()
    {
        // With a third realm the match goes on.
        static OnlineMatch Device(int seat) => OnlineMatch.Create(seat, Seed, null, null, 2, 1, 5, [40, 40, 40], [40], SeafaringTests.Rules, archipelago: true);
        var match = Device(0);
        var game = match.Game;
        for (uint i = 0; i < 2; i++) Assert.IsTrue(match.Apply((int)i, [1, game.HomeSite(game.GetPlayer(i))]));
        match.Advance(50);
        Assert.IsTrue(Until(match, 3000, () => Castle(game, 0).IsDone && Castle(game, 1).IsDone));
        var at = Coast(game, Isle(game, 1), 3, near: Castle(game, 1).Position);
        var ports = at.Take(2).Select(p => Place(game, Building.Type.Harbour, p, 1)).ToArray();
        var post = Post(game, Coast(game, Isle(game, 0), 1, near: Castle(game, 0).Position)[0], 3, 0);
        match.Advance(200);
        uint Water(int i) => game.SeaPlaceOf(ports[i].Index).Water;
        var ferry = Launch(game, Water(0), owner: 1);
        Assert.IsTrue(match.Apply(1, [40, 3, ferry.Index, ports[0].Index, ports[1].Index]));
        ferry.Wounds.Add(0);
        uint off = game.SeaFront(Coast(game, Isle(game, 0), 1, near: Castle(game, 0).Position)[0], null);
        var raider = Launch(game, off, owner: 1);
        Embark(game, raider, 6);
        var manned = Launch(game, Enumerable.Range(40, 255).Select(i => game.Map.PositionAddSpirally(off, (uint)i)).First(p => game.Map.IsDeep(p) && game.Map.RoomAt(p) > 1), owner: 1);
        Assert.IsTrue(match.Apply(1, [40, 13, raider.Index, post.Position, 0]), "landing");
        Assert.IsTrue(Until(match, 400, () => raider.Party.Count > 1), "ashore");
        Assert.IsTrue(match.Apply(1, [40, 12, manned.Index, 1, 0]), "helm");
        game.OccupyEnemyBuilding(Castle(game, 1), 0);
        foreach (var fort in game.Buildings.Where(b => b.Index != 0 && b.Player == 1 && b.IsMilitary()).ToList()) game.DemolishBuilding(fort.Position, game.GetPlayer(1));
        Assert.IsTrue(game.IsRealmEliminated(game.GetPlayer(1)));
        var guest = Copy(match, "fallen", () => Device(1));
        Assert.AreEqual(-1, game.WinningPlayer);
        Assert.IsFalse(match.Apply(1, [40, 1, manned.Index, off, 0]), "no more orders");
        Assert.IsFalse(guest.Apply(1, [40, 1, manned.Index, off, 0]));
        for (int minute = 1; minute <= 12; minute++)
        {
            match.Advance(3000);
            guest.Advance(3000);
            Assert.AreEqual(match.Checksum(), guest.Checksum(), $"minute {minute}");
            guest.Game.Close();
            guest = Copy(match, $"minute {minute}", () => Device(1));
        }
        Note(string.Join(" | ", game.Ships.Select(s => $"ship {s.Index} {s.Phase} auto {s.Auto} helm {s.Helm} party {s.Party.Count} troops {s.Troops.Count} damage {s.Damage}")));
        Assert.IsEmpty(raider.Party, "Nobody stays ashore for ever.");
        game.Close();
        guest.Game.Close();
    }

    // More houses inland than the search used to look at, and the one at the sea behind them.
    [TestMethod]
    public void AGoalAtTheSeaIsFoundBehindManyInland()
    {
        // One large island: among the many of an island world every house lies near a beach.
        var match = OnlineMatch.Create(0, "8667715887436371", null, null, 2, 2, 7, [40, 40, 40, 40], [40, 40], SeafaringTests.Rules, island: true);
        Assert.IsNotNull(match);
        var game = match.Game;
        var map = game.Map;
        for (uint i = 0; i < 2; i++) Assert.IsTrue(match.Apply((int)i, [1, match.Sites[(int)i]]));
        match.Advance(50);
        uint foe = game.Players.First(p => !game.AreAllies(p.Index, 0)).Index;
        var ship = Launch(game, game.SeaFront(Coast(game, Isle(game, 0), 1)[0], null));
        int waters = map.WatersAt(ship.Position);
        // Places without a beach in reach, near the ship.
        var inland = new List<uint>();
        foreach (uint p in map.Isles.SelectMany(i => i.Tiles).OrderBy(p => map.Distance(p, ship.Position)).ThenBy(p => p))
        {
            if (inland.Count == 20) break;
            if (map.Distance(p, ship.Position) < Game.LandingMarch || !game.CanBuildSmall(p) || map.GetObject(p) != Map.Object.None || inland.Exists(q => map.Distance(p, q) < 4)) continue;
            var post = Post(game, p, 1, foe);
            if (game.PlanLanding(ship, p) == null) inland.Add(p); else game.DemolishBuilding(p, game.GetPlayer(foe));
        }
        Note($"{inland.Count} houses without a beach, {map.TileCount} tiles");
        int far = inland.Max(p => map.Distance(p, ship.Position));
        uint coast = map.Isles.SelectMany(i => Coast(game, i.Id, 12)).Where(p => map.Distance(p, ship.Position) > far).OrderBy(p => map.Distance(p, ship.Position)).ThenBy(p => p).First();
        Post(game, coast, 1, foe);
        var watch = Stopwatch.StartNew();
        var goals = game.LandingGoals(ship, 9);
        Note($"first search {watch.Elapsed.TotalMilliseconds:0.0} ms");
        watch.Restart();
        for (int i = 0; i < 20; i++) game.LandingGoals(ship, 9);
        Note($"search {watch.Elapsed.TotalMilliseconds / 20:0.00} ms with {game.Buildings.Count(b => game.HostileHouse(b.Index, 0) != null)} hostile houses, {goals.Count} goals");
        watch.Restart();
        foreach (uint p in inland) game.PlanLanding(ship, p);
        Note($"one plan {watch.Elapsed.TotalMilliseconds / inland.Count:0.00} ms");
        Assert.IsGreaterThan(16, inland.Count);
        CollectionAssert.Contains(goals, coast);
        // The look round for the sea never hides a goal.
        var all = game.Buildings.Where(b => game.HostileHouse(b.Index, 0) != null && game.PlanLanding(ship, b.Position) != null).Select(b => b.Position);
        CollectionAssert.AreEquivalent(all.ToList(), game.LandingGoals(ship, 999));
        game.Close();
    }
}
