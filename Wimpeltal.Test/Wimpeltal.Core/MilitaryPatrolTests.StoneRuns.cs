using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    static Scenario NeighbourFlagScene(bool coop = false)
    {
        var scene = new Scenario(coop: coop);
        foreach (var p in scene.Map.Geometry) scene.Map.SetOwner(p, 0);
        var road = new Road();
        road.Start(scene.Map.Position(25, 25));
        for (int i = 0; i < 4; ++i) road.Extend(scene.Map, Direction.Right);
        Assert.IsTrue(scene.Game.BuildFlag(road.EndPosition, scene.Defender));
        Assert.IsTrue(scene.Game.BuildRoad(road, scene.Defender));
        return scene;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true)]
    [DataRow(false)]
    public void StoneRunAlliedDepotUsesItsOwnCarrierAcrossRestore(bool cancel)
    {
        var s = NeighbourFlagScene(coop: true);
        var game = s.Game;
        try
        {
            var friend = game.GetPlayer(1);
            uint pos = s.Map.Position(29, 25);
            var wagon = EngineInField(s, 1, 30, 0);
            Assert.IsFalse(game.SiegeOrder(friend, 6, wagon.Index, 0), "A plain allied flag is private.");
            Assert.IsTrue(game.SiegeOrder(s.Defender, 11, pos, 0));
            var depot = game.Depots.Single();
            depot.Stones = 6;
            while (s.Castle.Inventory.GetCountOf(Resource.Type.Stone) != 0)
                s.Castle.Inventory.PopResource(Resource.Type.Stone);
            game.CoopDepotRules = false;
            Assert.IsFalse(game.SiegeOrder(friend, 6, wagon.Index, 0));
            game.CoopDepotRules = true;
            var enemy = EngineInField(s, s.Invader.Index, 31, 0);
            enemy.Index = 2;
            Assert.IsFalse(game.SiegeOrder(s.Invader, 6, enemy.Index, 0));
            game.Tribocks.Remove(enemy);
            wagon.Position = s.Map.Position(35, 25);
            s.Map.SetOwner(wagon.Position, 1);
            uint crossing = s.Map.Position(32, 25);
            s.Map.SetOwner(crossing, s.Invader.Index);
            Assert.IsFalse(game.SiegeOrder(friend, 6, wagon.Index, 0));
            s.Map.SetOwner(crossing, 1);
            Assert.IsTrue(game.SiegeOrder(friend, 6, wagon.Index, 0));
            s.Advance(100, () => game.HasStoneRuns);
            var carrier = game.Serfs.Single(w => w.StoneRun?.Loaded == true);
            Assert.AreEqual(s.Defender.Index, carrier.Player);
            Assert.AreEqual(5, depot.Stones);
            var data = game.SiegeData();
            game.RestoreSiege(data);
            CollectionAssert.AreEqual(data, game.SiegeData());
            wagon = game.Tribocks.Single();
            depot = game.Depots.Single();
            if (cancel) wagon.CancelLoading();
            // One porter walks six round trips of twelve tiles each.
            s.Advance(550, () => !game.HasStoneRuns && (cancel || wagon.Stones == 6));
            Assert.IsFalse(game.HasStoneRuns, $"{wagon.Stones}/{depot.Stones}: {StoneRunStatus(game)}");
            Assert.AreEqual(cancel ? 0 : 6, wagon.Stones);
            Assert.AreEqual(cancel ? 6 : 0, depot.Stones);
            Assert.AreEqual(s.Defender.Index, carrier.Player);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void StoneRunNeighbourFlagWaitsForTheLastStepAcrossSave(bool inventory)
    {
        var s = NeighbourFlagScene();
        try
        {
            var t = EngineInField(s, 0, inventory ? 25u : 29u, 0);
            t.Position = s.Map.MoveDown(t.Position);
            var stock = s.Castle.Inventory;
            while (stock.GetCountOf(Resource.Type.Stone) < 6) stock.PushResource(Resource.Type.Stone);
            s.Game.RulesV62 = false; // Since then this order sets up a depot.
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 6, t.Index, 0));
            Assert.AreEqual(inventory, s.Game.GetFlagAtPosition(t.LoadFlag).HasInventory());
            s.Advance(240, () => s.Game.Serfs.Any(w => w.StoneRun?.Loaded == true && w.Position == t.Position));
            var arriving = s.Game.GetSerfAtPosition(t.Position);
            Assert.IsTrue(arriving?.StoneRun?.Loaded == true, StoneRunStatus(s.Game));
            Assert.AreEqual(0, t.Stones);
            Assert.IsNotNull(t.WaitingLoad);
            Assert.IsTrue(arriving.Counter > 0);
            var copy = ReloadGame(s.Game);
            try
            {
                CollectionAssert.AreEqual(s.Game.SiegeData(), copy.SiegeData());
                var wagon = copy.Tribocks.Single();
                copy.SetSpeed(10);
                for (int i = 0; i < 3000 && (wagon.Stones != 6 || copy.HasStoneRuns); ++i) copy.Update();
                Assert.AreEqual(6, wagon.Stones, StoneRunStatus(copy));
                Assert.IsNull(wagon.WaitingLoad);
                Assert.IsFalse(copy.HasStoneRuns);
                Assert.AreEqual(0u, copy.GetBuilding(s.Castle.Index).Inventory.GetCountOf(Resource.Type.Stone));
            }
            finally { copy.Close(); }
        }
        finally { s.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void StoneRunNeighbourFlagReturnsWaitingAndCarriedStones(bool burn)
    {
        var s = NeighbourFlagScene();
        try
        {
            var engine = EngineInField(s, 0, 30, 0);
            var gate = s.Game.GetFlagAtPosition(s.Map.Position(29, 25));
            var stock = s.Castle.Inventory;
            while (stock.GetCountOf(Resource.Type.Stone) > 0) stock.PopResource(Resource.Type.Stone);
            s.Game.RulesV62 = false;
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 6, engine.Index, 0));
            for (int i = 0; i < 6; i++) Assert.IsTrue(s.Game.ReceiveSiege(gate, Resource.Type.Stone));
            Assert.IsFalse(s.Game.ReceiveSiege(gate, Resource.Type.Stone));
            Assert.AreEqual(0, engine.Stones);
            s.Advance(130, () => s.Game.Serfs.Any(w => w.StoneRun?.Loaded == true));
            Assert.AreEqual(5, engine.WaitingLoad.Stones);
            if (burn) engine.Ignite(1);
            else Assert.IsTrue(engine.StartRoute(s.Map.Position(33, 25)));
            Assert.IsNull(engine.WaitingLoad);
            s.Advance(500, () => stock.GetCountOf(Resource.Type.Stone) == 6 && !s.Game.HasStoneRuns);
            Assert.AreEqual(6u, stock.GetCountOf(Resource.Type.Stone), StoneRunStatus(s.Game));
            Assert.AreEqual(0, engine.Stones);
            Assert.IsFalse(s.Game.HasStoneRuns);
        }
        finally { s.Game.Close(); }
    }

    [TestMethod]
    public void StoneRunTwoWagonsShareTheSameOrdinaryFlag()
    {
        var s = NeighbourFlagScene();
        try
        {
            var first = EngineInField(s, 0, 30, 0);
            var second = EngineInField(s, 0, 29, 0);
            second.Position = s.Map.MoveDown(second.Position);
            second.Index = 2;
            var stock = s.Castle.Inventory;
            while (stock.GetCountOf(Resource.Type.Stone) < 12) stock.PushResource(Resource.Type.Stone);
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 6, first.Index, 0));
            Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 6, second.Index, 0));
            Assert.AreEqual(first.LoadFlag, second.LoadFlag);
            s.Advance(950, () => first.Stones + second.Stones == 12 && !s.Game.HasStoneRuns);
            Assert.AreEqual((6, 6), (first.Stones, second.Stones), StoneRunStatus(s.Game));
            Assert.AreEqual(0u, stock.GetCountOf(Resource.Type.Stone));
            Assert.IsFalse(s.Game.HasStoneRuns);
        }
        finally { s.Game.Close(); }
    }

    static (Scenario scene, Tribock wagon, StoneDepot depot) StoneRunScene(bool junction = false)
    {
        var s = new Scenario();
        foreach (var p in s.Map.Geometry) s.Map.SetOwner(p, 0);
        uint pos = s.Map.Position(29, 25);
        var road = new Road();
        road.Start(s.Map.Position(25, 25));
        for (int i = 0; i < 4; i++) road.Extend(s.Map, Direction.Right);
        Assert.IsTrue(s.Game.BuildFlag(pos, s.Defender));
        Assert.IsTrue(s.Game.BuildRoad(road, s.Defender));
        if (junction)
        {
            foreach (var direction in new[] { Direction.Up, Direction.Down })
            {
                var branch = new Road();
                branch.Start(pos);
                for (int i = 0; i < 3; i++) branch.Extend(s.Map, direction);
                Assert.IsTrue(s.Game.BuildFlag(branch.EndPosition, s.Defender));
                Assert.IsTrue(s.Game.BuildRoad(branch, s.Defender));
            }
            s.Advance(120);
        }
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 11, pos, 0));
        var depot = s.Game.Depots.Single();
        depot.Stones = 6;
        while (s.Castle.Inventory.GetCountOf(Resource.Type.Stone) != 0)
            s.Castle.Inventory.PopResource(Resource.Type.Stone);
        var wagon = EngineInField(s, 0, 35, 0);
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 6, wagon.Index, 0));
        return (s, wagon, depot);
    }

    static string StoneRunStatus(Game g) => string.Join(", ", g.Serfs.Where(w => w.StoneRun != null)
        .Select(w => $"{w.Index}: {w.SerfState}, {w.Position}, {w.Animation}, {w.Counter}, {w.StoneRun.Loaded}/{w.StoneRun.Returning}"));

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void StoneRunKeepsTheRoadAndResumesCargoAfterSave(bool carrying)
    {
        var s = NeighbourFlagScene();
        var game = s.Game;
        try
        {
            s.Advance(100);
            var home = game.GetFlagAtPosition(s.Map.Position(25, 25));
            var bank = game.GetFlagAtPosition(s.Map.Position(29, 25));
            var porter = game.Serfs.Single(w => w.SerfState == Serf.State.IdleOnPath);
            var stock = s.Castle.Inventory;
            var initial = stock.GetCountOf(Resource.Type.Coal);
            var workers = stock.AvailableWorkerCount;
            Assert.IsTrue(bank.DropResource(Resource.Type.Coal, home.Index));
            if (carrying)
            {
                s.Advance(40, () => porter.GetHeldResource(out _) == Resource.Type.Coal);
                Assert.AreEqual(Resource.Type.Coal, porter.GetHeldResource(out _));
            }
            var wagon = EngineInField(s, 0, 30, 0);
            wagon.Stones = 5;
            game.RulesV62 = false;
            Assert.IsTrue(game.SiegeOrder(s.Defender, 6, wagon.Index, 0));
            Assert.IsTrue(game.ReceiveSiege(bank, Resource.Type.Stone));
            s.Advance(65, () => game.HasStoneRuns);
            Assert.IsTrue(porter.StoneRun?.Loaded == true, StoneRunStatus(game));
            Assert.AreEqual(Direction.Left, porter.StoneRun.Road);
            Assert.AreEqual(home.Index, porter.StoneRun.OtherFlag);
            Assert.AreEqual(workers, stock.AvailableWorkerCount);
            Assert.AreEqual(initial + (carrying ? 1u : 0u), stock.GetCountOf(Resource.Type.Coal));
            if (!carrying) Assert.AreEqual(Resource.Type.Coal, bank.GetResourceAtSlot(0));
            var copy = ReloadGame(game);
            try
            {
                copy.SetSpeed(10);
                var same = copy.GetSerf(porter.Index);
                var from = copy.GetFlag(bank.Index);
                var to = copy.GetFlag(home.Index);
                var castle = copy.GetBuilding(s.Castle.Index).Inventory;
                void CheckRoad()
                {
                    Assert.IsTrue(same.TryGetTransportAssignment(out var end, out var direction, out bool pending));
                    Assert.IsFalse(pending);
                    Assert.IsTrue(end == from && direction == Direction.Left || end == to && direction == Direction.Right);
                    Assert.AreEqual(1u, from.FreeTransporterCount(Direction.Left));
                    Assert.AreEqual(1u, to.FreeTransporterCount(Direction.Right));
                    Assert.IsFalse(from.SerfRequested(Direction.Left));
                    Assert.IsFalse(to.SerfRequested(Direction.Right));
                }
                CheckRoad();
                copy.ReconcileRoadAssignments();
                CheckRoad();
                uint until = copy.GameTime + 100;
                while (copy.GameTime < until && same.SerfState != Serf.State.IdleOnPath) copy.Update();
                Assert.IsFalse(copy.HasStoneRuns);
                Assert.AreEqual(6, copy.Tribocks.Single().Stones);
                Assert.AreEqual(Serf.State.IdleOnPath, same.SerfState);
                Assert.AreEqual(initial + 1, castle.GetCountOf(Resource.Type.Coal));
                CheckRoad();
            }
            finally { copy.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void StoneRunRebuiltRoadHasOnlyItsNewCarrier(bool cancel)
    {
        var (s, wagon, depot) = StoneRunScene();
        var game = s.Game;
        try
        {
            s.Advance(100, () => game.Serfs.Any(w => w.StoneRun?.Loaded == true && w.Position == wagon.Position));
            var porter = game.Serfs.Single(w => w.StoneRun?.Loaded == true);
            Assert.AreEqual(Direction.Left, porter.StoneRun.Road);
            Assert.IsTrue(game.DemolishRoad(s.Map.Position(27, 25), s.Defender));
            Assert.AreEqual(Direction.None, porter.StoneRun.Road);
            if (cancel)
            {
                // From rule 61 on a standing wagon starts loading again by itself.
                game.RulesV61 = false;
                wagon.CancelLoading();
            }
            var road = new Road();
            road.Start(s.Map.Position(25, 25));
            for (int i = 0; i < 4; ++i) road.Extend(s.Map, Direction.Right);
            Assert.IsTrue(game.BuildRoad(road, s.Defender));
            s.Advance(440, () =>
            {
                if (porter.StoneRun?.Road == Direction.None)
                    Assert.IsTrue(porter.StoneRun.Returning || porter.Position == wagon.Position);
                return false;
            });
            Assert.IsFalse(game.HasStoneRuns, StoneRunStatus(game));
            Assert.AreEqual(cancel ? 6 : 0, depot.Stones);
            Assert.AreEqual(cancel ? 0 : 6, wagon.Stones);
            var bank = game.GetFlagAtPosition(depot.Position);
            Assert.AreEqual(1u, bank.FreeTransporterCount(Direction.Left));
            Assert.AreEqual(1, game.Serfs.Count(w => w.TryGetTransportAssignment(out _, out _, out _)));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void StoneRunActualCarrierAndLoadSurviveSave(bool leave)
    {
        var (scene, wagon, depot) = StoneRunScene(true);
        var game = scene.Game;
        scene.Advance(130, () => game.Serfs.Count(w => w.StoneRun?.Loaded == true) == 3);
        Assert.AreEqual(3, game.Serfs.Count(w => w.StoneRun?.Loaded == true), StoneRunStatus(game));
        Assert.AreEqual(0, wagon.Stones);
        Assert.AreEqual(3, depot.Stones);
        if (leave) Assert.IsTrue(wagon.StartRoute(scene.Map.Position(38, 25)));
        game = ReloadGame(game);
        game.SetSpeed(10);
        wagon = game.Tribocks.Single();
        depot = game.Depots.Single();
        uint until = game.GameTime + 280;
        while (game.GameTime < until && game.HasStoneRuns)
        {
            game.Update();
            Assert.AreEqual(6, wagon.Stones + depot.Stones + game.Serfs.Count(w => w.StoneRun?.Loaded == true));
        }
        Assert.IsFalse(game.HasStoneRuns, StoneRunStatus(game));
        Assert.AreEqual(leave ? 0 : 6, wagon.Stones, StoneRunStatus(game));
        Assert.AreEqual(leave ? 6 : 0, depot.Stones);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void StoneRunReturnsTheLoadWhenWagonBurns()
    {
        var (scene, wagon, depot) = StoneRunScene(true);
        scene.Advance(130, () => scene.Game.Serfs.Count(w => w.StoneRun?.Loaded == true) == 3);
        Assert.AreEqual(3, depot.Stones);
        wagon.Ignite(1);
        scene.Advance(150, () => !scene.Game.HasStoneRuns);
        Assert.IsFalse(scene.Game.HasStoneRuns, StoneRunStatus(scene.Game));
        Assert.AreEqual(6, depot.Stones);
        Assert.AreEqual(0, wagon.Stones);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void StoneRunMeasuringReachIncludesDetours()
    {
        var (scene, wagon, depot) = StoneRunScene();
        var map = scene.Map;
        Assert.IsTrue(scene.Game.SafeSupplyLine(wagon, depot.Position));
        var obstruction = EngineInField(scene, 0, 32, 0);
        obstruction.Index = 2;
        Assert.IsFalse(scene.Game.SafeSupplyLine(wagon, depot.Position));
        scene.Game.Tribocks.Remove(obstruction);
        uint obstacle = map.Position(32, 25);
        map.SetObject(obstacle, Map.Object.Stone0, 0);
        Assert.IsFalse(scene.Game.SafeSupplyLine(wagon, depot.Position));
        wagon.Position = map.Position(34, 25);
        Assert.IsTrue(scene.Game.SafeSupplyLine(wagon, depot.Position));
        map.SetOwner(wagon.Position, 1);
        Assert.IsFalse(scene.Game.SafeSupplyLine(wagon, depot.Position));
    }
}
