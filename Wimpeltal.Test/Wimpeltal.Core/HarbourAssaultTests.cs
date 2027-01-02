using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;
using static Wimpeltal.Test.Core.LandingTests;
using static Wimpeltal.Test.Core.SeafaringTests;

namespace Wimpeltal.Test.Core;

// Rule 73: a harbour can be taken over land by an ordinary attack, and what becomes of the ships there.
[TestClass]
public class HarbourAssaultTests
{
    // Player 1 founded a harbour on a free island, player 0 has a post beside it. Three ships of player 1:
    // one lies there with goods and men, one is on its way, one sails between home and there.
    static (OnlineMatch Match, Building Harbour, Ship Docked, Ship Coming, Ship Ferry) Front(int guards)
    {
        var match = Ready();
        var game = match.Game;
        var map = game.Map;
        int isle = FreeIsle(game);
        var harbour = Place(game, Building.Type.Harbour, Coast(game, isle, 1)[0], 1);
        var home = Place(game, Building.Type.Harbour, Coast(game, Isle(game, 1), 1, near: Castle(game, 1).Position)[0], 1);
        match.Advance(200);
        var store = harbour.Inventory;
        store.SetCountOf(Good.Plank, 7);
        if (guards > 0)
        {
            store.SetCountOf(Good.Sword, (uint)guards);
            store.SetCountOf(Good.Shield, (uint)guards);
            for (int i = 0; i < guards; i++) Assert.IsTrue(store.PromoteSerfToKnight(store.SpawnSerfGeneric()));
        }
        var docked = Launch(game, game.SeaPlaceOf(harbour.Index).Water, owner: 1);
        Assert.IsTrue(match.Apply(1, [40, 9, docked.Index, harbour.Index, 0]));
        Assert.IsTrue(Until(match, 60, () => docked.Phase == ShipPhase.Docked), docked.Phase.ToString());
        docked.Cargo[(int)Good.Stone] = docked.Plan[(int)Good.Stone] = 4;
        Embark(game, docked, 2);
        uint water = game.SeaPlaceOf(home.Index).Water;
        var ferry = Launch(game, water, owner: 1);
        Assert.IsTrue(match.Apply(1, [40, 3, ferry.Index, home.Index, harbour.Index]));
        var coming = Launch(game, Enumerable.Range(19, 200).Select(i => map.PositionAddSpirally(water, (uint)i)).First(map.IsDeep), owner: 1);
        Assert.IsTrue(match.Apply(1, [40, 9, coming.Index, harbour.Index, 0]));
        // Nine knights always stay in a fortress so close to the enemy, three go out.
        Post(game, Site(game, harbour, 6, 8), 12, 0, Serf.Type.Knight4, Building.Type.Fortress);
        match.Advance(100);
        return (match, harbour, docked, coming, ferry);
    }

    static uint Site(Game game, Building near, int from, int to) => game.Map.Isles[game.Map.IsleAt(near.Position)].Tiles
        .Where(p => game.Map.Distance(p, near.Position) is var far && far >= from && far <= to && game.CanBuildLarge(p) &&
            game.Map.GetObject(p) == Map.Object.None && game.Map.Paths(p) == 0)
        .OrderBy(p => game.Map.Distance(p, near.Position)).ThenBy(p => p).First();

    static uint Home(Game game) => game.SeaPlaces.First(p => game.GetBuilding(p.House) is { BuildingType: Building.Type.Harbour } b &&
        b.Player == 1 && game.Map.IsleAt(b.Position) == Isle(game, 1)).Water;

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void AHarbourFallsToAnOrdinaryAttack(int guards)
    {
        var (match, harbour, docked, coming, ferry) = Front(guards);
        var game = match.Game;
        var store = harbour.Inventory;
        var lord = game.GetPlayer(0);
        Assert.AreEqual(guards, harbour.AvailablePatrolKnights);
        Assert.IsTrue(lord.CanAttackBuilding(harbour), $"owner {game.Map.GetOwner(harbour.Position)}, border {lord.HasAttackBorder(harbour.Position)}");
        Assert.IsFalse(game.GetPlayer(1).CanAttackBuilding(harbour), "His own.");
        Assert.IsTrue(lord.PrepareAttack(harbour.Position));
        Assert.IsGreaterThan(0, lord.TotalKnightsAttacking);
        var men = docked.Troops.ToArray();
        Assert.IsTrue(match.Apply(0, [11, harbour.Position, harbour.Index, 5]));
        uint begun = game.GameTime;
        bool compared = false;
        Assert.IsTrue(Until(match, 600, () =>
        {
            if (!compared && game.GameTime > begun + 6)
            {
                // In the middle of the assault.
                var guest = Guest();
                Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)));
                Assert.AreEqual(match.Checksum(), guest.Checksum());
                guest.Game.Close();
                compared = true;
            }
            return harbour.Player == 0;
        }), "taken");
        Note($"harbour with {guards} guards taken over land after {game.GameTime - begun} s");
        Assert.AreSame(store, harbour.Inventory);
        Assert.AreEqual(0u, store.Player);
        Assert.AreEqual(7u, store.GetCountOf(Good.Plank), "The goods stay.");
        // The ship casts off with everything that is aboard.
        Assert.AreNotEqual(ShipPhase.Docked, docked.Phase);
        Assert.AreEqual(1u, docked.Owner);
        Assert.AreEqual(4, docked.Cargo[(int)Good.Stone]);
        CollectionAssert.AreEqual(men, docked.Troops);
        Assert.AreEqual(0u, docked.House);
        Assert.AreNotEqual(docked.Index, game.SeaPlaceOf(harbour.Index).Ship, "The quay is free.");
        match.Advance(50 * 240);
        Ship[] ships = [docked, coming, ferry];
        foreach (var ship in ships)
        {
            Assert.IsFalse(ship.Phase == ShipPhase.Docked && ship.House == harbour.Index, $"ship {ship.Index} at the quay of the enemy");
            Note($"ship {ship.Index}: {ship.Phase} house {ship.House} auto {ship.Auto}");
        }
        Assert.IsTrue(match.Apply(1, [40, 9, docked.Index, game.SeaPlaces.Find(p => p.Water == Home(game)).House, 0]), "It obeys.");
        Assert.IsTrue(Until(match, 900, () => game.Map.Distance(docked.Position, Home(game)) < 9), $"{docked.Phase} {docked.Position}");
        Assert.IsTrue(game.OpenHarbour(harbour.Index, 0), "The new lord runs it.");
        Assert.IsTrue(harbour.HasSerf);
        game.Close();
    }

    [TestMethod]
    public void AHarbourBetweenPostsOfItsLordChangesHandsToo()
    {
        var (match, harbour, docked, _, _) = Front(0);
        var game = match.Game;
        uint index = harbour.Index;
        for (int i = 0; i < 2; i++) Post(game, Site(game, harbour, 2, 8), 6, 1, type: Building.Type.Fortress);
        Assert.IsTrue(match.Apply(0, [11, harbour.Position, index, 5]));
        Assert.IsTrue(Until(match, 600, () => harbour.Player == 0), "taken");
        Assert.AreEqual(0u, game.Map.GetOwner(harbour.Position));
        match.Advance(200);
        Assert.AreNotEqual(ShipPhase.Docked, docked.Phase);
        Assert.AreEqual(4, docked.Cargo[(int)Good.Stone]);
        Assert.AreEqual(2, docked.Troops.Count);
        match.Advance(50 * 120);
        Assert.AreEqual(0u, game.GetBuilding(index).Player);
        Assert.IsFalse(harbour.IsBurning);
        Assert.AreEqual(0, game.Serfs.Count(s => s.Index != 0 && s.Player == 0 && s.IsKnight && s.SerfState == Serf.State.Lost), "nobody is lost");
        game.Close();
    }
}
