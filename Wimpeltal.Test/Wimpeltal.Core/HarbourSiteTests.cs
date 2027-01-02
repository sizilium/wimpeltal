using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Wimpeltal.Test.Core.SeafaringTests;
using static Wimpeltal.Test.Core.LandingTests;
using Good = Wimpeltal.Resource.Type;
using House = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

// A harbour that is not finished yet.
[TestClass]
public class HarbourSiteTests
{
    [TestMethod]
    public void AWishAtASiteLeavesTheStoresOfOthersAlone()
    {
        // The height of the ground stands where later the number of the store will be.
        var match = Match();
        var game = match.Game;
        var site = game.PlaceBuilding(Coast(game, FreeIsle(game), 1)[0], House.Harbour, game.GetPlayer(1));
        Assert.IsNull(site.Inventory);
        foreach (var store in game.Inventories.ToArray()) store.Block(Good.Coal, true);
        Assert.IsTrue(match.Apply(1, [40, 7, site.Index, (uint)Good.Coal, 4]));
        Assert.IsTrue(game.Inventories.All(store => store.Blocks(Good.Coal)));
        Assert.AreEqual(4, game.SeaPlaceOf(site.Index).Wanted[(int)Good.Coal]);
        game.Close();
    }

    [TestMethod]
    public void CancellingAFreshLandingCountsOnce()
    {
        var match = Ready(74);
        var game = match.Game;
        var owner = game.GetPlayer(1);
        uint at = Coast(game, FreeIsle(game), 60, 1).First(p => game.PlanFounding(p, owner) != null);
        var plan = game.PlanFounding(at, owner);
        var ship = Launch(game, plan.Water, plan.Course, 1);
        Embark(game, ship, 1);
        ship.Cargo[(int)Good.Plank] = Game.FoundingPlanks;
        ship.Cargo[(int)Good.Stone] = Game.FoundingStones;
        ship.Landfall = at;
        game.Found(ship);
        uint land = owner.LandArea;
        Assert.IsTrue(game.Map.HasOwner(at));
        Assert.IsTrue(game.DemolishBuilding(at, owner));
        Assert.AreEqual(0u, owner.GetIncompleteBuildingCount(House.Harbour));
        Assert.IsFalse(game.Map.HasOwner(at));
        Assert.IsFalse(game.Map.HasBuilding(at));
        Assert.IsTrue(owner.LandArea < land);
        game.Close();
    }
}
