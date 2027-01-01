/*
 * Interface.cs - Top-level GUI interface
 *
 * Copyright (C) 2013       Jon Lund Steffensen
 * Copyright (C) 2018-2020  Robert Schneckenhaus
 *
 * This file is part of freeserf.net. freeserf.net is based on freeserf.
 *
 * freeserf.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * freeserf.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with freeserf.net. If not, see <http://www.gnu.org/licenses/>.
 */

/*
 * Note:
 * 
 * The gui positions and sizes are the same as in the original game.
 * The gui layer has builtin transformations for positions and sizes
 * so the rendering will scale the gui in relation to the games virtual
 * screen. The only thing that has to be done is to transform mouse
 * inputs to the original gui locations.
 */

using Wimpeltal.Render;
using Wimpeltal.Localization;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal.UI
{
    using MapPos = UInt32;

    internal class Interface : GuiObject
    {
        // Interval between automatic save games
        const int AUTOSAVE_INTERVAL = 10 * 60 * Global.TICKS_PER_SEC; // TODO: autosaves

        static readonly uint[] MapBuildingSprite = new uint[]
        {
            0, 0xa7, 0xa8, 0xae, 0xa9,
            0xa3, 0xa4, 0xa5, 0xa6,
            0xaa, 0xc0, 0xab, 0x9a, 0x9c, 0x9b, 0xbc,
            0xa2, 0xa0, 0xa1, 0x99, 0x9d, 0x9e, 0x98, 0x9f, 0xb2
        };

        public enum CursorType
        {
            None = 0,
            Flag,
            RemovableFlag,
            Building,
            Path,
            ClearByFlag,
            ClearByPath,
            Clear
        }

        public enum BuildPossibility
        {
            None = 0,
            Flag,
            Mine,
            Small,
            Large,
            Castle
        }

        public struct SpriteLocation
        {
            public uint Sprite;
            // TODO: are X and Y used?
            //public int X, Y;
        }

        readonly object gameLock = new object();
        int languageRevision = LanguageSettings.Revision;
        public GameInitBox GameInitBox { get; private set; }

        bool ignoreNextDelayedClick = false;
        protected MapPos mapCursorPosition = 0u;
        CursorType mapCursorType = CursorType.None;
        BuildPossibility buildPossibility = BuildPossibility.None;

        uint lastConstTick;
        long? victoryAt;
        internal uint? VictorySeconds { get; private set; }
        (Serf Knight, ulong Pair)[] finishingDuels;
        float dragRemainderX;
        float dragRemainderY;
        // The game is updated with a fixed rate (independent of the frame rate of the platform).
        // Otherwise multiplayer participants with different frame rates run with different speeds.
        const double GameUpdatesPerSecond = Global.TICKS_PER_SEC;
        const int MaxGameUpdatesPerFrame = 10;
        readonly System.Diagnostics.Stopwatch gameUpdateClock = new();
        double pendingGameUpdates = 0.0;

        Road buildingRoad;
        MapPos lastPathwayScrollPosition = Global.INVALID_MAPPOS;
        int buildingRoadValidDir;
        readonly Stack<RenderRoadSegment> buildingRoadSegments = new Stack<RenderRoadSegment>();

        int[] sfxQueue = new int[4];

        int msgFlags; // TODO: Create constants/flag enum values for all bits and document possible values

        readonly SpriteLocation[] mapCursorSprites = new SpriteLocation[7];

        const int MessageReturnTicks = 12 * Global.TICKS_PER_SEC;
        int returnTimeout;
        Viewport.CameraPosition returnPosition;
        readonly System.Diagnostics.Stopwatch tabReturnWindow = new();
        static readonly TimeSpan TabReturnDuration = TimeSpan.FromSeconds(5);

        readonly ISprite cursorSprite = null;

        public IRenderView RenderView { get; } = null;
        public Audio.IAudioInterface AudioInterface { get; } = null;
        public Network.INetworkDataHandler NetworkDataHandler { get; } = null;
        public Viewport Viewport { get; private set; } = null;
        public PanelBar PanelBar { get; private set; } = null;
        public PopupBox PopupBox { get; private set; } = null;
        public NotificationBox NotificationBox { get; private set; } = null;
        public Game Game { get; private set; } = null;
        public Random Random { get; private set; } = null;
        public TextRenderer TextRenderer { get; } = null;
        public bool Ingame => Game != null && (GameInitBox == null || !GameInitBox.Displayed);
        public Viewer.Access AccessRights => Viewer.AccessRights;
        internal Viewer Viewer { get; set; }
        public string ServerGameName => GameInitBox?.ServerGameName ?? "";
        public GameInfo ServerGameInfo => GameInitBox?.ServerGameInfo;
        public Network.ILocalServer Server { get; internal set; } = null;
        public Network.ILocalClient Client { get; internal set; } = null;

        public Interface(IRenderView renderView, Audio.IAudioInterface audioInterface,
            Network.INetworkDataHandler networkDataHandler, Viewer viewer, GameInitBox initBox = null)
            : base(renderView, audioInterface)
        {
            RenderView = renderView;
            AudioInterface = audioInterface;
            NetworkDataHandler = networkDataHandler;
            Viewer = viewer; 

            TextRenderer = new TextRenderer(renderView);

            displayed = true;
            Options = UserConfig.Game.Options;
            if (renderView.UseExternalPopupMenus && Options.HasFlag(Option.MessagesMost))
                Options |= Option.MessagesAll;

            mapCursorSprites[0] = new SpriteLocation { Sprite = 31 };
            mapCursorSprites[1] = new SpriteLocation { Sprite = 32 };
            mapCursorSprites[2] = new SpriteLocation { Sprite = 32 };
            mapCursorSprites[3] = new SpriteLocation { Sprite = 32 };
            mapCursorSprites[4] = new SpriteLocation { Sprite = 32 };
            mapCursorSprites[5] = new SpriteLocation { Sprite = 32 };
            mapCursorSprites[6] = new SpriteLocation { Sprite = 32 };

            var cursorInfo = renderView.DataSource.GetSpriteInfo(Data.Data.Resource.Cursor, 0);
            cursorSprite = renderView.SpriteFactory.Create(cursorInfo.Width * GameCursor.Scale,
                cursorInfo.Height * GameCursor.Scale, 0, 0, false, false, 255);
            cursorSprite.Layer = renderView.GetLayer(Wimpeltal.Layer.Cursor);
            cursorSprite.Visible = false;

            var guiScaling = renderView.InterfaceScaling;
            SetSize(guiScaling.LogicalWidth, guiScaling.LogicalHeight);

            Viewport = null;

            PanelBar = new PanelBar(this);
            if (!RenderView.UseExternalPanel)
                AddChild(PanelBar, 0, 0, false);

            GameInitBox = initBox;

            Layout();
        }

        internal void DrawCursor(int x, int y, bool visible)
        {
            cursorSprite.Visible = visible && Displayed && !GetOption(Option.HideCursorWhileScrolling);
            cursorSprite.X = x - cursorSprite.Width / 2;
            cursorSprite.Y = y - cursorSprite.Height / 2;
        }

        bool fastForward, continuousFastForward, ignoreHeldTab;
        internal int FastForwardFactor { get; private set; } = 8;
        internal bool CanFastForward => Game?.Online == null && FastForwardFactor > 1;
        internal void SetWebSpeedLimit(int quality, bool weak)
        {
            FastForwardFactor = weak || quality <= 1 ? 4 : 8;
            if (!CanFastForward)
                fastForward = continuousFastForward = false;
        }
        internal bool IsFastForwarding => victoryAt == null && CanFastForward && (fastForward || continuousFastForward) && Ingame && Game?.IsPaused == false;

        /// <summary>
        /// Somebody still picks the site of a castle. The rivals found theirs meanwhile,
        /// so nobody may stop the clock to gain time. Going on is always possible.
        /// </summary>
        internal bool ChoosingCastle => Ingame && Game?.Players.Any(p =>
            (Game.Online != null || p == Player) && !p.IsAI && p.IsInGame && !p.HasLeftGame && !p.HasCastle) == true;

        internal enum Playback { Pause, Play, Fast }
        internal Playback CurrentPlayback => Game?.IsPaused == true ? Playback.Pause :
            IsFastForwarding ? Playback.Fast : Playback.Play;

        internal void SetPlayback(Playback playback)
        {
            if (!Ingame || IsMultiplayer || Game.Online != null || (playback == Playback.Fast && !CanFastForward) ||
                playback == Playback.Pause && ChoosingCastle)
                return;

            // The button and held Tab share one speed-limited update loop. Never
            // accelerate the simulation clock a second time by changing its tick size.
            continuousFastForward = playback == Playback.Fast;
            Game.SetSpeed(playback == Playback.Pause ? 0u : GameState.DEFAULT_GAME_SPEED);
        }

        internal void UpdateKeyboardControls(int x, int y, bool fastForward, double delta)
        {
            if (!fastForward) ignoreHeldTab = false;
            this.fastForward = fastForward && !ignoreHeldTab && Ingame && !IsMultiplayer;
            if (!CanZoom || (x == 0 && y == 0) || delta <= 0)
                return;

            const double pixelsPerSecond = 780;
            double distance = Math.Min(delta, 0.1) * pixelsPerSecond / (1 + RenderView.Zoom * 0.5);
            if (x != 0 && y != 0)
                distance /= Math.Sqrt(2);

            Viewport.ScrollMapByPixels(x * distance, y * distance);
        }

        public bool CanZoom => Ingame && Viewport?.Enabled == true &&
            (RenderView.UseExternalPanel || NotificationBox?.Displayed != true) && PopupBox?.Displayed != true;
        internal void AllowInput(bool allow)
        {
            if (Viewport != null)
                Viewport.Enabled = allow;
            if (PanelBar != null)
                PanelBar.Enabled = allow;
            if (PopupBox != null)
                PopupBox.Enabled = allow;

            // TODO: if allow = false, game leaving should be possible
        }

        void ResetMapDrag()
        {
            Viewport?.ResetDrag();
            dragRemainderX = dragRemainderY = 0;
        }

        public override bool HandleEvent(Event.EventArgs e)
        {
            if (!Enabled || !Displayed)
            {
                return false;
            }

            if (e.Type == Event.Type.StopDrag)
            {
                ResetMapDrag();
                return true;
            }

            if (e.Type == Event.Type.Click && e.Button == Event.Button.Right)
                ResetMapDrag();
            if (e.Type == Event.Type.Click && e.Button == Event.Button.Left)
                ignoreNextDelayedClick = false; // A cancelled GUI click must not swallow the next map click.

            bool viewportActive = Ingame && Viewport != null;
            bool viewportEnabled = Viewport != null && Viewport.Enabled;
            bool clickEvent = e.Type == Event.Type.Click ||
                              e.Type == Event.Type.DelayedClick ||
                              e.Type == Event.Type.DoubleClick ||
                              e.Type == Event.Type.SpecialClick ||
                              e.Type == Event.Type.Drag;

            // If the viewport is active and it is a click event
            // we will disable the viewport temporary to avoid
            // viewport mouse interaction handling with gui
            // coordinates.
            if (viewportActive && clickEvent)
                Viewport.Enabled = false;

            // Now test if there are gui elements that handle
            // the event.
            try
            {
                if (base.HandleEvent(e))
                {
                    // Ensure viewport enable reset
                    if (viewportEnabled && Viewport != null)
                        Viewport.Enabled = true;

                    // If it is an undelayed click the associated
                    // delayed click should be avoided as well
                    // for the viewport (e.g. when a popup is closed).
                    ignoreNextDelayedClick = e.Type == Event.Type.Click;

                    return true; // handled
                }
            }
            catch (Exception ex)
            {
                throw new WimpeltalException(Game, ex);
            }

            // If not handled we check for viewport mouse interaction
            if (viewportActive && clickEvent && viewportEnabled)
            {
                Viewport.Enabled = true;

                if (e.Type == Event.Type.DelayedClick && ignoreNextDelayedClick)
                {
                    ignoreNextDelayedClick = false;
                    return true;
                }

                if (e.UntransformedArgs != null)
                {
                    var position = new Position(e.UntransformedArgs.X, e.UntransformedArgs.Y);
                    var delta = new Size(e.UntransformedArgs.Dx, e.UntransformedArgs.Dy);

                    position = Gui.PositionToGame(position, RenderView); // this considers game zoom

                    if (e.Type == Event.Type.Drag)
                    {
                        delta = Gui.DeltaToGame(delta, RenderView.Zoom, ref dragRemainderX, ref dragRemainderY);

                    }

                    try
                    {
                        // pass game transformed mouse data to the viewport
                        return Viewport.HandleEvent(Event.EventArgs.Transform(e, position.X, position.Y, delta.Width, delta.Height));
                    }
                    catch (Exception ex)
                    {
                        throw new WimpeltalException(Game, ex);
                    }
                }
                else
                {
                    Debug.NotReached();
                }
            }

            return false;
        }

        public override bool Displayed
        {
            get => base.Displayed;
            set
            {
                if (base.Displayed == value)
                    return;

                base.Displayed = value;
                if (!value)
                    cursorSprite.Visible = false;
            }
        }

        protected override void InternalDraw()
        {
            // Nothing to do here.
        }

        int rememberedMission;

        public void SetGame(Game game)
        {
            lock (gameLock)
            {
                if (Viewport != null)
                {
                    Viewport.CleanUp();
                    DeleteChild(Viewport);
                    Viewport = null;
                }

                Game = game;
                rememberedMission = 0;
                victoryAt = null;
                VictorySeconds = null;
                finishingDuels = null;
                continuousFastForward = false;
                lastConstTick = game?.ConstTick ?? 0;
                gameUpdateClock.Reset();
                pendingGameUpdates = 0;
                tabReturnWindow.Reset();
                returnTimeout = 0;
                msgFlags &= ~Misc.Bit(3);
                defeatBoxPaused = false;
                Player = null;
            }

            if (Game != null)
            {
                if (game.Map == null)
                {
                    SetGame(null);
                    Log.Debug.Write(ErrorSystemType.Game, "Internal error. Map is null.");
                    return;
                }

                lock (gameLock)
                {
                    EnsureViewport();
                }
            }

            Layout();
        }

        internal void EnsureViewport()
        {
            if (Game == null || Game.Map == null)
                return;

            if (Game.Map.RenderMap == null)
                Game.Map.AttachToRenderLayer(RenderView.GetLayer(Wimpeltal.Layer.Landscape), RenderView.GetLayer(Wimpeltal.Layer.Waves), RenderView.DataSource);

            if (Viewport == null)
            {
                Viewport = new(this, Game.Map);
                Viewport.Displayed = true;
                AddChild(Viewport, 0, 0);
            }

            PanelBar ??= new PanelBar(this);

            if (Ingame)
            {
                PanelBar.Displayed = true;
                PanelBar.Enabled = true;
            }
        }

        public Color GetPlayerColor(uint playerIndex)
        {
            return Game.GetPlayer(playerIndex).Color;
        }

        public Option Options { get; private set; } = Option.Default;

        public bool GetOption(Option option)
        {
            return Options.HasFlag(option);
        }

        public void SetOption(Option option)
        {
            Options |= option;
        }

        public void ResetOption(Option option)
        {
            Options &= ~option;
        }

        public void SwitchOption(Option option)
        {
            if (GetOption(option))
                ResetOption(option);
            else
                SetOption(option);
        }

        public MapPos MapCursorPosition => mapCursorPosition;

        public CursorType MapCursorType => mapCursorType;

        public uint GetMapCursorSprite(int i)
        {
            if (RenderView.UseExternalPanel && i > 0 && !IsBuildingRoad &&
                mapCursorType is CursorType.Flag or CursorType.RemovableFlag or CursorType.Building)
                return 50u; // Empty Web marker. Keep the selected object's ring.
            return mapCursorSprites[i].Sprite;
        }

        bool MessageEnabled(Notification.Type type) => MessageEnabled(type, Options);

        // Mail IDs are part of the save format and have gaps. Use the named
        // types for every inbox, sound and map ping, including the newest kinds.
        internal static bool MessageEnabled(Notification.Type type, Option options)
        {
            var level = type switch
            {
                Notification.Type.UnderAttack or Notification.Type.UnderSiege or Notification.Type.TribockUnderAttack or Notification.Type.WinFight or
                Notification.Type.TradeLost or Notification.Type.LostLandWithFire or
                Notification.Type.CallToMenu or Notification.Type.CallToStock or
                Notification.Type.ThirtyMinutesSinceSave or Notification.Type.OneHourSinceSave => Option.MessagesImportant,
                Notification.Type.LoseFight or
                Notification.Type.EmergencyActive or Notification.Type.EmergencyNeutral or
                Notification.Type.PlayerLeft or Notification.Type.PlayerRejoined or
                Notification.Type.MissionReminder or Notification.Type.TradeArrival or Notification.Type.MissionLesson => Option.MessagesFew,
                Notification.Type.MineEmpty or Notification.Type.KnightOccupied or Notification.Type.LostLand or
                Notification.Type.FoundGold or Notification.Type.FoundIron or Notification.Type.FoundCoal or
                Notification.Type.FoundStone or Notification.Type.RivalLetter => Option.MessagesMost,
                Notification.Type.NewStock => Option.MessagesAll,
                _ => Notification.IsHint(type) ? Option.MessagesMost : (Option)0
            };
            return (options & level) != 0;
        }

        internal int PendingMessageCount => Player?.HasAnyNotification == true
            ? Player.PendingMessages(MessageEnabled) : 0;

        internal void DiscardOldestMessage()
        {
            if (Player?.DiscardMessage(MessageEnabled) == true)
                msgFlags |= Misc.Bit(1);
        }

        public bool GetMsgFlag(int i)
        {
            return Misc.BitTest(msgFlags, i);
        }

        public void SetMsgFlag(int i)
        {
            msgFlags |= Misc.Bit(i);
        }

        public BuildPossibility GetBuildPossibility()
        {
            return buildPossibility;
        }

        // Open popup box 
        internal bool CanLeaveAfterSave => RenderView.UseExternalPopupMenus &&
            AccessRights == Viewer.Access.Player && Game == GameManager.Instance.GetCurrentGame() &&
            GameManager.Instance.CanLeaveAfterSave;

        internal void ReturnToMainMenu()
        {
            ClosePopup();
            GameManager.Instance.CloseGame();
            Viewer.ActiveViewer.MainInterface.OpenGameInit();
        }

        public void OpenPopup(PopupBox.Type box)
        {
            try
            {
                // An open notification would overlap the popup.
                CloseMessage();

                if (PopupBox == null)
                    PopupBox = new PopupBox(this);

                if (GameInitBox != null && GameInitBox.Displayed && !GameInitBox.HasChild(PopupBox))
                    GameInitBox.AddChild(PopupBox, 0, 0);
                else if (!HasChild(PopupBox))
                    AddChild(PopupBox, 0, 0);

                Layout();
                PopupBox.Show(box);
                PanelBar?.Update();
            }
            catch (Exception ex)
            {
                Log.Error.Write(ErrorSystemType.Application, "OpenPopup: " + ex);
                throw;
            }
        }

        // Close the current popup. 
        public void ClosePopup()
        {
            if (PopupBox == null)
            {
                return;
            }

            // Closing the defeat box on any route (button, Esc, Tab) keeps watching:
            // the game the box paused goes on (B1/E1, ResumeAfterDefeatBox).
            bool keepWatching = PopupBox.Displayed && PopupBox.ShowsDefeat;

            PopupBox.Hide();

            // Note: The popup is only a child of the game init box if it was opened there.
            // Otherwise the parent would be reset while the popup is still a child of the
            // interface and redraws (e.g. of the save name input) would not be propagated.
            PopupBox.Parent?.DeleteChild(PopupBox);

            if (Game != null)
            {
                UpdateMapCursorPosition(mapCursorPosition);
                PanelBar?.Update();

                if (keepWatching)
                    ResumeAfterDefeatBox();
            }
        }

        // R2: whether the defeat box paused the game itself (PauseForDefeatBox).
        // Runtime only, cleared with the game.
        bool defeatBoxPaused;

        /// <summary>
        /// The defeat box pauses a running single-player game. A network game goes on
        /// for the others, and a game the player had paused stays paused.
        /// </summary>
        internal void PauseForDefeatBox()
        {
            // Web rooms use a local viewer but advance only on relay ticks.
            if (IsMultiplayer || Game.Online != null || Game.IsPaused)
                return;

            Game.Pause();
            defeatBoxPaused = true;
        }

        /// <summary>
        /// Closing the defeat box on any route (button, Esc, Tab) keeps watching (B1/E1):
        /// it resumes only the pause the box made itself (R2). Before R2 it resumed any
        /// paused game: one the player had paused, and in a network game a pause
        /// decided by vote (on a client that would desync).
        /// </summary>
        internal void ResumeAfterDefeatBox()
        {
            bool pausedByTheBox = defeatBoxPaused;
            defeatBoxPaused = false;
            if (pausedByTheBox && !IsMultiplayer && Game.IsPaused)
                Game.Resume();
        }

        /// <summary>
        /// The classic result box was clicked through (PopupBox.HandleGameEndClick).
        /// </summary>
        internal void CloseGameEndBox()
        {
            bool defeat = PopupBox?.Displayed == true && PopupBox.ShowsDefeat;
            ClosePopup();
            ResumeAfterGameEndBox(defeat);
        }

        /// <summary>
        /// After a result the game runs on (Amiga @0x1d982). After a defeat ClosePopup
        /// already ended the pause the box made (ResumeAfterDefeatBox); a pause of the
        /// player, or a vote's pause in a network game, stays (R3-Core item 3).
        /// </summary>
        internal void ResumeAfterGameEndBox(bool defeat)
        {
            if (!defeat && Game.IsPaused)
                Game.Resume();
        }

        // Open box for starting a new game 
        public void OpenGameInit(GameInitBox.GameType gameType = GameInitBox.GameType.Custom)
        {
            // This might be called through a click event out of an interface which
            // didn't notices a previous viewer switch. So re-check it here.
            Viewer = Viewer?.ActiveViewer ?? Viewer;

            if (Viewer.ViewerType != Viewer.Type.LocalPlayer)
            {
                Viewer = Viewer.ChangeTo(Viewer.Type.LocalPlayer);
                Viewer.MainInterface.OpenGameInit(gameType);
                return;
            }

            // the following code will start the intro mission that is played in the background while the GameInitBox is active
            GameManager.Instance.StartGame(GameInfo.GetIntroMission(), RenderView, AudioInterface);

            ClosePopup();

            RenderView.ResetZoom();

            if (GameInitBox == null)
            {
                GameInitBox = new GameInitBox(this, gameType);
                AddChild(GameInitBox, 0, 0);
            }
            else
            {
                GameInitBox.UpdateGameType(false);
            }

            if (!RenderView.UseExternalPopupMenus)
                GameInitBox.RestoreMission(UserConfig.Game.LastMission);
            GameInitBox.Displayed = true;
            GameInitBox.Enabled = true;

            PanelBar.Displayed = false;
            PanelBar.Enabled = false;

            if (Viewport != null)
                Viewport.Enabled = false;

            Layout();
        }

        public void CloseGameInit()
        {
            ClosePopup();
            PopupBox = null;

            if (GameInitBox != null)
            {
                GameInitBox.Displayed = false;
            }

            PanelBar.Displayed = true;
            PanelBar.Enabled = true;

            Viewport.Enabled = true;
            if (RenderView.ShowInitialCastleSites)
                Viewport.ShowPossibleBuilds = AccessRights == Viewer.Access.Player && Player is { HasCastle: false };
            Layout();

            UpdateMapCursorPosition(mapCursorPosition);
        }

        public void Destroy()
        {
            cursorSprite?.Delete();

            Votes?.Dispose();
            Votes = null;

            ClosePopup();
            PopupBox = null;

            if (GameInitBox != null)
            {
                GameInitBox.Displayed = false;
            }

            if (PanelBar != null)
            {
                PanelBar.Displayed = false;
                PanelBar.Enabled = false;
            }

            if (Viewport != null)
                Viewport.Enabled = false;

            SetRedraw();
        }

        bool lessonWaiting;

        internal bool CanUseTabShortcut => PopupBox?.Displayed == true ||
            (Ingame && (NotificationBox?.Displayed == true || Player?.HasAnyNotification == true));

        internal bool CanReturnFromMessageWithTab => Ingame && Misc.BitTest(msgFlags, 3) &&
            NotificationBox?.Displayed != true && PopupBox?.Displayed != true && tabReturnWindow.IsRunning &&
            tabReturnWindow.Elapsed <= TabReturnDuration;

        internal bool HandleTabShortcut(bool returnFromMessage)
        {
            if (returnFromMessage)
            {
                if (!Ingame)
                    return false;

                ReturnFromMessage();
            }
            else if (Ingame && NotificationBox?.Displayed == true)
            {
                ReadMessage();
                if (Misc.BitTest(msgFlags, 3))
                {
                    tabReturnWindow.Restart();
                    returnTimeout = MessageReturnTicks;
                }
            }
            else if (PopupBox?.Displayed == true)
            {
                ClosePopup();
            }
            else if (Ingame && Player?.HasAnyNotification == true)
            {
                OpenMessage();
            }
            else
            {
                return false;
            }

            return true;
        }

        // A victory letter keeps pointing to the post. Give road building its
        // own starting point, provided the post and flag still belong to us.
        internal static MapPos MessageCursor(Game game, Player owner, Notification notice)
        {
            if (notice.NotificationType == Notification.Type.WinFight &&
                game.GetBuildingAtPosition(notice.Position) is { IsDone: true, IsBurning: false } post &&
                post.Player == owner.Index && post.IsMilitary() &&
                game.GetFlag(post.FlagIndex) is { } flag && flag.Player == owner.Index && flag.Building == post)
                return flag.Position;
            return notice.Position;
        }

        // Open box for next message in the message queue
        public void OpenMessage()
        {
            tabReturnWindow.Reset();
            ReadMessage();
            while (Player.HasAnyNotification && !MessageEnabled(Player.PeekNotification().NotificationType))
                Player.PopNotification();
            if (!Player.HasAnyNotification)
            {
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
                return;
            }

            // A lesson stays in the mail until the player closes it. A tap on
            // the map or a menu only puts it aside.
            var notification = Player.PeekNotification();
            if (notification.NotificationType != Notification.Type.MissionLesson) Player.PopNotification();

            // Reading stops both kinds of fast-forward. Never unpause a
            // paused game, and don't change speed for discarded mail.
            if (fastForward) ignoreHeldTab = true;
            fastForward = continuousFastForward = false;

            // An open popup would overlap the notification.
            ClosePopup();

            if (notification.NotificationType == Notification.Type.CallToMenu)
            {
                // TODO 
            }

            if (NotificationBox == null)
            {
                NotificationBox = new NotificationBox(this);
                AddChild(NotificationBox, 0, 0);
            }

            NotificationBox.Show(notification);
            Layout();

            if (notification.HasLocation && notification.Position < Game.Map.Geometry.TileCount)
            {
                bool siegeLetter = notification.NotificationType == Notification.Type.TribockUnderAttack;
                var location = notification.AttackedTribock(Game, Player.Index)?.Footprint ?? notification.Position;
                var cursor = siegeLetter ? location : MessageCursor(Game, Player, notification);
                if (siegeLetter || !Viewport.IsMapPositionVisible(location) ||
                    cursor != location && !Viewport.IsMapPositionVisible(cursor))
                {
                    if (!Misc.BitTest(msgFlags, 3))
                    {
                        msgFlags |= Misc.Bit(4) | Misc.Bit(3);
                        returnPosition = Viewport.GetCameraPosition();
                    }

                    Viewport.MoveToMapPosition(cursor, true);
                }
                if (!siegeLetter) UpdateMapCursorPosition(cursor);
            }

            msgFlags |= Misc.Bit(1);
            if (Misc.BitTest(msgFlags, 3))
                returnTimeout = MessageReturnTicks;
            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
        }

        public void ReturnFromMessage()
        {
            tabReturnWindow.Reset();
            if (Misc.BitTest(msgFlags, 3))
            {
                // Return arrow present 
                msgFlags |= Misc.Bit(4);
                msgFlags &= ~Misc.Bit(3);

                returnTimeout = 0;
                Viewport.RestoreCameraPosition(returnPosition);

                if (PopupBox != null && PopupBox.Box == PopupBox.Type.Message)
                {
                    ClosePopup();
                }

                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
            }
        }

        internal void ReadMessage()
        {
            if (NotificationBox?.Displayed == true &&
                NotificationBox.CurrentNotification?.NotificationType == Notification.Type.MissionLesson &&
                Player.HasAnyNotification &&
                Player.PeekNotification().NotificationType == Notification.Type.MissionLesson)
                Player.PopNotification();
            CloseMessage();
        }

        public void CloseMessage()
        {
            if (NotificationBox == null)
            {
                return;
            }

            NotificationBox.Displayed = false;
            DeleteChild(NotificationBox);
            NotificationBox = null;
            Layout();
        }

        public void GotoCastle()
        {
            if (Player != null && Player.HasCastle && Game?.Map is { } map && Player.HomePosition < map.TileCount)
            {
                GotoMapPosition(Player.HomePosition);
            }
        }

        internal void CenterCamera(MapPos position)
        {
            Viewport.MoveToMapPosition(position, true);
            var point = Game.Map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(position);
            var screen = RenderView.VirtualScreen.Size;
            Viewport.ScrollMapByPixels(point.X - screen.Width / 2, point.Y - screen.Height / 2);
        }

        public void GotoMapPosition(MapPos position)
        {
            if (Ingame && Viewport != null)
            {
                if (RenderView.UseExternalPanel) CenterCamera(position);
                else Viewport.MoveToMapPosition(position, true);
                UpdateMapCursorPosition(position);
            }
        }

        public void UpdateMinimap()
        {
            if (PopupBox != null && PopupBox.MiniMap != null && PopupBox.Displayed && PopupBox.MiniMap.Displayed)
                PopupBox.MiniMap.UpdateMinimap();
        }

        public void TogglePossibleBuilds()
        {
            if (Ingame && Viewport != null)
            {
                Viewport.ShowPossibleBuilds = !Viewport.ShowPossibleBuilds;
            }
        }

        public void ResetPossibleBuilds()
        {
            if (Ingame && Viewport != null)
            {
                Viewport.ShowPossibleBuilds = false;
            }
        }

        public Player Player { get; private set; }

        /// <summary>
        /// The player beginner hints go to: the realm a person plays in this process
        /// (local game, network host or client), never a realm a spectator watches.
        /// </summary>
        internal Player HintRecipient() => Viewer?.AccessRights == Viewer.Access.Player ? Player : null;

        public void SetPlayer(uint player)
        {
            if (Game == null)
            {
                return;
            }

            if (Player != null && player == Player.Index)
            {
                return;
            }

            Player = Game.GetPlayer(player);
            // Asked anew every game second: viewer changes keep this interface.
            var game = Game;
            BeginnerHints.WatchLocal(game, () => Game == game ? HintRecipient() : null);

            // Move viewport to initial position 
            var initialPosition = Game.Map.Position(0, 0);

            if (this.Player != null)
            {
                if (Ingame)
                    PanelBar.Displayed = true;
                else
                    PanelBar.Displayed = false;

                if (this.Player.HomePosition != Global.INVALID_MAPPOS)
                    initialPosition = this.Player.HomePosition;
                else if (!this.Player.HasCastle && Game.MissionSite(this.Player) is var site && site != Global.INVALID_MAPPOS)
                    initialPosition = site; // a mission opens where its world has room for the castle
            }
            else
            {
                PanelBar.Displayed = false;
            }

            UpdateMapCursorPosition(initialPosition);
            Viewport.MoveToMapPosition(mapCursorPosition, true);
        }

        internal bool AwaitingTutorialSite { get; private set; }

        internal void ClearTutorialSelection()
        {
            // Keep a valid map coordinate for rendering. A suggested camera
            // location is not a selection, even if the first tap is there.
            AwaitingTutorialSite = true;
            mapCursorType = CursorType.None;
            buildPossibility = BuildPossibility.None;
            UpdateInterface();
            Viewport?.UpdateMapCursor();
        }

        public void UpdateMapCursorPosition(MapPos position)
        {
            AwaitingTutorialSite = false;
            mapCursorPosition = position;

            if (IsBuildingRoad)
            {
                DetermineMapCursorTypeRoad();
            }
            else
            {
                DetermineMapCursorType();
            }

            UpdateInterface();
            Viewport?.UpdateMapCursor();
        }

        public bool IsBuildingRoad => buildingRoad != null && buildingRoad.Valid;

        public Road GetBuildingRoad()
        {
            return buildingRoad;
        }

        // Start road construction mode for player interface. 
        public void BuildRoadBegin()
        {
            DetermineMapCursorType();

            if (mapCursorType != CursorType.Flag &&
                mapCursorType != CursorType.RemovableFlag || !Game.TakesOrders(Player))
            {
                UpdateInterface();
                return;
            }

            if (buildingRoad == null)
                buildingRoad = new Road();

            buildingRoad.Invalidate();
            buildingRoad.Start(mapCursorPosition);
            UpdateMapCursorPosition(mapCursorPosition);
            lastPathwayScrollPosition = mapCursorPosition;

            PanelBar?.Update();
        }

        // End road construction mode for player interface. 
        public void BuildRoadEnd()
        {
            mapCursorSprites[1].Sprite = 32;
            mapCursorSprites[2].Sprite = 32;
            mapCursorSprites[3].Sprite = 32;
            mapCursorSprites[4].Sprite = 32;
            mapCursorSprites[5].Sprite = 32;
            mapCursorSprites[6].Sprite = 32;

            ClearBuildingRoadSegments();
            buildingRoad.Invalidate();
            UpdateMapCursorPosition(mapCursorPosition);

            PanelBar?.Update();
        }

        public void BuildRoadReset()
        {
            BuildRoadEnd();
            BuildRoadBegin();
        }

        /* Build a single road segment. Return -1 on fail, 0 on successful
           construction, and 1 if this segment completed the path. */
        public int BuildRoadSegment(Direction direction, bool roadEndsThere)
        {
            if (!buildingRoad.Extendable || !SameRoadSurface(Game.Map, buildingRoad, direction))
                return -1;

            var target = Game.Map.Move(buildingRoad.EndPosition, direction);
            if (Game.Map.Paths(target) != 0 && !Game.Map.HasFlag(target) && !Game.Map.CanCrossWaterPath(target))
            {
                if (!roadEndsThere || !buildingRoad.IsValidExtension(Game.Map, direction)) return -1;
                var connection = buildingRoad.Copy();
                connection.Extend(Game.Map, direction);
                return JoinRoad(connection);
            }

            var lastPosition = buildingRoad.EndPosition;
            AddBuildingRoadSegment(buildingRoad.EndPosition, direction);
            buildingRoad.Extend(Game.Map, direction);

            MapPos destination = buildingRoad.EndPosition;

            if (Game.Map.GetObject(destination) == Map.Object.Flag)
            {
                // Existing flag at destination, try to connect. 
                if (!(Game.Online?.QueueRoad(buildingRoad, OnlineMatch.RoadEnd.ExistingFlag) ?? Game.BuildRoad(buildingRoad.Copy(), Player, true)))
                {
                    BuildRoadEnd();
                    return -1;
                }
                else
                {
                    if (Viewer is ClientViewer clientViewer)
                        clientViewer.SendUserAction(Network.UserActionData.CreatePlaceRoadUserAction(Network.Global.SpontaneousMessage, Game, buildingRoad.Copy(), false));
                    else if (Viewer.ViewerType == Viewer.Type.Server)
                        Server.GameDirty = true;

                    BuildRoadEnd();
                    UpdateMapCursorPosition(destination);
                    return 1;
                }
            }
            if (!Game.Map.IsRoadSegmentValid(lastPosition, direction, roadEndsThere))
            {
                RemoveRoadSegment();
                return -1;
            }
            UpdateMapCursorPosition(destination);
            ScrollPath(destination);
            return 0;
        }

        public int RemoveRoadSegment()
        {
            var destination = buildingRoad.StartPosition;
            int result = 0;
            bool water = false;
            buildingRoad.Undo(Game.Map);
            RemoveLastBuildingRoadSegment();

            if (buildingRoad.Length == 0 ||
                Game.CanBuildRoad(buildingRoad, Player, ref destination, ref water) == 0)
            {
                // Road construction is no longer valid, abort.
                BuildRoadEnd();
                result = -1;
            }

            UpdateMapCursorPosition(destination);
            ScrollPath(destination); // pathway scrolling

            return result;
        }

        private void ScrollPath(MapPos destination)
        {
            if (GetOption(Option.PathwayScrolling) && ShouldPathwayScroll(destination)) 
            {
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.PathScrolling);
                Viewport.MoveToMapPosition(destination, true);
                lastPathwayScrollPosition = destination;
            }
        }

        private bool ShouldPathwayScroll(MapPos destination)
        {
            var map = Game.Map;

            if (map.Distance(lastPathwayScrollPosition, destination) > 3)
                return true;

            var viewPosition = map.RenderMap.CoordinateSpace.TileSpaceToViewSpace(destination);
            var viewRectWithBorder = RenderView.VirtualScreen.CreateShrinked(40);

            return !viewRectWithBorder.Contains(viewPosition);
        }

        // Commit a copy. A failed junction must leave the manually traced
        // segments, the cursor and the existing transport link untouched.
        int JoinRoad(Road connection)
        {
            if (AccessRights != Viewer.Access.Player || !(Game.Online?.QueueRoad(connection, OnlineMatch.RoadEnd.SplitRoad) ?? Game.BuildRoad(connection, Player, true, splitAtEnd: true)))
                return -1;

            if (Viewer is ClientViewer clientViewer)
                clientViewer.SendUserAction(Network.UserActionData.CreatePlaceRoadUserAction(
                    Network.Global.SpontaneousMessage, Game, connection, endFlagWasJustCreated: true));
            else if (Viewer.ViewerType == Viewer.Type.Server)
                Server.GameDirty = true;

            BuildRoadEnd();
            UpdateMapCursorPosition(connection.EndPosition);
            return 1;
        }

        // Extend currently constructed road with an array of directions.
        public int ExtendRoad(Road road)
        {
            if (Game.Map.Paths(road.EndPosition) != 0 && !Game.Map.HasFlag(road.EndPosition))
            {
                var connection = buildingRoad.Copy();
                return connection.Extend(Game.Map, road) ? JoinRoad(connection) : -1;
            }

            var oldRoad = buildingRoad;
            int directionIndex = 0;

            foreach (var direction in road.Directions.Reverse())
            {
                int result = BuildRoadSegment(direction, directionIndex == road.Length - 1);

                if (result < 0)
                {
                    buildingRoad = oldRoad;
                    return -1;
                }
                else if (result == 1)
                {
                    buildingRoad.Invalidate();
                    return 1;
                }

                ++directionIndex;
            }

            return 0;
        }

        public bool BuildRoadIsValidDirection(Direction direction)
        {
            return Misc.BitTest(buildingRoadValidDir, (int)direction);
        }

        internal Building SelectedFlagBuilding =>
            MapCursorType == CursorType.Flag && !IsBuildingRoad && AccessRights == Viewer.Access.Player
                ? FlagDemolition.TargetAt(Game.GetFlagAtPosition(MapCursorPosition), Player) : null;

        public void DemolishObject(FlagDemolition viaFlag = null)
        {
            DetermineMapCursorType();

            if (viaFlag != null)
            {
                bool selected = (mapCursorType == CursorType.Flag && mapCursorPosition == viaFlag.Flag.Position) ||
                    (mapCursorType == CursorType.Building && mapCursorPosition == viaFlag.Target.Position);
                if (selected && Viewer is ClientViewer client)
                    client.SendUserAction(Network.UserActionData.CreateDemolishBuildingUserAction(Network.Global.SpontaneousMessage, Game, viaFlag.Target.Position));
                else if (selected && Viewer.ViewerType == Viewer.Type.Server)
                    Server.GameDirty = true;
                bool demolished = selected && viaFlag.Execute(Player);
                PlaySound(demolished ? Wimpeltal.Audio.Audio.TypeSfx.Ahhh : Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                DetermineMapCursorType();
            }
            else if (mapCursorType == CursorType.RemovableFlag)
            {
                if (Viewer is ClientViewer clientViewer)
                    clientViewer.SendUserAction(Network.UserActionData.CreateDemolishFlagUserAction(Network.Global.SpontaneousMessage, Game, mapCursorPosition));
                else if (Viewer.ViewerType == Viewer.Type.Server)
                    Server.GameDirty = true;

                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Click);
                if (Game.Online != null) Game.Online.Queue(5, mapCursorPosition, Game.GetFlagAtPosition(mapCursorPosition)?.Index ?? 0);
                else Game.DemolishFlag(mapCursorPosition, Player);
                DetermineMapCursorType();
            }
            else if (mapCursorType == CursorType.Building)
            {
                var building = Game.GetBuildingAtPosition(mapCursorPosition);

                if (building.IsDone &&
                    (building.BuildingType == Building.Type.Hut ||
                     building.BuildingType == Building.Type.Tower ||
                     building.BuildingType == Building.Type.Fortress))
                {
                    // TODO 
                }

                if (Viewer is ClientViewer clientViewer)
                    clientViewer.SendUserAction(Network.UserActionData.CreateDemolishBuildingUserAction(Network.Global.SpontaneousMessage, Game, mapCursorPosition));
                else if (Viewer.ViewerType == Viewer.Type.Server)
                    Server.GameDirty = true;

                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Ahhh);
                if (Game.Online != null) Game.Online.Queue(6, mapCursorPosition, building.Index);
                else Game.DemolishBuilding(mapCursorPosition, Player);
                DetermineMapCursorType();
            }
            else
            {
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
            }

            UpdateInterface();
        }

        internal bool BuildApproach(Road approach, Direction direction, uint end)
        {
            if (AccessRights != Viewer.Access.Player || IsMultiplayer || approach.EndPosition != mapCursorPosition ||
                !Game.Unlocked(Game.Lessons.Bridges) ||
                !Game.CanApproach(approach, direction, Player, out var target) || target != end) return false;
            if (Game.Online is { } online)
            {
                if (!online.Queue([31, approach.StartPosition, (uint)direction, end,
                    Game.Map.GetObjectIndex(approach.StartPosition),
                    ..approach.Directions.Reverse().Select(step => (uint)step)])) return false;
            }
            else if (!Game.BuildApproach(approach.Copy(), direction, end, Player)) return false;
            if (IsBuildingRoad) BuildRoadEnd();
            else UpdateMapCursorPosition(mapCursorPosition);
            return true;
        }

        internal bool BuildBridge(Direction direction) => BridgeOrder(direction, false);
        internal bool DemolishBridge(Direction direction) => BridgeOrder(direction, true);

        bool BridgeOrder(Direction direction, bool remove)
        {
            if (AccessRights != Viewer.Access.Player || IsMultiplayer || IsBuildingRoad && buildingRoad.Length != 0 ||
                !remove && !Game.Unlocked(Game.Lessons.Bridges))
                return false;
            uint from = mapCursorPosition;
            if (Game.Online is { } online)
            {
                if (remove ? Game.BridgeAt(from, direction)?.Owner != Player.Index :
                    !Game.CanBuildBridge(from, direction, Player, out _)) return false;
                if (!online.Queue(30, from, (uint)direction, remove ? 1u : 0u, Game.Map.GetObjectIndex(from)))
                    return false;
            }
            else if (!(remove ? Game.DemolishBridge(from, direction, Player) : Game.BuildBridge(from, direction, Player)))
                return false;
            if (IsBuildingRoad) BuildRoadEnd();
            else UpdateMapCursorPosition(from);
            return true;
        }

        // Build new flag. 
        public void BuildFlag()
        {
            if (AccessRights != Viewer.Access.Player)
                return;

            if (!(Game.Online is { } online ? Game.CanBuildFlag(mapCursorPosition, Player) && online.Queue(3, mapCursorPosition) : Game.BuildFlag(mapCursorPosition, Player)))
            {
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                return;
            }

            UpdateMapCursorPosition(mapCursorPosition);

            if (Viewer is ClientViewer clientViewer)
                clientViewer.SendUserAction(Network.UserActionData.CreatePlaceFlagUserAction(Network.Global.SpontaneousMessage, Game, mapCursorPosition));
            else if (Viewer.ViewerType == Viewer.Type.Server)
                Server.GameDirty = true;
        }

        internal void OpenCarrierPopup(Serf carrier)
        {
            OpenPopup(PopupBox.Type.Carrier);
            PopupBox.CarrierIndex = carrier.Index;
        }

        internal bool PromoteCarrier(Serf carrier, Building residence)
        {
            if (AccessRights != Viewer.Access.Player || carrier == null || residence == null || !(Game.Online?.Queue(13, carrier.Index, residence.Index) ?? carrier.TryQueueCarrierPromotion(Player, residence)))
                return false;

            if (Viewer is ClientViewer clientViewer)
                clientViewer.SendUserAction(Network.UserActionData.CreatePromoteCarrierUserAction(
                    Network.Global.SpontaneousMessage, Game, carrier.Index, residence.Index));
            else if (Viewer.ViewerType == Viewer.Type.Server)
                Server.GameDirty = true;

            return true;
        }

        bool LocalDefeatPending => AccessRights == Viewer.Access.Player && Game.IsDefeatPending(Player);

        /// <summary>The person playing here may show the build-site overlay (panel, B key, web HUD).</summary>
        internal bool MayShowBuildSites => AccessRights == Viewer.Access.Player && Game?.TakesOrders(Player) == true;

        /// <summary>
        /// Popups that offer nothing but orders on the map: the build menus, the attack
        /// confirmation and the demolition confirmation. The other building and flag
        /// popups stay readable for a watcher. The web menus hide their order buttons
        /// while <see cref="Wimpeltal.Game.TakesOrders"/> fails (BrowserSites,
        /// BrowserWorkplace); the classic popups still draw some (geologist, merge,
        /// patrol), and the engine refuses them. Any popup open in the frame of the fall
        /// is replaced by the result box anyway, unless a file, quit or options box holds
        /// the result back.
        /// </summary>
        internal static bool OffersOnlyOrders(PopupBox.Type box) => box is
            PopupBox.Type.MineBuilding or PopupBox.Type.BasicBld or PopupBox.Type.BasicBldFlip or
            PopupBox.Type.Adv1Bld or PopupBox.Type.Adv2Bld or PopupBox.Type.ArenaBuild or
            PopupBox.Type.StartAttack or PopupBox.Type.Demolish;

        /// <summary>
        /// R2: a person whose realm is out gives no orders (<see cref="Wimpeltal.Game.TakesOrders"/>).
        /// Whatever order was half open when the castle fell is closed here, once per
        /// frame and in O(1) while nothing is open: road building (before R2 the road
        /// mode stayed and the classic panel locked buttons 0 to 4), the build-site
        /// overlay and a popup that offers only orders. An attack the attack box had
        /// prepared needs that box to start, and Player.StartAttack refuses a realm
        /// that is out. The web's geologist target mode lives in the page script.
        /// </summary>
        internal void CloseOrdersOfAWatcher()
        {
            if (Game == null || Player == null || AccessRights != Viewer.Access.Player || Game.TakesOrders(Player))
                return;

            if (IsBuildingRoad)
                BuildRoadEnd();
            if (Viewport?.ShowPossibleBuilds == true)
                Viewport.ShowPossibleBuilds = false;
            if (PopupBox is { Displayed: true } box && OffersOnlyOrders(box.Box))
                ClosePopup();
        }

        // The winner and mission time are final. Keep the world moving while
        // the castle burns. Only fights already in progress can extend the wait.
        internal bool WaitForVictory(long now)
        {
            if (Player == null || Game.TutorialLevel != 0 || !Game.HasWon(Player)) return false;
            if (victoryAt == null)
            {
                victoryAt = now;
                VictorySeconds = Game.PendingVictorySeconds ?? Game.GameTime;
                if (Game.Online == null) Game.PendingVictorySeconds = VictorySeconds;
                continuousFastForward = false;
                finishingDuels = Game.Serfs.Where(k => k.DuelRunning || k.InLastExchange)
                    .Select(k => (k, k.DuelPair)).ToArray();
            }
            if (now - victoryAt.Value < 10000) return true;
            // Online tick streams can stop at victory. Never wait for a
            // local animation to advance on a paused or stopped clock.
            return Game.Online == null && !Game.IsPaused && finishingDuels.Any(d =>
                (d.Knight.DuelRunning || d.Knight.InLastExchange) && d.Knight.DuelPair == d.Pair);
        }

        /* A file, quit or options box postpones the result (Amiga clear_serf_request_failure @0xa3aa). */
        bool GameEndBlockedByPopup()
        {
            int box = PopupBox != null && PopupBox.Displayed ? (int)PopupBox.Box : 0;

            return (box >= (int)PopupBox.Type.LoadArchive && box <= (int)PopupBox.Type.DiskMsg) ||
                box == (int)PopupBox.Type.QuitConfirm ||
                box == (int)PopupBox.Type.NoSaveQuitConfirm ||
                box == (int)PopupBox.Type.Options;
        }

        internal bool SendPatrol(Building building)
        {
            if (AccessRights != Viewer.Access.Player || building == null || !(Game.Online is { } online ? building.CanSendPatrol(Player) && online.Queue(14, building.Index) : building.TrySendPatrol(Player)))
                return false;

            if (Viewer is ClientViewer clientViewer)
                clientViewer.SendUserAction(Network.UserActionData.CreateSendPatrolUserAction(
                    Network.Global.SpontaneousMessage, Game, building.Index));
            else if (Viewer.ViewerType == Viewer.Type.Server)
                Server.GameDirty = true;

            return true;
        }

        // Build a new building. 
        public void BuildBuilding(Building.Type type)
        {
            if (AccessRights != Viewer.Access.Player)
                return;

            if (!(Game.Online is { } online ? Game.CanBuildBuilding(mapCursorPosition, type, Player) && online.Queue(2, mapCursorPosition, (uint)type) : Game.BuildBuilding(mapCursorPosition, type, Player)))
            {
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                return;
            }

            if (Viewer is ClientViewer clientViewer)
                clientViewer.SendUserAction(Network.UserActionData.CreatePlaceBuildingUserAction(Network.Global.SpontaneousMessage, Game, mapCursorPosition));
            else if (Viewer.ViewerType == Viewer.Type.Server)
                Server.GameDirty = true;

            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
            ClosePopup();

            // Move cursor to flag. 
            var flagPosition = Game.Map.MoveDownRight(mapCursorPosition);
            UpdateMapCursorPosition(flagPosition);
        }

        // Build castle. 
        public void BuildCastle()
        {
            if (AccessRights != Viewer.Access.Player)
                return;

            if (!(Game.Online is { } online ? Game.CanBuildCastle(mapCursorPosition, Player) && online.Queue(1, mapCursorPosition) : Game.BuildCastle(mapCursorPosition, Player)))
            {
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                return;
            }

            if (RenderView.ShowInitialCastleSites)
                ResetPossibleBuilds();

            if (Viewer is ClientViewer clientViewer)
                clientViewer.SendUserAction(Network.UserActionData.CreatePlaceBuildingUserAction(Network.Global.SpontaneousMessage, Game, mapCursorPosition));
            else if (Viewer.ViewerType == Viewer.Type.Server)
                Server.GameDirty = true;

            PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
            UpdateMapCursorPosition(mapCursorPosition);
        }

        public bool BuildRoad()
        {
            if (AccessRights != Viewer.Access.Player)
                return false;

            if (!(Game.Online?.QueueRoad(buildingRoad, OnlineMatch.RoadEnd.NewFlag) ?? Game.BuildRoad(buildingRoad.Copy(), Player, true)))
            {
                if (Viewer is ClientViewer clientViewer)
                    clientViewer.SendUserAction(Network.UserActionData.CreateDemolishFlagUserAction(Network.Global.SpontaneousMessage, Game, mapCursorPosition));
                else if (Viewer.ViewerType == Viewer.Type.Server)
                    Server.GameDirty = true;

                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
                if (Game.Online == null) Game.DemolishFlag(mapCursorPosition, Player);

                return false;
            }
            else
            {
                if (Viewer is ClientViewer clientViewer)
                    clientViewer.SendUserAction(Network.UserActionData.CreatePlaceRoadUserAction(Network.Global.SpontaneousMessage, Game, buildingRoad.Copy(), false));
                else if (Viewer.ViewerType == Viewer.Type.Server)
                    Server.GameDirty = true;

                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.Accepted);
                BuildRoadEnd();

                return true;
            }
        }

        // Returns how many game updates are due since the last call.
        int TakeGameUpdates()
        {
            if (!gameUpdateClock.IsRunning)
            {
                gameUpdateClock.Start();
                return 1;
            }

            pendingGameUpdates += gameUpdateClock.Elapsed.TotalSeconds * GameUpdatesPerSecond;
            gameUpdateClock.Restart();

            int updates = (int)pendingGameUpdates;
            pendingGameUpdates -= updates;

            // After a long break (e.g. the window was moved or the app was in the
            // background) the game does not try to catch up all at once.
            if (updates > MaxGameUpdatesPerFrame)
            {
                updates = MaxGameUpdatesPerFrame;
                pendingGameUpdates = 0.0;
            }

            return updates;
        }

        /// <summary>
        /// Runs one frame's batch of game updates and returns how many ran. The batch
        /// stops at the winning tick to begin the victory scene, or at a local defeat.
        /// During the victory scene, run full batches for the last duels and fires.
        /// While a file, quit or options box holds the result back, the batch runs on
        /// (R1 for the defeat, R2 for the victory): a game that keeps running behind
        /// such a box must not crawl at one tick per frame.
        /// </summary>
        internal int RunGameUpdates(int gameUpdates, bool limitBoost)
        {
            // Boxes do not open or close during the batch.
            bool resultCanOpen = victoryAt == null && !GameEndBlockedByPopup();
            int done = 0;
            bool drawn = true;
            while (done < gameUpdates)
            {
                // Only the last tick of the batch reaches the screen. The poses between keep the work sounds.
                drawn = Game.PoseDue(gameUpdates - done - 1, Game.GameSpeed);
                Game.Update(drawn);
                ++done;
                if (resultCanOpen && (Game.IsGameEndPending || LocalDefeatPending) ||
                    limitBoost && gameUpdateClock.ElapsedMilliseconds >= 24)
                    break;
            }
            if (!drawn) Game.UpdateVisuals();
            return done;
        }

        // Called periodically when the game progresses.
        public virtual void Update()
        {
            if (languageRevision != LanguageSettings.Revision)
            {
                RefreshLanguage();
                languageRevision = LanguageSettings.Revision;
            }

            GameInitBox?.UpdateServerSearch();
            Votes?.Update();

            if (Game == null)
            {
                return;
            }

            CheckForPlayersWhoLeft();

            // In multiplayer games the player may already have a castle when the game
            // starts (loaded game or rejoin). Then the view starts at the castle.
            if (!viewMovedToCastle && IsMultiplayer && Ingame && Player != null && Player.HasCastle)
            {
                viewMovedToCastle = true;
                GotoCastle();
            }

            lock (gameLock)
            {
                // TODO: rethink this as the client should predict and simulate the game too
                /*if (this is RemoteInterface)
                    Game.UpdateVisuals();
                else*/
                int gameUpdates = Game.Online == null ? TakeGameUpdates() : 0;
                if (IsFastForwarding)
                    gameUpdates *= FastForwardFactor;

                // An expensive frame would otherwise schedule up to 80 more updates
                // on the browser's input thread. Apply backpressure to fast-forward,
                // never to a simulation tick that has already started.
                RunGameUpdates(gameUpdates, IsFastForwarding && RenderView.UseExternalPanel);

                // The camera can cross a tile even on a frame without a simulation tick.
                if (gameUpdates == 0)
                    Game.UpdateVisualsIfMapScrolled();

                UpdateBuildingRoadSegments();

                // Record actual play, including resumed saves. The title scene
                // also runs a mission, but has no active human campaign.
                if (Ingame && !IsMultiplayer && Game.GameTypeValue == (int)Game.GameType.Mission &&
                    Player is { Index: 0, IsAI: false } && Game.MissionLevel >= 0 &&
                    GameInfo.IsMission(Game.MissionLevel + 1))
                {
                    int number = Game.MissionLevel + 1;
                    if (Game.WinningPlayer == 0 && number != GameInfo.GetMissionCount())
                        number = RenderView.UseExternalPanel ? GameInfo.StepMission(number, 1) : number + 1;
                    if (number != rememberedMission)
                    {
                        rememberedMission = number;
                        RenderView.RememberMission(number);
                    }
                }

                /* Show the end of the game, unless a file, quit or options
                   box is open (Amiga clear_serf_request_failure @0xa3aa). */
                if (Game.IsGameEndPending)
                {
                    if (!WaitForVictory(Environment.TickCount64) && !GameEndBlockedByPopup())
                    {
                        victoryAt = null;
                        finishingDuels = null;
                        Game.ClearGameEndPending();

                        // The web guide offers a non-blocking completion card and continued play.
                        if (!RenderView.UseExternalPopupMenus || Game.TutorialLevel == 0)
                        {
                            if (!Game.IsPaused)
                                Game.Pause();

                            OpenPopup(PopupBox.Type.GameEnd);
                        }
                    }
                }
                /* The own castle fell while two or more rivals fight on (B1/E1):
                   the same result box shows the defeat once. Closing it keeps
                   watching, the main menu leaves. */
                else if (LocalDefeatPending && !GameEndBlockedByPopup())
                {
                    Game.TakeDefeatPending(Player);

                    // A network game goes on for the others.
                    PauseForDefeatBox();

                    OpenPopup(PopupBox.Type.GameEnd);
                }

                // R2: from the fall of the own castle on, every half-open order closes,
                // also behind a box that holds the result back and after loading.
                CloseOrdersOfAWatcher();

                uint elapsedTicks = unchecked(Game.ConstTick - lastConstTick);
                lastConstTick = Game.ConstTick;

                // A multiplayer resync may move the local tick backwards.
                if (returnTimeout > 0 && NotificationBox?.Displayed != true && elapsedTicks <= int.MaxValue)
                {
                    returnTimeout -= (int)elapsedTicks;
                    if (returnTimeout <= 0)
                    {
                        msgFlags |= Misc.Bit(4);
                        msgFlags &= ~Misc.Bit(3);
                        returnTimeout = 0;
                    }
                }

                // Handle newly enqueued messages 
                if (Player != null && Player.HasNotifications)
                {
                    lessonWaiting |= RenderView.UseExternalPanel && Player.HasNewLesson;
                    var incoming = Player.CollectNewMessages(MessageEnabled);
                    if (incoming != Notification.Type.None)
                    {
                        PlaySound(RenderView.UseExternalPanel && Notification.IsAlarm(incoming)
                            ? Wimpeltal.Audio.Audio.TypeSfx.BattleHorn : Wimpeltal.Audio.Audio.TypeSfx.Message);
                        msgFlags |= Misc.Bit(0);
                    }
                    else if (!Player.HasAnyNotification)
                        msgFlags &= ~Misc.Bit(0);
                }

                // A lesson opens once by itself, as soon as the player is not busy.
                if (lessonWaiting && !IsBuildingRoad && !Viewport.ClickPending &&
                    PopupBox?.Displayed != true && NotificationBox?.Displayed != true)
                {
                    lessonWaiting = false;
                    if (Player?.HasNotificationOfType(Notification.Type.MissionLesson) == true)
                    {
                        Player.MoveLessonToFront();
                        OpenMessage();
                    }
                }

                if (Player != null && Misc.BitTest(msgFlags, 1))
                {
                    msgFlags &= ~Misc.Bit(1);

                    while (true)
                    {
                        if (!Player.HasAnyNotification)
                        {
                            msgFlags &= ~Misc.Bit(0);
                            break;
                        }

                        var notification = Player.PeekNotification();

                        if (MessageEnabled(notification.NotificationType))
                            break;

                        Player.PopNotification();
                    }
                }

                PanelBar?.AnimateStar(Game.ConstTick);
                PopupBox?.RefreshBuildingPopups();
                Viewport.Update();
                SetRedraw();
            }
        }

        void AddBuildingRoadSegment(MapPos position, Direction direction)
        {
            // We only support road segments in direcitons Right, DownRight and Down.
            // So if it is another direction, we use the reverse direction with the opposite position.
            if (direction > Direction.Down)
            {
                position = Game.Map.Move(position, direction);
                direction = direction.Reverse();
            }

            var segment = new RenderRoadSegment(Game.Map, position, direction,
                RenderView.GetLayer(Wimpeltal.Layer.Paths), RenderView.SpriteFactory, RenderView.DataSource);

            segment.Visible = true;

            buildingRoadSegments.Push(segment);
        }

        void RemoveLastBuildingRoadSegment()
        {
            if (buildingRoadSegments.Count > 0)
            {
                buildingRoadSegments.Pop()?.Delete();
            }
        }

        void UpdateBuildingRoadSegments()
        {
            foreach (var segment in buildingRoadSegments)
            {
                segment.Update(Game.Map.RenderMap);
            }
        }

        void ClearBuildingRoadSegments()
        {
            while (buildingRoadSegments.Count > 0)
            {
                buildingRoadSegments.Pop()?.Delete();
            }
        }

        internal static BuildPossibility ClassifyBuildSite(Game game, MapPos position, Player player)
        {
            if (player == null)
                return BuildPossibility.None;

            if (game.CanBuildCastle(position, player))
                return BuildPossibility.Castle;

            if (game.CanBuildAtSite(position, player))
            {
                if (game.CanBuildMine(position))
                    return BuildPossibility.Mine;
                if (game.CanBuildLarge(position))
                    return BuildPossibility.Large;
                if (game.CanBuildSmall(position))
                    return BuildPossibility.Small;
            }

            return game.CanBuildFlag(position, player) ? BuildPossibility.Flag : BuildPossibility.None;
        }

        internal static int BuildSiteMarker(BuildPossibility possibility) => possibility switch
        {
            BuildPossibility.Flag => 46,
            BuildPossibility.Mine => 47,
            BuildPossibility.Small => 48,
            BuildPossibility.Large or BuildPossibility.Castle => 49,
            _ => -1
        };

        void GetMapCursorType(Player player, MapPos position,
                           out BuildPossibility buildPossibility,
                           out CursorType cursorType)
        {
            var map = Game.Map;

            if (player == null || AccessRights != Viewer.Access.Player)
            {
                buildPossibility = BuildPossibility.None;
                cursorType = CursorType.Clear;
                return;
            }

            buildPossibility = ClassifyBuildSite(Game, position, player);

            if (map.GetObject(position) == Map.Object.Flag &&
                map.GetOwner(position) == player.Index)
            {
                if (Game.CanDemolishFlag(position, player))
                {
                    cursorType = CursorType.RemovableFlag;
                }
                else
                {
                    cursorType = CursorType.Flag;
                }
            }
            else if (!map.HasBuilding(position) && !map.HasFlag(position))
            {
                if (map.Paths(position) == 0)
                {
                    if (map.GetObject(map.MoveDownRight(position)) == Map.Object.Flag)
                    {
                        cursorType = CursorType.ClearByFlag;
                    }
                    else if (map.Paths(map.MoveDownRight(position)) == 0)
                    {
                        cursorType = CursorType.Clear;
                    }
                    else
                    {
                        cursorType = CursorType.ClearByPath;
                    }
                }
                else if (map.GetOwner(position) == player.Index)
                {
                    cursorType = CursorType.Path;
                }
                else
                {
                    cursorType = CursorType.None;
                }
            }
            else if ((map.GetObject(position) == Map.Object.SmallBuilding ||
                map.GetObject(position) == Map.Object.LargeBuilding) &&
                map.GetOwner(position) == player.Index)
            {
                var building = Game.GetBuildingAtPosition(position);

                if (!building.IsBurning)
                {
                    cursorType = CursorType.Building;
                }
                else
                {
                    cursorType = CursorType.None;
                }
            }
            else
            {
                cursorType = CursorType.None;
            }
        }

        /* Update the interface_t object with the information returned
           in get_map_cursor_type(). */
        void DetermineMapCursorType()
        {
            GetMapCursorType(Player, mapCursorPosition, out buildPossibility, out mapCursorType);
        }

        // The surface belongs to an edge. A coastal tile can have both kinds.
        static bool SameRoadSurface(Map map, Road road, Direction direction) =>
            road.Length == 0 || map.RoadSegmentInWater(road.EndPosition, road.Last.Reverse()) ==
                map.RoadSegmentInWater(road.EndPosition, direction);

        internal static uint RoadDirectionMarker(Map map, Road road, Direction direction, Player player)
        {
            if (road.IsUndo(direction)) return 44;
            if (!road.Extendable || !road.IsValidExtension(map, direction) || !SameRoadSurface(map, road, direction))
                return 43;

            var position = road.EndPosition;
            // A single click on empty shore continues the trace. Only a flag
            // or a legal junction can end a waterway in this step.
            if (!map.IsRoadSegmentValid(position, direction) &&
                (player == null || !map.CanRoadEndOnExistingRoad(position, direction, player.Index)))
                return 43;

            return (uint)(38 + (int)map.GetHeight(map.Move(position, direction)) - (int)map.GetHeight(position));
        }

        void DetermineMapCursorTypeRoad()
        {
            int validDirection = 0;
            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                uint sprite = RoadDirectionMarker(Game.Map, buildingRoad, direction, Player);
                if (sprite != 43)
                    validDirection |= Misc.Bit((int)direction);
                else if (RenderView.UseExternalPanel && Game.CanApproach(buildingRoad, direction, Player, out _))
                    sprite = 50; // The touch bridge button takes this edge. It is not a land step.

                mapCursorSprites[(int)direction + 1].Sprite = sprite;
            }

            buildingRoadValidDir = validDirection;
        }

        // Set the appropriate sprites for the panel buttons and the map cursor. 
        void UpdateInterface()
        {
            if (!IsBuildingRoad)
            {
                switch (mapCursorType)
                {
                    case CursorType.None:
                        mapCursorSprites[0].Sprite = 31u;
                        mapCursorSprites[2].Sprite = 32u;
                        break;
                    case CursorType.Flag:
                        mapCursorSprites[0].Sprite = 50u;
                        mapCursorSprites[2].Sprite = 32u;
                        break;
                    case CursorType.RemovableFlag:
                        mapCursorSprites[0].Sprite = 50u;
                        mapCursorSprites[2].Sprite = 32u;
                        break;
                    case CursorType.Building:
                        if (RenderView.UseExternalPanel)
                            mapCursorSprites[0].Sprite = 50u;
                        else if (Game.GetBuildingAtPosition(mapCursorPosition).Player == Player.Index)
                        {
                            if (Game.CanBuildMine(mapCursorPosition))
                            {
                                mapCursorSprites[0].Sprite = 47u;
                            }
                            else if(Game.CanBuildLarge(mapCursorPosition))
                            {
                                mapCursorSprites[0].Sprite = (uint)BuildSiteMarker(BuildPossibility.Large);
                            }
                            else if(Game.CanBuildSmall(mapCursorPosition))
                            {
                                mapCursorSprites[0].Sprite = 48u;
                            }
                            else
                            {
                                mapCursorSprites[0].Sprite = 31u;
                            }
                        }
                        else
                        {
                            mapCursorSprites[0].Sprite = 31u;
                        }
                        mapCursorSprites[2].Sprite = 32u;
                    break;
                    case CursorType.Path:
                        mapCursorSprites[0].Sprite = 51u;
                        mapCursorSprites[2].Sprite = 32u;
                        if (buildPossibility != BuildPossibility.None)
                        {
                            mapCursorSprites[0].Sprite = 46u;
                        }
                        break;
                    case CursorType.ClearByFlag:
                        if (buildPossibility < BuildPossibility.Mine)
                        {
                            mapCursorSprites[0].Sprite = 31u;
                            mapCursorSprites[2].Sprite = 32u;
                        }
                        else
                        {
                            mapCursorSprites[0].Sprite = (uint)BuildSiteMarker(buildPossibility);
                            mapCursorSprites[2].Sprite = 32u;
                        }
                        break;
                    case CursorType.ClearByPath:
                        if (buildPossibility != BuildPossibility.None)
                        {
                            mapCursorSprites[0].Sprite = (uint)BuildSiteMarker(buildPossibility);

                            if (buildPossibility == BuildPossibility.Flag)
                            {
                                mapCursorSprites[2].Sprite = 32u;
                            }
                            else
                            {
                                mapCursorSprites[2].Sprite = 46u;
                            }
                        }
                        else
                        {
                            mapCursorSprites[0].Sprite = 31u;
                            mapCursorSprites[2].Sprite = 32u;
                        }
                        break;
                    case CursorType.Clear:
                        if (buildPossibility != BuildPossibility.None)
                        {
                            mapCursorSprites[0].Sprite = (uint)BuildSiteMarker(buildPossibility);
                            if (buildPossibility == BuildPossibility.Flag)
                            {
                                mapCursorSprites[2].Sprite = 32u;
                            }
                            else
                            {
                                mapCursorSprites[2].Sprite = 46u;
                            }
                        }
                        else
                        {
                            mapCursorSprites[0].Sprite = 31u;
                            mapCursorSprites[2].Sprite = 32u;
                        }
                        break;
                    default:
                        Debug.NotReached();
                        break;
                }
            }

            PanelBar?.Update();
        }

        protected override void Layout()
        {
            if (PanelBar != null)
            {
                int panelWidth = 352;
                int panelHeight = 40;
                PanelBar.MoveTo((Width - panelWidth) / 2, Height - panelHeight);
                PanelBar.SetSize(panelWidth, panelHeight);
            }

            if (GameInitBox != null)
            {
                int initBoxWidth = 16 + 320 + 16;
                int initBoxHeight = 200;
                int initBoxX = (Width - initBoxWidth) / 2;
                int initBoxY = (Height - initBoxHeight) / 2;
                GameInitBox.MoveTo(initBoxX, initBoxY);
                GameInitBox.SetSize(initBoxWidth, initBoxHeight);
            }

            if (PopupBox != null && PopupBox.Parent != null)
            {
                int popupWidth = 144;
                int popupHeight = 160;
                int popupX = (PopupBox.Parent.Width - popupWidth) / 2;
                int popupY = (PopupBox.Parent.Height - popupHeight) / 2;

                PopupBox.MoveTo(popupX, popupY);
                PopupBox.SetSize(popupWidth, popupHeight);
            }

            if (NotificationBox != null)
            {
                int notificationBoxWidth = 144; // was 200
                int notificationBoxHeight = 160; // was 88
                int notificationBoxX = (Width - notificationBoxWidth) / 2;
                int notificationBoxY = (Height - notificationBoxHeight) / 2;
                NotificationBox.MoveTo(notificationBoxX, notificationBoxY);
                NotificationBox.SetSize(notificationBoxWidth, notificationBoxHeight);
            }

            if (Viewport != null)
            {
                Viewport.SetSize(Width, Height);
            }

            SetRedraw();
        }

        bool IsRemote => this is RemoteInterface;
        internal bool IsMultiplayer => IsRemote || this is ServerInterface;
        readonly HashSet<uint> playersKnownToHaveLeft = new HashSet<uint>();
        bool viewMovedToCastle = false;

        // Shows a notification when another player has left or rejoined the multiplayer game.
        void CheckForPlayersWhoLeft()
        {
            if (!IsMultiplayer || Game == null || Player == null)
                return;

            foreach (var player in Game.Players)
            {
                if (player == Player)
                    continue;

                if (player.HasLeftGame && playersKnownToHaveLeft.Add(player.Index))
                {
                    Log.Info.Write(ErrorSystemType.Game, $"Player {player.Index} has left the game.");

                    // The game is saved, so it can be continued later with this player.
                    (this as ServerInterface)?.RequestAutosave();

                    Player.AddNotification(Notification.Type.PlayerLeft, player.HasCastle ? player.CastlePosition : Global.INVALID_MAPPOS, player.Index);
                }
                else if (!player.HasLeftGame && playersKnownToHaveLeft.Remove(player.Index))
                {
                    Log.Info.Write(ErrorSystemType.Game, $"Player {player.Index} has rejoined the game.");
                    Player.AddNotification(Notification.Type.PlayerRejoined, player.HasCastle ? player.CastlePosition : Global.INVALID_MAPPOS, player.Index);
                }
            }
        }

        /// <summary>
        /// Votes of multiplayer games (null otherwise).
        /// </summary>
        internal VoteController Votes { get; private protected set; } = null;

        /// <summary>
        /// Pauses or resumes the game. In multiplayer games the other players
        /// are asked (this is also true for the server).
        /// </summary>
        internal void TogglePause()
        {
            if (Game?.Online != null) return;
            if (Game == null || !Game.IsPaused && ChoosingCastle)
                return;

            if (IsMultiplayer)
                RequestVote(Game.IsPaused ? VoteType.Resume : VoteType.Pause, 0);
            else
                Game.TogglePause();
        }

        /// <summary>
        /// Sets the game speed (0 = pause). In multiplayer games the other players
        /// are asked (this is also true for the server).
        /// </summary>
        internal void RequestGameSpeed(uint speed)
        {
            if (Game == null || Game.Online != null || speed < GameState.DEFAULT_GAME_SPEED && ChoosingCastle)
                return;

            if (!IsMultiplayer)
            {
                Game.SetSpeed(speed);
                return;
            }

            if (speed == 0)
                RequestVote(VoteType.Pause, 0);
            else if (speed != Game.GameSpeed)
                RequestVote(VoteType.GameSpeed, (int)speed);
        }

        internal void RequestVote(VoteType type, int parameter)
        {
            if (Votes == null)
                return;

            // Requests which would not change anything are ignored.
            bool changesSomething = type switch
            {
                VoteType.Pause => !Game.IsPaused,
                VoteType.Resume => Game.IsPaused,
                VoteType.GameSpeed => Game.GameSpeed != parameter,
                _ => true
            };

            if (changesSomething)
                Votes.Request(type, parameter);
            else
                PlaySound(Wimpeltal.Audio.Audio.TypeSfx.NotAccepted);
        }

        protected override bool HandleSystemKeyPressed(Event.SystemKey key, int modifier)
        {
            if (!Ingame)
                return false;

            if (key == Event.SystemKey.Escape)
            {
                if (NotificationBox != null && NotificationBox.Displayed)
                {
                    ReadMessage();
                }
                else if (PopupBox != null && PopupBox.Displayed)
                {
                    ClosePopup();
                }
                else if (IsBuildingRoad)
                {
                    BuildRoadEnd();
                }
                else
                {
                    OpenPopup(PopupBox.Type.SettlerMenu);
                }
            }
            else if (Game?.Online != null && key is Event.SystemKey.F5 or Event.SystemKey.F6) return true;
            else if (key == Event.SystemKey.F5)
            {
                // In multiplayer games all players vote on saving (the server saves the game).
                if (IsMultiplayer)
                {
                    RequestVote(VoteType.Save, 0);
                }
                // quick save
                else
                {
                    Log.Info.Write(ErrorSystemType.Savegame, "Quick saving game");

                    if (!GameManager.Instance.QuickSaveCurrentGame())
                        Log.Error.Write(ErrorSystemType.Savegame, "Failed to save game");
                }
            }
            else if (key == Event.SystemKey.F6)
            {
                if (!IsRemote)
                {
                    // save
                    OpenPopup(PopupBox.Type.LoadSave);
                }
            }

            return true;
        }

        protected override bool HandleKeyPressed(char key, int modifier)
        {
            if (key == Event.SystemKeys.Tab)
                return HandleTabShortcut(((Event.KeyModifiers)modifier).HasFlag(Event.KeyModifiers.Control));

            if (!Ingame)
                return false;

            var modifiers = (Event.KeyModifiers)modifier;

            if (RenderView.UseExternalPanel && !IsMultiplayer)
            {
                if (PanelBar.ExternalPanelVisible && PanelBar.HandlePanelShortcut(key))
                    return true;
                switch (key)
                {
                    case '+': SetPlayback(Game.IsPaused ? Playback.Play : Playback.Fast); return true;
                    case '-': SetPlayback(IsFastForwarding ? Playback.Play : Playback.Pause); return true;
                    case '0': SetPlayback(Playback.Play); return true;
                    case '9': SetPlayback(Playback.Fast); return true;
                }
            }

            switch (key)
            {
                // Game speed
                case '+':
                    {
                        if (IsMultiplayer)
                            RequestGameSpeed(Math.Min(Game.GameSpeed + 1, Global.MAX_GAME_SPEED));
                        else
                            Game.IncreaseSpeed();
                        break;
                    }
                case '-':
                    {
                        if (IsMultiplayer)
                            RequestGameSpeed(Game.GameSpeed == 0 ? 0 : Game.GameSpeed - 1);
                        else if (Game.GameSpeed > GameState.DEFAULT_GAME_SPEED || !ChoosingCastle)
                            Game.DecreaseSpeed();
                        break;
                    }
                case '0':
                    {
                        if (IsMultiplayer)
                            RequestGameSpeed(GameState.DEFAULT_GAME_SPEED);
                        else
                            Game.ResetSpeed();
                        break;
                    }
                case '9':
                    {
                        if (IsMultiplayer)
                            RequestGameSpeed(Global.MAX_GAME_SPEED);
                        else
                            Game.MaximizeSpeed();
                        break;
                    }
                case 'p':
                    {
                        TogglePause();
                        break;
                    }

                // Audio
                case 'S':
                    {
                        var soundPlayer = Audio?.GetSoundPlayer();

                        if (soundPlayer != null)
                        {
                            soundPlayer.Enabled = !soundPlayer.Enabled;
                        }

                        break;
                    }
                case 'M':
                    {
                        var musicPlayer = Audio?.GetMusicPlayer();

                        if (musicPlayer != null)
                        {
                            musicPlayer.Enabled = !musicPlayer.Enabled;
                        }

                        break;
                    }

                // Game control
                case 'b':
                    {
                        // The same rule as the panel button: no build sites for a watcher (R2).
                        if (MayShowBuildSites && PanelBar != null && PanelBar.Displayed)
                            Viewport.ShowPossibleBuilds = !Viewport.ShowPossibleBuilds;
                        break;
                    }
                case 'h':
                    {
                        if (Viewer.AccessRights == Viewer.Access.Player && PanelBar != null && PanelBar.Displayed)
                            GotoCastle();
                        break;
                    }
                case 'j':
                    {
                        if (Viewer.AccessRights != Viewer.Access.Player)
                        {
                            uint index = Game.GetNextPlayer(Player).Index;
                            SetPlayer(index);
                            Log.Info.Write(ErrorSystemType.Game, "Switched to player #" + index);
                        }

                        break;
                    }
                case 'm':
                    {
                        if (PanelBar != null && PanelBar.Displayed)
                            PanelBar.ToggleMiniMap();
                        break;
                    }
                case 'Q':
                    if (Game?.Online != null) break;
                    if (CanLeaveAfterSave) ReturnToMainMenu();
                    else OpenPopup(PopupBox.Type.QuitConfirm);
                    break;
                case 'P':
                    OpenPopup(PopupBox.Type.PlayerFaces);
                    break;
                case Event.SystemKeys.Delete:
                    if (PanelBar != null && PanelBar.Displayed && PanelBar.CanDemolish())
                    {
                        PanelBar.Demolish();
                    }
                    break;
                default:
                    return false;
            }

            return true;
        }
    }

    internal class ServerInterface : Interface
    {
        public ServerInterface(IRenderView renderView, Audio.IAudioInterface audioInterface, Viewer viewer, Interface previousInterface)
            : base(renderView, audioInterface, previousInterface.Server, viewer, previousInterface.GameInitBox)
        {
            Server = previousInterface.Server;
            Votes = VoteController.CreateForServer(this, Server);
        }

        DateTime lastAutosaveTime = DateTime.MaxValue;
        bool autosaveRequested = false;

        /// <summary>
        /// Saves the game with the multiplayer data (so it can be loaded as a multiplayer game again).
        /// </summary>
        internal bool SaveMultiplayerGame(bool autosave)
        {
            if (Game == null || Server == null)
                return false;

            Game.MultiplayerSaveInfoProvider ??= Server.GetSaveInfo;
            bool success = MultiplayerSaves.Save(Game, Server.Name, autosave, out string path);

            if (success)
                Log.Info.Write(ErrorSystemType.Savegame, $"Multiplayer game saved to '{path}'.");
            else
                Log.Error.Write(ErrorSystemType.Savegame, "Failed to save the multiplayer game.");

            if (autosave)
            {
                lastAutosaveTime = DateTime.UtcNow;
                autosaveRequested = false;
            }

            return success;
        }

        /// <summary>
        /// The game is saved automatically as soon as possible.
        /// </summary>
        internal void RequestAutosave() => autosaveRequested = true;

        public override void Update()
        {
            base.Update();

            if (Game != null && Server != null && Ingame)
            {
                // All saves of the server contain the multiplayer data.
                Game.MultiplayerSaveInfoProvider ??= Server.GetSaveInfo;

                if (lastAutosaveTime == DateTime.MaxValue)
                    lastAutosaveTime = DateTime.UtcNow;

                if (autosaveRequested || DateTime.UtcNow - lastAutosaveTime >= MultiplayerSaves.AutosaveInterval)
                    SaveMultiplayerGame(true);
            }

            if (Game != null)
            {
                // TODO
                /*foreach (var client in server.Clients)
                {
                    var player = Game.GetPlayer(client.PlayerIndex);

                    if (player.Dirty)
                        client.SendPlayerStateUpdate(player);
                }

                for (uint i = 0; i < Game.PlayerCount; ++i)
                    Game.GetPlayer(i).ResetDirtyFlag();*/
            }
        }
    }

    internal class RemoteInterface : Interface
    {
        public RemoteInterface(IRenderView renderView, Audio.IAudioInterface audioInterface, Viewer viewer, Interface previousInterface)
            : base(renderView, audioInterface, previousInterface.Client, viewer, previousInterface.GameInitBox)
        {
            Client = previousInterface.Client;

            if (Game?.GetPlayer(Client.PlayerIndex) != null)
                SetPlayer(Client.PlayerIndex); // Ensure correct player if join mid-game

            Votes = VoteController.CreateForClient(this, Client);
        }
    }
}
