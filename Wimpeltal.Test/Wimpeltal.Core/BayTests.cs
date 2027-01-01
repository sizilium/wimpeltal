using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Water that hangs together with the sea looks like the sea, see Map.Salt.cs.
[TestClass]
public class BayTests
{
    // Water triangles that hang together with the sea over their edges, but not one corner looks like it.
    [TestMethod]
    [DataRow("1111111111111111", 0)]
    [DataRow("1234567812345678", 0)]
    [DataRow("3141512653581713", 0)]
    [DataRow("4518273645182736", 2)]
    [DataRow("2718281828451145", 1)]
    public void OnlyRiversKeepTheirOwnWater(string seed, int rivers)
    {
        var map = OnlineMatch.Create(0, seed, null, null, 2, 0, 3, [40, 40], [], 72, rivers: 2, island: true).Game.Map;
        int count = 2 * (int)map.TileCount;
        bool Wet(int t) => ((t & 1) == 0 ? map.TypeUp((uint)t / 2) : map.TypeDown((uint)t / 2)) <= Map.Terrain.Water3;
        uint[] Corners(int t) => [(uint)t / 2, map.MoveDownRight((uint)t / 2), (t & 1) == 0 ? map.MoveDown((uint)t / 2) : map.MoveRight((uint)t / 2)];
        int[] Next(int t) => (t & 1) == 0
            ? [t + 1, 2 * (int)map.MoveLeft((uint)t / 2) + 1, 2 * (int)map.MoveDown((uint)t / 2) + 1]
            : [t - 1, 2 * (int)map.MoveRight((uint)t / 2), 2 * (int)map.MoveUp((uint)t / 2)];
        List<int> Spread(IEnumerable<int> from, System.Func<int, bool> into)
        {
            var found = from.ToList();
            var seen = found.ToHashSet();
            for (int i = 0; i < found.Count; i++) found.AddRange(Next(found[i]).Where(n => into(n) && seen.Add(n)));
            return found;
        }
        var joined = Spread(Enumerable.Range(0, count).Where(t => Wet(t) && Corners(t).Any(map.IsSea)), Wet);
        var fresh = joined.Where(t => !Corners(t).Any(map.IsSalt)).ToHashSet();
        int pieces = 0;
        while (fresh.Count != 0)
        {
            var piece = Spread([fresh.First()], fresh.Contains);
            Assert.IsGreaterThan(40, piece.Count, "A river, not a nook.");
            fresh.ExceptWith(piece);
            pieces++;
        }
        Assert.AreEqual(rivers, pieces);
    }
}
