using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void EveryMonumentReceivesVisitorsAtItsOwnGate()
    {
        var folder = Environment.GetEnvironmentVariable("WIMPELTAL_MONUMENTS_DIR");
        if (folder != null) Directory.CreateDirectory(folder);
        for (int mission = 5; mission < 5 + CampaignProject.Count; mission++)
        {
            var scene = new Scenario();
            var game = scene.Game;
            try
            {
                game.SetGameType((int)Game.GameType.Mission, mission - 1);
                Assert.IsTrue(game.BuildCastle(game.Map.Position(54, 54), scene.Invader));
                game.StartMissionGoals();
                var plan = game.Project;
                var monument = scene.PlaceReady(27, 24, plan.Type);
                Assert.AreEqual(plan, monument.Monument);
                scene.LinkToCastle(monument);
                var art = MonumentFacade.For(plan.Cell);
                Assert.AreEqual(art, MonumentFacade.For(plan.Cell + CampaignProject.Count));
                Assert.IsTrue(art.Height <= RenderBuilding.BuildMaskHeight && art.Width % 2 == 0, plan.Key);
                Assert.IsTrue(Math.Abs(art.X) + art.LeafWidth / 2 < art.Width / 2 && art.Y <= 7, plan.Key);
                if (art.LeafWidth != 0)
                    Assert.IsTrue(art.LeafWidth >= 6 && Math.Abs(art.LeafHeight) >= 12 && art.Arch > 0, plan.Key);
                var entry = RoadCurve.Between(game, monument.Position, Direction.DownRight);
                var flag = game.Map.MoveDownRight(monument.Position);
                var returning = RoadCurve.Between(game, flag, Direction.UpLeft);
                Assert.IsTrue(entry.Doorway && returning.Doorway);
                Assert.AreEqual(entry.Offset(0), returning.Offset(1));
                Assert.AreEqual(default, entry.Offset(1));
                Assert.AreEqual(art.X, entry.Offset(0).X - RoadCurve.FoundationX(plan.Type), .5f, plan.Key);
                Assert.AreEqual(art.Y, entry.Offset(0).Y - RoadCurve.FoundationY(monument), .5f, plan.Key);
                if (art.Chimney is { } rim)
                {
                    Assert.IsTrue(plan.Type is Building.Type.Brewery or Building.Type.GoldSmelter
                        or Building.Type.SteelSmelter or Building.Type.WeaponSmith, plan.Key);
                    Assert.IsTrue(rim.X > 0 && rim.X < art.Width && rim.Y >= 0 && rim.Y < art.Height / 2, plan.Key);
                }
                if (folder != null)
                {
                    scene.Advance(10);
                    if (art.Chimney.HasValue) monument.StartActivity();
                    Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder, $"{mission}.save"), game));
                }
            }
            finally { game.Close(); }
        }
    }

    [TestMethod]
    public void ArcherPlatformsOfLandmarkCastlesStandOnTheirOwnTowers()
    {
        for (int cell = 0; cell < CampaignProject.Count; cell++)
        {
            bool castle = cell + 5 is 10 or 12 or 27;
            Assert.AreEqual(castle, MonumentFacade.Bastion(cell, 0).HasValue, $"mission {cell + 5}");
            if (!castle) continue;
            var (left, right) = (MonumentFacade.Bastion(cell, 0).Value, MonumentFacade.Bastion(cell, 1).Value);
            Assert.IsTrue(right.X - left.X >= 26, "the platforms overlap");
        }
    }

    // The two landmark inns have doors in other places than the ordinary inn.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TablesOfEveryInnLeaveItsDoorFree()
    {
        const int seat = 6, guest = 6;
        int inns = 0;
        for (int cell = 0; cell < CampaignProject.Count; cell++)
        {
            if (GameInfo.Project(cell + 4).Type != Building.Type.Tavern) continue;
            inns++;
            var art = MonumentFacade.For(cell);
            float door = art.Width / 2f + art.X;
            int left = art.TerraceLeft, right = art.Width - 13;
            Assert.IsTrue(left + seat + guest <= door - art.LeafWidth / 2, $"Cell {cell}, left table {left}");
            Assert.IsTrue(right - seat - guest >= door + art.LeafWidth / 2, $"Cell {cell}, right table {right}");
            Assert.IsTrue(left >= 0);
        }
        Assert.AreEqual(2, inns);
    }

    // With WIMPELTAL_MONUMENT_WORK as a folder, save every landmark in use:
    // staff at work, a full terrace, a duel, a garrison (its annex in Site*.save
    // and Bow*.save). Web/monument_work.py takes the pictures.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void EveryMonumentIsStaffedAndWorks()
    {
        var folder = Environment.GetEnvironmentVariable("WIMPELTAL_MONUMENT_WORK");
        if (folder != null) Directory.CreateDirectory(folder);
        for (int mission = 5; mission < 5 + CampaignProject.Count; mission++)
        {
            var scene = new Scenario();
            var game = scene.Game;
            try
            {
                game.SetGameType((int)Game.GameType.Mission, mission - 1);
                Assert.IsTrue(game.BuildCastle(game.Map.Position(54, 54), scene.Invader));
                game.StartMissionGoals();
                var plan = game.Project;
                void Save(string name)
                {
                    if (folder != null)
                        Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder, name + ".save"), game));
                }
                if (plan.Type is Building.Type.Tower or Building.Type.Fortress)
                {
                    int guards = RenderBuilding.WatchSlots(plan.Type);
                    var post = scene.AddTower(30, 24, guards - 1, plan.Type, guards: 1);
                    scene.LinkToCastle(post);
                    Assert.IsTrue(post.IsMonument);
                    Assert.AreEqual(guards, RenderBuilding.PresentGuards(post, new uint[6]));
                    Save($"{mission}");
                    if (folder == null) continue;
                    var goods = scene.Castle.Inventory;
                    goods.SetCountOf(Resource.Type.Plank, 28);
                    goods.SetCountOf(Resource.Type.Stone, 16);
                    if (!post.TryBuildBowTower()) continue;
                    scene.Advance(900, () => post.BowProgress >= 40);
                    Save($"Site{mission}");
                    scene.Advance(900, () => post.BowProgress >= 100);
                    while (post.ArcherCount < post.BowCapacity) Assert.IsTrue(post.AddArcher());
                    Save($"Bow{mission}");
                    continue;
                }
                if (plan.Type == Building.Type.TrainingArena)
                {
                    scene.AddCastleGarrison(1);
                    var near = scene.AddTower(30, 24, 1, guards: 1);
                    var ring = scene.PlaceReady(34, 24, plan.Type);
                    var far = scene.AddTower(45, 24, 1, guards: 1);
                    scene.LinkBuildings(scene.Castle, near);
                    scene.LinkBuildings(near, ring);
                    scene.LinkBuildings(ring, far);
                    Assert.IsTrue(ring.IsMonument);
                    scene.Advance(400, () => ring.ArenaDuelActive);
                    Assert.IsTrue(ring.ArenaDuelActive, plan.Key);
                    scene.Advance(4);
                    Save($"{mission}");
                    continue;
                }
                var house = scene.PlaceReady(30, 24, plan.Type);
                Assert.IsTrue(house.IsMonument);
                if (plan.Type == Building.Type.Tavern)
                {
                    var previous = scene.Castle;
                    scene.LinkBuildings(previous, house);
                    previous = house;
                    for (uint x = 34; x < 46; x += 3)
                    {
                        var camp = scene.PlaceReady(x, 24, x % 2 == 0 ? Building.Type.Baker : Building.Type.Lumberjack);
                        scene.LinkBuildings(previous, camp);
                        previous = camp;
                    }
                    scene.Advance(200);
                    scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 0);
                    house.SetInitialResourcesInStock(0, 8);
                    scene.Advance(900, () => house.TavernGuestCount == Building.TavernSeats);
                    Assert.AreEqual(Building.TavernSeats, house.TavernGuestCount, plan.Key);
                    Save($"{mission}");
                    continue;
                }
                scene.LinkToCastle(house);
                bool Working()
                {
                    if (plan.Type is not (Building.Type.Stock or Building.Type.Farm) && !house.IsActive)
                    {
                        house.SetInitialResourcesInStock(0, 6);
                        if (plan.Type is Building.Type.SteelSmelter or Building.Type.GoldSmelter or Building.Type.WeaponSmith)
                            house.SetInitialResourcesInStock(1, 6);
                    }
                    var staff = house.AssignedWorker;
                    return plan.Type switch
                    {
                        Building.Type.Stock => house.HasInventory(),
                        Building.Type.Farm => staff?.SerfState == Serf.State.Farming,
                        Building.Type.Mill => staff?.SerfState == Serf.State.Milling && house.IsActive,
                        Building.Type.Sawmill => staff?.SerfState == Serf.State.Sawing && staff.Animation == 124,
                        Building.Type.Brewery => staff?.SerfState == Serf.State.Baking && staff.Animation == 138,
                        Building.Type.WeaponSmith => staff?.SerfState == Serf.State.MakingWeapon && staff.Animation == 143,
                        _ => staff?.SerfState == Serf.State.Smelting && staff.Animation is 129 or 130
                    };
                }
                scene.Advance(900, Working);
                Assert.IsTrue(Working(), $"{plan.Key} {plan.Type} {house.AssignedWorker?.SerfState}");
                Save($"{mission}");
            }
            finally { game.Close(); }
        }
    }
}
