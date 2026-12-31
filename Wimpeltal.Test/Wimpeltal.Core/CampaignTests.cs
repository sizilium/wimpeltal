using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class CampaignTests
    {
        [TestMethod, TestCategory("HeadlessSmoke")]
        public void IntroductionStartsImmediatelyAndKeepsItsOwnGoalAfterLoading()
        {
            var info = GameInfo.GetIntroduction();
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            Game loaded = null;
            try
            {
                var player = game.GetPlayer(0);
                Assert.IsFalse(player.IsAI);
                Assert.AreEqual(GameInfo.IntroductionLevel, game.TutorialLevel);
                Assert.IsTrue(game.BuildCastle(game.Map.Geometry.First(p => game.CanBuildCastle(p, player)), player));
                using var save = new MemoryStream();
                GameSave.Write(save, game);
                save.Position = 0;
                loaded = HeadlessGame.Load(save);
                Assert.AreEqual(GameInfo.IntroductionLevel, loaded.TutorialLevel);
                for (int i = 0; i < 100; ++i) loaded.Update();
                Assert.AreEqual(-1, loaded.WinningPlayer);
                Assert.IsTrue(loaded.TutorialConnections(loaded.GetPlayer(0))[Building.Type.Castle]);
            }
            finally
            {
                loaded?.Close();
                game.Close();
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void IntroductionNeedsRealLandRoutesButDoesNotWaitForProduction()
        {
            var terrain = new Map(new MapGeometry(3), null);
            terrain.InitTiles(new FlatGrassMapGenerator(terrain));
            var game = new Game(terrain);
            var map = game.Map;
            var player = game.InsertPlayer(0, 0, 40);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            game.SetGameType((int)Game.GameType.Tutorial, GameInfo.IntroductionLevel);
            try
            {
                Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
                var castle = game.GetFlagForBuildingAtPosition(player.CastlePosition);
                var cutter = Site(20, 16, Building.Type.Lumberjack);
                var sawmill = Site(20, 20, Building.Type.Sawmill);
                var stone = Site(12, 16, Building.Type.Stonecutter);
                var hut = Site(16, 20, Building.Type.Hut);
                Connect(cutter, Direction.Down);
                Connect(castle, Direction.Left);
                Connect(castle, Direction.Down);
                for (int i = 0; i < 100; ++i) game.Update();
                Assert.AreEqual(-1, game.WinningPlayer);
                var progress = game.TutorialConnections(player);
                Assert.IsFalse(progress[cutter.Building.BuildingType]);
                Assert.IsFalse(progress[sawmill.Building.BuildingType]);
                Assert.IsTrue(progress[stone.Building.BuildingType]);
                Assert.IsTrue(progress[hut.Building.BuildingType]);
                Connect(castle, Direction.Right);
                for (int i = 0; i < 100; ++i) game.Update();
                Assert.IsFalse(sawmill.Building.IsDone);
                Assert.AreEqual(0, game.WinningPlayer);
            }
            finally { game.Close(); }

            Flag Site(uint x, uint y, Building.Type type)
            {
                uint position = map.Position(x, y);
                Assert.IsTrue(game.BuildBuilding(position, type, player), type.ToString());
                return game.GetFlagForBuildingAtPosition(position);
            }
            void Connect(Flag start, Direction direction)
            {
                var road = new Road();
                road.Start(start.Position);
                for (int i = 0; i < 4; i++) road.Extend(map, direction);
                Assert.IsTrue(game.BuildRoad(road, player));
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ProductionIncludesTheCurrentIntervalExactlyOnce()
        {
            var info = GameInfo.GetTutorial(4);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            try
            {
                var player = game.GetPlayer(0);
                foreach (var resource in new[] { Resource.Type.Sword, Resource.Type.Shield })
                {
                    for (int i = 0; i < 4; i++) player.IncreaseResourceCount(resource);
                    Assert.AreEqual(4u, Game.HistorySum(player, resource));
                    player.UpdateStats((int)resource, 119);
                    Assert.AreEqual(4u, Game.HistorySum(player, resource));
                    player.IncreaseResourceCount(resource);
                    Assert.AreEqual(5u, Game.HistorySum(player, resource));
                    player.UpdateStats((int)resource, 118);
                    Assert.AreEqual(5u, Game.HistorySum(player, resource));
                }
                for (int n = 0; n < 100 && game.GameTime < 1; n++) game.Update();
                Assert.AreEqual(0, game.WinningPlayer);
            }
            finally { game.Close(); }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void EveryTutorialStartsWithAPlayableBlueSettlementAndAnUnfinishedGoal()
        {
            for (uint i = 0; i < GameInfo.GetTutorialCount(); ++i)
            {
                string label = $"Tutorial {i + 1}";
                var info = GameInfo.GetTutorial(i);
                var game = info.Instantiate(null, null, new Random(info.RandomBase));
                try
                {
                    Assert.AreEqual((int)i + 1, game.TutorialLevel, label);
                    var human = game.GetPlayer(0);
                    Assert.AreEqual(PlayerFace.You, human.Face, label);
                    Assert.IsFalse(human.IsAI, label);
                    Assert.IsFalse(human.HasCastle, label);
                    Assert.AreEqual(PlayerInfo.PlayerColors[0].Blue, human.Color.Blue, label);
                    var site = game.Map.Geometry.First(tile => game.CanBuildCastle(tile, human));
                    Assert.IsTrue(game.BuildCastle(site, human), label);
                    for (int n = 0; n < 5000 && game.GameTime < 90; ++n)
                        game.Update();
                    Assert.IsTrue(game.GetPlayerBuildings(human, Building.Type.Castle).Single().IsDone, label);
                    Assert.AreEqual(-1, game.WinningPlayer, label);
                    if (game.TutorialLevel == 6)
                        Assert.IsTrue(game.GetPlayer(1).LandArea > 0, label);
                }
                finally
                {
                    game.Close();
                }
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ExistingMapSeedKeepsItsRosterAndStartingValues()
        {
            var info = new GameInfo(new Random("8667715887436237"), aiPlayersOnly: false);
            CollectionAssert.AreEqual(new[]
            {
                (PlayerFace.You, 40u, 36u),
                (PlayerFace.Sollok, 9u, 10u),
                (PlayerFace.KingRolph, 23u, 23u),
                (PlayerFace.Rasparuk, 31u, 25u)
            }, info.Players.Select(p => (p.Face, p.Intelligence, p.Supplies)).ToArray());
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void MissionsOfferUniqueWorldsAndIncreasingOpposition()
        {
            var seeds = new HashSet<string>();
            var rosters = new HashSet<string>();
            uint previousSkill = 0, previousRivalSupplies = 0, previousCount = 0, previousSupplies = 40;
            uint previousTotal = 0;
            for (uint index = 0; index < GameInfo.GetMissionCount(); ++index)
            {
                var info = GameInfo.GetMission(index);
                string label = $"Mission {index + 1}";
                var rivals = info.Players.Skip(1).ToArray();
                Assert.IsTrue(seeds.Add(info.RandomBase.ToString()), label);
                Assert.IsTrue(rosters.Add(string.Join(",", rivals.Select(p => p.Strategy).Order())), label);
                // The last duel has its own fixed sites and a single siege specialist.
                if (index == GameInfo.StoneRingLevel)
                {
                    Assert.AreEqual(2u, info.PlayerCount);
                    Assert.AreEqual(PlayerFace.TribockFan, rivals.Single().Strategy);
                    Assert.IsTrue(rivals.Single().Supplies > previousRivalSupplies);
                    continue;
                }
                Assert.IsTrue(info.PlayerCount >= previousCount, label);
                if (index >= 26)
                {
                    Assert.AreEqual(5u, info.PlayerCount, label);
                    Assert.IsTrue(info.MapSize > 3, label);
                }
                Assert.IsTrue(info.GetPlayer(0).Supplies <= previousSupplies, label);
                Assert.IsTrue(info.GetPlayer(0).Supplies >= 34, label);
                // Changed on purpose in 2.3.77 (finding B7/K3): intelligence and supplies are separate
                // data. Every opponent is a competent builder (site search from 20) and the army
                // (supplies) climbs in steps: the rivals' supplies together grow with every mission,
                // and within a block of equal rival count the strongest army and skill never drop.
                Assert.IsTrue(rivals.All(p => p.Intelligence >= 20 && p.Intelligence <= 40 && p.Supplies <= 30 &&
                    p.Intelligence != p.Supplies), label);
                uint total = (uint)rivals.Sum(p => p.Supplies);
                Assert.IsTrue(total > previousTotal, label);
                if (info.PlayerCount == previousCount)
                {
                    Assert.IsTrue(rivals.Max(p => p.Supplies) >= previousRivalSupplies, label);
                    Assert.IsTrue(rivals.Max(p => p.Intelligence) >= previousSkill, label);
                }
                if (index < 3)
                    Assert.IsTrue(rivals.All(p => p.Supplies <= 10), label);
                Assert.AreEqual(rivals.Length, rivals.Select(p => p.Face).Distinct().Count(), label);
                previousCount = info.PlayerCount;
                previousSkill = rivals.Max(p => p.Intelligence);
                previousRivalSupplies = rivals.Max(p => p.Supplies);
                previousSupplies = info.GetPlayer(0).Supplies;
                previousTotal = total;

                var game = info.Instantiate(null, null, new Random(info.RandomBase));
                try
                {
                    var human = game.GetPlayer(0);
                    Assert.AreEqual(PlayerFace.You, human.Face, label);
                    Assert.IsFalse(human.IsAI, label);
                    Assert.IsFalse(human.HasCastle, label);
                    Assert.AreEqual(PlayerInfo.PlayerColors[0].Blue, human.Color.Blue, label);
                    Assert.AreEqual(PlayerInfo.PlayerColors[0].Green, human.Color.Green, label);
                    Assert.AreEqual(PlayerInfo.PlayerColors[0].Red, human.Color.Red, label);
                    for (uint slot = 1; slot < info.PlayerCount; ++slot)
                        Assert.IsTrue(game.GetPlayer(slot).IsAI, label);

                    int deposits = 0;
                    foreach (uint tile in game.Map.Geometry)
                    {
                        var obj = game.Map.GetObject(tile);
                        if (obj is Map.Object.Sandstone0 or Map.Object.Sandstone1 or Map.Object.Stone
                            or Map.Object.Sandstone3 or Map.Object.WaterStone0 or Map.Object.WaterStone1)
                            Assert.Fail($"{label} has an unusable {obj} at {tile}.");
                        if (obj is >= Map.Object.Stone0 and <= Map.Object.Stone7)
                            ++deposits;
                    }
                    Assert.IsTrue(deposits > 0, label);

                    // The initial camera centres on tile 0. Check several available sites nearby.
                    int choices = Enumerable.Range(0, 37).Count(i =>
                        game.CanBuildCastle(game.Map.PositionAddSpirally(0, (uint)i), human));
                    Assert.IsTrue(choices >= 4, label);
                }
                finally
                {
                    game.Close();
                }
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(1)]
        [DataRow(11)]
        [DataRow(22)]
        [DataRow(27)]
        [DataRow(28)]
        [DataRow(29)]
        [DataRow(30)]
        [DataRow(31)]
        public void OpponentsCanSettleAfterHumanChoosesCastle(int number)
        {
            var info = GameInfo.GetMission((uint)number - 1);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            try
            {
                var human = game.GetPlayer(0);
                uint start = Enumerable.Range(0, 37).Select(i => game.Map.PositionAddSpirally(0, (uint)i))
                    .First(pos => game.CanBuildCastle(pos, human));
                Assert.IsTrue(game.BuildCastle(start, human));
                for (int i = 0; i < 30000 && game.GameTime < 600; ++i)
                    game.Update();
                Assert.AreEqual(600u, game.GameTime);
                var players = HeadlessGame.GetPlayers(game);
                Assert.AreEqual(info.PlayerCount, (uint)players.Count);
                foreach (var ai in players.Skip(1))
                {
                    Assert.IsTrue(ai.HasCastle, ai.Face.ToString());
                    Assert.AreEqual(ai.Index, game.GetFlagForBuildingAtPosition(game.GetPlayer(ai.Index).CastlePosition).Player);
                    Assert.IsTrue(ai.CompletedBuildings > 0, ai.Face.ToString());
                }
            }
            finally
            {
                game.Close();
            }
        }
    }
}
