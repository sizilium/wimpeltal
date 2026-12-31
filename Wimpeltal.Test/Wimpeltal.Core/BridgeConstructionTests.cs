using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class BridgeConstructionTests
{
    static Game Riverside(int width, out uint from, bool build = true, int detour = 6)
    {
        var map = new Map(new MapGeometry(3), null);
        var generator = new FlatGrassMapGenerator(map);
        var tiles = generator.GetLandscape();
        for (uint x = 20; x < 20 + width; ++x)
        for (uint y = (uint)(18 - detour); y <= 21; ++y)
        {
            var tile = tiles[map.Position(x, y)];
            tile.TypeUp = tile.TypeDown = Map.Terrain.Water2;
        }
        map.InitTiles(generator);
        var game = new Game(map);
        var player = game.InsertPlayer(0, 0, 10);
        player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
        game.CreateBuilding(0);
        game.CreateFlag(0);
        game.CreateSerf(0);
        game.InitKnights();
        Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
        var stock = game.GetPlayerInventories(player).Single();
        from = map.Position(20, 17);
        Assert.IsTrue(game.BuildFlag(from, player));
        Assert.IsFalse(game.CanBuildBridge(from, Direction.Right, player, out _));
        ConnectBank(game);
        if (build) Assert.IsTrue(game.BuildBridge(from, Direction.Right, player));
        game.SetSpeed(10);
        return game;
    }

    static void ConnectBank(Game game)
    {
        var road = new Road();
        road.Start(game.Map.Position(17, 17));
        for (int i = 0; i < 3; i++) road.Extend(game.Map, Direction.Right);
        Assert.IsTrue(game.BuildRoad(road, game.GetPlayer(0)));
    }

    [TestMethod, DataRow(2, 2), DataRow(2, 4), DataRow(2, 6), DataRow(3, 2), DataRow(3, 4), DataRow(3, 6)]
    public void CompareRepeatedDeliveriesWithTheLandDetour(int width, int detour)
    {
        (long first, long last) Run(bool crossing)
        {
            var game = Riverside(width, out var from, crossing, detour);
            try
            {
                var player = game.GetPlayer(0);
                var stock = game.GetPlayerInventories(player).Single();
                var map = game.Map;
                var end = map.Position((uint)(20 + width), 17);
                foreach (var tile in map.Geometry) map.SetOwner(tile, player.Index);
                stock.SetCountOf(Resource.Type.Plank, 20);
                if (!crossing)
                {
                    uint p = from;
                    void Leg(Direction direction, int steps)
                    {
                        var road = new Road();
                        road.Start(p);
                        for (int i = 0; i < steps; i++) road.Extend(map, direction);
                        p = road.EndPosition;
                        Assert.IsTrue(game.BuildFlag(p, player));
                        Assert.IsTrue(game.BuildRoad(road, player));
                    }
                    Leg(Direction.Up, detour);
                    Leg(Direction.Right, width);
                    Leg(Direction.Down, detour);
                    Assert.AreEqual(end, p);
                }
                while (crossing && game.GameTime < 500 && !game.Bridges.Single().Finished) game.Update();
                long ready = game.GameTime;
                var bank = game.GetFlagAtPosition(end);
                var initial = stock.GetCountOf(Resource.Type.Stone);
                for (int i = 0; i < 8; i++) Assert.IsTrue(bank.DropResource(Resource.Type.Stone, stock.Flag));
                long first = -1;
                while (game.GameTime < 1600 && stock.GetCountOf(Resource.Type.Stone) < initial + 8)
                {
                    game.Update();
                    if (first < 0 && stock.GetCountOf(Resource.Type.Stone) > initial) first = game.GameTime;
                }
                Assert.AreEqual(initial + 8, stock.GetCountOf(Resource.Type.Stone));
                Assert.AreEqual(crossing ? 18u : 20u, stock.GetCountOf(Resource.Type.Plank));
                System.Console.WriteLine($"Delivery width={width}, detour={detour}, bridge={crossing}, ready={ready}, first={first}, last={game.GameTime}");
                return (first, game.GameTime);
            }
            finally { game.Close(); }
        }
        var road = Run(false);
        var bridge = Run(true);
        if (detour == 6) Assert.IsTrue(bridge.last < road.last);
        if (detour == 2) Assert.IsTrue(road.first < bridge.first);
    }

    [TestMethod, DataRow(2), DataRow(3)]
    public void OnlyTheRoadHintAnticipatesASuppliedBridge(int width)
    {
        var game = Riverside(width, out var from);
        try
        {
            var player = game.GetPlayer(0);
            var map = game.Map;
            foreach (var tile in map.Geometry) map.SetOwner(tile, player.Index);
            var span = game.Bridges.Single();
            game.GetPlayerInventories(player).Single().SetCountOf(Resource.Type.Plank, 0);
            while (game.GameTime < 60) game.Update();
            Assert.IsFalse(span.Finished);
            var road = new Road();
            road.Start(span.End);
            for (int i = 0; i < 3; i++) road.Extend(map, Direction.Right);
            uint site = map.MoveUpLeft(road.EndPosition);
            Assert.IsTrue(game.BuildBuilding(site, Building.Type.Lumberjack, player));
            bool MissingRoad() => BeginnerHints.Find(game, player).Any(h =>
                h.Building.Position == site && h.Kind == Notification.Type.HintNoRoad);
            Assert.IsTrue(MissingRoad(), "There is no road to the far bank yet.");
            Assert.IsTrue(game.BuildRoad(road, player));
            Assert.IsFalse(MissingRoad());
            Assert.IsFalse(game.GetFlagAtPosition(from).HasPath(Direction.Right));
            Assert.IsTrue(game.DemolishBridge(from, Direction.Right, player));
            Assert.IsTrue(MissingRoad());
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void CancellingAnUnfinishedDeckReleasesTheBuilderAndKeepsTheRoad()
    {
        var game = Riverside(2, out var from);
        try
        {
            var player = game.GetPlayer(0);
            var span = game.Bridges.Single();
            var stock = game.GetPlayerInventories(player).Single();
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve);
            while (game.GameTime < 150 && !span.HasBuilder) game.Update();
            var builder = game.Serfs.Single(s => s.BuildingBridge);
            Assert.IsTrue(game.DemolishBridge(span.End, Direction.Left, player));
            Assert.IsFalse(game.GetFlagAtPosition(from).HasPath(Direction.Right));
            Assert.IsTrue(game.GetFlagAtPosition(from).HasPath(Direction.Left));
            while (game.GameTime < 350 && builder.SerfState != Serf.State.IdleInStock) game.Update();
            Assert.AreEqual(Serf.State.IdleInStock, builder.SerfState);
            Assert.IsTrue(game.CanBuildBridge(from, Direction.Right, player, out _));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void ReconnectedBankRestartsDeliveriesAndKeepsTheWaitingBuilder()
    {
        var game = Riverside(2, out var from);
        try
        {
            var span = game.Bridges.Single();
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve);
            while (game.GameTime < 150 && !span.HasBuilder) game.Update();
            var builder = game.Serfs.Single(s => s.BuildingBridge);
            Assert.IsTrue(game.DemolishRoad(game.Map.MoveLeft(from), game.GetPlayer(0)));
            stock.SetCountOf(Resource.Type.Plank, 20);
            while (game.GameTime < 200) game.Update();
            Assert.AreEqual(0, span.Progress);
            Assert.AreEqual(20u, stock.GetCountOf(Resource.Type.Plank));
            Assert.IsTrue(builder.BuildingBridge);
            ConnectBank(game);
            while (game.GameTime < 650 && !span.Finished) game.Update();
            Assert.IsTrue(span.Finished);
            Assert.AreEqual(18u, stock.GetCountOf(Resource.Type.Plank));
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(2), DataRow(3)]
    public void OnePlankBuildsHalfABridgeAndOldRoomsKeepTheirCost(int width)
    {
        var game = Riverside(width, out var from, build: false);
        try
        {
            var player = game.GetPlayer(0);
            game.RulesV57 = false;
            Assert.IsTrue(game.BuildBridge(from, Direction.Right, player));
            Assert.AreEqual(width + 1, game.Bridges.Single().MissingPlanks);
            Assert.IsTrue(game.DemolishBridge(from, Direction.Right, player));
            game.RulesV57 = true;
            var stock = game.GetPlayerInventories(player).Single();
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + 1);
            Assert.IsTrue(game.BuildBridge(from, Direction.Right, player));
            var span = game.Bridges.Single();
            while (game.GameTime < 350) game.Update();
            Assert.AreEqual(50, span.Progress);
            Assert.AreEqual(1, span.MissingPlanks);
            stock.PushResource(Resource.Type.Plank);
            while (game.GameTime < 650 && !span.Finished) game.Update();
            Assert.IsTrue(span.Finished);
            Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Resource.Type.Plank));
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(2), DataRow(3)]
    public void BuilderAndPlanksTravelSeparatelyAndResumeAtTheBank(int width)
    {
        var game = Riverside(width, out var from);
        try
        {
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve);
            var span = game.Bridges.Single();
            while (game.GameTime < 150 && !span.HasBuilder) game.Update();
            Assert.IsTrue(span.HasBuilder);
            Assert.AreEqual(2, span.MissingPlanks);
            uint worker = game.Serfs.Single(s => s.BuildingBridge && s.Position == from).Index;
            Assert.AreEqual(0, span.Progress);
            Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Resource.Type.Plank));
            Assert.IsFalse(game.GetFlagAtPosition(from).HasPath(Direction.Right));
            stock.SetCountOf(Resource.Type.Plank, 20);
            bool carried = false;
            while (game.GameTime < 450 && span.Progress == 0)
            {
                game.Update();
                carried |= game.Serfs.Any(s => s.SerfState == Serf.State.Transporting &&
                    s.TransportedResource == Resource.Type.Plank && s.WalkingDestination == game.GetFlagAtPosition(from).Index);
            }
            Assert.IsTrue(carried);
            Assert.IsTrue(span.Progress is > 0 and < 100);
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            save.Position = 0;
            game.Close();
            game = HeadlessGame.Load(save);
            game.SetSpeed(10);
            Assert.AreEqual(span.Progress, game.Bridges.Single().Progress);
            var resumed = game.Bridges.Single();
            Assert.AreEqual(span.MissingPlanks, resumed.MissingPlanks);
            bool lastBoard = false, allDelivered = false;
            string preview = System.Environment.GetEnvironmentVariable("WIMPELTAL_BUILDER");
            while (game.GameTime < 650)
            {
                game.Update();
                lastBoard |= resumed.MissingPlanks == 1;
                allDelivered |= !resumed.Finished && resumed.MissingPlanks == 0;
                if (preview != null && resumed.Progress is >= 38 and < 60 && resumed.Working)
                {
                    game.SetSpeed(1);
                    Assert.IsTrue(GameStore.Instance.Save($"{preview}-Bridge{width}.save", game));
                    game.SetSpeed(10);
                    preview = null;
                }
            }
            Assert.IsTrue(lastBoard && allDelivered);
            Assert.AreEqual(0, resumed.MissingPlanks);
            Assert.AreEqual(100, game.Bridges.Single().Progress);
            Assert.IsTrue(game.GetFlagAtPosition(from).HasPath(Direction.Right));
            Assert.IsFalse(game.Serfs.Any(s => s.BuildingBridge));
            Assert.AreEqual(Serf.State.IdleInStock, game.GetSerf(worker).SerfState);
            Assert.AreEqual(18u, game.GetInventory(stock.Index).GetCountOf(Resource.Type.Plank));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void CancellingAnOrderWithCargoInTransitReturnsTheWholeKit()
    {
        var game = Riverside(3, out var from);
        try
        {
            var bank = game.GetFlagAtPosition(from);
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            stock.SetCountOf(Resource.Type.Plank, 20);
            bool InTransit() => game.Serfs.Any(s => s.SerfState == Serf.State.Transporting &&
                s.TransportedResource == Resource.Type.Plank && s.WalkingDestination == bank.Index);
            while (game.GameTime < 150 && !InTransit()) game.Update();
            Assert.IsTrue(InTransit());
            Assert.AreEqual(0, game.Bridges.Single().Progress);
            Assert.IsTrue(game.DemolishBridge(from, Direction.Right, game.GetPlayer(0)));
            while (game.GameTime < 650) game.Update();
            Assert.AreEqual(20u, stock.GetCountOf(Resource.Type.Plank));
            Assert.IsFalse(game.Serfs.Any(s => s.BuildingBridge));
        }
        finally { game.Close(); }
    }

    static Building OtherSite(Game game, bool preferred)
    {
        var player = game.GetPlayer(0);
        var road = new Road();
        road.Start(game.Map.Position(17, 17));
        for (int i = 0; i < 3; i++) road.Extend(game.Map, Direction.Down);
        var site = game.PlaceBuilding(game.Map.MoveUpLeft(road.EndPosition), Building.Type.Stonecutter, player);
        Assert.IsNotNull(site);
        Assert.IsTrue(game.BuildRoad(road, player));
        Assert.IsTrue(site.SetConstructionPriority(preferred));
        return site;
    }

    [TestMethod, DataRow(2, false), DataRow(3, false), DataRow(2, true), DataRow(3, true)]
    public void ScarcePlanksGoToBridgeUnlessAnotherSiteIsPreferred(int width, bool preferred)
    {
        var game = Riverside(width, out _);
        try
        {
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            var site = OtherSite(game, preferred);
            var span = game.Bridges.Single();
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + (preferred ? 2u : (uint)span.PlankCost));
            while (game.GameTime < 450 && !span.Finished && !site.IsDone) game.Update();
            Assert.AreEqual(preferred, site.IsDone);
            Assert.AreEqual(!preferred, span.Finished);
            Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Resource.Type.Plank));
            stock.SetCountOf(Resource.Type.Plank, 20);
            while (game.GameTime < 950 && (!span.Finished || !site.IsDone)) game.Update();
            Assert.IsTrue(span.Finished && site.IsDone);
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void CancellingTheBridgeReleasesUnshippedPlanks(bool cancel)
    {
        var game = Riverside(2, out var from);
        try
        {
            var player = game.GetPlayer(0);
            var stock = game.GetPlayerInventories(player).Single();
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve + 2);
            var site = OtherSite(game, false);
            Assert.IsTrue(site.OrderWouldSpendReserve(Resource.Type.Plank));
            if (cancel) Assert.IsTrue(game.DemolishBridge(from, Direction.Right, player));
            else Assert.IsTrue(game.DemolishRoad(game.Map.MoveLeft(from), player));
            Assert.IsFalse(site.OrderWouldSpendReserve(Resource.Type.Plank));
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void FreshBoardsAndWarehouseExitUseTheSamePriority(bool preferred)
    {
        var game = Riverside(2, out var from, false);
        try
        {
            var player = game.GetPlayer(0);
            var stock = game.GetPlayerInventories(player).Single();
            stock.SetCountOf(Resource.Type.Plank, Player.SawmillPlankReserve);
            var site = OtherSite(game, preferred);
            var origin = game.GetFlag(stock.Flag);
            var bank = game.GetFlagAtPosition(from);
            while (game.GameTime < 150 && (!origin.HasTransporter(Direction.Down) ||
                !origin.HasTransporter(Direction.Right))) game.Update();
            Assert.IsTrue(game.BuildBridge(from, Direction.Right, player));
            site.SetPriorityInStock(0, 254);
            Assert.IsTrue(origin.DropResource(Resource.Type.Plank, 0));
            origin.Update();
            uint first = preferred ? site.FlagIndex : bank.Index;
            Assert.AreEqual(first, origin.GetResourceDestinationAtSlot(0));
            stock.SetCountOf(Resource.Type.Plank, 10);
            stock.AddToQueue(Resource.Type.Plank, preferred ? bank.Index : site.FlagIndex);
            stock.AddToQueue(Resource.Type.Plank, first);
            var good = Resource.Type.None;
            uint target = 0;
            stock.GetResourceFromQueue(ref good, ref target, forTransport: true);
            Assert.AreEqual(first, target);
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void BuildersAtTheSameGateRespectBridgeAndManualPriority(bool preferred)
    {
        var game = Riverside(2, out var from, false);
        try
        {
            var site = OtherSite(game, preferred);
            Assert.IsTrue(game.SendSerfToFlag(game.GetFlag(site.FlagIndex), Serf.Type.Builder));
            Assert.IsTrue(game.BuildBridge(from, Direction.Right, game.GetPlayer(0)));
            var bank = game.GetFlagAtPosition(from);
            Serf first = null;
            while (game.GameTime < 180 && first == null)
            {
                game.Update();
                first = game.Serfs.FirstOrDefault(s => s.SerfType == Serf.Type.Builder &&
                    s.SerfState == Serf.State.LeavingBuilding);
            }
            Assert.IsNotNull(first);
            Assert.AreEqual(!preferred, first.OnBridgeAssignment(bank));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SharedFlagStillDeliversToTheAdjacentBuilding()
    {
        var game = Riverside(2, out var from);
        try
        {
            var bank = game.GetFlagAtPosition(from);
            var stock = game.GetPlayerInventories(game.GetPlayer(0)).Single();
            stock.SetCountOf(Resource.Type.Plank, 20);
            Assert.IsTrue(game.BuildBuilding(game.Map.MoveUpLeft(from), Building.Type.Lumberjack, game.GetPlayer(0)));
            while (game.GameTime < 1000 && (!bank.Building.IsDone || !game.Bridges.Single().Finished)) game.Update();
            Assert.IsTrue(bank.Building.IsDone);
            Assert.IsTrue(game.Bridges.Single().Finished);
            Assert.AreEqual(18u - Building.ConstructionInfos[(int)Building.Type.Lumberjack].Planks,
                stock.GetCountOf(Resource.Type.Plank));
        }
        finally { game.Close(); }
    }
}
