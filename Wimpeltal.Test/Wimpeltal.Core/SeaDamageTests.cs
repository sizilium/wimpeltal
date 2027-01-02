using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;
using static Wimpeltal.Test.Core.LandingTests;
using static Wimpeltal.Test.Core.SeafaringTests;
using static Wimpeltal.Test.Core.SeaSiegeTests;

namespace Wimpeltal.Test.Core;

// What damage does to a ship, and what one or two stones of a Tribock do.
[TestClass]
public class SeaDamageTests
{
    // Three quarters and one half of everything, full again as soon as the hull is mended.
    [TestMethod]
    public void ADamagedShipIsSlowerAndTurnsSlower()
    {
        var match = Ready();
        var game = match.Game;
        uint sea = HomeWater(game);
        var trim = typeof(Ship).GetMethod("Trim", BindingFlags.Instance | BindingFlags.NonPublic);
        (int Top, int Early, int Turned) Measure(int damage, bool mended = false)
        {
            var ship = new Ship(game, 50, 0) { Phase = ShipPhase.Anchored };
            ship.PutAt(sea);
            ship.Hurt(damage, 1);
            if (mended) ship.Wounds.Clear();
            Assert.IsTrue(ship.TakeHelm(3, 0));
            int early = 0;
            for (int i = 0; i < 4000; i++)
            {
                trim.Invoke(ship, [Ship.FullSail, false]);
                if (i == 150) early = ship.Speed;
            }
            int top = ship.Speed, heading = ship.Heading;
            ship.Speed = 400;
            for (int i = 0; i < 150; i++) ship.Turn(heading + 30000);
            return (top, early, Ship.Arc(heading, ship.Heading));
        }
        var (whole, light, heavy) = (Measure(0), Measure(1), Measure(2));
        Note($"top {whole.Top} {light.Top} {heavy.Top}, after 12 s {whole.Early} {light.Early} {heavy.Early}, turned {whole.Turned} {light.Turned} {heavy.Turned}");
        Assert.AreEqual(Ship.FullSail * 3 / 4, light.Top);
        Assert.AreEqual(Ship.FullSail / 2, heavy.Top);
        Assert.IsTrue(whole.Early > light.Early && light.Early > heavy.Early);
        Assert.AreEqual(.75, (double)light.Turned / whole.Turned, .08);
        Assert.AreEqual(.5, (double)heavy.Turned / whole.Turned, .08);
        Assert.AreEqual(whole, Measure(2, true));
        game.Close();
    }

    // However damaged and loaded: every ship gets to its quay, comes alongside and leaves it again.
    [TestMethod]
    public void ADamagedShipStillReachesItsQuay()
    {
        string times = "";
        foreach (int damage in new[] { 0, 1, 2 })
        {
            var match = Ready();
            var game = match.Game;
            var (home, away) = TwoHarbours(game);
            match.Advance(50);
            var ship = Launch(game, HomeWater(game));
            ship.Auto = ship.Fresh = false;
            ship.Cargo[(int)Good.Coal] = Ship.Hold;
            ship.Hurt(damage, 1);
            int seconds = 0;
            foreach (var goal in new[] { home, away, home })
            {
                Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, goal.Index, 0]));
                int t = 0;
                for (; t < 1500 && !(ship.Ready && ship.House == goal.Index); t++)
                {
                    // Nothing to mend it with, so that it stays as slow as it is.
                    foreach (var h in new[] { home, away }) h.Inventory.SetCountOf(Good.Steel, 0);
                    match.Advance(50);
                }
                Assert.IsLessThan(1500, t, $"damage {damage}: {ship.Phase} at {ship.Position}");
                Assert.AreEqual(damage, ship.Damage);
                seconds += t;
            }
            times += $" {seconds}";
            game.Close();
        }
        Note("three voyages in seconds, whole, damaged, badly damaged:" + times);
    }

    [TestMethod]
    public void TheFirstStoneDamagesBadlyTheSecondSinks()
    {
        foreach (int before in new[] { 0, 1 })
        {
            var match = Ready();
            var game = match.Game;
            var (wagon, water) = Battery(game, 6, 10);
            var ship = Launch(game, water);
            ship.Auto = ship.Fresh = false;
            ship.Hurt(before, 0);
            Assert.IsTrue(Until(match, 60, () => wagon.HasOperators));
            Assert.IsTrue(match.Apply(1, [39, 19, wagon.Index, ship.Index]));
            bool badly = false;
            Assert.IsTrue(Until(match, 1200, () => { badly |= ship.Damage == 2; Assert.IsFalse(before == 0 && ship.Damage == 1); return ship.Phase == ShipPhase.Sinking; }));
            Assert.AreEqual(before == 0, badly);
            game.Close();
        }
    }

    [TestMethod]
    public void JostWarnsOfATribockAndTellsOfTheLanding()
    {
        var match = Ready();
        var game = match.Game;
        var player = game.GetPlayer(0);
        var (wagon, water) = Battery(game, 6, 10);
        var ship = Launch(game, water);
        ship.Auto = ship.Fresh = false;
        AdvisorHint[] Said(string key) => SettlementAdvisor.Evaluate(game, player).Where(h => h.Key == key).ToArray();
        Assert.IsEmpty(Said("seaLand"));
        Embark(game, ship, 2);
        var land = Said("seaLand");
        Assert.HasCount(1, land);
        Assert.IsFalse(SettlementAdvisor.SeaHintDone(game, player, land[0]));
        Assert.IsTrue(Until(match, 60, () => wagon.HasOperators));
        Assert.IsEmpty(Said("seaTribock"));
        Assert.IsTrue(match.Apply(1, [39, 19, wagon.Index, ship.Index]));
        var hunted = Said("seaTribock");
        Assert.HasCount(1, hunted);
        Assert.IsFalse(SettlementAdvisor.SeaHintDone(game, player, hunted[0]));
        Assert.IsTrue(match.Apply(1, [39, 4, wagon.Index, 0]));
        Assert.IsTrue(Until(match, 90, () => wagon.Prey == 0));
        Assert.IsTrue(SettlementAdvisor.SeaHintDone(game, player, hunted[0]));
        game.Close();
    }

    // A ship passes a Tribock that is wound up and waits, from one side of its reach to the other.
    // Dodge: in curves, the wheel goes over every four seconds.
    // Another wagon beside the first, on the same shore.
    static Tribock Second(Game game, Tribock first)
    {
        var map = game.Map;
        uint at = Enumerable.Range(7, 200).Select(i => map.PositionAddSpirally(first.Position, (uint)i))
            .First(p => map.Distance(p, first.Position) >= 3 && game.WagonGround(p, null) && map.Paths(p) == 0 && !map.HasFlag(p));
        var wagon = new Tribock(game, 2, 1, at) { Phase = SiegePhase.Ready, GuardTarget = 2, Stones = 6 };
        game.Tribocks.Add(wagon);
        SeaSiegeTests.Man(game, wagon);
        return wagon;
    }

    // The longest straight way over open water past the wagon.
    static (int X, int Y, int Angle, int Half) Strait(Game game, Tribock wagon)
    {
        var map = game.Map;
        var (ox, oy) = Ship.PlaceOf(map, wagon.Position);
        (int X, int Y, int Angle, int Half) line = default;
        for (int angle = 0; angle < Ship.Circle; angle += 512 * 4)
            for (int off = 5; off < 10; off++)
            {
                int c = Ship.Cos(angle), s = Ship.Sin(angle), half = 0;
                int X(int along) => ox + (int)(((long)along * c - (long)off * 32 * s) * Ship.Unit / 16384);
                int Y(int along) => oy + (int)(((long)along * s + (long)off * 32 * c) * Ship.Unit / 16384);
                bool Open(int along) => Y(along) > 0 && Ship.TileAt(map, X(along), Y(along)) is var at && map.IsDeep(at) && map.RoomAt(at) > 2;
                while (half < 15 && Open(half * 32) && Open(-half * 32)) half++;
                if (--half > line.Half) line = (X(-half * 32), Y(-half * 32), angle, half);
            }
        return line;
    }

    // Two sound ships pass one wagon at the same time. Numbers, and what must never happen.
    [TestMethod]
    public void TwoShipsPassATribockTogether()
    {
        foreach (var (name, sails, dodge, abreast, order) in new[] { ("abreast, cruise", 2, false, true, false), ("abreast, in curves", 2, true, true, false), ("abreast, full sail", 3, false, true, false),
            ("astern, cruise", 2, false, false, false), ("astern, in curves", 2, true, false, false), ("astern, full sail", 3, false, false, false),
            ("abreast, sent", 2, false, true, true), ("astern, sent", 2, false, false, true) })
        {
            var match = Ready();
            var game = match.Game;
            var map = game.Map;
            var (wagon, _) = Battery(game, 5, 8);
            var line = Strait(game, wagon);
            Assert.IsTrue(Until(match, 60, () => wagon.HasOperators));
            int whole = 0, hurt = 0, sunk = 0, shots = 0, hits = 0, rammed = 0, late = 0;
            long cx = Ship.Cos(line.Angle), sy = Ship.Sin(line.Angle);
            const int trials = 60;
            for (int n = 0; n < trials; n++)
            {
                wagon.Stones = 6;
                var pair = new[] { Launch(game, Ship.TileAt(map, line.X, line.Y)), Launch(game, Ship.TileAt(map, line.X, line.Y)) };
                foreach (var ship in pair) ship.Auto = ship.Fresh = false;
                int back = abreast ? 0 : 150, aside = abreast ? 90 : 0;
                int px = line.X - (int)((back * cx + aside * sy) * Ship.Unit / 16384), py = line.Y - (int)((back * sy - aside * cx) * Ship.Unit / 16384);
                (pair[1].X, pair[1].Y) = (px, py);
                var prey = pair[n % 2];
                Assert.IsTrue(Until(match, 200, () => wagon.Phase is SiegePhase.Ready or SiegePhase.Idle), $"{wagon.Phase}");
                Assert.IsTrue(match.Apply(1, [39, 19, wagon.Index, prey.Index]), $"{wagon.Phase} sight {wagon.InSight(prey)}");
                Assert.IsTrue(Until(match, 200, () => wagon.Phase == SiegePhase.Winding && wagon.PhaseProgress > .9f), $"{wagon.Phase}");
                match.Advance(n * 37 % 200);
                (pair[0].X, pair[0].Y) = (line.X, line.Y);
                (pair[1].X, pair[1].Y) = (px, py);
                int long2 = 2 * line.Half * 32;
                uint goal = Ship.TileAt(map, line.X + (int)(long2 * cx * Ship.Unit / 16384), line.Y + (int)(long2 * sy * Ship.Unit / 16384));
                uint beside = Enumerable.Range(0, 400).Select(i => map.PositionAddSpirally(goal, (uint)i))
                    .First(p => map.Distance(p, goal) >= 4 && map.IsDeep(p) && map.RoomAt(p) > 2 && map.WatersAt(p) == map.WatersAt(goal));
                foreach (var ship in pair)
                {
                    ship.Heading = line.Angle;
                    ship.Speed = sails == 2 ? Ship.Cruise : Ship.FullSail;
                    Assert.IsTrue(match.Apply(0, order ? [40, 1, ship.Index, ship == pair[0] ? goal : beside, 0] : [40, 12, ship.Index, (uint)sails, (uint)(line.Angle / 512)]));
                }
                int side = 1, fired = wagon.Stones, t = 0, bumps = 0;
                long last = -100000;
                uint heard = game.Blows.Count == 0 ? 0 : game.Blows[^1].Number;
                // The last fields lie out of the way of the goals.
                bool Through(Ship ship) => !ship.Afloat || ((ship.X - line.X) * cx + (ship.Y - line.Y) * sy) / 16384 > (long2 - 192) * (long)Ship.Unit;
                for (; t < 9000 && !pair.All(Through); t += 4)
                {
                    match.Advance(4);
                    if (dodge && (t + n * 28) % 200 == 0)
                    {
                        side = -side;
                        foreach (var ship in pair.Where(s => s.Afloat)) match.Apply(0, [40, 12, ship.Index, (uint)sails, (uint)((line.Angle + side * 6000 & Ship.Circle - 1) / 512)]);
                    }
                    if (prey.Afloat) Assert.AreEqual(prey.Index, wagon.Prey, "It stays with its ship.");
                    if (wagon.Stones < fired)
                    {
                        // The whole time of winding lies between two shots.
                        Assert.IsGreaterThan(2700L, (t - last) * game.GameSpeed);
                        (fired, last) = (wagon.Stones, t);
                    }
                    int struck = 0;
                    foreach (var (number, _, blow) in game.Blows.Where(b => b.Number > heard).ToList())
                    {
                        heard = number;
                        if (blow.Other == ShipBlow.Stone) { if (blow.Level > 0) { hits++; struck++; } }
                        else if (blow.Other != ShipBlow.Salvage) { bumps++; }
                    }
                    Assert.IsLessThan(2, struck, "One stone, one ship.");
                }
                rammed += bumps;
                if (!pair.All(Through))
                {
                    late++;
                    // A blow takes the way off a ship. A new order gets both of them going again.
                    foreach (var ship in pair.Where(s => s.Afloat)) Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, ship == pair[0] ? goal : beside, 0]));
                    Assert.IsTrue(Until(match, 300, () => pair.All(Through)), "Nobody stays wedged.");
                }
                if (order) Assert.AreEqual(0, bumps, "Ships that were sent never ram each other.");
                whole += pair.Count(s => s.Afloat && s.Damage == 0);
                hurt += pair.Count(s => s.Afloat && s.Damage > 0);
                sunk += pair.Count(s => !s.Afloat);
                shots += 6 - wagon.Stones;
                match.Apply(1, [39, 4, wagon.Index, 0]);
                foreach (var ship in pair) game.Ships.Remove(ship);
                game.Drift.Clear();
                match.Advance(200);
            }
            Note($"{name}: of {2 * trials} ships {whole} sound, {hurt} damaged, {sunk} sunk; {(double)shots / trials:F2} shots a passage, {100 * hits / System.Math.Max(1, shots)} % hit, bumps {rammed}, not through {late}");
            game.Close();
        }
    }

    // What two wagons at the same strait do. Numbers only, see STAND.md.
    [TestMethod]
    public void TwoTribocksAtAStrait()
    {
        foreach (var (name, sails, dodge, wounds) in new[] { ("cruise", 2, false, 0), ("cruise, in curves", 2, true, 0), ("full sail", 3, false, 0), ("full sail, in curves", 3, true, 0),
            ("light damage, cruise", 2, false, 1), ("light damage, in curves", 2, true, 1), ("bad damage, cruise", 2, false, 2), ("bad damage, in curves", 2, true, 2) })
            foreach (bool two in new[] { false, true })
            {
                var (sunk, shots, hits, seconds) = Passages(sails, dodge, wounds, 100, two);
                Note($"{(two ? "two" : "one")}, {name}: {sunk} % sunk, {shots / 100.0:F2} shots, {(shots == 0 ? 0 : 100 * hits / shots)} % hit, {seconds:F0} s");
            }
    }

    static (int Sunk, int Shots, int Hits, double Seconds) Passages(int sails, bool dodge, int wounds, int trials, bool two = false)
    {
        var match = Ready();
        var game = match.Game;
        var (wagon, _) = Battery(game, 5, 8);
        var map = game.Map;
        var wagons = new System.Collections.Generic.List<Tribock> { wagon };
        if (two) wagons.Add(Second(game, wagon));
        var line = Strait(game, wagon);
        Assert.IsGreaterThan(5, line.Half);
        Assert.IsTrue(Until(match, 60, () => wagons.All(w => w.HasOperators)));
        int sunk = 0, shots = 0, hits = 0;
        long ticks = 0;
        for (int n = 0; n < trials; n++)
        {
            foreach (var w in wagons) w.Stones = 6;
            var ship = Launch(game, Ship.TileAt(map, line.X, line.Y));
            ship.Auto = ship.Fresh = false;
            ship.Hurt(wounds, 1);
            foreach (var w in wagons)
            {
                Assert.IsTrue(Until(match, 200, () => w.Phase is SiegePhase.Ready or SiegePhase.Idle), $"{w.Phase}");
                Assert.IsTrue(match.Apply(1, [39, 19, w.Index, ship.Index]), $"{w.Phase} sight {w.InSight(ship)}");
            }
            Assert.IsTrue(Until(match, 200, () => wagons.All(w => w.LiesInWait || w.Phase == SiegePhase.Winding && w.PhaseProgress > .9f)), $"{wagon.Phase}");
            match.Advance(n * 37 % 200);
            (ship.X, ship.Y, ship.Heading) = (line.X, line.Y, line.Angle);
            ship.Speed = (sails == 1 ? Ship.SmallSail : sails == 2 ? Ship.Cruise : Ship.FullSail) * (4 - wounds) / 4;
            Assert.IsTrue(match.Apply(0, [40, 12, ship.Index, (uint)sails, (uint)(line.Angle / 512)]));
            int side = 1;
            uint heard = game.Blows.Count == 0 ? 0 : game.Blows[^1].Number;
            for (int t = 0; t < 8000 && ship.Afloat; t += 4)
            {
                match.Advance(4);
                ticks += 4;
                if (dodge && (t + n * 28) % 200 == 0 && ship.Afloat)
                {
                    side = -side;
                    match.Apply(0, [40, 12, ship.Index, (uint)sails, (uint)((line.Angle + side * 6000 & Ship.Circle - 1) / 512)]);
                }
                foreach (var (number, _, blow) in game.Blows.Where(b => b.Number > heard).ToList())
                {
                    heard = number;
                    if (blow.Other == ShipBlow.Stone && blow.Level > 0) hits++;
                }
                long along = ((long)(ship.X - line.X) * Ship.Cos(line.Angle) + (long)(ship.Y - line.Y) * Ship.Sin(line.Angle)) / 16384;
                if (along > 2L * line.Half * 32 * Ship.Unit) break;
            }
            if (!ship.Afloat) sunk++;
            shots += wagons.Sum(w => 6 - w.Stones);
            foreach (var w in wagons) match.Apply(1, [39, 4, w.Index, 0]);
            game.Ships.Remove(ship);
            game.Drift.Clear();
            match.Advance(200);
        }
        game.Close();
        return (sunk, shots, hits, ticks / 50.0 / trials);
    }

    [TestMethod]
    public void ATribockAtAStraitIsFearedAndCurvesHelp()
    {
        const int trials = 100;
        var all = new System.Collections.Generic.Dictionary<string, (int Sunk, int Hit)>();
        foreach (var (name, sails, dodge, wounds) in new[] { ("full sail", 3, false, 0), ("full sail, in curves", 3, true, 0), ("cruise", 2, false, 0), ("cruise, in curves", 2, true, 0),
            ("small sail", 1, false, 0), ("small sail, in curves", 1, true, 0), ("damaged, full sail", 3, false, 1), ("damaged, in curves", 3, true, 1) })
        {
            var (sunk, shots, hits, seconds) = Passages(sails, dodge, wounds, trials);
            all[name] = (100 * sunk / trials, 100 * hits / System.Math.Max(1, shots));
            Note($"{name}: {100 * sunk / trials} % sunk, {(double)shots / trials:F2} shots, {(shots == 0 ? 0 : 100 * hits / shots)} % hit, {seconds:F0} s");
        }
        // One wagon may close a strait, there are other shores to land on. But a curve is worth it.
        foreach (string way in new[] { "full sail", "cruise", "small sail", "damaged, full sail" })
            Assert.IsLessThan(all[way].Hit * 4 / 5, all[way == "damaged, full sail" ? "damaged, in curves" : way + ", in curves"].Hit, way);
    }

    // The person who sails it by hand: boards and steel lie ready at home, at the quay it lies at, and nowhere else.
    [TestMethod]
    public void HomeKeepsTheBoardsForAShipThatIsOut()
    {
        var match = Ready();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(200);
        int Steel(Building port) => game.SeaPlaceOf(port.Index).Freight[(int)Good.Steel];
        var ship = Launch(game, HomeWater(game));
        Assert.IsTrue(match.Apply(0, [40, 3, ship.Index, home.Index, away.Index]));
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, away.Index, 0]));
        Assert.IsFalse(ship.Auto);
        match.Advance(200);
        Assert.AreEqual(0, Steel(home), "A sound ship needs nothing.");
        ship.Wounds.Add(1);
        match.Advance(200);
        Assert.AreEqual(ShipPhase.Sailing, ship.Phase);
        Assert.AreEqual(Ship.MendSteel, Steel(home), "under way");
        Assert.AreEqual(0, Steel(away));
        // Mended over there: the order at home lapses, nothing stays behind for ever.
        away.Inventory.SetCountOf(Good.Plank, Ship.MendBoards);
        away.Inventory.SetCountOf(Good.Steel, Ship.MendSteel);
        Assert.IsTrue(Until(match, 900, () => ship.Damage == 0), $"{ship.Phase} {ship.Mend}");
        match.Advance(200);
        Assert.AreEqual(0, Steel(home), "mended");
        // The home falls into other hands: no orders there for a stranger.
        ship.Wounds.Add(1);
        Assert.IsTrue(game.TakeHarbour(home, 1));
        match.Advance(200);
        Assert.AreEqual(0, Steel(home), "lost");
        game.Close();
    }
}
