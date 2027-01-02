using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.SeafaringTests;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

// Inertia, long curves, collisions and damage.
[TestClass]
public class SailingTests
{
    const int Unit = Ship.Unit;

    // Deep water with the most room around it, and the heading with the longest clear way.
    internal static (uint Tile, int Point, int Length) OpenSea(Game game, bool towardsLand = false)
    {
        var map = game.Map;
        (uint, int, int) best = default;
        foreach (uint p in map.Geometry.Where(p => map.RoomAt(p) == 4 && p % 7 == 0))
            for (int point = 0; point < 128; point += 8)
            {
                int length = 0;
                var (x, y) = Ship.PlaceOf(map, p);
                while (length < 1400)
                {
                    int far = (length + 8) * Unit, a = point * 512;
                    uint at = Ship.TileAt(map, x + (int)((long)far * Ship.Cos(a) / 16384), y + (int)((long)far * Ship.Sin(a) / 16384));
                    if (!map.IsDeep(at) || !towardsLand && map.RoomAt(at) < 3) break;
                    length += 8;
                }
                if (length > best.Item3 && (!towardsLand || length < 700)) best = (p, point, length);
            }
        return best;
    }

    static Ship At(Game game, uint tile, int point, uint owner = 0)
    {
        var ship = game.AddShip(owner, tile, 0);
        ship.Heading = point * 512;
        ship.Auto = ship.Fresh = false;
        return ship;
    }

    static void Helm(OnlineMatch match, Ship ship, uint sails, int point) => Assert.IsTrue(match.Apply((int)ship.Owner, [40, 12, ship.Index, sails, (uint)(point & 127)]));

    [TestMethod]
    public void AShipGathersWayGlidesAndTurnsInWideCurves()
    {
        int lastTurn = 0, lastGlide = 0;
        foreach (uint sails in new uint[] { 1, 2, 3 })
        {
            var match = Match();
            var game = match.Game;
            var (sea, point, _) = OpenSea(game);
            var ship = At(game, sea, point);
            Helm(match, ship, sails, point);
            int most = new[] { 0, Ship.SmallSail, Ship.Cruise, Ship.FullSail }[sails], start = ship.X, ticks = 0, before = 0, half = 0;
            while (ship.Speed < most && ticks < 9000)
            {
                before = ship.Speed;
                match.Advance(1);
                ticks += (int)game.GameSpeed;
                Assert.IsLessThanOrEqualTo(8 * ((int)game.GameSpeed / 4 + 1), ship.Speed - before);
                if (ship.Speed < most / 2) half = ticks;
            }
            Assert.AreEqual(most, ship.Speed);
            // A whole circle at this speed.
            int x0 = ship.X, x1 = ship.X, turned = 0, heading = ship.Heading, steps = 0, sharpest = 0;
            var copy = new Ship(game, 99, 0) { X = ship.X, Y = ship.Y, Heading = ship.Heading, Speed = ship.Speed, Phase = ShipPhase.Sailing };
            // On paper, without shores.
            while (turned < Ship.Circle && steps++ < 4000)
            {
                int old = copy.Heading;
                copy.Turn(copy.Heading + 16000);
                turned += Ship.Arc(old, copy.Heading);
                sharpest = Math.Max(sharpest, Ship.Arc(old, copy.Heading));
                x0 = Math.Min(x0, copy.X);
                x1 = Math.Max(x1, copy.X);
            }
            int wide = (x1 - x0) / Unit;
            int gx = ship.X, gy = ship.Y, rest = 0;
            copy = new Ship(game, 99, 0) { X = gx, Y = gy, Heading = 0, Speed = ship.Speed, Phase = ShipPhase.Sailing };
            while (copy.Speed > 0) { copy.Coast(); rest++; }
            int glide = (copy.X - gx) / Unit;
            Note($"sails {sails}: {most * 25f / Unit:0} units/s = {most / 512f:0.0} settlers, half speed after {half / 100f:0.0} s, full after {ticks / 100f:0.0} s, circle {wide} units = {wide / 32f:0.0} fields, turns at most {sharpest * 360f / Ship.Circle * 25:0} degrees/s, glides {glide} units = {glide / 32f:0.0} fields in {rest / 25f:0.0} s");
            Assert.IsGreaterThan(lastTurn, wide);
            Assert.IsGreaterThan(lastGlide, glide);
            lastTurn = wide;
            lastGlide = glide;
        }
    }

    [TestMethod]
    public void AVoyageHasNoKinksAndEndsAtItsGoal()
    {
        var match = Match();
        var game = match.Game;
        uint start = game.SeaFront(Coast(game, Isle(game, 0), 1)[0], null), goal = game.SeaFront(Coast(game, FreeIsle(game), 1)[0], null);
        var ship = Launch(game, start);
        Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, goal, 0]));
        Assert.IsFalse(match.Apply(1, [40, 1, ship.Index, start, 0]), "Only the owner gives orders.");
        Assert.IsFalse(match.Apply(1, [40, 12, ship.Index, 3, 0]), "Only the owner takes the helm.");
        int ticks = 0, fastest = 0, corners = ship.Route.Count, X = ship.X, Y = ship.Y, heading = ship.Heading;
        while (ship.Phase == ShipPhase.Sailing && ticks < 100000)
        {
            match.Advance(1);
            ticks += (int)game.GameSpeed;
            int steps = (int)game.GameSpeed / Ship.StepTicks + 1, now = Ship.Arc(heading, ship.Heading);
            Assert.IsLessThanOrEqualTo(215 * steps, Math.Abs(now), "No sharp turn.");
            Assert.IsLessThanOrEqualTo(Ship.Cruise * steps + 200, Math.Sqrt(Math.Pow(ship.X - X, 2) + Math.Pow(ship.Y - Y, 2)), "No jump.");
            (X, Y, heading) = (ship.X, ship.Y, ship.Heading);
            fastest = Math.Max(fastest, ship.Speed);
            Assert.IsTrue(game.Map.IsSea(ship.Position));
        }
        Assert.IsTrue(ship.LiesAt(goal));
        Assert.AreEqual(ShipPhase.Anchored, ship.Phase);
        Assert.AreEqual(0, ship.Damage);
        Note($"{game.Map.Distance(start, goal)} fields, {corners} corners, {ticks / 100} game seconds, fastest {fastest / 512f:0.0} settlers");
        Assert.AreEqual(Ship.Cruise, fastest);

        Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, start, 0]));
        while (ship.Speed < 900) match.Advance(1);
        Assert.IsTrue(match.Apply(0, [40, 2, ship.Index, 0, 0]));
        Assert.IsFalse(ship.CanStop);
        uint at = ship.Position;
        for (int i = 0; i < 3000 && ship.Phase == ShipPhase.Sailing; i++) match.Advance(1);
        Assert.AreEqual(ShipPhase.Anchored, ship.Phase);
        Assert.IsInRange(1, 9, game.Map.Distance(at, ship.Position));
        // Land is no destination.
        Assert.IsFalse(match.Apply(0, [40, 1, ship.Index, Coast(game, FreeIsle(game), 1)[0], 0]));
    }

    [TestMethod]
    public void ShipsOnTheirOwnNeverTouchAndNeverBlockEachOtherForGood()
    {
        foreach (string seed in new[] { Seed, "8112233445566778" })
        {
            var match = Match(seed: seed);
            var game = match.Game;
            var quays = game.Map.Isles.SelectMany(i => Coast(game, i.Id, 2)).Select(p => game.SeaFront(p, null)).Distinct().Take(8).ToArray();
            var ships = quays.Take(6).Select((w, i) => Launch(game, w, i % 6)).ToArray();
            var random = new System.Random(5);
            int arrivals = 0, touches = 0, patience = 0, ground = 0, steps = 0, shallow = 0, quickest = 0;
            for (int t = 0; t < 120000; t++)
            {
                foreach (var ship in ships)
                    if (ship.Phase == ShipPhase.Anchored || random.Next(4000) == 0)
                    {
                        if (ship.Phase == ShipPhase.Anchored) arrivals++;
                        uint goal = quays[random.Next(quays.Length)];
                        if (!ships.Any(s => s.Destination == goal || s.Phase == ShipPhase.Anchored && game.Map.Distance(s.Position, goal) < 3)) match.Apply(0, [40, 1, ship.Index, goal, 0]);
                    }
                match.Advance(1);
                if (t % 5 != 0) continue;
                for (int a = 0; a < ships.Length; a++)
                {
                    steps++;
                    patience = Math.Max(patience, ships[a].Waiting);
                    if (ships[a].Aground && ships[a].Speed > 350) { ground++; quickest = Math.Max(quickest, ships[a].Speed); }
                    if (!game.Map.IsSea(ships[a].Position)) shallow++;
                    for (int b = a + 1; b < ships.Length; b++) if (ships[a].Overlaps(ships[b])) touches++;
                }
            }
            Note($"{arrivals} arrivals, longest wait {patience / 100} s, of {steps} looks: {touches} touching, {ground} bow or stern at the shore under way (fastest {quickest}), {shallow} on it");
            Assert.IsTrue(ships.All(s => s.Damage == 0));
            Assert.AreEqual(0, shallow);
            Assert.IsGreaterThan(60, arrivals);
            Assert.IsLessThan(steps / 500, touches);
            Assert.IsLessThan(steps / 200, ground);
            Assert.IsLessThan(95 * 100, patience);
        }
    }

    static void Run(OnlineMatch match, Func<bool> until, int most = 4000)
    {
        for (int i = 0; i < most && !until(); i++) match.Advance(1);
        Assert.IsTrue(until());
    }

    [TestMethod]
    public void TheShoreHurtsOnlyAFastShipAndLetsItGoAgain()
    {
        for (uint sails = 1; sails <= 3; sails++)
        {
            var match = Match();
            var game = match.Game;
            var (sea, point, length) = OpenSea(game, true);
            Assert.IsGreaterThan(500, length);
            var ship = At(game, sea, point);
            Helm(match, ship, sails, point);
            Run(match, () => game.Blows.Count > 0);
            Assert.AreEqual((int)sails - 1, ship.Damage, $"sails {sails}");
            Assert.AreEqual(0, ship.Speed);
            if (sails > 1) Assert.AreEqual(0, ship.Wounds[0], "The bow.");
            // It counts once, even if the sails are set again at once.
            int blows = game.Blows.Count;
            Helm(match, ship, 1, point);
            match.Advance(300);
            Assert.AreEqual((int)sails - 1, ship.Damage);
            // And off again under its own sails, however it lies.
            Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, sea, 0]));
            Run(match, () => ship.LiesAt(sea), 12000);
            Assert.AreEqual((int)sails - 1, ship.Damage);
        }
    }

    [TestMethod]
    public void TwoShipsSufferByTheSpeedAgainstEachOther()
    {
        // The ship that is rammed: lies still, comes the other way, crosses.
        foreach (string how in new[] { "still", "head-on", "across", "gentle" })
        {
            var match = Match();
            var game = match.Game;
            var (sea, point, length) = OpenSea(game);
            Assert.IsGreaterThan(900, length);
            var ship = At(game, sea, point);
            int far = (how == "gentle" ? 150 : how == "head-on" ? 900 : 600) * Unit, a = point * 512;
            var other = At(game, sea, how == "across" || how == "still" ? point + 32 : point + 64, 1);
            other.X += (int)((long)far * Ship.Cos(a) / 16384);
            other.Y += (int)((long)far * Ship.Sin(a) / 16384);
            Helm(match, ship, how == "gentle" ? 1u : how == "head-on" ? 2u : 3u, point);
            if (how == "head-on") Helm(match, other, 2, point + 64);
            Run(match, () => game.Blows.Count > 0);
            Note($"{how}: {ship.Damage} and {other.Damage}, sides {string.Join(",", ship.Wounds)} and {string.Join(",", other.Wounds)}");
            int want = how == "gentle" ? 0 : 2;
            Assert.AreEqual(want, ship.Damage);
            Assert.AreEqual(want, other.Damage);
            if (want != 0) Assert.AreEqual(0, ship.Wounds[0]);
            if (how is "still" or "across") Assert.IsTrue(other.Wounds[0] is 1 or 2);
            match.Advance(200);
            Assert.AreEqual(want, ship.Damage);
            Assert.IsFalse(ship.Overlaps(other), how);
            // Both get away.
            Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, sea, 0]));
            Run(match, () => ship.LiesAt(sea), 12000);
        }
    }

    [TestMethod]
    public void ASelfSteeringShipStopsBeforeOneThatCrosses()
    {
        var match = Match();
        var game = match.Game;
        var (sea, point, _) = OpenSea(game);
        var ship = At(game, sea, point);
        int a = point * 512, far = 800 * Unit;
        uint goal = Ship.TileAt(game.Map, ship.X + (int)((long)far * Ship.Cos(a) / 16384), ship.Y + (int)((long)far * Ship.Sin(a) / 16384));
        var other = At(game, sea, point + 32, 1);
        other.X += (int)((long)far / 2 * Ship.Cos(a) / 16384);
        other.Y += (int)((long)far / 2 * Ship.Sin(a) / 16384);
        Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, goal, 0]));
        Run(match, () => ship.LiesAt(goal), 20000);
        Assert.AreEqual(0, ship.Damage + other.Damage);
        Assert.AreEqual(0, game.Blows.Count);
    }

    [TestMethod]
    public void TheThirdStepSinksAShipAndSavesItsPeople()
    {
        var match = Match();
        var game = match.Game;
        var ship = At(game, OpenSea(game).Tile, 0);
        ship.Settlers = 3;
        ship.Cargo[(int)Good.Plank] = 5;
        var store = Castle(game, 0).Inventory;
        Run(match, () => Castle(game, 0).IsDone);
        int People() => game.Serfs.Count(s => s.Index != 0 && s.Player == 0);
        int before = People();
        var knight = game.Serfs.First(s => s.Index != 0 && s.Player == 0 && s.IsKnight && s.SerfState == Serf.State.IdleInStock);
        store.CallInternal(knight);
        knight.Board();
        ship.Troops.Add(knight.Index);
        Assert.IsTrue(ship.Hurt(2, 1));
        Assert.IsFalse(ship.Hurt(2, 2));
        Assert.AreEqual(ShipPhase.Sinking, ship.Phase);
        Assert.AreEqual(0, ship.Loaded + ship.Settlers);
        // Three settlers are people of the castle again, the knight is the same one as before.
        Assert.AreEqual(before + 3, People());
        Assert.AreEqual(0, ship.Troops.Count);
        Assert.IsFalse(match.Apply(0, [40, 12, ship.Index, 3, 0]));
        Assert.IsTrue(MatchSnapshot.Write(match).Length > 0);
        match.Advance(Ship.SinkTicks);
        Assert.AreEqual(0, game.Ships.Count);
        Assert.AreEqual(Serf.State.IdleInStock, game.GetSerf(knight.Index).SerfState);
    }

    [TestMethod]
    public void AHarbourBreaksStandsStillAndIsRepaired()
    {
        foreach (int level in new[] { 1, 2 })
        {
            var match = Match();
            var game = match.Game;
            var (home, _) = TwoHarbours(game);
            var place = game.SeaPlaceOf(home.Index);
            match.Advance(50);
            var ship = At(game, place.Water, 0);
            var store = home.Inventory;
            store.SetCountOf(Good.Coal, 8);
            // A docked ship loads coal.
            Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, home.Index, 0]));
            Run(match, () => ship.Ready);
            Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, (uint)Good.Coal, 8]));
            game.RamHouse(home.Index, level, 1);
            Assert.AreEqual(level, home.SiegeDamage);
            game.RamHouse(home.Index, 2, 1);
            Assert.AreEqual(2, home.SiegeDamage, "Ships never tear a harbour down.");
            home.SiegeDamage = level;
            match.Advance(700);
            int loaded = ship.Cargo[(int)Good.Coal];
            Assert.AreEqual(8, loaded + (int)store.GetCountOf(Good.Coal));
            Note($"damage {level}: {loaded} loaded in {700 * game.GameSpeed / 100} s");
            if (level == 2) Assert.AreEqual(0, loaded); else Assert.IsInRange(1, 7, loaded);
            // The same order as for every damaged building.
            Assert.IsTrue(match.Apply(0, [39, 10, home.Index, home.Position]));
            Assert.AreEqual(0, home.RepairProgress);
            home.FinishSiegeRepair();
            Run(match, () => ship.Cargo[(int)Good.Coal] == 8);
        }
    }

    [TestMethod]
    public void AnyHarbourStopsAFastShip()
    {
        var match = Match();
        var game = match.Game;
        var (home, _) = TwoHarbours(game);
        var place = game.SeaPlaceOf(home.Index);
        var map = game.Map;
        uint jetty = map.Quays.Where(q => q.Value == home.Index).Select(q => q.Key).OrderBy(q => map.Distance(q, place.Water)).ThenBy(q => q).First();
        var (jx, jy) = Ship.PlaceOf(map, jetty);
        // From the side with the longest clear way.
        int best = 0, point = 0;
        for (int p = 0; p < 128; p++)
        {
            int length = 60;
            while (length < 900 && map.IsDeep(Ship.TileAt(map, jx + (int)((long)length * Unit * Ship.Cos(p * 512) / 16384), jy + (int)((long)length * Unit * Ship.Sin(p * 512) / 16384)))) length += 8;
            if (length > best) { best = length; point = p; }
        }
        Assert.IsGreaterThan(400, best);
        var ship = At(game, place.Water, point + 64);
        ship.X = jx + (int)((long)(best - 60) * Unit * Ship.Cos(point * 512) / 16384);
        ship.Y = jy + (int)((long)(best - 60) * Unit * Ship.Sin(point * 512) / 16384);
        Helm(match, ship, 2, point + 64);
        Run(match, () => game.Blows.Count > 0);
        Note($"run-up {best - 60}: ship {ship.Damage}, harbour {home.SiegeDamage}, blow {(game.Blows[0].Blow.X - jx) / Unit},{(game.Blows[0].Blow.Y - jy) / Unit} from the jetty, done {home.IsDone}, from {point}");
        Assert.AreEqual(1, ship.Damage);
        Assert.AreEqual(1, home.SiegeDamage);
    }

    [TestMethod]
    public void AShipSentToATakenQuayGoesInWhenItIsFree()
    {
        var match = Match();
        var game = match.Game;
        var (home, other) = TwoHarbours(game);
        match.Advance(50);
        var first = At(game, game.SeaPlaceOf(home.Index).Water, 0);
        Assert.IsTrue(match.Apply(0, [40, 9, first.Index, home.Index, 0]));
        Run(match, () => first.Ready);
        var second = At(game, game.SeaPlaceOf(other.Index).Water, 0);
        Assert.IsTrue(match.Apply(0, [40, 9, second.Index, home.Index, 0]));
        Run(match, () => second.Phase == ShipPhase.Anchored, 12000);
        Assert.IsTrue(first.Ready);
        Assert.IsTrue(match.Apply(0, [40, 9, first.Index, other.Index, 0]));
        Run(match, () => second.Ready && second.House == home.Index, 12000);
        Run(match, () => first.Ready && first.House == other.Index, 12000);
    }

    [TestMethod]
    public void TheCrewMendsTheHullAtItsOwnQuay()
    {
        var match = Match();
        var game = match.Game;
        var (home, _) = TwoHarbours(game);
        match.Advance(50);
        var ship = At(game, game.SeaPlaceOf(home.Index).Water, 0);
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, home.Index, 0]));
        Run(match, () => ship.Ready);
        IEnumerable<string> Jost() => SettlementAdvisor.Evaluate(game, game.GetPlayer(0)).Select(h => h.Key);
        Assert.IsFalse(Jost().Contains("seaBump"));
        ship.Hurt(2, 1);
        Assert.IsTrue(Jost().Contains("seaBump"));
        var store = home.Inventory;
        store.SetCountOf(Good.Plank, 8);
        store.SetCountOf(Good.Steel, 2);
        match.Advance(100);
        Assert.AreEqual(4u, store.GetCountOf(Good.Plank));
        Assert.AreEqual(1u, store.GetCountOf(Good.Steel));
        Assert.AreEqual(2, ship.Damage);
        Run(match, () => ship.Damage == 1);
        Run(match, () => ship.Damage == 0);
        Assert.AreEqual(0u, store.GetCountOf(Good.Plank));
        Assert.AreEqual(0u, store.GetCountOf(Good.Steel));
    }

    [TestMethod]
    public void TwoDevicesAgreeInTheMiddleOfACurveAndOfABlow()
    {
        var host = Match();
        var guest = Match(1);
        var game = host.Game;
        var (sea, point, _) = OpenSea(game, true);
        foreach (var match in new[] { host, guest })
        {
            At(match.Game, sea, point);
            At(match.Game, OpenSea(match.Game).Tile, 0, 1);
            Helm(match, match.Game.Ships[0], 3, point + 20);
        }
        void Both(int n) { host.Advance(n); guest.Advance(n); }
        void Same(string when)
        {
            CollectionAssert.AreEqual(host.Game.SeaData(), guest.Game.SeaData(), when);
            var later = OnlineMatch.Create(1, Seed, null, null, 2, 0, 3, [40, 40], [], SeafaringTests.Rules, archipelago: true);
            Assert.IsTrue(MatchSnapshot.Restore(later, MatchSnapshot.Write(host)), when);
            CollectionAssert.AreEqual(host.Game.SeaData(), later.Game.SeaData(), when);
            guest = later;
        }
        Both(33);
        Same("curve");
        foreach (var match in new[] { host, guest }) Helm(match, match.Game.Ships[0], 3, point);
        for (int i = 0; i < 4000 && game.Blows.Count == 0; i++) Both(1);
        Both(2);
        Assert.IsTrue(game.Ships[0].PushX != 0 || game.Ships[0].PushY != 0);
        Same("blow");
        Both(500);
        Same("afterwards");
    }
}
