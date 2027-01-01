using System;
using System.IO;
using System.Numerics;
using Wimpeltal.Render;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowTransportPrioritiesCanCrossRetiredSlotsAndResume()
    {
        var scene = new Scenario();
        var player = scene.Game.GetPlayer(0);
        var order = player.TransportOrder();
        var expected = order.ToList();
        foreach (var good in order)
        {
            player.MoveTransportItemPriority(true, true, player.GetFlagPriorities(), good);
            expected.Remove(good);
            expected.Insert(0, good);
            CollectionAssert.AreEqual(expected.ToArray(), player.TransportOrder());
        }
        var game = ReloadGame(scene.Game);
        CollectionAssert.AreEqual(expected.ToArray(), game.GetPlayer(0).TransportOrder());
        game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryMissionUnlocks()
    {
        var s = new Scenario();
        for (int n = 1; n <= 7; n++)
        {
            s.Game.SetGameType((int)Game.GameType.Mission,n-1);
            Assert.AreEqual(n >= 3, s.Game.BuildingAvailableTo(Building.Type.Residence,s.Defender));
            Assert.AreEqual(n >= 5, s.Game.BuildingAvailableTo(Building.Type.TrainingArena,s.Defender));
            Assert.AreEqual(n >= 6, s.Game.BowRules);
            Assert.AreEqual(n >= 6 ? 19 : 17, s.Defender.TransportOrder().Length);
        }
        s.Game.SetGameType((int)Game.GameType.OnePlayer,0);
        Assert.IsTrue(s.Game.BowRules);
        Assert.IsTrue(s.Game.BuildingAvailableTo(Building.Type.Residence,s.Defender));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void ArcheryStarterStockIsSharedAndSuppliesFirstGallery(bool warehouse)
    {
        const Resource.Type bow = Resource.Type.Bow, arrows = Resource.Type.ArrowBundle;
        var s = new Scenario();
        var first = s.PlaceReady(28,24,Building.Type.Bowyer);
        var second = s.PlaceReady(32,24,Building.Type.Bowyer);
        s.LinkToCastle(first);
        s.LinkBuildings(first,second);
        var store = s.Castle;
        if (warehouse)
        {
            store = s.PlaceReady(36,24,Building.Type.Stock);
            s.LinkBuildings(second,store);
            store.Update(s.Game.Tick);
            Assert.IsNotNull(store.Inventory);
            s.Game.SetInventoryResourceMode(s.Castle.Inventory, Inventory.Mode.Stop);
        }
        var stock = store.Inventory;
        uint bows = warehouse ? 2u : 5u;
        stock.SetCountOf(Resource.Type.Lumber,8 + bows);
        stock.SetCountOf(Resource.Type.Steel,10);
        s.Advance(1800);
        Assert.AreEqual(-1,s.Castle.BowProgress);
        Assert.AreEqual(bows,stock.GetCountOf(bow));
        Assert.AreEqual(3u,stock.GetCountOf(arrows));
        // One log per bow and one for the bundles, plus both workshops' own supplies.
        Assert.AreEqual(1u,stock.GetCountOf(Resource.Type.Lumber));
        Assert.AreEqual(6 - bows,stock.GetCountOf(Resource.Type.Steel));
        foreach (var shop in new[] { first, second })
        {
            Assert.AreEqual((uint)Building.BowWoodReserve,shop.GetResourceCountInStock(0));
            Assert.AreEqual((uint)Building.BowSteelReserve,shop.GetResourceCountInStock(1));
        }
        Assert.AreEqual(0,first.BowProduct + second.BowProduct + first.ArrowBundles + second.ArrowBundles +
            first.BowStock + second.BowStock);
        Assert.IsFalse(first.WantsBowWood || second.WantsBowWood || first.WantsBowSteel || second.WantsBowSteel);
        if (!warehouse && Environment.GetEnvironmentVariable("WIMPELTAL_STARTER_STOCK") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path,s.Game));
        var game = ReloadGame(s.Game);
        var restored = game.GetBuilding(store.Index).Inventory;
        var home = game.GetBuilding(s.Castle.Index);
        Assert.AreEqual(bows,restored.GetCountOf(bow));
        Assert.AreEqual(3u,restored.GetCountOf(arrows));
        game.SetSpeed(10);
        restored.SetCountOf(Resource.Type.Lumber,0);
        restored.SetCountOf(Resource.Type.Steel,0);
        // Isolate the starter kit: the workshops have their own steel, too.
        foreach (var shop in new[] { first, second })
            game.GetBuilding(shop.Index).SetInitialResourcesInStock(1,0);
        game.SetInventoryResourceMode(home.Inventory,Inventory.Mode.In);
        home.Inventory.SetCountOf(Resource.Type.Plank,28);
        home.Inventory.SetCountOf(Resource.Type.Stone,10);
        Assert.IsTrue(home.TryBuildBowTower());
        uint end = game.GameTime + 1600;
        while (game.GameTime < end && home.ArcherCount < 2) game.Update();
        Assert.AreEqual(2,home.ArcherCount);
        Assert.AreEqual(bows - 2,restored.GetCountOf(bow));
        game.Close();
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, 1, 100)]
    [DataRow(true, 2, 50)]
    [DataRow(false, 1, 90)]
    [DataRow(false, 2, 45)]
    public void ArcheryBowyerWorkSecondsRespectRulesAndResume(bool current, int product, int seconds)
    {
        var scene = new Scenario();
        scene.Game.BowRulesV24 = current;
        ArmCastle(scene,0);
        var shop = scene.PlaceReady(30,24,Building.Type.Bowyer);
        scene.LinkToCastle(shop);
        scene.Advance(240,()=>shop.CanWorkBowyer);
        shop.SetInitialResourcesInStock(0,1);
        shop.SetInitialResourcesInStock(1,product == 1 ? 1u : 0u);
        scene.Advance(12,()=>shop.BowProduct != 0);
        Assert.AreEqual(product,shop.BowProduct);
        Assert.AreEqual(0,shop.BowWorkPercent);
        scene.Advance(2);
        var game = current ? ReloadGame(scene.Game) : scene.Game;
        game.SetSpeed(10);
        var active = game.GetBuilding(shop.Index);
        Assert.AreEqual(shop.BowWorkPercent, active.BowWorkPercent);
        uint end = game.GameTime + (uint)seconds - 2;
        while (game.GameTime < end - 1) game.Update();
        Assert.AreEqual(product,active.BowProduct);
        while (game.GameTime < end) game.Update();
        Assert.AreEqual(0,active.BowProduct);
        if (current) game.Close();
        scene.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryStarterAmmoNeedsNoSteelAndWaitsForOpenStore()
    {
        var s = new Scenario();
        var shop = s.PlaceReady(30,24,Building.Type.Bowyer);
        s.LinkToCastle(shop);
        var stock = s.Castle.Inventory;
        stock.SetCountOf(Resource.Type.Lumber,6);
        stock.SetCountOf(Resource.Type.Steel,0);
        s.Game.RulesV39 = false; // later rules keep a store in the workshop
        s.Game.RulesV54 = false;
        s.Game.BowRulesV24 = false;
        s.Advance(300);
        Assert.IsTrue(shop.CanWorkBowyer);
        Assert.AreEqual(6u,stock.GetCountOf(Resource.Type.Lumber));
        s.Game.SetInventoryResourceMode(stock,Inventory.Mode.Stop);
        s.Game.BowRulesV24 = true;
        s.Advance(180);
        Assert.AreEqual(6u,stock.GetCountOf(Resource.Type.Lumber));
        s.Game.SetInventoryResourceMode(stock,Inventory.Mode.In);
        s.Advance(800);
        Assert.AreEqual(3u,stock.GetCountOf(Resource.Type.ArrowBundle));
        Assert.AreEqual(0u,stock.GetCountOf(Resource.Type.Bow));
        Assert.AreEqual(0,shop.BowProduct);
        stock.SetCountOf(Resource.Type.Steel,4);
        s.Advance(900);
        Assert.AreEqual(2u,stock.GetCountOf(Resource.Type.Bow));
        Assert.AreEqual(3u,stock.GetCountOf(Resource.Type.ArrowBundle));
        Assert.AreEqual(3u,stock.GetCountOf(Resource.Type.Lumber));
        Assert.AreEqual(2u,stock.GetCountOf(Resource.Type.Steel));
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void FirstArcherSupplyOnSharedRoad(int towers)
    {
        var scene = new Scenario();
        ArmCastle(scene,0);
        var stock = scene.Castle.Inventory;
        var posts = new System.Collections.Generic.List<Building> { scene.Castle };
        stock.SetCountOf(Resource.Type.Plank,28);
        stock.SetCountOf(Resource.Type.Stone,16);
        scene.Defender.SetKnightOccupation(Building.Interior,0x20);
        for (int i = 0; i < towers; ++i)
        {
            var post = scene.AddTower((uint)(28 + 4*i),24,1,guards:1);
            scene.LinkBuildings(posts.Last(),post);
            Assert.IsTrue(post.TryBuildBowTower());
            posts.Add(post);
        }
        scene.Advance(1000, () => posts.All(p => p.BowCapacity > 0));
        Assert.IsTrue(posts.All(p => p.BowCapacity > 0));
        stock.SetCountOf(Resource.Type.Lumber,12);
        stock.SetCountOf(Resource.Type.Steel,7);
        var shop = scene.PlaceReady((uint)(30 + 4*towers),24,Building.Type.Bowyer);
        scene.LinkBuildings(posts.Last(),shop);
        uint start = scene.Game.GameTime;
        var times = new uint[posts.Count];
        scene.Advance(2100, () => {
            for (int i = 0; i < posts.Count; i++)
                if (times[i] == 0 && posts[i].ArcherCount > 0) times[i] = scene.Game.GameTime - start;
            return times.All(t => t != 0);
        });
        Console.WriteLine($"First archer after shop opens, castle and {towers} towers: {string.Join(",",times)}");
        Assert.IsTrue(times.All(t => t != 0));
        Assert.IsTrue(times.Min() <= 550 + 90*towers, "Complete a first kit before equipping every empty post.");
        scene.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryBowyerSuppliesCastleAcrossSave()
    {
        var s = new Scenario();
        ArmCastle(s,0);
        var shop = s.PlaceReady(30,24,Building.Type.Bowyer);
        s.LinkToCastle(shop);
        for (int i=0; i<5; i++) s.Castle.Inventory.PushResource(Resource.Type.Lumber);
        s.Castle.Inventory.PushResource(Resource.Type.Steel);
        s.Advance(240,()=>shop.CanWorkBowyer);
        Assert.IsTrue(shop.CanWorkBowyer);
        Assert.IsTrue(s.Castle.HasBowyerRoute());
        if (Environment.GetEnvironmentVariable("WIMPELTAL_BOWYER_SAVE") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path,s.Game));
        Assert.AreEqual(-1,s.Castle.BowTrainingSeconds);
        s.Advance(600,()=>shop.BowWorkPercent > 15);
        Assert.IsTrue(shop.BowProduct > 0);
        if (Environment.GetEnvironmentVariable("WIMPELTAL_BOW_WORK_SAVE") is { } working)
            Assert.IsTrue(GameStore.Instance.Save(working,s.Game));
        var game = ReloadGame(s.Game);
        var loaded = game.GetBuilding(shop.Index);
        Assert.AreEqual(shop.BowWorkPercent,loaded.BowWorkPercent);
        game.SetSpeed(10);
        var end = game.GameTime + 300;
        bool Carrying(Game g) => g.Serfs.Any(a => a.SerfType == Serf.Type.Transporter && a.GetTransportedResource(out var resource,out var dest)
            && Resource.Goods.IsBowCargo(resource) && dest == s.Castle.FlagIndex);
        while (game.GameTime < end && !Carrying(game)) game.Update();
        Assert.IsNull(loaded.BowCourier);
        Assert.IsTrue(Carrying(game));
        if (Environment.GetEnvironmentVariable("WIMPELTAL_FREIGHT_SCENE") is { } pathName)
            Assert.IsTrue(GameStore.Instance.Save(pathName,game));
        var again = ReloadGame(game);
        Assert.IsTrue(Carrying(again));
        again.SetSpeed(10);
        var castle = again.GetBuilding(s.Castle.Index);
        end = again.GameTime + 600;
        while (again.GameTime < end && castle.ArcherCount == 0) again.Update();
        Assert.AreEqual(1,castle.ArcherCount);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false,1)]
    [DataRow(true,3)]
    public void ArcheryStockpilesOneBundlePerArcher(bool warehouse, int archers)
    {
        const Resource.Type arrows = Resource.Type.ArrowBundle;
        var s = new Scenario();
        ArmCastle(s,archers);
        var shop = s.PlaceReady(30,24,Building.Type.Bowyer);
        s.LinkToCastle(shop);
        var depot = s.Castle;
        if (warehouse)
        {
            depot = s.PlaceReady(34,24,Building.Type.Stock);
            s.LinkBuildings(shop,depot);
            depot.Update(s.Game.Tick);
            Assert.IsNotNull(depot.Inventory);
        }
        // Keep ready bundles separate from strategic stock.
        for (int i = 0; i < s.Castle.BowCapacity; ++i) Assert.IsTrue(s.Castle.ReceiveBowGoods(2));
        for (int i=0; i<4; i++) s.Castle.Inventory.PushResource(Resource.Type.Lumber);
        s.Advance(1000,()=>depot.Inventory.GetCountOf(arrows) == archers);
        s.Advance(120);
        Assert.AreEqual((uint)archers,s.Game.GetResourceAmountInInventories(s.Defender,arrows));
        Assert.AreEqual((uint)archers,depot.Inventory.GetCountOf(arrows));
        Assert.AreEqual(4,s.Castle.ArrowBundles);
        Assert.AreEqual(3-archers,shop.ArrowBundles);
        Assert.AreEqual(0,shop.BowProduct);
        var restored = ReloadGame(s.Game);
        var store = restored.GetBuilding(depot.Index).Inventory;
        Assert.AreEqual((uint)archers,store.GetCountOf(arrows));
        Assert.IsTrue(restored.DemolishBuilding(shop.Position,restored.GetPlayer(s.Defender.Index)));
        var home = restored.GetBuilding(s.Castle.Index);
        for (int i = 0; i < 4; ++i) Assert.IsTrue(home.TakeArrowBundle());
        restored.SetSpeed(10);
        uint end = restored.GameTime + 250;
        while (restored.GameTime < end && home.ArrowBundles == 0) restored.Update();
        Assert.AreEqual(1,home.ArrowBundles);
        Assert.AreEqual((uint)archers-1,store.GetCountOf(arrows));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(26, 2)]
    [DataRow(63, 3)]
    [DataRow(64, 4)]
    public void CastleKeepsExtraReadyBundleOnlyWithCompletedGallery(int rule, int capacity)
    {
        var s = new Scenario();
        s.Game.RulesV27 = rule >= 27;
        s.Game.RulesV64 = rule >= 64;
        Assert.IsFalse(s.Castle.ReceiveBowGoods(2));
        int guards = rule >= 64 ? 4 : 3;
        ArmCastle(s, guards);
        Assert.IsFalse(s.Castle.AddArcher());
        for (int i = 0; i < capacity; ++i) Assert.IsTrue(s.Castle.ReceiveBowGoods(2));
        Assert.IsFalse(s.Castle.ReceiveBowGoods(2));
        var loaded = ReloadGame(s.Game);
        var castle = loaded.GetBuilding(s.Castle.Index);
        Assert.AreEqual(capacity, castle.ArrowBundles);
        Assert.AreEqual(guards, castle.ArcherCount);
        Assert.AreEqual(4, castle.BowCapacity);
        loaded.Close();
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void OutpostReceivesLastBundleBeforeCastleTopUp(bool fromWorkshop)
    {
        var s = new Scenario();
        const Resource.Type ammo = Resource.Type.ArrowBundle;
        ArmCastle(s, 3);
        var stock = s.Castle.Inventory;
        for (int i = 0; i < 6; i++) stock.PushResource(Resource.Type.Plank);
        for (int i = 0; i < 2; i++) stock.PushResource(Resource.Type.Stone);
        var shop = s.PlaceReady(28, 24, Building.Type.Bowyer);
        var between = s.PlaceReady(32, 24, Building.Type.Lumberjack);
        var tower = s.AddTower(36, 24, 1, Building.Type.Hut);
        tower.ThreatLevel = Building.Front;
        s.LinkToCastle(shop);
        s.LinkBuildings(shop, between);
        s.LinkBuildings(between, tower);
        Assert.IsTrue(tower.TryBuildBowTower());
        s.Advance(1000, () => tower.BowCapacity > 0 && shop.CanWorkBowyer);
        Assert.IsTrue(shop.CanWorkBowyer);
        Assert.IsTrue(tower.AddArcher());
        Assert.IsTrue(tower.ReceiveBowGoods(2));
        Assert.IsTrue(s.Castle.ReceiveBowGoods(2));
        Assert.IsTrue(s.Castle.ReceiveBowGoods(2));
        if (fromWorkshop) Assert.IsTrue(shop.UnloadFreight(ammo));
        else stock.PushResource(ammo);
        s.Advance(220, () => tower.ArrowBundles == 2);
        Assert.AreEqual(2, tower.ArrowBundles);
        Assert.IsFalse(tower.ReceiveBowGoods(2));
        Assert.AreEqual(2, s.Castle.ArrowBundles);
        Assert.AreEqual(0u, stock.GetCountOf(ammo));
        stock.PushResource(ammo);
        s.Advance(10);
        Assert.AreEqual(3, s.Castle.ArrowBundles);
        Assert.AreEqual(0u, stock.GetCountOf(ammo));
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryWorkshopsShareReserveAndRespectStockStop()
    {
        const Resource.Type arrows = Resource.Type.ArrowBundle;
        var s = new Scenario();
        ArmCastle(s,2);
        var first = s.PlaceReady(30,24,Building.Type.Bowyer);
        var second = s.PlaceReady(35,24,Building.Type.Bowyer);
        s.LinkToCastle(first);
        s.LinkBuildings(first,second);
        for (int i = 0; i < s.Castle.BowCapacity; ++i) Assert.IsTrue(s.Castle.ReceiveBowGoods(2));
        s.Advance(400,()=>first.CanWorkBowyer && second.CanWorkBowyer);
        Assert.IsTrue(first.CanWorkBowyer && second.CanWorkBowyer);
        var store = s.Castle.Inventory;
        s.Game.SetInventoryResourceMode(store,Inventory.Mode.Stop);
        first.SetInitialResourcesInStock(0,1);
        second.SetInitialResourcesInStock(0,1);
        s.Advance(100);
        Assert.AreEqual(0u,store.GetCountOf(arrows));
        Assert.AreEqual(2u,first.GetResourceCountInStock(0)+second.GetResourceCountInStock(0));
        s.Game.SetInventoryResourceMode(store,Inventory.Mode.In);
        s.Advance(700,()=>store.GetCountOf(arrows)==2);
        s.Advance(100);
        Assert.AreEqual(2u,store.GetCountOf(arrows));
        Assert.AreEqual(1,first.ArrowBundles+second.ArrowBundles);
        Assert.AreEqual(0,first.BowProduct+second.BowProduct);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void ArcherGuardsGateUntilActualDeparture(bool current)
    {
        var s = new Scenario();
        s.Game.BowRulesV22 = current;
        ArmCastle(s,1);
        var enemy = s.AddTower(39,24,2,owner:s.Invader);
        var knight = s.AddAttacker(enemy,s.Map.Position(33,24),true,s.Defender);
        s.Castle.EscortAttack(knight,0);
        var bow = s.Castle.Archers[0];
        Assert.IsTrue(bow.Away);
        Assert.IsFalse(bow.ReadyToFollow);
        Assert.AreEqual(current,bow.CanShoot(s.Map.MoveDownRight(s.Castle.Position)));
        Assert.AreEqual(!current,bow.InField);
        s.Advance(10,()=>bow.Position != s.Castle.Position);
        Assert.AreNotEqual(s.Castle.Position,bow.Position);
        Assert.IsTrue(bow.InField);
        Assert.IsFalse(bow.CanShoot(s.Map.MoveRight(bow.Position)));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void InterruptedBowRecruitKeepsKitAtIntactPost(bool current)
    {
        var s = new Scenario();
        s.Game.BowRulesV22 = current;
        var tower = s.AddTower(30,24,1,guards:1);
        tower.ThreatLevel = Building.Front;
        var stock = s.Castle.Inventory;
        for (int j=0;j<8;j++) stock.PushResource(Resource.Type.Plank);
        for (int j=0;j<2;j++) stock.PushResource(Resource.Type.Stone);
        s.LinkToCastle(tower);
        Assert.IsTrue(tower.TryBuildBowTower());
        s.Advance(900,()=>tower.BowTrainingSeconds == -1);
        Assert.IsTrue(tower.ReceiveBowGoods(1));
        Assert.IsTrue(tower.ReceiveBowGoods(2));
        s.Advance(180,()=>tower.BowTrainingSeconds == 90);
        Assert.AreEqual(90,tower.BowTrainingSeconds);
        var gate=s.Game.GetFlag(tower.FlagIndex);
        Assert.IsTrue(s.Game.DemolishRoad(s.Map.MoveLeft(gate.Position),s.Defender));
        s.Advance(180);
        Assert.AreEqual(0,tower.ArcherCount);
        Assert.AreEqual(current?1:0,tower.BowStock);
        Assert.AreEqual(current?1:0,tower.ArrowBundles);
        if (!current) return;
        s.LinkToCastle(tower);
        s.Advance(540,()=>tower.ArcherCount == 1);
        Assert.AreEqual(1,tower.ArcherCount);
        Assert.AreEqual(0,tower.BowStock+tower.ArrowBundles);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void ArrowReserveHonoursStoppedAndOutgoingStores(bool current)
    {
        const Resource.Type arrows = Resource.Type.ArrowBundle;
        var s = new Scenario();
        s.Game.BowRulesV22 = current;
        ArmCastle(s,1);
        var shop=s.PlaceReady(30,24,Building.Type.Bowyer);
        var depot=s.PlaceReady(34,24,Building.Type.Stock);
        s.LinkToCastle(shop);
        s.LinkBuildings(shop,depot);
        depot.Update(s.Game.Tick);
        Assert.IsTrue(s.Castle.ReceiveBowGoods(2));
        Assert.IsTrue(s.Castle.ReceiveBowGoods(2));
        Assert.IsTrue(s.Castle.ReceiveBowGoods(2));
        s.Advance(400,()=>shop.CanWorkBowyer && depot.Inventory != null);
        var store=depot.Inventory;
        s.Game.SetInventoryResourceMode(store,Inventory.Mode.Stop);
        store.PushResource(arrows);
        shop.SetInitialResourcesInStock(0,1);
        s.Advance(500);
        Assert.AreEqual(1u,store.GetCountOf(arrows));
        Assert.AreEqual(current?1u:0u,s.Castle.Inventory.GetCountOf(arrows));
        s.Game.SetInventoryResourceMode(store,Inventory.Mode.Out);
        s.Advance(500);
        Assert.AreEqual(current?0u:1u,store.GetCountOf(arrows));
        Assert.AreEqual(current?2u:0u,s.Castle.Inventory.GetCountOf(arrows));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryRoadFreightWaitsForFlagAndRestartsAfterRoadLoss()
    {
        var s = new Scenario();
        ArmCastle(s,3);
        var shop = s.PlaceReady(30,24,Building.Type.Bowyer);
        s.LinkToCastle(shop);
        s.Advance(240,()=>shop.CanWorkBowyer);
        shop.SetInitialResourcesInStock(0,1);
        foreach (var a in s.Castle.Archers)
            for (int i=0;i<6;i++) a.Fire(s.Map.MoveDownRight(s.Castle.Position),100);
        s.Advance(100,()=>shop.BowProduct == 2 && shop.BowWorkPercent > 96);
        var flag = s.Game.GetFlag(shop.FlagIndex);
        while (flag.DropResource(Resource.Type.Stone,s.Castle.FlagIndex)) { }
        s.Advance(2);
        Assert.AreEqual(3,shop.ArrowBundles);
        Assert.IsNull(shop.BowCourier);
        s.Advance(300,()=>s.Castle.FreightCount(Resource.Type.ArrowBundle) > 0);
        Assert.AreEqual(1,s.Castle.FreightCount(Resource.Type.ArrowBundle));
        Assert.IsTrue(s.Game.DemolishRoad(s.Map.MoveLeft(flag.Position),s.Defender));
        s.Advance(90);
        Assert.AreEqual(0,s.Castle.ArrowBundles);
        Assert.IsTrue(s.Castle.Archers.All(a=>a.Ammo == 0));
        s.LinkToCastle(shop);
        s.Advance(800,()=>s.Castle.Archers.All(a=>a.Ammo == 6));
        Assert.AreEqual(18,s.Castle.Archers.Sum(a=>a.Ammo));
        Assert.IsNull(shop.BowCourier);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryLegacyBowyerPrefersEmptyQuiversAndReturnsAfterRoadLoss()
    {
        var s = new Scenario();
        s.Game.AutoBowRulesV20 = false;
        ArmCastle(s,1);
        var shop = s.PlaceReady(30,24,Building.Type.Bowyer);
        s.LinkToCastle(shop);
        s.Advance(240,()=>shop.CanWorkBowyer);
        var archer = s.Castle.Archers.Single();
        for (int i=0; i<6; i++) archer.Fire(s.Map.MoveDownRight(s.Castle.Position),100);
        Assert.AreEqual(0,archer.Ammo);
        shop.SetInitialResourcesInStock(0,1);
        shop.SetInitialResourcesInStock(1,1);
        Assert.IsTrue(s.Castle.TryTrainBow());
        s.Advance(10,()=>shop.BowProduct != 0);
        Assert.AreEqual(2,shop.BowProduct);
        Assert.AreEqual(1u,shop.GetResourceCountInStock(1));
        s.Advance(80,()=>shop.BowCourier?.Position != shop.BowCourier?.Previous);
        Assert.AreEqual(1,s.Castle.ArrowDeliveries);
        Assert.IsTrue(s.Game.DemolishRoad(shop.BowCourier.Position,s.Defender));
        s.Advance(30,()=>shop.BowCourier == null);
        Assert.IsNull(shop.BowCourier);
        Assert.AreEqual(3,shop.ArrowBundles);
        Assert.AreEqual(0,s.Castle.ArrowBundles);
        Assert.AreEqual(0,s.Castle.ArrowDeliveries);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryLegacyBowyerMakesThreeSeparateTripsWithoutSteel()
    {
        var s = new Scenario();
        s.Game.AutoBowRulesV20 = false;
        ArmCastle(s,3);
        var shop = s.PlaceReady(30,24,Building.Type.Bowyer);
        s.LinkToCastle(shop);
        s.Advance(240,()=>shop.CanWorkBowyer);
        shop.SetInitialResourcesInStock(0,1);
        shop.SetInitialResourcesInStock(1,0);
        foreach (var a in s.Castle.Archers)
            for (int i=0;i<6;i++) a.Fire(s.Map.MoveDownRight(s.Castle.Position),100);
        for (int trip=1;trip<=3;trip++)
        {
            s.Advance(120,()=>shop.BowCourier?.Cargo == 2);
            Assert.AreEqual(2,shop.BowCourier?.Cargo);
            Assert.AreEqual(3-trip,shop.ArrowBundles);
            s.Advance(30,()=>shop.BowCourier?.Cargo == 0);
            s.Advance(1);
            Assert.AreEqual(trip,s.Castle.Archers.Count(a=>a.Ammo > 0 || a.ReloadSeconds > 0));
        }
        s.Advance(31);
        Assert.AreEqual(18,s.Castle.Archers.Sum(a=>a.Ammo));
        Assert.AreEqual(0,s.Castle.ArrowBundles);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcherPaceIncludesEveryGradeAndSnowPhase()
    {
        for (int snow = 0; snow <= 2; snow++)
        {
            var s = new Scenario((map, tiles) =>
            {
                uint here = map.Position(42, 42);
                if (snow > 0) tiles[here].TypeDown = Map.Terrain.Snow0;
                if (snow > 1) tiles[map.MoveUp(here)].TypeUp = Map.Terrain.Snow1;
            });
            var bow = new Bowman(s.Game, s.Castle);
            uint from = s.Map.Position(42, 42), to = s.Map.MoveRight(from);
            s.Map.SetHeight(from, 4);
            for (int grade = -4; grade <= 4; grade++)
            for (ushort phase = 0; phase < Serf.SnowPeriod; phase++)
            {
                s.Map.SetHeight(to, (uint)(4 + grade));
                uint start = 65536u - Serf.SnowPeriod + phase;
                bow.Restore(new SaveReaderTextValue($"{to},{from},0,0,{start},0,0,0,6,0,0"));
                s.Game.RulesV49 = false;
                int duration = bow.StepTicks;
                int KnightTicks(int elapsed) =>
                    Serf.SnowWalkTicks(unchecked((ushort)start), unchecked((ushort)(start + elapsed)), snow);
                Assert.AreEqual(Serf.WalkingDuration(grade) - 1, KnightTicks(duration - 1));
                Assert.AreEqual(Serf.WalkingDuration(grade), KnightTicks(duration));
                s.Game.RulesV49 = true;
                Assert.AreEqual((duration * 100 + 106) / 107, bow.StepTicks);
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke"), DataRow(1), DataRow(2), DataRow(10), DataRow(40)]
    public void ArcherKeepsSevenPercentLeadAcrossConsecutiveSteps(int speed)
    {
        var s = new Scenario();
        ArmCastle(s, 1);
        s.Game.SetSpeed((uint)speed);
        var enemy = s.AddTower(46, 24, 2, owner: s.Invader);
        var knight = s.AddAttacker(enemy, s.Map.Position(42, 24), true, s.Defender);
        s.Castle.EscortAttack(knight, 0);
        var bow = s.Castle.Archers.Single();
        Assert.IsTrue(bow.Advance());
        uint start = s.Game.SimulationTicks;
        int knightTicks = 0;
        for (int step = 1; step <= 12; step++)
        {
            uint tile = bow.Position;
            knightTicks += Serf.WalkingDuration((int)s.Map.GetHeight(tile) - (int)s.Map.GetHeight(bow.Previous));
            s.Advance(8, () => bow.Position != tile);
            Assert.AreNotEqual(tile, bow.Position);
            int expected = (knightTicks * 100 + 106) / 107;
            Assert.AreEqual((uint)((expected + speed - 1) / speed * speed), s.Game.SimulationTicks - start, $"step {step}");
            if (step == 1 && speed == 10)
            {
                var loaded = ReloadGame(s.Game);
                var resumed = loaded.GetBuilding(s.Castle.Index).Archers.Single();
                Assert.AreNotEqual((byte)0, bow.StrideCredit);
                Assert.AreEqual(bow.StrideCredit, resumed.StrideCredit);
                Assert.AreEqual(bow.Progress, resumed.Progress);
                loaded.Close();
            }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke"), DataRow(29), DataRow(48), DataRow(49)]
    public void ArcheryPassesCarrierWithoutTakingTheRoadSlot(int rules)
    {
        var s = new Scenario();
        s.Game.ArcherPaceRules = rules >= 30;
        s.Game.RulesV49 = rules >= 49;
        ArmCastle(s,1);
        var post = s.PlaceReady(30,24,Building.Type.Bowyer);
        s.LinkToCastle(post);
        var gate = s.Map.MoveDownRight(s.Castle.Position);
        var carrier = s.Game.CreateSerf();
        carrier.Player = s.Defender.Index;
        carrier.SerfType = Serf.Type.Transporter;
        carrier.Position = gate;
        s.Map.SetSerfIndex(gate,(int)carrier.Index);
        var enemy = s.AddTower(39,24,2,owner:s.Invader);
        var knight = s.AddAttacker(enemy,s.Map.Position(33,24),true,s.Defender);
        s.Castle.EscortAttack(knight,0);
        var bow = s.Castle.Archers.Single();
        Assert.IsTrue(bow.Advance());
        Assert.AreEqual(gate,bow.Position);
        Assert.AreEqual(carrier.Index,s.Map.GetSerfIndex(gate));
        Assert.IsTrue(bow.Advance());
        Assert.AreEqual(gate,bow.Position);
        Assert.AreEqual(rules switch { 29 => 5*Global.TICKS_PER_SEC, 48 => Serf.FlatStepTicks, _ => 240 }, bow.StepTicks);
        // Count four full seconds even when the tower finished between seconds.
        var start = s.Game.SimulationTicks;
        while (s.Game.SimulationTicks - start < 4 * Global.TICKS_PER_SEC) s.Game.Update();
        Assert.AreEqual(gate,bow.Position);
        Assert.IsTrue(bow.Progress is >= .77f and < 1);
        while (s.Game.SimulationTicks - start < 5 * Global.TICKS_PER_SEC) s.Game.Update();
        if (rules == 48)
        {
            Assert.AreEqual(gate,bow.Position);
            s.Advance(1, () => bow.Position != gate);
        }
        Assert.AreNotEqual(gate,bow.Position);
        Assert.AreEqual(carrier.Index,s.Map.GetSerfIndex(gate));

        var lanes = new PassingLanes();
        const uint id = 0x60000001;
        var tile = s.Map.Position(42,42);
        for (uint tick=0;tick<=50;tick++)
        {
            var step=ArcherStride.At(s.Game,s.Map.MoveLeft(tile),tile,tick/50f);
            var feet=step.Feet + new Vector2(16,0);
            lanes.Clear();
            lanes.Add(carrier.Index,0,0,PassingLanes.Stationary,postTile:tile);
            lanes.Add(id,feet.X,feet.Y,4,step.Tangent,destination:tile);
            lanes.Resolve(tick,s.Game);
            Assert.AreEqual(Vector2.Zero,lanes.Offset(carrier.Index));
            Assert.IsTrue((feet+lanes.Offset(id)).Length()>=4.5f,$"tick {tick}");
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryStrideClearsTreeRockAndFoundation()
    {
        var s = new Scenario();
        var tile=s.Map.Position(42,42);
        s.Map.SetObject(tile,Map.Object.Tree0,0);
        for(int tick=0;tick<=50;tick++)
        {
            var step=ArcherStride.At(s.Game,s.Map.MoveLeft(tile),tile,tick/50f);
            Assert.IsTrue(ArcherStride.Clear(s.Game,tile,step.Feet).Length()>=PassingGround.TrunkRadius);
        }
        s.Map.SetObject(tile,Map.Object.None,0);
        s.Map.SetObject(s.Map.MoveRight(tile),Map.Object.Stone0,0);
        var feet=ArcherStride.Clear(s.Game,tile,new Vector2(27,0));
        Assert.IsTrue(Vector2.Distance(feet,new Vector2(32,0))>=9);
        var gate=s.Map.MoveDownRight(s.Castle.Position);
        var ground=new PassingGround(s.Game,gate,default);
        Assert.IsTrue(ground.Allows(ArcherStride.Clear(s.Game,gate,new Vector2(-12,-14))));
    }

    static void ArmCastle(Scenario s, int count)
    {
        var castle = s.Castle;
        var stock = castle.Inventory;
        for (int i = 0; i < 20; i++) stock.PushResource(Resource.Type.Plank);
        for (int i = 0; i < 10; i++) stock.PushResource(Resource.Type.Stone);
        var planks = stock.GetCountOf(Resource.Type.Plank);
        var stones = stock.GetCountOf(Resource.Type.Stone);
        Assert.IsTrue(castle.TryBuildBowTower());
        Assert.AreEqual(planks - 14,stock.GetCountOf(Resource.Type.Plank));
        Assert.AreEqual(stones - 10,stock.GetCountOf(Resource.Type.Stone));
        s.Advance(420, () => castle.BowCapacity != 0);
        for (int i = 0; i < count; i++) Assert.IsTrue(castle.AddArcher());
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryBonusFollowsRankAndOnlineRules()
    {
        var s = new Scenario();
        ArmCastle(s,1);
        var bow = s.Castle.Archers.Single();
        for (int shots = 0; shots <= 24; shots++)
        {
            if (bow.Ammo == 0)
            {
                Assert.IsTrue(s.Castle.ReceiveBowGoods(2));
                s.Advance(35,()=>bow.Ammo == 6);
                Assert.AreEqual(6,bow.Ammo);
            }
            s.Game.RulesV57 = false;
            int rank = shots < 8 ? 0 : shots < 24 ? 1 : 2;
            s.Game.BowRulesV21 = false;
            Assert.AreEqual(10 + 5 * rank,bow.SupportPercent);
            s.Game.BowRulesV21 = true;
            s.Game.RulesV45 = false;
            Assert.AreEqual(40 + 10 * rank,bow.SupportPercent);
            s.Game.RulesV45 = true;
            Assert.AreEqual(45 + 10 * rank,bow.SupportPercent);
            s.Game.RulesV57 = true;
            rank = shots < 4 ? 0 : shots < 12 ? 1 : 2;
            Assert.AreEqual(rank, bow.Rank);
            Assert.AreEqual((uint)(145 + 10 * rank),bow.Fire(s.Map.MoveDownRight(s.Castle.Position),100));
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcherySalvosNeverStackAndReloadSurvivesSave()
    {
        var s = new Scenario();
        ArmCastle(s,2);
        if (Environment.GetEnvironmentVariable("WIMPELTAL_ARCHERY_SAVE") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
        var castle = s.Castle;
        var target = s.Map.MoveDownRight(castle.Position);
        var ally = s.AddAttacker(castle,target,true,s.Defender);
        var enemy = s.AddAttacker(castle,s.Map.Position(29,24),true);
        Assert.AreEqual(100u,s.Game.SupportDuel(enemy,100));
        Assert.AreEqual(145u,s.Game.SupportDuel(ally,100));
        Assert.AreEqual(11,castle.Archers.Sum(a => a.Ammo));
        Assert.AreEqual(145u,s.Game.SupportDuel(ally,100));
        Assert.AreEqual(100u,s.Game.SupportDuel(ally,100));
        var a = castle.Archers[0];
        for (int i=0;i<5;i++) a.Fire(target,100);
        Assert.IsFalse(a.CanShoot(target));
        castle.Inventory.PushResource(Resource.Type.Lumber);
        s.Advance(5);
        Assert.AreEqual(0,a.ReloadSeconds);
        Assert.IsTrue(castle.ReceiveBowGoods(2));
        Assert.IsTrue(castle.ReceiveBowGoods(2));
        s.Advance(11);
        Assert.AreEqual(20,a.ReloadSeconds);
        var game = ReloadGame(s.Game);
        var loaded = game.GetBuilding(castle.Index).Archers[0];
        Assert.AreEqual(20,loaded.ReloadSeconds);
        game.SetSpeed(10);
        uint end = game.GameTime + 20;
        while (game.GameTime < end) game.Update();
        Assert.AreEqual(6,loaded.Ammo);
        Assert.AreEqual(1,game.GetBuilding(castle.Index).ArrowBundles);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryEscortCrossesMeadowReturnsAndCanBeOverrun()
    {
        var s = new Scenario();
        ArmCastle(s,1);
        var castle = s.Castle;
        var enemy = s.AddTower(39,24,2,owner:s.Invader);
        var knight = s.AddAttacker(enemy,s.Map.Position(33,24),true,s.Defender);
        castle.EscortAttack(knight,0);
        var bow = castle.Archers.Single();
        s.Advance(60,()=>s.Map.Distance(bow.Position,knight.Position)==2);
        Assert.AreEqual(2,s.Map.Distance(bow.Position,knight.Position));
        Assert.AreEqual(0,(int)s.Map.Paths(bow.Position));
        // The destination is already in range, but the archer is still walking.
        Assert.IsTrue(bow.Progress < 1);
        Assert.IsFalse(bow.CanShoot(knight.Position));
        Assert.AreEqual(100u, s.Game.SupportDuel(knight, 100));
        Assert.AreEqual(6, bow.Ammo);
        s.Game.RulesV26 = false;
        Assert.IsTrue(bow.CanShoot(knight.Position));
        s.Game.RulesV26 = true;
        s.Advance(10, () => bow.Progress >= 1);
        Assert.IsTrue(bow.CanShoot(knight.Position));
        Assert.IsTrue(castle.TryRecallArchers());
        s.Advance(15);
        Assert.IsTrue(bow.Returning);
        s.Advance(60,()=>bow.Position == castle.Position);
        Assert.IsTrue(bow.Returning);
        Assert.IsFalse(bow.CanShoot(s.Map.MoveDownRight(castle.Position)));
        s.Advance(4);
        Assert.IsTrue(bow.Returning);
        s.Advance(2, () => bow.ReadyToFollow);
        Assert.IsTrue(bow.ReadyToFollow);
        castle.EscortAttack(knight,0);
        s.Advance(60,()=>s.Map.Distance(bow.Position,knight.Position)==2);
        var flank = s.Map.MoveDownRight(bow.Position);
        s.AddAttacker(castle,flank,true);
        Assert.AreEqual(bow.Previous, bow.ExposedAt);
        Assert.AreEqual(2, s.Map.Distance(flank, bow.ExposedAt));
        s.Advance(2);
        Assert.AreEqual(1, castle.ArcherCount, "The flanker cannot kill across two fields.");
        if (Environment.GetEnvironmentVariable("WIMPELTAL_FALL_SAVE") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path, s.Game));
        int falls = 0;
        s.Game.ArcherFell += fallen =>
        {
            Assert.AreSame(bow, fallen);
            ++falls;
        };
        s.Advance(2);
        Assert.AreEqual(1, falls);
        Assert.AreEqual(0,castle.ArcherCount);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryReturningEscortIsStillOutsideWhenTheGalleryBurns()
    {
        var s = new Scenario();
        ArmCastle(s, 1);
        var enemy = s.AddTower(39, 24, 2, owner:s.Invader);
        var knight = s.AddAttacker(enemy, s.Map.Position(33, 24), true, s.Defender);
        var bow = s.Castle.Archers.Single();
        s.Castle.EscortAttack(knight, 0);
        s.Advance(5, () => bow.InField);
        Assert.IsTrue(s.Castle.TryRecallArchers());
        s.Advance(10, () => bow.Position == s.Castle.Position);
        Assert.AreEqual(s.Map.MoveDownRight(s.Castle.Position), bow.ExposedAt);
        Assert.IsFalse(bow.AtHome);
        s.Castle.ReceiveFireArrow(0);
        s.Advance(2);
        Assert.AreEqual(20, s.Castle.BowBurnSeconds);
        Assert.IsFalse(bow.AtHome);
        Assert.AreSame(bow, s.Castle.Archers.Single());
        s.Advance(6, () => bow.AtHome);
        Assert.IsTrue(bow.AtHome);
        Assert.IsFalse(bow.ReadyToFollow);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryEscortShieldsTheFrontButNotTheFlank()
    {
        var s = new Scenario();
        ArmCastle(s,1);
        var enemy = s.AddTower(39,24,2,owner:s.Invader);
        var knight = s.AddAttacker(enemy,s.Map.Position(33,24),true,s.Defender);
        s.Castle.EscortAttack(knight,0);
        var bow = s.Castle.Archers.Single();
        s.Advance(60,()=>s.Map.Distance(bow.Position,knight.Position)==2);
        var middle = DirectionCycleCW.CreateDefault().Select(d=>s.Map.Move(bow.Position,d))
            .First(pos=>s.Map.Distance(pos,knight.Position)==1);
        s.Advance(5, () => bow.ExposedAt == bow.Position);
        s.AddAttacker(s.Castle,middle,true);
        Assert.IsTrue(bow.Advance());
        Assert.IsTrue(bow.Returning);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryFireIsLocalSurvivesReloadAndLeavesARebuildWindow()
    {
        var s = new Scenario();
        ArmCastle(s,1);
        var castle = s.Castle;
        castle.ReceiveFireArrow(8192);
        Assert.IsFalse(castle.FireReady);
        castle.ReceiveFireArrow(0);
        s.Advance(60);
        Assert.AreEqual(100,castle.BowProgress);
        castle.ReceiveFireArrow(8191);
        var game = ReloadGame(s.Game);
        var post = game.GetBuilding(castle.Index);
        game.SetSpeed(10);
        uint end = game.GameTime + 2;
        while (game.GameTime < end) game.Update();
        Assert.IsTrue(post.IsDone && !post.IsBurning && post.Inventory != null);
        Assert.AreEqual(20,post.BowBurnSeconds);
        Assert.AreEqual(0,post.BowCapacity);
        Assert.AreEqual(0,post.ArcherCount);
        Assert.IsFalse(post.TryBuildBowTower());
        game = ReloadGame(game);
        post = game.GetBuilding(castle.Index);
        game.SetSpeed(10);
        end = game.GameTime + 20;
        while (game.GameTime < end) game.Update();
        Assert.AreEqual(0,post.BowBurnSeconds);
        for (int i = 0; i < 10; i++) post.Inventory.PushResource(Resource.Type.Stone);
        for (int i = 0; i < 20; i++) post.Inventory.PushResource(Resource.Type.Plank);
        Assert.IsTrue(post.TryBuildBowTower());
        Assert.AreEqual(0,post.BowCapacity);
        end = game.GameTime + 420;
        while (game.GameTime < end && post.BowCapacity == 0) game.Update();
        Assert.AreEqual(4,post.BowCapacity);
        Assert.AreEqual(0,post.ArcherCount);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, 0)]
    [DataRow(false, 1)]
    public void ArcheryFireCatchesArchersStillWaitingToDepart(bool current, int survivors)
    {
        var s = new Scenario();
        s.Game.BowFireRulesV16 = current;
        ArmCastle(s,3);
        var enemy = s.AddTower(39,24,2,owner:s.Invader);
        var knight = s.AddAttacker(enemy,s.Map.Position(33,24),true,s.Defender);
        s.Castle.ReceiveFireArrow(0);
        s.Advance(1);
        s.Castle.EscortAttack(knight,0);
        Assert.IsTrue(s.Castle.Archers[0].Away);
        Assert.AreEqual(s.Castle.Position,s.Castle.Archers[0].Position);
        s.Advance(1);
        Assert.AreEqual(20,s.Castle.BowBurnSeconds);
        Assert.AreEqual(survivors,s.Castle.ArcherCount);
        Assert.IsFalse(s.Castle.IsBurning);
        Assert.AreEqual(survivors,ReloadGame(s.Game).GetBuilding(s.Castle.Index).ArcherCount);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryFieldEscortSurvivesHomeFireAndWaitsForRebuild()
    {
        var s = new Scenario();
        ArmCastle(s,2);
        var enemy = s.AddTower(39,24,2,owner:s.Invader);
        var knight = s.AddAttacker(enemy,s.Map.Position(33,24),true,s.Defender);
        s.Castle.EscortAttack(knight,0);
        s.Advance(12);
        var escort = s.Castle.Archers[0];
        Assert.IsTrue(escort.Away);
        s.Castle.ReceiveFireArrow(0);
        s.Advance(2);
        Assert.IsTrue(escort.Returning);
        Assert.AreEqual(1,s.Castle.ArcherCount);
        var game = ReloadGame(s.Game);
        var post = game.GetBuilding(s.Castle.Index);
        game.SetSpeed(10);
        uint end = game.GameTime + 30;
        while (game.GameTime < end) game.Update();
        Assert.IsFalse(post.Archers.Single().Away);
        Assert.IsFalse(post.Archers.Single().CanShoot(s.Map.MoveDownRight(post.Position)));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryOrdersAreBoundToSeatPositionAndRules()
    {
        const string seed = "8667715887436237";
        var host = OnlineMatch.Create(0,seed,null,null,supplies:[30,30],skills:[],ruleset:15);
        var guest = OnlineMatch.Create(1,seed,null,null,supplies:[30,30],skills:[],ruleset:15);
        var old = OnlineMatch.Create(0,seed,null,null,ruleset:14);
        try
        {
            foreach (var match in new[] {host,guest,old})
            {
                for (int seat=0; seat<2; seat++) Assert.IsTrue(match.Apply(seat,[1,match.Sites[seat]]));
                match.Advance(3600);
                var castle = match.Game.GetBuildingAtPosition(match.Sites[0]);
                uint[] build = [29,castle.Index,castle.Position,0];
                Assert.IsFalse(match.Apply(1,build));
                Assert.IsFalse(match.Apply(0,[29,castle.Index,castle.Position+1,0]));
                Assert.AreEqual(match != old,match.Apply(0,build));
                Assert.IsFalse(match.Apply(0,build));
                if (match == old) continue;
                match.Advance(9000);
                Assert.AreEqual(3,castle.BowCapacity);
                Assert.IsTrue(match.Apply(0,[29,castle.Index,castle.Position,1]));
                Assert.IsTrue(castle.ReceiveBowGoods(1));
                Assert.IsTrue(castle.ReceiveBowGoods(2));
                match.Advance(4000);
                Assert.AreEqual(1,castle.ArcherCount);
            }
            Assert.AreEqual(host.Checksum(),guest.Checksum());
        }
        finally { host.Game.Close(); guest.Game.Close(); old.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void ArcheryCaptureRetainsOnlyAnIntactEmptyGallery(bool burns)
    {
        var s = new Scenario();
        var tower = s.AddTower(30,24,2);
        s.LinkToCastle(tower);
        s.Castle.Inventory.PushResource(Resource.Type.Stone);
        s.Castle.Inventory.PushResource(Resource.Type.Stone);
        for (int i = 0; i < 8; i++) s.Castle.Inventory.PushResource(Resource.Type.Plank);
        Assert.IsTrue(tower.TryBuildBowTower());
        s.Advance(900,()=>tower.BowCapacity > 0);
        Assert.IsTrue(tower.AddArcher(),DescribeSite(s.Game,tower) + $" fehlend {tower.MissingBowPlanks}/{tower.MissingBowStones}");
        tower.ReceiveFireArrow(burns ? (ushort)0 : ushort.MaxValue);
        s.Advance(2);
        s.Game.OccupyEnemyBuilding(tower,s.Invader.Index);
        Assert.AreEqual(s.Invader.Index,tower.Player);
        Assert.IsTrue(tower.IsDone && !tower.IsBurning);
        Assert.AreEqual(0,tower.ArcherCount);
        Assert.AreEqual(burns ? 0 : 1,tower.BowCapacity);
        Assert.AreEqual(burns ? 20 : 0,tower.BowBurnSeconds);
        s.Game.OccupyEnemyBuilding(tower,s.Defender.Index);
        Assert.AreEqual(s.Defender.Index,tower.Player);
        Assert.AreEqual(burns ? 0 : 1,tower.BowCapacity);
        Assert.AreEqual(0,tower.ArcherCount);
    }

    static Building PrepareArcherAssault(Scenario s, BowKit kit = default)
    {
        var source = s.AddTower(32,24,1);
        s.LinkToCastle(source);
        s.Castle.Inventory.PushResource(Resource.Type.Stone);
        s.Castle.Inventory.PushResource(Resource.Type.Stone);
        for (int j = 0; j < 8; j++) s.Castle.Inventory.PushResource(Resource.Type.Plank);
        Assert.IsTrue(source.TryBuildBowTower());
        s.Advance(900,()=>source.BowCapacity > 0);
        Assert.IsTrue(source.AddArcher(),DescribeSite(s.Game,source) + $" fehlend {source.MissingBowPlanks}/{source.MissingBowStones}");
        source.Player = s.Invader.Index;
        Assert.AreEqual(1,source.BowCapacity);
        Assert.AreEqual(0,source.ArcherCount);
        Assert.IsTrue(source.AddArcher(kit),DescribeSite(s.Game,source) + $" fehlend {source.MissingBowPlanks}/{source.MissingBowStones}");
        source.ThreatLevel = Building.Front;
        return source;
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, 3, 1)]
    [DataRow(true, 11, 2)]
    [DataRow(false, 3, 1)]
    [DataRow(false, 11, 2)]
    public void LastArrowPromotesArcherAcrossSaveAndReturn(bool escort, int experience, int rank)
    {
        var s = new Scenario();
        ArmCastle(s, 0);
        var kit = new BowKit((uint)experience, 5);
        var post = escort ? PrepareArcherAssault(s, kit) : s.Castle;
        if (!escort) Assert.IsTrue(post.AddArcher(kit));
        var bow = post.Archers.Single();
        s.AddCastleGarrison(1);
        var attack = s.AddAttacker(s.Castle, s.Map.Position(escort ? 31u : 26u, 25));
        if (escort) post.EscortAttack(attack, 0);
        s.Advance(180, () => bow.PendingSalvo);
        Assert.IsTrue(bow.PendingSalvo);
        Assert.AreEqual(kit with { Spent = 6 }, bow.Kit);
        Assert.AreEqual(rank - 1, bow.Rank);

        // Save between release and impact, with the escort already recalled.
        var resumed = ReloadGame(s.Game);
        s.Game.Close();
        var guard = resumed.GetBuilding(post.Index).Archers.Single();
        resumed.SetSpeed(10);
        uint end = resumed.GameTime + 180;
        while (resumed.GameTime < end && (guard.PendingSalvo || !guard.AtHome)) resumed.Update();
        Assert.IsFalse(guard.PendingSalvo);
        Assert.IsTrue(guard.AtHome);
        Assert.AreEqual((uint)experience + 1, guard.Kit.Experience);
        Assert.AreEqual(rank, guard.Rank);
        var saved = ReloadGame(resumed);
        resumed.Close();
        var home = saved.GetBuilding(post.Index);
        Assert.AreEqual(guard.Kit, home.Archers.Single().Kit);
        int[] counts = new int[3];
        home.CountArchersHere(counts);
        Assert.AreEqual(1, counts[rank]);
        saved.Close();
    }

    [TestMethod]
    public void RecalledArcherCannotReleaseDuringDuel()
    {
        var s = new Scenario();
        ArmCastle(s, 0);
        var source = PrepareArcherAssault(s);
        var bow = source.Archers[0];
        s.AddCastleGarrison(1);
        var assault = s.AddAttacker(s.Castle, s.Map.Position(31,25), owner:s.Invader);
        source.EscortAttack(assault, 0);
        s.Advance(180, () => bow.Drawing);
        Assert.IsTrue(bow.Drawing);
        Assert.AreEqual(6, bow.Ammo);
        bow.Recall();
        s.Game.RulesV39 = false; // Since rule 39 he helps on his way home as well.
        s.Advance(3);
        Assert.IsFalse(bow.Drawing);
        Assert.AreEqual(6, bow.Ammo);
        Assert.AreEqual(int.MaxValue, bow.ShotAge);
    }

    // An archer who only passes by a duel stops and shoots for the knight on his side.
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void WanderingArcherHelpsInADuelOnHisWay(bool rules, bool returning)
    {
        int late = 0;
        for (uint place = 37; place < 127; place += 2)
        {
            // Keep the original leader and duel timing for the rule 39 comparison.
            var s = new Scenario(legacyStart: true);
            s.Game.RulesV39 = rules;
            ArmCastle(s, 0);
            var source = PrepareArcherAssault(s);
            var bow = source.Archers[0];
            s.AddCastleGarrison(1);
            var flag = s.Map.MoveDownRight(s.Castle.Position);
            // His own leader waits some fields away from the duel to come.
            var leader = s.AddAttacker(s.Castle, s.Map.PositionAddSpirally(flag, place), true, s.Invader);
            source.EscortAttack(leader, 0);
            s.Advance(90, () => bow.InField && bow.Progress >= 1 && s.Map.Distance(bow.Position, leader.Position) == 2);
            if (source.ArcherCount == 0 || !bow.InField || s.Map.Distance(bow.Position, flag) is < 4 or > 5) { s.Game.Close(); continue; }
            var duelist = s.AddAttacker(s.Castle, s.Map.Position(31,25), owner:s.Invader);
            // The guard is on his way out, so the leader comes too late for this duel.
            s.Advance(60, () => duelist.SerfState != Serf.State.KnightFreeWalking);
            if (!returning) typeof(Serf).GetProperty(nameof(Serf.Counter)).SetValue(leader, 0);
            s.Advance(60, () => duelist.DuelRunning);
            // His leader took the duel himself, or the archer already stood there.
            if (!duelist.DuelRunning || bow.Ammo < 6) { s.Game.Close(); continue; }
            if (returning) bow.Recall();
            s.Advance(30, () => bow.Drawing || !duelist.DuelRunning);
            if (bow.Drawing && duelist.DuelRunning)
            {
                late++;
                Assert.AreEqual(duelist.Position, bow.Target);
                Assert.IsTrue(s.Map.Distance(bow.Position, bow.Target) is 2 or 3);
                var game = ReloadGame(s.Game);
                var copy = game.GetBuilding(source.Index).Archers[0];
                game.SetSpeed(1);
                for (int tick = 0; tick < 25 && copy.Ammo == 6; tick++) game.Update();
                Assert.AreEqual(5, copy.Ammo);
                game.Close();
                uint stand = bow.Position;
                s.Advance(2, () => bow.Ammo < 6);
                Assert.AreEqual(5, bow.Ammo);
                Assert.IsFalse(duelist.CanSupport(s.Invader.Index, out bool attacking));
                Assert.IsTrue(attacking);
                s.Advance(3);
                Assert.AreEqual(5, bow.Ammo);
                if (source.ArcherCount != 0)
                {
                    // In the final exchange no new helper may join, but a
                    // committed archer still accompanies his knight to the end.
                    if (duelist.DuelRunning || bow.DuelVolley && duelist.InLastExchange)
                        Assert.AreEqual(stand, bow.Position, "He stands while supporting the live duel.");
                    else
                    {
                        // Late support now needs time for only one hit. Once
                        // the duel ends, a returner must not shoot at empty ground.
                        Assert.IsFalse(bow.PendingSalvo);
                        Assert.AreEqual(int.MaxValue, bow.VisualShotAge);
                        Assert.AreEqual(1u, bow.State[7]);
                    }
                }
                // Afterwards he goes his way again.
                s.Advance(60, () => source.ArcherCount == 0 || bow.Position != stand);
                Assert.IsTrue(source.ArcherCount == 0 || bow.Position != stand ||
                    // unless his own leader fights within reach by now.
                    leader.SerfState == Serf.State.KnightAttacking);
            }
            s.Game.Close();
        }
        Console.WriteLine($"rules {rules}, returning {returning}: {late} late salvos");
        Assert.AreEqual(rules, late > 0);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void TowerResumesSupportWhenReadyDuringDuel(bool current, bool modernDispatch)
    {
        // The rule 41 fixture starts the second duel inside the first cooldown.
        var s = new Scenario(legacyStart: true);
        s.Game.RulesV41 = current;
        s.Game.RulesV47 = modernDispatch;
        var tower = s.AddTower(30, 24, 2);
        s.LinkToCastle(tower);
        s.Castle.Inventory.SetCountOf(Resource.Type.Stone, 8);
        s.Castle.Inventory.SetCountOf(Resource.Type.Plank, 12);
        Assert.IsTrue(tower.TryBuildBowTower());
        s.Advance(900, () => tower.BowCapacity > 0);
        Assert.IsTrue(tower.AddArcher());
        var bow = tower.Archers.Single();
        var flag = s.Map.MoveDownRight(tower.Position);
        Assert.IsTrue(bow.CanShoot(s.Map.MoveRight(flag)));
        var enemy = s.AddTower(36, 24, 1, owner: s.Invader);
        // The approach takes another eight seconds. Count from the shot
        // itself, independent of the second in which construction finished.
        bow.Fire(flag, 100);
        s.Advance(6, () => bow.ShotAge >= 5 * Global.TICKS_PER_SEC);
        Assert.AreEqual(5 * Global.TICKS_PER_SEC, bow.ShotAge);
        var nearby = s.Map.MoveRight(flag);
        s.AddAttacker(enemy, nearby, owner: s.Defender);
        var opponent = s.AddAttacker(tower, s.Map.MoveUp(nearby));
        s.Advance(60, () => opponent.DuelRunning);
        Assert.IsTrue(opponent.DuelRunning);
        Assert.AreEqual(2, s.Map.Distance(tower.Position, opponent.Position));
        Assert.AreEqual(5, bow.Ammo);
        Assert.IsTrue(bow.ShotAge < 15 * Global.TICKS_PER_SEC);
        Assert.IsFalse(bow.CanShoot(opponent.Position));
        s.Advance(20, () => !opponent.DuelRunning || bow.Drawing);
        if (!current)
        {
            Assert.IsFalse(bow.Drawing);
            Assert.AreEqual(5, bow.Ammo);
            s.Game.Close();
            return;
        }
        Assert.IsTrue(bow.Drawing, $"No support, shot age {bow.ShotAge}, ammo {bow.Ammo}");
        Assert.IsTrue(bow.ShotAge >= 15 * Global.TICKS_PER_SEC);
        Assert.AreEqual(opponent.Position, bow.Target);
        Assert.AreEqual(opponent.ImpactFor(false), bow.ImpactX);
        var saved = ReloadGame(s.Game);
        var copy = saved.GetBuilding(tower.Index).Archers.Single();
        Assert.IsTrue(copy.Drawing);
        saved.SetSpeed(1);
        for (int tick = 0; tick < 25 && copy.Ammo == 5; tick++) saved.Update();
        Assert.AreEqual(4, copy.Ammo);
        saved.Close();
        s.Advance(2, () => bow.Ammo < 5);
        Assert.AreEqual(4, bow.Ammo);
        Assert.IsFalse(opponent.CanSupport(s.Defender.Index, out _));
        s.Advance(20, () => !opponent.DuelRunning);
        Assert.AreEqual(4, bow.Ammo);
        s.Game.Close();
    }

    // A salvo in the middle of a duel is worth as much as one at its start.
    [TestMethod]
    [DataRow(40)]
    [DataRow(45)]
    public void LateSalvoAddsTheSameChance(int bonus)
    {
        int plain = 0, early = 0, late = 0, lateDefense = 0;
        const int runs = 20000;
        var s = new Scenario();
        var guard = s.AddCastleGarrison(1)[0];
        var attacker = s.AddAttacker(s.Castle, s.Map.Position(31,25), owner:s.Invader);
        s.Advance(120, () => attacker.DuelRunning);
        Assert.IsTrue(attacker.DuelRunning);
        var (attack, defense) = attacker.WeightsForTest(guard);
        for (int i = 0; i < runs; i++)
        {
            bool won = Serf.AttackerWins(attack, defense, s.Game.RandomInt());
            if (won) plain++;
            if (Serf.AttackerWins(Bowman.SupportedWeight(attack, bonus), defense, s.Game.RandomInt())) early++;
            if (attacker.LateSalvoForTest(won, true, bonus)) late++;
            if (!attacker.LateSalvoForTest(won, false, bonus)) lateDefense++;
        }
        Console.WriteLine($"plain {plain}, early {early}, late {late}, defense {runs - plain} to {lateDefense}");
        double factor = 1 + bonus / 100.0;
        double p = attack * factor / (attack * factor + defense), q = defense * factor / (defense * factor + attack);
        Console.WriteLine($"expected {p * runs:f0} and {q * runs:f0}");
        Assert.AreEqual(p * runs, early, runs * .015);
        Assert.AreEqual(p * runs, late, runs * .015);
        Assert.AreEqual(q * runs, lateDefense, runs * .015);
        Assert.IsTrue(late > plain && lateDefense > runs - plain);
        s.Game.Close();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SupportArrowAimsAtEnemyDuringDuel(bool fromGallery)
    {
        var s = new Scenario();
        ArmCastle(s, fromGallery ? 1 : 0);
        var source = fromGallery ? s.Castle : PrepareArcherAssault(s);
        var bow = source.Archers[0];
        s.AddCastleGarrison(1);
        // Start inside the approach window so the gallery's first shot
        // belongs to the duel. Marching shots have their own save tests.
        var start = fromGallery ? s.Map.Position(26, 25) : s.Map.Position(31, 25);
        var assault = s.AddAttacker(s.Castle, start, owner:s.Invader);
        if (!fromGallery) source.EscortAttack(assault, 0);
        bool drew = false;
        string preview = Environment.GetEnvironmentVariable("WIMPELTAL_DUEL_PREVIEW");
        s.Advance(180, () =>
        {
            if (preview != null && assault.SerfState is Serf.State.KnightPrepareAttacking or Serf.State.KnightPrepareAttackingFree)
            {
                Assert.IsTrue(GameStore.Instance.Save(preview + (fromGallery ? "-gallery.save" : "-field.save"), s.Game));
                preview = null;
            }
            if (bow.Drawing && !drew)
            {
                drew = true;
                Assert.AreEqual(6, bow.Ammo);
                Assert.IsTrue(bow.VisualShotAge < Bowman.ReleaseTick);
                var duringDraw = ReloadGame(s.Game);
                try
                {
                    var copy = duringDraw.GetBuilding(source.Index).Archers[0];
                    Assert.IsTrue(copy.Drawing);
                    Assert.AreEqual(6, copy.Ammo);
                    duringDraw.SetSpeed(1);
                    for (int tick = 0; tick < 25 && copy.Ammo == 6; ++tick) duringDraw.Update();
                    Assert.AreEqual(5, copy.Ammo);
                    Assert.IsTrue(copy.ShotAge >= Bowman.ReleaseTick);
                }
                finally { duringDraw.Close(); }
            }
            return bow.ShotAge < 50;
        });
        Assert.IsTrue(drew);
        Assert.IsTrue(bow.ShotAge >= Bowman.ReleaseTick && bow.ShotAge < 50);
        Assert.IsFalse(bow.FireArrow);
        var unit = s.Game.GetPlayerSerfs(fromGallery ? s.Invader : s.Defender).Single(k =>
            k.Position == bow.Target && k.SerfState is Serf.State.KnightAttackingFree or Serf.State.KnightDefendingFree
                or Serf.State.KnightAttacking or Serf.State.KnightDefending);
        bool field = unit.SerfState is Serf.State.KnightAttackingFree or Serf.State.KnightDefendingFree;
        bool defending = unit.SerfState is Serf.State.KnightDefending or Serf.State.KnightDefendingFree;
        int centre = field ? RoadCurve.AtTile(s.Game, unit.Position) : 0;
        int side = defending != DuelPose.AttackerRight(unit) ? DuelPose.Stance : -DuelPose.Stance;
        Assert.AreEqual(centre + side, bow.ImpactX);
        Assert.AreEqual(bow.ImpactX, ReloadGame(s.Game).GetBuilding(source.Index).Archers[0].ImpactX);
        if (Environment.GetEnvironmentVariable("WIMPELTAL_SHOT_SCENE") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path + (fromGallery ? "-normal.save" : "-field.save"), s.Game));

        var duelist = s.Game.GetSerf((uint)bow.SalvoPair);
        var attacking = duelist.Player == source.Player;
        var duel = duelist.LiveExchange;
        uint before = attacking ? duel.AttackWeight : duel.DefenseWeight;
        Assert.AreNotEqual(0u, before);
        s.Game.SetSpeed(1);
        while (bow.ShotAge < Bowman.FirstImpact - 1) s.Game.Update();
        Assert.AreEqual(Bowman.FirstImpact - 1, bow.ShotAge);
        Assert.AreEqual(before, attacking ? duel.AttackWeight : duel.DefenseWeight);
        Assert.IsTrue(duelist.HasReservedSalvo(source.Player));
        Assert.AreEqual(0u, bow.State[7]);
        var miss = ReloadGame(s.Game);
        try
        {
            var moved = miss.GetBuilding(source.Index).Archers[0];
            typeof(Bowman).GetProperty(nameof(Bowman.Position),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(moved, miss.Map.PositionAdd(moved.Position, 8, 0));
            miss.SetSpeed(1);
            miss.Update();
            Assert.IsFalse(moved.PendingSalvo);
            Assert.AreEqual(0u, moved.State[7]);
            var unaided = miss.GetSerf(duelist.Index).LiveExchange;
            Assert.AreEqual(before, attacking ? unaided.AttackWeight : unaided.DefenseWeight);
        }
        finally { miss.Close(); }
        s.Game.Update();
        Assert.AreEqual(Bowman.FirstImpact, bow.ShotAge);
        Assert.IsFalse(duelist.HasReservedSalvo(source.Player));
        uint supported = Bowman.SupportedWeight(before, 45);
        Assert.AreEqual(supported, attacking ? duel.AttackWeight : duel.DefenseWeight);
        Assert.AreEqual(1u, bow.State[7]);
        // Save during the pause. Both the escort and the gallery must
        // keep aiming at the original side without spending another arrow.
        s.Advance(4, () => bow.ShotAge >= 90);
        var restored = ReloadGame(s.Game).GetBuilding(source.Index).Archers[0];
        Assert.AreEqual(centre + side, restored.ImpactX);
        static void ReachDraw(Game game, Bowman archer)
        {
            game.SetSpeed(1);
            for (int i = 0; i < 1000 && archer.VisualShotAge != Bowman.ReleaseTick; ++i)
                game.Update();
            Assert.AreEqual(Bowman.ReleaseTick, archer.VisualShotAge);
        }
        ReachDraw(s.Game, bow);
        int middle = bow.ShotAge;
        Assert.IsTrue(middle > Bowman.SecondDraw);
        Assert.AreEqual(5, bow.Ammo);
        Assert.IsFalse(bow.CanShoot(bow.Target));
        s.Advance(3, () => bow.VisualShotAge > Bowman.ShotEnd);
        Assert.IsTrue(bow.VisualShotAge > Bowman.ShotEnd);
        using var saved = new MemoryStream();
        GameSave.Write(saved, s.Game);
        saved.Position = 0;
        var copyGame = HeadlessGame.Load(saved);
        var third = copyGame.GetBuilding(source.Index).Archers[0];
        ReachDraw(copyGame, third);
        int last = third.ShotAge;
        Assert.IsTrue(last > middle + Bowman.ShotEnd);
        Assert.IsTrue(last > Bowman.SalvoEnd);
        Assert.AreEqual(bow.ImpactX, third.ImpactX);
        Assert.AreEqual(5, third.Ammo);
        // Losing sight after the first impact cancels only the remaining
        // shots. Support and experience survive the save exactly once.
        var interrupted = copyGame.GetSerf((uint)third.SalvoPair).LiveExchange;
        var weights = (interrupted.AttackWeight, interrupted.DefenseWeight);
        typeof(Bowman).GetProperty(nameof(Bowman.Position),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SetValue(third, copyGame.Map.PositionAdd(third.Position, 8, 0));
        for (int tick = 0; tick < 40; ++tick) copyGame.Update();
        Assert.IsFalse(third.PendingSalvo);
        Assert.AreEqual(int.MaxValue, third.VisualShotAge);
        Assert.AreEqual(1u, third.State[7]);
        Assert.AreEqual(supported, attacking ? interrupted.AttackWeight : interrupted.DefenseWeight);
        Assert.AreEqual(5, third.Ammo);
        Assert.AreEqual(weights, (interrupted.AttackWeight, interrupted.DefenseWeight));
        copyGame.Close();
        ReachDraw(s.Game, bow);
        Assert.AreEqual(last, bow.ShotAge);
        Assert.IsTrue(duelist.InLastExchange);
        Assert.IsTrue(bow.PendingSalvo);
        Assert.AreEqual(1u, bow.State[7]);
        Assert.IsFalse(duelist.HasReservedSalvo(source.Player));
        s.Game.SetSpeed(1);
        for (int i = Bowman.ReleaseTick; i < Bowman.FirstImpact; ++i) s.Game.Update();
        Assert.AreEqual(Bowman.FirstImpact, bow.VisualShotAge);
        Assert.AreEqual(27, duelist.Counter);
        Assert.AreEqual(supported, attacking ? duel.AttackWeight : duel.DefenseWeight);
        Assert.AreEqual(Bowman.SupportedWeight(before, 45), attacking ? duel.AttackWeight : duel.DefenseWeight);
        Assert.AreEqual(1u, bow.State[7]);
        s.Advance(2, () => !bow.PendingSalvo);
        Assert.IsFalse(bow.PendingSalvo);
        Assert.IsTrue(bow.VisualShotAge > Bowman.ShotEnd);
        Assert.AreEqual(5, bow.Ammo);
    }

    [TestMethod]
    public void ArcheryAttackBalanceScenes()
    {
        int runs = int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_BOW_RUNS"),out int n) ? n : 3;
        foreach (int support in new[]{0,1,2})
        {
            int wins = 0, shots = 0;
            for (int i = 0; i < runs; i++)
            {
                var s = new Scenario();
                ArmCastle(s,0);
                var source = PrepareArcherAssault(s);
                var bow = source.Archers[0];
                var guards = s.AddCastleGarrison(1);
                foreach (var guard in guards) guard.SerfType = Serf.Type.Knight0;
                for (int j=0;j<i*13;j++) s.Game.RandomInt();
                var attack = s.AddAttacker(s.Castle,s.Map.Position(31,25),owner:s.Invader);
                if (i % 2 == 1) attack.SerfType = Serf.Type.Knight1;
                s.Game.BowRulesV21 = support == 2;
                if (support != 0) source.EscortAttack(attack,0);
                s.Advance(180,()=>!attack.IsKnight || guards.Any(k=>!k.IsKnight));
                Assert.IsTrue(!attack.IsKnight || guards.Any(k=>!k.IsKnight));
                if (guards.Any(k=>!k.IsKnight)) wins++;
                shots += 6 - bow.Ammo;
            }
            Console.WriteLine($"Attack support {support}, won {wins}/{runs}, salvos {shots}");
            Assert.AreEqual(support == 0 ? 0 : runs,shots);
        }
    }

    [TestMethod]
    public void ArcheryFireExchangeScenes()
    {
        int runs = int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_BOW_RUNS"),out int n) ? n : 3;
        int exchanged = 0, burned = 0;
        for (int i = 0; i < runs; i++)
        {
            var s = new Scenario();
            ArmCastle(s,1);
            var source = PrepareArcherAssault(s);
            var bow = source.Archers[0];
            var defense = s.Castle.Archers[0];
            for (int j=0;j<i*13;j++) s.Game.RandomInt();
            var attack = s.AddAttacker(s.Castle,s.Map.Position(31,25),owner:s.Invader);
            source.EscortAttack(attack,0);
            s.Advance(160,()=>defense.ShotAge < 50 || !attack.IsKnight);
            uint beforeImpact = defense.Kit.Experience;
            if (defense.FireArrow && bow.FireArrow) exchanged++;
            Assert.IsTrue(bow.FireArrow && defense.FireArrow,
                $"attacker {attack.SerfState} at {attack.Position}, bow {bow.Position} away {bow.Away}, defender ammo {defense.Ammo}, target {defense.Target}");
            Assert.AreEqual(s.Castle.Position,bow.Target);
            if (i == 0 && Environment.GetEnvironmentVariable("WIMPELTAL_SHOT_SCENE") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path + "-fire.save", s.Game));
            Assert.AreEqual(5,defense.Ammo);
            Assert.AreEqual(5,bow.Ammo);
            s.Advance(2);
            Assert.IsTrue(s.Castle.FireReady);
            Assert.AreEqual(0, s.Castle.BowBurnSeconds);
            Assert.IsFalse(s.Castle.IsBurning);
            foreach (int draw in new[] { Bowman.SecondDraw, Bowman.ThirdDraw })
            {
                s.Advance(4, () => bow.ShotAge >= draw + Bowman.ReleaseTick);
                Assert.AreEqual(bow.ShotAge - draw, bow.VisualShotAge);
                Assert.AreEqual(bow.VisualShotAge, defense.VisualShotAge);
                Assert.AreEqual(5, defense.Ammo);
                Assert.IsTrue(s.Castle.FireReady);
            }
            s.Advance(2, () => bow.ShotAge >= Bowman.ThirdImpact);
            Assert.IsTrue(bow.ShotAge >= Bowman.ThirdImpact);
            Assert.IsFalse(bow.PendingSalvo);
            Assert.IsFalse(defense.PendingSalvo);
            Assert.AreEqual(beforeImpact + 1, defense.Kit.Experience);
            bool ignited = !s.Castle.FireReady;
            s.Advance(3, () => s.Castle.BowBurnSeconds > 0 || bow.Drawing);
            Assert.AreEqual(ignited, s.Castle.BowBurnSeconds > 0);
            if (s.Castle.BowBurnSeconds > 0) burned++;
            Assert.AreEqual(5, bow.Ammo);
            s.Game.Close();
        }
        Console.WriteLine($"Fire exchanges {exchanged}/{runs}, towers burned {burned}");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ArcheryEscortStaysWithItsOwnAttackAfterCasualty(bool current)
    {
        var s = new Scenario();
        s.Game.RulesV56 = current;
        var (source, target) = Sortie(s);
        s.Defender.SetKnightOccupations(0x40, 0x40, 0x40);
        var bow = source.Archers.Single();
        s.Defender.StartAttack();
        uint id = bow.State[6];
        var first = s.Game.GetSerf(id);
        var second = s.Game.Serfs.Single(k => k.Index != id && k.BowAssaultTarget == target);
        Assert.AreEqual(first.AssaultOrder, second.AssaultOrder);
        Assert.AreEqual(current, first.AssaultOrder != 0);
        Assert.IsTrue(s.Defender.PrepareAttack(target.Position, 1));
        Assert.AreEqual(1, s.Defender.TotalKnightsAttacking);
        s.Defender.StartAttack();
        var separate = s.Game.Serfs.Single(k => k != first && k != second && k.BowAssaultTarget == target);
        if (current) Assert.AreNotEqual(first.AssaultOrder, separate.AssaultOrder);
        s.Advance(60, () => bow.InField);
        Assert.IsTrue(bow.InField);
        var game = ReloadGame(s.Game);
        game.RulesV56 = current;
        var restored = game.GetBuilding(source.Index).Archers.Single();
        Assert.AreEqual(first.AssaultOrder, game.GetSerf(id).AssaultOrder);
        game.GetSerf(id).SerfType = Serf.Type.Dead;
        Assert.IsTrue(restored.Advance());
        Assert.AreEqual(current ? second.Index : 0u, restored.State[6]);
        game.GetSerf(second.Index).SerfType = Serf.Type.Dead;
        Assert.IsTrue(restored.Advance());
        Assert.IsTrue(restored.Returning, "Do not join another order to the same target.");
        game.Close();
        Assert.IsTrue(source.TryRecallArchers());
        first.SerfType = Serf.Type.Dead;
        Assert.IsTrue(bow.Advance());
        Assert.IsTrue(bow.Returning, "A manual recall takes priority over another escort.");
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcherSupportsSecondDuelAfterLosingFirstKnight()
    {
        var s = new Scenario();
        var (source, target) = Sortie(s);
        s.Game.GetSerf(target.FirstKnight).SerfType = Serf.Type.Knight4;
        // Choose a duel where the first escort loses after a supportive salvo.
        var battleSeed = new global::Wimpeltal.Random(Scenario.Seed);
        for (int i = 0; i < battleSeed.State.Length; ++i)
            s.Game.GetRandom().State[i] = battleSeed.State[i];
        var bow = source.Archers.Single();
        s.Defender.StartAttack();
        var first = s.Game.GetSerf(bow.State[6]);
        var second = s.Game.Serfs.Single(k => k != first && k.BowAssaultTarget == target);
        if (Environment.GetEnvironmentVariable("WIMPELTAL_SORTIE") is { } file)
            Assert.IsTrue(GameStore.Instance.Save(file, s.Game));
        s.Advance(180, () => first.SerfType == Serf.Type.Dead);
        Assert.AreEqual(Serf.Type.Dead, first.SerfType, $"first {first.SerfState}, second {second.SerfState}, ammo {bow.Ammo}");
        Assert.AreEqual(5, bow.Ammo);
        s.Advance(2, () => bow.State[6] == second.Index);
        Assert.AreEqual(second.Index, bow.State[6]);
        s.Advance(120, () => bow.Ammo == 4);
        Assert.AreEqual(4, bow.Ammo, $"second {second.SerfState}, age {bow.ShotAge}, distance {s.Map.Distance(second.Position,bow.Position)}");
        s.Advance(120, () => bow.AtHome);
        Assert.IsTrue(bow.AtHome);
        s.Game.Close();
    }

    static (Building source, Building target) Sortie(Scenario s)
    {
        var source = s.AddTower(30,24,6);
        s.LinkToCastle(source);
        for (int i = 0; i < 8; i++) s.Castle.Inventory.PushResource(Resource.Type.Plank);
        s.Castle.Inventory.PushResource(Resource.Type.Stone);
        s.Castle.Inventory.PushResource(Resource.Type.Stone);
        Assert.IsTrue(source.TryBuildBowTower());
        s.Advance(900,()=>source.BowCapacity > 0);
        Assert.IsTrue(source.AddArcher(),DescribeSite(s.Game,source) + $" fehlend {source.MissingBowPlanks}/{source.MissingBowStones}");
        var target = s.AddTower(37,24,1,Building.Type.Hut,s.Invader);
        s.Map.SetOwner(source.Position,s.Defender.Index);
        s.Map.SetOwner(target.Position,s.Invader.Index);
        target.ThreatLevel = Building.Front;
        Assert.IsTrue(s.Defender.PrepareAttack(target.Position,2));
        return (source, target);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(3, -1, 1)]
    [DataRow(4, -1, 2)]
    [DataRow(3, 0, 0)]
    [DataRow(3, 1, 1)]
    [DataRow(3, 2, 2)]
    public void EscortPlanRoundsOnceAcrossPostsAndRespectsChoices(int knights, int manual, int expected)
    {
        var s = new Scenario();
        var rear = s.AddTower(28,24,6);
        var front = s.AddTower(32,24,3);
        s.LinkToCastle(rear);
        s.LinkBuildings(rear, front);
        s.Castle.Inventory.SetCountOf(Resource.Type.Plank, 20);
        s.Castle.Inventory.SetCountOf(Resource.Type.Stone, 8);
        foreach (var post in new[] { rear, front })
        {
            Assert.IsTrue(post.TryBuildBowTower());
            s.Advance(900, () => post.BowCapacity > 0);
            Assert.IsTrue(post.AddArcher());
        }
        var target = s.AddTower(39,24,1,Building.Type.Hut,s.Invader);
        s.Map.SetOwner(rear.Position,s.Defender.Index);
        s.Map.SetOwner(front.Position,s.Defender.Index);
        s.Map.SetOwner(target.Position,s.Invader.Index);
        target.ThreatLevel = Building.Front;
        var player = s.Defender;
        player.SetKnightOccupations(0x41,0x41,0x41);
        Assert.IsTrue(player.PrepareAttack(target.Position,knights));
        Assert.AreEqual(knights, player.TotalKnightsAttacking);
        var plan = player.EscortPlan().ToArray();
        Assert.AreEqual(2, plan.Length, $"posts {front.KnightCount} and {rear.KnightCount}");
        Assert.AreEqual((knights+2)/3, plan.Count(slot => slot.Selected));
        s.Game.RulesV56 = false;
        Assert.AreEqual(2, player.AttackSupport().Count());
        s.Game.RulesV56 = true;
        if (System.Environment.GetEnvironmentVariable("WIMPELTAL_ATTACK_SAVE") is string path && knights == 3 && manual == -1)
        {
            using var fixture = File.Create(path);
            GameSave.Write(fixture, s.Game);
        }
        var choices = plan.ToDictionary(c => c.Archer, c => manual == 2 || manual == 1 && !c.Selected);
        var ids = player.EscortPlan(choices).Where(c => c.Selected).Select(c => c.Id).ToArray();
        player.StartAttack(manual < 0 ? null : ids);
        Assert.AreEqual(expected, plan.Count(slot => slot.Archer.Away));
        foreach (var slot in plan)
            Assert.AreEqual(manual < 0 ? slot.Selected : choices[slot.Archer], slot.Archer.Away);
        s.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArcheryPreviewMatchesActualSortieAndReloadedMarch()
    {
        var s = new Scenario();
        var (source, _) = Sortie(s);
        var bow = s.Defender.AttackSupport().Single();
        Assert.AreEqual(6,bow.Ammo);
        Assert.IsFalse(bow.Away);
        s.Defender.StartAttack();
        Assert.IsTrue(bow.Away);
        s.Advance(60,()=>bow.Position != source.Position);
        Assert.AreNotEqual(source.Position,bow.Position);
        var game = ReloadGame(s.Game);
        var restored = game.GetBuilding(source.Index).Archers.Single();
        CollectionAssert.AreEqual(bow.State,restored.State);
        game.SetSpeed(10);
        uint end = game.GameTime + 160;
        while (game.GameTime < end && restored.Ammo == 6) game.Update();
        Assert.AreEqual(5,restored.Ammo);
    }

    [TestMethod]
    public void ArcheryBalanceScenes()
    {
        int runs = int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_BOW_RUNS"),out int n) ? n : 2;
        foreach (int defenders in new[]{1,2})
        foreach (int archers in new[]{0,1,3})
        {
            int fired = 0, lost = 0, fights = 0;
            for (int trial = 0; trial < runs; trial++)
            {
                var s = new Scenario();
                ArmCastle(s,archers);
                var defendersHere = s.AddCastleGarrison((uint)defenders);
                foreach (var unit in defendersHere) unit.SerfType = Serf.Type.Knight0;
                for (int i=0;i<trial*13;i++) s.Game.RandomInt();
                var arrows = s.Castle.Archers.ToArray();
                var attack = s.AddAttacker(s.Castle,s.Map.Position(28,24));
                if (trial % 2 == 1) attack.SerfType = Serf.Type.Knight1;
                s.Advance(180,()=>!attack.IsKnight || defendersHere.Any(k=>!k.IsKnight));
                if (defendersHere.Any(k=>!k.IsKnight)) lost++;
                if (defendersHere.Any(k=>!k.IsKnight) || !attack.IsKnight) fights++;
                fired += arrows.Sum(a=>6-a.Ammo);
            }
            Console.WriteLine($"Guards {defenders}, bows {archers}, resolved {fights}/{runs}, salvos {fired}, guard losses {lost}");
            Assert.AreEqual(runs,fights);
            if (archers > 0) Assert.IsTrue(fired > 0);
        }
    }
}
