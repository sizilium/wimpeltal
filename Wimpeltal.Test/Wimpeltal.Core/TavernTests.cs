using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(31u)]
    [DataRow(32u)]
    [DataRow(36u)]
    public void TavernFarmerPlantsMoreAndFinishesTheOuterHarvest(uint column)
    {
        uint warmup = 0;
        (int peak, uint grain) Run(int rules, bool drink = true)
        {
            // Compare rules 24–26 with their original starting army. Knight
            // training also consumes draws from the farm's random sequence.
            var scene = new Scenario(legacyStart: true);
            var game = scene.Game;
            try
            {
                game.RulesV51 = false; // These rules never met the later way around obstacles.
                game.RulesV54 = false;
                game.FarmerRulesV25 = rules >= 25;
                game.RulesV26 = rules >= 26;
                var tavern = scene.PlaceReady(28, 24, Building.Type.Tavern);
                var farm = scene.PlaceReady(column, 24, Building.Type.Farm);
                scene.LinkToCastle(tavern);
                scene.LinkBuildings(tavern, farm);
                if (drink)
                {
                    uint start = game.GameTime;
                    tavern.SetInitialResourcesInStock(0, 1);
                    scene.Advance(500, () => farm.AssignedWorker?.TavernBonusSeconds > 0);
                    Assert.IsTrue(farm.AssignedWorker?.TavernBonusSeconds > 0);
                    warmup = game.GameTime - start;
                }
                else
                {
                    scene.Advance(warmup);
                    Assert.AreEqual(0u, farm.AssignedWorker.TavernBonusSeconds);
                }
                int peak = 0;
                uint last = 0;
                scene.Advance(1800, () =>
                {
                    if (game.GameTime == last) return false;
                    last = game.GameTime;
                    int count = 0;
                    for (uint i=7;i<=60;i++)
                    {
                        var crop = scene.Map.GetObject(scene.Map.PositionAddSpirally(farm.Position,i));
                        if (crop is >= Map.Object.Seeds0 and <= Map.Object.Seeds5 or >= Map.Object.Field0 and <= Map.Object.Field5) count++;
                    }
                    if (count > peak && rules >= 25 && drink && column == 32 && count == 26 &&
                        Environment.GetEnvironmentVariable("WIMPELTAL_FARM_SAVE") is { } path)
                        Assert.IsTrue(GameStore.Instance.Save(rules == 25 ? path + ".old" : path, game));
                    peak = Math.Max(peak,count);
                    return false;
                });
                scene.Advance(3600, () => false);
                uint grain = scene.Defender.RecentProduction(Resource.Type.Wheat);
                Console.WriteLine($"Farm {column}, rule {rules}, beer {drink}, peak {peak}, wheat {grain}");
                return (peak,grain);
            }
            finally { game.Close(); }
        }
        var previous = Run(24);
        var dense = Run(25);
        var improved = Run(26);
        var ordinary = Run(26, false);
        Assert.IsTrue(improved.peak > previous.peak);
        Assert.IsTrue(improved.grain > previous.grain);
        Assert.IsTrue(improved.grain >= dense.grain);
        // The best plot reaches the full yield without beer in some runs.
        Assert.IsTrue(improved.grain >= ordinary.grain && improved.peak > ordinary.peak);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TavernFarmerUsesOuterRingOnlyForBonusSowingButAlwaysHarvests()
    {
        var scene = new Scenario();
        try
        {
            var map = scene.Map;
            uint home = scene.PlaceReady(28,24,Building.Type.Farm).Position;
            for (uint i=7;i<39;i++) map.SetObject(map.PositionAddSpirally(home,i),Map.Object.Seeds1,-1);
            Assert.AreEqual(7,Serf.FarmPlot(map,home,7,true,false));
            int next = Serf.FarmPlot(map,home,7,true,true);
            Assert.IsTrue(next is >=39 and <=60);
            map.SetObject(map.PositionAddSpirally(home,(uint)next),Map.Object.Field3,-1);
            Assert.AreEqual(next,Serf.FarmPlot(map,home,7,true,false));
            Assert.AreEqual(7,Serf.FarmPlot(map,home,7,false,false));
            map.SetObject(map.PositionAddSpirally(home,12),Map.Object.Field2,-1);
            Assert.AreEqual(12,Serf.FarmPlot(map,home,7,true,true));
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(4)]
    [DataRow(12)]
    [DataRow(24)]
    public void TavernBakerRecoversTheEntireVisitWithinThirtyMinutes(int length)
    {
        uint Run(bool serve, bool modern = true)
        {
            var scene = new Scenario();
            var game = scene.Game;
            try
            {
                var bakery = scene.PlaceReady(28, 24, Building.Type.Baker);
                var tavern = scene.PlaceReady(28u + (uint)length, 24, Building.Type.Tavern);
                scene.LinkToCastle(bakery);
                scene.LinkBuildings(bakery, tavern);
                scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 0);
                game.BalanceRulesV8 = modern;
                if (serve) tavern.SetInitialResourcesInStock(0, 1);
                scene.Advance(300, () => bakery.AssignedWorker is { } a &&
                    (a.IsVisitingTavern || a.SerfState == Serf.State.Baking));
                var baker = bakery.AssignedWorker;
                Assert.IsNotNull(baker);
                uint start = game.GameTime, away = 0, back = 0;
                scene.Advance(1800, () =>
                {
                    // Equal, continuous flour supply. Use the actual carrier network for output.
                    bakery.SetInitialResourcesInStock(0, 8);
                    if (away == 0 && baker.IsVisitingTavern) away = game.GameTime;
                    if (back == 0 && baker.TavernBonusSeconds > 0 && !baker.IsVisitingTavern)
                    {
                        back = game.GameTime;
                        if (modern) Assert.AreEqual(1800u, baker.TavernBonusSeconds);
                    }
                    return false;
                });
                Assert.AreEqual(serve, back > start, $"away {away}, beer {tavern.GetResourceCountInStock(0)}, {baker.SerfState}, time {game.GameTime}");
                uint bread = scene.Defender.RecentProduction(Resource.Type.Bread);
                Console.WriteLine($"Road {length}, beer {serve}, new {modern}, away {back - away}, bread {bread}");
                return bread;
            }
            finally { game.Close(); }
        }
        var baseline = Run(false);
        Assert.IsTrue(baseline > 0);
        uint previous = Run(true, modern: false);
        Assert.IsTrue(Run(true) > Math.Max(previous, baseline));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TavernReturnSaveKeepsTheFullBonusAndOldRulesKeepTheirTimer()
    {
        foreach (bool modern in new[] { true, false })
        {
            var scene = new Scenario();
            var game = scene.Game;
            try
            {
                game.BalanceRulesV8 = modern;
                var bakery = scene.PlaceReady(28, 24, Building.Type.Baker);
                var tavern = scene.PlaceReady(40, 24, Building.Type.Tavern);
                scene.LinkToCastle(bakery);
                scene.LinkBuildings(bakery, tavern);
                tavern.SetInitialResourcesInStock(0, 1);
                scene.Advance(500, () => tavern.TavernGuestCount > 0);
                var baker = bakery.AssignedWorker;
                scene.Advance(100, () => baker.SerfState == Serf.State.Walking && !baker.IsInsideTavern);
                Assert.IsTrue(baker.IsVisitingTavern);
                Assert.AreEqual(modern, baker.TavernBonusSeconds == 0);
                Assert.IsTrue(baker.HasTavernBadge);
                Assert.IsNotNull(baker.TavernCheerTick);
                var loaded = ReloadGame(game);
                try
                {
                    var guest = loaded.GetSerf(baker.Index);
                    Assert.IsTrue(guest.HasTavernBadge);
                    Assert.IsNull(guest.TavernCheerTick);
                    loaded.SetSpeed(10);
                    scene.Advance(300, () => { loaded.Update(); return !baker.IsVisitingTavern && !guest.IsVisitingTavern; });
                    Assert.AreEqual(baker.TavernBonusSeconds, guest.TavernBonusSeconds);
                    Assert.IsTrue(modern ? guest.TavernBonusSeconds == 1800 : guest.TavernBonusSeconds is > 0 and < 1200);
                }
                finally { loaded.Close(); }
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BreweryAndTavernExtendTheExistingGoodsAndBuildingSlots()
    {
        Assert.IsTrue(Resource.Goods.IsAvailable((Resource.Type)26));
        Assert.IsTrue(Building.IsAvailable((Building.Type)27));
        Assert.IsTrue(Building.IsAvailable((Building.Type)28));
        Assert.IsFalse(Resource.Goods.IsAvailable(Resource.Type.GroupFood));
    }
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TavernTakesRealBeerAndReturnsBakerToTheSameWorkplace()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var brewery = scene.PlaceReady(28, 24, Building.Type.Brewery);
            var tavern = scene.PlaceReady(32, 24, Building.Type.Tavern);
            var bakery = scene.PlaceReady(36, 24, Building.Type.Baker);
            scene.LinkToCastle(brewery);
            scene.LinkBuildings(brewery, tavern);
            scene.LinkBuildings(tavern, bakery);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Wheat, 1);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 0);
            scene.Advance(600, () => tavern.TavernGuestCount > 0);
            Assert.AreEqual(1, tavern.TavernGuestCount, $"brewery {brewery.AssignedWorker?.SerfState} wheat {brewery.GetResourceCountInStock(0)} beer {tavern.GetResourceCountInStock(0)} bakery {bakery.AssignedWorker?.SerfState}");
            var baker = bakery.AssignedWorker;
            Assert.AreSame(baker, tavern.TavernGuest(0));
            Assert.AreEqual(0u, tavern.GetResourceCountInStock(0));
            Assert.AreEqual(0u, baker.TavernBonusSeconds);
            Assert.AreEqual(0u, scene.Castle.Inventory.GetCountOf(Resource.Type.Wheat));
            var loaded = ReloadGame(game);
            try
            {
                var guest = loaded.GetSerf(baker.Index);
                Assert.AreSame(guest, loaded.GetBuilding(tavern.Index).TavernGuest(0));
                Assert.AreEqual(baker.TavernStaySeconds, guest.TavernStaySeconds);
                loaded.SetSpeed(10);
                scene.Advance(130, () => { loaded.Update(); return !baker.IsVisitingTavern && !guest.IsVisitingTavern; });
                Assert.AreEqual(Serf.State.Baking, baker.SerfState);
                Assert.AreEqual(bakery.Position, baker.Position);
                Assert.AreEqual(1800u, baker.TavernBonusSeconds);
                Assert.AreEqual(baker.TavernBonusSeconds, guest.TavernBonusSeconds);
                Assert.AreEqual(baker.Position, guest.Position);
                Assert.AreEqual(0u, brewery.AssignedWorker.TavernBonusSeconds);
                scene.Advance(1801);
                Assert.AreEqual(0u, baker.TavernBonusSeconds);
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TavernBooksFourSeatsOnlyAndKeepsThemAcrossReload()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var brewery = scene.PlaceReady(28, 24, Building.Type.Brewery);
            var tavern = scene.PlaceReady(36, 24, Building.Type.Tavern);
            var workers = new[] {
                scene.PlaceReady(33, 24, Building.Type.Baker),
                scene.PlaceReady(39, 24, Building.Type.Lumberjack),
                scene.PlaceReady(42, 24, Building.Type.Lumberjack),
                scene.PlaceReady(30, 24, Building.Type.Baker),
                scene.PlaceReady(45, 24, Building.Type.Baker)
            };
            var previous = scene.Castle;
            foreach (var building in workers.Append(brewery).Append(tavern).OrderBy(b => b.Position))
            {
                scene.LinkBuildings(previous, building);
                previous = building;
            }
            scene.Castle.Inventory.SetCountOf(Resource.Type.Wheat, 0);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 0);
            scene.Advance(600, () => workers.All(home => home.AssignedWorker?.SerfState is Serf.State.Baking or Serf.State.PlanningLogging));
            tavern.SetInitialResourcesInStock(0, 5);
            scene.Advance(40, () => tavern.TavernReservationCount == 4);
            Assert.AreEqual(4, tavern.TavernReservationCount);
            int peak = 0;
            scene.Advance(90, () =>
            {
                peak = Math.Max(peak, tavern.TavernGuestCount);
                return peak >= 4;
            });
            Assert.IsTrue(peak >= 4, $"Peak {peak}");
            if (Environment.GetEnvironmentVariable("WIMPELTAL_TAVERN_SAVE") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, game));
            var loaded = ReloadGame(game);
            try
            {
                var resumed = loaded.GetBuilding(tavern.Index);
                for (int seat = 0; seat < Building.TavernSeats; seat++)
                    Assert.AreEqual(tavern.TavernGuest(seat)?.Index, resumed.TavernGuest(seat)?.Index);
                loaded.SetSpeed(10);
                scene.Advance(240, () =>
                {
                    loaded.Update();
                    return workers.All(home => home.AssignedWorker.TavernBonusSeconds != 0 && !home.AssignedWorker.IsVisitingTavern);
                });
                Assert.AreEqual(5, workers.Count(home => home.AssignedWorker.TavernBonusSeconds != 0));
                Assert.AreEqual(0u, tavern.GetResourceCountInStock(0));
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow("outbound")]
    [DataRow("entry")]
    [DataRow("seated")]
    [DataRow("road")]
    [DataRow("home")]
    public void TavernInterruptedVisitsFreeTheSeatAndRecover(string when)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var bakery = scene.PlaceReady(28, 24, Building.Type.Baker);
            var tavern = scene.PlaceReady(33, 24, Building.Type.Tavern);
            scene.LinkToCastle(bakery);
            scene.LinkBuildings(bakery, tavern);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 0);
            tavern.SetInitialResourcesInStock(0, 1);
            scene.Advance(300, () => bakery.AssignedWorker?.IsVisitingTavern == true);
            Assert.AreEqual(1, tavern.TavernReservationCount);
            var worker = bakery.AssignedWorker;
            scene.Advance(100, () => when switch
            {
                "outbound" => worker.SerfState == Serf.State.Walking,
                "entry" => worker.SerfState == Serf.State.EnteringBuilding,
                _ => worker.IsInsideTavern
            });
            if (when == "road")
            {
                Assert.IsTrue(worker.IsInsideTavern);
                Assert.IsTrue(game.DemolishRoad(scene.Map.MoveRight(game.GetFlag(bakery.FlagIndex).Position), scene.Defender));
            }
            else Assert.IsTrue(game.DemolishBuilding(when == "home" ? bakery.Position : tavern.Position, scene.Defender));
            scene.Advance(250, () => !worker.IsVisitingTavern && worker.SerfState is Serf.State.Baking or Serf.State.IdleInStock);
            Assert.AreEqual(0, tavern.TavernReservationCount);
            Assert.IsFalse(worker.IsVisitingTavern);
            Assert.AreEqual(when == "home" ? Serf.State.IdleInStock : Serf.State.Baking, worker.SerfState);
            Assert.AreEqual(when == "road", worker.TavernBonusSeconds > 0);
            if (when != "home") Assert.AreSame(worker, bakery.AssignedWorker);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Lumberjack)]
    [DataRow((int)Building.Type.Forester)]
    [DataRow((int)Building.Type.Farm)]
    [DataRow((int)Building.Type.Baker)]
    [DataRow((int)Building.Type.CoalMine)]
    public void TavernWorkersReturnAndWorkFaster(int type)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var tavern = scene.PlaceReady(28, 24, Building.Type.Tavern);
            var home = scene.PlaceReady(32, 24, (Building.Type)type);
            scene.LinkToCastle(tavern);
            scene.LinkBuildings(tavern, home);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 0);
            tavern.SetInitialResourcesInStock(0, 1);
            scene.Advance(500, () => home.AssignedWorker is { IsVisitingTavern: false, TavernBonusSeconds: > 0 });
            var worker = home.AssignedWorker;
            Assert.IsNotNull(worker);
            Assert.IsTrue(worker.TavernBonusSeconds > 0, $"worker {worker.SerfState}, at {worker.Position}");
            Assert.AreEqual(home.Position, worker.Position);
            Assert.AreEqual(0u, tavern.GetResourceCountInStock(0));
            if (home.BuildingType == Building.Type.Baker) home.SetInitialResourcesInStock(0, 8);
            if (home.BuildingType == Building.Type.CoalMine) home.SetInitialResourcesInStock(0, 8);
            var work = home.BuildingType switch
            {
                Building.Type.Baker => Serf.State.Baking,
                Building.Type.Lumberjack => Serf.State.Logging,
                Building.Type.Farm => Serf.State.Farming,
                Building.Type.CoalMine => Serf.State.Mining,
                _ => Serf.State.Planting
            };
            scene.Advance(400, () =>
            {
                if (home.BuildingType is Building.Type.Lumberjack or Building.Type.Farm)
                    for (uint i = 7; i < 40; i++)
                    {
                        uint spot = scene.Map.PositionAddSpirally(home.Position, i);
                        if (scene.Map.GetObject(spot) == Map.Object.None && scene.Map.Paths(spot) == 0)
                            scene.Map.SetObject(spot, home.BuildingType == Building.Type.Farm ? Map.Object.Field3 : Map.Object.Tree0, -1);
                    }
                return worker.SerfState == work && (work != Serf.State.Farming || worker.Animation == 136) && worker.Counter > 40;
            });
            Assert.AreEqual(work, worker.SerfState);
            int before = worker.Counter;
            game.Update();
            Assert.AreEqual(15, before - worker.Counter, $"animation {worker.Animation}");
            if (home.BuildingType == Building.Type.Baker)
            {
                scene.Advance(1100);
                Assert.IsTrue(scene.Defender.RecentProduction(Resource.Type.Bread) > 8);
            }
            if (home.BuildingType == Building.Type.Forester)
            {
                uint spot = worker.Position;
                scene.Advance(60, () => scene.Map.GetObject(spot) is Map.Object.NewPine or Map.Object.NewTree);
                Assert.IsTrue(scene.Map.SaplingMatures(spot, 0x200));
                var loaded = ReloadGame(game);
                try
                {
                    Assert.IsTrue(loaded.Map.SaplingMatures(spot, 0x200));
                    loaded.Map.SetObject(spot, Map.Object.NewTree, -1);
                    Assert.IsFalse(loaded.Map.SaplingMatures(spot, 0x200));
                }
                finally { loaded.Close(); }
            }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.GoldMine, (int)Resource.Type.GoldOre)]
    [DataRow((int)Building.Type.Lumberjack, (int)Resource.Type.Lumber)]
    [DataRow((int)Building.Type.Baker, (int)Resource.Type.Bread)]
    [DataRow((int)Building.Type.Farm, (int)Resource.Type.Wheat)]
    public void TavernExtraUnitTravelsToTheFlagExactlyOnceAfterReload(int type, int good)
    {
        var scene = new Scenario((map, tiles) =>
        {
            if (type != (int)Building.Type.GoldMine) return;
            for (uint i = 0; i < 32; i++)
            {
                uint spot = map.PositionAddSpirally(map.Position(32, 24), i);
                tiles[spot].Mineral = Map.Minerals.Gold;
                tiles[spot].ResourceAmount = 12;
            }
        });
        var game = scene.Game;
        try
        {
            var tavern = scene.PlaceReady(28, 24, Building.Type.Tavern);
            var home = scene.PlaceReady(32, 24, (Building.Type)type);
            scene.LinkToCastle(tavern);
            scene.LinkBuildings(tavern, home);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 0);
            tavern.SetInitialResourcesInStock(0, 1);
            scene.Advance(500, () => home.AssignedWorker is { IsVisitingTavern: false, TavernBonusSeconds: > 0 });
            var worker = home.AssignedWorker;
            Assert.IsTrue(worker.TavernBonusSeconds > 0);
            var extra = (Resource.Type)good;
            scene.Advance(1100, () =>
            {
                if (home.BuildingType is Building.Type.Baker or Building.Type.GoldMine)
                    home.SetInitialResourcesInStock(0, 8);
                else if (worker.SerfState is Serf.State.PlanningFarming or Serf.State.PlanningLogging)
                {
                    for (uint i = 7; i < 50; i++)
                    {
                        uint spot = scene.Map.PositionAddSpirally(home.Position, i);
                        if (scene.Map.GetObject(spot) == Map.Object.None && scene.Map.Paths(spot) == 0)
                            scene.Map.SetObject(spot, home.BuildingType == Building.Type.Farm ? Map.Object.Field3 : Map.Object.Tree0, -1);
                    }
                }
                return home.ExtraOutput != Resource.Type.None;
            });
            Assert.AreEqual(extra, home.ExtraOutput, $"state {worker.SerfState}, production {scene.Defender.RecentProduction(extra)}");
            uint before = scene.Defender.RecentProduction(extra);
            uint gold = game.GoldTotal;
            var loaded = ReloadGame(game);
            try
            {
                var restored = loaded.GetBuilding(home.Index);
                var guest = restored.AssignedWorker;
                Assert.AreEqual(extra, restored.ExtraOutput);
                Assert.AreEqual(worker.TavernBonusSeconds, guest.TavernBonusSeconds);
                loaded.SetSpeed(10);
                var loadedPlayer = loaded.GetPlayer(guest.Player);
                int deliveries = 0;
                loaded.BonusDelivered += (tile, goodAtFlag) =>
                {
                    Assert.AreEqual(loaded.GetFlag(restored.FlagIndex).Position, tile);
                    Assert.AreEqual(extra, goodAtFlag);
                    ++deliveries;
                };
                bool carrying = false;
                scene.Advance(200, () =>
                {
                    loaded.Update();
                    if (restored.ExtraOutput != Resource.Type.None) return false;
                    if (guest.SerfState == Serf.State.MoveResourceOut && !carrying &&
                        Environment.GetEnvironmentVariable("WIMPELTAL_BONUS_SAVE") is { } path &&
                        !System.IO.File.Exists(path + good + ".save"))
                        Assert.IsTrue(GameStore.Instance.Save(path + good + ".save", loaded));
                    if (guest.SerfState == Serf.State.DropResourceOut && guest.GetHeldResource(out _) == extra)
                        carrying = true;
                    return carrying && guest.SerfState == Serf.State.ReadyToEnter;
                });
                Assert.IsTrue(carrying);
                Assert.AreEqual(1, deliveries);
                Assert.AreEqual(Resource.Type.None, restored.ExtraOutput);
                Assert.AreEqual(before + 1, loadedPlayer.RecentProduction(extra));
                Assert.AreEqual(before + 1, scene.Defender.RecentProduction(extra));
                Assert.AreEqual(gold + (extra == Resource.Type.GoldOre ? 1u : 0u), loaded.GoldTotal);
                var flag = loaded.GetFlag(restored.FlagIndex);
                Assert.IsTrue(Enumerable.Range(0, Global.FLAG_MAX_RES_COUNT).Any(slot => flag.GetResourceAtSlot(slot) == extra));
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }
}
