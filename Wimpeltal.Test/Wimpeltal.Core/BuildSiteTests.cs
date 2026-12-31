using System;
using System.IO;
using System.Reflection;
using Wimpeltal.Render;
using Wimpeltal.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class BuildSiteTests
    {
        [TestMethod]
        public void StonecutterCanApproachFromTheOnlyFreeSide()
        {
            var (game, _, origin) = CreateSite();
            var worker = game.CreateSerf(1);
            worker.Position = origin;
            var map = game.Map;
            var rock = map.PositionAddSpirally(origin, 19);
            map.SetObject(rock, Map.Object.Stone7, -1);
            foreach (var direction in DirectionCycleCW.CreateDefault())
                map.SetObject(map.Move(rock, direction), Map.Object.Sandstone0, -1);
            Assert.AreEqual(0, worker.FindHarvestSite(1, false));
            var open = map.MoveLeft(rock);
            map.SetObject(open, Map.Object.None, -1);
            int index = worker.FindHarvestSite(1, false);
            Assert.AreEqual(open, map.PositionAddSpirally(origin, (uint)index));
            game.HarvestRulesV18 = false;
            Assert.AreEqual(0, worker.FindHarvestSite(index, false));
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void SparseHarvestDoesNotDependOnLuckyFirstProbe(bool logging)
        {
            var (game, _, origin) = CreateSite();
            var worker = game.CreateSerf(1);
            worker.Position = origin;
            var map = game.Map;
            var work = map.PositionAddSpirally(origin, 19);
            var resource = logging ? work : map.MoveUpLeft(work);
            Assert.AreEqual(0, worker.FindHarvestSite(1, logging));
            map.SetObject(resource, logging ? Map.Object.Pine7 : Map.Object.Stone7, -1);
            for (int first = 1; first <= 128; first++)
                Assert.AreEqual(19, worker.FindHarvestSite(first, logging));
            game.HarvestRulesV18 = false;
            Assert.AreEqual(0, worker.FindHarvestSite(20, logging));
            Assert.AreEqual(19, worker.FindHarvestSite(19, logging));
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void ConstructionGaugesUseOwnReservesOnlyWithoutDemand()
        {
            var (game, player, position) = CreateSite();
            var store = game.CreateInventory(1);
            store.Player = player.Index;
            var other = game.CreateInventory(2);
            other.Player = game.InsertPlayer(1, 0, 0).Index;
            other.SetCountOf(Resource.Type.Stone, 20);
            int[] Levels() => PopupBox.ProductionLevels(player, false)[^2..];
            CollectionAssert.AreEqual(new[] { -1, -1 }, Levels());
            store.SetCountOf(Resource.Type.Plank, 4);
            store.SetCountOf(Resource.Type.Stone, 3);
            CollectionAssert.AreEqual(new[] { 50, 50 }, Levels());
            store.SetCountOf(Resource.Type.Plank, 12);
            store.SetCountOf(Resource.Type.Stone, 6);
            CollectionAssert.AreEqual(new[] { 100, 100 }, Levels());
            var site = game.PlaceBuilding(position, Building.Type.Lumberjack, player);
            Assert.IsNotNull(site);
            CollectionAssert.AreEqual(new[] { 0, 100 }, Levels());
            while (!site.IsDone) site.BuildProgress();
            CollectionAssert.AreEqual(new[] { 100, 100 }, Levels());
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void FoundingCastleCompletesAfter228ConstructionUpdates()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map);
            var player = game.InsertPlayer(0, 0, 10);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            uint tile = map.Position(8, 8);
            Assert.IsTrue(game.BuildCastle(tile, player));
            var castle = game.GetBuildingAtPosition(tile);
            for (int i = 0; i < 227; i++) game.Update();
            Assert.IsFalse(castle.IsDone);
            game.Update();
            Assert.IsTrue(castle.IsDone);
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void BuilderCadenceKeepsFractionThroughPauseFastForwardAndRollover()
        {
            Assert.AreEqual(0, Serf.BuilderWorkTicks(12, 12));
            foreach (var step in new[] { 1, 2, 4, 8, 16, 32 })
            {
                int work = 0;
                for (int tick = 65413; tick < 65413 + 320; tick += step)
                    work += Serf.BuilderWorkTicks((ushort)tick, (ushort)(tick + step));
                Assert.AreEqual(360, work);
            }
        }

        [TestMethod]
        public void TerrainThatOnlyFitsASmallBuildingUsesTheSmallMarker()
        {
            var (game, player, position) = CreateSite();
            Assert.AreEqual(Interface.BuildPossibility.Castle, Interface.ClassifyBuildSite(game, position, player));

            for (uint i = 0; i < 7; i++)
                game.Map.SetOwner(game.Map.PositionAddSpirally(position, i), player.Index);

            var state = (PlayerState)typeof(Player).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player);
            state.HasCastle = true;
            Assert.AreEqual(Interface.BuildPossibility.Large, Interface.ClassifyBuildSite(game, position, player));
            Assert.IsTrue(game.CanBuildBuilding(position, Building.Type.TrainingArena, player));
            var large = PopupBox.ConstructionChoices(game, position, player).Split(',');
            CollectionAssert.Contains(large, "Brewery");
            CollectionAssert.Contains(large, "Tavern");
            CollectionAssert.Contains(large, "cost:Stock:4:3");
            Assert.AreEqual(Interface.BuildSiteMarker(Interface.BuildPossibility.Castle),
                Interface.BuildSiteMarker(Interface.BuildPossibility.Large));

            game.Map.SetObject(game.Map.MoveLeft(position), Map.Object.Stone0, -1);
            Assert.IsFalse(game.CanBuildLarge(position));
            Assert.IsTrue(game.CanBuildBuilding(position, Building.Type.Residence, player));
            Assert.IsFalse(game.CanBuildBuilding(position, Building.Type.TrainingArena, player));
            var small = PopupBox.ConstructionChoices(game, position, player).Split(',');
            CollectionAssert.DoesNotContain(small, "Brewery");
            CollectionAssert.DoesNotContain(small, "Tavern");
            CollectionAssert.Contains(small, "cost:Tavern:4:2"); // Shown for unavailable buildings too.
            Assert.AreEqual(Interface.BuildPossibility.Small, Interface.ClassifyBuildSite(game, position, player));
            Assert.AreEqual(48, Interface.BuildSiteMarker(Interface.BuildPossibility.Small));

            game.Map.AddPath(position, Direction.Right);
            Assert.IsFalse(game.CanBuildBuilding(position, Building.Type.Residence, player));
            Assert.AreNotEqual(Interface.BuildPossibility.Small, Interface.ClassifyBuildSite(game, position, player));
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void MiningMenuMatchesOnlyVisibleSurveyStakesOnTheSelectedTile()
        {
            var map = new Map(new MapGeometry(3), null);
            uint site = map.Position(8, 8);
            var terrain = new FlatGrassMapGenerator(map);
            terrain.GetLandscape()[site].TypeUp = Map.Terrain.Tundra0;
            map.InitTiles(terrain);
            var game = new Game(map);
            map = game.Map;
            var player = game.InsertPlayer(0, 0, 10);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(map.Position(12, 12), player));
            for (uint i = 0; i < 7; ++i)
                map.SetOwner(map.PositionAddSpirally(site, i), player.Index);
            map.SetObject(map.MoveLeft(site), Map.Object.SignLargeCoal, -1);
            foreach (var (sign, expected) in new[]
            {
                (Map.Object.SignLargeGold, "GoldMine"), (Map.Object.SignSmallGold, "GoldMine"),
                (Map.Object.SignLargeIron, "IronMine"), (Map.Object.SignSmallIron, "IronMine"),
                (Map.Object.SignLargeCoal, "CoalMine"), (Map.Object.SignSmallCoal, "CoalMine"),
                (Map.Object.SignLargeStone, "StoneMine"), (Map.Object.SignSmallStone, "StoneMine"),
                (Map.Object.SignEmpty, ""), (Map.Object.None, "")
            })
            {
                map.SetObject(site, sign, -1);
                var choices = PopupBox.ConstructionChoices(game, site, player).Split(',');
                CollectionAssert.Contains(choices, "mine");
                var hints = Array.FindAll(choices, choice => choice.StartsWith("survey:", StringComparison.Ordinal));
                CollectionAssert.AreEqual(expected == "" ? Array.Empty<string>() : new[] { "survey:" + expected }, hints, $"{sign} on {map.GetObject(site)}: {string.Join(",", choices)}");
                foreach (var mine in new[] { "GoldMine", "IronMine", "CoalMine", "StoneMine" })
                    CollectionAssert.Contains(choices, mine);
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void CampaignBuildMenuMatchesLessonsAndEveryCommission()
        {
            var (game, player, castle) = CreateSite();
            try
            {
                player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                game.InitKnights();
                Assert.IsTrue(game.BuildCastle(castle, player));
                uint site = game.Map.Position(16, 16);
                string[] Choices() => PopupBox.ConstructionChoices(game, site, player).Split(',');
                for (int i = 1; i <= GameInfo.GetMissionCount() + 1; i++)
                {
                    int number = i > GameInfo.GetMissionCount() ? GameInfo.TribockMission : i;
                    game.SetGameType((int)Game.GameType.Mission, number - 1);
                    game.StartMissionGoals();
                    string[] choices = Choices();
                    string context = $"Mission {number}";
                    CollectionAssert.Contains(choices, "large", context);
                    CollectionAssert.Contains(choices, "Baker", context);
                    Assert.AreEqual(number == 3, Array.Exists(choices, c => c == "landmark:Baker"), context);
                    CollectionAssert.DoesNotContain(choices, "landmark:SteelSmelter", context);
                    // The flat map has no river. CampaignWarTests also checks the actual seventh map.
                    bool lesson = number is 3 or 5 or 6 or >= 8 and <= 12 || number == 7 && game.MissionRiver.Length > 0;
                    Assert.AreEqual(lesson, game.HasMissionLesson, context);
                    foreach (var (type, first) in new[] { ("Residence", 3), ("TrainingArena", 5), ("Bowyer", 6) })
                        CollectionAssert.Contains(choices, number >= first ? type : "locked:" + type, context);
                    if (game.Project == null) continue;
                    foreach (var design in game.Project.Monuments())
                    {
                        CollectionAssert.Contains(choices, design.Type.ToString(), context);
                        CollectionAssert.Contains(choices,
                            $"project:{design.Type}:{design.Cell}:{design.Recipe.Planks}:{design.Recipe.Stones}:{Uri.EscapeDataString(design.Name)}", context);
                    }
                }
                // Before mission 8 gained an individual commission, all steelworks were special.
                game.SetGameType((int)Game.GameType.Mission, 7);
                game.LoadObjectives(2);
                CollectionAssert.Contains(Choices(), "landmark:SteelSmelter");
                game.SetGameType((int)Game.GameType.OnePlayer, 2);
                game.StartMissionGoals();
                CollectionAssert.DoesNotContain(Choices(), "landmark:Baker");
            }
            finally { game.Close(); }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void LargeSitesPreferMilitaryOnlyAtDefensibleTerritoryEdges()
        {
            var (game, player, castle) = CreateSite();
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(castle, player));
            var map = game.Map;
            uint site = map.Position(0, 0);
            string[] Choices() => PopupBox.ConstructionChoices(game, site, player).Split(',');

            // Exercise the seam too. A frontier can face neutral land or another player.
            for (uint i = 0; i < 37; ++i)
                map.SetOwner(map.PositionAddSpirally(site, i), player.Index);
            CollectionAssert.Contains(Choices(), "large");
            CollectionAssert.DoesNotContain(Choices(), "frontier");
            for (uint i = 7; i < 37; ++i)
            {
                uint edge = map.PositionAddSpirally(site, i);
                map.DeleteOwner(edge);
                CollectionAssert.Contains(Choices(), "frontier");
                map.SetOwner(edge, 1);
                CollectionAssert.Contains(Choices(), "frontier");
                map.SetOwner(edge, player.Index);
            }
            map.DeleteOwner(map.MoveLeft(map.MoveLeft(site)));
            map.SetObject(map.MoveUp(site), Map.Object.Stone0, -1);
            CollectionAssert.Contains(Choices(), "small");
            CollectionAssert.DoesNotContain(Choices(), "frontier");
            map.SetObject(map.MoveUp(site), Map.Object.None, -1);
            Assert.IsNotNull(game.PlaceBuilding(map.MoveRightN(site, 2), Building.Type.Hut, player));
            string[] blocked = Choices();
            CollectionAssert.Contains(blocked, "large");
            CollectionAssert.Contains(blocked, "blocked");
            CollectionAssert.Contains(blocked, "TrainingArena");
            CollectionAssert.DoesNotContain(blocked, "frontier");
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void LargeSitesExcludeAllNeighboursEvenBeforeCompletion()
        {
            foreach (var site in new[] { Map.Object.LargeBuilding, Map.Object.Castle })
            {
                var (game, _, centre) = CreateSite();
                var map = game.Map;
                map.SetObject(centre, site, -1);
                for (uint i = 1; i <= 18; i++)
                {
                    uint pos = map.PositionAddSpirally(centre, i);
                    Assert.IsFalse(game.CanBuildLarge(pos));
                    Assert.IsTrue(game.CanBuildSmall(pos));
                }
                map.SetObject(centre, Map.Object.None, -1);
                Assert.IsTrue(game.CanBuildLarge(map.MoveRight(centre)));
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void MapSweepKeepsTimberUntilTheLoggerLeaves()
        {
            var (game, _, _) = CreateSite();
            var map = game.Map;
            var random = new Random(4);
            var update = map.GetUpdateState();
            update.InitialPosition = 0;
            var target = map.MoveRightN(0, 23);
            map.SetObject(target, Map.Object.FelledPine2, -1);
            map.SetSerfIndex(target, 1);
            map.Update(20, random);
            Assert.AreEqual(Map.Object.FelledPine2, map.GetObject(target));
            update.InitialPosition = 0;
            map.SetSerfIndex(target, 0);
            map.Update(40, random);
            Assert.AreEqual(Map.Object.Stub, map.GetObject(target));
        }

        [TestMethod]
        [DataRow(9)]
        [DataRow(8)]
        [DataRow(7)]
        [DataRow(6)]
        [DataRow(5)]
        [DataRow(4)]
        [DataRow(3)]
        [DataRow(2)]
        [DataRow(1)]
        public void StonecutterWorksTheRockDirectlyBehindItsHut(int remaining)
        {
            var initial = (Map.Object)((int)Map.Object.Stone7 - remaining + 1);
            var (game, player, position) = CreateSite();
            var map = game.Map;
            for (uint i = 0; i < 7; ++i)
                map.SetOwner(map.PositionAddSpirally(position, i), player.Index);

            var hut = game.PlaceBuilding(position, Building.Type.Stonecutter, player);
            Assert.IsNotNull(hut);
            while (!hut.IsDone)
                hut.BuildProgress();

            var stone = map.MoveUpLeft(position);
            map.SetObject(stone, initial, -1);

            var cutter = game.CreateSerf(1);
            var fields = new ConfigFile();
            const string section = "serf 1";
            fields.SetValue(section, "type", ((int)Serf.Type.Stonecutter).ToString());
            fields.SetValue(section, "owner", player.Index.ToString());
            fields.SetValue(section, "animation", "0");
            fields.SetValue(section, "counter", "0");
            fields.SetValue(section, "pos", $"{map.PositionColumn(position)},{map.PositionRow(position)}");
            fields.SetValue(section, "state.tick", "0");
            fields.SetValue(section, "state", ((int)Serf.State.PlanningStoneCutting).ToString());
            cutter.ReadFrom(new SaveReaderTextSection(fields, section));

            var flag = game.GetFlag(hut.FlagIndex);
            bool sawWork = false;
            bool walkedOut = false;
            uint approach = position;
            for (int i = 0; i < 20_000 && flag.GetResourceAtSlot(0) != Resource.Type.Stone; ++i)
            {
                uint previousPosition = cutter.Position;
                int previousCounter = cutter.Counter;
                game.Update();

                if (cutter.SerfState == Serf.State.StoneCutting && cutter.Position == stone && previousPosition != stone)
                {
                    // An update can finish free walking and start the approach in one tick.
                    var direction = (Direction)(cutter.Animation / 9);
                    approach = map.Move(stone, direction.Reverse());
                }

                if (cutter.Animation == 123 && cutter.SerfState == Serf.State.StoneCutting)
                {
                    if (!sawWork)
                        Assert.IsTrue(previousCounter < game.GameSpeed, "The approach walk must finish before the first strike.");
                    sawWork = true;
                    Assert.AreEqual(stone, cutter.Position);
                    Assert.IsTrue(cutter.Counter is >= 128 and <= 1407, "Use the stationary pick frames.");
                }

                if (sawWork && !walkedOut && previousPosition == stone && cutter.Position != stone)
                {
                    walkedOut = true;
                    Assert.AreEqual(approach, cutter.Position);
                    Assert.AreEqual(255, cutter.Counter, "Start the full exit walk on flat terrain.");
                }
            }

            Assert.IsTrue(sawWork && walkedOut);
            Assert.AreEqual(initial == Map.Object.Stone7 ? Map.Object.None : initial + 1, map.GetObject(stone));
            Assert.AreEqual(Resource.Type.Stone, flag.GetResourceAtSlot(0));
        }

        [TestMethod]
        public void LoadingAnOldMapClearsOnlyUnusableRocks()
        {
            var (game, _, origin) = CreateSite();
            var map = game.Map;
            Map.Object[] decorations = [Map.Object.Stone, Map.Object.Sandstone0, Map.Object.Sandstone1,
                Map.Object.Sandstone3, Map.Object.WaterStone0, Map.Object.WaterStone1];
            for (int i = 0; i < decorations.Length; i++)
                map.SetObject(origin + (uint)i, decorations[i], -1);
            for (int i = 0; i < 9; i++)
                map.SetObject(origin + 6u + (uint)i, (Map.Object)((int)Map.Object.LargeRock + i), -1);

            using var stream = new MemoryStream();
            using (var writer = new StreamWriter(stream, leaveOpen: true))
            {
                var root = new SaveWriterTextSection("game", 0);
                map.WriteTo(root);
                Assert.IsTrue(root.Write(writer));
            }
            stream.Position = 0;
            using var reader = new StreamReader(stream);
            var loaded = new Map(new MapGeometry(3), null);
            foreach (var section in new SaveReaderTextFile(reader).GetSections("map"))
                loaded.ReadFrom(section);
            for (uint i = 0; i < decorations.Length; i++)
                Assert.AreEqual(Map.Object.None, loaded.GetObject(origin + i));
            for (uint i = 6; i < 15; i++)
                Assert.AreEqual(map.GetObject(origin + i), loaded.GetObject(origin + i));
        }

        [TestMethod]
        public void MissionOneStartsWithHumanBlueAndAiRed()
        {
            var game = GameInfo.GetMission(0).Instantiate(null, null);
            Assert.AreEqual((int)Game.GameType.Mission, game.GameTypeValue);
            var blue = game.GetPlayer(0);
            var red = game.GetPlayer(1);
            Assert.AreEqual(PlayerFace.You, blue.Face);
            Assert.IsFalse(blue.IsAI);
            Assert.IsNull(blue.AI);
            Assert.IsTrue(red.IsAI);
            Assert.IsNotNull(red.AI);
        }

        [TestMethod]
        public void MissionDoesNotEndWhileBothCastlesAreStanding()
        {
            var game = GameInfo.GetMission(0).Instantiate(null, null);
            var blue = game.GetPlayer(0);
            var red = game.GetPlayer(1);
            var playerState = typeof(Player).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic);
            var blueState = (PlayerState)playerState.GetValue(blue);
            var redState = (PlayerState)playerState.GetValue(red);
            blueState.HasCastle = true;
            redState.HasCastle = true;
            blueState.TotalBuildingScore = 60;
            blueState.TotalLandArea = 5000;
            redState.TotalLandArea = 10;
            blueState.TotalMilitaryScore = 500;
            redState.TotalMilitaryScore = 1;
            var blueCastle = game.CreateBuilding(1);
            blueCastle.StartBuilding(Building.Type.Castle);
            blueCastle.Player = blue.Index;
            var redCastle = game.CreateBuilding(2);
            redCastle.StartBuilding(Building.Type.Castle);
            redCastle.Player = red.Index;
            blue.SendStrongest = true;

            var stats = typeof(Game).GetMethod("UpdateGameStats", BindingFlags.Instance | BindingFlags.NonPublic);
            stats.Invoke(game, null);
            Assert.IsFalse(game.IsGameEndPending);
            Assert.AreEqual(-1, game.WinningPlayer);

            game.Buildings.Erase(redCastle.Index);
            game.PlayerDefeated(red.Index);
            Assert.IsTrue(game.IsGameEndPending);
            Assert.AreEqual(0, game.WinningPlayer);
        }

        [TestMethod]
        public void ReplacingTheBuilderPreservesCompletedScaffolding()
        {
            var (game, player, position) = CreateSite();
            for (uint i = 0; i < 7; ++i)
                game.Map.SetOwner(game.Map.PositionAddSpirally(position, i), player.Index);
            var arena = game.PlaceBuilding(position, Building.Type.TrainingArena, player);
            Assert.IsNotNull(arena);
            arena.DoneLeveling();
            while (!arena.FrameFinished)
                arena.BuildProgress();
            uint progress = arena.Progress;
            arena.SerfRequestGranted();
            arena.RequestedSerfLost();

            arena.Update(game.Tick);

            Assert.AreEqual(progress, arena.Progress);
        }

        [TestMethod]
        public void EachBuildableTypeHasItsConstructionSprite()
        {
            foreach (var type in Enum.GetValues<Building.Type>())
            {
                if (type is Building.Type.None or Building.Type.Castle)
                    continue;

                Assert.AreNotEqual(0u, RenderBuilding.MapBuildingFrameSprite[(int)type], type.ToString());
                Assert.AreNotEqual(0u, RenderBuilding.MapBuildingSprite[(int)type], type.ToString());
            }
        }

        static (Game Game, Player Player, uint Position) CreateSite()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map);
            return (game, game.InsertPlayer(0, 0, 0), map.Position(12, 12));
        }
    }
}

