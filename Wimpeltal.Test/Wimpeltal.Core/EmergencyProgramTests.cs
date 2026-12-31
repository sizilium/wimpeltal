using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class EmergencyProgramTests
    {
        [TestMethod]
        public void DemolishingLastStonecutterWithEnoughPlanksDoesNotTriggerAnEmergency()
        {
            var (game, player, inventory, cutter) = CreateSettlement();
            inventory.SetCountOf(Resource.Type.Plank, 2);
            Assert.IsTrue(game.DemolishBuilding(cutter.Position, player));

            Advance(game, 310);

            Assert.IsFalse(player.EmergencyProgramActive);
            Assert.IsFalse(player.HasAnyNotification);
        }

        [TestMethod]
        public void AShortageMustPersistBeforeTheEmergencyStarts()
        {
            var (game, player, inventory, cutter) = CreateSettlement();
            Assert.IsTrue(game.DemolishBuilding(cutter.Position, player));

            inventory.SetCountOf(Resource.Type.Plank, 0);
            Advance(game, 120);
            Assert.IsFalse(player.HasAnyNotification);

            inventory.SetCountOf(Resource.Type.Plank, 2);
            Advance(game, 1);
            inventory.SetCountOf(Resource.Type.Plank, 0);
            Advance(game, 250);
            Assert.IsFalse(player.HasAnyNotification);

            Advance(game, 51);
            Assert.IsTrue(player.EmergencyProgramActive);
            Assert.AreEqual(Notification.Type.EmergencyActive, player.PopNotification().NotificationType);

            inventory.SetCountOf(Resource.Type.Plank, 2);
            Advance(game, 30);
            Assert.IsTrue(player.EmergencyProgramActive);
            Assert.IsFalse(player.HasAnyNotification);

            inventory.SetCountOf(Resource.Type.Plank, 0);
            Advance(game, 1);
            inventory.SetCountOf(Resource.Type.Plank, 2);
            Advance(game, 59);
            Assert.IsTrue(player.EmergencyProgramActive);
            Advance(game, 2);
            Assert.IsFalse(player.EmergencyProgramActive);
            Assert.AreEqual(Notification.Type.EmergencyNeutral, player.PopNotification().NotificationType);
        }

        [TestMethod]
        public void NewProductionResetsOnlyTheShortageForItsMaterial()
        {
            var (game, player, inventory, _) = CreateSettlement();
            var mill = game.GetPlayerBuildings(player, Building.Type.Sawmill).Single();
            Assert.IsTrue(game.DemolishBuilding(mill.Position, player));
            inventory.SetCountOf(Resource.Type.Plank, 1);
            inventory.SetCountOf(Resource.Type.Stone, 0);

            Advance(game, 250);
            Assert.IsFalse(player.EmergencyProgramActive);
            player.IncreaseResourceCount(Resource.Type.Plank);
            Advance(game, 51);
            Assert.IsTrue(player.EmergencyProgramActive, "Making planks does not clear a persistent stone shortage.");

            var (secondGame, secondPlayer, secondInventory, cutter) = CreateSettlement();
            Assert.IsTrue(secondGame.DemolishBuilding(cutter.Position, secondPlayer));
            secondInventory.SetCountOf(Resource.Type.Plank, 0);
            Advance(secondGame, 250);
            secondPlayer.IncreaseResourceCount(Resource.Type.Plank);
            Advance(secondGame, 120);
            Assert.IsFalse(secondPlayer.HasAnyNotification, "New plank production delays intervention.");
        }

        [TestMethod]
        public void MissingSawmillAndNoPlanksStartQuicklyAndDeliveriesAloneDoNotEndTheProgram()
        {
            var (game, player, inventory, _) = CreateSettlement();
            var mill = game.GetPlayerBuildings(player, Building.Type.Sawmill).Single();
            Assert.IsTrue(game.DemolishBuilding(mill.Position, player));
            inventory.SetCountOf(Resource.Type.Plank, 0);
            Advance(game, 16);
            Assert.IsTrue(player.EmergencyProgramActive);
            Assert.AreEqual(Notification.Type.EmergencyActive, player.PopNotification().NotificationType);

            inventory.SetCountOf(Resource.Type.Plank, 3);
            inventory.SetCountOf(Resource.Type.Stone, 2);
            Advance(game, 120);
            Assert.IsTrue(player.EmergencyProgramActive);
            Assert.IsFalse(player.HasAnyNotification);

            BuildFinished(game, player, 24, 16, Building.Type.Sawmill);
            Advance(game, 59);
            Assert.IsTrue(player.EmergencyProgramActive);
            Advance(game, 2);
            Assert.IsFalse(player.EmergencyProgramActive);
            Assert.AreEqual(Notification.Type.EmergencyNeutral, player.PopNotification().NotificationType);
        }

        [TestMethod]
        public void SavingPreservesActiveAndCompletedEmergencyProgram()
        {
            var (game, player, inventory, cutter) = CreateSettlement();
            Assert.IsTrue(game.DemolishBuilding(cutter.Position, player));
            inventory.SetCountOf(Resource.Type.Plank, 0);
            Advance(game, 301);
            Assert.IsTrue(player.EmergencyProgramActive);
            Assert.AreEqual(Notification.Type.EmergencyActive, player.PopNotification().NotificationType);

            string path = Path.Combine(Path.GetTempPath(), $"wimpeltal-emergency-{Guid.NewGuid():N}.save");
            try
            {
                Assert.IsTrue(GameStore.Instance.Save(path, game));
                var loaded = HeadlessGame.Load(path);
                var loadedPlayer = loaded.GetPlayer(player.Index);
                var loadedInventory = loaded.GetPlayerInventories(loadedPlayer).Single();
                Assert.IsTrue(loadedPlayer.EmergencyProgramActive);
                Assert.IsFalse(loadedPlayer.HasAnyNotification);
                loadedInventory.SetCountOf(Resource.Type.Plank, 2);
                Advance(loaded, 61);
                Assert.IsFalse(loadedPlayer.EmergencyProgramActive);
                Assert.AreEqual(Notification.Type.EmergencyNeutral, loadedPlayer.PopNotification().NotificationType);

                Assert.IsTrue(GameStore.Instance.Save(path, loaded));
                var reloaded = HeadlessGame.Load(path);
                var reloadedPlayer = reloaded.GetPlayer(player.Index);
                reloaded.GetPlayerInventories(reloadedPlayer).Single().SetCountOf(Resource.Type.Plank, 0);
                Advance(reloaded, 310);
                Assert.IsFalse(reloadedPlayer.EmergencyProgramActive);
                Assert.IsFalse(reloadedPlayer.HasAnyNotification);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void CastleReservesExistingPlanksAndReleasesThemOnlyForASawmill()
        {
            var (game, player, inventory, _) = CreateSettlement();
            var warehouse = game.GetFlag(inventory.Flag);
            var site = game.GetFlag(game.PlaceBuilding(game.Map.Position(16, 22), Building.Type.Farm, player).FlagIndex);
            site.Building.DoneLeveling();
            Connect(warehouse, site, Direction.Down);
            inventory.SetCountOf(Resource.Type.Plank, 4);
            Advance(game, 5);
            Assert.AreEqual(3u, inventory.GetCountOf(Resource.Type.Plank), "Other work may use the surplus.");
            if (inventory.IsQueueFull())
            {
                var resource = Resource.Type.None;
                uint destination = 0;
                inventory.GetResourceFromQueue(ref resource, ref destination);
                Assert.IsTrue(warehouse.DropResource(resource, destination));
            }

            var sawmill = game.PlaceBuilding(game.Map.Position(16, 25), Building.Type.Sawmill, player);
            var sawmillFlag = game.GetFlag(sawmill.FlagIndex);
            Connect(site, sawmillFlag, Direction.Down);
            sawmill.DoneLeveling();
            Assert.IsTrue(FlagSearch.Single(warehouse, (flag, _) => flag == sawmillFlag, false, true, null),
                $"Road to sawmill has transporters ({warehouse.Transporters}, {site.Transporters}, {sawmillFlag.Transporters}).");
            Assert.IsFalse(inventory.IsQueueFull(), "Fixtures leave space for the reserved board.");
            player.QueueReservedSawmillPlank();
            Assert.AreEqual(2u, inventory.GetCountOf(Resource.Type.Plank));
            Assert.AreEqual(1u, sawmill.GetRequested(Resource.Type.Plank));
            Assert.IsTrue(inventory.GetQueuedResources().Contains((Resource.Type.Plank, sawmill.FlagIndex)));
            Assert.AreEqual(1u, site.Building.GetRequested(Resource.Type.Plank));
        }

        [TestMethod]
        public void UnassignedPlanksRefillTheReserveWithoutOverbookingIt()
        {
            var (game, player, inventory, _) = CreateSettlement();
            var warehouse = game.GetFlag(inventory.Flag);
            var source = game.GetFlagAtPosition(game.Map.MoveDownRight(game.Map.Position(20, 16)));
            Connect(warehouse, source, Direction.Right);
            inventory.SetCountOf(Resource.Type.Plank, 2);
            Assert.IsTrue(source.DropResource(Resource.Type.Plank, 0));
            source.Update();
            Assert.AreEqual(warehouse.Index, source.GetResourceDestinationAtSlot(0));
            Assert.IsNull(player.FindSawmillReserveFor(source), "The board in transport already fills the reserve.");
            Assert.AreEqual(2u, inventory.GetCountOf(Resource.Type.Plank));
        }

        [TestMethod]
        public void BuilderCanFinishTheSawmillWithItsThreeReservedPlanksAndTwoStones()
        {
            var (game, player, _, _) = CreateSettlement();
            var sawmill = game.PlaceBuilding(game.Map.Position(16, 25), Building.Type.Sawmill, player);
            sawmill.DoneLeveling();
            sawmill.SetInitialResourcesInStock(0, 3);
            sawmill.SetInitialResourcesInStock(1, 2);
            var builder = game.CreateSerf();
            var section = $"serf {builder.Index}";
            var config = new ConfigFile();
            config.SetValue(section, "pos", "16,25");
            Set("owner", player.Index);
            Set("type", (long)Serf.Type.Builder);
            Set("state", (long)Serf.State.Building);
            Set("animation", 98);
            Set("counter", 0);
            Set("state.tick", game.Tick);
            Set("state.mode", 0);
            Set("state.bld_index", sawmill.Index);
            Set("state.material_step", 128);
            Set("state.counter", 0);
            builder.ReadFrom(new SaveReaderTextSection(config, section));
            sawmill.RequestedSerfReached(builder);
            game.Map.SetSerfIndex(sawmill.Position, (int)builder.Index);
            Advance(game, 1200);
            Assert.IsTrue(sawmill.IsDone, $"Sawmill stopped at {sawmill.Progress} with {sawmill.WaitingPlanks} planks and {sawmill.WaitingStone} stones. Builder {builder.Index} is {builder.SerfState}.");

            void Set(string key, long value) => config.SetValue(section, key, FormattableString.Invariant($"{value}"));
        }

        // E2: a standing sawmill without logs and only the castle's reserve boards.
        // The boards must really arrive and the site must be finished.
        [TestMethod]
        [DataRow((int)Building.Type.Lumberjack, false)]
        [DataRow((int)Building.Type.Forester, true)]
        [DataRow((int)Building.Type.Stonecutter, true)]
        public void ReservePlanksRestartTheWoodChainWhenTheSawmillHasNoLogs(int kind, bool withLumberjack)
        {
            var type = (Building.Type)kind;
            var (game, player, inventory) = CreateRoadSettlement();
            BuildFinished(game, player, 24, 12, Building.Type.Sawmill);
            if (withLumberjack)
                BuildFinished(game, player, 28, 12, Building.Type.Lumberjack);
            var site = PlaceConnectedSite(game, player, inventory, type);
            inventory.SetCountOf(Resource.Type.Plank, 3);

            Advance(game, 900, () => site.IsDone);

            Assert.IsTrue(site.IsDone, $"{type} stopped at {site.Progress} with {site.WaitingPlanks} boards; castle keeps {inventory.GetCountOf(Resource.Type.Plank)}.");
            Assert.AreEqual(1u, inventory.GetCountOf(Resource.Type.Plank), "Exactly the two boards of the site left the castle.");
        }

        // R1 (b): the reserve starts a wood-chain site only if it covers the whole
        // remaining need of that site. One board cannot finish a forester (2), so it
        // stays in the castle instead of leaving the site at 1/2 and the castle at 0.
        [TestMethod]
        public void OneReserveBoardIsNotSpentOnASiteThatNeedsTwo()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            BuildFinished(game, player, 28, 12, Building.Type.Lumberjack);
            var site = PlaceConnectedSite(game, player, inventory, Building.Type.Forester);
            ConnectedMill(game, player, site);
            inventory.SetCountOf(Resource.Type.Plank, 1);
            CollectionAssert.Contains(player.ReservePlankTargets(), Building.Type.Forester);

            Advance(game, 300);

            Assert.AreEqual(0u, site.WaitingPlanks + site.GetRequested(Resource.Type.Plank),
                "A single board would leave the forester at 1/2 for good.");
            Assert.AreEqual(1u, inventory.GetCountOf(Resource.Type.Plank));
        }

        // R1 (b): two wood-chain sites and three reserve boards: one site is
        // finished, the third board is not split off to the second site (1/2, castle 0).
        [TestMethod]
        public void ThreeReserveBoardsFinishOneSiteAndKeepTheThird()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            BuildFinished(game, player, 28, 12, Building.Type.Lumberjack);
            var forester = PlaceConnectedSite(game, player, inventory, Building.Type.Forester);
            var mill = ConnectedMill(game, player, forester);
            var cutter = game.PlaceBuilding(game.Map.Position(12, 16), Building.Type.Stonecutter, player);
            Assert.IsNotNull(cutter);
            cutter.DoneLeveling();
            RoadBetween(game, player, game.GetFlag(inventory.Flag), game.GetFlag(cutter.FlagIndex), Direction.Left);
            inventory.SetCountOf(Resource.Type.Plank, 3);

            Advance(game, 900, () => forester.IsDone || cutter.IsDone);
            Advance(game, 300);

            // Which site is served first depends on the road search; the other one
            // must not get the third board.
            var (done, other) = forester.IsDone ? (forester, cutter) : (cutter, forester);
            Assert.IsTrue(done.IsDone, $"No site was finished: forester {forester.Progress}, stonecutter {cutter.Progress}.");
            Assert.AreEqual(0u, other.WaitingPlanks + other.GetRequested(Resource.Type.Plank),
                $"The last board must not leave the {other.BuildingType} at 1/2.");
            Assert.AreEqual(2u, other.GetMaximumInStock(0), "No board was built into it either.");
            Assert.AreEqual(1u, inventory.GetCountOf(Resource.Type.Plank));
        }

        // R1 (c): the reserve restarted the lumberjack, then the only mill is lost. The
        // boards still in the castle are kept for a new mill at once. (The two boards
        // built into the lumberjack cannot come back; that is the price of E2.)
        [TestMethod]
        public void AfterTheMillIsLostTheRestOfTheReserveWaitsForANewMill()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            var jack = PlaceConnectedSite(game, player, inventory, Building.Type.Lumberjack);
            var mill = ConnectedMill(game, player, jack);
            var forester = game.PlaceBuilding(game.Map.Position(12, 16), Building.Type.Forester, player);
            forester.DoneLeveling();
            RoadBetween(game, player, game.GetFlag(inventory.Flag), game.GetFlag(forester.FlagIndex), Direction.Left);
            inventory.SetCountOf(Resource.Type.Plank, 3);
            Advance(game, 900, () => jack.IsDone);
            Assert.IsTrue(jack.IsDone);
            Assert.AreEqual(1u, inventory.GetCountOf(Resource.Type.Plank));

            Assert.IsTrue(game.DemolishBuilding(mill.Position, player));
            CollectionAssert.AreEqual(new[] { Building.Type.Sawmill }, player.ReservePlankTargets());
            Advance(game, 300);
            Assert.AreEqual(1u, inventory.GetCountOf(Resource.Type.Plank), "The rest stays for a new mill.");
            Assert.AreEqual(0u, forester.WaitingPlanks + forester.GetRequested(Resource.Type.Plank));
        }

        // R2 (item 4): while the emergency runs, only the woodcutter, the sawmill and
        // the stonecutter are built (Building.UpdateUnfinished, the letter says so).
        // Before R2 the reserve still sent two boards to a forester site; the site
        // refused them (no request during the emergency) and they went back and forth
        // between castle and site for good while the forester never grew.
        [TestMethod]
        public void DuringTheEmergencyTheReserveGoesOnlyToTheBuildingsTheLetterNames()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            BuildFinished(game, player, 24, 12, Building.Type.Sawmill);
            BuildFinished(game, player, 28, 12, Building.Type.Lumberjack);
            inventory.SetCountOf(Resource.Type.Plank, 1);
            inventory.SetCountOf(Resource.Type.Stone, 0);
            Advance(game, 600, () => player.EmergencyProgramActive);
            Assert.IsTrue(player.EmergencyProgramActive, "No stonecutter and no stone: the emergency runs.");

            var forester = PlaceConnectedSite(game, player, inventory, Building.Type.Forester);
            inventory.SetCountOf(Resource.Type.Plank, 3);
            CollectionAssert.DoesNotContain(player.ReservePlankTargets(), Building.Type.Forester);

            // Three boards cover a stonecutter, so the emergency ends after its recovery minute.
            uint start = game.GameTime;
            Advance(game, 300, () =>
            {
                if (!player.EmergencyProgramActive)
                    return true;
                Assert.AreEqual(3u, inventory.GetCountOf(Resource.Type.Plank),
                    $"A reserve board left the castle for the forester at {game.GameTime} s.");
                Assert.AreEqual(0u, forester.WaitingPlanks + forester.GetRequested(Resource.Type.Plank));
                return false;
            });
            Assert.IsGreaterThanOrEqualTo(60u, game.GameTime - start, "The emergency ran on for its recovery minute.");

            // Counter-case: after the emergency the same boards build the forester.
            Assert.IsFalse(player.EmergencyProgramActive);
            CollectionAssert.Contains(player.ReservePlankTargets(), Building.Type.Forester);
            Advance(game, 900, () => forester.IsDone);
            Assert.IsTrue(forester.IsDone, $"Forester stopped at {forester.Progress} with {forester.WaitingPlanks} boards.");
        }

        // R2 (item 4): the web letter says that a site the remaining boards cannot
        // finish waits for new boards (QueueReservedSawmillPlank, R1 (b)).
        [TestMethod]
        [DataRow("en", "waits")]
        [DataRow("de", "wartet")]
        [DataRow("fr", "attend")]
        [DataRow("it", "aspetta")]
        [DataRow("es", "espera")]
        [DataRow("nl", "wacht")]
        public void TheLetterSaysThatASiteTheReserveCannotFinishWaits(string language, string waits)
        {
            var previous = Wimpeltal.Localization.Strings.Culture;
            try
            {
                Wimpeltal.Localization.Strings.Culture = System.Globalization.CultureInfo.GetCultureInfo(language);
                var letter = UI.NotificationBox.LetterText(UI.NotificationBox.GetView(Notification.Type.EmergencyActive));
                StringAssert.Contains(letter, waits);
            }
            finally
            {
                Wimpeltal.Localization.Strings.Culture = previous;
            }
        }

        // A finished sawmill east of the site, on the road through the site's flag.
        static Building ConnectedMill(Game game, Player player, Building site)
        {
            var mill = BuildFinished(game, player, 23, 16, Building.Type.Sawmill);
            RoadBetween(game, player, game.GetFlag(site.FlagIndex), game.GetFlag(mill.FlagIndex), Direction.Right);
            return mill;
        }

        static void RoadBetween(Game game, Player player, Flag from, Flag to, Direction direction)
        {
            var map = game.Map;
            var road = new Road();
            road.Start(from.Position);
            for (var pos = from.Position; pos != to.Position; pos = map.Move(pos, direction))
                road.Extend(map, direction);
            Assert.IsTrue(game.BuildRoad(road, player));
        }

        [TestMethod]
        public void WithoutASawmillTheReserveStaysForTheSawmill()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            var site = PlaceConnectedSite(game, player, inventory, Building.Type.Lumberjack);
            inventory.SetCountOf(Resource.Type.Plank, 3);

            Advance(game, 300);

            Assert.AreEqual(0u, site.WaitingPlanks + site.GetRequested(Resource.Type.Plank),
                "Without a sawmill the boards stay reserved for it.");
            Assert.IsFalse(site.IsDone);
            Assert.AreEqual(3u, inventory.GetCountOf(Resource.Type.Plank));
        }

        // The emergency counts only boards that can reach the missing producer.
        [TestMethod]
        public void LockedReserveBoardsDoNotHideAShortage()
        {
            var (game, player, inventory, cutter) = CreateSettlement();
            var jack = game.GetPlayerBuildings(player, Building.Type.Lumberjack).Single();
            Assert.IsTrue(game.DemolishBuilding(jack.Position, player));
            Assert.IsTrue(game.DemolishBuilding(cutter.Position, player));
            inventory.SetCountOf(Resource.Type.Plank, 4);
            inventory.SetCountOf(Resource.Type.Stone, 10);

            // Four boards cover both producers on paper, but three of them may only
            // restart the lumberjack, so the stonecutter would wait for the sawmill.
            Advance(game, 310);
            Assert.IsTrue(player.EmergencyProgramActive, "Reserved boards hid the shortage.");
            CollectionAssert.AreEqual(new[] { Building.Type.Lumberjack, Building.Type.Sawmill }, player.ReservePlankTargets());
            Assert.AreEqual(3u, player.DeliverablePlanks(4, [(Building.Type.Lumberjack, 2), (Building.Type.Stonecutter, 2)]));
            Assert.AreEqual(3u, player.DeliverablePlanks(4, [(Building.Type.Lumberjack, 2)]), "Enough for the lumberjack.");
            inventory.SetCountOf(Resource.Type.Plank, 2);
            Assert.AreEqual(0u, player.DeliverablePlanks(2, [(Building.Type.Stonecutter, 2)]));
            Assert.AreEqual(2u, player.DeliverablePlanks(2, [(Building.Type.Lumberjack, 2)]));
        }

        // Counter-case: while a manned sawmill gets logs, the reserve stays in the
        // castle and the new boards of the mill build the forester.
        [TestMethod]
        public void WithAWorkingSawmillTheReserveStaysInTheCastle()
        {
            var (game, player, inventory) = CreateRoadSettlement();
            var site = PlaceConnectedSite(game, player, inventory, Building.Type.Forester);
            var mill = BuildFinished(game, player, 20, 12, Building.Type.Sawmill);
            var map = game.Map;
            var road = new Road();
            var from = game.GetFlag(site.FlagIndex).Position;
            road.Start(from);
            for (var pos = from; pos != game.GetFlag(mill.FlagIndex).Position; pos = map.MoveUp(pos))
                road.Extend(map, Direction.Up);
            Assert.IsTrue(game.BuildRoad(road, player));
            inventory.SetCountOf(Resource.Type.Plank, 3);
            inventory.SetCountOf(Resource.Type.Lumber, 6);

            CollectionAssert.AreEqual(new[] { Building.Type.Sawmill }, player.ReservePlankTargets());
            Advance(game, 900, () =>
            {
                Assert.IsGreaterThanOrEqualTo(3u, inventory.GetCountOf(Resource.Type.Plank),
                    "The reserve left the castle although the mill had logs.");
                return site.IsDone;
            });
            Assert.IsTrue(mill.HasSerf, "The sawyer arrived.");
            Assert.IsTrue(site.IsDone, $"Forester stopped at {site.Progress} with {site.WaitingPlanks} boards.");
        }

        static (Game Game, Player Player, Inventory Inventory) CreateRoadSettlement()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map);
            game.CreateBuilding(0);
            game.CreateFlag(0);
            game.CreateSerf(0);
            var player = game.InsertPlayer(0, 0, 10);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(game.Map.Position(16, 16), player));
            var inventory = game.GetPlayerInventories(player).Single();
            inventory.SetCountOf(Resource.Type.Lumber, 0);
            return (game, player, inventory);
        }

        static Building PlaceConnectedSite(Game game, Player player, Inventory inventory, Building.Type type)
        {
            var map = game.Map;
            var site = game.PlaceBuilding(map.Position(20, 16), type, player);
            Assert.IsNotNull(site);
            site.DoneLeveling();
            var start = game.GetFlag(inventory.Flag).Position;
            var road = new Road();
            road.Start(start);
            for (var pos = start; pos != game.GetFlag(site.FlagIndex).Position; pos = map.MoveRight(pos))
                road.Extend(map, Direction.Right);
            Assert.IsTrue(game.BuildRoad(road, player));
            return site;
        }

        static void Connect(Flag from, Flag to, Direction direction)
        {
            var map = from.Game.Map;
            var road = new Road();
            road.Start(from.Position);
            for (uint tile = from.Position; tile != to.Position; tile = map.Move(tile, direction))
            {
                road.Extend(map, direction);
                map.AddPath(tile, direction);
                map.AddPath(map.Move(tile, direction), direction.Reverse());
            }
            from.LinkWithFlag(to, false, direction.Reverse(), direction, road);
            from.CompleteSerfRequest(direction);
            to.CompleteSerfRequest(direction.Reverse());
            from.Update();
            to.Update();
        }

        static (Game Game, Player Player, Inventory Inventory, Building Cutter) CreateSettlement()
        {
            var map = new Map(new MapGeometry(3), null);
            map.InitTiles(new FlatGrassMapGenerator(map));
            var game = new Game(map);
            var player = game.InsertPlayer(0, 0, 10);
            player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            game.InitKnights();
            Assert.IsTrue(game.BuildCastle(map.Position(16, 16), player));
            var inventory = game.GetPlayerInventories(player).Single();

            BuildFinished(game, player, 20, 16, Building.Type.Lumberjack);
            BuildFinished(game, player, 24, 16, Building.Type.Sawmill);
            var cutter = BuildFinished(game, player, 28, 16, Building.Type.Stonecutter);

            return (game, player, inventory, cutter);
        }

        static Building BuildFinished(Game game, Player player, uint column, uint row, Building.Type type)
        {
            var building = game.PlaceBuilding(game.Map.Position(column, row), type, player);
            Assert.IsNotNull(building);
            while (!building.IsDone)
                building.BuildProgress();

            return building;
        }

        static void Advance(Game game, uint seconds, Func<bool> done = null)
        {
            uint end = game.GameTime + seconds;
            while (game.GameTime < end && done?.Invoke() != true)
                game.Update();
        }
    }
}
