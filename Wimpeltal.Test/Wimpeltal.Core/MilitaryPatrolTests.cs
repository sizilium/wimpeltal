using System;
using System.IO;
using System.Linq;
using Wimpeltal.AIStates;
using Wimpeltal.Network;
using Wimpeltal.Render;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public partial class MilitaryPatrolTests
    {
        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void AllMineTypesRetainPauseAcrossSave()
        {
            var scene = new Scenario();
            var mines = new[] { Building.Type.StoneMine, Building.Type.CoalMine, Building.Type.IronMine, Building.Type.GoldMine };
            for (int i = 0; i < mines.Length; ++i)
                Assert.IsTrue(scene.PlaceReady((uint)(30+4*i), 24, mines[i]).SetMinePaused(true));
            Assert.IsFalse(scene.Castle.SetMinePaused(true));
            var game = ReloadGame(scene.Game);
            foreach (var kind in mines)
            {
                var mine = game.Buildings.Single(b => b.BuildingType == kind);
                Assert.IsTrue(mine.MinePaused);
                Assert.IsTrue(mine.SetMinePaused(false));
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void TwoArenasPreferShorterCombinedRoadsWithoutExcludingTheOther()
        {
            int nearer = 0;
            for (int draw = 0; draw < 40; draw++)
            {
                var scenario = new Scenario();
                scenario.AddCastleGarrison(1);
                var a = scenario.AddTower(30, 24, 1, guards: 1);
                var near = scenario.PlaceReady(34, 24, Building.Type.TrainingArena);
                var b = scenario.AddTower(38, 24, 1, guards: 1);
                var far = scenario.PlaceReady(50, 24, Building.Type.TrainingArena);
                scenario.LinkBuildings(scenario.Castle, a);
                scenario.LinkBuildings(a, near);
                scenario.LinkBuildings(near, b);
                scenario.LinkBuildings(b, far);
                for (int i = 0; i < draw; i++) scenario.Game.RandomInt();
                scenario.Advance(15, () => near.ArenaParticipantCount + far.ArenaParticipantCount > 0);
                Assert.AreEqual(2, near.ArenaParticipantCount + far.ArenaParticipantCount);
                var chosen = near.ArenaParticipantCount == 2 ? near : far;
                if (chosen == near) nearer++;
                Assert.AreEqual(1u, a.ArenaReservedKnights);
                Assert.AreEqual(1u, b.ArenaReservedKnights);
                if (draw < 2)
                {
                    scenario.Advance(200, () => chosen.ArenaDuelActive);
                    Assert.IsTrue(chosen.ArenaDuelActive);
                }
            }
            Assert.IsTrue(nearer is > 20 and < 40, $"Near arena selected {nearer}/40 times.");
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void ArenaFiltersAreLocalAndClosingRecallsTravellers(bool modern)
        {
            var scene = new Scenario();
            scene.Game.RulesV33 = modern;
            scene.AddCastleGarrison(1);
            var a = scene.AddTower(30, 24, 1, guards: 1);
            var near = scene.PlaceReady(34, 24, Building.Type.TrainingArena);
            var b = scene.AddTower(38, 24, 1, guards: 1);
            var far = scene.PlaceReady(50, 24, Building.Type.TrainingArena);
            scene.LinkBuildings(scene.Castle, a);
            scene.LinkBuildings(a, near);
            scene.LinkBuildings(near, b);
            scene.LinkBuildings(b, far);
            var first = scene.Game.GetSerf(a.FirstKnight);
            var second = scene.Game.GetSerf(b.FirstKnight);
            first.SerfType = Serf.Type.Knight3;
            second.SerfType = Serf.Type.Knight4;
            Assert.IsFalse(second.CanTrainInArena);
            Assert.IsTrue(near.SetArenaRanks(0));
            Assert.IsTrue(far.SetArenaRanks(8));
            scene.Advance(10, () => far.ArenaParticipantCount != 0);
            Assert.AreEqual(0, far.ArenaParticipantCount);
            second.SerfType = Serf.Type.Knight3;
            scene.Advance(15, () => far.ArenaParticipantCount != 0);
            Assert.AreEqual(2, far.ArenaParticipantCount);
            Assert.AreEqual(0, near.ArenaParticipantCount);
            Assert.IsTrue(far.SetArenaRanks(0));
            scene.Advance(200, () => far.ArenaDuelActive);
            Assert.AreEqual(!modern, far.ArenaDuelActive);
            if (modern)
            {
                Assert.AreEqual(0, far.ArenaParticipantCount);
                Assert.AreEqual(0u, a.ArenaReservedKnights + b.ArenaReservedKnights);
                Assert.AreEqual(Serf.Type.Knight3, first.SerfType);
                Assert.AreEqual(Serf.Type.Knight3, second.SerfType);
                Assert.IsTrue(far.SetArenaRanks(8));
                scene.Advance(30, () => far.ArenaParticipantCount > 0);
                Assert.AreEqual(2, far.ArenaParticipantCount);
            }
            scene.Game.Close();
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void HutSideRoadAndBurningWorkshopScene()
        {
            var scene = new Scenario();
            var hut = scene.AddTower(30, 25, 1, Building.Type.Hut);
            var origin = scene.Game.GetFlag(scene.Castle.FlagIndex);
            var end = scene.Game.GetFlag(hut.FlagIndex);
            var road = new Road();
            uint tile = origin.Position;
            road.Start(tile);
            foreach (var direction in new[] { Direction.Right, Direction.Right, Direction.Right,
                Direction.Right, Direction.DownRight, Direction.Right })
            {
                scene.Map.SetOwner(tile, scene.Defender.Index);
                road.Extend(scene.Map, direction);
                scene.Map.AddPath(tile, direction);
                tile = scene.Map.Move(tile, direction);
                scene.Map.AddPath(tile, direction.Reverse());
            }
            Assert.AreEqual(end.Position, tile);
            origin.LinkWithFlag(end, false, Direction.Left, Direction.Right, road);
            var fire = scene.PlaceReady(34, 25, Building.Type.Lumberjack);
            Assert.IsTrue(fire.BurnUp());
            fire.BurningCounter = 1150;
            var shop = scene.PlaceReady(38, 25, Building.Type.Butcher);
            var butcher = scene.Game.CreateSerf();
            string section = $"serf {butcher.Index}";
            var config = new ConfigFile();
            config.SetValue(section, "pos", "38,25");
            void Set(string key, long value) => config.SetValue(section, key, FormattableString.Invariant($"{value}"));
            Set("owner", scene.Defender.Index);
            Set("type", (int)Serf.Type.Butcher);
            Set("animation", 140);
            Set("counter", 1500);
            Set("state.tick", scene.Game.Tick);
            Set("state", (int)Serf.State.Butchering);
            Set("state.mode", 1);
            butcher.ReadFrom(new SaveReaderTextSection(config, section));
            scene.Map.SetSerfIndex(shop.Position, (int)butcher.Index);
            // The trunk behind the fire must remain visible through the plume.
            scene.Map.SetObject(scene.Map.MoveUpLeft(fire.Position), Map.Object.Tree0, -1);
            Assert.IsTrue(RoadCurve.Between(scene.Game, scene.Map.MoveLeft(hut.Position), Direction.DownRight).Bow < 0);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_SCENE_SAVE") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, scene.Game));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ArenaShowsOnlyTheFirstArrivalWhileTheSecondKnightTravels()
        {
            var scenario = new Scenario();
            scenario.AddCastleGarrison(1);
            var near = scenario.AddTower(30, 24, 1, guards: 1);
            var arena = scenario.PlaceReady(34, 24, Building.Type.TrainingArena);
            var far = scenario.AddTower(45, 24, 1, guards: 1);
            scenario.LinkBuildings(scenario.Castle, near);
            scenario.LinkBuildings(near, arena);
            scenario.LinkBuildings(arena, far);
            var knight = scenario.Game.GetSerf(near.FirstKnight);
            knight.SerfType = Serf.Type.Knight1;
            scenario.Advance(120, () => knight.IsInsideTrainingArena);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_ARENA_SAVE") is { } path)
                Assert.IsTrue(GameStore.Instance.Save(path, scenario.Game));
            CollectionAssert.AreEqual(new[] { 2, (int)Building.Type.TrainingArena, 0, 1, knight.IsFemale ? -2 : 2 },
                UI.PopupBox.ArenaData(arena));
            scenario.Advance(120, () => arena.ArenaDuelActive);
            Assert.AreEqual(6, UI.PopupBox.ArenaData(arena).Length);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void AttackPreviewValuesAForgeWithoutChangingTheMap()
        {
            var scene = new Scenario();
            var post = scene.AddTower(32, 24, 2);
            var before = scene.Game.CaptureValue(scene.Invader, post);
            var forge = scene.PlaceReady(34, 24, Building.Type.WeaponSmith);
            scene.Map.SetOwner(forge.Position, scene.Defender.Index);
            var value = scene.Game.CaptureValue(scene.Invader, post);
            Assert.IsTrue(value > before);
            Assert.AreEqual(value, scene.Game.CaptureValue(scene.Invader, post));
            Assert.AreEqual(scene.Defender.Index, post.Player);
            Assert.AreEqual(scene.Defender.Index, scene.Map.GetOwner(forge.Position));
            Assert.IsFalse(forge.IsBurning);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void AiCanAttackAnUnderstaffedCastleOnlyAtItsOwnFront()
        {
            var scenario = new Scenario();
            var attacker = scenario.Invader;
            var castle = scenario.Castle;
            scenario.AddCastleGarrison(1);
            var fort = scenario.AddTower(32, 24, 6, Building.Type.Tower, attacker);
            for (int level = 0; level < 4; ++level)
                attacker.SetKnightOccupation(level, 0x40);
            castle.ThreatLevel = Building.Front;
            Assert.IsFalse(attacker.CanAttackBuilding(castle));
            scenario.Map.SetOwner(fort.Position, attacker.Index);
            Assert.IsTrue(attacker.CanAttackBuilding(castle));
            var ai = new AI(attacker, PlayerInfo.Create(attacker.Index, PlayerFace.KumpyOnefinger, 40, 20));
            Assert.IsTrue(new AIStateAttack().AttackRandom(ai, scenario.Game, attacker, 40, [castle]));
            Assert.AreEqual(1u, fort.KnightCount);
            Assert.AreEqual(0, attacker.TotalKnightsAttacking);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void AttackConfirmationRechecksTheTargetAndCount()
        {
            var scenario = new Scenario();
            var attacker = scenario.Invader;
            var fort = scenario.AddTower(32, 24, 6, Building.Type.Tower, attacker);
            scenario.Map.SetOwner(fort.Position, attacker.Index);
            var target = scenario.Castle;
            target.ThreatLevel = Building.Front;
            Assert.IsFalse(attacker.PrepareAttack(scenario.Map.Position(12, 12)));
            Assert.IsTrue(attacker.PrepareAttack(target.Position, 2));
            Assert.AreEqual(2, attacker.TotalKnightsAttacking);
            attacker.TotalKnightsAttacking = 0;
            attacker.StartAttack();
            Assert.AreEqual(6u, fort.KnightCount);
            attacker.TotalKnightsAttacking = 2;
            target.Player = attacker.Index;
            attacker.StartAttack();
            Assert.AreEqual(6u, fort.KnightCount);
            Assert.IsFalse(attacker.PrepareAttack(target.Position));
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void CastleShowsOnlyPresentDefendersUpToFive()
        {
            foreach (uint n in new uint[] { 1, 3, 5, 6 })
            {
                var scene = new Scenario();
                var defenders = scene.AddCastleGarrison(n);
                var guards = new uint[6];
                int count = Render.RenderBuilding.PresentGuards(scene.Castle, guards);
                Assert.AreEqual(Math.Min(5, (int)n), count);
                Assert.AreEqual(count, guards.Take(count).Distinct().Count());
                Assert.IsTrue(guards.Take(count).All(id => defenders.Any(k => k.Index == id)));
                if (n == 5 && Environment.GetEnvironmentVariable("WIMPELTAL_CASTLE_SAVE") is { } path)
                {
                    scene.PlaceReady(28, 24, Building.Type.Residence);
                    Assert.IsTrue(GameStore.Instance.Save(path, scene.Game));
                }
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void FortressShowsAtMostFourDistinctSentries()
        {
            var scene = new Scenario();
            var fort = scene.AddTower(30, 24, 8, Building.Type.Fortress);
            var guards = new uint[8];
            Assert.AreEqual(4, Render.RenderBuilding.PresentGuards(fort, guards));
            Assert.AreEqual(4, guards.Take(4).Distinct().Count());
            if (Environment.GetEnvironmentVariable("WIMPELTAL_FORTRESS_SAVE") is { } path)
            {
                // AddTower places sentries directly, like the passive tutorial
                // enemy. Mark arrival as a normally staffed player post would.
                fort.RequestedSerfReached(scene.Game.GetSerf(fort.FirstKnight));
                scene.Game.AddGoldTotal(3);
                fort.StockInit(1, Resource.Type.GoldBar, 8);
                for (int i = 0; i < 3; ++i)
                {
                    Assert.IsTrue(fort.AddRequestedResource(Resource.Type.GoldBar, false));
                    Assert.IsTrue(fort.RequestedResourceDelivered(Resource.Type.GoldBar));
                }
                Assert.IsTrue(fort.AddRequestedResource(Resource.Type.GoldBar, false));
                Assert.AreEqual(3u, fort.GetResourceCountInStock(1));
                Assert.AreEqual(1u, fort.GetRequestedInStock(1));
                Assert.IsTrue(GameStore.Instance.Save(path, scene.Game));
            }
            Assert.IsTrue(fort.BurnUp());
            Assert.AreEqual(0, Render.RenderBuilding.PresentGuards(fort, guards));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow((int)Building.Type.Hut, 3)]
        [DataRow((int)Building.Type.Tower, 6)]
        [DataRow((int)Building.Type.Fortress, 4)]
        public void SentriesMatchPresentDefenders(int type, int count)
        {
            var scenario = new Scenario();
            var home = scenario.AddTower(30, 24, count, (Building.Type)type);
            var guards = new uint[count];
            Assert.AreEqual(count, Render.RenderBuilding.PresentGuards(home, guards));
            Assert.AreEqual(count, guards.Distinct().Count());
            var defender = home.CallDefenderOut();
            Assert.IsNotNull(defender);
            Assert.AreEqual(count - 1, Render.RenderBuilding.PresentGuards(home, guards));
            CollectionAssert.DoesNotContain(guards.Take(count - 1).ToArray(), defender.Index);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(false, 0)]
        [DataRow(false, 1)]
        [DataRow(false, 2)]
        [DataRow(true, 0)]
        [DataRow(true, 1)]
        [DataRow(true, 2)]
        [DataRow(false, 3)]
        [DataRow(true, 3)]
        public void ArenaReservesGarrisonsAndPromotesOneKnightPerDuel(bool reload, int rank)
        {
            var scenario = new Scenario();
            scenario.AddCastleGarrison(1);
            var firstHome = scenario.AddTower(30, 24, 1, guards: 1);
            var arena = scenario.PlaceReady(35, 24, Building.Type.TrainingArena);
            var secondHome = scenario.AddTower(40, 24, 1, guards: 1);
            scenario.LinkBuildings(scenario.Castle, firstHome);
            scenario.LinkBuildings(firstHome, arena);
            scenario.LinkBuildings(arena, secondHome);
            var first = scenario.Game.GetSerf(firstHome.FirstKnight);
            var second = scenario.Game.GetSerf(secondHome.FirstKnight);
            Assert.AreEqual(15, arena.ArenaRanks);
            Assert.IsFalse(arena.SetArenaRanks(16));
            Assert.IsTrue(arena.SetArenaRanks(1 << rank));
            var initial = (Serf.Type)((int)Serf.Type.Knight0 + rank);
            var promoted = (Serf.Type)((int)initial + 1);
            first.SerfType = second.SerfType = initial;

            scenario.Advance(120, () => arena.ArenaParticipantCount == 2);
            Assert.AreEqual(4, UI.PopupBox.ArenaData(arena).Length, "Travelling knights have no portrait yet.");
            scenario.Advance(120, () => arena.ArenaDuelActive);
            Assert.IsTrue(arena.ArenaDuelActive, $"Knights are {first.SerfState} and {second.SerfState}.");
            Assert.AreEqual(2, arena.ArenaParticipantCount);
            Assert.AreEqual(1u, firstHome.ArenaReservedKnights);
            Assert.AreEqual(1u, secondHome.ArenaReservedKnights);
            Assert.IsTrue(first.TryGetArenaSparringPose(out _, out _, out int firstSide));
            Assert.IsTrue(second.TryGetArenaSparringPose(out _, out _, out int secondSide));
            Assert.AreEqual(-firstSide, secondSide);
            Assert.AreNotEqual(first.Index, firstHome.FirstKnight);
            Assert.AreNotEqual(second.Index, secondHome.FirstKnight);
            Assert.AreEqual(0u, scenario.Castle.ArenaReservedKnights);

            var game = scenario.Game;
            if (reload)
            {
                game = ReloadGame(game);
                arena = game.GetBuilding(arena.Index);
                firstHome = game.GetBuilding(firstHome.Index);
                secondHome = game.GetBuilding(secondHome.Index);
                first = game.GetSerf(first.Index);
                second = game.GetSerf(second.Index);
                Assert.IsTrue(arena.ArenaDuelActive && first.IsInsideTrainingArena && second.IsInsideTrainingArena);
            }

            Assert.AreEqual(1 << rank, arena.ArenaRanks);
            Assert.IsTrue(arena.SetArenaRanks(0));
            CollectionAssert.AreEquivalent(new[] { first.IsFemale ? -rank-1 : rank+1, second.IsFemale ? -rank-1 : rank+1 },
                UI.PopupBox.ArenaData(arena)[4..]);
            game.SetSpeed(10);
            uint started = game.GameTime;
            uint deadline = started + 120;
            while (arena.ArenaDuelActive && game.GameTime < deadline)
                game.Update();
            Assert.AreEqual(new uint[] { 11, 14, 18, 23 }[rank], game.GameTime - started);
            Assert.AreEqual(4, UI.PopupBox.ArenaData(arena).Length);
            var winner = first.ArenaPromotionAge >= 0 ? first : second;
            var loser = winner == first ? second : first;
            Assert.AreEqual(promoted, winner.SerfType);
            Assert.IsFalse(winner.TrainingAwayFrom(winner == first ? firstHome : secondHome));
            Assert.IsFalse(winner.CanTrainInArena);
            // The loser rises in every second duel (rule 56).
            bool both = loser.ArenaPromotionAge >= 0;
            var loserRank = both ? promoted : initial;
            Assert.AreEqual(loserRank, loser.SerfType);
            Assert.IsTrue(winner.ArenaPromotionAge >= 0);
            if (reload)
            {
                int age = winner.ArenaPromotionAge;
                game = ReloadGame(game);
                arena = game.GetBuilding(arena.Index);
                firstHome = game.GetBuilding(firstHome.Index);
                secondHome = game.GetBuilding(secondHome.Index);
                first = game.GetSerf(first.Index);
                second = game.GetSerf(second.Index);
                Assert.AreEqual(age, game.GetSerf(winner.Index).ArenaPromotionAge);
                Assert.AreEqual(both ? age : -1, game.GetSerf(loser.Index).ArenaPromotionAge);
                Assert.AreEqual(0, arena.ArenaParticipantCount);
                Assert.AreEqual(2u, firstHome.ArenaReservedKnights + secondHome.ArenaReservedKnights);
                game.SetSpeed(10);
            }
            while (game.GameTime < deadline && (firstHome.ArenaReservedKnights != 0 || secondHome.ArenaReservedKnights != 0))
                game.Update();

            Assert.AreEqual(first.Index, firstHome.FirstKnight, first.SerfState.ToString());
            Assert.AreEqual(second.Index, secondHome.FirstKnight, second.SerfState.ToString());
            Assert.AreEqual(promoted, game.GetSerf(winner.Index).SerfType);
            Assert.AreEqual(loserRank, game.GetSerf(loser.Index).SerfType);
            Assert.AreEqual(0, arena.ArenaParticipantCount);
            Assert.AreEqual(0u, firstHome.ArenaReservedKnights + secondHome.ArenaReservedKnights);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(true)]
        [DataRow(false)]
        public void ArenaReturnsBothKnightsWhenTheBuildingIsDemolished(bool duringDuel)
        {
            var scenario = new Scenario();
            scenario.AddCastleGarrison(1);
            var firstHome = scenario.AddTower(30, 24, 1, guards: 1);
            var arena = scenario.PlaceReady(35, 24, Building.Type.TrainingArena);
            var secondHome = scenario.AddTower(40, 24, 1, guards: 1);
            scenario.LinkBuildings(scenario.Castle, firstHome);
            scenario.LinkBuildings(firstHome, arena);
            scenario.LinkBuildings(arena, secondHome);
            uint first = firstHome.FirstKnight;
            uint second = secondHome.FirstKnight;
            scenario.Advance(120, () => duringDuel ? arena.ArenaDuelActive : arena.ArenaParticipantCount == 2);
            Assert.AreEqual(2, arena.ArenaParticipantCount);
            Assert.AreEqual(duringDuel, arena.ArenaDuelActive);
            var ranks = new[] { scenario.Game.GetSerf(first).SerfType, scenario.Game.GetSerf(second).SerfType };

            Assert.IsTrue(scenario.Game.DemolishBuilding(arena.Position, scenario.Defender));
            scenario.Advance(180, () => firstHome.ArenaReservedKnights + secondHome.ArenaReservedKnights == 0);

            Assert.AreEqual(first, firstHome.FirstKnight);
            Assert.AreEqual(second, secondHome.FirstKnight);
            Assert.AreEqual(0u, firstHome.ArenaReservedKnights + secondHome.ArenaReservedKnights);
            CollectionAssert.AreEqual(ranks, new[] { scenario.Game.GetSerf(first).SerfType, scenario.Game.GetSerf(second).SerfType });
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void ArenaKnightReturnsAcrossALongSeveredRoad(bool reload)
        {
            var scenario = new Scenario();
            scenario.AddCastleGarrison(1);
            var firstHome = scenario.AddTower(30, 24, 1, guards: 1);
            var arena = scenario.PlaceReady(53, 24, Building.Type.TrainingArena);
            var secondHome = scenario.AddTower(59, 24, 1, guards: 1);
            scenario.LinkBuildings(scenario.Castle, firstHome);
            scenario.LinkBuildings(firstHome, arena);
            scenario.LinkBuildings(arena, secondHome);
            uint first = firstHome.FirstKnight;
            uint second = secondHome.FirstKnight;
            scenario.Advance(300, () => arena.ArenaDuelActive);
            Assert.IsTrue(arena.ArenaDuelActive);
            var firstFlag = scenario.Game.GetFlag(firstHome.FlagIndex);
            Assert.IsTrue(scenario.Game.DemolishRoad(scenario.Map.MoveRight(firstFlag.Position), scenario.Defender));

            var game = scenario.Game;
            if (reload)
            {
                scenario.Advance(60, () => scenario.Map.Paths(game.GetSerf(first).Position) == 0 &&
                    !scenario.Map.HasBuilding(game.GetSerf(first).Position));
                Assert.AreEqual(0u, (uint)scenario.Map.Paths(game.GetSerf(first).Position));
                game = ReloadGame(game);
                firstHome = game.GetBuilding(firstHome.Index);
                secondHome = game.GetBuilding(secondHome.Index);
                arena = game.GetBuilding(arena.Index);
                game.SetSpeed(10);
            }
            uint deadline = game.GameTime + 300;
            while (game.GameTime < deadline && firstHome.ArenaReservedKnights + secondHome.ArenaReservedKnights != 0)
                game.Update();

            Assert.AreEqual(first, firstHome.FirstKnight);
            Assert.AreEqual(second, secondHome.FirstKnight);
            Assert.AreEqual(0u, firstHome.ArenaReservedKnights + secondHome.ArenaReservedKnights);
            Assert.AreEqual(0, arena.ArenaParticipantCount);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void CapturedGarrisonReleasesItsArenaPlaceAndVisitorKeepsHisOwner()
        {
            var scenario = new Scenario();
            scenario.AddCastleGarrison(1);
            var captured = scenario.AddTower(30, 24, 1, guards: 1);
            var arena = scenario.PlaceReady(35, 24, Building.Type.TrainingArena);
            var otherHome = scenario.AddTower(40, 24, 1, guards: 1);
            scenario.LinkBuildings(scenario.Castle, captured);
            scenario.LinkBuildings(captured, arena);
            scenario.LinkBuildings(arena, otherHome);
            var visitor = scenario.Game.GetSerf(captured.FirstKnight);
            uint other = otherHome.FirstKnight;
            scenario.Advance(120, () => arena.ArenaDuelActive);
            Assert.IsTrue(arena.ArenaDuelActive);

            scenario.Game.OccupyEnemyBuilding(captured, scenario.Invader.Index);
            scenario.Advance(300, () => visitor.SerfState == Serf.State.IdleInStock && otherHome.FirstKnight == other);

            Assert.AreEqual(scenario.Invader.Index, captured.Player);
            Assert.AreEqual(0u, captured.ArenaReservedKnights);
            Assert.AreNotEqual(visitor.Index, captured.FirstKnight);
            Assert.AreEqual(scenario.Defender.Index, visitor.Player);
            Assert.AreEqual(Serf.State.IdleInStock, visitor.SerfState);
            Assert.AreEqual(other, otherHome.FirstKnight);
            Assert.AreEqual(0u, otherHome.ArenaReservedKnights);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void GateFallMatchesTheWinningKnightsLastAction()
        {
            bool guardWon = false, attackerWon = false;
            for (int trial = 0; trial < 32 && !(guardWon && attackerWon); ++trial)
            {
                var scene = new Scenario();
                var hut = scene.AddTower(33, 24, 1, Building.Type.Hut);
                var guard = scene.Game.GetSerf(hut.FirstKnight);
                var attacker = scene.AddAttacker(hut, scene.Map.MoveDownRight(hut.Position));
                for (int i = 0; i < trial * 13; ++i) scene.Game.RandomInt();
                scene.Game.SetSpeed(1);
                scene.Advance(60, () => !guard.IsKnight || !attacker.IsKnight);
                Assert.AreNotEqual(guard.IsKnight, attacker.IsKnight);
                var fallen = guard.IsKnight ? attacker : guard;
                Assert.AreEqual(Serf.KnightDeathCounter, fallen.Counter);
                if (Environment.GetEnvironmentVariable("WIMPELTAL_GATE_FALL") is { } path)
                    Assert.IsTrue(GameStore.Instance.Save(path + (guard.IsKnight ? "-guard.save" : "-attacker.save"), scene.Game));
                if (guard.IsKnight)
                {
                    Assert.IsTrue(guard.ReturningFromDuel);
                    Assert.AreEqual(1, DuelPose.Knockback(fallen).Frame);
                    guardWon = true;
                }
                else
                {
                    while (DuelPose.Transition(scene.Game, attacker)?.FinishPhase < DuelPose.Contact)
                    {
                        Assert.AreEqual(0, DuelPose.Knockback(fallen).Frame);
                        scene.Game.Update();
                    }
                    Assert.AreEqual(DuelPose.Contact, DuelPose.Transition(scene.Game, attacker)?.FinishPhase);
                    Assert.AreEqual(1, DuelPose.Knockback(fallen).Frame);
                    attackerWon = true;
                }
                scene.Game.Close();
            }
            Assert.IsTrue(guardWon && attackerWon);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void GateDefenderAndAttackerAreAlreadyOnTheirFightingSidesBeforeFirstStrike()
        {
            var scenario = new Scenario();
            var hut = scenario.AddTower(33, 24, 1, Building.Type.Hut);
            var defender = scenario.Game.GetSerf(hut.FirstKnight);
            var attacker = scenario.AddAttacker(hut, scenario.Map.MoveDownRight(hut.Position));
            int exits = 0;
            scenario.Advance(30, () =>
            {
                if (defender.SerfState == Serf.State.LeavingBuilding)
                {
                    ++exits;
                    Assert.AreEqual(-DuelPose.Stance, DuelPose.FlagOffset(defender));
                    Assert.AreEqual(DuelPose.Stance, DuelPose.Transition(scenario.Game, attacker)?.X);
                }
                return attacker.SerfState == Serf.State.KnightAttacking;
            });
            Assert.IsTrue(exits > 0);
            Assert.AreEqual(Serf.State.KnightDefending, defender.SerfState);
            Assert.AreEqual(defender.Position, attacker.Position);
            Assert.IsTrue(DuelPose.AttackerRight(attacker) && DuelPose.AttackerRight(defender));
            scenario.Advance(25, () => !defender.IsKnight || !attacker.IsKnight);
            if (defender.IsKnight)
                Assert.AreEqual(-DuelPose.Stance, DuelPose.FlagOffset(defender));
            else
                Assert.AreEqual(DuelPose.Stance, DuelPose.Transition(scenario.Game, attacker)?.X);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(2)]
        [DataRow(3)]
        [DataRow(4)]
        [DataRow(5)]
        public void JoinedKnightsKeepTheirSidesAndOpponentAcrossReload(int fromDefender)
        {
            var scenario = new Scenario();
            uint start = scenario.Map.Position(40, 40);
            var defender = scenario.AddAttacker(scenario.Castle, start, owner: scenario.Defender);
            var attacker = scenario.AddAttacker(scenario.Castle, scenario.Map.Move(start, (Direction)fromDefender));
            scenario.Advance(10, () => attacker.SerfState == Serf.State.KnightPrepareAttackingFree);
            Assert.AreEqual(Serf.State.KnightPrepareAttackingFree, attacker.SerfState);
            int side = fromDefender is 0 or 1 or 5 ? 1 : -1;
            Assert.AreEqual(side * DuelPose.Stance, DuelPose.Transition(scenario.Game, attacker)?.X);
            var game = ReloadGame(scenario.Game);
            attacker = game.GetSerf(attacker.Index);
            defender = game.GetSerf(defender.Index);
            Assert.AreEqual((int)defender.Index, attacker.AttackingDefenderIndex);
            game.SetSpeed(10);
            for (int i = 0; i < 500 && attacker.SerfState != Serf.State.KnightAttackingFree; ++i)
                game.Update();
            Assert.AreEqual(Serf.State.KnightAttackingFree, attacker.SerfState);
            Assert.AreEqual(Serf.State.KnightDefendingFree, defender.SerfState);
            Assert.AreEqual(side > 0, DuelPose.AttackerRight(attacker));
            Assert.AreEqual(side > 0, DuelPose.AttackerRight(defender));
            for (int i = 0; i < 500 && attacker.IsKnight && defender.IsKnight; ++i)
                game.Update();
            Assert.AreNotEqual(attacker.IsKnight, defender.IsKnight);
            var winner = attacker.IsKnight ? attacker : defender;
            var loser = attacker.IsKnight ? defender : attacker;
            int winnerSide = attacker.IsKnight ? side : -side;
            Assert.AreEqual(winnerSide * DuelPose.Stance, DuelPose.Transition(game, winner)?.X);
            Assert.AreEqual(side > 0, DuelPose.AttackerRight(loser));
            for (int i = 0; i < 500 && !loser.RemovedFromGame; ++i)
                game.Update();
            Assert.IsTrue(loser.RemovedFromGame);
            Assert.AreSame(winner, game.GetSerfAtPosition(winner.Position));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ReloadRebuildsMilitaryScoresFromKnightsOfEachPlayer()
        {
            var scenario = new Scenario();
            scenario.AddCastleGarrison(2);
            var post = scenario.AddTower(32, 24, 4, Building.Type.Tower, scenario.Invader);
            var game = scenario.Game;
            game.GetSerf(post.FirstKnight).SerfType = Serf.Type.Knight2;
            // Simulate inflated totals in saves made after several loads in older versions.
            scenario.Invader.IncreaseMilitaryScore(99);
            for (int round = 0; round < 2; ++round)
            {
                game = ReloadGame(game);
                foreach (var player in game.Players)
                {
                    var knights = game.GetPlayerSerfs(player).Where(serf => serf.IsKnight);
                    uint expected = (uint)knights.Sum(knight => 1 << (knight.SerfType - Serf.Type.Knight0));
                    Assert.IsTrue(expected > 0);
                    Assert.AreEqual(expected, player.TotalMilitaryScore);
                }
            }
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(true)]
        [DataRow(false)]
        public void PackedLegacyRankIsCountedOnlyForItsActualOwner(bool binary)
        {
            var scenario = new Scenario();
            var knight = scenario.Game.CreateSerf();
            var defender = scenario.Defender;
            var owner = scenario.Invader;
            uint originalScore = defender.TotalMilitaryScore;
            byte packed = (byte)(((int)Serf.Type.Knight2 << 2) | (int)owner.Index);
            if (binary)
            {
                byte[] record = new byte[16];
                record[0] = packed;
                record[10] = (byte)Serf.State.DefendingTower;
                using var reader = new BinaryReader(new MemoryStream(record));
                knight.ReadFrom(new SaveReaderBinary(reader));
            }
            else
            {
                var data = new ConfigFile();
                string section = $"serf {knight.Index}";
                data.SetValue(section, "type", packed.ToString());
                data.SetValue(section, "pos", "0,0");
                foreach (var field in new[] { "animation", "counter", "state.tick", "state" })
                    data.SetValue(section, field, "0");
                knight.ReadFrom(new SaveReaderTextSection(data, section));
            }
            Assert.AreEqual(originalScore, defender.TotalMilitaryScore);
            Assert.AreEqual(4u, owner.TotalMilitaryScore);
            Assert.AreEqual(1u, owner.GetSerfCount(Serf.Type.Knight2));
            knight.SerfType = Serf.Type.Knight3;
            Assert.AreEqual(8u, owner.TotalMilitaryScore);
            Assert.AreEqual(0u, owner.GetSerfCount(Serf.Type.Knight2));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void LandRouteCannotCrossWaterBetweenTwoDryBanks()
        {
            var map = new Map(new MapGeometry(3), null);
            var generator = new FlatGrassMapGenerator(map);
            uint start = map.Position(12, 12), goal = map.MoveDownRight(start);
            generator.GetLandscape()[start].TypeUp = Map.Terrain.Water0;
            generator.GetLandscape()[start].TypeDown = Map.Terrain.Water0;
            map.InitTiles(generator);
            var game = new Game(map, new global::Wimpeltal.Random(Scenario.Seed));
            var knight = new Serf(game, 1) { Position = start };
            Assert.IsFalse(map.IsInWater(start) || map.IsInWater(goal));
            Assert.IsTrue(map.RoadSegmentInWater(start, Direction.DownRight));
            Assert.IsFalse(knight.TryFindLandStep(pos => pos == goal, 1, out _));
            Assert.IsTrue(knight.TryFindLandStep(pos => pos == goal, 2, out var step));
            Assert.IsFalse(map.RoadSegmentInWater(start, step));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow((int)Building.Type.Tower)]
        [DataRow((int)Building.Type.Fortress)]
        public void ManualPatrolKeepsOneGuardEvenIfGarrisonChanges(int type)
        {
            var scenario = new Scenario();
            var home = scenario.AddTower(32, 24, 2, (Building.Type)type);
            Assert.AreEqual(1, home.ManualPatrolSize);
            Assert.IsTrue(home.TrySendPatrol(scenario.Defender));
            home.CallDefenderOut(false);
            scenario.Advance(2);
            Assert.AreEqual(1u, home.KnightCount);
            var other = scenario.AddTower(38, 24, 1, (Building.Type)type);
            Assert.IsFalse(other.CanSendPatrol(scenario.Defender));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void CapturingPostCancelsOrdersFromPreviousOwner()
        {
            var scenario = new Scenario();
            var post = scenario.AddTower(32, 24, 2);
            Assert.IsTrue(post.TrySendPatrol(scenario.Defender));
            post.ObserveDefensivePatrolAttack();
            Assert.IsTrue(post.ManualPatrolActive && post.DefensivePatrolActive);
            scenario.Invader.BuildingCaptured(post);
            Assert.IsFalse(post.ManualPatrolActive || post.DefensivePatrolActive);
            Assert.IsTrue(post.CanSendPatrol(scenario.Invader));
        }

        static Game ReloadGame(Game game)
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".save");
            try
            {
                Assert.IsTrue(GameStore.Instance.Save(path, game));
                return HeadlessGame.Load(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        // E5: the arena never takes the last knight of a post, also after loading.
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ArenaNeverTakesTheLastKnightOfAPost(bool reload)
        {
            var scenario = new Scenario();
            var castleGuard = scenario.AddCastleGarrison(1).Single();
            castleGuard.SerfType = Serf.Type.Knight0;
            // Posts of one knight want no reinforcement, so each stays alone.
            for (int i = 0; i < 4; ++i)
                scenario.Defender.SetKnightOccupation(i, 0x00);
            var firstHome = scenario.AddTower(30, 24, 1);
            var arena = scenario.PlaceReady(35, 24, Building.Type.TrainingArena);
            var secondHome = scenario.AddTower(40, 24, 1);
            scenario.LinkBuildings(scenario.Castle, firstHome);
            scenario.LinkBuildings(firstHome, arena);
            scenario.LinkBuildings(arena, secondHome);
            uint first = firstHome.FirstKnight, second = secondHome.FirstKnight;
            var game = scenario.Game;
            if (reload)
            {
                game = ReloadGame(game);
                arena = game.GetBuilding(arena.Index);
                firstHome = game.GetBuilding(firstHome.Index);
                secondHome = game.GetBuilding(secondHome.Index);
            }

            game.SetSpeed(10);
            uint end = game.GameTime + 120;
            while (game.GameTime < end)
            {
                game.Update();
                Assert.AreEqual(0, arena.ArenaParticipantCount, "A lone knight was sent to the arena.");
            }
            Assert.AreEqual(first, firstHome.FirstKnight);
            Assert.AreEqual(second, secondHome.FirstKnight);
            Assert.AreEqual(0u, firstHome.ArenaReservedKnights + secondHome.ArenaReservedKnights +
                game.GetBuilding(scenario.Castle.Index).ArenaReservedKnights);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ArenaTakesOneOfTwoKnightsAndTheOtherStays(bool reload)
        {
            var scenario = new Scenario();
            scenario.AddCastleGarrison(1);
            var firstHome = scenario.AddTower(30, 24, 2);
            var arena = scenario.PlaceReady(35, 24, Building.Type.TrainingArena);
            var secondHome = scenario.AddTower(40, 24, 2);
            scenario.LinkBuildings(scenario.Castle, firstHome);
            scenario.LinkBuildings(firstHome, arena);
            scenario.LinkBuildings(arena, secondHome);
            scenario.Advance(120, () => arena.ArenaParticipantCount == 2);
            Assert.AreEqual(2, arena.ArenaParticipantCount);
            Assert.AreEqual(1u, firstHome.ArenaReservedKnights);
            Assert.AreEqual(1u, secondHome.ArenaReservedKnights);

            var game = scenario.Game;
            if (reload)
            {
                game = ReloadGame(game);
                arena = game.GetBuilding(arena.Index);
                firstHome = game.GetBuilding(firstHome.Index);
                secondHome = game.GetBuilding(secondHome.Index);
                Assert.AreEqual(2, arena.ArenaParticipantCount);
            }

            // The remaining knight of each post stays home until both visitors are back.
            game.SetSpeed(10);
            uint end = game.GameTime + 240;
            while (game.GameTime < end && firstHome.ArenaReservedKnights + secondHome.ArenaReservedKnights != 0)
            {
                game.Update();
                foreach (var home in new[] { firstHome, secondHome })
                    Assert.IsTrue(home.HasKnight(), $"Post {home.Index} was left empty.");
            }
            Assert.AreEqual(0u, firstHome.ArenaReservedKnights + secondHome.ArenaReservedKnights, "Both knights came home.");
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void ArenaDispatchesTheNextPairWhileThePreviousPairTravelsHome()
        {
            var scenario = new Scenario();
            scenario.AddCastleGarrison(1);
            var first = scenario.AddTower(30, 24, 1, guards: 1);
            var arena = scenario.PlaceReady(35, 24, Building.Type.TrainingArena);
            var second = scenario.AddTower(40, 24, 1, guards: 1);
            var third = scenario.AddTower(45, 24, 1, guards: 1);
            var fourth = scenario.AddTower(50, 24, 1, guards: 1);
            scenario.LinkBuildings(scenario.Castle, first);
            scenario.LinkBuildings(first, arena);
            scenario.LinkBuildings(arena, second);
            scenario.Advance(120, () => arena.ArenaDuelActive);
            Assert.IsTrue(arena.ArenaDuelActive);

            scenario.LinkBuildings(second, third);
            scenario.LinkBuildings(third, fourth);
            scenario.Advance(14, () => !arena.ArenaDuelActive);
            Assert.IsFalse(arena.ArenaDuelActive);
            Assert.AreEqual(2, arena.ArenaParticipantCount);
            // The first pair is still returning. Only the two other posts may send knights.
            foreach (var post in new[] { first, second, third, fourth })
                Assert.AreEqual(1u, post.ArenaReservedKnights);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void InterceptingArenaKnightCompletesRealDuelAndSettlesReservation(bool returning)
        {
            var scenario = new Scenario();
            scenario.AddCastleGarrison(1);
            var home = scenario.AddTower(30, 24, 1, guards: 1);
            var arena = scenario.PlaceReady(35, 24, Building.Type.TrainingArena);
            var other = scenario.AddTower(40, 24, 1, guards: 1);
            var trainee = scenario.Game.GetSerf(home.FirstKnight);
            scenario.LinkBuildings(home, arena);
            scenario.LinkBuildings(arena, other);
            if (returning)
                scenario.Advance(120, () => arena.ArenaDuelActive);
            scenario.Advance(90, () => trainee.SerfState == Serf.State.Walking &&
                trainee.Position == scenario.Map.Position(33, 25) && trainee.Counter > 50);
            Assert.AreEqual(scenario.Map.Position(33, 25), trainee.Position);
            var invader = scenario.AddAttacker(scenario.Castle, scenario.Map.MoveUp(trainee.Position));
            scenario.Advance(2, () => invader.SerfState == Serf.State.KnightEngageDefendingFree);
            Assert.AreEqual(Serf.State.KnightEngageAttackingFree, trainee.SerfState);
            Assert.AreEqual(1u, home.ArenaReservedKnights);

            var game = ReloadGame(scenario.Game);
            game.SetSpeed(10);
            trainee = game.GetSerf(trainee.Index);
            invader = game.GetSerf(invader.Index);
            home = game.GetBuilding(home.Index);
            for (int i = 0; i < 300 && trainee.SerfState != Serf.State.KnightAttackingFree; ++i)
                game.Update();
            Assert.AreEqual(Serf.State.KnightAttackingFree, trainee.SerfState);
            Assert.AreEqual(Serf.State.KnightDefendingFree, invader.SerfState);
            for (int i = 0; i < 1200 && home.ArenaReservedKnights > 0; ++i)
                game.Update();
            Assert.AreNotEqual(trainee.IsKnight, invader.IsKnight);
            Assert.AreEqual(0u, home.ArenaReservedKnights);
            if (trainee.IsKnight)
                Assert.AreEqual(trainee.Index, home.FirstKnight);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void OrphanedDuelInOldSaveResumesAssaultInsteadOfBlockingPatrol()
        {
            var scenario = new Scenario();
            var start = scenario.Map.Position(40, 40);
            var invader = scenario.AddAttacker(scenario.Castle, start);
            var guard = scenario.AddAttacker(scenario.Castle, scenario.Map.MoveRight(start), owner: scenario.Defender);
            scenario.Advance(2, () => invader.SerfState == Serf.State.KnightEngageDefendingFree);
            Assert.AreEqual(Serf.State.KnightEngageDefendingFree, invader.SerfState);
            scenario.Game.DeleteSerf(guard);
            var game = ReloadGame(scenario.Game);
            game.SetSpeed(10);
            invader = game.GetSerf(invader.Index);
            for (int i = 0; i < 100 && invader.Position == start; ++i)
                game.Update();
            Assert.AreNotEqual(start, invader.Position);
            Assert.IsTrue(invader.ThreatensMilitaryOf(scenario.Defender.Index));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void PatrolAllowsAnInterceptedKnightToFinishTheCurrentStride()
        {
            var scenario = new Scenario();
            var castle = scenario.Castle;
            scenario.AddCastleGarrison(4);
            var invaders = DirectionCycleCW.CreateDefault().Take(5)
                .Select(direction => scenario.AddAttacker(castle, scenario.Move(castle.Position, direction, 6))).ToArray();
            var remaining = new int[invaders.Length];
            int interrupted = 0;
            scenario.Advance(30, () =>
            {
                for (int i = 0; i < invaders.Length; ++i)
                {
                    var knight = invaders[i];
                    if (remaining[i] > 32 && knight.SerfState == Serf.State.KnightEngageAttackingFree)
                    {
                        Assert.IsTrue(knight.Counter >= remaining[i] - 10);
                        ++interrupted;
                    }
                    remaining[i] = knight.SerfState == Serf.State.KnightFreeWalking && knight.Animation < 81
                        ? knight.Counter : 0;
                }
                return interrupted > 0;
            });
            Assert.IsTrue(interrupted > 0);
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void CastleDispatchesFourAndFightsInParallelThenRecallsSurvivors(bool sameFront)
        {
            var scenario = new Scenario();
            var castle = scenario.Castle;
            var defenders = scenario.AddCastleGarrison(4);
            var starts = sameFront
                ? Enumerable.Range(23, 5).Select(row => scenario.Map.Position(30, (uint)row))
                : DirectionCycleCW.CreateDefault().Take(5).Select(direction => scenario.Move(castle.Position, direction, 6));
            var invaders = starts.Select(start => scenario.AddAttacker(castle, start)).ToArray();

            // The recall check needs surviving guards. Start the battle on the original
            // seed regardless of how many random draws recruitment used during setup.
            var battleSeed = new global::Wimpeltal.Random(Scenario.Seed);
            for (int i = 0; i < battleSeed.State.Length; ++i)
                scenario.Game.GetRandom().State[i] = battleSeed.State[i];

            int peakPatrol = 0;
            int peakFights = 0;
            int farthest = 0;
            var exitedThroughEntrance = new System.Collections.Generic.HashSet<Serf>();
            scenario.Advance(150, () =>
            {
                var patrolling = defenders.Where(knight => knight.PatrolHome == castle.Index && knight.IsKnight).ToArray();
                var leaving = patrolling.Where(knight => knight.SerfState == Serf.State.LeavingBuilding).ToArray();
                Assert.IsTrue(leaving.Length <= 1);
                foreach (var knight in leaving)
                {
                    Assert.AreEqual(scenario.Map.MoveDownRight(castle.Position), knight.Position);
                    exitedThroughEntrance.Add(knight);
                }
                peakPatrol = Math.Max(peakPatrol, patrolling.Length);
                peakFights = Math.Max(peakFights, invaders.Count(knight => knight.SerfState == Serf.State.KnightAttackingFree));
                foreach (var knight in patrolling)
                    farthest = Math.Max(farthest, scenario.Map.Distance(castle.Position, knight.Position));
                return invaders.All(knight => !knight.IsKnight) && patrolling.Length == 0;
            });

            Console.WriteLine($"Castle patrol peaked at {peakPatrol} knights and {peakFights} concurrent fights, radius {farthest}.");
            Assert.AreEqual(4, peakPatrol);
            Assert.AreEqual(4, exitedThroughEntrance.Count);
            Assert.IsTrue(peakFights >= 2);
            Assert.IsTrue(farthest <= Building.CastlePatrolRadius);
            Assert.IsTrue(invaders.All(knight => !knight.IsKnight),
                string.Join(", ", invaders.Concat(defenders).Select(k => $"{k.Index}: {k.SerfState} at {k.Position}")));
            Assert.IsTrue(defenders.Any(knight => knight.IsKnight), "At least one guard must survive to exercise recall.");
            Assert.IsTrue(defenders.All(knight => !knight.IsKnight || knight.SerfState == Serf.State.DefendingCastle),
                string.Join(", ", defenders.Select(k => $"{k.Index}: {k.SerfState} at {k.Position} patrol {k.PatrolHome} active={castle.DefensivePatrolActive}")));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void OnlyGoldDeliveredToMilitaryBuildingsRaisesKnightMorale()
        {
            var scenario = new Scenario();
            var player = scenario.Defender;
            var map = scenario.Map;
            var game = scenario.Game;
            var warehouse = game.PlaceBuilding(map.Position(38, 24), Building.Type.Stock, player);
            Assert.IsNotNull(warehouse);
            while (!warehouse.IsDone)
                warehouse.BuildProgress();
            warehouse.Update(game.Tick);
            Assert.IsNotNull(warehouse.Inventory);
            game.AddGoldTotal(40);
            player.UpdateKnightMorale();
            uint baseline = player.KnightMorale;

            scenario.Castle.Inventory.PushResource(Resource.Type.GoldBar);
            warehouse.Inventory.PushResource(Resource.Type.GoldBar);
            player.UpdateKnightMorale();
            Assert.AreEqual(0u, player.GoldDeposited);
            Assert.AreEqual(baseline, player.KnightMorale);

            var tower = scenario.AddTower(36, 24, 1);
            tower.StockInit(1, Resource.Type.GoldBar, 4);
            Assert.IsTrue(tower.AddRequestedResource(Resource.Type.GoldBar, false));
            player.UpdateKnightMorale();
            Assert.AreEqual(baseline, player.KnightMorale);

            warehouse.Inventory.PopResource(Resource.Type.GoldBar);
            Assert.IsTrue(tower.RequestedResourceDelivered(Resource.Type.GoldBar));
            player.UpdateKnightMorale();
            Assert.AreEqual(1u, player.GoldDeposited);
            Assert.IsTrue(player.KnightMorale > baseline);
        }

        [TestMethod]
        public void BuildingDialogTour()
        {
            if (Environment.GetEnvironmentVariable("WIMPELTAL_DIALOG_SAVE") is not { } path) return;
            var scene = new Scenario();
            try
            {
                foreach (var type in Enum.GetValues<Building.Type>())
                {
                    if (!Building.IsAvailable(type) || type == Building.Type.Castle) continue;
                    uint x = 28u + 5u * ((uint)type % 6), y = 24u + 4u * ((uint)type / 6);
                    scene.Map.SetOwner(scene.Map.Position(x, y), scene.Defender.Index);
                    if (type is Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress)
                        scene.AddTower(x, y, type == Building.Type.Hut ? 2 : 4, type);
                    else
                        scene.PlaceReady(x, y, type);
                }
                Assert.IsTrue(GameStore.Instance.Save(path, scene.Game));
            }
            finally { scene.Game.Close(); }
        }

        [TestMethod]
        public void CastleRecallsPatrolEvenIfAThreatRemainsOutsideItsRadius()
        {
            var scenario = new Scenario();
            var castle = scenario.Castle;
            var defenders = scenario.AddCastleGarrison(4);
            var distant = scenario.AddAttacker(castle, scenario.Move(castle.Position, Direction.Right, 6), wait: true);
            scenario.Advance(170);
            Assert.IsTrue(distant.IsKnight && castle.DefensivePatrolActive);
            Assert.AreEqual(4, defenders.Count(knight => knight.PatrolHome == castle.Index));

            scenario.Advance(55);
            Assert.IsTrue(distant.IsKnight);
            Assert.IsFalse(castle.DefensivePatrolActive);
            Assert.IsTrue(defenders.All(knight => knight.SerfState == Serf.State.DefendingCastle));
            Assert.AreEqual(4u, scenario.Defender.CastleKnights);
        }

        [TestMethod]
        [DataRow(false, 4, 3)]
        [DataRow(true, 9, 6)]
        public void ManualPatrolIsReplacedWhileAwayAndReturnsToMainCastle(bool fortress, int garrisonSize, int patrolSize)
        {
            var scenario = new Scenario();
            var type = fortress ? Building.Type.Fortress : Building.Type.Tower;
            var defendingState = fortress ? Serf.State.DefendingFortress : Serf.State.DefendingTower;
            var building = scenario.AddTower(36, 24, garrisonSize, type);
            scenario.LinkToCastle(building);
            var knights = scenario.Game.GetPlayerSerfs(scenario.Defender).Where(serf => serf.SerfState == defendingState).ToArray();
            var order = UserActionData.CreateSendPatrolUserAction(1, scenario.Game, building.Index);
            Assert.AreEqual(ResponseType.Failed, order.ApplyToGame(scenario.Game, scenario.Invader.Index));
            Assert.AreEqual(ResponseType.Ok, order.ApplyToGame(scenario.Game, scenario.Defender.Index));
            Assert.AreEqual(ResponseType.Failed, order.ApplyToGame(scenario.Game, scenario.Defender.Index));

            int farthest = 0;
            int peakPatrol = 0;
            bool resuppliedDuringPatrol = false;
            var departed = new System.Collections.Generic.HashSet<Serf>();
            var returned = new System.Collections.Generic.HashSet<Serf>();
            scenario.Advance(300, () =>
            {
                var patrolling = knights.Where(knight => knight.PatrolHome == building.Index).ToArray();
                peakPatrol = Math.Max(peakPatrol, patrolling.Length);
                foreach (var knight in patrolling)
                {
                    departed.Add(knight);
                    farthest = Math.Max(farthest, scenario.Map.Distance(building.Position, knight.Position));
                }
                resuppliedDuringPatrol |= patrolling.Length == patrolSize && building.KnightCount > garrisonSize - patrolSize;
                foreach (var knight in departed)
                    if (knight.SerfState == Serf.State.IdleInStock && knight.IdleInStockInventoryIndex == scenario.Castle.Inventory.Index)
                        returned.Add(knight);
                return returned.Count == patrolSize;
            });

            Console.WriteLine($"{type} sent {peakPatrol} knights and reached radius {farthest} before returning.");
            Assert.AreEqual(patrolSize, peakPatrol);
            Assert.IsTrue(farthest > Building.CastlePatrolRadius && farthest <= Building.ManualPatrolRadius);
            Assert.IsTrue(resuppliedDuringPatrol, "The building can draw replacements before the patrol returns.");
            Assert.AreEqual(patrolSize, returned.Count, string.Join(", ", knights.Select(knight => $"{knight.SerfState} at {scenario.Map.Distance(knight.Position, scenario.Castle.Position)}, home {knight.PatrolHome}")));
        }

        // E6: players never patrol from the main castle on any input route.
        [TestMethod]
        public void PlayersCannotOrderAPatrolFromTheMainCastle()
        {
            var scenario = new Scenario();
            var castle = scenario.Castle;
            var knights = scenario.AddCastleGarrison(6);
            Assert.IsFalse(scenario.Defender.IsAI);
            Assert.IsFalse(castle.CanSendPatrol(scenario.Defender));
            Assert.IsFalse(castle.TrySendPatrol(scenario.Defender));
            var order = UserActionData.CreateSendPatrolUserAction(1, scenario.Game, castle.Index);
            Assert.AreEqual(ResponseType.Failed, order.ApplyToGame(scenario.Game, scenario.Defender.Index));
            scenario.Advance(25);
            Assert.IsTrue(knights.All(knight => !knight.IsManualPatrol && knight.SerfState == Serf.State.DefendingCastle));
        }

        // The AI keeps its castle patrols in support of nearby fights (AI.TrySupportNearbyFight).
        [TestMethod]
        public void ManualCastlePatrolSendsSixToTheFieldAndReturnsThemToTheInventory()
        {
            var scenario = new Scenario();
            var castle = scenario.Castle;
            var knights = scenario.AddCastleGarrison(6);
            scenario.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
            Assert.IsTrue(scenario.Defender.IsAI);
            Assert.IsTrue(castle.TrySendPatrol(scenario.Defender));
            scenario.Advance(25);
            Assert.IsTrue(knights.All(knight => knight.PatrolHome == castle.Index && knight.IsManualPatrol));
            Assert.IsFalse(castle.DefensivePatrolActive);
            bool joinedInventory = false;
            scenario.Advance(210, () =>
            {
                joinedInventory |= knights.Any(knight => knight.SerfState == Serf.State.IdleInStock &&
                    knight.IdleInStockInventoryIndex == castle.Inventory.Index);
                return knights.All(knight => knight.Position == castle.Position);
            });
            Assert.IsTrue(joinedInventory);
            Assert.IsTrue(knights.All(knight => knight.Position == castle.Position));
        }

        [TestMethod]
        [TestCategory("HeadlessSmoke")]
        public void LostKnightReachesCastleInsteadOfCirclingAnEnclosedFlag()
        {
            var scenario = new Scenario();
            var map = scenario.Map;
            for (uint y = 28; y <= 34; ++y)
            {
                for (uint x = 26; x <= 33; ++x)
                {
                    uint tile = map.Position(x, y);
                    map.SetOwner(tile, scenario.Defender.Index);
                    if (x == 26 || x == 33 || y == 28 || y == 34)
                        map.SetObject(tile, Map.Object.Stone0, 0);
                }
            }

            var from = PlaceFlag(29, 29);
            var to = PlaceFlag(31, 29);
            var road = new Road();
            road.Start(from.Position);
            for (uint tile = from.Position; tile != to.Position; tile = map.MoveRight(tile))
            {
                road.Extend(map, Direction.Right);
                map.AddPath(tile, Direction.Right);
                map.AddPath(map.MoveRight(tile), Direction.Left);
            }
            from.LinkWithFlag(to, false, Direction.Left, Direction.Right, road);

            var knight = scenario.Game.CreateSerf();
            var data = new ConfigFile();
            string section = $"serf {knight.Index}";
            data.SetValue(section, "pos", "30,27");
            Set("owner", scenario.Defender.Index);
            Set("type", (int)Serf.Type.Knight0);
            Set("animation", 82);
            Set("counter", 0);
            Set("state.tick", scenario.Game.Tick);
            Set("state", (int)Serf.State.Lost);
            Set("state.field_b", 0);
            knight.ReadFrom(new SaveReaderTextSection(data, section));
            map.SetSerfIndex(knight.Position, (int)knight.Index);
            scenario.Game.AddKnight(knight);

            scenario.Advance(60, () => knight.SerfState == Serf.State.IdleInStock);
            Assert.AreEqual(Serf.State.IdleInStock, knight.SerfState);
            Assert.AreEqual(scenario.Castle.Inventory.Index, knight.IdleInStockInventoryIndex);

            Flag PlaceFlag(uint x, uint y)
            {
                var flag = scenario.Game.CreateFlag();
                flag.Player = scenario.Defender.Index;
                flag.Position = map.Position(x, y);
                map.SetObject(flag.Position, Map.Object.Flag, (int)flag.Index);
                return flag;
            }

            void Set(string key, long value) => data.SetValue(section, key, FormattableString.Invariant($"{value}"));
        }

        [TestMethod]
        public void AutomaticTowerPatrolSendsTwoAndStaysWithinTwoTiles()
        {
            var scenario = new Scenario();
            var tower = scenario.AddTower(36, 24, 4);
            scenario.AddAttacker(tower, scenario.Move(tower.Position, Direction.Right, 5), wait: true);
            int peakPatrol = 0;
            int farthest = 0;
            scenario.Advance(215, () =>
            {
                var patrolling = scenario.Game.GetPlayerSerfs(scenario.Defender).Where(knight => knight.PatrolHome == tower.Index).ToArray();
                peakPatrol = Math.Max(peakPatrol, patrolling.Length);
                foreach (var knight in patrolling)
                    farthest = Math.Max(farthest, scenario.Map.Distance(tower.Position, knight.Position));
                return false;
            });
            Assert.AreEqual(2, peakPatrol);
            Assert.IsTrue(farthest <= Building.TowerPatrolRadius);
            Assert.AreEqual(4u, tower.KnightCount);
        }

        [TestMethod]
        public void ActiveCastlePatrolSurvivesSaveAndLoad()
        {
            var scenario = new Scenario();
            var castle = scenario.Castle;
            scenario.AddCastleGarrison(4);
            scenario.AddAttacker(castle, scenario.Move(castle.Position, Direction.Right, 6), wait: true);
            scenario.Advance(30);
            Assert.AreEqual(4u, scenario.Game.CountPatrolKnights(castle));

            string path = Path.Combine(Path.GetTempPath(), $"wimpeltal-patrol-{Guid.NewGuid():N}.save");
            try
            {
                Assert.IsTrue(GameStore.Instance.Save(path, scenario.Game));
                var loaded = HeadlessGame.Load(path);
                var loadedCastle = loaded.GetBuilding(castle.Index);
                Assert.IsTrue(loadedCastle.DefensivePatrolActive);
                Assert.AreEqual(4u, loaded.CountPatrolKnights(loadedCastle));

                loaded.SetSpeed(10);
                uint end = loaded.GameTime + 200;
                while (loaded.GameTime < end)
                    loaded.Update();
                Assert.IsFalse(loadedCastle.DefensivePatrolActive);
                Assert.AreEqual(0u, loaded.CountPatrolKnights(loadedCastle));
                Assert.AreEqual(4u, loaded.GetPlayer(scenario.Defender.Index).CastleKnights);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        [DataRow(29, 6, true, false)]
        [DataRow(40, 4, true, false)]
        [DataRow(40, 6, false, false)]
        [DataRow(30, 5, true, true)]
        public void CoopPartnerInterceptsOnlyWhenTwoCanStayBehind(int intelligence, int garrison, bool planning, bool assist)
        {
            var scene = new Scenario(coop:true);
            var game = scene.Game;
            game.TeamPlanning = planning;
            scene.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
            var tower = scene.AddTower(36, 24, garrison);
            var ally = game.GetPlayer(1);
            var target = scene.AddTower(43, 24, 1, Building.Type.Hut, owner:ally);
            var threat = scene.AddAttacker(target, scene.Map.Position(39, 24), wait:true);
            var stats = AIMatchStats.Enable(game);
            var ai = new AI(scene.Defender, PlayerInfo.Create(0, PlayerFace.KingRolph, (uint)intelligence, 20));
            Assert.IsTrue(game.AreAllies(scene.Defender.Index, ally.Index));
            Assert.IsTrue(threat.ThreatensMilitaryOf(ally.Index));
            Assert.AreEqual(assist, ai.TrySupportNearbyFight(game));
            Assert.AreEqual(assist ? 1 : 0, stats.For(0).AlliedPatrols);
            bool intercepted = false;
            scene.Advance(45, () => intercepted = threat.SerfState == Serf.State.KnightAttackingFree);
            Assert.AreEqual(assist, intercepted);
            Assert.IsTrue(tower.KnightCount >= 2);
            game.Close();
        }

        [TestMethod]
        [DataRow(29, false)]
        [DataRow(30, true)]
        public void IntelligenceThresholdControlsSupportForNeighboringSiege(int intelligence, bool sendsPatrol)
        {
            var scenario = new Scenario();
            var support = scenario.AddTower(36, 24, 4);
            var target = scenario.AddTower(43, 24, 1, Building.Type.Hut);
            var threat = scenario.AddAttacker(target, scenario.Map.Position(39, 24), wait: true);
            var ai = new AI(scenario.Defender,
                PlayerInfo.Create(0, PlayerFace.KumpyOnefinger, (uint)intelligence, 20));

            Assert.AreEqual(sendsPatrol, ai.TrySupportNearbyFight(scenario.Game));
            bool intercepted = false;
            scenario.Advance(45, () =>
            {
                intercepted |= threat.SerfState == Serf.State.KnightAttackingFree;
                return intercepted;
            });
            Assert.AreEqual(sendsPatrol ? 1u : 4u, support.KnightCount);
            Assert.IsFalse(target.DefensivePatrolActive);
            Assert.AreEqual(sendsPatrol, intercepted, "Only the supporting tower may intercept the attacker.");
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        [DataRow(false)]
        [DataRow(true)]
        public void LastCastleFallsToAnInvadingKnight(bool defeat)
        {
            var scene = new Scenario();
            var game = scene.Game;
            var enemy = scene.Map.Position(48, 24);
            Assert.IsTrue(game.BuildCastle(enemy, scene.Invader));
            scene.Invader.SetCastleKnightsWanted(1);
            var target = defeat ? scene.Castle : game.GetBuildingAtPosition(enemy);
            scene.Advance(120, () => game.GetBuildingAtPosition(enemy).IsDone);
            var winner = defeat ? scene.Invader : scene.Defender;
            var knights = DirectionCycleCW.CreateDefault()
                .Select(d => scene.AddAttacker(target, scene.Move(target.Position, d, 5), owner: winner)).ToArray();
            foreach (var knight in knights) knight.SerfType = Serf.Type.Knight4;
            var folder = Environment.GetEnvironmentVariable("WIMPELTAL_END_DIR");
            if (folder != null && int.TryParse(Environment.GetEnvironmentVariable("WIMPELTAL_END_MISSION"), out int mission))
                game.SetGameType((int)Game.GameType.Mission, mission - 1);
            bool approaching = false;
            scene.Advance(2400, () =>
            {
                if (game.IsGameEndPending) return true;
                bool occupying = !target.HasKnight() && knights.Any(k => k.SerfState == Serf.State.KnightOccupyEnemyBuilding);
                if (folder != null && occupying && !approaching)
                    Assert.IsTrue(GameStore.Instance.Save(Path.Combine(folder, defeat ? "Defeat.save" : "Victory.save"), game));
                approaching = occupying;
                return false;
            });
            Assert.AreEqual((int)winner.Index, game.WinningPlayer);
            Assert.IsTrue(game.IsGameEndPending);
            Assert.IsTrue(target.IsBurning);
        }

        sealed class Scenario
        {
            public const string Seed = "8667715887436237";
            public Game Game { get; }
            public Map Map => Game.Map;
            public Player Defender { get; }
            public Player Invader { get; }
            public Building Castle { get; }

            public Scenario(Action<Map, Map.LandscapeTile[]> configure = null, bool coop = false, bool legacyStart = false)
            {
                var terrain = new Map(new MapGeometry(3), null);
                var generator = new FlatGrassMapGenerator(terrain);
                configure?.Invoke(terrain, generator.GetLandscape());
                terrain.InitTiles(generator);
                Game = new Game(terrain, new global::Wimpeltal.Random(Seed)) { IsCoop = coop, RulesV44 = !legacyStart };
                Game.CreateBuilding(0);
                Game.CreateFlag(0);
                Game.CreateSerf(0);
                Defender = Game.InsertPlayer(0, 0, 0);
                if (coop) Game.InsertPlayer(1, 0, 0).InitView(PlayerInfo.PlayerColors[1], PlayerFace.YouRed);
                Invader = Game.InsertPlayer(coop ? 2u : 1u, 0, 0);
                if (coop) Game.InsertPlayer(3, 0, 0).InitView(PlayerInfo.PlayerColors[3], PlayerFace.You);
                Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                Invader.InitView(PlayerInfo.PlayerColors[1], PlayerFace.YouRed);
                Game.InitKnights();
                Assert.IsTrue(Game.BuildCastle(Map.Position(24, 24), Defender));
                Castle = Game.GetBuildingAtPosition(Map.Position(24, 24));
                Defender.SetCastleKnightsWanted(1);
                for (int i = 0; i < 4; ++i)
                    Defender.SetKnightOccupation(i, 0x31);
                Game.SetSpeed(10);
                Advance(120, () => Castle.IsDone);
                Assert.IsTrue(Castle.IsDone);
            }

            public Serf[] AddCastleGarrison(uint count)
            {
                Advance(1);
                Defender.SetCastleKnightsWanted(count);
                for (int i = (int)Defender.CastleKnights; i < count; ++i)
                {
                    var knight = Game.CreateSerf();
                    knight.Player = Defender.Index;
                    knight.SerfType = Serf.Type.Knight4;
                    knight.Position = Castle.Position;
                    Castle.ReturnPatrolKnight(knight);
                    Game.AddKnight(knight);
                }

                var defenders = Game.GetPlayerSerfs(Defender).Where(serf => serf.SerfState == Serf.State.DefendingCastle).ToArray();
                Assert.AreEqual(count, (uint)defenders.Length);
                foreach (var knight in defenders)
                    knight.SerfType = Serf.Type.Knight4;
                return defenders;
            }

            // Guards are elite knights placed first: the arena cannot train them and
            // the last knight of a post never leaves for it, so a guard keeps the
            // first trainee eligible (E5).
            public Building AddTower(uint x, uint y, int count, Building.Type type = Building.Type.Tower, Player owner = null,
                int guards = 0)
            {
                var tower = PlaceReady(x, y, type);
                if (owner != null) tower.Player = owner.Index;
                tower.SetOccupied();
                for (int i = 0; i < guards + count; ++i)
                {
                    var knight = Game.CreateSerf();
                    knight.InitDefendingKnight(tower);
                    if (i < guards)
                        knight.SerfType = Serf.Type.Knight4;
                    tower.PlaceKnight(knight.Index);
                    Game.AddKnight(knight);
                }
                return tower;
            }

            public Building PlaceReady(uint x, uint y, Building.Type type)
            {
                var building = Game.PlaceBuilding(Map.Position(x, y), type, Defender);
                Assert.IsNotNull(building);
                while (!building.IsDone)
                    building.BuildProgress();
                return building;
            }

            public void LinkToCastle(Building building) => LinkBuildings(Castle, building);

            public void LinkBuildings(Building start, Building building)
            {
                var origin = Game.GetFlag(start.FlagIndex);
                var end = Game.GetFlag(building.FlagIndex);
                var road = new Road();
                road.Start(origin.Position);
                for (uint tile = origin.Position; tile != end.Position; tile = Map.MoveRight(tile))
                {
                    Map.SetOwner(tile, Defender.Index);
                    road.Extend(Map, Direction.Right);
                    Map.AddPath(tile, Direction.Right);
                    Map.AddPath(Map.MoveRight(tile), Direction.Left);
                }
                Map.SetOwner(end.Position, Defender.Index);
                origin.LinkWithFlag(end, false, Direction.Left, Direction.Right, road);
            }

            public Serf AddAttacker(Building target, uint start, bool wait = false, Player owner = null)
            {
                var knight = Game.CreateSerf();
                string section = $"serf {knight.Index}";
                var data = new ConfigFile();
                uint flag = Map.MoveDownRight(target.Position);
                data.SetValue(section, "pos", $"{Map.PositionColumn(start)},{Map.PositionRow(start)}");
                Set("owner", (owner ?? Invader).Index);
                Set("type", (int)Serf.Type.Knight0);
                Set("animation", 82);
                Set("counter", wait ? int.MaxValue : 0);
                Set("state.tick", Game.Tick);
                Set("state", (int)Serf.State.KnightFreeWalking);
                Set("state.dist1", Map.DistanceX(start, flag));
                Set("state.dist2", Map.DistanceY(start, flag));
                Set("state.neg_dist", 0);
                Set("state.neg_dist2", 0);
                Set("state.flags", start == flag ? 8 : 0);
                Set("military_assault", target.Index);
                knight.ReadFrom(new SaveReaderTextSection(data, section));
                Map.SetSerfIndex(start, (int)knight.Index);
                Game.AddKnight(knight);
                return knight;

                void Set(string key, long value) => data.SetValue(section, key, FormattableString.Invariant($"{value}"));
            }

            public uint Move(uint start, Direction direction, int distance)
            {
                for (int i = 0; i < distance; ++i)
                    start = Map.Move(start, direction);
                return start;
            }

            public void Advance(uint seconds, Func<bool> tick = null)
            {
                uint end = Game.GameTime + seconds;
                while (Game.GameTime < end)
                {
                    Game.Update();
                    if (tick?.Invoke() == true)
                        break;
                }
            }
        }
    }
}
