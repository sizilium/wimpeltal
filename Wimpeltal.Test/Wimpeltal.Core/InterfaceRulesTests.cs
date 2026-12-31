using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Wimpeltal.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    /// <summary>
    /// R1 (2.3.77): two rules of <see cref="Interface"/> that need no renderer. The
    /// interface, its viewer and the popup box are created without their
    /// constructors (as in <see cref="CheckBoxTests"/>); only the fields the rules
    /// read are set.
    /// </summary>
    [TestClass]
    public class InterfaceRulesTests
    {
        const string Seed = "8667715887436237";

        static T Bare<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

        static void Set(Type type, object instance, string name, object value)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) ??
                type.GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, name);
            field.SetValue(instance, value);
        }

        static Interface CreateInterface(Game game, Player player, Viewer viewer)
        {
            var interf = Bare<Interface>();
            Set(typeof(Interface), interf, "Game", game);
            Set(typeof(Interface), interf, "Player", player);
            Set(typeof(Interface), interf, "Viewer", viewer);
            return interf;
        }

        static void ShowBox(Interface interf, PopupBox.Type type)
        {
            var box = Bare<PopupBox>();
            Set(typeof(GuiObject), box, "displayed", true);
            Set(typeof(PopupBox), box, "Box", type);
            Set(typeof(Interface), interf, "PopupBox", box);
        }

        [TestMethod]
        public void ABatchPosesItsLastTickAndSkipsNoWorkStroke()
        {
            foreach (uint speed in new uint[] { 0, 1, 2, 3, 5, 6, 40 })
            {
                Assert.IsTrue(Game.PoseDue(0, speed), "The last tick is always seen.");
                int gap = 0;
                for (int left = 1; left < 40; ++left)
                {
                    gap = Game.PoseDue(left, speed) ? 0 : gap + 1;
                    // A work picture lasts eight counter steps.
                    Assert.IsTrue(gap == 0 || (gap + 1) * speed < 8, $"Speed {speed}, {left} ticks left.");
                }
            }
        }

        // Item 4: while the defeat waits behind an options, file or quit box, the
        // game behind that box runs its whole batch instead of one tick per frame.
        [TestMethod]
        public void APendingDefeatBehindAnOptionsBoxDoesNotCutTheBatch()
        {
            var game = HeadlessGame.Create(Seed, playerCount: 3);
            try
            {
                for (int updates = 0; game.GameTime < 600 && updates < 30_000; ++updates)
                    game.Update();
                var human = game.GetPlayer(0);
                human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                human.AI = null;
                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
                Assert.IsTrue(game.IsDefeatPending(human));

                var interf = CreateInterface(game, human, Bare<LocalPlayerViewer>());
                foreach (var blocking in new[] { PopupBox.Type.Options, PopupBox.Type.QuitConfirm, PopupBox.Type.LoadSave })
                {
                    ShowBox(interf, blocking);
                    uint before = game.ConstTick;
                    Assert.AreEqual(8, interf.RunGameUpdates(8, limitBoost: false), $"Batch behind {blocking}.");
                    Assert.AreEqual(before + 8, game.ConstTick);
                    Assert.IsTrue(game.IsDefeatPending(human), "The defeat still waits for its box.");
                }

                // Counter-case: once the box can open, the batch stops at once.
                ShowBox(interf, PopupBox.Type.Map);
                Assert.AreEqual(1, interf.RunGameUpdates(8, limitBoost: false));
                Set(typeof(Interface), interf, "PopupBox", null);
                Assert.AreEqual(1, interf.RunGameUpdates(8, limitBoost: false));

                // A spectator has no defeat box: the batch runs.
                var watcher = CreateInterface(game, human, Bare<LocalSpectatorViewer>());
                Assert.AreEqual(8, watcher.RunGameUpdates(8, limitBoost: false));
            }
            finally
            {
                game.Close();
            }
        }

        // Item 5: beginner hints go only to the realm a person plays in this
        // process, never to a realm a spectator (local or remote) looks at.
        [TestMethod]
        public void HintsGoOnlyToThePlayerOfThisProcess()
        {
            foreach (var (viewer, expectHint) in new (Viewer, bool)[]
            {
                (Bare<LocalPlayerViewer>(), true),
                (Bare<ServerViewer>(), true),
                (Bare<ClientViewer>(), true),
                (Bare<LocalSpectatorViewer>(), false),
                (Bare<RemoteSpectatorViewer>(), false),
            })
            {
                var (game, player) = CreateSiteWithoutRoad();
                try
                {
                    var interf = CreateInterface(game, player, viewer);
                    Assert.AreEqual(expectHint ? player : null, interf.HintRecipient(), viewer.GetType().Name);
                    // What Interface.SetPlayer registers.
                    BeginnerHints.WatchLocal(game, interf.HintRecipient);
                    Advance(game, BeginnerHints.PersistSeconds + 30);
                    Assert.AreEqual(expectHint ? 1 : 0, player.PendingMessages(t => t == Notification.Type.HintNoRoad),
                        viewer.GetType().Name);
                }
                finally
                {
                    game.Close();
                }
            }
        }

        // The answer follows a later viewer change of the same interface.
        [TestMethod]
        public void HintsStopWhenTheInterfaceBecomesASpectator()
        {
            var (game, player) = CreateSiteWithoutRoad();
            try
            {
                var interf = CreateInterface(game, player, Bare<LocalPlayerViewer>());
                BeginnerHints.WatchLocal(game, interf.HintRecipient);
                Set(typeof(Interface), interf, "Viewer", Bare<LocalSpectatorViewer>());
                Advance(game, BeginnerHints.PersistSeconds + 30);
                Assert.AreEqual(0, player.PendingMessages(t => t == Notification.Type.HintNoRoad));
            }
            finally
            {
                game.Close();
            }
        }

        // R2 item 8: the same rule for a victory. Before R2 an open options, file or
        // quit box with a pending victory cut every batch to one tick.
        [TestMethod]
        public void AVictoryBehindAnOptionsBoxDoesNotCutTheBatch()
        {
            var (game, human) = RunUntilTakeover(playerCount: 3);
            try
            {
                foreach (var rival in game.Players.Where(p => p != human))
                    Assert.IsTrue(game.DemolishBuilding(rival.CastlePosition, rival));
                game.Update();
                Assert.IsTrue(game.IsGameEndPending);
                Assert.AreEqual((int)human.Index, game.WinningPlayer);

                var interf = CreateInterface(game, human, Bare<LocalPlayerViewer>());
                foreach (var blocking in new[] { PopupBox.Type.Options, PopupBox.Type.QuitConfirm, PopupBox.Type.LoadSave })
                {
                    ShowBox(interf, blocking);
                    uint before = game.ConstTick;
                    Assert.AreEqual(8, interf.RunGameUpdates(8, limitBoost: false), $"Batch behind {blocking}.");
                    Assert.AreEqual(before + 8, game.ConstTick);
                    Assert.IsTrue(game.IsGameEndPending, "The result still waits for its box.");
                }

                // The winning tick interrupts fast-forward. The fire then runs in real time.
                ShowBox(interf, PopupBox.Type.Map);
                Assert.AreEqual(1, interf.RunGameUpdates(8, limitBoost: false));
                Set(typeof(Interface), interf, "PopupBox", null);
                uint winTime = game.GameTime;
                Assert.IsTrue(interf.WaitForVictory(100));
                Assert.AreEqual(8, interf.RunGameUpdates(8, limitBoost: false));
                Assert.IsTrue(interf.WaitForVictory(10099));
                Assert.IsFalse(interf.WaitForVictory(10100));
                Assert.AreEqual(winTime, interf.VictorySeconds);
                Assert.AreEqual((int)human.Index, game.WinningPlayer);
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void SavingDuringVictoryKeepsTheWinningTimeUntilTheResultIsShown()
        {
            static Game Reload(Game original)
            {
                using var bytes = new MemoryStream();
                GameSave.Write(bytes, original);
                bytes.Position = 0;
                return HeadlessGame.Load(bytes);
            }

            var (game, human) = RunUntilTakeover(playerCount: 2);
            Game restored = null, continued = null;
            try
            {
                var rival = game.Players.Single(p => p != human);
                Assert.IsTrue(game.DemolishBuilding(rival.CastlePosition, rival));
                game.Update();
                uint won = game.GameTime;
                var ui = CreateInterface(game, human, Bare<LocalPlayerViewer>());
                Assert.IsTrue(ui.WaitForVictory(100));
                Advance(game, 5);
                restored = Reload(game);
                Assert.IsTrue(restored.IsGameEndPending);
                Assert.IsTrue(restored.GameTime > won);
                var resumed = CreateInterface(restored, restored.GetPlayer(human.Index), Bare<LocalPlayerViewer>());
                Assert.IsTrue(resumed.WaitForVictory(200));
                Assert.AreEqual(won, resumed.VictorySeconds);
                Assert.IsFalse(resumed.WaitForVictory(10200));
                restored.ClearGameEndPending();
                continued = Reload(restored);
                continued.Update();
                Assert.AreEqual((int)human.Index, continued.WinningPlayer);
                Assert.IsFalse(continued.IsGameEndPending);
            }
            finally
            {
                continued?.Close();
                restored?.Close();
                game.Close();
            }
        }

        [TestMethod, TestCategory("HeadlessSmoke")]
        public void DefeatedWebPlayerCannotPauseTheSharedSimulation()
        {
            var match = OnlineMatch.Create(2, "1234567812345678", null, null, 3, 1, 3);
            try
            {
                var ui = CreateInterface(match.Game, match.Game.GetPlayer(2), Bare<LocalPlayerViewer>());
                ui.PauseForDefeatBox();
                Assert.IsFalse(match.Game.IsPaused);
                ui.ResumeAfterDefeatBox();
                ui.RequestGameSpeed(0);
                Assert.IsFalse(match.Game.IsPaused);
            }
            finally { match.Game.Close(); }
        }

        // R2 item 2: closing the defeat box resumes only the pause that box made.
        [TestMethod]
        public void ClosingTheDefeatBoxResumesOnlyThePauseOfTheBox()
        {
            var (game, human) = RunUntilTakeover(playerCount: 3);
            try
            {
                // (a) The box paused the running game: closing it resumes.
                var interf = CreateInterface(game, human, Bare<LocalPlayerViewer>());
                Assert.IsFalse(game.IsPaused);
                interf.PauseForDefeatBox();
                Assert.IsTrue(game.IsPaused, "The defeat box pauses a single-player game.");
                interf.ResumeAfterDefeatBox();
                Assert.IsFalse(game.IsPaused, "Closing the box resumes the pause it made.");

                // (b) The player had paused before: the game stays paused, also on a second close.
                game.Pause();
                interf.PauseForDefeatBox();
                interf.ResumeAfterDefeatBox();
                Assert.IsTrue(game.IsPaused, "A pause of the player stays.");
                interf.ResumeAfterDefeatBox();
                Assert.IsTrue(game.IsPaused);
                game.Resume();

                // (c) Multiplayer: the box neither pauses nor resumes (a vote decides).
                foreach (var network in new Interface[] { Bare<ServerInterface>(), Bare<RemoteInterface>() })
                {
                    Set(typeof(Interface), network, "Game", game);
                    Set(typeof(Interface), network, "Player", human);
                    Set(typeof(Interface), network, "Viewer", Bare<LocalPlayerViewer>());
                    network.PauseForDefeatBox();
                    Assert.IsFalse(game.IsPaused, $"{network.GetType().Name}: the game goes on for the others.");
                    game.Pause(); // paused by vote
                    network.ResumeAfterDefeatBox();
                    Assert.IsTrue(game.IsPaused, $"{network.GetType().Name}: the vote's pause stays.");
                    game.Resume();
                }
            }
            finally
            {
                game.Close();
            }
        }

        // R3-Core item 3: the classic result box (Windows, PopupBox.HandleGameEndClick). Clicking
        // through a defeat left any pause resumed: after ClosePopup (which already resumes only the
        // pause of the box) it called game.Resume() for every pause. The victory path is unchanged.
        // No click runs here: the click needs the renderer (PopupBox.SetBox), so the tests run
        // the steps of Interface.CloseGameEndBox that touch the game, in its order (ClickThrough).
        // That HandleGameEndClick calls CloseGameEndBox, and that it reads the defeat before
        // ClosePopup, is checked by reading only.
        [TestMethod]
        public void AfterTheClassicDefeatBoxThePlayersPauseStays()
        {
            var (game, human) = RunUntilTakeover(playerCount: 3);
            try
            {
                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
                Assert.IsTrue(game.IsRealmEliminated(human));
                Assert.IsTrue(game.WinningPlayer < 0, "Two rivals fight on: a defeat, not a result.");
                var interf = CreateInterface(game, human, Bare<LocalPlayerViewer>());

                // (a) The player had paused before the box came: it stays paused.
                game.Pause();
                interf.PauseForDefeatBox();
                var box = ShowGameEndBox(interf);
                Assert.IsTrue(box.ShowsDefeat);
                ClickThrough(interf, box);
                Assert.IsTrue(game.IsPaused, "The player's own pause stays.");

                // (b) Counter-case: the box paused the running game; clicking through resumes it.
                game.Resume();
                interf.PauseForDefeatBox();
                Assert.IsTrue(game.IsPaused);
                ClickThrough(interf, ShowGameEndBox(interf));
                Assert.IsFalse(game.IsPaused, "The pause of the box ends with the box.");
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        public void AfterTheClassicVictoryBoxTheGameResumesAsBefore()
        {
            var (game, human) = RunUntilTakeover(playerCount: 2);
            try
            {
                var rival = game.GetPlayer(1);
                Assert.IsTrue(game.DemolishBuilding(rival.CastlePosition, rival));
                for (int updates = 0; game.WinningPlayer < 0 && updates < 30_000; ++updates)
                    game.Update();
                Assert.AreEqual((int)human.Index, game.WinningPlayer);
                var interf = CreateInterface(game, human, Bare<LocalPlayerViewer>());
                game.Pause();
                var box = ShowGameEndBox(interf);
                Assert.IsFalse(box.ShowsDefeat);
                ClickThrough(interf, box);
                Assert.IsFalse(game.IsPaused, "After the result the game runs on (Amiga @0x1d982).");
            }
            finally
            {
                game.Close();
            }
        }

        // The result box on its last picture, as the click before the quit question finds it.
        static PopupBox ShowGameEndBox(Interface interf)
        {
            var box = Bare<PopupBox>();
            Set(typeof(GuiObject), box, "displayed", true);
            Set(typeof(PopupBox), box, "Box", PopupBox.Type.GameEnd);
            Set(typeof(PopupBox), box, "interf", interf);
            Set(typeof(PopupBox), box, "gameEndStage", 2);
            Set(typeof(Interface), interf, "PopupBox", box);
            return box;
        }

        // Interface.CloseGameEndBox without the renderer: what the box shows is read first,
        // ClosePopup ends the pause of a defeat box (ResumeAfterDefeatBox), then the step after it.
        static void ClickThrough(Interface interf, PopupBox box)
        {
            bool defeat = box.Displayed && box.ShowsDefeat;
            if (defeat)
                interf.ResumeAfterDefeatBox();
            interf.ResumeAfterGameEndBox(defeat);
        }

        // R2 item 1: a road drawn and the build-site overlay shown when the castle
        // falls are closed; before R2 road mode stayed and locked the classic panel.
        [TestMethod]
        public void TheFallOfTheCastleClosesARoadBeingDrawnAndTheBuildSites()
        {
            var (game, human) = RunUntilTakeover(playerCount: 3);
            try
            {
                var flag = game.GetPlayerFlags(human).First(f => f.Position != game.Map.MoveDownRight(human.CastlePosition));
                var interf = CreateInterface(game, human, Bare<LocalPlayerViewer>());
                var viewport = DrawRoad(interf, game, flag.Position);

                // Counter-case: a person who gives orders keeps them.
                interf.CloseOrdersOfAWatcher();
                Assert.IsTrue(interf.IsBuildingRoad);
                Assert.IsTrue(viewport.ShowPossibleBuilds);
                Assert.IsTrue(interf.MayShowBuildSites);

                Assert.IsTrue(game.DemolishBuilding(human.CastlePosition, human));
                Assert.IsFalse(game.TakesOrders(human));
                interf.CloseOrdersOfAWatcher();
                Assert.IsFalse(interf.IsBuildingRoad, "Road mode ends with the castle.");
                Assert.IsFalse(viewport.ShowPossibleBuilds, "The build sites go with it.");
                // Item 6: the B key and both panel routes ask the same rule.
                Assert.IsFalse(interf.MayShowBuildSites);

                // A spectator of the same realm has no orders to close (and none to give).
                var watcher = CreateInterface(game, human, Bare<LocalSpectatorViewer>());
                Assert.IsFalse(watcher.MayShowBuildSites);
            }
            finally
            {
                game.Close();
            }
        }

        [TestMethod]
        public void OnlyPopupsThatOfferNothingButOrdersCloseForAWatcher()
        {
            foreach (var box in new[] { PopupBox.Type.MineBuilding, PopupBox.Type.BasicBld, PopupBox.Type.BasicBldFlip,
                PopupBox.Type.Adv1Bld, PopupBox.Type.Adv2Bld, PopupBox.Type.ArenaBuild, PopupBox.Type.StartAttack,
                PopupBox.Type.Demolish })
                Assert.IsTrue(Interface.OffersOnlyOrders(box), box.ToString());
            // These show their order buttons only while TakesOrders holds and stay readable.
            foreach (var box in new[] { PopupBox.Type.GameEnd, PopupBox.Type.TransportInfo, PopupBox.Type.Defenders,
                PopupBox.Type.CastleResources, PopupBox.Type.Carrier, PopupBox.Type.Residence, PopupBox.Type.Options,
                PopupBox.Type.GameMenu, PopupBox.Type.OrderedBld, PopupBox.Type.BuildingStock })
                Assert.IsFalse(Interface.OffersOnlyOrders(box), box.ToString());
        }

        // Starts a road at the flag the way BuildRoadBegin does, with the fields a
        // renderer-free interface lacks, and shows the build-site overlay.
        static Viewport DrawRoad(Interface interf, Game game, uint flagPosition)
        {
            var sprites = typeof(Interface).GetField("mapCursorSprites", BindingFlags.Instance | BindingFlags.NonPublic);
            sprites.SetValue(interf, Array.CreateInstance(sprites.FieldType.GetElementType(), 7));
            Set(typeof(Interface), interf, "buildingRoadSegments",
                Activator.CreateInstance(typeof(Interface).GetField("buildingRoadSegments",
                    BindingFlags.Instance | BindingFlags.NonPublic).FieldType));
            Set(typeof(Interface), interf, "mapCursorPosition", flagPosition);
            var road = new Road();
            road.Start(flagPosition);
            Set(typeof(Interface), interf, "buildingRoad", road);
            Assert.IsTrue(interf.IsBuildingRoad);

            var viewport = Bare<Viewport>();
            Set(typeof(Viewport), viewport, "interf", interf);
            Set(typeof(Viewport), viewport, "map", game.Map);
            Set(typeof(Interface), interf, "Viewport", viewport);
            viewport.ShowPossibleBuilds = true;
            return viewport;
        }

        static (Game Game, Player Human) RunUntilTakeover(int playerCount)
        {
            var game = HeadlessGame.Create(Seed, playerCount: playerCount);
            for (int updates = 0; game.GameTime < 600 && updates < 30_000; ++updates)
                game.Update();
            var human = game.GetPlayer(0);
            human.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            human.AI = null;
            Assert.IsTrue(game.TakesOrders(human));
            return (game, human);
        }

        static (Game Game, Player Player) CreateSiteWithoutRoad()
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
            Assert.IsNotNull(game.PlaceBuilding(game.Map.Position(20, 16), Building.Type.Lumberjack, player));
            return (game, player);
        }

        static void Advance(Game game, uint seconds)
        {
            uint end = game.GameTime + seconds;
            while (game.GameTime < end)
                game.Update();
        }
    }
}
