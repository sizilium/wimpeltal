using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.SeafaringTests;
using static Wimpeltal.Test.Core.LandingTests;

namespace Wimpeltal.Test.Core;

// Rule 75: two ships meet in a strait. Nobody sails half round the world, and both arrive.
[TestClass]
public class SeaPassingTests
{
    // A straight passage so narrow that a ship lying in it sends others on a long way round.
    static (uint From, uint To, uint Middle, int Around) Passage(Game g)
    {
        var map = g.Map;
        var probe = Launch(g, Enumerable.Range(0, (int)map.TileCount).Select(t => (uint)t).First(t => map.RoomAt(t) == 4));
        var block = Launch(g, probe.Position);
        try
        {
            for (uint c = 0; c < map.TileCount; c += 3)
                for (int d = 0; d < 3 && map.IsDeep(c) && map.RoomAt(c) <= 2; d++)
                {
                    uint a = c, b = c;
                    bool open = true;
                    for (int i = 0; i < 9 && open; i++) { a = map.Move(a, ((Direction)d).Reverse()); b = map.Move(b, (Direction)d); open = map.IsDeep(a) && map.IsDeep(b); }
                    if (!open) continue;
                    probe.PutAt(a);
                    block.PutAt(c);
                    if (probe.FindWay(b) is not { } direct || probe.Fields(direct) > 24) continue;
                    if (probe.FindWay(b, true) is { } round && probe.Fields(round) is var far && far > 90) return (a, b, c, far);
                }
        }
        finally { g.Ships.Remove(probe); g.Ships.Remove(block); }
        throw new InvalidOperationException("no strait in this world");
    }

    [TestMethod]
    public void TwoShipsPassInAStrait()
    {
        foreach (var seed in new[] { "5413236713783156", "1111222233334444", "1234567812345678" })
        foreach (int lag in new[] { 0, 2, 5 })
        {
            var m = Match(rules: 75, seed: seed);
            var g = m.Game;
            var (from, to, _, around) = Passage(g);
            var one = Launch(g, from);
            var two = Launch(g, to);
            Assert.IsTrue(one.Sail(to));
            m.Advance(50 * lag);
            Assert.IsTrue(two.Sail(from));
            int longest = 0;
            Assert.IsTrue(Until(m, 200, () =>
            {
                longest = Math.Max(longest, Math.Max(one.Fields(one.Route), two.Fields(two.Route)));
                return one.LiesAt(to) && two.LiesAt(from);
            }), $"{seed} lag {lag}: {one.Position}/{to} {two.Position}/{from}");
            Assert.IsTrue(longest < around * 2 / 3, $"{seed} lag {lag}: a way of {longest}, around {around}");
            g.Close();
        }
    }

    // Someone lies at anchor in the middle: he makes room. And an old detour is given up.
    [TestMethod]
    public void AnAnchoredShipMakesRoomAndADetourIsForgotten()
    {
        var m = Match(rules: 75, seed: "5413236713783156");
        var g = m.Game;
        var (from, to, middle, around) = Passage(g);
        var idle = Launch(g, middle);
        var ship = Launch(g, from);
        Assert.IsTrue(ship.Sail(to));
        ship.Route = ship.FindWay(to, true);
        Assert.IsTrue(ship.Fields(ship.Route) > 90);
        Assert.IsTrue(Until(m, 240, () => ship.LiesAt(to)), $"{ship.Position} to {to}, idle {idle.Position}");
        g.Close();
    }
}
