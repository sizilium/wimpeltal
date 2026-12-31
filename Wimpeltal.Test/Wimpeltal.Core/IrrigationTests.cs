using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void WateringAllowanceStaysWithFarmWhenFarmerChanges()
    {
        var scene = new Scenario();
        try
        {
            var farm = scene.PlaceReady(32, 24, Building.Type.Farm);
            scene.LinkToCastle(farm);
            scene.Advance(500, () => farm.WateringsLeft == 5 &&
                farm.AssignedWorker?.SerfState == Serf.State.PlanningFarming);
            Assert.AreEqual((byte)5, farm.WateringsLeft);
            farm.AssignedWorker.RetireWorkshopWorker(scene.Castle.Inventory);
            var farmer = scene.Game.CreateSerf();
            string section = $"serf {farmer.Index}";
            var data = new ConfigFile();
            data.SetValue(section, "pos", "32,24");
            void Set(string key, long value) => data.SetValue(section, key, FormattableString.Invariant($"{value}"));
            Set("owner", farm.Player);
            Set("type", (int)Serf.Type.Farmer);
            Set("animation", 135);
            Set("counter", 0);
            Set("state.tick", scene.Game.Tick);
            Set("state", (int)Serf.State.PlanningFarming);
            farmer.ReadFrom(new SaveReaderTextSection(data, section));
            farm.RequestedSerfReached(farmer);
            Assert.AreEqual((byte)5, farm.WateringsLeft);
            int pours = 0;
            bool watering = false;
            scene.Advance(1000, () =>
            {
                if (farmer.IsWatering && !watering) ++pours;
                watering = farmer.IsWatering;
                return false;
            });
            Assert.AreEqual(5, pours);
            Assert.AreEqual((byte)0, farm.WateringsLeft);
            Assert.AreEqual((byte)6, scene.PlaceReady(42, 24, Building.Type.Farm).WateringsLeft);
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(28u)]
    [DataRow(32u)]
    [DataRow(36u)]
    public void WateringOnlyAcceleratesTheFirstSixSowings(uint column)
    {
        (uint Ripe, uint Wheat) Run(int allowance)
        {
            var scene = new Scenario();
            var game = scene.Game;
            try
            {
                game.RulesV54 = allowance > 0;
                game.RulesV58 = allowance == 6;
                var farm = scene.PlaceReady(column, 24, Building.Type.Farm);
                scene.LinkToCastle(farm);
                uint first = uint.MaxValue, seventh = uint.MaxValue, sown = 0, ripe = 0, wheat = 0;
                int plots = 0, watered = 0;
                bool sowing = false;
                scene.Advance(5000, () =>
                {
                    var worker = farm.AssignedWorker;
                    bool working = worker is { SerfState: Serf.State.Farming, Animation: 135 };
                    if (working && !sowing)
                    {
                        ++plots;
                        Assert.AreEqual(plots <= allowance, worker.WillWater);
                        if (worker.WillWater) ++watered;
                        if (plots == 1) first = worker.Position;
                        if (plots == 7) seventh = worker.Position;
                    }
                    sowing = working;
                    if (first == uint.MaxValue) return false;
                    var crop = game.Map.GetObject(first);
                    if (sown == 0 && crop == Map.Object.Seeds0) sown = game.GameTime;
                    if (ripe == 0 && Map.IsRipeField(crop)) ripe = game.GameTime;
                    if (wheat == 0 && scene.Defender.RecentProduction(Resource.Type.Wheat) > 0)
                        wheat = game.GameTime;
                    return wheat > 0 && ripe > 0 && seventh != uint.MaxValue && !sowing;
                });
                Assert.IsGreaterThan(0u, wheat);
                Assert.IsGreaterThan(sown, ripe);
                Assert.AreEqual(allowance, watered);
                Assert.AreEqual((byte)0, farm.WateringsLeft);
                if (allowance > 0)
                {
                    Assert.AreEqual(8 * Map.WateredStageSeconds, ripe - sown);
                    scene.Advance(150);
                    Assert.IsFalse(Map.IsRipeField(game.Map.GetObject(seventh)));
                }
                var copy = ReloadGame(game);
                Assert.AreEqual((byte)0, copy.GetBuilding(farm.Index).WateringsLeft);
                copy.Close();
                Console.WriteLine($"Farm {column}, watered {allowance}, ripe in {ripe - sown}s, first wheat at {wheat}s");
                return (ripe - sown, wheat);
            }
            finally { game.Close(); }
        }
        var previous = Run(0);
        Run(3);
        var irrigated = Run(6);
        Assert.IsLessThan(previous.Ripe, irrigated.Ripe);
        Assert.IsLessThan(previous.Wheat, irrigated.Wheat);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void WateredFieldsResumeInOnlineWorld()
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, Scenario.Seed, null, null, ruleset: 54);
        var host = Create(0);
        var guest = Create(1);
        try
        {
            Assert.IsTrue(host.Apply(0, [1, host.Sites[0]]));
            host.Advance(2500);
            var map = host.Game.Map;
            var farm = host.Game.PlaceBuilding(map.PositionAdd(host.Sites[0], 4, 0),
                Building.Type.Farm, host.Game.GetPlayer(0));
            Assert.IsNotNull(farm);
            farm.WateringsLeft = 1;
            var plot = map.PositionAdd(farm.Position, 0, 2);
            map.SetObject(plot, Map.Object.Seeds4, -1);
            map.WateredFields.Add((plot, 3));
            var bytes = MatchSnapshot.Write(host);
            Assert.IsTrue(MatchSnapshot.Restore(guest, bytes));
            Assert.AreEqual((byte)1, guest.Game.GetBuilding(farm.Index).WateringsLeft);
            CollectionAssert.AreEqual(bytes, MatchSnapshot.Write(guest));
            host.Advance(4000);
            guest.Advance(4000);
            Assert.IsTrue(Map.IsRipeField(guest.Game.Map.GetObject(plot)));
            Assert.AreEqual(host.Checksum(), guest.Checksum());
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void WateringShowsAllStagesAndResumesMidPour()
    {
        var scene = new Scenario();
        var farm = scene.PlaceReady(32, 24, Building.Type.Farm);
        scene.LinkToCastle(farm);
        scene.Advance(400, () => farm.AssignedWorker is { WillWater: true, Counter: <= 560 });
        var farmer = farm.AssignedWorker;
        Assert.IsTrue(farmer.WillWater);
        Console.WriteLine($"Watering scene: farm 32,24, field {scene.Map.PositionColumn(farmer.Position)},{scene.Map.PositionRow(farmer.Position)}");
        if (Environment.GetEnvironmentVariable("WIMPELTAL_IRRIGATION_SAVE") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path, scene.Game));
        scene.Advance(10, () => farmer.WateringProgress > .4f);
        Assert.IsTrue(farmer.IsWatering);
        Assert.AreEqual((byte)5, farm.WateringsLeft);
        uint plot = farmer.Position;
        var game = ReloadGame(scene.Game);
        try
        {
            game.SetSpeed(10);
            var restored = game.GetBuilding(farm.Index);
            Assert.AreEqual(farmer.WateringProgress, restored.AssignedWorker.WateringProgress);
            Assert.AreEqual((byte)5, restored.WateringsLeft);
            foreach (var crop in new[] { Map.Object.Seeds0, Map.Object.Seeds1, Map.Object.Seeds2,
                Map.Object.Seeds3, Map.Object.Seeds4, Map.Object.Seeds5, Map.Object.Field0, Map.Object.Field1 })
            {
                Assert.AreEqual(crop, game.Map.GetObject(plot));
                uint start = game.GameTime;
                while (game.GameTime <= start + Map.WateredStageSeconds && game.Map.GetObject(plot) == crop)
                    game.Update();
                if (crop != Map.Object.Seeds0) Assert.AreEqual(Map.WateredStageSeconds, game.GameTime - start);
            }
            Assert.AreEqual(Map.Object.Field2, game.Map.GetObject(plot));
        }
        finally { game.Close(); scene.Game.Close(); }
    }
}
