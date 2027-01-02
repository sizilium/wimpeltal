using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.LandingTests;
using static Wimpeltal.Test.Core.SeafaringTests;

namespace Wimpeltal.Test.Core;

// Saves for looking at landings and sieges in the browser. Runs only with SEA_STATES=<folder>.
[TestClass]
public class SeaScenes
{
    static readonly string Folder = Environment.GetEnvironmentVariable("SEA_STATES");

    static void Keep(Game game, string name, uint at)
    {
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        File.WriteAllBytes(Path.Combine(Folder, name + ".save"), save.ToArray());
        File.AppendAllText(Path.Combine(Folder, "scenes.txt"), $"{name}:{at}\n");
    }

    // A ship that ran into a jetty, and one that ran into a slipway.
    [TestMethod]
    public void Blows()
    {
        if (Folder == null) return;
        foreach (var type in new[] { Building.Type.Harbour, Building.Type.Shipyard })
        {
            var match = Ready();
            var game = match.Game;
            var house = Place(game, type, SeaPlaytestTests.Plot(game, type));
            match.Advance(50);
            var place = game.SeaPlaceOf(house.Index);
            var (wx, wy) = Ship.PlaceOf(game.Map, place.Water);
            Ship ship = null;
            // From some side where the water is open: under sail towards the house.
            for (int from = 0; from < 128 && ship == null; from += 4)
            {
                int a = from * 512, x = wx + (int)(240L * Ship.Unit * Ship.Cos(a) / 16384), y = wy + (int)(240L * Ship.Unit * Ship.Sin(a) / 16384);
                if (!game.Map.IsDeep(Ship.TileAt(game.Map, x, y)) || game.Map.RoomAt(Ship.TileAt(game.Map, x, y)) < 3) continue;
                var probe = Launch(game, Ship.TileAt(game.Map, x, y));
                probe.Auto = probe.Fresh = false;
                (probe.X, probe.Y) = (x, y);
                probe.Heading = a + Ship.Circle / 2 & Ship.Circle - 1;
                match.Apply(0, [40, 12, probe.Index, 2, (uint)(from + 64 & 127)]);
                uint heard = game.Blows.Count == 0 ? 0 : game.Blows[^1].Number;
                if (Until(match, 30, () => game.Blows.Exists(b => b.Number > heard && b.Blow.Other == 0 && b.Blow.Level > 0))) ship = probe;
                else game.Ships.Remove(probe);
            }
            Assert.IsNotNull(ship);
            match.Advance(300);
            Keep(game, type == Building.Type.Harbour ? "R1jetty" : "R2slip", ship.Position);
            game.Close();
        }
    }

    // Two allies with a harbour and a ship each, as a world of a shared match.
    [TestMethod]
    public void Allied()
    {
        if (Folder == null) return;
        var (match, harbours, ships) = SurplusTests.Allies([3, 4]);
        harbours[0].Inventory.SetCountOf(Resource.Type.Coal, 9);
        match.Advance(500);
        using var packed = new MemoryStream();
        using (var zip = new BinaryWriter(new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionLevel.Fastest)))
        {
            var world = MatchSnapshot.Write(match);
            zip.Write(world.Length);
            zip.Write(world);
            zip.Write(0);
        }
        File.WriteAllBytes(Path.Combine(Folder, "allies.world"), packed.ToArray());
        File.WriteAllText(Path.Combine(Folder, "allies.txt"), $"{match.Tick},{match.Checksum()},{harbours[0].Position},{harbours[1].Position},{ships[0].Position},{ships[0].Index},{harbours[1].Index}");
        match.Game.Close();
    }

    // Ships on the overview map, on a small, a middle and the largest world.
    [TestMethod]
    public void Charts()
    {
        if (Folder == null) return;
        foreach (int size in new[] { 3, 5, 7 })
        {
            var match = OnlineMatch.Create(0, Seed, null, null, 2, 0, size, [40, 40], [], 73, false, archipelago: true);
            var game = match.Game;
            foreach (uint i in new uint[] { 0, 1 }) Assert.IsTrue(match.Apply((int)i, [1, match.Sites[i]]));
            match.Advance(50);
            var castle = game.GetPlayer(0).CastlePosition;
            uint owner = 0, n = 0;
            foreach (uint at in game.Map.Geometry)
                if (n < 8 && game.Map.IsDeep(at) && game.Map.RoomAt(at) >= 3 && game.Map.Distance(at, castle) is > 14 and < 60 &&
                    !game.Ships.Exists(s => game.Map.Distance(s.Position, at) < 9)) { Launch(game, at, owner: owner); owner ^= 1; n++; }
            Keep(game, "M" + size, castle);
            game.Close();
        }
    }

    // For the dock of a ship: about to be equipped, and two damaged ones in front of a taken quay.
    [TestMethod]
    public void Orders()
    {
        if (Folder == null) return;
        var match = Ready();
        var game = match.Game;
        var (harbour, away) = TwoHarbours(game);
        match.Advance(50);
        harbour.Inventory.SetCountOf(Resource.Type.Plank, 16);
        harbour.Inventory.SetCountOf(Resource.Type.Stone, 16);
        var ship = Launch(game, HomeWater(game));
        ship.Auto = false;
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, harbour.Index, 0]));
        Assert.IsTrue(Until(match, 600, () => ship.Ready));
        Embark(game, ship, 2);
        Keep(game, "P1equip", ship.Position);
        var second = Launch(game, game.SeaPlaceOf(away.Index).Water);
        second.Auto = false;
        second.Hurt(1, 1);
        Assert.IsTrue(match.Apply(0, [40, 9, second.Index, harbour.Index, 0]));
        Assert.IsTrue(Until(match, 900, () => second.Phase == ShipPhase.Anchored));
        Keep(game, "P2taken", second.Position);
        Assert.IsTrue(match.Apply(0, [40, 7, away.Index, (uint)Resource.Type.Coal, 6]));
        // Men aboard would go across at once. Without them the ship waits for the goods.
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, Ship.Knights, 0]));
        Assert.IsTrue(Until(match, 400, () => ship.Troops.Count == 0));
        Assert.IsTrue(match.Apply(0, [40, 3, ship.Index, harbour.Index, away.Index]));
        Assert.IsTrue(Until(match, 900, () => ship.WaitsFor() is { Count: > 0 }));
        Keep(game, "P3waits", ship.Position);
        game.Close();
    }

    [TestMethod]
    public void Landing()
    {
        if (Folder == null) return;
        var match = Ready();
        var game = match.Game;
        var (harbour, _) = TwoHarbours(game);
        var castle = Castle(game, 0);
        match.Advance(5);
        typeof(Building).GetField("bowSteps", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(castle, 24);
        for (int i = 0; i < 3; i++) Assert.IsTrue(castle.AddArcher());
        var ship = Launch(game, HomeWater(game));
        ship.Auto = false;
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, harbour.Index, 0]));
        Assert.IsTrue(Until(match, 600, () => ship.Phase == ShipPhase.Docked));
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, Ship.Bows, 2]));
        Assert.IsTrue(Until(match, 400, () => ship.Crew.Count(a => a.Aboard) == 2));
        Embark(game, ship, 6);
        var post = Post(game, Coast(game, Isle(game, 1), 1, near: Castle(game, 1).Position)[0], 3);
        Keep(game, "S0harbour", ship.Position);
        Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, post.Position, 0]));
        Assert.IsTrue(Until(match, 900, () => ship.Beaching == 1));
        Keep(game, "S1runup", ship.Shore);
        Assert.IsTrue(Until(match, 900, () => ship.Beaching == 2));
        Keep(game, "S2plank", ship.Shore);
        Assert.IsTrue(Until(match, 900, () => ship.Party.Count > 2));
        Keep(game, "S3ashore", ship.Shore);
        Assert.IsTrue(Until(match, 900, () => post.Player == 0));
        Keep(game, "S4back", ship.Shore);
        game.Close();
    }

    [TestMethod]
    public void Siege()
    {
        if (Folder == null) return;
        foreach (bool mine in new[] { false, true })
        {
            var match = Ready();
            var game = match.Game;
            var (wagon, water) = SeaSiegeTests.Battery(game, 5, 9);
            if (mine)
            {
                wagon.Owner = 0;
                foreach (var s in game.Serfs.Where(s => s.Index != 0 && s.SiegeTask != null)) s.Player = 0;
            }
            var ship = Launch(game, water, owner: mine ? 0u : 0u);
            if (mine) ship.Owner = 1;
            ship.Cargo[7] = 5;
            ship.Cargo[14] = 4;
            Keep(game, mine ? "S6mine" : "S5aim", ship.Position);
            Assert.IsTrue(match.Apply(mine ? 0 : 1, [39, 19, wagon.Index, ship.Index]));
            Assert.IsTrue(Until(match, 300, () => wagon.Phase == SiegePhase.Winding && wagon.PhaseProgress > .88f));
            Keep(game, mine ? "S6shot" : "S5shot", ship.Position);
            Assert.IsTrue(Until(match, 900, () => ship.Damage == 2));
            Keep(game, mine ? "S6hurt" : "S5hurt", ship.Position);
            Assert.IsTrue(Until(match, 900, () => ship.Phase == ShipPhase.Sinking));
            Keep(game, mine ? "S6sink" : "S5sink", ship.Position);
            game.Close();
        }
    }
}
