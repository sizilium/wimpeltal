using System.IO;
using System.Reflection;
using Wimpeltal.AIStates;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class AITimingTests
    {
        [TestMethod, TestCategory("HeadlessSmoke")]
        public void ReloadDuringFoundingKeepsTheOriginalDeadline()
        {
            var info = GameInfo.GetMission(0);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            using var save = new MemoryStream();
            try
            {
                for (int i = 0; i < 6000 && game.GameTime < 55; ++i) game.Update();
                Assert.AreEqual(55u, game.GameTime);
                Assert.IsFalse(game.GetPlayer(1).HasCastle);
                GameSave.Write(save, game);
            }
            finally { game.Close(); }
            save.Position = 0;
            var resumed = HeadlessGame.Load(save);
            try
            {
                for (int i = 0; i < 5000 && resumed.GameTime < 100; ++i)
                {
                    resumed.Update();
                    if (resumed.GameTime < 60) Assert.IsFalse(resumed.GetPlayer(1).HasCastle);
                }
                Assert.IsTrue(resumed.GetPlayer(1).HasCastle);
            }
            finally { resumed.Close(); }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        [DataRow(1)]
        [DataRow(31)]
        public void RivalsLeaveTimeForChoosingACastle(int mission)
        {
            var info = GameInfo.GetMission((uint)mission - 1);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            try
            {
                for (int i = 0; i < 30000 && game.GameTime < 300; ++i)
                {
                    game.Update();
                    foreach (var rival in game.Players)
                        if (rival.IsAI && game.GameTime < 50 + 10 * rival.Index)
                            Assert.IsFalse(rival.HasCastle, $"Mission {mission}, player {rival.Index}, second {game.GameTime}");
                }
                foreach (var rival in game.Players)
                    Assert.AreEqual(rival.IsAI, rival.HasCastle);
            }
            finally { game.Close(); }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void RelievingCongestionCannotCutTheOnlyWalkingRoute(bool waterDetour)
        {
            var game = CreateGame();
            var start = game.CreateFlag();
            var end = game.CreateFlag();
            var middle = game.CreateFlag();
            start.LinkWithFlag(end, false, Direction.Left, Direction.Right, new Road());
            start.LinkWithFlag(middle, false, Direction.Up, Direction.Down, new Road());
            middle.LinkWithFlag(end, waterDetour, Direction.Down, Direction.UpLeft, new Road());
            Assert.AreEqual(!waterDetour, AIStateAvoidCongestion.AreConnectedWithoutRoad(start, end, Direction.Right));
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void InventorySearchContinuesAcrossSettledFlagsAndRespectsWater()
        {
            var game = CreateGame();
            var origin = game.CreateFlag();
            var middle = game.CreateFlag();
            var far = game.CreateFlag();
            var isolated = game.CreateFlag();
            Road Segment(int length)
            {
                var road = new Road();
                road.Start(game.Map.Position(12, 12));
                for (int i = 0; i < length; i++) road.Extend(game.Map, Direction.Right);
                return road;
            }
            var shortcut = Segment(2);
            var detour = Segment(6);
            origin.LinkWithFlag(far, false, Direction.Left, Direction.Right, detour);
            origin.LinkWithFlag(middle, false, Direction.Down, Direction.Up, shortcut);
            middle.LinkWithFlag(far, true, Direction.UpLeft, Direction.DownRight, shortcut);
            var search = new Pathfinder.RoadSearch(game.Map, origin, false);
            Assert.AreEqual(0u, search.Cost(origin));
            Assert.AreEqual(shortcut.Cost, search.Cost(middle));
            Assert.AreEqual(shortcut.Cost * 2, search.Cost(far));
            Assert.AreEqual(uint.MaxValue, search.Cost(isolated));
            Assert.AreEqual(shortcut.Cost, search.Cost(middle));
            Assert.AreEqual(detour.Cost, new Pathfinder.RoadSearch(game.Map, origin, true).Cost(far));
            Assert.AreEqual(2, Pathfinder.FindShortestRoad(game.Map, far, origin, out var cost).Count);
            Assert.AreEqual(shortcut.Cost * 2, cost);
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void ReconnectsAnIsolatedFlagAfterFailedAttemptsAndAnExpansion()
        {
            var game = CreateGame();
            var map = game.Map;
            var player = game.InsertPlayer(0, 0, 10);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
            var road = new Road();
            road.Start(map.Position(17, 17));
            road.Extend(map, Direction.Left);
            road.Extend(map, Direction.Left);
            Assert.IsTrue(game.BuildFlag(road.EndPosition, player));
            Assert.IsTrue(game.BuildRoad(road, player));
            var site = map.Position(22, 17);
            Assert.IsTrue(game.BuildFlag(site, player));
            var flag = game.GetFlagAtPosition(site);
            var info = PlayerInfo.Create(player.Index, PlayerFace.KumpyOnefinger, 20, 20);
            var ai = new AI(player, info);
            var links = new AIStateLinkDisconnectedFlags();
            var state = GetGameState(game);
            void Check(int minutes)
            {
                state.Tick = (ushort)(minutes * Global.TICKS_PER_MIN);
                links.Reset();
                ai.PushState(links);
                ai.Update(game);
                Assert.IsTrue(links.Killed);
            }

            foreach (var direction in DirectionCycleCW.CreateDefault())
                map.SetOwner(map.Move(site, direction), 1);
            Check(1);
            Check(3);
            Assert.AreEqual(0, flag.LandPaths);
            foreach (var direction in DirectionCycleCW.CreateDefault())
                map.SetOwner(map.Move(site, direction), player.Index);
            Check(4);
            Assert.AreEqual(0, flag.LandPaths, "The optional shortcut pass must also respect the cooldown.");
            Check(9);
            Assert.AreNotEqual(0, flag.LandPaths);
            Assert.IsTrue(flag.FindNearestInventoryForSerf() >= 0);
        }

        [TestMethod]
        public void DelayedStateCountsEachTickOnceAcrossZeroAndPastNullStates()
        {
            var game = CreateGame();
            var player = game.InsertPlayer(0, 0, 0);
            var ai = new AI(player, PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 20, 20));
            var waiting = new AIStateIdle() { Delay = 20 };
            ai.PushState(waiting);
            var state = GetGameState(game);

            state.Tick = 65534;
            ai.Update(game);
            Assert.AreEqual(20, waiting.Delay);
            ai.PushState(null);
            state.Tick = 0;
            ai.Update(game);
            Assert.AreEqual(18, waiting.Delay);
            state.Tick = 2;
            ai.Update(game);
            Assert.AreEqual(16, waiting.Delay);
            ai.Update(game);
            Assert.AreEqual(16, waiting.Delay);
            Assert.AreEqual(65538L, ai.GameTime);
        }

        [TestMethod]
        public void SimulationCountersCountAllTicksAcrossRollover()
        {
            var game = CreateGame();
            var state = GetGameState(game);
            state.Tick = 65534;
            state.GameSpeed = 4;
            state.KnightMoraleCounter = 20;
            state.InventoryScheduleCounter = 20;

            game.Update();

            Assert.AreEqual((ushort)2, game.Tick);
            Assert.AreEqual(16, state.KnightMoraleCounter);
            Assert.AreEqual(16, state.InventoryScheduleCounter);
        }

        [TestMethod]
        public void PausedGameKeepsTheSessionClockWithoutAdvancingSimulation()
        {
            var game = CreateGame();
            var state = GetGameState(game);
            state.GameStatsCounter = 0;
            state.HistoryCounter = 0;

            game.Pause();
            game.UpdateVisuals();
            game.Update();
            game.Update();

            Assert.AreEqual(2u, game.ConstTick);
            Assert.AreEqual((ushort)0, game.Tick);
            Assert.AreEqual(0u, state.GameStatsCounter);
            Assert.AreEqual(0u, state.HistoryCounter);

            game.Resume();
            game.Update();

            Assert.AreEqual((ushort)GameState.DEFAULT_GAME_SPEED, game.Tick);
            Assert.IsTrue(state.GameStatsCounter > 0);
            Assert.IsTrue(state.HistoryCounter > 0);
        }

        [TestMethod]
        public void PausingFromTheSpeedButtonKeepsThePreviousSpeed()
        {
            var game = CreateGame();
            game.SetSpeed(14);
            game.SetSpeed(0);
            Assert.IsTrue(game.IsPaused);
            game.TogglePause();
            Assert.AreEqual(14u, game.GameSpeed);
        }

        [TestMethod]
        public void RandomAttackKeepsTheNextStateOnTheStack()
        {
            var game = CreateGame();
            var player = game.InsertPlayer(0, 0, 0);
            game.InsertPlayer(1, 0, 0);
            var info = PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, 20, 20);
            var ai = new AI(player, info);
            var attack = new AIStateAttack();
            var next = new AIStateIdle();
            ai.PushStates(attack, next);

            attack.Update(ai, game, player, info, 1);

            Assert.IsTrue(attack.Killed);
            Assert.AreSame(next, ai.PopState());
        }

        static Game CreateGame()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            return new Game(map);
        }

        static GameState GetGameState(Game game) =>
            (GameState)typeof(Game).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
    }
}
