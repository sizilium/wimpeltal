using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void TavernBeerIsSharedAcrossThreeInnsWithRealCarriers(bool brew)
    {
        var s = new Scenario();
        Game loaded = null;
        try
        {
            var stock = s.Castle.Inventory;
            stock.SetCountOf(Good.Beer, 0);
            stock.SetCountOf(Good.Wheat, 0);
            var origin = brew ? s.PlaceReady(28, 24, Works.Brewery) : s.Castle;
            if (brew) s.LinkToCastle(origin);
            var inns = new[] { s.PlaceReady(32, 24, Works.Tavern),
                s.PlaceReady(40, 24, Works.Tavern), s.PlaceReady(48, 24, Works.Tavern) };
            s.LinkBuildings(origin, inns[0]);
            s.LinkBuildings(inns[0], inns[1]);
            s.LinkBuildings(inns[1], inns[2]);
            s.Advance(400);
            stock.SetCountOf(brew ? Good.Wheat : Good.Beer, brew ? 3u : 6u);
            s.Advance(600, () => inns[0].GetRequested(Good.Beer) > 0);
            Assert.AreEqual(1u, inns[0].GetRequested(Good.Beer));
            loaded = ReloadGame(s.Game);
            loaded.SetSpeed(10);
            s.Advance(1200, () => { loaded.Update(); return false; });
            foreach (var inn in inns)
            {
                Assert.AreEqual(2u, inn.GetResourceCountInStock(0), $"Inn {inn.Index}");
                Assert.AreEqual(0u, inn.GetRequested(Good.Beer));
                Assert.AreEqual(2u, loaded.GetBuilding(inn.Index).GetResourceCountInStock(0));
            }
        }
        finally { loaded?.Close(); s.Game.Close(); }
    }
}

public partial class WarehouseRoutingTests
{
    (Flag Origin, Building Near, Building Far) TavernRoad(bool connected = true)
    {
        player.BeerTavern = 65500;
        var flags = Enumerable.Range(0, 6).Select(i => AddFlag(i + 1, (uint)(6 + 3 * i), 14)).ToArray();
        for (int i = 0; i < 5; ++i)
            Connect(flags[i], flags[i + 1], Direction.Right, i != 4 || connected);
        Building Inn(Flag door)
        {
            var inn = game.PlaceBuilding(map.MoveUpLeft(door.Position), Works.Tavern, player);
            while (!inn.IsDone) inn.BuildProgress();
            inn.Update(game.Tick);
            return inn;
        }
        var near = Inn(flags[1]);
        var far = Inn(flags[5]);
        Staff(flags);
        return (flags[0], near, far);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void TavernBeerCountsStockAndLoadsAlreadyOnTheRoad(bool current)
    {
        game.RulesV56 = current;
        var (source, near, far) = TavernRoad();
        near.SetInitialResourcesInStock(0, 1);
        near.Update(game.Tick);
        Assert.IsTrue(source.DropResource(Good.Beer, 0));
        source.Update();
        Assert.AreEqual(current ? far.FlagIndex : near.FlagIndex, source.GetResourceDestinationAtSlot(0));
        if (!current) return;
        for (int i = 0; i < 5; ++i) Assert.IsTrue(source.DropResource(Good.Beer, 0));
        source.Update();
        Assert.AreEqual(6u, near.GetRequested(Good.Beer) + far.GetRequested(Good.Beer));
        Assert.AreEqual(3u, far.GetRequested(Good.Beer));
        Assert.AreEqual(3u, near.GetRequested(Good.Beer));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void TavernBeerReachesBothEmptyInnsEvenWhenEveryJugIsDrunkImmediately(bool current, bool warehouse)
    {
        game.RulesV56 = current;
        var (source, near, far) = TavernRoad();
        Inventory store = null;
        if (warehouse)
        {
            store = FinishWarehouse(source).Inventory;
            source.SetHasInventory();
            source.SetAcceptsResources(true);
            game.SetSpeed(2);
        }
        for (int i = 0; i < 6; ++i)
        {
            var beer = Good.None;
            uint destination = 0;
            if (warehouse)
            {
                store.PushResource(Good.Beer);
                for (int j = 0; j < 100 && !store.HasResourceInQueue(); ++j) game.Update();
                Assert.IsTrue(store.HasResourceInQueue());
                store.GetResourceFromQueue(ref beer, ref destination);
            }
            else
            {
                Assert.IsTrue(source.DropResource(Good.Beer, 0));
                source.Update();
                Assert.IsTrue(source.PickUpResource(0, ref beer, ref destination));
            }
            Assert.AreEqual(Good.Beer, beer);
            var target = current && i % 2 == 1 ? far : near;
            Assert.AreEqual(target.FlagIndex, destination, $"Beer {i + 1}");
            Assert.IsTrue(target.RequestedResourceDelivered(Good.Beer));
            Assert.IsTrue(target.UseResourceInStock(0));
            near.Update(game.Tick);
            far.Update(game.Tick);
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TavernBeerSkipsUnservedRoadsAndRespectsZero()
    {
        var (source, near, far) = TavernRoad(connected: false);
        near.SetInitialResourcesInStock(0, 2);
        near.Update(game.Tick);
        Assert.IsTrue(source.DropResource(Good.Beer, 0));
        source.Update();
        Assert.AreEqual(near.FlagIndex, source.GetResourceDestinationAtSlot(0));
        player.BeerTavern = 0;
        near.Update(game.Tick);
        far.Update(game.Tick);
        Assert.IsTrue(source.DropResource(Good.Beer, 0));
        source.Update();
        Assert.AreEqual(1u, near.GetRequested(Good.Beer));
        Assert.AreEqual(0u, far.GetRequested(Good.Beer));
    }
}
