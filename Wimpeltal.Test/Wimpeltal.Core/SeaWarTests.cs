using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.LandingTests;
using static Wimpeltal.Test.Core.SeafaringTests;

namespace Wimpeltal.Test.Core;

// Rule 73: rivals make war across the sea, guard their coast and help their partners.
[TestClass]
public class SeaWarTests
{
    static Game World(PlayerFace[] faces, uint skill = 40, uint size = 4)
    {
        var roster = faces.Select((face, i) => new PlayerInfo(face, PlayerInfo.PlayerColors[i], skill, 20)).ToArray();
        var random = new Random("4518273645182736");
        return new GameInfo(random, size, roster) { Island = true, Archipelago = true }.Instantiate(null, null, random);
    }

    [TestMethod]
    public void OnlyWarlikeRivalsLandAndNotEarly()
    {
        Assert.AreEqual(0, SeaStrategy.AssaultMinute(PlayerFace.LadyAmalie));
        Assert.AreEqual(0, SeaStrategy.AssaultMinute(PlayerFace.Kallina));
        foreach (var face in Enum.GetValues<PlayerFace>()) Assert.IsTrue(SeaStrategy.AssaultMinute(face) is 0 or >= 90, $"{face}");
    }

    [TestMethod]
    public void EveryPlaceOfEveryIslandCanBeAskedForItsCoast()
    {
        var game = World([PlayerFace.Frollin, PlayerFace.Kallina], size: 5);
        int near = 0;
        foreach (var isle in game.Map.Isles)
            foreach (uint at in isle.Tiles) if (SeaStrategy.NearTheSea(game.Map, at)) near++;
        Assert.IsGreaterThan(0, near);
        game.Close();
    }

    [TestMethod]
    public void AWarlikeRivalLandsAndComesHome()
    {
        var game = World([PlayerFace.HomenDoublehorn, PlayerFace.Frollin, PlayerFace.Sollok]);
        uint landed = 0;
        Ship ship = null;
        while (game.GameTime < 240 * 60 && ship == null)
        {
            game.Update();
            ship = game.Ships.Find(s => s.Beaching == 2 && s.Party.Count > 0);
        }
        Assert.IsNotNull(ship, "Nobody lands.");
        landed = game.GameTime / 60;
        Assert.IsGreaterThanOrEqualTo(90u, landed);
        Assert.IsGreaterThanOrEqualTo(4, game.GetFreeKnightCount(game.GetPlayer(ship.Owner)), "The castle is bare.");
        // Whatever becomes of it: the ship does not lie at that beach for ever.
        uint shore = ship.Shore, end = game.GameTime + 60 * 60;
        while (game.GameTime < end && game.Ships.Contains(ship) && ship.Beaching == 2 && ship.Shore == shore) game.Update();
        Assert.IsLessThan(end, game.GameTime, $"party {ship.Party.Count} foe {ship.Foe} recall {ship.Recall}");
        Note($"landed in minute {landed}, away again in minute {game.GameTime / 60}");
        game.Close();
    }

    [TestMethod]
    public void MenWhoAreCalledBackStayAboard()
    {
        var (match, ship, post) = Raid(4, 3);
        Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, post.Position, 0]));
        Assert.IsTrue(Until(match, 600, () => ship.Party.Count > 0));
        Assert.IsTrue(match.Apply(0, [40, 14, ship.Index, 0, 0]));
        Assert.IsTrue(Until(match, 600, () => !ship.MenAshore));
        for (int i = 0; i < 120; i++)
        {
            match.Advance(50);
            Assert.IsFalse(ship.MenAshore, $"{i}");
        }
        Assert.AreEqual(0u, ship.Foe);
        match.Game.Close();
    }

    [TestMethod]
    public void AShipBesideTheQuayThatIsKeptForItGoesIn()
    {
        var match = Ready();
        var game = match.Game;
        var (home, away) = TwoHarbours(game);
        match.Advance(200);
        var ship = Launch(game, game.SeaPlaceOf(away.Index).Water);
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, home.Index, 0]));
        Assert.IsTrue(Until(match, 300, () => game.SeaPlaceOf(home.Index).Ship == ship.Index && ship.Phase == ShipPhase.Sailing));
        ship.Route.Clear();
        ship.Destination = Ship.None;
        Assert.IsTrue(Until(match, 300, () => ship.Phase == ShipPhase.Docked), $"{ship.Phase}");
        game.Close();
    }

    [TestMethod]
    public void AnEngineOnTheCoastAimsAtAForeignShip()
    {
        var game = World([PlayerFace.LadyAmalie, PlayerFace.Kallina], size: 3);
        while (game.GameTime < 60 * 60 && !game.SeaPlans.Exists(p => p.Owner == 1 && p.Called)) game.Update();
        var (wagon, water) = SeaSiegeTests.Battery(game, 6, 10);
        var ship = Launch(game, water);
        ship.Auto = ship.Fresh = false;
        uint end = game.GameTime + 240;
        while (game.GameTime < end && wagon.Prey == 0) game.Update();
        Assert.AreEqual(ship.Index, wagon.Prey);
        game.Close();
    }

    [TestMethod]
    public void WaterInReachOfAForeignEngineIsKnown()
    {
        var game = Ready().Game;
        var (wagon, water) = SeaSiegeTests.Battery(game, 6, 10);
        uint foe = game.Players.First(p => !game.AreAllies(p.Index, wagon.Owner)).Index;
        Assert.AreEqual(1, SeaStrategy.EnginesOver(game, foe, [water]));
        Assert.AreEqual(0, SeaStrategy.EnginesOver(game, wagon.Owner, [water]));
        Assert.AreEqual(0, SeaStrategy.EnginesOver(game, foe, [wagon.Position]));
        game.Close();
    }

    [TestMethod]
    public void AWayGoesRoundWaterUnderFireWhereThereIsRoom()
    {
        var game = Ready().Game;
        var map = game.Map;
        int found = 0;
        for (uint a = 0; a < map.TileCount && found < 20; a += 97)
        {
            if (!map.IsDeep(a) || map.WatersAt(a) != map.LargestWaters) continue;
            uint b = map.PositionAdd(a, 24, 0);
            if (Fairway.Find(map, a, 0, b) is not { } plain) continue;
            var danger = new System.Collections.Generic.HashSet<uint>();
            for (uint i = 0; i < 61; i++) danger.Add(map.PositionAddSpirally(map.PositionAdd(a, 12, 0), i));
            var way = Fairway.Find(map, a, 0, b, null, -1, null, danger);
            Assert.IsNotNull(way);
            Assert.IsLessThanOrEqualTo(plain.Count(danger.Contains), way.Count(danger.Contains));
            if (plain.Count(danger.Contains) > 5 && !way.Exists(danger.Contains)) found++;
        }
        Assert.IsGreaterThan(5, found);
        game.Close();
    }

    // The smiths take every bar from the smelter. The hull still gets its steel.
    [TestMethod]
    public void ADamagedShipOfARivalIsMended()
    {
        var game = World([PlayerFace.LadyAmalie, PlayerFace.Kallina, PlayerFace.Frollin]);
        Ship ship = null;
        while (game.GameTime < 150 * 60 && ship == null)
        {
            game.Update();
            if (game.GameTime >= 100 * 60)
                ship = game.Ships.Find(s => s.Built && s.Auto && s.Phase == ShipPhase.Sailing && game.GetPlayer(s.Owner).GetCompletedBuildingCount(Building.Type.SteelSmelter) > 0);
        }
        Assert.IsNotNull(ship);
        Assert.IsTrue(ship.Hurt(Ship.StoneDamage, 1));
        // One wound after the other, four boards and one bar each.
        uint start = game.GameTime, first = 0;
        while (game.GameTime < start + 90 * 60 && ship.Damage > 0)
        {
            game.Update();
            if (first == 0 && ship.Damage == 1) first = game.GameTime;
        }
        Note($"first wound after {((int)first - (int)start) / 60} minutes, all after {(game.GameTime - start) / 60}");
        Assert.AreEqual(0, ship.Damage);
        game.Close();
    }

    [TestMethod]
    public void APartnerGetsGoodsByShip()
    {
        var match = Match(coop: true);
        var game = match.Game;
        bool Gives(SeaPlan p) => p.Tasks.Exists(t => t.Errand == SeaErrand.Gift &&
            game.Ships.Exists(s => s.Index == t.Ship && s.Phase == ShipPhase.Sailing && s.House == t.Goal && s.Loaded > 0));
        // The two rivals who are partners: one has plenty, as soon as both can be reached by ship.
        bool Ready(uint p) => game.SeaPlaces.Exists(h => h.Kind == Building.Type.Harbour && game.OpenHarbour(h.House, p) && game.GetBuilding(h.House).Player == p);
        Assert.IsTrue(Until(match, 120 * 60, () => Ready(2) && Ready(3) && game.Ships.Count(s => s.Owner == 2 && s.Built && s.Auto) > 1));
        bool given = false;
        for (int i = 0; i < 90 && !given; i++)
        {
            Inventory store = game.GetBuildingAtPosition(game.GetPlayer(2).CastlePosition).Inventory, poor = game.GetBuildingAtPosition(game.GetPlayer(3).CastlePosition).Inventory;
            foreach (var good in new[] { Resource.Type.Plank, Resource.Type.Stone, Resource.Type.Coal, Resource.Type.Fish })
                store.SetCountOf(good, Math.Max(store.GetCountOf(good), 60));
            foreach (var good in new[] { Resource.Type.Coal, Resource.Type.Fish, Resource.Type.Bread, Resource.Type.Meat, Resource.Type.Plank }) poor.SetCountOf(good, 0);
            given = Until(match, 60, () => game.SeaPlans.Exists(Gives));
        }
        Assert.IsTrue(given, "No gift.");
        var plan = game.SeaPlans.Find(Gives);
        var task = plan.Tasks.Find(t => t.Errand == SeaErrand.Gift);
        var harbour = game.GetBuilding(task.Goal);
        Assert.AreNotEqual(plan.Owner, harbour.Player);
        Assert.IsTrue(game.AreAllies(plan.Owner, harbour.Player));
        var ship = game.Ships.Find(s => s.Index == task.Ship);
        Assert.IsTrue(Until(match, 30 * 60, () => !plan.Tasks.Contains(task)), "The errand never ends.");
        Assert.AreEqual(0, ship.Cargo.Sum());
        Note($"gift to {harbour.Player} in minute {task.Since / 60}");
        game.Close();
    }

    // A wagon on the coast that cannot drive anywhere else is no failure. And it does not wait for a ship that is gone.
    [TestMethod]
    public void AnEngineOnTheCoastTurnsToTheNextShip()
    {
        var game = World([PlayerFace.LadyAmalie, PlayerFace.Kallina], size: 3);
        while (game.GameTime < 60 * 60 && !game.SeaPlans.Exists(p => p.Owner == 1 && p.Called)) game.Update();
        var (wagon, water) = SeaSiegeTests.Battery(game, 6, 10);
        Assert.IsTrue(SeaStrategy.OnWatch(wagon));
        var ship = Launch(game, water);
        ship.Auto = ship.Fresh = false;
        bool Within(int seconds, Func<bool> until)
        {
            uint end = game.GameTime + (uint)seconds;
            while (game.GameTime < end && !until()) game.Update();
            return until();
        }
        Assert.IsTrue(Within(240, () => wagon.Prey == ship.Index));
        uint far = Enumerable.Range(0, (int)game.Map.TileCount).Select(i => (uint)i)
            .First(p => game.Map.RoomAt(p) > 3 && game.Map.WatersAt(p) == game.Map.LargestWaters && game.Map.Distance(p, wagon.Position) > Tribock.Lookout + 6);
        ship.PutAt(far);
        ship.Route.Clear();
        Assert.IsTrue(Within(240, () => wagon.LiesInWait));
        var next = Launch(game, water);
        next.Auto = next.Fresh = false;
        Assert.IsTrue(Within(240, () => wagon.Prey == next.Index), $"prey {wagon.Prey} phase {wagon.Phase}");
        game.Close();
    }

    // There is no road between two islands. A merchant would only send a letter about it.
    [TestMethod]
    public void PartnersOnTwoIslandsTradeByShipAndBuildNoMerchant()
    {
        var match = Match(coop: true, seed: "1234567812345678"); // In two of five worlds the partners are busy for longer than three hours.
        var game = match.Game;
        bool Trades() => game.Ships.Exists(s => s.Owner is 2 or 3 && s.Gives && s.Auto && Enumerable.Range(0, s.Gift.Length).Any(i => s.Gift[i] > 0));
        Assert.IsTrue(Until(match, 170 * 60, Trades), "No standing route to the partner.");
        var ship = game.Ships.First(s => s.Owner is 2 or 3 && s.Gives);
        Assert.IsTrue(ship.Gift.All(n => n % 2 == 0), string.Join(",", ship.Gift));
        Assert.IsFalse(game.Buildings.Any(b => b.Index != 0 && b.Player is 2 or 3 && b.BuildingType == Building.Type.Merchant));
        Note($"route in minute {game.GameTime / 60}");
        game.Close();
    }

    // With half its rudder left the ship used to go round and round a landing place that lay inside its curve.
    [TestMethod]
    public void AShipNeverCirclesItsGoal()
    {
        var game = World([PlayerFace.LadyAmalie, PlayerFace.Kallina], size: 3);
        var map = game.Map;
        int sent = 0;
        string late = "";
        for (uint a = 0; a < map.TileCount && sent < 150; a += 37)
        {
            if (!map.IsDeep(a) || map.WatersAt(a) != map.LargestWaters || map.RoomAt(a) < 4) continue;
            for (int damage = 0; damage < 3; damage++)
            {
                var ship = Launch(game, a, (int)(a + damage) % 6);
                ship.Auto = ship.Fresh = false;
                ship.Cargo[(int)Resource.Type.Plank] = 8;
                ship.Settlers = 8;
                if (damage > 0) Assert.IsTrue(ship.Hurt(damage, 1));
                uint goal = map.PositionAddSpirally(a, 7 + a % 30);
                if (ship.Sail(goal))
                {
                    sent++;
                    // Under way already, with the goal abeam.
                    var (x, y) = Ship.PlaceOf(map, goal);
                    ship.Route.Clear();
                    ship.Route.Add(goal);
                    int away = (24 + sent * 4 % 40) * Ship.Unit, side = sent * 4099 & Ship.Circle - 1;
                    ship.X = x + (int)((long)away * Ship.Cos(side) / 16384);
                    ship.Y = y + (int)((long)away * Ship.Sin(side) / 16384);
                    ship.Heading = side + 16384 & Ship.Circle - 1;
                    ship.Speed = damage == 2 ? 180 : damage == 1 ? 270 : 360;
                    for (int i = 0; i < 4 * 60 * Global.TICKS_PER_SEC / Ship.StepTicks && ship.Phase == ShipPhase.Sailing; i++) ship.Step();
                    if (ship.Phase == ShipPhase.Sailing) late += $" {a}>{goal} d{damage}";
                }
                game.Ships.Remove(ship);
            }
        }
        Assert.IsGreaterThan(40, sent);
        Assert.AreEqual("", late);
        game.Close();
    }

    // A bar for the hull used to turn round for a smith at the next flag while the ship took on its load.
    [TestMethod]
    public void AShipThatIsBeingLoadedGetsSteelForItsHull()
    {
        var random = new Random("7478747874787478"); // A rival with ore and coal whose ship is at its first loading when it is mended.
        var faces = new[] { PlayerFace.LadyAmalie, PlayerFace.Kallina, PlayerFace.Frollin };
        var game = new GameInfo(random, 4, faces.Select((face, i) => new PlayerInfo(face, PlayerInfo.PlayerColors[i], 40, 20)).ToArray()) { Island = true, Archipelago = true }.Instantiate(null, null, random);
        game.RulesV76 = false; // The moment belongs to this course of the match.
        Ship ship = null;
        while (game.GameTime < 150 * 60 && ship == null)
        {
            game.Update();
            if (game.GameTime >= 100 * 60)
                ship = game.Ships.Find(s => s.Built && s.Auto && s.Phase == ShipPhase.Sailing && game.GetPlayer(s.Owner).GetCompletedBuildingCount(Building.Type.SteelSmelter) > 0);
        }
        Assert.IsNotNull(ship);
        Assert.IsTrue(ship.Hurt(Ship.StoneDamage, 1));
        uint end = game.GameTime + 40 * 60, loading = 0;
        while (game.GameTime < end && ship.Damage > 1)
        {
            game.Update();
            if (ship.Phase == ShipPhase.Docked && ship.Equipping) loading++;
        }
        Assert.IsGreaterThan(0u, loading);
        Assert.AreEqual(1, ship.Damage);
        game.Close();
    }
}
