using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.SeafaringTests;

namespace Wimpeltal.Test.Core;

// Alongside in both directions, and never a hull in the quay.
[TestClass]
public class MooringTests
{
    const int Unit = Ship.Unit;

    // The outline of the hull as it is drawn: 38 to both ends, 11 to both sides, narrower at the ends.
    static IEnumerable<(int X, int Y)> Hull(Ship ship)
    {
        int c = Ship.Cos(ship.Heading), s = Ship.Sin(ship.Heading);
        foreach (var (u, v) in new[] { (38, 0), (-38, 0), (28, 8), (28, -8), (-30, 9), (-30, -9), (12, 11), (12, -11), (-12, 11), (-12, -11) })
            yield return (ship.X + (int)((long)c * u * Unit / 16384 - (long)s * v * Unit / 16384), ship.Y + (int)((long)s * u * Unit / 16384 + (long)c * v * Unit / 16384));
    }

    static string Clash(Game game, Ship ship)
    {
        foreach (var (x, y) in Hull(ship))
            if (game.QuayAt(x, y, 0, out _)) return "quay";
        // The bowsprit reaches further than the hull. Under way it must not sweep over the quay either.
        int c = Ship.Cos(ship.Heading), s = Ship.Sin(ship.Heading);
        if (game.QuayAt(ship.X + (int)((long)c * 47 * Unit / 16384), ship.Y + (int)((long)s * 47 * Unit / 16384), 0, out _)) return "quay under the bowsprit";
        foreach (int u in new[] { 38, 19, 0, -19, -38 })
            if (!game.Map.IsSea(Ship.TileAt(game.Map, ship.X + (int)((long)c * u * Unit / 16384), ship.Y + (int)((long)s * u * Unit / 16384)))) return "land";
        return game.Ships.Exists(o => o != ship && o.Afloat && ship.Overlaps(o)) ? "ship" : null;
    }

    // At the quay itself the ship turns by nothing at all.
    static void Watch(Game game, Ship ship, ref int heading)
    {
        string clash = Clash(game, ship);
        Assert.IsNull(clash, $"{clash} at {game.GameTime} s, {ship.Phase}, slide {ship.SlideTo != Ship.None}, heading {ship.Heading}, going {ship.House}, {ship.Speed}, corners {ship.Route.Count}, {game.Map.Distance(ship.Position, game.SeaPlaces[^1].Water)} away");
        if (ship.Phase == ShipPhase.Docked || ship.SlideTo != Ship.None) Assert.AreEqual(heading, ship.Heading, "It turns at the quay.");
        // Beside the quay only small corrections, the curve comes in free water.
        else if (ship.Speed < 200 && game.SeaPlaces.Exists(p => p.Kind == Building.Type.Harbour && Beside(game, ship, p)))
            Assert.IsLessThan(10500, game.SeaPlaces.Where(p => p.Kind == Building.Type.Harbour && Beside(game, ship, p)).Min(p =>
                Math.Abs(Ship.Arc(ship.Heading, Ship.AngleOfCourse(Ship.Nearer(p.Course, ship.Heading))))), $"It swings beside the quay at {game.GameTime} s.");
        heading = ship.Heading;
    }

    static bool Beside(Game game, Ship ship, SeaPlace place)
    {
        var (x, y) = Ship.PlaceOf(game.Map, place.Water);
        return Math.Abs(ship.X - x) + Math.Abs(ship.Y - y) < 50 * Unit;
    }

    static uint FarWater(Game game, uint berth, int least) => game.Map.Geometry.Where(p => game.Map.RoomAt(p) >= 3 && game.Map.WatersAt(p) == game.Map.WatersAt(berth) &&
        game.Map.Distance(p, berth) >= least).MinBy(p => (game.Map.Distance(p, berth), p));

    [TestMethod]
    public void EveryQuayTakesShipsInBothDirections()
    {
        var seen = new HashSet<(int, bool)>();
        int longest = 0;
        foreach (string seed in new[] { "8667715887436237", "1357246813572468", Seed, "2718281828451145", "1234567812345678", "7777777711111111", "5647382815647382", "3141512653581713", "8765432187654321" })
        {
            var match = Match(seed: seed);
            var game = match.Game;
            // Every place in the worlds where a ship once swung beside the quay or cut across its end.
            bool all = seed is "8667715887436237" or "1357246813572468" or Seed;
            foreach (uint at in game.Map.Isles.SelectMany(i => Coast(game, i.Id, 12)).ToArray())
            {
                if (game.PlanSeaHouse(at, Building.Type.Harbour, null) is not { } plan || !game.CanBuildLarge(at) || !all && Enumerable.Range(0, 2).All(t => seen.Contains((plan.Course, t == 1)))) continue;
                var harbour = Place(game, Building.Type.Harbour, at);
                match.Advance(5);
                var place = game.SeaPlaceOf(harbour.Index);
                if (place == null || game.LaneOf(place) == Ship.None) continue;
                // From both ends of the quay and from straight ahead.
                foreach (int from in new[] { place.Course, Ship.Opposite(place.Course), (place.Course + 1) % 6, (place.Course + 2) % 6, (place.Course + 4) % 6, (place.Course + 5) % 6 })
                {
                    uint start = game.LaneOf(place);
                    for (int i = 0; i < 7 && game.Map.IsDeep(game.Map.Move(start, (Direction)from)); i++) start = game.Map.Move(start, (Direction)from);
                    if (game.Map.Distance(start, place.Water) < 4) continue;
                    var ship = game.AddShip(0, start, Ship.Opposite(from));
                    ship.Auto = ship.Fresh = false;
                    Assert.IsTrue(ship.Approach(harbour.Index));
                    int heading = ship.Heading, t = 0;
                    for (; t < 60000 && ship.Phase != ShipPhase.Docked; t++) { match.Advance(1); Watch(game, ship, ref heading); }
                    Assert.AreEqual(ShipPhase.Docked, ship.Phase, $"{seed} {at} course {place.Course} from {from}");
                    longest = Math.Max(longest, t);
                    Assert.IsTrue(ship.LiesAt(place.Water));
                    Assert.IsTrue(ship.Ready);
                    bool other = ship.Heading != Ship.AngleOfCourse(place.Course);
                    Assert.AreEqual(Ship.AngleOfCourse(other ? Ship.Opposite(place.Course) : place.Course), ship.Heading);
                    seen.Add((place.Course, other));
                    // Away again, to the one side by order and to the other by hand.
                    uint away = FarWater(game, place.Water, 7);
                    Assert.IsTrue(ship.Sail(away));
                    Assert.AreEqual(ship.Index, place.Ship, "The berth is taken until the ship is clear of it.");
                    for (t = 0; t < 60000 && ship.Phase == ShipPhase.Sailing; t++) { match.Advance(1); Watch(game, ship, ref heading); }
                    Assert.IsTrue(ship.LiesAt(away), $"{seed} {at} {from}: {ship.Phase} after {t}, {game.Map.Distance(ship.Position, away)} off, route {ship.Route.Count} speed {ship.Speed} clear {ship.Clear} head {ship.Heading} slide {ship.SlideTo} lane {ship.Lane} ships {game.Ships.Count}");
                    Assert.AreEqual(0u, place.Ship);
                    game.Ships.Remove(ship);
                }
                game.SeaPlaces.Remove(place);
            }
        }
        Note($"quays and lies: {string.Join(" ", seen.Order())}, longest way in {longest} ticks");
        for (int course = 0; course < 6; course++)
            if (seen.Any(s => s.Item1 == course))
                foreach (bool other in new[] { false, true }) Assert.Contains((course, other), seen);
        Assert.IsGreaterThanOrEqualTo(8, seen.Count);
    }

    [TestMethod]
    public void ANewShipRunsOutIntoFreeWaterBeforeItTurns()
    {
        int yards = 0, held = 0;
        foreach (string seed in new[] { Seed, "8667715887436237", "1357246813572468", "2718281828451145" })
        {
            var match = Match(seed: seed);
            var game = match.Game;
            int before = yards;
            foreach (uint at in game.Map.Isles.SelectMany(i => Coast(game, i.Id, 12)).ToArray())
            {
                if (yards - before >= 12 || !game.CanBuildLarge(at) || game.PlanSeaHouse(at, Building.Type.Shipyard, null) == null) continue;
                var yard = Place(game, Building.Type.Shipyard, at);
                match.Advance(5);
                if (game.SeaPlaceOf(yard.Index) is not { } place) continue;
                if (!game.SeaOrder(game.GetPlayer(0), 0, yard.Index, 0, 0)) { held++; continue; }
                var ship = game.Ships[^1];
                ship.Works.Boards = ship.Works.Steel = 0;
                ship.Works.Work = 100;
                for (int t = 0; t < 120 && ship.Phase != ShipPhase.Sailing && ship.Phase != ShipPhase.Anchored; t++) match.Advance(50);
                int heading = ship.Heading;
                ship.Auto = ship.Fresh = false;
                Assert.AreEqual(Ship.AngleOfCourse(place.Course), heading);
                // An order at once changes nothing about it.
                Assert.IsTrue(ship.Sail(FarWater(game, place.Water, 8)));
                for (int t = 0; t < 60000 && ship.Phase == ShipPhase.Sailing; t++) { match.Advance(1); Watch(game, ship, ref heading); }
                Assert.AreEqual(ShipPhase.Anchored, ship.Phase, $"{seed} {at}");
                Assert.AreEqual(0, ship.Damage);
                game.Ships.Remove(ship);
                yards++;
            }
        }
        Note($"{yards} launches, {held} refused");
        Assert.IsGreaterThan(5, yards);
    }

    [TestMethod]
    public void TheWheelTurnsNothingAtTheQuay()
    {
        var match = Match();
        var game = match.Game;
        var (home, _) = TwoHarbours(game);
        match.Advance(5);
        var place = game.SeaPlaceOf(home.Index);
        for (int point = 0; point < 128; point += 16)
        {
            var ship = game.AddShip(0, place.Water, place.Course);
            ship.Auto = ship.Fresh = false;
            Assert.IsTrue(ship.Approach(home.Index));
            Assert.AreEqual(ShipPhase.Docked, ship.Phase);
            Assert.IsTrue(match.Apply(0, [40, 12, ship.Index, 1, (uint)point]));
            int heading = ship.Heading;
            for (int t = 0; t < 1500; t++)
            {
                match.Advance(1);
                if (ship.SlideTo != Ship.None) Assert.AreEqual(heading, ship.Heading);
                foreach (var (x, y) in Hull(ship)) Assert.IsFalse(game.QuayAt(x, y, -2 * Unit, out _), $"wheel {point}, {t}");
                if (ship.SlideTo == Ship.None && game.Map.Distance(ship.Position, place.Water) > 3) break;
            }
            Assert.AreEqual(0, ship.Damage);
            Assert.AreNotEqual(ShipPhase.Docked, ship.Phase);
            game.Ships.Remove(ship);
            place.Ship = 0;
        }
    }

    [TestMethod]
    public void TwoShipsChangePlacesAndAWorldInBetweenGoesOnAlike()
    {
        var match = Match();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(5);
        var place = game.SeaPlaceOf(home.Index);
        var first = Launch(game, place.Water, place.Course);
        var second = Launch(game, FarWater(game, place.Water, 9));
        first.Auto = second.Auto = first.Fresh = second.Fresh = false;
        Assert.IsTrue(first.Approach(home.Index));
        Assert.IsTrue(second.Approach(home.Index));
        match.Advance(500);
        Assert.IsTrue(first.Approach(away.Index));
        int compared = 0;
        bool[] phases = new bool[3];
        for (int t = 0; t < 60000 && (first.Phase != ShipPhase.Docked || second.Phase != ShipPhase.Docked); t++)
        {
            match.Advance(1);
            foreach (var ship in new[] { first, second }) Assert.IsNull(Clash(game, ship), $"{ship.Index} at {t}");
            int phase = first.SlideTo != Ship.None && first.SlideTo != first.Quay ? 0 : second.SlideTo != Ship.None && second.SlideTo == second.Quay ? 1 : first.SlideTo == first.Quay && first.Quay != Ship.None && first.SlideTo != Ship.None ? 2 : -1;
            if (phase < 0 || phases[phase]) continue;
            phases[phase] = true;
            match.Advance(30);
            while (match.Tick % 500 != 0) match.Advance(1);
            var copy = OnlineMatch.Create(1, Seed, null, null, 2, 0, 3, [40, 40], [], SeafaringTests.Rules, archipelago: true);
            Assert.IsTrue(MatchSnapshot.Restore(copy, MatchSnapshot.Write(match)));
            Assert.AreEqual(match.Checksum(), copy.Checksum());
            CollectionAssert.AreEqual(game.SeaData(), copy.Game.SeaData());
            for (int i = 0; i < 6; i++)
            {
                match.Advance(500);
                copy.Advance(500);
                Assert.AreEqual(match.Checksum(), copy.Checksum());
            }
            compared++;
        }
        Assert.AreEqual(home.Index, second.House);
        Assert.AreEqual(ShipPhase.Docked, second.Phase);
        Assert.AreEqual(away.Index, first.House);
        Assert.AreEqual(ShipPhase.Docked, first.Phase);
        Assert.IsGreaterThan(0, compared);
    }
}
