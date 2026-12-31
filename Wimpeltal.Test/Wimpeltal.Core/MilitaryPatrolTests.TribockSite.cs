using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// 2.4.3: the yard of a trebuchet behaves like every other building site.
public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TribockYardTurnsAnyOwnFlagIntoItsDepot()
    {
        foreach (bool current in new[] { false, true })
        {
            var s = new Scenario();
            var game = s.Game;
            game.RulesV61 = current;
            try
            {
                foreach (var p in s.Map.Geometry) s.Map.SetOwner(p, 0);
                foreach (var good in new[] { Resource.Type.Plank, Resource.Type.Steel, Resource.Type.Stone })
                    s.Castle.Inventory.SetCountOf(good, 40);
                s.PlaceReady(24, 30, Building.Type.Fortress);
                uint foot = s.Map.Position(29, 25), yard = s.Map.MoveUpLeft(foot);
                Assert.IsTrue(game.BuildFlag(foot, s.Defender));
                Assert.IsFalse(game.LandSupply(s.Defender, game.GetFlagAtPosition(foot)));
                Assert.AreEqual(current, game.CanDepot(s.Defender, foot));
                Assert.AreEqual(current, game.CanBuildTribock(s.Defender, yard));
                Assert.IsFalse(game.CanBuildTribock(s.Invader, yard));
                Assert.AreEqual(current, game.SiegeOrder(s.Defender, 0, yard, 0));
                if (!current) continue;
                Assert.AreEqual(foot, game.Depots.Single().Position);
                var wagon = game.Tribocks.Single();

                var road = new Road();
                road.Start(s.Map.Position(25, 25));
                for (int i = 0; i < 4; ++i) road.Extend(s.Map, Direction.Right);
                Assert.IsTrue(game.BuildRoad(road, s.Defender));
                if (System.Environment.GetEnvironmentVariable("WIMPELTAL_YARD") is { Length: > 0 } scene)
                {
                    game.SetSpeed(1);
                    using var save = System.IO.File.Create(scene);
                    GameSave.Write(save, game);
                    return;
                }
                bool started = false, early = false;
                for (int i = 0; i < 6000 && wagon.Works is { Missing: > 0 }; ++i)
                {
                    s.Advance(1);
                    if (wagon.Works is not { Missing: > 0 } works) break;
                    int arrived = Tribock.YardGoods - works.Missing;
                    Assert.IsTrue(works.Work * Tribock.YardGoods <= 100 * arrived, "Never ahead of the material.");
                    var (boards, steel) = works.YardStock();
                    Assert.IsTrue(boards >= 0 && steel >= 0 && boards + steel <= arrived);
                    started |= works.Work > 0;
                    early |= Bridge.Incoming(game, game.GetFlagAtPosition(foot), Resource.Type.Stone) > 0;
                }
                Assert.IsTrue(started, "The builder starts with the first board.");
                s.Advance(6000, () => wagon.Built);
                Assert.IsTrue(early, "The first stones leave before the last board has arrived.");
                Assert.IsTrue(wagon.Built, $"{wagon.Works?.Boards} {wagon.Works?.Steel} {wagon.Works?.Work} {wagon.HasWorker}");
                s.Advance(1500, () => game.Depots.Single().Stones + wagon.Stones > 0);
                Assert.IsTrue(game.Depots.Single().Stones + wagon.Stones > 0);
                // The dialog of a site that has just been finished must not remove the engine.
                Assert.IsFalse(game.SiegeOrder(s.Defender, 8, wagon.Index, 1));
                Assert.AreEqual(1, game.Tribocks.Count);
            }
            finally { game.Close(); }
        }
    }

    // Two yards ordered one after the other. The promoted one is supplied first.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PromotedTribockYardIsSuppliedFirst()
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            foreach (var p in s.Map.Geometry) s.Map.SetOwner(p, 0);
            foreach (var good in new[] { Resource.Type.Plank, Resource.Type.Steel, Resource.Type.Stone })
                s.Castle.Inventory.SetCountOf(good, 40);
            uint fork = s.Map.Position(27, 25);
            void Connect(uint from, Direction side, int length)
            {
                uint to = from;
                var road = new Road();
                road.Start(from);
                for (int i = 0; i < length; ++i) { to = s.Map.Move(to, side); road.Extend(s.Map, side); }
                Assert.IsTrue(game.BuildFlag(to, s.Defender) && game.BuildRoad(road, s.Defender));
            }
            Connect(s.Map.Position(25, 25), Direction.Right, 2);
            foreach (var side in new[] { Direction.Right, Direction.DownRight })
            {
                Connect(fork, side, 4);
                uint foot = fork;
                for (int i = 0; i < 4; ++i) foot = s.Map.Move(foot, side);
                game.Tribocks.Add(new Tribock(game, (uint)game.Tribocks.Count + 71, 0, s.Map.MoveUpLeft(foot))
                    { Works = new SiegeWork(0, foot, Tribock.YardBoards, 0, Tribock.YardSteel) });
            }
            uint chosen = game.Tribocks[1].Index;
            game.RulesV61 = false;
            Assert.IsFalse(game.SiegeOrder(s.Defender, 14, chosen, 1), "Online matches under older rules.");
            game.RulesV61 = true;
            Assert.IsFalse(game.SiegeOrder(s.Invader, 14, chosen, 1));
            Assert.IsFalse(game.SiegeOrder(s.Defender, 14, chosen, 2));
            Assert.IsTrue(game.SiegeOrder(s.Defender, 14, chosen, 1));
            var saved = game.SiegeData();
            game.RestoreSiege(saved);
            CollectionAssert.AreEqual(saved, game.SiegeData());
            Assert.IsTrue(game.Tribocks[1].Works.Priority && !game.Tribocks[0].Works.Priority);
            s.Advance(6000, () => game.Tribocks[1].Works is not { Missing: > 0 });
            Assert.IsTrue(game.Tribocks[1].Works is not { Missing: > 0 });
            Assert.IsTrue(game.Tribocks[0].Works?.Missing >= 4, $"The other yard waits: {game.Tribocks[0].Works?.Missing}");
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CancellingATribockYardRemovesItsEmptyDepot()
    {
        var s = NeighbourFlagScene();
        try
        {
            s.PlaceReady(24, 30, Building.Type.Fortress);
            uint foot = s.Map.Position(29, 25), yard = s.Map.MoveUpLeft(foot);
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 0, yard, 0));
            Assert.AreEqual(1, s.Game.Depots.Count);
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 8, s.Game.Tribocks.Single().Index, 1));
            Assert.AreEqual(0, s.Game.Tribocks.Count);
            Assert.AreEqual(0, s.Game.Depots.Count);
            Assert.IsTrue(s.Map.HasFlag(foot));

            // Stones can arrive before the last board. A cancelled yard returns them.
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 11, foot, 0));
            s.Game.Depots.Single().Stones = 2;
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 0, yard, 0));
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 8, s.Game.Tribocks.Single().Index, 1));
            Assert.AreEqual(0, s.Game.Depots.Count);
            var gate = s.Game.GetFlagAtPosition(foot);
            Assert.AreEqual(2, Enumerable.Range(0, 8).Count(i => gate.GetResourceAtSlot(i) == Resource.Type.Stone));
        }
        finally { s.Game.Close(); }
    }
}
