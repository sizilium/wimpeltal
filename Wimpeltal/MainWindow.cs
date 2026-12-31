/*
 * MainWindow.cs - Main game window
 *
 * Copyright (C) 2019-2025  Robert Schneckenhaus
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

using Wimpeltal.Renderer;
using Silk.NET.Core;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Window;
using Silk.NET.Windowing;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using static Wimpeltal.CommandLine;


namespace Wimpeltal
{
    class MainWindow : Silk.NET.Window.Window, IDisposable
    {
        static MainWindow mainWindow = null;
        GameView gameView = null;
        readonly Network.INetworkDataReceiver networkDataReceiver;
        bool fullscreen = false;
        MouseButtons pressedMouseButtons;
        readonly bool[] keysDown;
        static readonly TimeSpan TabHoldThreshold = Wimpeltal.UI.Gui.TabHoldThreshold;
        readonly Stopwatch tabPress = new();
        bool tabPressHasShortcut;
        bool tabPressReturnsFromMessage;
        Vector2? lastDragPosition;
        Vector2 rightDragTravel;
        bool rightDragActive;
        Vector2D<int> dragOrigin;
        Vector2D<int>? leftOrigin;
        readonly Stopwatch pendingClick = new();
        Vector2D<int> pendingOrigin;
        Event.Button pendingButton;
        static Global.InitInfo initInfo = null;
        static (int MonitorIndex, int X, int Y, int Width, int Height)? configuredWindowArea = null;
        static Data.DataSource dataSource = null;
        bool scrolled = false;

        private MainWindow(WindowOptions options)
            : base(options)
        {
            var keyMaxValue = Enum.GetValues(typeof(Key)).Cast<int>().Max();
            keysDown = new bool[keyMaxValue + 1];
            networkDataReceiver = new Network.NetworkDataReceiverFactory().CreateReceiver();
            Load += MainWindow_Load;
        }

        private int Width
        {
            get => Size.X;
            set => Size = new Vector2D<int>(value, Size.Y);
        }
        private int Height
        {
            get => Size.Y;
            set => Size = new Vector2D<int>(Size.X, value);
        }


        public static MainWindow Create(string[] args)
        {
            if (mainWindow != null)
                throw new WimpeltalException(ErrorSystemType.Application, "A main window can not be created twice.");

            string logDirectory = string.Empty;

            try
            {
#if !DEBUG
                logDirectory = Program.ExecutablePath;
                string logPath = Path.Combine(logDirectory, UserConfig.DefaultLogFile);
                Directory.CreateDirectory(logDirectory);
                Log.SetStream(new LogFileStream(logPath));
                Log.MaxSize = UserConfig.DefaultMaxLogSize;
#else
                Log.MaxSize = null; // Console output is not limited
#endif
                Log.SetLevel(UserConfig.DefaultLogLevel);
            }
            catch (IOException ex)
            {
                // Logging not possible. We can just write to a console here.
                Console.WriteLine("Error initializing logging: " + ex.Message);
            }

            try
            {
                bool configLoaded = UserConfig.Load(FileSystem.Paths.ConfigToRead());
                initInfo = Global.Init(args);

                Network.Network.DefaultClientFactory = new Network.ClientFactory();
                Network.Network.DefaultServerFactory = new Network.ServerFactory();

#if !DEBUG
                if (initInfo.ConsoleWindow || UserConfig.Logging.LogToConsole)
                {
                    Log.SetStream(Console.OpenStandardOutput());
                    Log.MaxSize = null; // Console output is not limited
                }
                else
                {
                    string logFile = string.IsNullOrWhiteSpace(UserConfig.Logging.LogFileName) ? UserConfig.DefaultLogFile : UserConfig.Logging.LogFileName;

                    if (!Path.IsPathRooted(logFile))
                        logFile = Path.Combine(logDirectory, logFile);

                    Log.SetStream(new LogFileStream(logFile));
                    Log.MaxSize = UserConfig.Logging.MaxLogSize;
                }

                if (!initInfo.LogLevelSet && UserConfig.Logging.LogLevel != Log.LogLevel)
                    Log.SetLevel(UserConfig.Logging.LogLevel);
#endif

                var data = Data.Data.GetInstance();
                if (!data.Load(initInfo.DataDirectory))
                {
                    Log.Error.Write(ErrorSystemType.Data, "Unable to load game assets. Start the game with Wimpeltal starten.cmd or specify the asset directory with -g.");
                    return null;
                }

                dataSource = data.GetDataSource();

                if (UserConfig.Video.ResolutionWidth < 640)
                    UserConfig.Video.ResolutionWidth = 640;
                if (UserConfig.Video.ResolutionWidth > Global.MAX_VIRTUAL_SCREEN_WIDTH)
                    UserConfig.Video.ResolutionWidth = Global.MAX_VIRTUAL_SCREEN_WIDTH;
                if (UserConfig.Video.ResolutionHeight < 480)
                    UserConfig.Video.ResolutionHeight = 480;
                if (UserConfig.Video.ResolutionHeight > Global.MAX_VIRTUAL_SCREEN_HEIGHT)
                    UserConfig.Video.ResolutionHeight = Global.MAX_VIRTUAL_SCREEN_HEIGHT;

                // A window area given by the command line is only used for this start.
                if (initInfo.ScreenSizeGiven || initInfo.WindowPositionGiven)
                {
                    configuredWindowArea = (UserConfig.Video.MonitorIndex, UserConfig.Video.WindowX, UserConfig.Video.WindowY,
                        UserConfig.Video.ResolutionWidth, UserConfig.Video.ResolutionHeight);
                }

                if (initInfo.MonitorIndex == -1)
                    initInfo.MonitorIndex = UserConfig.Video.MonitorIndex;
                if (initInfo.WindowX == -1)
                    initInfo.WindowX = UserConfig.Video.WindowX;
                if (initInfo.WindowY == -1)
                    initInfo.WindowY = UserConfig.Video.WindowY;
                if (initInfo.ScreenWidth == -1)
                    initInfo.ScreenWidth = UserConfig.Video.ResolutionWidth;
                if (initInfo.ScreenHeight == -1)
                    initInfo.ScreenHeight = UserConfig.Video.ResolutionHeight;
                if (initInfo.Fullscreen == null)
                    initInfo.Fullscreen = UserConfig.Video.Fullscreen;

                if (initInfo.ScreenWidth < 640)
                    initInfo.ScreenWidth = 640;
                if (initInfo.ScreenHeight < 480)
                    initInfo.ScreenHeight = 480;

                // On the first start (or if the saved window does not fit the monitor anymore)
                // the window size is based on the monitor size.
                var monitorBounds = GetMonitorBounds(initInfo.MonitorIndex);

                if (monitorBounds != null && !initInfo.ScreenSizeGiven &&
                    (!configLoaded || initInfo.ScreenWidth > monitorBounds.Value.Size.X || initInfo.ScreenHeight > monitorBounds.Value.Size.Y))
                {
                    var bounds = monitorBounds.Value;
                    var size = GetDefaultWindowSize(bounds.Size);

                    initInfo.ScreenWidth = size.X;
                    initInfo.ScreenHeight = size.Y;

                    if (!initInfo.WindowPositionGiven)
                    {
                        // center it (the title bar is checked when the window was created)
                        initInfo.WindowX = bounds.Origin.X + (bounds.Size.X - size.X) / 2;
                        initInfo.WindowY = bounds.Origin.Y + (bounds.Size.Y - size.Y) / 2;
                    }
                }

                /*float ratio = (float)initInfo.ScreenWidth / (float)initInfo.ScreenHeight;
                bool reducedWidth = false;
                bool reducedHeight = false;

                var screen = Screen.FromHandle(Handle);

                if (initInfo.ScreenWidth > screen.Bounds.Width)
                {
                    initInfo.ScreenWidth = screen.Bounds.Width;
                    reducedWidth = true;
                }

                if (initInfo.ScreenHeight > screen.Bounds.Height)
                {
                    initInfo.ScreenHeight = screen.Bounds.Height;
                    reducedHeight = true;
                }

                if (reducedHeight)
                {
                    initInfo.ScreenWidth = Misc.Round(initInfo.ScreenHeight * ratio);

                    if (initInfo.ScreenWidth > screen.Bounds.Width)
                    {
                        initInfo.ScreenWidth = screen.Bounds.Width;
                        reducedWidth = true;
                    }
                }

                if (reducedWidth)
                {
                    initInfo.ScreenHeight = Misc.Round(initInfo.ScreenWidth / ratio);
                }*/

                UserConfig.Video.MonitorIndex = initInfo.MonitorIndex;
                UserConfig.Video.WindowX = initInfo.WindowX;
                UserConfig.Video.WindowY = initInfo.WindowY;
                UserConfig.Video.ResolutionWidth = initInfo.ScreenWidth;
                UserConfig.Video.ResolutionHeight = initInfo.ScreenHeight;
                UserConfig.Video.Fullscreen = initInfo.Fullscreen.Value;

                var options = new WindowOptions(
                    true,
                    new Vector2D<int>(initInfo.WindowX, initInfo.WindowY),
                    new Vector2D<int>(initInfo.ScreenWidth, initInfo.ScreenHeight),
                    50.0,
                    50.0,
                    GraphicsAPI.Default,
                    $"{Global.GAME_TITLE} v{Global.Version.Major}.{Global.Version.Minor}.{Global.Version.Build}",
                    WindowState.Normal,
                    WindowBorder.Resizable,
                    true,
                    false,
                    new VideoMode(),
                    24
                );
  
                return mainWindow = new MainWindow(options);
            }
            catch (Exception ex)
            {
                ReportException("Init", ex);
                return null;
            }
        }

        public static RawImage LoadEmbeddedRawImage(string resourceName)
        {
            var asm = Assembly.GetExecutingAssembly();
            resourceName = asm.GetManifestResourceNames().FirstOrDefault(r => r.Contains(resourceName));

            using var stream = asm.GetManifestResourceStream(resourceName)
                ?? throw new Exception($"Resource not found: {resourceName}");

            var image = StbImageSharp.ImageResult.FromStream(stream, StbImageSharp.ColorComponents.RedGreenBlueAlpha);

            return new RawImage(image.Width, image.Height, image.Data);
        }

        void SetWindowSizeLimits()
        {
            int width = initInfo.ScreenWidth;
            int height = initInfo.ScreenHeight;
            float ratio = (float)width / height;

            Vector2D<int> SizeWithRatio(int maxWidth, int maxHeight, bool atLeast)
            {
                // Largest (or smallest) size with the aspect ratio that fits into (or covers) the given size.
                bool byHeight = atLeast ? maxWidth / ratio <= maxHeight : maxWidth / ratio > maxHeight;
                return byHeight
                    ? new Vector2D<int>((int)Math.Round(maxHeight * ratio), maxHeight)
                    : new Vector2D<int>(maxWidth, (int)Math.Round(maxWidth / ratio));
            }

            int divisor = (int)System.Numerics.BigInteger.GreatestCommonDivisor(width, height);

            SetSizeLimits(SizeWithRatio(640, 480, true),
                SizeWithRatio(Global.MAX_VIRTUAL_SCREEN_WIDTH, Global.MAX_VIRTUAL_SCREEN_HEIGHT, false),
                width / divisor, height / divisor);
        }

        // 2/3 of the smaller monitor side is used. The game has an aspect ratio of 4:3.
        static Vector2D<int> GetDefaultWindowSize(Vector2D<int> monitorSize)
        {
            int height;

            if (monitorSize.X * 3 >= monitorSize.Y * 4)
                height = monitorSize.Y * 2 / 3;
            else
                height = monitorSize.X * 2 / 3 * 3 / 4;

            height = Math.Clamp(height, 480, Global.MAX_VIRTUAL_SCREEN_HEIGHT);
            int width = Math.Clamp(height * 4 / 3, 640, Global.MAX_VIRTUAL_SCREEN_WIDTH);

            return new Vector2D<int>(width, height);
        }

        static Rectangle<int>? GetMonitorBounds(int index)
        {
            try
            {
                var platform = Silk.NET.Windowing.Window.GetWindowPlatform(false);
                var monitor = platform.GetMonitors().FirstOrDefault(m => m.Index == index) ?? platform.GetMainMonitor();

                return monitor?.Bounds;
            }
            catch
            {
                return null;
            }
        }

        private IMonitor GetMonitorByIndex(int index)
        {
            try
            {
                return Silk.NET.Windowing.Window.GetWindowPlatform(false).GetMonitors().FirstOrDefault(m => m.Index == index);
            }
            catch
            {
                return null;
            }
        }

        private void MainWindow_Load()
        {
            try
            {
                if (Monitor != null && UserConfig.Video.MonitorIndex != Monitor.Index)
                {
                    int configMonitorIndex = UserConfig.Video.MonitorIndex;
                    IMonitor monitor = GetMonitorByIndex(configMonitorIndex);

                    // Monitor not found, try default monitor or keep the one currently used.
                    if (monitor == null)
                    {
                        if (Monitor.Index == UserConfig.DefaultMonitorIndex)
                        {
                            monitor = Monitor;
                        }
                        else
                        {
                            monitor = GetMonitorByIndex(UserConfig.DefaultMonitorIndex) ?? Monitor;
                        }

                        UserConfig.Video.MonitorIndex = monitor.Index;
                    }

                    // Move it there
                    var origin = monitor.Bounds.Origin;

                    if (configMonitorIndex == monitor.Index)
                    {
                        Position = new Vector2D<int>(origin.X + UserConfig.Video.WindowX, origin.Y + UserConfig.Video.WindowY);
                    }
                    else
                    {
                        UserConfig.Video.WindowX = UserConfig.DefaultWindowX;
                        UserConfig.Video.WindowY = UserConfig.DefaultWindowY;

                        Position = new Vector2D<int>(origin.X + UserConfig.DefaultWindowX, origin.Y + UserConfig.DefaultWindowY);
                    }
                }

                State.Init(this);
                gameView = new(dataSource, new Size(initInfo.ScreenWidth, initInfo.ScreenHeight));
                gameView.FullscreenRequestHandler = FullscreenRequestHandler;
                gameView.Resize(Width, Height);

                var cursor = Wimpeltal.Render.GameCursor.Create(dataSource);
                byte[] rgba = (byte[])cursor.GetData().Clone();
                // Sprite data is BGRA. The native cursor expects straight RGBA.
                for (int i = 0; i < rgba.Length; i += 4)
                    (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);

                int cursorWidth = (int)cursor.Width;
                int cursorHeight = (int)cursor.Height;
                SetCursorImage(new RawImage(cursorWidth, cursorHeight, rgba), cursorWidth / 2, cursorHeight / 2);
                DoubleClickTime = 300;

                gameView.Closed += GameView_Closed;
                Closing += MainWindow_Closing;
                Render += MainWindow_Render;
                Update += MainWindow_Update;
                Resize += MainWindow_Resize;
                StateChanged += MainWindow_StateChanged;
                FocusChanged += MainWindow_FocusChanged;
                WindowAreaChanged += MainWindow_WindowAreaChanged;

                // The game is rendered with the initial size (virtual screen). When the user resizes
                // the window, it is scaled. The aspect ratio is kept so there are no black bars.
                // The new size is saved and used as the rendering size on the next start.
                SetWindowSizeLimits();

                // The position is the one of the client area. If the window or its title bar
                // is not visible on the monitor, the window is centered on it.
                if (initInfo.Fullscreen != true && !initInfo.WindowPositionGiven)
                    CenterOnMonitorIfNotVisible();

                MakeCurrent();

                var icon = LoadEmbeddedRawImage("icon.png");
                mainWindow.SetWindowIcon(ref icon);
                
                if (initInfo.Fullscreen == true)
                    SetFullscreen(true);
            }
            catch (Exception ex)
            {
                ReportException("Load", ex);
            }
        }

        private void MainWindow_WindowAreaChanged(IMonitor monitor, Vector2D<int> position, Vector2D<int> size, bool fullscreen)
        {
            if (monitor != null)
                UserConfig.Video.MonitorIndex = monitor.Index;

            UserConfig.Video.WindowX = position.X;
            UserConfig.Video.WindowY = position.Y;
            UserConfig.Video.ResolutionWidth = size.X;
            UserConfig.Video.ResolutionHeight = size.Y;
            UserConfig.Video.Fullscreen = fullscreen;
        }

        private static void Exit()
        {
            mainWindow?.Close();
        }

        private void GameView_Closed(object sender, EventArgs e)
        {
            if (gameView != null)
            {
                gameView = null;
                Exit();
            }
        }

        protected void MainWindow_Closing()
        {
            // TODO: Ask for saving?

            // TODO
            //if (debugConsole != null)
            //    debugConsole.Close();

            if (gameView != null)
            {
                var view = gameView;
                gameView = null;
                view.Close();
            }

            // Test instances must not overwrite the user config (window positions etc.).
            if (initInfo?.MultiplayerTest == true)
                return;

            if (configuredWindowArea != null)
            {
                var area = configuredWindowArea.Value;
                UserConfig.Video.MonitorIndex = area.MonitorIndex;
                UserConfig.Video.WindowX = area.X;
                UserConfig.Video.WindowY = area.Y;
                UserConfig.Video.ResolutionWidth = area.Width;
                UserConfig.Video.ResolutionHeight = area.Height;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FileSystem.Paths.UserConfigPath));
                UserConfig.Save(FileSystem.Paths.UserConfigPath);
            }
            catch
            {
                // ignore
            }
        }

        static void ReportException(string source, Exception exception)
        {
            CrashReport.Record(source, exception);
            try
            {
                mainWindow?.SetFullscreen(false, false);
            }
            finally
            {
                Exit();
            }
        }

        bool FullscreenRequestHandler(bool fullscreen)
        {
            if (this.fullscreen != fullscreen)
            {
                if (fullscreen)
                    ClearSizeLimits();
                WindowState = fullscreen ? WindowState.Fullscreen : WindowState.Normal;
                this.fullscreen = WindowState == WindowState.Fullscreen;
                if (!this.fullscreen)
                    SetWindowSizeLimits();
            }

            return this.fullscreen == fullscreen;
        }

        bool SetFullscreen(bool fullscreen, bool save = true)
        {
            if (this.fullscreen == fullscreen)
                return false;

            if (gameView == null)
                return false;

            gameView.Fullscreen = fullscreen;

            if (save)
                UserConfig.Video.Fullscreen = gameView.Fullscreen;

            return gameView.Fullscreen == fullscreen; // dit it work?
        }

        bool ToggleFullscreen()
        {
            return SetFullscreen(!fullscreen);
        }

        void ZoomIn()
        {
            if (gameView.Zoom < GameView.MaxZoom)
                gameView.Zoom += 0.5f;
        }

        void ZoomOut()
        {
            if (gameView.Zoom > 0.0f)
                gameView.Zoom -= 0.5f;
        }

        private void MainWindow_Resize(Vector2D<int> size)
        {
            gameView.Resize(size.X, size.Y);
        }

        private void MainWindow_Render(double delta)
        {
            if (!Initialized)
                return;

            try
            {
                UpdateKeyboardControls(delta);
                gameView?.Render(rightDragActive);
            }
            catch (Exception ex)
            {
                ReportException("Render", ex);
                return;
            }

            SwapBuffers();
        }

        private void MainWindow_Update(double delta)
        {
            if (pendingClick.IsRunning && pendingClick.ElapsedMilliseconds >= DoubleClickTime)
                FlushClick();

            if (!rightDragActive && CursorVisible)
                RefreshNativeCursor();

            if (gameView != null)
            {
                gameView.NetworkDataReceiver = networkDataReceiver;
                gameView.UpdateNetworkEvents();
                gameView.UpdateMusic();
            }
        }

        void UpdateKeyboardControls(double delta)
        {
            if (gameView == null)
                return;

            bool control = keysDown[(int)Key.ControlLeft] || keysDown[(int)Key.ControlRight];
            bool alt = keysDown[(int)Key.AltLeft] || keysDown[(int)Key.AltRight];
            bool shift = keysDown[(int)Key.ShiftLeft] || keysDown[(int)Key.ShiftRight];
            int x = 0, y = 0;
            if (!control && !alt && !shift)
            {
                x = Convert.ToInt32(keysDown[(int)Key.D]) - Convert.ToInt32(keysDown[(int)Key.A]);
                y = Convert.ToInt32(keysDown[(int)Key.S]) - Convert.ToInt32(keysDown[(int)Key.W]);
            }
            if (control || alt)
                tabPress.Reset();

            bool fastForward = tabPress.IsRunning && tabPress.Elapsed >= TabHoldThreshold;
            gameView.UpdateKeyboardControls(x, y, fastForward, delta);
        }

        private float? preMinimizedVolume = null;

        private void MainWindow_StateChanged(WindowState state)
        {
            // Mute audio while minimized
            if (state == WindowState.Minimized)
            {
                var volumeControl = gameView.AudioFactory.GetAudio()?.GetVolumeController();

                preMinimizedVolume = volumeControl?.Volume;
                volumeControl?.SetVolume(0.0f);
            }
            else if (preMinimizedVolume != null)
            {
                var volumeControl = gameView.AudioFactory.GetAudio()?.GetVolumeController();
                
                volumeControl?.SetVolume(preMinimizedVolume.Value);
                preMinimizedVolume = null;
            }
        }

        protected override void OnKeyUp(Key key, KeyModifiers modifiers)
        {
            keysDown[(int)key] = false;
            if (key == Key.Tab)
            {
                bool handleShortcut = tabPress.IsRunning && tabPressHasShortcut &&
                    tabPress.Elapsed < TabHoldThreshold && modifiers == 0;
                tabPress.Reset();
                UpdateKeyboardControls(0);
                if (handleShortcut)
                {
                    try
                    {
                        gameView?.HandleTabShortcut(tabPressReturnsFromMessage);
                    }
                    catch (Exception ex)
                    {
                        ReportException("KeyUp", ex);
                    }
                }
            }

            base.OnKeyUp(key, modifiers);
        }

        protected override void OnKeyDown(Key key, KeyModifiers modifiers)
        {
            try
            {
                bool wasDown = keysDown[(int)key];
                keysDown[(int)key] = true;
                if ((modifiers & (KeyModifiers.Control | KeyModifiers.Alt)) != 0)
                    tabPress.Reset();

                if (key == Key.Tab && !wasDown && (modifiers & (KeyModifiers.Control | KeyModifiers.Alt)) == 0)
                {
                    // Capture the return window now. A tap may be released just after it expires.
                    tabPressReturnsFromMessage = modifiers == 0 && gameView?.CanReturnFromMessageWithTab == true;
                    tabPressHasShortcut = tabPressReturnsFromMessage ||
                        (modifiers == 0 && gameView?.CanUseTabShortcut == true);
                    tabPress.Restart();
                }

                if (key == Key.Tab || key is Key.ControlLeft or Key.ControlRight or Key.AltLeft or Key.AltRight)
                    UpdateKeyboardControls(0);

                if (modifiers.HasFlag(KeyModifiers.Control) && key == Key.F)
                {
                    ToggleFullscreen();
                    return;
                }

                switch (key)
                {
                    case Key.Left:
                        gameView?.NotifySystemKeyPressed(Event.SystemKey.Left, 0);
                        break;
                    case Key.Right:
                        gameView?.NotifySystemKeyPressed(Event.SystemKey.Right, 0);
                        break;
                    case Key.Up:
                        gameView?.NotifySystemKeyPressed(Event.SystemKey.Up, 0);
                        break;
                    case Key.Down:
                        gameView?.NotifySystemKeyPressed(Event.SystemKey.Down, 0);
                        break;
                    case Key.Pause when !wasDown:
                        gameView?.NotifyKeyPressed('p', 0);
                        gameView?.UpdateMusic();
                        break;
                    case Key.PageUp:
                        gameView?.NotifySystemKeyPressed(Event.SystemKey.PageUp, (byte)modifiers);
                        break;
                    case Key.PageDown:
                        gameView?.NotifySystemKeyPressed(Event.SystemKey.PageDown, (byte)modifiers);
                        break;
                    case Key.Escape when !wasDown:
                        gameView?.NotifySystemKeyPressed(Event.SystemKey.Escape, 0);
                        break;
                    case Key.F5:
                        gameView?.NotifySystemKeyPressed(Event.SystemKey.F5, 0);
                        break;
                    case Key.F6:
                        gameView?.NotifySystemKeyPressed(Event.SystemKey.F6, 0);
                        break;
                    case Key.F11:
                        ToggleFullscreen();
                        break;
                    case Key.Enter:
                        gameView?.NotifyKeyPressed(Event.SystemKeys.Return, (byte)modifiers);
                        break;
                    case Key.Backspace:
                        gameView?.NotifyKeyPressed(Event.SystemKeys.Backspace, (byte)modifiers);
                        break;
                    case Key.Delete:
                        gameView?.NotifyKeyPressed(Event.SystemKeys.Delete, (byte)modifiers);
                        break;
                    case Key.Tab:
                        if (modifiers.HasFlag(KeyModifiers.Control))
                            gameView?.HandleTabShortcut(true);
                        break;
                    default:
                        break;
                }
            }
            catch (Exception ex)
            {
                ReportException("KeyDown", ex);
            }

            base.OnKeyDown(key, modifiers);
        }

        protected override void OnKeyChar(char character, KeyModifiers modifiers)
        {
            try
            {
                if (character >= 32 && character < 128)
                    gameView?.NotifyKeyPressed(character, (byte)modifiers);

                switch (character)
                {
                    case '<':
                        if (gameView.CanZoom)
                            ZoomOut();
                        else
                            gameView?.NotifyKeyPressed(character, (byte)modifiers);
                        break;
                    case '>':
                        if (gameView.CanZoom)
                            ZoomIn();
                        else
                            gameView?.NotifyKeyPressed(character, (byte)modifiers);
                        break;
                    case 'ä':
                    case 'Ä':
                    case 'ö':
                    case 'Ö':
                    case 'ü':
                    case 'Ü':
                        gameView?.NotifyKeyPressed(character, (byte)modifiers);
                        break;
                }
            }
            catch (Exception ex)
            {
                ReportException("KeyPress", ex);
            }

            base.OnKeyChar(character, modifiers);
        }

        protected override void OnMouseMovePrecise(Vector2 position, MouseButtons buttons)
        {
            if (gameView == null)
                return;

            try
            {
                pressedMouseButtons = buttons;
                if ((buttons & PrimaryButtons) == PrimaryButtons)
                    CancelClicks();
                if (rightDragActive && !buttons.HasFlag(MouseButtons.Right))
                    CancelRightDrag();

                if (rightDragActive && !buttons.HasFlag(MouseButtons.Left))
                {
                    var previous = lastDragPosition;
                    lastDragPosition = position;
                    if (previous.HasValue)
                    {
                        var scroll = previous.Value - position;
                        rightDragTravel += scroll;
                        if (scroll != Vector2.Zero &&
                            gameView.NotifyDrag(dragOrigin.X, dragOrigin.Y, scroll.X, scroll.Y, Event.Button.Right))
                            scrolled = true;
                    }
                }
            }
            catch (Exception ex)
            {
                ReportException("MouseMove", ex);
            }

            base.OnMouseMovePrecise(position, buttons);
        }

        bool RightGestureMoved => scrolled || Math.Abs(rightDragTravel.X) >= DoubleClickRange ||
            Math.Abs(rightDragTravel.Y) >= DoubleClickRange;

        void CancelRightDrag()
        {
            if (!rightDragActive)
                return;

            rightDragActive = false;
            lastDragPosition = null;
            CursorMode = CursorVisible ? CursorMode.Normal : CursorMode.Hidden;
            gameView?.NotifyStopDrag();
        }

        void MainWindow_FocusChanged(bool focused)
        {
            if (focused)
                return;

            CancelClicks();
            pressedMouseButtons = MouseButtons.None;
            Array.Clear(keysDown);
            tabPress.Reset();
            gameView?.UpdateKeyboardControls(0, 0, false, 0);
        }

        const MouseButtons PrimaryButtons = MouseButtons.Left | MouseButtons.Right;

        void CancelClicks()
        {
            pendingClick.Reset();
            leftOrigin = null;
            CancelRightDrag();
        }

        void FlushClick()
        {
            pendingClick.Reset();
            try
            {
                if (pendingButton == Event.Button.Right)
                    gameView?.NotifySpecialClick(pendingOrigin.X, pendingOrigin.Y);
                else
                    gameView?.NotifyClick(pendingOrigin.X, pendingOrigin.Y, Event.Button.Left, true);
            }
            catch (Exception ex)
            {
                ReportException("MouseClick", ex);
            }
        }

        // Silk reports double-clicks on press, before the gesture is known.
        // Only completed releases participate, so a pan cannot open a menu.
        bool MatchesPending(Vector2D<int> position, Event.Button button) =>
            pendingClick.IsRunning && pendingButton == button &&
            pendingClick.ElapsedMilliseconds < DoubleClickTime &&
            Math.Abs(position.X - pendingOrigin.X) < DoubleClickRange &&
            Math.Abs(position.Y - pendingOrigin.Y) < DoubleClickRange;

        void ReleaseClick(Vector2D<int> origin, Event.Button button)
        {
            if (MatchesPending(origin, button))
            {
                pendingClick.Reset();
                gameView?.NotifyDoubleClick(origin.X, origin.Y, button);
                return;
            }

            if (pendingClick.IsRunning)
                FlushClick();
            pendingButton = button;
            pendingOrigin = origin;
            pendingClick.Restart();
        }

        protected override void OnMouseUp(Vector2D<int> position, MouseButtons button)
        {
            pressedMouseButtons &= ~button;
            try
            {
                if (button == MouseButtons.Right && rightDragActive)
                {
                    bool moved = RightGestureMoved;
                    CancelRightDrag();
                    if (scrolled && UserConfig.Game.Options.HasFlag(Option.ResetCursorAfterScrolling))
                        CursorPosition = new Vector2(Width / 2, Height / 2);
                    scrolled = false;
                    if (!moved)
                        ReleaseClick(dragOrigin, Event.Button.Right);
                }
                else if (button == MouseButtons.Left && leftOrigin is { } origin)
                {
                    leftOrigin = null;
                    gameView?.NotifyClick(origin.X, origin.Y, Event.Button.Left, false);
                    ReleaseClick(origin, Event.Button.Left);
                }
            }
            catch (Exception ex)
            {
                ReportException("MouseUp", ex);
            }
            base.OnMouseUp(position, button);
        }

        protected override void OnMouseDown(Vector2D<int> position, MouseButtons button)
        {
            pressedMouseButtons |= button;
            try
            {
                if ((pressedMouseButtons & PrimaryButtons) == PrimaryButtons)
                    CancelClicks();
                else if (button == MouseButtons.Left || button == MouseButtons.Right)
                {
                    var action = button == MouseButtons.Left ? Event.Button.Left : Event.Button.Right;
                    if (pendingClick.IsRunning && !MatchesPending(position, action))
                        FlushClick();

                    if (button == MouseButtons.Left)
                        leftOrigin = position;
                    else
                    {
                        dragOrigin = position;
                        rightDragTravel = Vector2.Zero;
                        scrolled = false;
                        gameView?.SetCursorPosition(position.X, position.Y);
                        CursorMode mode = SupportsCursorMode(CursorMode.Raw) ? CursorMode.Raw : CursorMode.Disabled;
                        CursorMode = mode;
                        rightDragActive = true;
                        // Raw input excludes the synthetic recenter. In the fallback the first callback rebases.
                        lastDragPosition = mode == CursorMode.Raw ? CursorPosition : null;
                        gameView?.NotifyClick(position.X, position.Y, Event.Button.Right, false);
                    }
                }
            }
            catch (Exception ex)
            {
                ReportException("MouseDown", ex);
            }
            base.OnMouseDown(position, button);
        }

        protected override void OnMouseWheel(Vector2D<int> position, float delta)
        {
            try
            {
                // Lists under the cursor are scrolled, otherwise the map is zoomed.
                int steps = delta > 0 ? 1 : delta < 0 ? -1 : 0;

                if (steps != 0 && gameView?.NotifyWheel(position.X, position.Y, steps) == true)
                {
                    // handled by the gui
                }
                else if (delta < 0)
                    ZoomOut();
                else if (delta > 0)
                    ZoomIn();
            }
            catch (Exception ex)
            {
                ReportException("MouseWheel", ex);
            }

            base.OnMouseWheel(position, delta);
        }

        protected override void OnMouseEnter()
        {
            //Cursor = MouseCursor.Empty;
            // CursorVisible = false;
        }

        protected override void OnMouseLeave()
        {
            //Cursor = MouseCursor.Default;
            // CursorVisible = true;
        }


#region IDisposable

        private bool disposed = false;

        protected virtual void Dispose(bool disposing)
        {
            if (!disposed)
            {
                if (disposing)
                {
                    gameView?.Dispose();

                    // TODO: dispose managed resources
                }

                // TODO: dispose unmanaged resources

                disposed = true;
            }
        }

        void IDisposable.Dispose()
        {
            Dispose(true);
        }

#endregion

    }
}
