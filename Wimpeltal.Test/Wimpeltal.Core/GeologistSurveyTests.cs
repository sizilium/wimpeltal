using System;
using System.IO;
using System.Linq;
using Wimpeltal.AIStates;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
[TestCategory("HeadlessSmoke")]
public class GeologistSurveyTests
{
    static Game Settlement(bool localDeposit = false, bool highlands = false, bool secondPlayer = false)
    {
        var terrain = new Map(new MapGeometry(3), null);
        var generator = new FlatGrassMapGenerator(terrain);
        var tiles = generator.GetLandscape();
        if (highlands)
            for (uint y = 13; y <= 33; y++)
                for (uint x = 41; x <= 57; x++)
                {
                    var rock = tiles[terrain.Position(x, y)];
                    rock.TypeUp = rock.TypeDown = Map.Terrain.Tundra1;
                }
        for (uint y = 18; y <= 32; y++)
            for (uint x = 35; x <= 37; x++)
            {
                var water = tiles[terrain.Position(x, y)];
                water.TypeUp = water.TypeDown = Map.Terrain.Water0;
            }
        var deposit = tiles[terrain.Position(localDeposit ? 29u : 49u, 25)];
        deposit.TypeUp = deposit.TypeDown = Map.Terrain.Tundra1;
        deposit.Mineral = Map.Minerals.Iron;
        deposit.ResourceAmount = 16;
        terrain.InitTiles(generator);
        var game = new Game(terrain, new global::Wimpeltal.Random("8667715887436237"));
        game.Map.AddChangeHandler(game);
        game.CreateBuilding(0);
        game.CreateFlag(0);
        game.CreateSerf(0);
        var owner = game.InsertPlayer(0, 0, 0);
        owner.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        if (secondPlayer)
            game.InsertPlayer(1, 0, 0).InitView(PlayerInfo.PlayerColors[1], PlayerFace.You);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(game.Map.Position(24, 24), owner));
        // A small outpost across a neutral valley keeps the long-distance
        // path and reload scenarios independent of castle influence.
        foreach (var site in new[] { terrain.Position(49, 25), terrain.Position(48, 24),
            terrain.Position(50, 26), terrain.Position(50, 25) })
            game.Map.SetOwner(site, owner.Index);
        game.SetSpeed(10);
        return game;
    }

    static Game Reload(Game game)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".save");
        try
        {
            Assert.IsTrue(GameStore.Instance.Save(path, game));
            var loaded = HeadlessGame.Load(path);
            loaded.SetSpeed(10);
            game.Close();
            return loaded;
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SurveyCrossesNeutralLandAroundLakeAndReturnsWithoutRoadsOrMail(bool reload)
    {
        var game = Settlement();
        try
        {
            var owner = game.GetPlayer(0);
            uint target = game.Map.Position(49, 25);
            uint home = owner.CastlePosition;
            Assert.AreEqual(owner.Index, game.Map.GetOwner(target));
            Assert.IsFalse(game.Map.HasOwner(game.Map.Position(40, 25)));
            Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(owner, target, false, out var dispatched));
            uint worker = dispatched.Index;
            Assert.AreEqual(Serf.State.ReadyToLeaveInventory, game.GetSerf(worker).SerfState);
            if (reload) game = Reload(game);

            bool away = false, sampling = false, found = false, returning = false;
            uint previous = home;
            while (game.GameTime < 500)
            {
                game.Update();
                var geologist = game.GetSerf(worker);
                var map = game.Map;
                uint here = geologist.Position;
                Assert.AreEqual(Serf.Type.Geologist, geologist.SerfType);
                Assert.IsFalse(map.IsInWater(here));
                Assert.IsTrue(map.Distance(previous, here) <= 1);
                if (previous != here)
                {
                    var step = DirectionCycleCW.CreateDefault().Single(d => map.Move(previous, d) == here);
                    Assert.IsFalse(map.RoadSegmentInWater(previous, step));
                }
                previous = here;
                if (geologist.SerfState == Serf.State.IdleInStock) break;
                Assert.AreNotEqual(Serf.State.Lost, geologist.SerfState);
                if (!away && map.Distance(home, here) >= 8)
                {
                    away = true;
                    if (reload) game = Reload(game);
                }
                else if (!sampling && geologist.SerfState == Serf.State.SamplingGeoSpot)
                {
                    Assert.AreEqual(target, here);
                    sampling = true;
                    if (reload) game = Reload(game);
                }
                else if (!found && map.GetObject(target) == Map.Object.SignLargeIron)
                {
                    Assert.IsTrue(game.AIMineralMemory.Get(Map.Minerals.Iron, true).Contains(target));
                    Assert.IsFalse(game.GetPlayer(0).HasNotificationOfType(Notification.Type.FoundIron));
                    found = true;
                }
                else if (found && !returning && map.Distance(target, here) > 4)
                {
                    returning = true;
                    if (reload) game = Reload(game);
                }
            }
            Assert.IsTrue(away && sampling && found && returning);
            Assert.AreEqual(Serf.State.IdleInStock, game.GetSerf(worker).SerfState);
            Assert.AreEqual(home, game.GetSerf(worker).Position);
            Assert.AreEqual(1, game.GetPlayerFlags(game.GetPlayer(0)).Count(flag => flag.Index != 0));
            Assert.AreEqual(0u, game.Map.Paths(target));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void AiSurveysAMountainWithoutBuildingAFlagOrRoad()
    {
        var game = Settlement(localDeposit: true);
        try
        {
            var owner = game.GetPlayer(0);
            var info = PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 10, 10);
            var ai = new AI(owner, info);
            var order = new AIStateFindMinerals(Map.Minerals.Iron);
            ai.PushState(order);
            uint site = game.Map.Position(29, 25);
            Assert.IsTrue(game.Map.HasOwner(site));
            order.Update(ai, game, owner, info, 50);
            while (game.GameTime < 150 && game.Map.GetObject(site) == Map.Object.None)
                game.Update();
            Assert.AreEqual(Map.Object.SignLargeIron, game.Map.GetObject(site));
            Assert.AreEqual(1, game.GetPlayerFlags(owner).Count(flag => flag.Index != 0));
            Assert.AreEqual(0u, game.Map.Paths(site));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SimultaneousOrdersSendDifferentWorkersAndBothReturn()
    {
        var game = Settlement();
        try
        {
            var owner = game.GetPlayer(0);
            uint a = game.Map.Position(0, 0), b = game.Map.Position(49, 25);
            game.Map.SetOwner(a, owner.Index);
            Assert.IsTrue(game.SendGeologist(owner, a));
            Assert.IsTrue(game.SendGeologist(owner, b));
            var workers = game.GetPlayerSerfs(owner).Where(serf =>
                serf.SerfType == Serf.Type.Geologist && serf.SerfState == Serf.State.ReadyToLeaveInventory).ToList();
            Assert.AreEqual(2, workers.Count);
            bool first = false, second = false;
            while (game.GameTime < 500 && workers.Any(worker => worker.SerfState != Serf.State.IdleInStock))
            {
                game.Update();
                first |= game.Map.GetObject(a) == Map.Object.SignEmpty;
                second |= game.Map.GetObject(b) == Map.Object.SignLargeIron;
                if (workers.All(worker => worker.SerfState == Serf.State.FreeWalking))
                    Assert.AreNotEqual(workers[0].Position, workers[1].Position);
            }
            Assert.IsTrue(first && second);
            Assert.IsTrue(workers.All(worker => worker.SerfState == Serf.State.IdleInStock));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void WorkersReturnIfTheSiteIsOccupiedAfterDeparture()
    {
        var game = Settlement();
        try
        {
            var owner = game.GetPlayer(0);
            uint target = game.Map.Position(48, 10);
            game.Map.SetOwner(target, owner.Index);
            Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(owner, target, false, out var worker));
            while (game.GameTime < 120 && game.Map.Distance(owner.CastlePosition, worker.Position) < 6)
                game.Update();
            Assert.AreEqual(Serf.State.FreeWalking, worker.SerfState);
            game.Map.SetObject(target, Map.Object.Sandstone0, -1);
            while (game.GameTime < 300 && worker.SerfState != Serf.State.IdleInStock)
                game.Update();
            Assert.AreEqual(Serf.State.IdleInStock, worker.SerfState);
            Assert.AreEqual(Map.Object.Sandstone0, game.Map.GetObject(target));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(Map.Object.Cross)]
    [DataRow(Map.Object.Stone0)]
    [DataRow(Map.Object.Tree0)]
    [DataRow(Map.Object.Field2)]
    public void OccupiedSurveyClickFindsAdjacentMountainWithoutReplacingObject(object terrain)
    {
        var obstacle = (Map.Object)terrain;
        var game = Settlement();
        try
        {
            var owner = game.GetPlayer(0);
            var map = game.Map;
            uint deposit = map.Position(49, 25);
            uint target = map.MoveRight(deposit);
            map.SetObject(target, obstacle, -1);
            Assert.IsFalse(game.SendGeologist(owner, target));
            Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(owner, target, true, out var worker));
            Assert.IsTrue(Serf.IsSurveyMountain(map, worker.SurveyDestination));
            Assert.AreEqual(1, map.Distance(target, worker.SurveyDestination));
            Assert.AreEqual(Game.SurveyResult.Pending, game.OrderSurvey(owner, target, true, out _));
            while (game.GameTime < 500 && worker.SerfState != Serf.State.IdleInStock) game.Update();
            Assert.AreEqual(Map.Object.SignLargeIron, map.GetObject(deposit));
            if (obstacle == Map.Object.Field2)
                Assert.IsTrue(map.GetObject(target) is >= Map.Object.Field2 and <= Map.Object.Field5);
            else
                Assert.AreEqual(obstacle, map.GetObject(target));
            Assert.AreEqual(Serf.State.IdleInStock, worker.SerfState);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void RepeatedOrdersSpreadAcrossTheMountainAndResumeAfterReload()
    {
        var game = Settlement(highlands: true);
        try
        {
            var owner = game.GetPlayer(0);
            uint center = game.Map.Position(49, 25);
            uint[] workers = new uint[3];
            var initial = new System.Collections.Generic.HashSet<uint>();
            for (int i = 0; i < workers.Length; ++i)
            {
                Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(owner, center, true, out var worker, spread: true));
                workers[i] = worker.Index;
                Assert.AreEqual(owner.Index, game.Map.GetOwner(worker.SurveyDestination));
                Assert.IsTrue(initial.Add(worker.SurveyDestination));
            }
            var samples = new System.Collections.Generic.HashSet<uint>();
            bool loaded = false, extra = false;
            while (game.GameTime < 1100 && workers.Any(id => game.GetSerf(id).SerfState != Serf.State.IdleInStock))
            {
                game.Update();
                foreach (uint id in workers)
                {
                    var worker = game.GetSerf(id);
                    if (worker.SerfState != Serf.State.SamplingGeoSpot) continue;
                    Assert.AreEqual(worker.Position, worker.SurveyDestination);
                    Assert.IsTrue(game.Map.Distance(worker.Position, center) <= 6);
                    samples.Add(worker.Position);
                }
                if (!extra && samples.Count >= 22)
                {
                    var destinations = workers.Select(id => game.GetSerf(id).SurveyDestination).ToArray();
                    game = Reload(game);
                    CollectionAssert.AreEqual(destinations, workers.Select(id => game.GetSerf(id).SurveyDestination).ToArray());
                    extra = true;
                }
                if (!loaded && samples.Count >= 5)
                {
                    var next = workers.Select(id => game.GetSerf(id).SurveyDestination).ToArray();
                    game = Reload(game);
                    CollectionAssert.AreEqual(next, workers.Select(id => game.GetSerf(id).SurveyDestination).ToArray());
                    loaded = true;
                }
            }
            Assert.IsTrue(loaded);
            Assert.IsTrue(samples.Any(p => game.Map.Distance(p, center) >= 4));
            Assert.IsTrue(samples.Any(p => !game.Map.HasOwner(p)));
            Assert.IsTrue(samples.Count is > 21 and <= 33);
            foreach (uint id in workers)
                Assert.AreEqual(Serf.State.IdleInStock, game.GetSerf(id).SerfState);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow((int)Serf.State.ReadyToLeaveInventory)]
    [DataRow((int)Serf.State.LeavingBuilding)]
    [DataRow((int)Serf.State.FreeWalking)]
    [DataRow((int)Serf.State.SamplingGeoSpot)]
    public void CancelSurveyReturnsTheWorkerWithoutSamplingEvenAcrossReload(int phase)
    {
        var game = Settlement();
        try
        {
            var owner = game.GetPlayer(0);
            uint site = game.Map.Position(49, 25);
            Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(owner, site, false, out var worker));
            uint id = worker.Index;
            while (game.GameTime < 300 && (worker.SerfState != (Serf.State)phase ||
                (worker.SerfState == Serf.State.FreeWalking && game.Map.Distance(owner.CastlePosition, worker.Position) < 8)))
                game.Update();
            Assert.AreEqual((Serf.State)phase, worker.SerfState);
            game = Reload(game);
            worker = game.GetSerf(id);
            uint previous = worker.Position;
            Assert.IsFalse(worker.CancelSurvey(owner), "A player from the previous game cannot revoke an order");
            owner = game.GetPlayer(0);
            Assert.IsTrue(worker.CancelSurvey(owner));
            Assert.IsFalse(worker.CancelSurvey(owner));
            Assert.AreEqual(previous, worker.Position);
            Assert.AreEqual(0u, game.GetBuildingAtPosition(owner.CastlePosition).Inventory.GetSerfQueueLength());
            game = Reload(game);
            worker = game.GetSerf(id);
            while (game.GameTime < 500 && worker.SerfState != Serf.State.IdleInStock)
            {
                game.Update();
                Assert.IsTrue(game.Map.Distance(previous, worker.Position) <= 1);
                previous = worker.Position;
                Assert.AreEqual(Global.INVALID_MAPPOS, worker.SurveyDestination);
                Assert.AreNotEqual(Serf.State.SamplingGeoSpot, worker.SerfState);
            }
            Assert.AreEqual(Map.Object.None, game.Map.GetObject(site));
            Assert.AreEqual(Serf.State.IdleInStock, worker.SerfState);
            Assert.AreEqual(game.GetPlayer(0).CastlePosition, worker.Position);
            // Reload rebuilds territory from buildings. Reuse the worker on a new owned site.
            Assert.AreEqual(Game.SurveyResult.Outside, game.OrderSurvey(game.GetPlayer(0), site, false, out _));
            Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(game.GetPlayer(0), game.Map.Position(29, 25), false, out var again));
            Assert.AreEqual(id, again.Index);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void GeologistLimitIsPerPlayerAndReturningWorkersKeepTheirPlace()
    {
        var game = Settlement(secondPlayer: true);
        try
        {
            var owner = game.GetPlayer(0);
            var other = game.GetPlayer(1);
            Assert.IsTrue(game.BuildCastle(game.Map.Position(6, 6), other));
            uint first = game.Map.Position(49, 25), next = game.Map.Position(29, 25);
            Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(owner, first, false, out var worker));
            while (game.GameTime < 120 && game.Map.Distance(owner.CastlePosition, worker.Position) < 6)
                game.Update();
            Assert.AreEqual(Serf.State.FreeWalking, worker.SerfState);
            Assert.IsFalse(worker.CancelSurvey(other));
            Assert.IsTrue(worker.CancelSurvey(owner));
            Assert.IsTrue(game.SendGeologist(owner, game.Map.Position(48, 24)));
            Assert.IsTrue(game.SendGeologist(owner, game.Map.Position(50, 26)));
            Assert.AreEqual(Game.SurveyResult.Limit, game.OrderSurvey(owner, next, true, out _));
            Assert.IsFalse(game.SendGeologist(other, next));
            Assert.IsTrue(game.SendGeologist(other, game.Map.Position(8, 6)));
            Assert.AreEqual(3u, owner.GetSerfCount(Serf.Type.Geologist));
            Assert.AreEqual(1u, other.GetSerfCount(Serf.Type.Geologist));
            while (game.GameTime < 300 && worker.SerfState != Serf.State.IdleInStock) game.Update();
            Assert.AreEqual(Serf.State.IdleInStock, worker.SerfState);
            Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(owner, first, false, out var reused));
            Assert.AreEqual(worker.Index, reused.Index);
            Assert.AreEqual(3u, owner.GetSerfCount(Serf.Type.Geologist));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void EveryFinishedWarehouseAllowsOneMoreGeologist()
    {
        var game = Settlement();
        try
        {
            var owner = game.GetPlayer(0);
            Assert.AreEqual(3, game.GeologistLimit(owner));
            uint place = Enumerable.Range(7, 300).Select(i => game.Map.PositionAddSpirally(owner.CastlePosition, (uint)i))
                .First(pos => game.CanBuildBuilding(pos, Building.Type.Stock, owner));
            var store = game.PlaceBuilding(place, Building.Type.Stock, owner);
            Assert.AreEqual(3, game.GeologistLimit(owner), "A building site does not count.");
            while (!store.IsDone) store.BuildProgress();
            Assert.AreEqual(4, game.GeologistLimit(owner));
            game.RulesV39 = false;
            Assert.AreEqual(3, game.GeologistLimit(owner));
            game.RulesV39 = true;
            uint[] sites = [.. Enumerable.Range(7, 400).Select(i => game.Map.PositionAddSpirally(owner.CastlePosition, (uint)i))
                .Where(pos => game.OwnsSurveyStart(owner.Index, pos) && game.CanSurvey(pos) && !game.Map.HasSerf(pos)).Take(12)];
            int sent = sites.Count(site => game.OrderSurvey(owner, site, false, out _) == Game.SurveyResult.Sent);
            Assert.AreEqual(4, sent);
            Assert.AreEqual(Game.SurveyResult.Limit, game.OrderSurvey(owner, sites[^1], true, out _, spread: true));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SurveysBeyondTheReserveDoNotCreateMilitaryRecruits()
    {
        var game = Settlement();
        try
        {
            var owner = game.GetPlayer(0);
            var stock = game.GetBuildingAtPosition(owner.CastlePosition).Inventory;
            uint orders = stock.AvailableWorkerCount + owner.GetSerfCount(Serf.Type.Geologist) + 1;
            uint knights = owner.TotalKnightCount;
            for (uint i = 0; i < orders; ++i)
            {
                uint site = game.Map.Position(10 + i, 20);
                game.Map.SetOwner(site, owner.Index);
                Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(owner, site, false, out var worker));
                Assert.AreEqual(Serf.Type.Geologist, worker.SerfType);
            }
            Assert.AreEqual(orders, owner.GetSerfCount(Serf.Type.Geologist));
            Assert.AreEqual(0u, stock.AvailableWorkerCount);
            Assert.AreEqual(0u, owner.GetSerfCount(Serf.Type.Generic));
            Assert.AreEqual(knights, owner.TotalKnightCount);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void QueuedSurveysUseIdleWorkersBetweenTicksAndKeepDestinationsWhenReloaded()
    {
        var game = Settlement();
        try
        {
            var owner = game.GetPlayer(0);
            var stock = game.GetBuildingAtPosition(owner.CastlePosition).Inventory;
            // Older saves may already contain a specialist and idle workers.
            Assert.IsTrue(stock.SpecializeSerf(stock.SpawnSerfGeneric(), Serf.Type.Geologist));
            for (int i = 0; i < 3; i++) stock.SpawnSerfGeneric();
            uint free = stock.AvailableWorkerCount;
            var sites = new[] { game.Map.Position(26, 22), game.Map.Position(29, 25), game.Map.Position(22, 25) };
            foreach (var site in sites)
            {
                Assert.IsTrue(game.OwnsSurveyStart(owner.Index, site));
                Assert.AreEqual(Game.SurveyResult.Sent, game.OrderSurvey(owner, site, true, out var worker));
                Assert.AreEqual(site, worker.SurveyDestination);
            }
            uint fourth = game.Map.Position(27, 25);
            Assert.AreEqual(Game.SurveyResult.Limit, game.OrderSurvey(owner, fourth, true, out _));
            Assert.AreEqual(free - 2, stock.AvailableWorkerCount);
            Assert.AreEqual(3u, owner.GetSerfCount(Serf.Type.Geologist));
            game = Reload(game);
            owner = game.GetPlayer(0);
            Assert.AreEqual(Game.SurveyResult.Limit, game.OrderSurvey(owner, fourth, true, out _));
            foreach (var site in sites)
            {
                Assert.AreEqual(Game.SurveyResult.Pending, game.OrderSurvey(owner, site, true, out _));
                Assert.AreEqual(1, game.GetPlayerSerfs(owner).Count(w => w.SurveyDestination == site));
            }
            while (game.GameTime < 500 && sites.Any(site => game.Map.GetObject(site) == Map.Object.None))
                game.Update();
            Assert.IsTrue(sites.All(site => game.Map.GetObject(site) is Map.Object.SignEmpty or Map.Object.SignLargeIron));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void RejectNeutralAndRivalStartsEvenWithNearbyOwnedGround()
    {
        var game = Settlement(secondPlayer: true);
        try
        {
            var owner = game.GetPlayer(0);
            var map = game.Map;
            uint home = map.Position(49, 25), outside = map.MoveLeft(home);
            Assert.IsFalse(map.HasOwner(outside));
            Assert.AreEqual(Game.SurveyResult.Outside, game.OrderSurvey(owner, outside, true, out _, spread: true));
            map.SetOwner(outside, 1);
            Assert.AreEqual(Game.SurveyResult.Outside, game.OrderSurvey(owner, outside, false, out _));
            Assert.IsFalse(game.SendGeologist(owner, outside));
            Assert.AreEqual(0u, owner.GetSerfCount(Serf.Type.Geologist));
            // The nearby fallback cannot use a free foreign or neutral field.
            foreach (int i in Enumerable.Range(1, 36))
                map.DeleteOwner(map.PositionAddSpirally(home, (uint)i));
            map.SetObject(home, Map.Object.Cross, -1);
            Assert.AreEqual(Game.SurveyResult.Blocked, game.OrderSurvey(owner, home, true, out _, spread: true));
            Assert.AreEqual(0u, owner.GetSerfCount(Serf.Type.Geologist));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void InvalidAndIsolatedSitesDoNotConsumeWorkers()
    {
        var game = Settlement();
        try
        {
            var owner = game.GetPlayer(0);
            var map = game.Map;
            uint target = map.Position(49, 25);
            foreach (var dir in DirectionCycleCW.CreateDefault())
                map.SetObject(map.Move(target, dir), Map.Object.Sandstone0, -1);
            var stock = game.GetBuildingAtPosition(owner.CastlePosition).Inventory;
            uint free = stock.AvailableWorkerCount;
            foreach (uint site in new[] { uint.MaxValue, map.Position(36, 25), owner.CastlePosition, target })
                Assert.IsFalse(game.SendGeologist(owner, site));
            Assert.AreEqual(Game.SurveyResult.Blocked, game.OrderSurvey(owner, owner.CastlePosition, true, out _));
            Assert.AreEqual(Game.SurveyResult.Blocked, game.OrderSurvey(owner, map.Position(36, 25), true, out _));
            Assert.AreEqual(Game.SurveyResult.Unreachable, game.OrderSurvey(owner, target, true, out _));
            Assert.AreEqual(0u, owner.GetSerfCount(Serf.Type.Geologist));
            Assert.AreEqual(free, stock.AvailableWorkerCount);
        }
        finally { game.Close(); }
    }
}
