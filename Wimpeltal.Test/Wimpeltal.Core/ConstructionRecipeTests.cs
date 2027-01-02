using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;

namespace Wimpeltal.Test.Core;

[TestClass]
public class ConstructionRecipeTests
{
    [TestMethod]
    public void MissingMaterialIconsKeepTheirMaskAndLeaveTheOriginalOpaque()
    {
        byte[] pixels = [10, 20, 30, 255, 200, 100, 50, 0];
        using var original = Data.Sprite.CreateFromData(2, 1, pixels);
        using var missing = Render.TextureAtlasManager.MissingMaterialIcon(original);
        CollectionAssert.AreEqual(pixels, original.GetData());
        CollectionAssert.AreEqual(new byte[] { 10, 20, 30, 128, 200, 100, 50, 0 }, missing.GetData());
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void SiteMenuCountsDeliveriesOnlyOnArrivalAndDropsConsumedUnits()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        var player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
        var castle = game.GetBuildingAtPosition(map.Position(16, 16));
        Assert.AreEqual(4, PopupBox.ConstructionSiteData(castle, 0).Length);

        var site = game.PlaceBuilding(map.Position(16, 20), Building.Type.Sawmill, player);
        site.DoneLeveling();
        const int plank = (int)Resource.Type.Plank, stone = (int)Resource.Type.Stone;
        void Expect(params int[] rows) =>
            CollectionAssert.AreEqual(rows, PopupBox.ConstructionSiteData(site, 0)[4..]);
        Expect(plank, 0, 3, stone, 0, 2);
        Assert.IsTrue(site.AddRequestedResource(Resource.Type.Plank, false));
        Expect(plank, 0, 3, stone, 0, 2);
        Assert.IsTrue(site.RequestedResourceDelivered(Resource.Type.Plank));
        Expect(plank, 1, 2, stone, 0, 2);
        Assert.IsTrue(site.TryConsumeConstructionMaterial());
        Expect(plank, 0, 2, stone, 0, 2);
        site.SetInitialResourcesInStock(0, 2);
        site.SetInitialResourcesInStock(1, 2);
        Expect(plank, 2, 0, stone, 2, 0);
        while (site.TryConsumeConstructionMaterial()) { }
        Expect();
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void RoadLossAfterStockChangeCancelsOnlyMatchingDeliveries()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        var player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
        var site = game.PlaceBuilding(map.Position(16, 20), Building.Type.CoalMine, player);
        site.RemoveStock();
        site.StockInit(0, Resource.Type.GroupFood, 4);
        Assert.IsTrue(site.AddRequestedResource(Resource.Type.GroupFood, false));
        game.CancelTransportedResource(Resource.Type.Plank, site.FlagIndex);
        Assert.AreEqual(1u, site.GetRequested(Resource.Type.Bread));
        game.CancelTransportedResource(Resource.Type.Meat, site.FlagIndex);
        game.CancelTransportedResource(Resource.Type.Fish, site.FlagIndex);
        Assert.AreEqual(0u, site.GetRequested(Resource.Type.GroupFood));
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    public void BuilderCompletesEverySiteWithExactlyTheAdvertisedMaterials()
    {
        foreach (var type in Enum.GetValues<Building.Type>())
        {
            // The houses at the sea need a coast, see SeafaringTests.
            if (!Building.IsAvailable(type) || type == Building.Type.Castle || Game.IsSeaHouse(type))
                continue;
            var cost = Building.ConstructionInfos[(int)type];
            Build(type, cost.Planks, cost.Stones, legacy: false);
        }
    }

    [TestMethod]
    [TestCategory("HeadlessSmoke")]
    [DataRow(true, 2u)]
    [DataRow(false, 3u)]
    public void ResidenceKeepsItsPlankCostAcrossReload(bool current, uint planks)
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map) { RulesV41 = current };
        var player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
        var site = game.PlaceBuilding(map.Position(16, 20), Building.Type.Residence, player);
        Assert.AreEqual(planks, site.GetMaximumInStock(0));
        Assert.AreEqual(1u, site.GetMaximumInStock(1));
        site.SetInitialResourcesInStock(0, planks);
        site.SetInitialResourcesInStock(1, 1);
        for (int unit = 0; unit <= planks; unit++)
        {
            if (unit == 2)
            {
                Assert.IsTrue(site.FrameFinished);
                using var buffer = new System.IO.MemoryStream();
                GameSave.Write(buffer, game);
                game.Close();
                buffer.Position = 0;
                game = GameSave.Load(buffer);
                site = game.GetBuilding(site.Index);
                Assert.AreEqual(planks - 1, site.GetMaximumInStock(0));
                Assert.AreEqual(2u, Building.RecipeFor(game, Building.Type.Residence).Planks);
            }
            Assert.IsTrue(site.TryConsumeConstructionMaterial());
            for (int stroke = 0; stroke < 8; stroke++)
            {
                Assert.IsFalse(site.IsDone);
                site.BuildProgress();
            }
        }
        Assert.IsTrue(site.IsDone);
        game.Close();
    }

    [TestMethod]
    public void ExistingSitesFinishWithTheirPreviouslyOrderedMaterials()
    {
        Build(Building.Type.StoneMine, 4, 1);
        Build(Building.Type.CoalMine, 5, 0);
        Build(Building.Type.IronMine, 5, 0);
        Build(Building.Type.GoldMine, 5, 0);
        Build(Building.Type.WeaponSmith, 2, 1);
        Build(Building.Type.GoldSmelter, 4, 1);
    }

    [TestMethod]
    public void AiRequiresBothMaterialsAndLeavesTheSelectedReserve()
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        var player = game.InsertPlayer(0, 40, 10);
        var ai = new AI(player, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 40, 10));
        var inventory = game.CreateInventory(1);
        inventory.Player = player.Index;
        foreach (var type in Enum.GetValues<Building.Type>())
        {
            // The houses at the sea need a coast, see SeafaringTests.
            if (!Building.IsAvailable(type) || type == Building.Type.Castle || Game.IsSeaHouse(type))
                continue;
            var cost = Building.ConstructionInfos[(int)type];
            inventory.SetCountOf(Resource.Type.Plank, cost.Planks - 1);
            inventory.SetCountOf(Resource.Type.Stone, cost.Stones);
            Assert.IsFalse(ai.HasResourcesForBuilding(type), type.ToString());
            inventory.SetCountOf(Resource.Type.Plank, cost.Planks);
            Assert.IsTrue(ai.HasResourcesForBuilding(type), type.ToString());
            Assert.IsFalse(ai.HasResourcesForBuilding(type, spareStones: 1), type.ToString());
            if (cost.Stones > 0)
            {
                inventory.SetCountOf(Resource.Type.Stone, cost.Stones - 1);
                Assert.IsFalse(ai.HasResourcesForBuilding(type), type.ToString());
            }
        }
    }

    static void Build(Building.Type type, uint planks, uint stones, bool legacy = true)
    {
        var map = new Map(new MapGeometry(3), null);
        map.InitTiles(new FlatGrassMapGenerator(map));
        var game = new Game(map);
        var player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
        var site = game.PlaceBuilding(map.Position(16, 20), type, player);
        Assert.IsNotNull(site, type.ToString());
        site.DoneLeveling();
        if (legacy)
        {
            site.StockInit(0, Resource.Type.Plank, planks);
            site.StockInit(1, Resource.Type.Stone, stones);
        }
        Assert.AreEqual(planks, site.GetMaximumInStock(0));
        Assert.AreEqual(stones, site.GetMaximumInStock(1));
        site.SetInitialResourcesInStock(0, planks);
        site.SetInitialResourcesInStock(1, stones);

        var builder = game.CreateSerf();
        string section = $"serf {builder.Index}";
        var config = new ConfigFile();
        void Set(string key, long value) => config.SetValue(section, key, FormattableString.Invariant($"{value}"));
        config.SetValue(section, "pos", "16,20");
        Set("owner", player.Index);
        Set("type", (long)Serf.Type.Builder);
        Set("state", (long)Serf.State.Building);
        Set("animation", 98);
        Set("counter", 0);
        Set("state.tick", game.Tick);
        Set("state.mode", 0);
        Set("state.bld_index", site.Index);
        Set("state.material_step", 0);
        Set("state.counter", 0);
        builder.ReadFrom(new SaveReaderTextSection(config, section));
        site.RequestedSerfReached(builder);
        map.SetSerfIndex(site.Position, (int)builder.Index);

        bool frame = false;
        for (int i = 0; i < 60_000 && !site.IsDone; i++)
        {
            game.Update();
            frame |= site.FrameFinished;
        }
        Assert.IsTrue(frame, type.ToString());
        Assert.IsTrue(site.IsDone, $"{type} stuck at {site.Progress}, remaining {site.WaitingPlanks} planks and {site.WaitingStone} stones.");
        Assert.AreEqual(0u, site.WaitingPlanks + site.WaitingStone, type.ToString());
    }
}
