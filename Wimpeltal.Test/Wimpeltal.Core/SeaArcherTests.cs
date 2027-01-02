using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.LandingTests;
using static Wimpeltal.Test.Core.SeafaringTests;

namespace Wimpeltal.Test.Core;

// Rule 73: archers of a post come along on a ship, follow the knights ashore and return to their post.
[TestClass]
public class SeaArcherTests
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    // A ship of player 0 in the harbour at home, and a castle with archers on the same island.
    static (OnlineMatch Match, Ship Ship, Building Harbour, Building Tower) Crew(int archers)
    {
        var match = Ready();
        var game = match.Game;
        var (harbour, _) = TwoHarbours(game);
        var castle = Castle(game, 0);
        match.Advance(5);
        typeof(Building).GetField("bowSteps", Any).SetValue(castle, typeof(Building).GetProperty("BowWorkSteps", Any)?.GetValue(castle) ?? typeof(Building).GetField("BowWorkSteps", Any).GetValue(castle));
        for (int i = 0; i < archers; i++) Assert.IsTrue(castle.AddArcher());
        var ship = Launch(game, HomeWater(game));
        ship.Auto = false;
        Assert.IsTrue(match.Apply(0, [40, 9, ship.Index, harbour.Index, 0]));
        Assert.IsTrue(Until(match, 600, () => ship.Phase == ShipPhase.Docked), $"{ship.Phase} {ship.Position}");
        return (match, ship, harbour, castle);
    }

    static string Men(Game game) => string.Join(", ", game.Buildings.SelectMany(b => b.AllArchers).Select(a => $"{a.Position} boat {a.Boat} aboard {a.Aboard} away {a.Away}"));

    [TestMethod]
    public void ArchersBoardAndGoHomeAgain()
    {
        var (match, ship, _, castle) = Crew(3);
        var game = match.Game;
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, Ship.Bows, 2]));
        Assert.IsTrue(Until(match, 400, () => ship.Crew.Count(a => a.Aboard) == 2), Men(game));
        Assert.AreEqual(2, ship.Loaded);
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, Ship.Bows, 0]));
        Assert.IsTrue(Until(match, 400, () => castle.AllArchers.All(a => a.Boat == 0 && a.Position == castle.Position)), Men(game));
        Assert.AreEqual(0, ship.Loaded);
        // Whoever is still on his way when the ship leaves walks home.
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, Ship.Bows, 2]));
        match.Advance(150);
        Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, HomeWater(game), 0]));
        Assert.IsTrue(Until(match, 400, () => castle.AllArchers.All(a => a.Aboard || a.Boat == 0 && a.Position == castle.Position)), Men(game));
        Assert.AreEqual(3, castle.ArcherCount);
        game.Close();
    }

    [TestMethod]
    public void ArchersFollowTheKnightsAshoreAndReturn()
    {
        foreach (bool sunk in new[] { false, true })
        {
            var (match, ship, _, castle) = Crew(3);
            var game = match.Game;
            Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, Ship.Bows, 2]));
            Assert.IsTrue(Until(match, 400, () => ship.Crew.Count(a => a.Aboard) == 2), Men(game));
            Embark(game, ship, 5);
            var post = Post(game, Coast(game, Isle(game, 1), 1, near: Castle(game, 1).Position)[0], 3);
            Assert.IsTrue(match.Apply(0, [40, 13, ship.Index, post.Position, 0]));
            int ashore = 0, shots = 0;
            bool lost = false;
            Assert.IsTrue(Until(match, 900, () =>
            {
                ashore = System.Math.Max(ashore, ship.Crew.Count(a => !a.Aboard));
                shots = System.Math.Max(shots, ship.Crew.Sum(a => 6 - a.Ammo));
                if (sunk && !lost && ashore == 2) { ship.Hurt(3, 1); lost = true; }
                return lost || ship.Beaching == 2 && !ship.MenAshore && post.Player == 0;
            }), $"{ship.Phase} {ship.Beaching} {Men(game)}");
            Assert.AreEqual(2, ashore);
            if (!sunk)
            {
                Assert.AreEqual(2, ship.Archers, Men(game));
                Assert.IsTrue(match.Apply(0, [40, 1, ship.Index, HomeWater(game), 0]));
                Assert.IsTrue(Until(match, 600, () => ship.Phase == ShipPhase.Anchored));
                Assert.IsTrue(ship.Crew.All(a => a.Aboard));
            }
            else Assert.IsTrue(Until(match, 900, () => castle.AllArchers.All(a => a.Boat == 0 && a.Position == castle.Position)), Men(game));
            Note($"sunk {sunk}: {ashore} archers ashore, {shots} volleys at most, {castle.ArcherCount} left");
            game.Close();
        }
    }

    [TestMethod]
    public void ArchersAtSeaSurviveASave()
    {
        var (match, ship, _, castle) = Crew(3);
        var game = match.Game;
        Assert.IsTrue(match.Apply(0, [40, 5, ship.Index, Ship.Bows, 3]));
        Assert.IsTrue(Until(match, 400, () => ship.Crew.Count(a => a.Aboard) == 1), Men(game));
        var guest = Guest();
        Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)));
        var copy = guest.Game.Ships.Find(s => s.Index == ship.Index);
        Assert.AreEqual(ship.ArchersWanted, copy.ArchersWanted);
        Assert.AreEqual(Men(game), Men(guest.Game));
        for (int i = 0; i < 60; i++) { match.Advance(50); guest.Advance(50); }
        Assert.AreEqual(match.Checksum(), guest.Checksum());
        guest.Game.Close();
        game.Close();
    }
}
