using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;
using static Wimpeltal.Test.Core.SeafaringTests;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

// What a first play of the islands brought to light.
[TestClass]
public class SeaPlaytestTests
{
    static Ship At(Game game, uint tile, int point)
    {
        var ship = game.AddShip(0, tile, 0);
        ship.Heading = point * 512;
        ship.Auto = ship.Fresh = false;
        return ship;
    }

    // The nearest plot where this house finds its water.
    internal static uint Plot(Game game, Building.Type type, int apart = 0) => game.Map.Isles[Isle(game, 0)].Tiles
        .Where(p => game.CanBuildLarge(p) && game.Map.GetObject(p) == Map.Object.None && game.Map.CanBuildFlagGround(game.Map.MoveDownRight(p)) &&
            game.PlanSeaHouse(p, type, null) != null && !game.SeaPlaces.Exists(s => game.Map.Distance(game.GetBuilding(s.House).Position, p) < apart))
        .OrderBy(p => game.Map.Distance(p, Castle(game, 0).Position)).ThenBy(p => p).First();

    static void Run(OnlineMatch match, Func<bool> done, int seconds, Action each = null)
    {
        for (int i = 0; i < seconds && !done(); i++) { match.Advance(50); each?.Invoke(); }
        Assert.IsTrue(done(), $"not done after {seconds} s");
    }

    static List<(Notification.Type Kind, uint Data)> Letters(Game game)
    {
        var all = new List<(Notification.Type, uint)>();
        while (game.GetPlayer(0).HasAnyNotification) { var n = game.GetPlayer(0).PopNotification(); all.Add((n.NotificationType, n.Data)); }
        return all;
    }

    [TestMethod]
    public void HarbourStocksAreKeptInPairs()
    {
        var match = Match();
        var game = match.Game;
        var (home, _) = TwoHarbours(game);
        match.Advance(50);
        var wanted = game.SeaPlaceOf(home.Index).Wanted;
        Assert.AreEqual(0, Game.HarbourPile % 2);
        foreach (var (asked, kept) in new[] { (1u, 2), (4u, 4), (15u, 16), (16u, 16), (0u, 0) })
        {
            Assert.IsTrue(match.Apply(0, [40, 7, home.Index, (uint)Good.Plank, asked]));
            Assert.AreEqual(kept, wanted[(int)Good.Plank]);
        }
        Assert.IsFalse(match.Apply(0, [40, 7, home.Index, (uint)Good.Plank, (uint)Game.HarbourPile + 1]));
        game.Close();
    }

    [TestMethod]
    public void DamagedShipsQueueAtATakenQuay()
    {
        var match = Match();
        var game = match.Game;
        var (home, other) = TwoHarbours(game);
        match.Advance(50);
        var quay = game.SeaPlaceOf(home.Index);
        var first = At(game, quay.Water, 0);
        Assert.IsTrue(match.Apply(0, [40, 9, first.Index, home.Index, 0]));
        Run(match, () => first.Ready, 200);
        home.Inventory.SetCountOf(Good.Plank, 16);
        home.Inventory.SetCountOf(Good.Steel, 4);
        // Several others in the water around, all hurt and sent here at once.
        var waiting = new List<Ship>();
        foreach (uint p in game.Map.Geometry.Where(p => game.Map.RoomAt(p) >= 3 && game.Map.WatersAt(p) == game.Map.WatersAt(quay.Water) && game.Map.Distance(p, quay.Water) is >= 5 and < 30)
            .OrderBy(p => game.Map.Distance(p, quay.Water)).ThenBy(p => p))
        {
            if (waiting.Exists(s => game.Map.Distance(s.Position, p) < 4)) continue;
            var ship = At(game, p, 0);
            ship.Hurt(1, 1);
            waiting.Add(ship);
            if (waiting.Count == 4) break;
        }
        foreach (var ship in waiting) Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, home.Index, 0]), "The order must not get lost.");
        void Apart()
        {
            foreach (var a in game.Ships) foreach (var b in game.Ships)
                if (a.Index < b.Index && a.Phase is ShipPhase.Anchored or ShipPhase.Docked && b.Phase is ShipPhase.Anchored or ShipPhase.Docked)
                    Assert.IsFalse(a.Overlaps(b), $"{a.Index} lies in {b.Index}");
        }
        Run(match, () => waiting.All(s => s.Phase == ShipPhase.Anchored), 300, Apart);
        Assert.IsTrue(waiting.All(s => s.House == home.Index && s.QuayTaken));
        Assert.IsFalse(first.QuayTaken);
        // One after the other goes in, is mended and makes room.
        Assert.IsTrue(match.Apply(0, [40, 9, first.Index, other.Index, 0]));
        var left = waiting.ToList();
        for (int t = 0; left.Count > 0 && t < 3000; t++)
        {
            match.Advance(50);
            Apart();
            if (left.Find(s => s.Ready && s.Damage == 0) is not { } whole) continue;
            left.Remove(whole);
            uint away = game.Map.Geometry.First(p => game.Map.RoomAt(p) == 4 && game.Map.WatersAt(p) == game.Map.WatersAt(quay.Water) && game.Map.Distance(p, quay.Water) > 25 &&
                !game.Ships.Exists(s => game.Map.Distance(s.Position, p) < 6 || s.Destination != Ship.None && game.Map.Distance(s.Destination, p) < 6));
            Assert.IsTrue(match.Apply(0, [40, 1, whole.Index, away, 0]));
        }
        Assert.IsEmpty(left, string.Join("; ", left.Select(s => $"{s.Index} {s.Phase} damage {s.Damage} mend {s.Mend} house {s.House} taken {s.QuayTaken}, quay {quay.Ship}, boards {home.Inventory.GetCountOf(Good.Plank)} steel {home.Inventory.GetCountOf(Good.Steel)}")));
    }

    [TestMethod]
    public void TheBuildMenuNamesTheTrueReason()
    {
        var match = Match();
        var game = match.Game;
        var player = game.GetPlayer(0);
        foreach (uint p in game.Map.Isles[Isle(game, 0)].Tiles) if (!game.Map.HasOwner(p)) game.Map.SetOwner(p, 0);
        Place(game, Building.Type.Shipyard, Plot(game, Building.Type.Shipyard));
        Place(game, Building.Type.Harbour, Plot(game, Building.Type.Harbour, 14));
        int besideHarbours = 0;
        foreach (var type in new[] { Building.Type.Harbour, Building.Type.Shipyard })
        {
            var seen = new int[6];
            foreach (uint p in game.Map.Isles[Isle(game, 0)].Tiles)
            {
                int why = game.SeaHouseObstacle(p, type, player);
                seen[why]++;
                string menu = PopupBox.ConstructionChoices(game, p, player);
                if (game.CanBuildBuilding(p, type, player)) Assert.AreEqual(0, why);
                if (!game.CanBuildLarge(p)) { Assert.AreEqual(0, why); continue; }
                Assert.AreEqual(!game.CanBuildSeaHouse(p, type, player), why != 0);
                Assert.AreEqual(why != 0, menu.Contains($",sea:{type}:{why}"), menu);
                if (why is 3 or 4) Assert.IsLessThan(16, game.SeaPlaces.Min(s => game.Map.Distance(s.Water, p)));
            }
            Note($"{type}: free or small {seen[0]}, inland {seen[1]}, shallow {seen[2]}, near a yard {seen[3]}, near a harbour {seen[4]}, no way {seen[5]}");
            Assert.IsGreaterThan(0, seen[1]);
            Assert.IsGreaterThan(0, seen[3]);
            besideHarbours += seen[4];
        }
        Assert.IsGreaterThan(0, besideHarbours);
    }

    [TestMethod]
    public void AnchorsMarkTheCoastWithoutLongSearches()
    {
        var match = Match();
        var game = match.Game;
        var player = game.GetPlayer(0);
        foreach (uint p in game.Map.Isles[Isle(game, 0)].Tiles) if (!game.Map.HasOwner(p)) game.Map.SetOwner(p, 0);
        var plots = game.Map.Isles[Isle(game, 0)].Tiles.Where(p => game.CanBuildLarge(p)).ToArray();
        bool Truth(uint p) => game.CanBuildSeaHouse(p, Building.Type.Harbour, player) || game.CanBuildSeaHouse(p, Building.Type.Shipyard, player);
        var signs = new SeaSigns();
        int before = 0, passes = 0;
        do
        {
            before = signs.Searches;
            signs.Begin(game);
            foreach (uint p in plots) signs.Fits(p, player);
            Assert.IsLessThanOrEqualTo(SeaSigns.Budget, signs.Searches - before);
            passes++;
        } while (signs.Searches < plots.Length && passes < 1000);
        signs.Begin(game);
        int marked = plots.Count(p => signs.Fits(p, player)), fits = plots.Count(Truth);
        Note($"{plots.Length} plots, {fits} at the sea, {marked} marked after {passes} passes");
        Assert.IsGreaterThan(0, fits);
        Assert.AreEqual(fits, marked);
    }

    [TestMethod]
    public void AHarbourOverTheSeaNeedsNoRoadToTheCastle()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(50);
        var found = BeginnerHints.Find(game, game.GetPlayer(0));
        Assert.IsFalse(found.Exists(f => f.Building == away), "The ship supplies it.");
        // A house beside it without a road to its harbour still needs one.
        uint plot = game.Map.Isles[game.Map.IsleAt(away.Position)].Tiles.OrderBy(p => game.Map.Distance(p, away.Position))
            .First(p => game.Map.Distance(p, away.Position) > 3 && game.CanBuildLarge(p) && game.Map.CanBuildFlagGround(game.Map.MoveDownRight(p)));
        var hut = Place(game, Building.Type.Lumberjack, plot);
        Assert.IsTrue(BeginnerHints.Find(game, game.GetPlayer(0)).Exists(f => f.Building == hut && f.Kind == Notification.Type.HintNoRoad));
        Assert.AreEqual(home.Player, away.Player);
    }

    [TestMethod]
    public void TwoLettersLaunchedAndAllAboard()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(50);
        home.Inventory.SetCountOf(Good.Plank, 16);
        home.Inventory.SetCountOf(Good.Stone, 16);
        var ship = At(game, game.SeaPlaceOf(home.Index).Water, 0);
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, home.Index, 0]));
        Run(match, () => ship.Ready, 200);
        Letters(game);
        Assert.IsTrue(match.Apply(0, [40, 11, ship.Index, 0, 0]));
        // The men come from the castle only by road, so they get one aboard here at once.
        LandingTests.Embark(game, ship, 2);
        Run(match, () => ship.Told, 600);
        match.Advance(1000);
        Assert.AreEqual(1, Letters(game).Count(l => l == (Notification.Type.NewStock, 4u)));
        Assert.IsTrue(ship.CanFound);
        // Out and back again it is no news, and neither is it from a shared world.
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, away.Index, 0]));
        Run(match, () => ship.Ready && ship.House == away.Index, 2000);
        var later = LandingTests.Guest();
        Assert.IsTrue(MatchSnapshot.Restore(later, MatchSnapshot.Write(match)));
        Assert.IsTrue(later.Game.Ships.Single().Told == ship.Told);
        Assert.IsFalse(Letters(game).Exists(l => l.Data == 4 && l.Kind == Notification.Type.NewStock));
    }

    [TestMethod]
    public void TheAutopilotSaysWhatItWaitsFor()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(50);
        foreach (var store in new[] { home.Inventory, away.Inventory })
            for (int g = 0; g < Ship.Goods; g++) if (Inventory.CanBlock((Good)g)) store.SetCountOf((Good)g, 0);
        var ship = At(game, game.SeaPlaceOf(home.Index).Water, 0);
        Assert.IsTrue(match.Apply(0, [40, 7, away.Index, (uint)Good.Coal, 9]));
        Assert.IsTrue(match.Apply(0, [40, 7, away.Index, (uint)Good.Beer, 2]));
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, home.Index, 0]));
        Run(match, () => ship.Ready, 200);
        Assert.IsNull(ship.WaitsFor(), "Without the autopilot it waits for its player.");
        Assert.IsTrue(match.Apply(0, [40, 3, ship.Index, home.Index, away.Index]));
        match.Advance(200);
        var waits = ship.WaitsFor();
        Assert.IsNotNull(waits);
        Assert.Contains(Good.Coal, waits);
        Assert.Contains(Good.Beer, waits);
        Assert.IsLessThan(waits.IndexOf(Good.Beer), waits.IndexOf(Good.Coal), "The scarcest first.");
    }

    // A ship run into its own jetty and slip at full sail, from everywhere, never stands in them.
    [TestMethod]
    public void NoShipEndsInTheJettyOrTheSlip()
    {
        int blows = 0;
        foreach (var type in new[] { Building.Type.Harbour, Building.Type.Shipyard })
            for (int from = 0; from < 128; from += 8)
            {
                var match = Match();
                var game = match.Game;
                var house = Place(game, type, Plot(game, type));
                match.Advance(50);
                var place = game.SeaPlaceOf(house.Index);
                var (wx, wy) = Ship.PlaceOf(game.Map, place.Water);
                int far = 260 * Ship.Unit, a = from * 512;
                int x = wx + (int)((long)far * Ship.Cos(a) / 16384), y = wy + (int)((long)far * Ship.Sin(a) / 16384);
                if (!game.Map.IsDeep(Ship.TileAt(game.Map, x, y)) || game.Map.RoomAt(Ship.TileAt(game.Map, x, y)) < 2) continue;
                var ship = At(game, place.Water, from + 64);
                (ship.X, ship.Y) = (x, y);
                if (!match.Apply(0, [40, 12, ship.Index, 3, (uint)(from + 64 & 127)])) continue;
                for (int t = 0; t < 1500; t++)
                {
                    match.Advance(1);
                    int c = Ship.Cos(ship.Heading), s = Ship.Sin(ship.Heading);
                    foreach (int along in new[] { 52, 38, 0, -38, -44 })
                        Assert.IsFalse(game.WorksAt(ship.X + (int)((long)along * Ship.Unit * c / 16384), ship.Y + (int)((long)along * Ship.Unit * s / 16384), 0, out _),
                            $"{type} from {from}: {along} along the hull stands in it, speed {ship.Speed}, {ship.Phase}");
                    if (game.Blows.Count > 0 && t % 100 == 0) blows++;
                    if (ship.Phase == ShipPhase.Sinking) break;
                }
            }
        Note($"{blows} times a blow was seen");
        Assert.IsGreaterThan(0, blows);
    }

    [TestMethod]
    public void TheYardKnowsFirmGround()
    {
        var game = Match().Game;
        var map = game.Map;
        foreach (uint p in map.Geometry.Where(p => p % 11 == 0))
        {
            bool dry = map.IsDryAt(p, 0, 4);
            if (map.RoomAt(p) >= 2) Assert.IsFalse(dry, "open water");
            // Counted from a field three steps away it is the same ground.
            uint far = map.MoveLeft(map.MoveLeft(map.MoveUpLeft(p)));
            Assert.AreEqual(dry, map.IsDryAt(far, 64 + 16, 32 + 4), p.ToString());
        }
        Assert.IsTrue(map.IsDryAt(Castle(game, 0).Position, 0, 0));
    }
}
