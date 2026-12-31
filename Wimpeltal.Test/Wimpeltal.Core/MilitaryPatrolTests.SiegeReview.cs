using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod]
    public void SiegeReviewDetachedGuardsSurviveOnlineAndTextRestore()
    {
        static OnlineMatch Create(int seat) => OnlineMatch.Create(seat, Scenario.Seed, null, null, ruleset: 58);
        var host = Create(0);
        var guest = Create(1);
        try
        {
            Assert.IsTrue(host.Apply(0, [1, host.Sites[0]]));
            Assert.IsTrue(host.Apply(1, [1, host.Sites[1]]));
            var game = host.Game;
            var gate = game.Map.MoveDownRight(host.Sites[0]);
            uint site = Global.INVALID_MAPPOS;
            for (uint d = 0; d < 6; ++d)
            {
                if (!host.Apply(0, [4, gate, 2, d, d, d])) continue;
                var at = gate;
                for (int i = 0; i < 3; ++i) at = game.Map.Move(at, (Direction)d);
                if (!game.CanBuildTribock(game.GetPlayer(0), game.Map.MoveUpLeft(at))) continue;
                site = game.Map.MoveUpLeft(at);
                break;
            }
            Assert.IsTrue(host.Apply(0, [39, 0, site, 0]));
            var engine = game.Tribocks.Single();
            for (int i = 0; i < 1500 && engine.Guards != 2; ++i) host.Advance(20);
            Assert.AreEqual(2, engine.Guards, $"Phase {engine.Phase} at {game.GameTime}");
            Assert.IsTrue(host.Apply(0, [39, 8, engine.Index, 0]));
            Assert.AreEqual(0, game.Tribocks.Count);
            Assert.AreEqual(2, game.Serfs.Count(k => k.SiegeTask is { Engine: null }));
            var data = MatchSnapshot.Write(host);
            Assert.IsTrue(MatchSnapshot.Restore(guest, data));
            CollectionAssert.AreEqual(data, MatchSnapshot.Write(guest));
            var restored = ReloadGame(game);
            try { CollectionAssert.AreEqual(game.SiegeData(), restored.SiegeData()); }
            finally { restored.Close(); }
            for (int i = 0; i < 10; ++i)
            {
                host.Advance(500);
                guest.Advance(500);
                Assert.AreEqual(host.Checksum(), guest.Checksum());
            }
            Assert.IsFalse(game.Serfs.Any(k => k.SiegeTask != null));
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod]
    public void SiegeReviewRepairCostAndFirstImpactBySize()
    {
        var s = new Scenario();
        foreach (var (b, boards, stones, firstLimit) in new[]
        {
            (s.Castle, 2, 2, 7),
            (s.PlaceReady(29, 24, Building.Type.Hut), 1, 1, 2),
            (s.PlaceReady(34, 24, Building.Type.Tower), 1, 1, 2),
            (s.PlaceReady(39, 24, Building.Type.Fortress), 2, 2, 4),
            (s.PlaceReady(44, 24, Building.Type.Stock), 2, 1, 1),
            (s.PlaceReady(49, 24, Building.Type.TrainingArena), 3, 2, 1)
        })
        {
            Assert.AreEqual((boards, stones), (b.RepairBoards, b.RepairStones));
            int weaker = 0;
            for (int i = 0; i < 10000; ++i)
            {
                b.SiegeDamage = 0;
                int hits = 1;
                while (!b.Strike(b.BuildingType == Building.Type.Castle ? (uint)(hits % 2 + 1) : 1u))
                    Assert.IsTrue(++hits <= firstLimit + 1);
                if (b.BuildingType == Building.Type.Fortress) Assert.IsTrue(hits <= Tribock.Capacity);
                Assert.IsTrue(hits == firstLimit || hits == firstLimit + 1);
                if (hits == firstLimit) ++weaker;
            }
            Console.WriteLine($"{b.BuildingType} {weaker} / 10000");
            Assert.IsTrue(weaker is >= 4750 and <= 5250);
        }
        Assert.IsTrue(s.PlaceReady(54, 24, Building.Type.Bowyer).Strike());
        Assert.IsTrue(s.PlaceReady(59, 24, Building.Type.GoldMine).Strike());
    }

    [TestMethod]
    public void SiegeReviewDamagedSiteResumesAfterRepairUsingItsBuilder()
    {
        var s = new Scenario();
        var site = s.Game.PlaceBuilding(s.Map.Position(28, 24), Building.Type.Hut, s.Defender);
        s.LinkToCastle(site);
        s.Advance(240, () => site.Progress > 1);
        Assert.IsTrue(site.Progress > 1 && !site.IsDone);
        var progress = site.Progress;
        Assert.IsFalse(site.Strike());
        s.Advance(60);
        Assert.AreEqual(progress, site.Progress);
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 10, site.Index, site.Position));
        s.Advance(240, () => site.RepairProgress > 0);
        Assert.IsTrue(site.RepairProgress > 0, $"Work {site.RepairProgress}, worker {site.RepairWorker}");
        Assert.AreEqual(0u, s.Game.Repairs.Single().Worker);
        Assert.AreEqual(progress, site.Progress);
        var builder = s.Game.GetSerfAtPosition(site.Position);
        Assert.IsNotNull(builder);
        var points = new System.Collections.Generic.HashSet<float>();
        bool visited = false;
        s.Advance(22, () =>
        {
            if (builder.Animation != 102 || !site.RepairWorker) return false;
            var pose = Render.BuilderPose.For(builder, out _);
            if (pose.WalkFrame < 0 && pose.Phase == Render.OutdoorWorkPose.StrokeContact(pose.Cycle))
                points.Add(pose.X);
            if (!visited && points.Count >= 2)
            {
                visited = true;
                if (Environment.GetEnvironmentVariable("WIMPELTAL_BUILDER") is { } path)
                    Assert.IsTrue(GameStore.Instance.Save($"{path}-Repair.save", s.Game));
                var copy = ReloadGame(s.Game);
                try { Assert.AreEqual(pose, Render.BuilderPose.For(copy.GetSerf(builder.Index), out _)); }
                finally { copy.Close(); }
            }
            return points.Count >= 3;
        });
        Assert.IsTrue(visited, $"Hammer contacts at {points.Count} places");
        s.Advance(240, () => site.IsDone);
        Assert.IsTrue(site.IsDone);
        Assert.AreEqual(0, site.SiegeDamage);
    }

    [TestMethod]
    public void SiegeReviewCastleRepairsChargeActualMaterials()
    {
        var s = new Scenario();
        var stock = s.Castle.Inventory;
        uint wood = stock.GetCountOf(Good.Plank), stones = stock.GetCountOf(Good.Stone);
        Assert.IsFalse(s.Castle.Strike());
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 10, s.Castle.Index, s.Castle.Position));
        s.Advance(240, () => s.Castle.SiegeDamage == 0);
        Assert.AreEqual(0, s.Castle.SiegeDamage, $"Progress {s.Castle.RepairProgress}, wood {wood}, stone {stones}");
        Assert.AreEqual(wood - 2, stock.GetCountOf(Good.Plank));
        Assert.AreEqual(stones - 2, stock.GetCountOf(Good.Stone));
        Assert.AreEqual(-1, s.Castle.RepairProgress);
        Assert.AreEqual(0, s.Game.Repairs.Count);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SiegeReviewHitDuringRepairKillsTheBuilder(bool current)
    {
        var s = new Scenario();
        var stock = s.Castle.Inventory;
        s.Game.RulesV61 = current;
        Assert.IsFalse(s.Castle.Strike(1));
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 10, s.Castle.Index, s.Castle.Position));
        s.Advance(240, () => s.Castle.RepairProgress > 10);
        Assert.IsTrue(s.Castle.RepairProgress > 10);
        uint worker = s.Game.Repairs.Single().Worker;
        Assert.AreNotEqual(0u, worker);
        uint builders = s.Defender.GetSerfCount(Serf.Type.Builder);
        uint wood = stock.GetCountOf(Good.Plank), stones = stock.GetCountOf(Good.Stone);
        s.Game.SiegeShots.Add(new SiegeShot { Index = 900, Engine = 2, Owner = 1, Enemy = 0, Origin = s.Map.Position(40, 24),
            Target = s.Castle.Position, Victim = s.Castle.Index, Duration = 40, Kind = Building.Type.Castle });
        if (current && System.Environment.GetEnvironmentVariable("WIMPELTAL_REPAIR_HIT") is { Length: > 0 } scene)
        {
            s.Game.SiegeShots[^1].Duration = 300; // time to look at it in the browser
            s.Game.SetSpeed(1);
            using var save = System.IO.File.Create(scene);
            GameSave.Write(save, s.Game);
            return;
        }
        s.Advance(3);
        Assert.AreEqual(2, s.Castle.SiegeDamage);
        if (!current)
        {
            Assert.IsNotNull(s.Game.GetSerf(worker));
            Assert.AreEqual(1, s.Game.Repairs.Count);
            return;
        }
        Assert.IsNull(s.Game.GetSerf(worker));
        Assert.AreEqual(builders - 1, s.Defender.GetSerfCount(Serf.Type.Builder));
        Assert.AreEqual(0, s.Game.Repairs.Count);
        Assert.AreEqual(-1, s.Castle.RepairProgress);
        Assert.AreEqual(1, s.Game.FallenBuilders.Count);
        s.Advance(20);
        Assert.AreEqual(wood, stock.GetCountOf(Good.Plank), "The material is gone.");
        Assert.AreEqual(stones, stock.GetCountOf(Good.Stone));
        // A new order brings a new builder.
        stock.SetCountOf(Good.Plank, 30);
        stock.SetCountOf(Good.Stone, 30);
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 10, s.Castle.Index, s.Castle.Position));
        s.Advance(400, () => s.Castle.SiegeDamage == 0);
        Assert.AreEqual(0, s.Castle.SiegeDamage, $"{s.Castle.RepairProgress} {s.Game.Repairs.FirstOrDefault()?.Missing} {s.Game.Repairs.FirstOrDefault()?.Worker}");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SiegeReviewLosingASiteClosesRepairAndCancelsOldAim(bool capture)
    {
        var s = new Scenario();
        var house = s.AddTower(36, 24, 1);
        var t = EngineInField(s, 1, 29, 0);
        t.Phase = SiegePhase.Winding;
        t.Victim = house.Index;
        t.Target = house.Position;
        t.Stones = 2;
        var shot = new SiegeShot { Target = house.Position, Victim = house.Index, Duration = 120 };
        s.Game.SiegeShots.Add(shot);
        Assert.IsFalse(house.Strike());
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 10, house.Index, house.Position));
        if (capture) s.Invader.BuildingCaptured(house);
        else Assert.IsTrue(house.BurnUp());
        Assert.AreEqual(1, house.SiegeDamage);
        Assert.AreEqual(0, s.Game.Repairs.Count);
        Assert.AreEqual(-1, house.RepairProgress);
        Assert.AreEqual(SiegePhase.Ready, t.Phase);
        Assert.AreEqual(2, t.Stones);
        Assert.AreEqual(0u, shot.Victim);
    }

    [TestMethod]
    public void SiegeReviewAiRespondsToEnemyEngineWithOneAvailableStone()
    {
        var s = new Scenario();
        s.AddCastleGarrison(1);
        AddSiegeReserve(s, 2);
        var engine = EngineInField(s, 0, 31, 2);
        s.Advance(3299 - s.Game.GameTime);
        Assert.AreEqual(2, engine.Guards);
        var enemy = EngineInField(s, 1, 40, 0);
        enemy.Index = 2;
        enemy.Phase = engine.Phase = SiegePhase.Ready;
        engine.Stones = 1;
        engine.LoadFlag = s.Map.Position(30, 25);
        s.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
        s.Defender.AI = new AI(s.Defender, s.Defender.GetPlayerInfo());
        s.Advance(1);
        Assert.AreEqual(SiegePhase.Winding, engine.Phase);
        Assert.AreEqual(enemy.Position, engine.Target);
        Assert.AreEqual(1, engine.Stones);
        s.Advance(60, () => enemy.Burning);
        Assert.IsTrue(enemy.Burning);
        Assert.AreEqual(0, engine.Stones);
    }

    [TestMethod]
    public void SiegeReviewBrokenRoadClearsWaitForSupplyAndAllowsReconnection()
    {
        var (s, engine, depot) = StoneRunScene();
        Assert.IsTrue(s.Game.DemolishRoad(s.Map.Position(27, 25), s.Defender));
        s.Advance(6);
        Assert.AreEqual(Global.INVALID_MAPPOS, engine.LoadFlag);
        Assert.IsFalse(s.Game.SiegeOrder(s.Defender, 6, engine.Index, 0));
        Assert.AreEqual(6, depot.Stones);
        var road = new Road();
        road.Start(s.Map.Position(25, 25));
        for (int i = 0; i < 4; ++i) road.Extend(s.Map, Direction.Right);
        Assert.IsTrue(s.Game.BuildRoad(road, s.Defender));
        Assert.IsTrue(s.Game.SiegeOrder(s.Defender, 6, engine.Index, 0));
        // A single road supplies one shuttle carrier for the six round trips.
        s.Advance(380, () => engine.Stones == 6);
        Assert.AreEqual(6, engine.Stones);
    }

    [TestMethod]
    public void SiegeReviewLostCounterBatteryTargetCancelsEvenWithWindingPaused()
    {
        var s = new Scenario();
        s.AddCastleGarrison(1);
        AddSiegeReserve(s, 2);
        var engine = EngineInField(s, 0, 31, 2);
        s.Advance(90, () => engine.Guards == 2);
        var target = EngineInField(s, 1, 38, 0);
        target.Index = 2;
        target.Phase = engine.Phase = SiegePhase.Ready;
        engine.Stones = 1;
        Assert.IsTrue(engine.Aim(target.Position));
        engine.GuardTarget = 0;
        s.Advance(2);
        Assert.AreEqual(0, engine.Guards);
        Assert.AreEqual(SiegePhase.Winding, engine.Phase);
        target.Ignite(0);
        s.Advance(1);
        Assert.AreEqual(SiegePhase.Ready, engine.Phase);
        Assert.AreEqual(1, engine.Stones);
        Assert.AreEqual(0, s.Game.SiegeShots.Count);
    }

    [TestMethod]
    public void SiegeReviewNoMountainOrBridgeShortcutAndSeamCrossingAfterLoad()
    {
        var s = new Scenario((map, tiles) =>
        {
            tiles[map.Position(32, 25)].TypeDown = Map.Terrain.Tundra0;
            tiles[map.Position(33, 25)].TypeUp = Map.Terrain.Snow0;
            tiles[map.Position(34, 25)].TypeUp = Map.Terrain.Water0;
        });
        var t = EngineInField(s, 0, 30, 0);
        var map = s.Map;
        var edge = map.MoveRight(t.Position);
        var bridge = new Bridge { Start = t.Position, End = map.MoveRight(edge), Progress = 100 };
        map.BridgeEdges.Add((t.Position, Direction.Right), bridge);
        Assert.IsFalse(s.Game.WagonStep(t.Position, edge, Direction.Right, t));
        map.BridgeEdges.Clear();
        map.BridgeDecks.Add(edge, bridge);
        Assert.IsNull(t.Path(edge));
        map.BridgeDecks.Clear();
        for (uint x = 32; x <= 34; ++x) Assert.IsNull(t.Path(map.Position(x, 25)));
        var path = t.Path(map.Position(36, 25));
        Assert.IsNotNull(path);
        Assert.IsTrue(path.Count > 6 && path.All(p => s.Game.WagonGround(p, t)));
        t.Position = map.Position(0, 25);
        uint end = map.MoveLeft(map.MoveLeft(t.Position));
        Assert.IsTrue(t.StartRoute(end));
        s.Advance(4);
        Assert.AreEqual(SiegePhase.Moving, t.Phase);
        var restored = ReloadGame(s.Game);
        try
        {
            var moving = restored.Tribocks.Single();
            restored.SetSpeed(10);
            for (int i = 0; i < 500 && moving.Phase == SiegePhase.Moving; ++i) restored.Update();
            Assert.AreEqual(end, moving.Position);
            Assert.AreEqual(SiegePhase.Idle, moving.Phase);
        }
        finally { restored.Close(); }
    }

    [TestMethod]
    public void SiegeReviewNoRoadOrFlagUnderWagonAndDetourWhenBlocked()
    {
        var s = new Scenario();
        foreach (var p in s.Map.Geometry) s.Map.SetOwner(p, 0);
        var t = EngineInField(s, 0, 29, 0);
        var road = new Road();
        road.Start(s.Map.Position(25, 25));
        for (int j = 0; j < 7; ++j) road.Extend(s.Map, Direction.Right);
        Assert.IsTrue(s.Game.BuildFlag(road.EndPosition, s.Defender));
        Assert.IsFalse(s.Game.BuildFlag(t.Position, s.Defender));
        Assert.IsFalse(s.Game.BuildRoad(road, s.Defender));
        var goal = s.Map.Position(34, 25);
        Assert.IsTrue(t.StartRoute(goal));
        Assert.IsFalse(s.Game.BuildFlag(t.To, s.Defender));
        uint obstacle = t.To;
        s.Map.SetObject(obstacle, Map.Object.Stone0, -1);
        s.Advance(180, () => t.Phase == SiegePhase.Idle);
        Assert.AreEqual(goal, t.Position);
        s.Map.SetObject(obstacle, Map.Object.None, -1);
        Assert.IsTrue(s.Game.BuildRoad(road, s.Defender));
    }
}
