using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;

namespace Wimpeltal.Test.Core
{
    /// <summary>
    /// 2.3.77, package I1: watching after the own castle fell. Rule (Game.TakesOrders):
    /// a person whose realm is out gives no more orders on the map, the same as a realm
    /// without a castle before its founding. No building, flag, road, demolition,
    /// geologist, attack, patrol, road merge or carrier promotion. What still stands
    /// keeps working until it is taken; the game menu (settings, statistics, save,
    /// quit, speed) stays. AI realms are not affected.
    ///
    /// Before 2.3.77 (I1) the realm kept HasCastle, so Core still let it build on its
    /// remaining land, demolish, send geologists and attack.
    /// </summary>
    [TestClass]
    public class WatchingAfterDefeatTests
    {
        const string Seed = "8667715887436237";

        sealed class Orders
        {
            public List<uint> Sites = [], FlagSites = [], Roads = [], Survey = [];
            public List<uint> Buildings = [];
        }

        // What the human could still order before the castle fell (the same game state
        // minus the castle), so every check below has a real target.
        static Orders Collect(Game game, Player human)
        {
            var orders = new Orders();
            var map = game.Map;
            for (uint pos = 0; pos < map.TileCount; pos++)
            {
                if (!map.HasOwner(pos) || map.GetOwner(pos) != human.Index) continue;
                if (orders.Sites.Count < 20 && game.CanBuildBuilding(pos, Building.Type.Lumberjack, human)) orders.Sites.Add(pos);
                if (orders.FlagSites.Count < 20 && game.CanBuildFlag(pos, human)) orders.FlagSites.Add(pos);
                if (orders.Roads.Count < 20 && game.CanDemolishRoad(pos, human)) orders.Roads.Add(pos);
                if (orders.Survey.Count < 5 && game.CanSurvey(pos)) orders.Survey.Add(pos);
            }
            orders.Buildings = game.GetPlayerBuildings(human)
                .Where(b => b.BuildingType != Building.Type.Castle && !b.IsBurning && b.Position < map.TileCount)
                .Select(b => b.Position).ToList();
            return orders;
        }

        static (Game Game, Player Human, Orders Before) Eliminate()
        {
            var game = HeadlessGame.Create(Seed, playerCount: 3);
            for (int updates = 0; game.GameTime < 900 && updates < 60_000; ++updates)
                game.Update();
            var human = game.GetPlayer(0);
            human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            human.AI = null;
            Assert.IsTrue(game.TakesOrders(human), "A person with a castle gives orders.");
            var before = Collect(game, human);
            Assert.IsNotEmpty(before.Sites, "Free sites on the own land before the castle falls.");
            Assert.IsNotEmpty(before.FlagSites);
            Assert.IsNotEmpty(before.Buildings, "The AI built for the realm before the person took over.");
            Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
            Assert.IsTrue(game.IsRealmEliminated(human));
            Assert.IsTrue(human.HasCastle, "HasCastle stays: the realm founded its castle once.");
            return (game, human, before);
        }

        static void AssertNoOrders(Game game, Player human, Orders before, string when)
        {
            Assert.IsFalse(game.TakesOrders(human), when);
            foreach (var pos in before.Sites)
            {
                Assert.IsFalse(game.CanBuildBuilding(pos, Building.Type.Lumberjack, human), $"{when}: site {pos}");
                Assert.IsFalse(game.BuildBuilding(pos, Building.Type.Lumberjack, human), $"{when}: build {pos}");
            }
            foreach (var pos in before.FlagSites)
                Assert.IsFalse(game.BuildFlag(pos, human), $"{when}: flag {pos}");
            foreach (var pos in before.Roads)
                Assert.IsFalse(game.DemolishRoad(pos, human), $"{when}: road {pos}");
            foreach (var pos in before.Survey)
                Assert.AreNotEqual(Game.SurveyResult.Sent, game.OrderSurvey(human, pos, true, out _), $"{when}: survey {pos}");
            foreach (var building in before.Buildings.Select(game.GetBuildingAtPosition)
                .Where(b => b is { IsBurning: false } && b.Player == human.Index))
            {
                Assert.IsFalse(building.CanSendPatrol(human), $"{when}: patrol {building.BuildingType}");
                Assert.IsFalse(game.DemolishBuilding(building.Position, human), $"{when}: demolish {building.BuildingType}");
                Assert.IsNull(FlagDemolition.TargetAt(game.GetFlag(building.FlagIndex), human), $"{when}: demolish via flag");
            }
            foreach (var flag in game.GetPlayerFlags(human))
            {
                Assert.IsFalse(flag.CanMergeNearbyPaths(), $"{when}: merge");
                if (game.Map.GetOwner(flag.Position) == human.Index)
                    Assert.IsFalse(game.CanDemolishFlag(flag.Position, human), $"{when}: remove flag");
            }
            foreach (var enemy in game.Players.Where(p => p != human).SelectMany(game.GetPlayerBuildings))
                Assert.IsFalse(human.CanAttackBuilding(enemy), $"{when}: attack");
            foreach (var serf in game.GetPlayerSerfs(human))
                foreach (var house in game.GetPlayerBuildings(human, Building.Type.Residence))
                    Assert.IsFalse(serf.TryQueueCarrierPromotion(human, house), $"{when}: promote");
            var road = new Road();
            if (game.GetPlayerFlags(human).FirstOrDefault() is { } start)
            {
                road.Start(start.Position);
                road.Extend(game.Map, Direction.Right);
                Assert.IsFalse(game.BuildRoad(road, human, false, splitAtEnd: true), $"{when}: road");
            }
        }

        [TestMethod]
        public void APersonWhoseCastleFellGivesNoMoreOrders()
        {
            var (game, human, before) = Eliminate();
            Game loaded = null;
            try
            {
                int buildings = game.GetPlayerBuildings(human).Count();
                Assert.IsTrue(before.Buildings.Select(game.GetBuildingAtPosition)
                    .Any(b => b is { IsBurning: false } && b.Player == human.Index), "Own buildings still stand.");
                AssertNoOrders(game, human, before, "right after the castle fell");
                Assert.AreEqual(buildings, game.GetPlayerBuildings(human).Count(), "Nothing was built or demolished.");

                // The rivals keep their orders; the realm's buildings keep working.
                foreach (var rival in game.Players.Where(p => p != human))
                    Assert.IsTrue(game.TakesOrders(rival), rival.Index.ToString());
                for (int updates = 0; game.GameTime < 1200 && updates < 60_000; ++updates)
                    game.Update();
                AssertNoOrders(game, human, before, "five minutes later");

                // Saving and loading keeps the rule (derived from the buildings, format 2).
                using var save = new MemoryStream();
                GameSave.Write(save, game);
                save.Position = 0;
                loaded = HeadlessGame.Load(save);
                AssertNoOrders(loaded, loaded.GetPlayer(0), before, "after loading");
            }
            finally
            {
                loaded?.Close();
                game.Close();
            }
        }

        // TakesOrders is the O(1) form of !IsRealmEliminated for people; AI realms
        // always keep their orders (their behaviour after a lost castle is measured).
        [TestMethod]
        public void TakesOrdersMatchesTheEliminationRuleAndSparesTheAi()
        {
            var (game, human, _) = Eliminate();
            try
            {
                for (int updates = 0; game.GameTime < 1500 && updates < 80_000; ++updates)
                {
                    game.Update();
                    if (updates % 500 != 0) continue;
                    foreach (var player in game.Players)
                        Assert.AreEqual(player.IsAI || !game.IsRealmEliminated(player), game.TakesOrders(player),
                            $"player {player.Index} at {game.GameTime}");
                }

                var ai = game.GetPlayer(1);
                Assert.IsTrue(ai.IsAI);
                Assert.IsTrue(game.DemolishBuilding(ai.CastlePosition, ai));
                Assert.IsTrue(game.IsRealmEliminated(ai));
                Assert.IsTrue(game.TakesOrders(ai), "An AI realm without a castle is not restricted.");
                Assert.IsFalse(game.TakesOrders(human));

                using var save = new MemoryStream();
                GameSave.Write(save, game);
                save.Position = 0;
                var loaded = HeadlessGame.Load(save);
                try
                {
                    foreach (var player in loaded.Players)
                        Assert.AreEqual(player.IsAI || !loaded.IsRealmEliminated(player), loaded.TakesOrders(player),
                            $"after loading: player {player.Index}");
                    Assert.IsFalse(loaded.TakesOrders(loaded.GetPlayer(0)));
                }
                finally { loaded.Close(); }
            }
            finally { game.Close(); }
        }

        // R2 item 5: a network request to merge paths names a flag. Before R2 any
        // player (also one whose realm is out) could merge on another realm's flags;
        // the guard in Flag.MergeNearbyPaths asks the flag owner's TakesOrders only.
        [TestMethod]
        public void OnlyTheOwnerWhoTakesOrdersMergesPathsOverTheNetwork()
        {
            var game = HeadlessGame.Create(Seed, playerCount: 3);
            try
            {
                for (int updates = 0; game.GameTime < 1200 && updates < 80_000; ++updates)
                {
                    game.Update();
                    if (game.GameTime >= 600 && updates % 25 == 0 &&
                        game.Flags.Any(f => f != null && f.CanMergeNearbyPaths())) break;
                }
                var human = game.GetPlayer(0);
                human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                human.AI = null;
                var rival = game.GetPlayer(1);

                // A flag of the rival: the human may not touch it.
                foreach (var flag in game.GetPlayerFlags(rival).Take(10))
                {
                    var order = Wimpeltal.Network.UserActionData.CreateMergePathsUserAction(1, game, flag.Position);
                    Assert.AreEqual(Wimpeltal.Network.ResponseType.BadRequest, order.ApplyToGame(game, human.Index), $"flag {flag.Position}");
                }

                // A flag where the AIs left a merge possible (this seed has one): the
                // foreign sender is refused and the paths stay; the owner merges.
                var mergeable = game.Flags.FirstOrDefault(f => f != null && f.CanMergeNearbyPaths());
                Assert.IsNotNull(mergeable, "No mergeable flag in this game.");
                {
                    var owner = game.GetPlayer(mergeable.Player);
                    var stranger = game.Players.First(p => p != owner);
                    var order = Wimpeltal.Network.UserActionData.CreateMergePathsUserAction(1, game, mergeable.Position);
                    Assert.AreEqual(Wimpeltal.Network.ResponseType.BadRequest, order.ApplyToGame(game, stranger.Index));
                    Assert.IsTrue(mergeable.CanMergeNearbyPaths(), "The stranger changed nothing.");
                    Assert.AreEqual(Wimpeltal.Network.ResponseType.Ok, order.ApplyToGame(game, owner.Index));
                }

                // The own flags of a realm that is out: refused as well.
                var own = game.GetPlayerFlags(human).Select(f => f.Position).ToList();
                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
                var left = own.Where(pos => game.GetFlagAtPosition(pos) is { } f && f.Player == human.Index).ToList();
                Assert.IsNotEmpty(left, "Flags of the realm stand after the fall.");
                foreach (var pos in left)
                {
                    var order = Wimpeltal.Network.UserActionData.CreateMergePathsUserAction(1, game, pos);
                    Assert.AreEqual(Wimpeltal.Network.ResponseType.BadRequest, order.ApplyToGame(game, human.Index), $"own flag {pos}");
                }
            }
            finally { game.Close(); }
        }

        // The site classification the panel and the overlay read: nothing to build.
        [TestMethod]
        public void TheBuildSiteOverlayIsEmptyWhileWatching()
        {
            var (game, human, before) = Eliminate();
            try
            {
                foreach (var pos in before.Sites.Take(3))
                    Assert.AreEqual(Interface.BuildPossibility.None, Interface.ClassifyBuildSite(game, pos, human));
            }
            finally { game.Close(); }
        }

        // ---- R3-Core item 2: every gate of the rule on its own ----
        //
        // The tests above take a finished castle away. That also takes its land, its store
        // and its roads, so an order may be refused for that reason, and in the third review
        // nine gates could be removed with the suite still green. Below, the castle of the
        // person (blue) is still being built when it falls: a castle site has no land update
        // and keeps its store (Building.BurnUp), so land, roads and flags stay. The burning
        // castle is no longer a source of geologists (Game.SurveyStocks): the survey test
        // therefore asks for the gate's own answer, Blocked, not just "not sent".
        // Each test first gives the order while the castle stands (positive control), then
        // the same order on a target that is still there after the fall, and asks the gated
        // call itself. Red is a second person who goes on giving orders.
        sealed class Flat
        {
            internal Game Game { get; }
            internal Map Map => Game.Map;
            internal Player Blue { get; }
            internal Player Red { get; }

            internal Flat()
            {
                var map = new Map(new MapGeometry(3), null);
                map.InitTiles(new FlatGrassMapGenerator(map));
                Game = new Game(map, new global::Wimpeltal.Random(Seed));
                Game.CreateBuilding(0);
                Game.CreateFlag(0);
                Game.CreateSerf(0);
                Blue = Game.InsertPlayer(0, 0, 10);
                Red = Game.InsertPlayer(1, 0, 10);
                Blue.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                Red.InitView(PlayerInfo.PlayerColors[1], PlayerFace.YouRed);
                Game.InitKnights();
                Assert.IsTrue(Game.BuildCastle(Map.Position(16, 16), Blue));
                Assert.IsTrue(Game.BuildCastle(Map.Position(36, 16), Red));
                Assert.IsTrue(Game.TakesOrders(Blue));
                Assert.IsFalse(Blue.IsAI);
            }

            internal void CastleFalls()
            {
                Assert.IsTrue(Game.DemolishBuilding(Blue.CastlePosition, Blue));
                Assert.IsTrue(Game.IsRealmEliminated(Blue));
                Assert.IsFalse(Game.TakesOrders(Blue), "Blue only watches.");
                Assert.IsTrue(Game.TakesOrders(Red), "Red goes on.");
            }

            internal bool Owns(Player player, uint pos) => Map.HasOwner(pos) && Map.GetOwner(pos) == player.Index;

            // Tiles of the player's land in a box, row by row.
            internal IEnumerable<uint> Land(Player player, uint x0, uint x1, uint y0, uint y1)
            {
                for (uint y = y0; y <= y1; ++y)
                    for (uint x = x0; x <= x1; ++x)
                        if (Owns(player, Map.Position(x, y)))
                            yield return Map.Position(x, y);
            }

            internal Building Ready(uint x, uint y, Building.Type type, Player owner, int knights = 0)
            {
                var building = Game.PlaceBuilding(Map.Position(x, y), type, owner);
                Assert.IsNotNull(building, type.ToString());
                while (!building.IsDone)
                    building.BuildProgress();
                if (knights > 0)
                {
                    building.SetOccupied();
                    for (int i = 0; i < knights; ++i)
                    {
                        var knight = Game.CreateSerf();
                        knight.Player = owner.Index;
                        knight.InitDefendingKnight(building);
                        building.PlaceKnight(knight.Index);
                        Game.AddKnight(knight);
                    }
                }
                return building;
            }

            // A straight road to the right from one flag to another three tiles away.
            internal Road RoadRight(uint start, int length)
            {
                var road = new Road();
                road.Start(start);
                for (int i = 0; i < length; ++i)
                    road.Extend(Map, Direction.Right);
                return road;
            }
        }

        [TestMethod]
        public void GateBuild_CanPlayerBuildRefusesTheWatcherOnHisOwnFreeLand()
        {
            var w = new Flat();
            try
            {
                var sites = w.Land(w.Blue, 8, 13, 9, 13).Where(pos => w.Game.CanPlayerBuild(pos, w.Blue) &&
                    w.Game.CanBuildBuilding(pos, Building.Type.Lumberjack, w.Blue)).Take(2).ToList();
                Assert.HasCount(2, sites, "Free sites on blue's land.");
                Assert.IsTrue(w.Game.BuildBuilding(sites[0], Building.Type.Lumberjack, w.Blue), "Control: blue builds.");

                w.CastleFalls();
                Assert.IsTrue(w.Owns(w.Blue, sites[1]), "The land is still blue's.");
                Assert.IsFalse(w.Game.CanPlayerBuild(sites[1], w.Blue));
                Assert.IsFalse(w.Game.CanBuildBuilding(sites[1], Building.Type.Lumberjack, w.Blue));
                Assert.IsFalse(w.Game.BuildBuilding(sites[1], Building.Type.Lumberjack, w.Blue));
                Assert.IsNull(w.Game.GetBuildingAtPosition(sites[1]));
            }
            finally { w.Game.Close(); }
        }

        [TestMethod]
        public void GateFlag_TheWatcherKeepsHisLoneFlags()
        {
            var w = new Flat();
            try
            {
                var tiles = w.Land(w.Blue, 8, 13, 9, 13).Where(pos => w.Game.CanBuildFlag(pos, w.Blue)).ToList();
                uint first = tiles[0], second = tiles.First(pos => w.Map.Distance(pos, first) > 2);
                Assert.IsTrue(w.Game.BuildFlag(first, w.Blue));
                Assert.IsTrue(w.Game.BuildFlag(second, w.Blue));
                Assert.IsTrue(w.Game.CanDemolishFlag(first, w.Blue), "Control: blue removes his lone flag.");
                Assert.IsTrue(w.Game.DemolishFlag(first, w.Blue));
                Assert.AreEqual(Map.Object.None, w.Map.GetObject(first));

                w.CastleFalls();
                Assert.AreEqual(Map.Object.Flag, w.Map.GetObject(second));
                Assert.AreEqual(0u, w.Map.Paths(second), "A lone flag.");
                Assert.IsTrue(w.Owns(w.Blue, second));
                Assert.IsFalse(w.Game.CanDemolishFlag(second, w.Blue));
                Assert.IsFalse(w.Game.DemolishFlag(second, w.Blue));
                Assert.AreEqual(Map.Object.Flag, w.Map.GetObject(second), "The flag stays.");
            }
            finally { w.Game.Close(); }
        }

        [TestMethod]
        public void GateRoad_BuildRoadRefusesTheWatcherBetweenHisOwnFlags()
        {
            var w = new Flat();
            try
            {
                uint a = w.Map.Position(9, 10), b = w.Map.Position(12, 10);
                uint c = w.Map.Position(9, 13), d = w.Map.Position(12, 13);
                foreach (var pos in new[] { a, b, c, d })
                {
                    Assert.IsTrue(w.Owns(w.Blue, pos), $"tile {pos}");
                    Assert.IsTrue(w.Game.BuildFlag(pos, w.Blue), $"flag {pos}");
                }
                Assert.IsTrue(w.Game.BuildRoad(w.RoadRight(a, 3), w.Blue), "Control: blue builds a road.");
                Assert.AreNotEqual(0u, w.Map.Paths(a));

                w.CastleFalls();
                Assert.IsFalse(w.Game.BuildRoad(w.RoadRight(c, 3), w.Blue));
                Assert.AreEqual(0u, w.Map.Paths(c), "No road was laid.");
                Assert.AreEqual(0u, w.Map.Paths(d));
            }
            finally { w.Game.Close(); }
        }

        // A flag set next to a road whose two tiles touch it can take the road over (Flag.MergeNearbyPaths).
        [TestMethod]
        public void GateMerge_MergeNearbyPathsRefusesTheWatcher()
        {
            var w = new Flat();
            try
            {
                var mergeable = new List<Flag>();
                foreach (uint row in new uint[] { 10, 13 })
                {
                    uint a = w.Map.Position(8, row), b = w.Map.Position(13, row);
                    Assert.IsTrue(w.Game.BuildFlag(a, w.Blue) && w.Game.BuildFlag(b, w.Blue), $"flags in row {row}");
                    Assert.IsTrue(w.Game.BuildRoad(w.RoadRight(a, 5), w.Blue), $"road in row {row}");
                    var flag = Enumerable.Range(9, 4).SelectMany(x => new[] { w.Map.Position((uint)x, row + 1), w.Map.Position((uint)x, row - 1) })
                        .Where(pos => w.Game.CanBuildFlag(pos, w.Blue))
                        .Select(pos => w.Game.BuildFlag(pos, w.Blue) ? w.Game.GetFlagAtPosition(pos) : null)
                        .FirstOrDefault(f => f != null && f.CanMergeNearbyPaths());
                    Assert.IsNotNull(flag, $"A flag beside the road in row {row}.");
                    mergeable.Add(flag);
                }
                if (System.Environment.GetEnvironmentVariable("WIMPELTAL_MERGE_SAVE") is { } path)
                    Assert.IsTrue(GameStore.Instance.Save(path, w.Game));
                Assert.IsTrue(mergeable[0].MergeNearbyPaths(), "Control: blue merges.");
                Assert.IsFalse(mergeable[0].MergeNearbyPaths(), "Cannot commit the same connection twice.");
                Assert.AreNotEqual(0u, w.Map.Paths(mergeable[0].Position));

                w.CastleFalls();
                Assert.AreEqual(0u, w.Map.Paths(mergeable[1].Position));
                Assert.IsFalse(mergeable[1].CanMergeNearbyPaths());
                Assert.IsFalse(mergeable[1].MergeNearbyPaths());
                Assert.AreEqual(0u, w.Map.Paths(mergeable[1].Position), "The road was not taken over.");
            }
            finally { w.Game.Close(); }
        }

        [TestMethod]
        public void GateSurvey_OrderSurveyRefusesTheWatcher()
        {
            var w = new Flat();
            try
            {
                var targets = w.Land(w.Blue, 8, 13, 9, 13).Where(w.Game.CanSurvey).ToList();
                uint first = targets[0], second = targets.Last();
                Assert.AreEqual(Game.SurveyResult.Sent, w.Game.OrderSurvey(w.Blue, first, true, out var geologist),
                    "Control: blue sends a geologist.");
                Assert.IsNotNull(geologist);

                w.CastleFalls();
                Assert.IsTrue(w.Owns(w.Blue, second) && w.Game.CanSurvey(second), "The target is still there.");
                Assert.AreEqual(Game.SurveyResult.Blocked, w.Game.OrderSurvey(w.Blue, second, true, out var none),
                    "The watcher's order ends at the gate.");
                Assert.IsNull(none);
            }
            finally { w.Game.Close(); }
        }

        // An enemy post at the front next to blue's land (Player.CanAttackBuilding).
        [TestMethod]
        public void GateAttack_CanAttackBuildingRefusesTheWatcher()
        {
            var w = new Flat();
            try
            {
                var post = w.Ready(26, 16, Building.Type.Hut, w.Red, knights: 1);
                post.ThreatLevel = Building.Front;
                Assert.IsTrue(w.Blue.CanAttackBuilding(post), "Control: blue may attack the post.");

                w.CastleFalls();
                Assert.IsTrue(post.IsDone && post.IsActive && !post.IsBurning && post.ThreatLevel == Building.Front);
                Assert.IsTrue(w.Land(w.Blue, 17, 26, 12, 20).Any(), "Blue's border is still next to the post.");
                Assert.IsFalse(w.Blue.CanAttackBuilding(post));
            }
            finally { w.Game.Close(); }
        }

        // A tower of blue with two knights can send one on patrol (Building.CanSendPatrol).
        [TestMethod]
        public void GatePatrol_CanSendPatrolRefusesTheWatcher()
        {
            var w = new Flat();
            try
            {
                var control = w.Ready(10, 10, Building.Type.Tower, w.Blue, knights: 2);
                var tower = w.Ready(11, 13, Building.Type.Tower, w.Blue, knights: 2);
                Assert.IsTrue(control.CanSendPatrol(w.Blue), "Control: blue may send a patrol.");
                Assert.IsTrue(control.TrySendPatrol(w.Blue));
                Assert.IsTrue(tower.CanSendPatrol(w.Blue));

                w.CastleFalls();
                Assert.IsTrue(tower.IsDone && !tower.IsBurning && tower.ManualPatrolSize > 0, "The tower and its knights are still there.");
                Assert.IsFalse(tower.CanSendPatrol(w.Blue));
                Assert.IsFalse(tower.TrySendPatrol(w.Blue));
                Assert.IsFalse(tower.ManualPatrolActive);
            }
            finally { w.Game.Close(); }
        }

        // R3-Core item 5: a lone flag (no roads) is removed only by its owner, and only while he
        // gives orders. Before, Game.CanDemolishFlag said yes for any lone flag before it asked who
        // owns it (the network path asked the owner, the Core rule did not).
        [TestMethod]
        public void ALoneFlagIsRemovedOnlyByItsOwnerWhoGivesOrders()
        {
            var w = new Flat();
            try
            {
                uint blueFlag = w.Land(w.Blue, 8, 13, 9, 13).First(pos => w.Game.CanBuildFlag(pos, w.Blue));
                uint redFlag = w.Land(w.Red, 30, 34, 9, 13).First(pos => w.Game.CanBuildFlag(pos, w.Red));
                Assert.IsTrue(w.Game.BuildFlag(blueFlag, w.Blue));
                Assert.IsTrue(w.Game.BuildFlag(redFlag, w.Red));
                Assert.AreEqual(0u, w.Map.Paths(redFlag));

                // Another player's lone flag: refused, also through DemolishFlag.
                Assert.IsFalse(w.Game.CanDemolishFlag(redFlag, w.Blue), "Blue may not remove red's flag.");
                Assert.IsFalse(w.Game.DemolishFlag(redFlag, w.Blue));
                Assert.AreEqual(Map.Object.Flag, w.Map.GetObject(redFlag));
                // Counter-cases: each owner may remove his own lone flag.
                Assert.IsTrue(w.Game.CanDemolishFlag(redFlag, w.Red));
                Assert.IsTrue(w.Game.CanDemolishFlag(blueFlag, w.Blue));

                w.CastleFalls();
                Assert.IsFalse(w.Game.CanDemolishFlag(blueFlag, w.Blue), "The watcher keeps his own lone flag.");
                Assert.IsFalse(w.Game.CanDemolishFlag(redFlag, w.Blue));
                Assert.IsTrue(w.Game.CanDemolishFlag(redFlag, w.Red), "Red still gives orders.");
            }
            finally { w.Game.Close(); }
        }

        // Counter-case kept by the rule (comment in Game.CanDemolishFlag): a lone flag of the
        // watcher that stands on land another realm took may still be cleared for its owner.
        // (Building.BurnUp asks for that cleanup, but there the flag is still linked to the
        // burning building and is refused for that reason; the land takeover removes such
        // flags by other routes.) The realm that took the land may not remove it with that
        // order (item 5; before, any lone flag passed).
        [TestMethod]
        public void ALoneFlagOfTheWatcherOnTakenLandMayStillBeCleared()
        {
            var w = new Flat();
            try
            {
                uint flag = w.Land(w.Blue, 8, 13, 9, 13).First(pos => w.Game.CanBuildFlag(pos, w.Blue));
                Assert.IsTrue(w.Game.BuildFlag(flag, w.Blue));

                w.CastleFalls();
                Assert.IsFalse(w.Game.CanDemolishFlag(flag, w.Blue), "On his own land the watcher keeps it.");
                w.Map.SetOwner(flag, w.Red.Index);
                Assert.AreEqual(0u, w.Map.Paths(flag), "A lone flag.");
                Assert.IsTrue(w.Game.CanDemolishFlag(flag, w.Blue), "On taken land it may go.");
                Assert.IsFalse(w.Game.CanDemolishFlag(flag, w.Red), "Not by the realm that took the land.");
            }
            finally { w.Game.Close(); }
        }

        // A carrier on a road next to a finished residence may be promoted (Serf.TryQueueCarrierPromotion).
        // The road scenario of CarrierPromotionTests, with a castle site for its person.
        [TestMethod]
        public void GatePromotion_TryQueueCarrierPromotionRefusesTheWatcher()
        {
            foreach (bool fallen in new[] { false, true })
            {
                var scenario = new CarrierPromotionTests.Scenario();
                var game = scenario.Game;
                var player = scenario.Player;
                // The scenario's player is bare; make it a person in the game (as Game.InsertPlayer does).
                player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                player.Init(0, 10);
                Assert.IsTrue(player.IsInGame && !player.IsAI);
                game.InitKnights();
                Assert.IsTrue(game.BuildCastle(game.Map.Position(44, 40), player));
                var carrier = scenario.AddCarrier(1);
                scenario.FinishResidence();
                Assert.AreSame(scenario.Residence, carrier.FindTrainingResidence(), "A residence to train in.");
                Assert.IsTrue(game.TakesOrders(player));
                if (fallen)
                {
                    Assert.IsTrue(game.DemolishBuilding(player.CastlePosition, player));
                    Assert.IsFalse(game.TakesOrders(player));
                    Assert.AreSame(scenario.Residence, carrier.FindTrainingResidence(), "Road and residence are still there.");
                }
                Assert.AreEqual(!fallen, carrier.TryQueueCarrierPromotion(player, scenario.Residence),
                    fallen ? "The watcher promotes nobody." : "Control: the carrier is promoted.");
                Assert.AreEqual(!fallen, scenario.Residence.HasTrainingCarrier);
            }
        }
    }
}
