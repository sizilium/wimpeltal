using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using static Wimpeltal.Test.Core.SeafaringTests;

namespace Wimpeltal.Test.Core;

// Rule 75: every island exchanges its knights on its own, out of its own store.
[TestClass]
public class IsleSwapTests
{
    [TestMethod]
    public void EachIslandExchangesItsOwnKnights()
    {
        var m = Match();
        var game = m.Game;
        var (home, away) = TwoHarbours(game);
        m.Advance(5);
        var lord = game.GetPlayer(0);
        uint there = away.Position, castle = lord.CastlePosition;
        Assert.AreNotEqual(game.Map.IsleAt(castle), game.Map.IsleAt(there));

        // The order for the far island starts no exchange at home, and the other way round.
        Assert.IsTrue(m.Apply(0, [36, 1, there]));
        Assert.IsFalse(m.Apply(0, [36, 1, there]), "the same order twice");
        Assert.IsTrue(lord.SwapsAt(there)[1] > 0);
        Assert.AreEqual(0, lord.SwapsAt(castle)[1]);
        Assert.IsTrue(m.Apply(0, [36, 2, castle]));
        Assert.AreEqual(0, lord.SwapsAt(there)[2]);

        // An island without a store, and the sea.
        uint bare = game.Map.Isles.First(i => i.Id != game.Map.IsleAt(castle) && i.Id != game.Map.IsleAt(there)).Tiles[0];
        Assert.IsFalse(m.Apply(0, [36, 0, bare]));
        Assert.IsFalse(m.Apply(0, [36, 0, Enumerable.Range(0, (int)game.Map.TileCount).Select(i => (uint)i).First(p => game.Map.IsleAt(p) < 0)]));

        // A save keeps both, and the time runs out.
        using var save = new MemoryStream();
        GameSave.Write(save, game);
        save.Position = 0;
        var copy = HeadlessGame.Load(save);
        CollectionAssert.AreEqual(lord.IsleSwapData(), copy.GetPlayer(0).IsleSwapData());
        copy.Close();
        m.Advance(4000);
        Assert.AreEqual(0, lord.IsleSwapData().Length);
        game.Close();
    }

    [TestMethod]
    public void OlderRulesExchangeEverywhereAtOnce()
    {
        var m = Match(rules: 74);
        var (_, away) = TwoHarbours(m.Game);
        m.Advance(5);
        Assert.IsFalse(m.Apply(0, [36, 1, away.Position]));
        Assert.IsTrue(m.Apply(0, [36, 1]));
        Assert.IsTrue(m.Game.GetPlayer(0).SwapsAt(away.Position)[1] > 0);
        m.Game.Close();
    }
}
