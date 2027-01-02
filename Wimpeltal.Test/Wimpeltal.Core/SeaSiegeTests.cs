using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;
using static Wimpeltal.Test.Core.LandingTests;
using static Wimpeltal.Test.Core.SeafaringTests;

namespace Wimpeltal.Test.Core;

// Rule 73: a Tribock on the coast against ships and harbours.
[TestClass]
public class SeaSiegeTests
{
    // A wagon of player 1 with two knights and six stones, and deep water in front of it.
    // Two knights for a wagon.
    internal static void Man(Game game, Tribock wagon)
    {
        for (int k = 0; k < 2; k++)
        {
            var knight = game.CreateSerf();
            knight.Player = 1;
            knight.Position = wagon.Position;
            knight.SerfType = Serf.Type.Knight2;
            game.AddKnight(knight);
            knight.SiegeTask = new SiegeOrder(knight, wagon, Castle(game, 1).FlagIndex) { Goal = wagon.Position };
            wagon.Attach(knight.SiegeTask);
            var board = typeof(Serf).GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).First(m => m.Name == "SetState");
            board.Invoke(knight, [Serf.State.TribockGuard, .. board.GetParameters().Skip(1).Select(p => p.DefaultValue)]);
        }
    }

    internal static (Tribock Wagon, uint Water) Battery(Game game, int near, int far)
    {
        game.CustomTribock = true;
        var map = game.Map;
        foreach (uint at in map.Isles[Isle(game, 1)].Tiles)
        {
            if (!game.WagonGround(at, null) || map.Paths(at) != 0 || map.HasFlag(at)) continue;
            var t = new Tribock(game, 1, 1, at) { Phase = SiegePhase.Ready, GuardTarget = 2, Stones = 6 };
            for (uint i = 61; i < 400; i++)
            {
                uint sea = map.PositionAddSpirally(at, i);
                if (map.Distance(at, sea) < near || map.Distance(at, sea) > far || !map.IsDeep(sea) || map.RoomAt(sea) < 3 || !t.CanFireFrom(at, sea, true)) continue;
                game.Tribocks.Add(t);
                Man(game, t);
                return (t, sea);
            }
        }
        Assert.Fail("no place for a wagon");
        return default;
    }

    [TestMethod]
    public void AShipAtAnchorIsHitAndSinks()
    {
        var match = Ready();
        var game = match.Game;
        var (wagon, water) = Battery(game, 6, 10);
        var ship = Launch(game, water);
        ship.Auto = ship.Fresh = false;
        Embark(game, ship, 2);
        ship.Cargo[(int)Good.GoldBar] = 4;
        ship.Cargo[(int)Good.Bread] = 3;
        game.AddGoldTotal(4);
        long gold = game.GoldTotal;
        Assert.IsTrue(Until(match, 60, () => wagon.HasOperators), $"{wagon.Guards}");
        Assert.IsFalse(match.Apply(0, [39, 19, wagon.Index, ship.Index]));
        Assert.IsTrue(match.Apply(1, [39, 19, wagon.Index, ship.Index]), $"sight {wagon.InSight(ship)} guards {wagon.Guards} stones {wagon.Stones} fighting {wagon.Fighting} phase {wagon.Phase} stand {wagon.CanStand(wagon.Position)} wait {wagon.WaitingToFire} cut {wagon.CuttingTrees} unlocked {game.TrebuchetUnlocked} orders {game.TakesOrders(game.GetPlayer(1))} burning {wagon.Burning}");
        int shots = 0, steps = 0;
        bool snapped = false;
        Assert.IsTrue(Until(match, 1200, () =>
        {
            if (game.SiegeShots.Count != 0 && game.SiegeShots[^1].Age < 50) shots++;
            steps = Math.Max(steps, ship.Damage);
            if (!snapped && game.SiegeShots.Exists(s => s.Prey != 0 && s.Age < s.Duration))
            {
                snapped = true;
                var guest = Guest();
                guest.Game.CustomTribock = true;
                Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)));
                using var save = new MemoryStream();
                GameSave.Write(save, game);
                var copy = HeadlessGame.Load(new MemoryStream(save.ToArray()));
                CollectionAssert.AreEqual(game.SiegeData(false), copy.SiegeData(false));
                copy.Close();
                var twin = Guest();
                twin.Game.CustomTribock = true;
                Assert.IsTrue(MatchSnapshot.Restore(twin, MatchSnapshot.Write(match)));
                twin.Advance(9000);
                guest.Advance(9000);
                Assert.AreEqual(twin.Checksum(), guest.Checksum());
                twin.Game.Close();
                guest.Game.Close();
            }
            return ship.Phase == ShipPhase.Sinking;
        }), $"{wagon.Phase} {wagon.Stones} stones, damage {ship.Damage}");
        Assert.IsTrue(snapped);
        Note($"sunk with {6 - wagon.Stones} stones, {game.Drift.Count} crates: {string.Join(", ", game.Drift.Select(d => $"{d.Count} {d.Good}"))}");
        Assert.AreEqual(gold - 2, game.GoldTotal, "Half of it floats.");
        Assert.AreEqual(2, game.Drift.Where(d => d.Good == Good.GoldBar).Sum(d => d.Count));
        // Another ship fishes them out.
        var other = Launch(game, water);
        Assert.IsTrue(Until(match, 120, () => game.Drift.Count == 0));
        Assert.AreEqual(2, other.Cargo[(int)Good.GoldBar]);
        Assert.AreEqual(2, other.Cargo[(int)Good.Bread]);
        Assert.AreEqual(gold - 2, game.GoldTotal);
        game.Close();
    }

    [TestMethod]
    public void CratesNobodyFetchesGoDown()
    {
        var match = Ready();
        var game = match.Game;
        var ship = Launch(game, HomeWater(game));
        ship.Cargo[(int)Good.GoldBar] = 3;
        game.AddGoldTotal(3);
        long gold = game.GoldTotal;
        ship.Hurt(3, 0);
        Assert.AreEqual(gold - 1, game.GoldTotal);
        match.Advance(50 * (Game.FloatSeconds + 3));
        Assert.AreEqual(0, game.Drift.Count);
        Assert.AreEqual(gold - 3, game.GoldTotal);
        game.Close();
    }

    // At anchor about nine in ten, under way a good half, and whoever turns hard gets away more often.
    [TestMethod]
    public void AShipUnderWayIsHarderToHit()
    {
        var match = Ready();
        var game = match.Game;
        var (wagon, water) = Battery(game, 7, 9);
        string result = "";
        double[] share = new double[3];
        for (int way = 0; way < 3; way++)
        {
            int hits = 0, all = 0;
            for (int n = 0; n < 900; n++)
            {
                var ship = new Ship(game, 50, 0) { Heading = Ship.AngleOfCourse(n % 6), Phase = way == 0 ? ShipPhase.Anchored : ShipPhase.Sailing };
                ship.PutAt(water);
                ship.Speed = way == 0 ? 0 : Ship.Cruise;
                if (way == 2) ship.Rudder = 90;
                var shot = new SiegeShot { Owner = 1, Duration = 50 + 8 * 12, Prey = 50 };
                game.AimAhead(shot, ship);
                // In a curve when the stone leaves, and on round it.
                for (int step = 0; step < shot.Duration / Ship.StepTicks && way > 0; step++)
                {
                    if (way == 2) ship.Heading += Ship.Cruise * 130 / 1280;
                    var (x, y) = ship.Drift(1);
                    ship.X += x;
                    ship.Y += y;
                }
                all++;
                if (ship.Covers(shot.AimX, shot.AimY)) hits++;
            }
            share[way] = 100.0 * hits / all;
            result += $" {share[way]:F0} %";
        }
        Note("hits at anchor, straight ahead, turning:" + result);
        Assert.IsGreaterThan(80.0, share[0]);
        Assert.IsTrue(share[1] is > 35 and < 65);
        Assert.IsLessThan(share[1] * .7, share[2]);
        game.Close();
    }

    [TestMethod]
    public void AWoundUpTribockWaitsForTheShip()
    {
        var match = Ready();
        var game = match.Game;
        var (wagon, water) = Battery(game, 6, 9);
        var far = Enumerable.Range(0, 2000).Select(i => game.Map.PositionAddSpirally(water, (uint)i)).First(p =>
            game.Map.IsDeep(p) && game.Map.RoomAt(p) > 2 && game.Map.Distance(p, wagon.Position) is > 15 and < 23 && game.Map.WatersAt(p) == game.Map.WatersAt(water));
        var ship = Launch(game, far);
        ship.Auto = ship.Fresh = false;
        Assert.IsTrue(Until(match, 60, () => wagon.HasOperators));
        Assert.IsTrue(match.Apply(1, [39, 19, wagon.Index, ship.Index]), $"sight {wagon.InSight(ship)} guards {wagon.Guards} stones {wagon.Stones} fighting {wagon.Fighting} phase {wagon.Phase} stand {wagon.CanStand(wagon.Position)} wait {wagon.WaitingToFire} cut {wagon.CuttingTrees} unlocked {game.TrebuchetUnlocked} orders {game.TakesOrders(game.GetPlayer(1))} burning {wagon.Burning}");
        match.Advance(4000);
        Assert.IsTrue(wagon.LiesInWait, $"{wagon.Phase} {wagon.Elapsed}");
        Assert.AreEqual(6, wagon.Stones);
        Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, water, 0]));
        Assert.IsTrue(Until(match, 120, () => wagon.Stones == 5), $"{wagon.Phase} {ship.Position}");
        Assert.IsTrue(match.Apply(1, [39, 4, wagon.Index, 0]), "He may call it off.");
        game.Close();
    }

    [TestMethod]
    public void AHarbourUnderFireBurnsAfterThreeHits()
    {
        var match = Ready();
        var game = match.Game;
        var harbour = Place(game, Building.Type.Harbour, Coast(game, Isle(game, 0), 1, near: Castle(game, 0).Position)[0]);
        match.Advance(50);
        for (int hit = 1; hit < 3; hit++)
        {
            Assert.IsFalse(harbour.Strike(1));
            Assert.AreEqual(hit, harbour.SiegeDamage);
        }
        Assert.IsFalse(game.OpenHarbour(harbour.Index, 0) && harbour.SiegeDamage < 2);
        Assert.IsTrue(harbour.Strike(1));
        game.Close();
    }

    // Texts of Jost without a recording are named in two places. The package breaks if they differ.
    [TestMethod]
    public void SilentHintsOfJostAreTheSameInPageAndPackage()
    {
        string root = Path.GetFullPath(Path.Combine(Folder(), "../.."));
        var page = Regex.Match(File.ReadAllText(Path.Combine(root, "Wimpeltal.Web/wwwroot/advisor-panel.js")), @"silent = new Set\(\[(.*?)\]\)", RegexOptions.Singleline);
        var package = Regex.Match(File.ReadAllText(Path.Combine(root, "Publish-Web.ps1")), @"\$key -notin (.*?)\)", RegexOptions.Singleline);
        Assert.IsTrue(page.Success && package.Success);
        static string[] Keys(string list) => Regex.Matches(list, @"[""'](\w+)[""']").Select(m => m.Groups[1].Value).Where(k => k is not ("show" or "close")).Order().ToArray();
        Assert.IsGreaterThan(10, Keys(page.Groups[1].Value).Length);
        CollectionAssert.AreEqual(Keys(page.Groups[1].Value), Keys(package.Groups[1].Value));

        static string Folder([CallerFilePath] string source = null) => Path.GetDirectoryName(source);
    }
}
