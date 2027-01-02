using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using House = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    // The one island with or without ships. Without them nothing of the sea is offered anywhere.
    [TestMethod]
    [DataRow(null)]
    [DataRow(false)]
    [DataRow(true)]
    public void TheIslandWorldAsksWhetherThereAreShips(bool? ships)
    {
        var setup = UI.GameInitBox.NewCustomGame();
        Assert.AreEqual(false, setup.CustomShips);
        setup.Island = true;
        setup.CustomShips = ships;
        var game = setup.CopyCustomSetup().Instantiate(null, null, new Wimpeltal.Random(Scenario.Seed));
        Assert.AreEqual(ships, game.CustomShips);
        Assert.AreEqual(ships != false, game.SeafaringUnlocked);
        var player = game.GetPlayer(0);
        if (ships == false)
            Assert.IsFalse(Enumerable.Range(0, (int)game.Map.TileCount).Any(p => game.CanBuildSeaHouse((uint)p, House.Harbour, player)));
        var copy = ReloadGame(game);
        Assert.AreEqual(ships, copy.CustomShips);
        Assert.AreEqual(ships != false, copy.SeafaringUnlocked);
        copy.Close();
        game.Close();
        // Several islands always have ships.
        setup.Archipelago = true;
        game = setup.Instantiate(null, null, new Wimpeltal.Random(Scenario.Seed));
        Assert.IsNull(game.CustomShips);
        Assert.IsTrue(game.SeafaringUnlocked);
        game.Close();
    }

    [TestMethod]
    [DataRow(75, false, true)]
    [DataRow(76, false, false)]
    [DataRow(76, true, true)]
    public void AnOnlineMatchKeepsTheChoiceOfShips(int rules, bool ships, bool sails)
    {
        var match = OnlineMatch.Create(0, "5413236713783156", null, null, ruleset: rules, supplies: [20, 20], skills: [], characters: [], faces: [], island: true, ships: ships);
        Assert.AreEqual(sails, match.Game.SeafaringUnlocked);
        match.Game.Close();
    }
}
