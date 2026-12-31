using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Hut, 3)]
    [DataRow((int)Building.Type.Tower, 6)]
    [DataRow((int)Building.Type.Fortress, 4)]
    [DataRow((int)Building.Type.Castle, 5)]
    public void FullWatchRemainsOnDutyWhileLookoutIsBuilt(int type, int count)
    {
        var scene = new Scenario();
        try
        {
            bool main = type == (int)Building.Type.Castle;
            var post = main ? scene.Castle : scene.AddTower(30, 24, count - 1, (Building.Type)type, guards: 1);
            if (main) scene.AddCastleGarrison((uint)count);
            else scene.LinkToCastle(post);
            var stock = scene.Castle.Inventory;
            stock.SetCountOf(Resource.Type.Plank, 28);
            stock.SetCountOf(Resource.Type.Stone, 16);
            post.ThreatLevel = Building.Front;
            scene.Defender.SetKnightOccupation(Building.Front, 0x44);
            var guards = new uint[count];
            var preview = System.Environment.GetEnvironmentVariable("WIMPELTAL_FULL_WATCH");
            Assert.AreEqual(count, Render.RenderBuilding.PresentGuards(post, guards));
            if (preview != null)
                Assert.IsTrue(GameStore.Instance.Save($"{preview}-{post.BuildingType}-base.save", scene.Game));
            Assert.IsTrue(post.TryBuildBowTower());
            foreach (int progress in new[] { 16, 33, 66, 91, 100 })
            {
                scene.Advance(900, () => post.BowProgress >= progress);
                Assert.IsTrue(post.BowProgress >= progress, DescribeSite(scene.Game, post));
                Assert.AreEqual(count, Render.RenderBuilding.PresentGuards(post, guards));
                if (progress < 100) Assert.AreEqual(2, post.BowBuilderStatus);
                else
                {
                    for (int i = 0; i < post.BowCapacity; ++i) Assert.IsTrue(post.AddArcher());
                    Assert.AreEqual(post.BowCapacity, post.ArcherCount);
                    Assert.AreEqual(count, Render.RenderBuilding.PresentGuards(post, guards));
                }
                if (preview != null)
                    Assert.IsTrue(GameStore.Instance.Save($"{preview}-{post.BuildingType}-{progress}.save", scene.Game));
            }
        }
        finally { scene.Game.Close(); }
    }

    static void LinkPost(Scenario scene, Building from, Building post, params Direction[] path)
    {
        var map = scene.Map;
        var origin = scene.Game.GetFlag(from.FlagIndex);
        var end = scene.Game.GetFlag(post.FlagIndex);
        var road = new Road();
        var tile = origin.Position;
        road.Start(tile);
        foreach (var direction in path)
        {
            road.Extend(map,direction);
            map.AddPath(tile,direction);
            tile = map.Move(tile,direction);
            map.SetOwner(tile,scene.Defender.Index);
            map.AddPath(tile,direction.Reverse());
        }
        Assert.AreEqual(end.Position,tile);
        origin.LinkWithFlag(end,false,path[^1].Reverse(),path[0],road);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowWorkshopOnSteepRoadReceivesSuppliesAtItsFlag()
    {
        var scene = new Scenario();
        var map = scene.Map;
        var shop = scene.PlaceReady(28,24,Building.Type.Bowyer);
        var left = map.MoveDown(shop.Position);
        var flag = map.MoveDownRight(shop.Position);
        map.SetHeight(left,4);
        map.SetHeight(flag,4);
        map.SetHeight(map.Position(30,26),2);
        scene.LinkToCastle(shop);
        var post = scene.AddTower(31,26,1,guards:1);
        LinkPost(scene,shop,post,Direction.DownRight,Direction.DownRight,Direction.Right);
        var incoming = Render.RoadCurve.Between(scene.Game,left,Direction.Right);
        var returning = Render.RoadCurve.Between(scene.Game,flag,Direction.Left);
        var outgoing = Render.RoadCurve.Between(scene.Game,flag,Direction.DownRight);
        Assert.AreEqual(incoming.Offset(1),outgoing.Offset(0));
        int bottom = Render.RoadCurve.FoundationY(shop) + 7;
        for (int step = 0; step <= 16; ++step)
        {
            float t = step / 16f;
            Assert.AreEqual(incoming.Offset(t),returning.Offset(1-t));
            Assert.IsTrue(4 + incoming.Offset(t).Y >= bottom + 3);
        }
        scene.Castle.Inventory.SetCountOf(Resource.Type.Plank,28);
        scene.Castle.Inventory.SetCountOf(Resource.Type.Stone,16);
        scene.Castle.Inventory.SetCountOf(Resource.Type.Lumber,8);
        scene.Castle.Inventory.SetCountOf(Resource.Type.Steel,4);
        Assert.IsTrue(post.TryBuildBowTower());
        scene.Advance(40);
        if (System.Environment.GetEnvironmentVariable("WIMPELTAL_BOW_ROAD") is { } path)
            Assert.IsTrue(GameStore.Instance.Save(path,scene.Game));
        scene.Advance(900, () => post.BowCapacity > 0);
        Assert.AreEqual(1,post.BowCapacity);
        scene.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void BowAnnexDeliveriesCanPassBothSidesOfCastleJunction(bool behind, bool neighbour)
    {
        var scene = new Scenario();
        var upper = behind ? scene.AddTower(21,19,1,guards:1) : scene.AddTower(25,21,1,guards:1);
        var lower = scene.AddTower(28,25,1,guards:1);
        if (behind)
            LinkPost(scene,scene.Castle,upper,Direction.Up,Direction.UpLeft,Direction.UpLeft,Direction.Up,Direction.UpLeft);
        else
            LinkPost(scene,scene.Castle,upper,Direction.Up,Direction.UpLeft,Direction.Up,Direction.Right,Direction.Right);
        LinkPost(scene,scene.Castle,lower,Direction.Right,Direction.DownRight,Direction.Right,Direction.Right);
        var stock = scene.Castle.Inventory;
        stock.SetCountOf(Resource.Type.Plank,28);
        stock.SetCountOf(Resource.Type.Stone,16);
        Assert.IsTrue(upper.TryBuildBowTower());
        Assert.IsTrue(lower.TryBuildBowTower());
        scene.Advance(40);
        if (neighbour) scene.PlaceReady(26,24,Building.Type.Lumberjack);
        if (System.Environment.GetEnvironmentVariable("WIMPELTAL_CASTLE_PATH") is { } path)
        {
            if (behind) path = System.IO.Path.ChangeExtension(path, neighbour ? "side.save" : "behind.save");
            Assert.IsTrue(GameStore.Instance.Save(path,scene.Game));
        }
        scene.Advance(900, () => upper.BowCapacity > 0 && lower.BowCapacity > 0);
        Assert.AreEqual(1,upper.BowCapacity);
        Assert.AreEqual(1,lower.BowCapacity);
        scene.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void CarrierPassesBehindTreeBesideCastleWall()
    {
        var scene = new Scenario();
        try
        {
            var map = scene.Map;
            var side = map.MoveRight(scene.Castle.Position);
            var tree = map.MoveDownRight(side);
            var post = scene.AddTower(21, 19, 1, guards: 1);
            LinkPost(scene, scene.Castle, post, Direction.Up, Direction.UpLeft, Direction.UpLeft,
                Direction.Up, Direction.UpLeft);
            map.SetHeight(tree, map.GetHeight(side) + 3);
            map.SetObject(tree, Map.Object.Tree0, -1);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Plank, 28);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Stone, 16);
            Assert.IsTrue(post.TryBuildBowTower());
            var output = System.Environment.GetEnvironmentVariable("WIMPELTAL_TREE_PATH");
            foreach (int remaining in new[] { 170, 40 })
            {
                Serf Carrier() => scene.Game.Serfs.FirstOrDefault(s => s.Position == side &&
                    s.SerfState == Serf.State.Transporting && s.GetDelivery() >= 0 &&
                    s.Animation / 9 % 6 == (int)Direction.Up && s.Counter <= remaining);
                scene.Advance(300, () => Carrier() != null);
                var person = Carrier();
                Assert.IsNotNull(person);
                float ground = 20f * (person.Counter + 1) / person.AnimationDuration;
                int root = 20 - 4 * ((int)map.GetHeight(tree) - (int)map.GetHeight(side));
                Assert.AreEqual(remaining == 170, ground > root);
                if (output != null)
                {
                    scene.Game.SetSpeed(1);
                    Assert.IsTrue(GameStore.Instance.Save($"{output}-{remaining}.save", scene.Game));
                    scene.Game.SetSpeed(10);
                }
            }
        }
        finally { scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowAnnexPricesFollowBuildingAndRuleset()
    {
        foreach (var type in new[] { Building.Type.Hut, Building.Type.Tower, Building.Type.Fortress, Building.Type.Castle })
        {
            var scene = new Scenario();
            bool main = type == Building.Type.Castle;
            var post = main ? scene.Castle : scene.PlaceReady(34, 24, type);
            Assert.AreEqual(main ? 14 : type == Building.Type.Fortress ? 4 : 2, post.BowPlanks);
            Assert.AreEqual(main ? 10 : type == Building.Type.Fortress ? 2 : 1, post.BowStones);
            scene.Game.RulesV64 = false;
            Assert.AreEqual(main ? 14 : type == Building.Type.Fortress ? 4 : 3, post.BowPlanks);
            Assert.AreEqual(main ? 10 : 2, post.BowStones);
            scene.Game.RulesV45 = false;
            Assert.AreEqual(main ? 14 : 4, post.BowPlanks);
            scene.Game.SupplyRules = false;
            Assert.AreEqual(main ? 16 : 4, post.BowPlanks);
            Assert.AreEqual(main ? 10 : 2, post.BowStones);
            scene.Game.BowCostRulesV17 = false;
            Assert.AreEqual(main ? 8 : 2, post.BowPlanks);
            Assert.AreEqual(main ? 5 : 1, post.BowStones);
            scene.Game.Close();
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Castle)]
    [DataRow((int)Building.Type.Tower)]
    public void CancelledBowTowerReturnsItsMaterialAndCanBeOrderedAgain(int kind)
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            bool main = kind == (int)Building.Type.Castle;
            var post = main ? scene.Castle : scene.AddTower(30, 24, 1, guards: 1);
            if (!main) scene.LinkToCastle(post);
            var stock = scene.Castle.Inventory;
            stock.SetCountOf(Resource.Type.Plank, 60);
            stock.SetCountOf(Resource.Type.Stone, 40);
            Assert.IsFalse(post.CancelBowTower());
            Assert.IsTrue(post.TryBuildBowTower());
            scene.Advance(main ? 3u : 400u, () => !main && post.MissingBowPlanks + post.MissingBowStones == 0);
            Assert.IsTrue(post.BowPlanks > post.MissingBowPlanks);
            // What is built in stays lost, everything else comes back.
            int used = ((post.BowPlanks + post.BowStones) * post.BowProgress + 99) / 100;
            Assert.AreEqual(!main, used > 0);
            Assert.IsTrue(post.CancelBowTower());
            Assert.AreEqual(-1, post.BowProgress);
            Assert.IsFalse(post.CancelBowTower() || post.CanCancelBowTower);
            // Everything finds its way home, the builder included.
            scene.Advance(400);
            Assert.IsFalse(game.Serfs.Any(s => s.BuildingBowTower));
            Assert.AreEqual(100 - used, (int)(stock.GetCountOf(Resource.Type.Plank) + stock.GetCountOf(Resource.Type.Stone)));
            Assert.IsTrue(post.TryBuildBowTower());
            scene.Advance(900, () => post.BowCapacity > 0);
            Assert.IsTrue(post.BowCapacity > 0, DescribeSite(game, post));
            Assert.IsFalse(post.CancelBowTower());
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Castle)]
    [DataRow((int)Building.Type.Tower)]
    public void BowTowerGrowsWithTheGoodsThatHaveArrived(int kind)
    {
        bool main = kind == (int)Building.Type.Castle;
        foreach (bool rules in new[] { false, true })
        {
            var scene = new Scenario();
            var game = scene.Game;
            game.RulesV39 = rules;
            var post = main ? scene.Castle : scene.AddTower(30, 24, 1, guards: 1);
            if (!main) scene.LinkToCastle(post);
            var stock = scene.Castle.Inventory;
            // Stones alone.
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve);
            stock.SetCountOf(Resource.Type.Stone, (uint)post.BowStones);
            Assert.IsTrue(post.TryBuildBowTower());
            scene.Advance(500);
            Assert.AreEqual(0, post.MissingBowStones);
            Assert.AreEqual(post.BowPlanks, post.MissingBowPlanks);
            Assert.AreEqual(rules ? main ? 41 : 33 : 0, post.BowProgress, DescribeSite(game, post));
            Assert.AreEqual(0, post.BowCapacity);
            if (rules)
            {
                // The half-built site survives a reload. Used stones do not come back.
                var other = ReloadGame(game);
                var copy = other.GetBuilding(post.Index);
                Assert.AreEqual(post.BowConstructionHash, copy.BowConstructionHash);
                Assert.IsTrue(copy.CancelBowTower());
                other.SetSpeed(10);
                var end = other.GameTime + 200;
                while (other.GameTime < end) other.Update();
                Assert.AreEqual(0u, other.GetBuilding(scene.Castle.Index).Inventory.GetCountOf(Resource.Type.Stone));
                other.Close();
            }
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + (uint)post.BowPlanks);
            scene.Advance(900, () => post.BowCapacity > 0);
            Assert.IsTrue(post.BowCapacity > 0, DescribeSite(game, post));
            Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Resource.Type.Plank));
            game.Close();
        }
    }

    static string DescribeSite(Game game, Building site) => $"{site.BowProgress}% " +
        string.Join(", ", game.Serfs.Where(s => s.SerfType == Serf.Type.Builder)
            .Select(s => $"{s.Index} {s.SerfState} {s.Counter} {s.Position}"));

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Hut, 44)]
    [DataRow((int)Building.Type.Tower, 44)]
    [DataRow((int)Building.Type.Hut, 63)]
    [DataRow((int)Building.Type.Tower, 63)]
    public void BowAnnexKeepsOldOrderUntilCancelled(int type, int rule)
    {
        var scene = new Scenario();
        scene.Game.RulesV64 = false;
        scene.Game.RulesV45 = rule >= 45;
        var post = scene.AddTower(30, 24, 1, (Building.Type)type);
        Assert.IsTrue(post.TryBuildBowTower());
        var game = ReloadGame(scene.Game);
        var site = game.GetBuilding(post.Index);
        Assert.IsTrue(game.RulesV64);
        int boards = rule < 45 ? 4 : 3;
        Assert.AreEqual((boards, boards, 2, 2), (site.BowPlanks, site.MissingBowPlanks, site.BowStones, site.MissingBowStones));
        Assert.IsTrue(site.CancelBowTower());
        Assert.IsTrue(site.TryBuildBowTower());
        Assert.AreEqual((2, 2, 1, 1), (site.BowPlanks, site.MissingBowPlanks, site.BowStones, site.MissingBowStones));
        game.Close();
        scene.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowAnnexNeedsBuilderAndResumesWorkAfterLoad()
    {
        var scene = new Scenario();
        var tower = scene.AddTower(30, 24, 1, guards: 1);
        var stock = scene.Castle.Inventory;
        for (int i = 0; i < 8; ++i) stock.PushResource(Resource.Type.Plank);
        stock.PushResource(Resource.Type.Stone);
        stock.PushResource(Resource.Type.Stone);
        scene.Game.AnnexOrdersV19 = false;
        Assert.IsFalse(tower.TryBuildBowTower());
        scene.Game.AnnexOrdersV19 = true;
        scene.LinkBuildings(scene.Castle, tower);
        uint boards = stock.GetCountOf(Resource.Type.Plank);
        scene.Game.BowRules = false;
        Assert.IsFalse(tower.TryBuildBowTower());
        scene.Game.BowRules = true;
        Assert.IsTrue(tower.TryBuildBowTower());
        Assert.IsFalse(tower.TryBuildBowTower());
        Assert.AreEqual(boards - 1, stock.GetCountOf(Resource.Type.Plank));
        Assert.AreEqual(2,tower.MissingBowPlanks);
        Assert.AreEqual(0, tower.BowCapacity);
        Assert.IsFalse(tower.TryTrainBow());
        var capture = System.Environment.GetEnvironmentVariable("WIMPELTAL_ANNEX_SCENE");
        if (capture != null) Assert.IsTrue(GameStore.Instance.Save(capture + "-order.save", scene.Game));
        scene.Advance(420, () => tower.BowProgress > 0);
        Assert.IsTrue(scene.Game.Serfs.Any(s => s.BuildingBowTower && s.Position == tower.Position));
        if (capture != null) Assert.IsTrue(GameStore.Instance.Save(capture + "-work.save", scene.Game));
        var game = ReloadGame(scene.Game);
        var post = game.GetBuilding(tower.Index);
        Assert.AreEqual(tower.BowProgress, post.BowProgress);
        game.SetSpeed(10);
        var end = game.GameTime + 420;
        while (game.GameTime < end && post.BowCapacity == 0) game.Update();
        Assert.AreEqual(1, post.BowCapacity, DescribeSite(game, post));
        Assert.IsTrue(post.IsDone);
        Assert.IsFalse(post.TryBuildBowTower());
        stock = game.GetBuilding(scene.Castle.Index).Inventory;
        stock.PushResource(Resource.Type.Steel);
        stock.PushResource(Resource.Type.Lumber);
        post.ThreatLevel = Building.Interior;
        var owner = game.GetPlayer(post.Player);
        owner.SetKnightOccupation(Building.Interior,0x10);
        post.UpdateBowConstruction();
        Assert.AreEqual(0,post.BowTrainingSeconds);
        owner.SetKnightOccupation(Building.Interior,0x20);
        post.UpdateBowConstruction();
        Assert.AreEqual(-1, post.BowTrainingSeconds);
        post.ReceiveBowGoods(1);
        post.ReceiveBowGoods(2);
        game = ReloadGame(game);
        game.SetSpeed(10);
        post = game.GetBuilding(tower.Index);
        end = game.GameTime + 200;
        while (game.GameTime < end) game.Update();
        Assert.AreEqual(1, post.ArcherCount);
        Assert.IsFalse(post.TryTrainBow());
        game.GetPlayer(post.Player).SetKnightOccupation(Building.Interior,0x10);
        post.ThreatLevel = Building.Interior;
        Assert.AreEqual(0,post.ArcherCount);
        post = ReloadGame(game).GetBuilding(post.Index);
        Assert.AreEqual(0,post.ArcherCount);
        post.ThreatLevel = Building.Front;
        Assert.AreEqual(1,post.ArcherCount);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowAnnexTrainsOneRealRecruitAtATime()
    {
        var scene = new Scenario();
        var castle = scene.Castle;
        var stock = castle.Inventory;
        for (int i = 0; i < 20; ++i) stock.PushResource(Resource.Type.Plank);
        for (int i = 0; i < 10; ++i) stock.PushResource(Resource.Type.Stone);
        Assert.IsTrue(castle.TryBuildBowTower());
        scene.Advance(420, () => castle.BowCapacity > 0);
        Assert.AreEqual(4, castle.BowCapacity, DescribeSite(scene.Game, castle));
        stock.PushResource(Resource.Type.Steel);
        stock.PushResource(Resource.Type.Lumber);
        Assert.AreEqual(0u, stock.AvailableWorkerCount);
        scene.Game.BowRules = false;
        Assert.IsFalse(castle.TryTrainBow());
        scene.Game.BowRules = true;
        Assert.IsTrue(castle.TryTrainBow());
        Assert.IsFalse(castle.TryTrainBow());
        Assert.AreEqual(-1, castle.BowTrainingSeconds);
        castle.ReceiveBowGoods(1);
        scene.Advance(15);
        Assert.AreEqual(-1, castle.BowTrainingSeconds);
        castle.ReceiveBowGoods(2);
        scene.Advance(1);
        Assert.IsFalse(scene.Defender.CanReserveBowRecruit);
        Assert.AreEqual(0u, stock.AvailableWorkerCount);
        scene.Advance(60);
        Assert.AreEqual(0, castle.ArcherCount);
        Assert.IsTrue(castle.BowTrainingSeconds is > 0 and < 90);
        var game = ReloadGame(scene.Game);
        var post = game.GetBuilding(castle.Index);
        Assert.AreEqual(castle.BowTrainingSeconds, post.BowTrainingSeconds);
        game.SetSpeed(10);
        var end = game.GameTime + 120;
        while (game.GameTime < end) game.Update();
        Assert.AreEqual(1, post.ArcherCount);
        Assert.AreEqual(-1, post.BowTrainingSeconds);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowAnnexProtectsTheSawmillReserveAndClearsOnCapture()
    {
        var scene = new Scenario();
        var tower = scene.AddTower(30, 24, 1, guards: 1);
        scene.LinkBuildings(scene.Castle, tower);
        var stock = scene.Castle.Inventory;
        while (stock.GetCountOf(Resource.Type.Plank) > 0) stock.PopResource(Resource.Type.Plank);
        stock.PushResource(Resource.Type.Stone);
        stock.PushResource(Resource.Type.Stone);
        for (int i = 0; i < Player.SawmillPlankReserve + 1; ++i) stock.PushResource(Resource.Type.Plank);
        Assert.IsTrue(tower.TryBuildBowTower());
        Assert.AreEqual(0, tower.BowProgress);
        scene.Advance(420, () => tower.MissingBowPlanks == 1 && tower.MissingBowStones == 0);
        Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Resource.Type.Plank));
        Assert.AreEqual(1, tower.MissingBowPlanks);
        Assert.AreEqual(0, tower.MissingBowStones);
        Assert.IsTrue(tower.BowProgress < 80);
        stock.PushResource(Resource.Type.Plank);
        Assert.IsFalse(tower.TryBuildBowTower());
        scene.Advance(30, () => stock.GetCountOf(Resource.Type.Plank) == Player.SawmillPlankReserve);
        Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Resource.Type.Plank));
        scene.Advance(420, () => tower.BowProgress > 0);
        Assert.IsTrue(tower.BowProgress > 0);
        tower.Player = scene.Invader.Index;
        Assert.AreEqual(-1, tower.BowProgress);
        Assert.AreEqual(0, tower.BowCapacity);
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow((int)Building.Type.Hut, true)]
    [DataRow((int)Building.Type.Tower, true)]
    [DataRow((int)Building.Type.Fortress, true)]
    [DataRow((int)Building.Type.Fortress, false)]
    public void BowAnnexCrewArrivesBeforeMaterialsAndAcceptsRoadOutput(int type, bool coop)
    {
        var scene = new Scenario(coop: coop);
        var junction = scene.AddTower(28, 24, 1, Building.Type.Hut);
        var post = scene.AddTower(34, 24, 1, (Building.Type)type);
        scene.LinkToCastle(junction);
        scene.LinkBuildings(junction, post);
        var stock = scene.Castle.Inventory;
        stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve);
        stock.SetCountOf(Resource.Type.Stone, 0);
        Assert.IsTrue(post.TryBuildBowTower());
        scene.Advance(150);
        Assert.IsTrue(scene.Game.Serfs.Any(s => s.BuildingBowTower && s.Position == post.Position),
            DescribeSite(scene.Game, post));
        Assert.AreEqual(0, post.BowProgress);
        var flag = scene.Game.GetFlag(junction.FlagIndex);
        Assert.IsTrue(flag.DropResource(Resource.Type.Plank, 0));
        Assert.IsTrue(flag.DropResource(Resource.Type.Stone, 0));
        scene.Advance(3);
        Assert.AreEqual(1u, post.GetRequested(Resource.Type.Plank));
        Assert.AreEqual(1u, post.GetRequested(Resource.Type.Stone));
        scene.Advance(300);
        bool fortress = type == (int)Building.Type.Fortress;
        Assert.AreEqual(fortress ? 3 : 1, post.MissingBowPlanks);
        Assert.AreEqual(fortress ? 1 : 0, post.MissingBowStones);
        // Two deliveries allow eight of 24 strokes at the fortress, sixteen at a small post.
        Assert.AreEqual(fortress ? 33 : 66, post.BowProgress);
        var game = ReloadGame(scene.Game);
        var site = game.GetBuilding(post.Index);
        var depot = game.GetBuilding(scene.Castle.Index).Inventory;
        depot.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + (uint)site.MissingBowPlanks);
        depot.SetCountOf(Resource.Type.Stone, (uint)site.MissingBowStones);
        game.SetSpeed(10);
        var end = game.GameTime + 600;
        while (game.GameTime < end && site.BowCapacity == 0) game.Update();
        Assert.AreEqual(100, site.BowProgress, DescribeSite(game, site));
        Assert.AreEqual(fortress ? 2 : 1, site.BowCapacity);
        Assert.AreEqual(Player.SawmillPlankReserve, depot.GetCountOf(Resource.Type.Plank));
        Assert.AreEqual(0u, depot.GetCountOf(Resource.Type.Stone));
        game.Close();
        scene.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(1u)]
    [DataRow(2u)]
    public void BowAnnexPrioritySurvivesReloadAndWinsLimitedMaterials(uint recruiting)
    {
        var scene = new Scenario();
        scene.Defender.Recruiting = recruiting;
        var near = scene.AddTower(28, 24, 1);
        var far = scene.AddTower(32, 24, 1);
        scene.LinkToCastle(near);
        scene.LinkBuildings(near, far);
        var stock = scene.Castle.Inventory;
        stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve);
        stock.SetCountOf(Resource.Type.Stone, 0);
        Assert.IsFalse(far.SetConstructionPriority(true));
        Assert.IsTrue(near.TryBuildBowTower());
        Assert.IsTrue(far.TryBuildBowTower());
        scene.Game.BowRulesV24 = false;
        Assert.IsFalse(far.SetConstructionPriority(true));
        scene.Game.BowRulesV24 = true;
        Assert.IsTrue(far.SetConstructionPriority(true));
        Assert.AreEqual(255, far.GetMaxPriorityForResource(Resource.Type.Plank));
        var game = ReloadGame(scene.Game);
        far = game.GetBuilding(far.Index);
        near = game.GetBuilding(near.Index);
        Assert.IsTrue(far.ConstructionPriority);
        Assert.AreEqual(recruiting, game.GetPlayer(far.Player).Recruiting);
        stock = game.GetBuilding(scene.Castle.Index).Inventory;
        stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + 2);
        stock.SetCountOf(Resource.Type.Stone, 1);
        game.SetSpeed(10);
        var end = game.GameTime + 800;
        while (game.GameTime < end && far.BowCapacity == 0)
            game.Update();
        Assert.AreEqual(1, far.BowCapacity, DescribeSite(game, far) +
            $" far {far.MissingBowPlanks}/{far.MissingBowStones}, near {near.MissingBowPlanks}/{near.MissingBowStones}");
        Assert.IsFalse(far.ConstructionPriority);
        Assert.AreEqual(2, near.MissingBowPlanks);
        Assert.AreEqual(1, near.MissingBowStones);
        Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Resource.Type.Plank));
        Assert.AreEqual(0, near.IncomingBowPlanks + near.IncomingBowStones);
        game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowAnnexCastleUsesLaterStockWhileBuilderWaits()
    {
        var scene = new Scenario();
        var castle = scene.Castle;
        var stock = castle.Inventory;
        stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve);
        stock.SetCountOf(Resource.Type.Stone, 0);
        Assert.IsTrue(castle.TryBuildBowTower());
        Assert.IsTrue(castle.SetConstructionPriority(true));
        scene.Advance(90);
        Assert.AreEqual(1, scene.Game.Serfs.Count(s => s.BuildingBowTower));
        Assert.AreEqual(0, castle.BowProgress);
        stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + (uint)castle.BowPlanks);
        stock.SetCountOf(Resource.Type.Stone, 10);
        scene.Advance(420, () => castle.BowCapacity > 0);
        Assert.AreEqual(4, castle.BowCapacity, DescribeSite(scene.Game, castle));
        Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Resource.Type.Plank));
        Assert.AreEqual(0u, stock.GetCountOf(Resource.Type.Stone));
        scene.Game.Close();
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(2u)]
    [DataRow(45u)]
    [DataRow(95u)]
    public void BowAnnexRecoversCrewAndFreightAfterBrokenRoad(uint delay)
    {
        var scene = new Scenario();
        var post = scene.AddTower(30, 24, 1);
        scene.LinkToCastle(post);
        var stock = scene.Castle.Inventory;
        stock.SetCountOf(Resource.Type.Plank, 20);
        stock.SetCountOf(Resource.Type.Stone, 10);
        Assert.IsTrue(post.TryBuildBowTower());
        scene.Advance(delay);
        var first = scene.Game.GetFlag(scene.Castle.FlagIndex);
        Assert.IsTrue(scene.Game.DemolishRoad(scene.Map.MoveRight(first.Position), scene.Defender));
        scene.Advance(100);
        int total = post.BowPlanks + post.BowStones;
        int arrived = total - post.MissingBowPlanks - post.MissingBowStones;
        Assert.IsTrue(arrived < total && post.BowProgress <= 100 * arrived / total);
        scene.LinkToCastle(post);
        scene.Advance(1000, () => post.BowCapacity > 0);
        Assert.AreEqual(1, post.BowCapacity, DescribeSite(scene.Game, post));
        Assert.AreEqual(0, post.MissingBowPlanks);
        Assert.AreEqual(0, post.MissingBowStones);
        scene.Game.Close();
    }

    [TestMethod]
    public void BowAnnexLegacyWaitsForTheCompleteKit()
    {
        var scene = new Scenario();
        scene.Game.BowRulesV23 = false;
        scene.Game.RulesV45 = false;
        var tower = scene.AddTower(30, 24, 1);
        scene.LinkToCastle(tower);
        var stock = scene.Castle.Inventory;
        stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve);
        stock.SetCountOf(Resource.Type.Stone, 0);
        Assert.IsTrue(tower.TryBuildBowTower());
        scene.Advance(120);
        Assert.IsFalse(scene.Game.Serfs.Any(s => s.BuildingBowTower));
        Assert.IsTrue(tower.GetMaxPriorityForResource(Resource.Type.Plank) <= 0);
        stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + 4);
        stock.SetCountOf(Resource.Type.Stone, 2);
        scene.Advance(600, () => tower.BowCapacity > 0);
        Assert.AreEqual(1, tower.BowCapacity, DescribeSite(scene.Game, tower));
        scene.Game.Close();
    }

    [TestMethod]
    public void BowAnnexWaitsForRoadAndKeepsShipmentsAcrossReload()
    {
        var scene = new Scenario();
        var tower = scene.AddTower(30, 24, 1, guards: 1);
        var stock = scene.Castle.Inventory;
        stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + 2);
        stock.SetCountOf(Resource.Type.Stone, 1);
        Assert.IsTrue(tower.TryBuildBowTower());
        scene.Advance(12);
        Assert.AreEqual(0, tower.BowProgress);
        Assert.AreEqual(2, tower.MissingBowPlanks);
        Assert.AreEqual(1u, stock.GetCountOf(Resource.Type.Stone));
        scene.LinkBuildings(scene.Castle, tower);
        scene.Advance(20, () => stock.GetCountOf(Resource.Type.Stone) < 1);
        Assert.IsTrue(stock.GetCountOf(Resource.Type.Stone) < 1);
        var game = ReloadGame(scene.Game);
        try
        {
            var site = game.GetBuilding(tower.Index);
            Assert.AreEqual(tower.BowConstructionHash, site.BowConstructionHash);
            game.SetSpeed(10);
            var end = game.GameTime + 750;
            while (game.GameTime < end && site.BowCapacity == 0) game.Update();
            Assert.AreEqual(0, site.MissingBowPlanks);
            Assert.AreEqual(0, site.MissingBowStones);
            Assert.AreEqual(1, site.BowCapacity, DescribeSite(game,site));
        }
        finally { game.Close(); scene.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowAnnexBowyerCannotConsumePartialRecipeOrUseSteelForArrows()
    {
        var scene = new Scenario();
        var shop = scene.PlaceReady(28, 24, Building.Type.Bowyer);
        scene.LinkToCastle(shop);
        scene.Advance(120, () => shop.CanWorkBowyer);
        Assert.IsTrue(shop.CanWorkBowyer);
        Assert.AreEqual(Serf.Type.WeaponSmith, shop.AssignedWorker.SerfType);
        shop.SetInitialResourcesInStock(0, 2);
        shop.SetInitialResourcesInStock(1, 0);
        Assert.IsFalse(shop.TryConsumeBowInputs(arrows: false));
        Assert.AreEqual(2u, shop.GetResourceCountInStock(0));
        shop.SetInitialResourcesInStock(1, 1);
        Assert.IsTrue(shop.TryConsumeBowInputs(arrows: true));
        Assert.AreEqual(1u, shop.GetResourceCountInStock(0));
        Assert.AreEqual(1u, shop.GetResourceCountInStock(1));
        Assert.IsTrue(shop.TryConsumeBowInputs(arrows: false));
        Assert.AreEqual(0u, shop.GetResourceCountInStock(0));
        Assert.AreEqual(0u, shop.GetResourceCountInStock(1));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BowAnnexBowyerBuildsAndReceivesBothIngredientsByRoad()
    {
        var scene = new Scenario();
        var castle = scene.Castle;
        var game = scene.Game;
        uint position = scene.Map.Position(28, 24);
        var stock = castle.Inventory;
        stock.SetCountOf(Resource.Type.Plank, 24);
        stock.SetCountOf(Resource.Type.Stone, 12);
        stock.SetCountOf(Resource.Type.Steel, 3);
        stock.SetCountOf(Resource.Type.Lumber, 3);
        game.BowRules = false;
        Assert.IsFalse(game.CanBuildBuilding(position, Building.Type.Bowyer, scene.Defender));
        game.BowRules = true;
        Assert.IsTrue(game.BuildBuilding(position, Building.Type.Bowyer, scene.Defender));
        var shop = game.GetBuildingAtPosition(position);
        Assert.AreEqual(Map.Object.SmallBuilding, scene.Map.GetObject(position));
        Assert.IsFalse(shop.CanWorkBowyer);
        scene.LinkToCastle(shop);
        Assert.IsTrue(castle.TryBuildBowTower());
        scene.Advance(900, () => shop.CanWorkBowyer && castle.BowCapacity == 4);
        Assert.IsTrue(shop.CanWorkBowyer, DescribeSite(game, shop));
        Assert.AreEqual(1u, scene.Defender.GetCompletedBuildingCount(Building.Type.Bowyer));
        scene.Advance(3,()=>castle.BowTrainingSeconds != 0);
        Assert.AreEqual(-1,castle.BowTrainingSeconds);
        scene.Advance(400, () => shop.GetResourceCountInStock(0) > 0 || shop.GetResourceCountInStock(1) > 0);
        uint wood = shop.GetResourceCountInStock(0);
        uint steel = shop.GetResourceCountInStock(1);
        Assert.IsTrue(wood + steel > 0);
        var resumed = ReloadGame(game);
        resumed.SetSpeed(10);
        var restored = resumed.GetBuilding(shop.Index);
        Assert.IsTrue(restored.CanWorkBowyer);
        Assert.AreEqual(wood, restored.GetResourceCountInStock(0));
        Assert.AreEqual(steel, restored.GetResourceCountInStock(1));
        Assert.AreEqual(1u, resumed.GetPlayer(0).GetCompletedBuildingCount(Building.Type.Bowyer));
        var end = resumed.GameTime + 900;
        while (resumed.GameTime < end && restored.BowProduct == 0) resumed.Update();
        Assert.IsTrue(restored.BowProduct > 0);
        var working = ReloadGame(resumed);
        working.SetSpeed(10);
        var active = working.GetBuilding(shop.Index);
        Assert.AreEqual(restored.BowProduct, active.BowProduct);
        Assert.AreEqual(restored.BowWorkPercent, active.BowWorkPercent);
        bool HasCargo(Game g) => Enumerable.Range(0,Global.FLAG_MAX_RES_COUNT)
            .Any(i => Resource.Goods.IsBowCargo(g.GetFlag(shop.FlagIndex).GetResourceAtSlot(i)));
        while (working.GameTime < end && !HasCargo(working)) working.Update();
        Assert.IsTrue(HasCargo(working));
        Assert.IsNull(active.BowCourier);
        resumed = ReloadGame(working);
        resumed.SetSpeed(10);
        restored = resumed.GetBuilding(shop.Index);
        Assert.IsTrue(HasCargo(resumed));
        Assert.IsNull(restored.BowCourier);
        var home = resumed.GetBuilding(castle.Index);
        while (resumed.GameTime < end && home.ArcherCount == 0) resumed.Update();
        Assert.AreEqual(1, home.ArcherCount);
        Assert.IsTrue(resumed.DemolishBuilding(position, resumed.GetPlayer(0)));
        Assert.IsFalse(restored.CanWorkBowyer);
        Assert.AreEqual(0u, resumed.GetPlayer(0).GetCompletedBuildingCount(Building.Type.Bowyer));
    }
}
