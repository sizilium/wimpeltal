/*
 * GameView.cs - Implementation of a game render view
 *
 * Copyright (C) 2018-2019  Robert Schneckenhaus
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

using Wimpeltal.Audio;
using Wimpeltal.Data;
using Wimpeltal.Event;
using Wimpeltal.Network;
using Wimpeltal.Render;
using Wimpeltal.Renderer;
using Silk.NET.OpenGL;
using System;
using System.Collections.Generic;

namespace Wimpeltal
{
    using EventArgs = Event.EventArgs;
    using EventHandler = Event.EventHandler;
    using EventType = Event.Type;
    using Texture = Renderer.Texture;

    public delegate bool FullscreenRequestHandler(bool fullscreen);

    public class GameView : RenderLayerFactory, IRenderView, IAudioInterface, INetworkDataHandler, IDisposable
    {
        // this is for the background map at start
        readonly System.Diagnostics.Stopwatch mapScrollClock = new();
        bool disposed = false;
        readonly Context context;
        Rect virtualScreenDisplay;
        readonly SortedDictionary<Layer, RenderLayer> layers = new SortedDictionary<Layer, RenderLayer>();
        readonly SpriteFactory spriteFactory = null;
        readonly TriangleFactory triangleFactory = null;
        readonly ColoredRectFactory coloredRectFactory = null;
        readonly MinimapTextureFactory minimapTextureFactory = null;
        readonly AudioFactory audioFactory = null;
        readonly UI.Gui gui = null;
        bool fullscreen = false;

        float sizeFactorX = 1.0f;
        float sizeFactorY = 1.0f;
        Position cursorPosition = new Position();

        public event System.EventHandler Closed;
        public event EventHandler Click;
        public event EventHandler DoubleClick;
        public event EventHandler SpecialClick;
        public event EventHandler Drag;
        public event EventHandler KeyPress;
        public event EventHandler SystemKeyPress;
        public event EventHandler StopDrag;
        public event EventHandler Wheel;
        public FullscreenRequestHandler FullscreenRequestHandler { get; set; }
        public INetworkDataReceiver NetworkDataReceiver { get; set; }

        public GameView(DataSource dataSource, Size virtualScreenSize)
        {
            VirtualScreen = new Rect(0, 0, Math.Min(virtualScreenSize.Width, Global.MAX_VIRTUAL_SCREEN_WIDTH), Math.Min(virtualScreenSize.Height, Global.MAX_VIRTUAL_SCREEN_HEIGHT));
            virtualScreenDisplay = new Rect(VirtualScreen);

            context = new Context(VirtualScreen.Size.Width, VirtualScreen.Size.Height);

            if (dataSource == null || !dataSource.IsLoaded)
                throw new WimpeltalException(ErrorSystemType.Data, "Given data source is not useable.");

            DataSource = dataSource;

            // factories
            spriteFactory = new SpriteFactory(VirtualScreen);
            triangleFactory = new TriangleFactory(VirtualScreen);
            coloredRectFactory = new ColoredRectFactory(VirtualScreen);
            minimapTextureFactory = new MinimapTextureFactory();
            audioFactory = new AudioFactory(dataSource);
            var audio = audioFactory.GetAudio();
            UpdateSoundZoomGain();

            if (audio != null)
            {
                var musicPlayer = audio.GetMusicPlayer();
                var soundPlayer = audio.GetSoundPlayer();
                var volumeController = audio.GetVolumeController();

                if (musicPlayer != null)
                    musicPlayer.Enabled = UserConfig.Audio.Music;
                if (soundPlayer != null)
                    soundPlayer.Enabled = UserConfig.Audio.Sound;
                if (volumeController != null)
                    volumeController.SetVolume(UserConfig.Audio.Volume);
            }

            TextureAtlasManager.RegisterFactory(new TextureAtlasBuilderFactory());

            var textureAtlas = TextureAtlasManager.Instance;

            textureAtlas.AddAll(dataSource);

            foreach (Layer layer in Enum.GetValues(typeof(Layer)))
            {
                if (layer == Layer.None)
                    continue;

                // TODO: color keys?

                try
                {
                    var texture = (layer == Layer.Minimap) ? minimapTextureFactory.GetMinimapTexture() :
                        textureAtlas.GetOrCreate(layer).Texture as Texture;

#if DEBUG
                    try
                    {
                        System.Console.WriteLine($"GameView: layer {layer} texture {texture?.Width}x{texture?.Height} glError={Wimpeltal.Renderer.State.Gl.GetError()}");
                    }
                    catch (Exception ex)
                    {
                        System.Console.WriteLine("GameView: glError query failed: " + ex.Message);
                    }
#endif

                    var renderLayer = Create(layer, texture,
                        layer == Layer.Gui, // only the gui supports colored rects
                        null, // no color key for now
                        layer == Layer.GuiFont ? new Render.Color(115, 179, 67, 255) : null); // UI font uses green color overlay

                    if (layer == Layer.Gui || layer == Layer.GuiBuildings || layer == Layer.Minimap)
                    {
                        // the gui needs uniform scaling + centering
                        var guiScaling = GuiScaling.For(VirtualScreen.Size);
                        float scale = guiScaling.Scale;
                        int offsetX = guiScaling.OffsetX;
                        int offsetY = guiScaling.OffsetY;

                        renderLayer.PositionTransformation = (Position position) =>
                        {
                            return new Position(Misc.Round(position.X * scale + offsetX), Misc.Round(position.Y * scale + offsetY));
                        };

                        renderLayer.SizeTransformation = (Size size) =>
                        {
                            // don't scale a dimension of 0
                            int width = (size.Width == 0) ? 0 : Misc.Round(size.Width * scale);
                            int height = (size.Height == 0) ? 0 : Misc.Round(size.Height * scale);

                            return new Size(width, height);
                        };
                    }
                    else if (layer == Layer.GuiFont) // UI Font needs different scaling
                    {
                        // The UI expects 8x8 characters but we may use different sizes.
                        // So we adjust the scale factors accordingly.
                        var guiScaling = GuiScaling.For(VirtualScreen.Size);
                        float scale = guiScaling.Scale;
                        int offsetX = guiScaling.OffsetX;
                        int offsetY = guiScaling.OffsetY;

                        float charScaleX = (8.0f / Global.UIFontCharacterWidth) * scale;
                        float charScaleY = (8.0f / Global.UIFontCharacterHeight) * scale;

                        renderLayer.PositionTransformation = (Position position) =>
                        {
                            return new Position(Misc.Round(position.X * scale + offsetX), Misc.Round(position.Y * scale + offsetY));
                        };

                        renderLayer.SizeTransformation = (Size size) =>
                        {
                            // don't scale a dimension of 0
                            int width = (size.Width == 0) ? 0 : Misc.Round(size.Width * charScaleX);
                            int height = (size.Height == 0) ? 0 : Misc.Round(size.Height * charScaleY);

                            return new Size(width, height);
                        };
                    }

                    renderLayer.Visible = true;

                    AddLayer(renderLayer);
                }
                catch (Exception ex)
                {
                    throw new WimpeltalException(ErrorSystemType.Render, $"Unable to create layer '{layer.ToString()}': {ex.Message}");
                }
            }

#if DEBUG
            try
            {
                System.Console.WriteLine($"GameView: glError after layer creation = {Wimpeltal.Renderer.State.Gl.GetError()}");
            }
            catch (Exception ex)
            {
                System.Console.WriteLine("GameView: glError query failed: " + ex.Message);
            }
#endif

            gui = new UI.Gui(this, this);
        }

        public void Close()
        {
            // Tell the other multiplayer participants that we are gone.
            gui.DisconnectNetwork();

            GameManager.Instance.GetCurrentGame()?.Close();

            Dispose();

            Closed?.Invoke(this, System.EventArgs.Empty);
        }

        public bool CanZoom => gui.CanZoom;
        internal const float MaxZoom = 4.0f;

        void UpdateSoundZoomGain() =>
            audioFactory.SetSoundZoomGain(Wimpeltal.Audio.Audio.GetZoomEffectGain(context.Zoom, MaxZoom));

        public float Zoom
        {
            get => context.Zoom;
            set => SetZoom(gui.Ingame ? value : 0.0f);
        }

        public void SetZoom(float zoom)
        {
            float oldZoom = context.Zoom;
            context.Zoom = zoom;
            if (!Misc.FloatEqual(oldZoom, context.Zoom))
            {
                UpdateSoundZoomGain();
                ZoomChanged?.Invoke(this, System.EventArgs.Empty);
            }
        }

        public void ResetZoom()
        {
            context.Zoom = 0.0f;
            UpdateSoundZoomGain();
        }

        public bool Fullscreen
        {
            get => fullscreen;
            set
            {
                if (fullscreen == value || FullscreenRequestHandler == null)
                    return;

                if (FullscreenRequestHandler(value))
                    fullscreen = value;
            }
        }

        public event System.EventHandler ZoomChanged;

        public DataSource DataSource { get; }

        public Rect VirtualScreen { get; }

        public ISpriteFactory SpriteFactory => spriteFactory;

        public ITriangleFactory TriangleFactory => triangleFactory;

        public IColoredRectFactory ColoredRectFactory => coloredRectFactory;

        public IMinimapTextureFactory MinimapTextureFactory => minimapTextureFactory;

        public IAudioFactory AudioFactory => audioFactory;

        public void Resize(int width, int height)
        {
            float ratio = (float)width / height;
            float virtualRatio = (float)VirtualScreen.Size.Width / VirtualScreen.Size.Height;

            if (Misc.FloatEqual(ratio, virtualRatio))
            {
                virtualScreenDisplay = new Rect(0, 0, width, height);
            }
            else if (ratio < virtualRatio)
            {
                int displayHeight = Misc.Round(width / virtualRatio);
                virtualScreenDisplay = new Rect(0, (height - displayHeight) / 2, width, displayHeight);
            }
            else
            {
                int displayWidth = Misc.Round(height * virtualRatio);
                virtualScreenDisplay = new Rect((width - displayWidth) / 2, 0, displayWidth, height);
            }

            sizeFactorX = (float)VirtualScreen.Size.Width / virtualScreenDisplay.Size.Width;
            sizeFactorY = (float)VirtualScreen.Size.Height / virtualScreenDisplay.Size.Height;
            State.Gl.Viewport(virtualScreenDisplay.Position.X, virtualScreenDisplay.Position.Y,
                (uint)virtualScreenDisplay.Size.Width, (uint)virtualScreenDisplay.Size.Height);
        }

        public void AddLayer(IRenderLayer layer)
        {
            if (!(layer is RenderLayer))
                throw new InvalidCastException("The given layer is not valid for this renderer.");

            layers.Add(layer.Layer, layer as RenderLayer);
        }

        public IRenderLayer GetLayer(Layer layer)
        {
            return layers[layer];
        }

        public void ShowLayer(Layer layer, bool show)
        {
            layers[layer].Visible = show;
        }

        public void Render() => Render(false);

        internal void Render(bool showDragCursor)
        {
            if (disposed)
                return;

            State.Gl.Clear((uint)ClearBufferMask.ColorBufferBit | (uint)ClearBufferMask.DepthBufferBit);

            if (gui.Ingame)
            {
                mapScrollClock.Reset();
            }
            else if (!mapScrollClock.IsRunning)
            {
                mapScrollClock.Start();
            }
            else if (mapScrollClock.Elapsed.TotalSeconds >= 5)
            {
                GameManager.Instance.GetCurrentGame()?.ScrollMapRandomly();
                mapScrollClock.Restart();
            }

            if (layers[Layer.Gui].Visible)
            {
                // TODO gui.Draw draws/prepares everything at the moment
                // TODO separate rendering from game logic/update
                gui.Draw(); // this will prepare gui components for rendering
                gui.DrawCursor(cursorPosition.X, cursorPosition.Y, showDragCursor);
            }

            double zoomFactor = 1.0f + Zoom * 0.5f;
            var gameSize = VirtualScreen.Size;
            var displaySize = virtualScreenDisplay.Size;
            var (scrollX, scrollY) = gui.GetPixelAlignedMapScroll(
                zoomFactor * displaySize.Width / gameSize.Width,
                zoomFactor * displaySize.Height / gameSize.Height);
            bool translated = scrollX != 0 || scrollY != 0;
            if (translated)
            {
                // GUI layers use their own unzoomed matrix.
                var translation = Matrix4.CreateTranslationMatrix(-(float)scrollX, -(float)scrollY);
                State.PushModelViewMatrix(State.CurrentModelViewMatrix * translation);
            }

            try
            {
                foreach (var layer in layers.Values)
                {
                    int clipBottom = gui.BuildMarkerClipBottom;
                    if (layer.Layer != Layer.Builds || clipBottom >= VirtualScreen.Size.Height)
                    {
                        layer.Render();
                        continue;
                    }

                    int trimmed = (int)Math.Ceiling((VirtualScreen.Size.Height - clipBottom) *
                        (double)virtualScreenDisplay.Size.Height / VirtualScreen.Size.Height);
                    State.Gl.Enable(EnableCap.ScissorTest);
                    try
                    {
                        State.Gl.Scissor(virtualScreenDisplay.Position.X, virtualScreenDisplay.Position.Y + trimmed,
                            (uint)virtualScreenDisplay.Size.Width, (uint)(virtualScreenDisplay.Size.Height - trimmed));
                        layer.Render();
                    }
                    finally
                    {
                        State.Gl.Disable(EnableCap.ScissorTest);
                    }
                }
            }
            finally
            {
                if (translated)
                    State.PopModelViewMatrix();
            }
        }

        public void SetCursorPosition(int x, int y)
        {
            cursorPosition = ScreenToView(new Position(x, y));
        }

        public Position ScreenToView(Position position)
        {
            position.X = Math.Min(virtualScreenDisplay.Right, Math.Max(virtualScreenDisplay.Left, position.X));
            position.Y = Math.Min(virtualScreenDisplay.Bottom, Math.Max(virtualScreenDisplay.Top, position.Y));

            int relX = position.X - virtualScreenDisplay.Left;
            int relY = position.Y - virtualScreenDisplay.Top;
            return new Position(Misc.Round(sizeFactorX * relX), Misc.Round(sizeFactorY * relY));
        }

        public Size ScreenToView(Size size)
        {
            return new Size(Misc.Round(sizeFactorX * size.Width), Misc.Round(sizeFactorY * size.Height));
        }

        public Rect ScreenToView(Rect rect)
        {
            var clippedRect = new Rect(rect);

            clippedRect.Clip(virtualScreenDisplay);

            if (clippedRect.Empty)
                return null;

            var position = ScreenToView(clippedRect.Position);
            var size = ScreenToView(clippedRect.Size);

            return new Rect(position, size);
        }

        bool RunHandler(EventHandler handler, EventArgs args)
        {
            bool? handlerResult = handler?.Invoke(this, args);

            if (handlerResult.HasValue)
                args.Done = handlerResult.Value;

            return args.Done;
        }

        public bool NotifyClick(int x, int y, Button button, bool delayed)
        {
            // transform from screen to view
            var position = ScreenToView(new Position(x, y));

            if (position == null)
                return false;

            return RunHandler(Click, new EventArgs(delayed ? EventType.DelayedClick : EventType.Click, position.X, position.Y, 0, 0, button));
        }

        public bool NotifyDoubleClick(int x, int y, Button button)
        {
            // transform from screen to view
            var position = ScreenToView(new Position(x, y));

            if (position == null)
                return false;

            return RunHandler(DoubleClick, new EventArgs(EventType.DoubleClick, position.X, position.Y, 0, 0, button));
        }

        // Returns true if the wheel was used by the gui (e.g. to scroll a list).
        public bool NotifyWheel(int x, int y, int steps)
        {
            // transform from screen to view
            var position = ScreenToView(new Position(x, y));

            if (position == null)
                return false;

            return RunHandler(Wheel, new EventArgs(EventType.Wheel, position.X, position.Y, 0, steps, Button.None));
        }

        public bool NotifySpecialClick(int x, int y)
        {
            // transform from screen to view
            var position = ScreenToView(new Position(x, y));

            if (position == null)
                return false;

            // The special click is mapped to a double click with left mouse button
            return RunHandler(SpecialClick, new EventArgs(EventType.SpecialClick, position.X, position.Y, 0, 0, Button.Left));
        }

        float dragViewRemainderX;
        float dragViewRemainderY;

        public bool NotifyDrag(int x, int y, float dx, float dy, Button button)
        {
            var position = ScreenToView(new Position(x, y));
            dragViewRemainderX += dx * sizeFactorX;
            dragViewRemainderY += dy * sizeFactorY;
            int width = Misc.Round(dragViewRemainderX);
            int height = Misc.Round(dragViewRemainderY);
            dragViewRemainderX -= width;
            dragViewRemainderY -= height;
            if (width == 0 && height == 0)
                return false;
            return RunHandler(Drag, new EventArgs(EventType.Drag, position.X, position.Y, width, height, button));
        }

        public bool NotifyStopDrag()
        {
            dragViewRemainderX = dragViewRemainderY = 0;
            return RunHandler(StopDrag, new EventArgs(EventType.StopDrag, 0, 0, 0, 0));
        }

        public bool NotifyKeyPressed(char key, byte modifier)
        {
            return RunHandler(KeyPress, new EventArgs(EventType.KeyPressed, 0, 0, (byte)key, modifier));
        }

        public bool NotifySystemKeyPressed(SystemKey key, byte modifier)
        {
            return RunHandler(SystemKeyPress, new EventArgs(EventType.SystemKeyPressed, 0, 0, (int)key, modifier));
        }

        public void Dispose()
        {
            Dispose(true);
        }

        void Dispose(bool disposing)
        {
            if (!disposed)
            {
                if (disposing)
                {
                    // Remove the viewer from the game manager so it no longer
                    // receives game events for this (now disposed) render view.
                    gui.DestroyViewer();

                    foreach (var layer in layers.Values)
                        layer?.Dispose();

                    layers.Clear();

                    audioFactory?.Dispose();

                    disposed = true;
                }
            }
        }

        internal bool CanUseTabShortcut => gui.CanUseTabShortcut;
        internal bool CanReturnFromMessageWithTab => gui.CanReturnFromMessageWithTab;

        internal void HandleTabShortcut(bool returnFromMessage) => gui.HandleTabShortcut(returnFromMessage);

        internal void UpdateKeyboardControls(int x, int y, bool fastForward, double delta)
        {
            gui.UpdateKeyboardControls(x, y, fastForward, delta);
            audioFactory?.SetFastForward(gui.IsFastForwarding);
        }

        internal void UpdateMusic()
        {
            audioFactory?.UpdateMusic(gui.IsGamePaused);
            audioFactory?.SetFastForward(gui.IsFastForwarding);
        }

        public void UpdateNetworkEvents()
        {
            gui.NetworkDataReceiver = NetworkDataReceiver;
            gui.UpdateNetworkEvents();
        }

        public void DisconnectNetwork()
        {
            gui.DisconnectNetwork();
        }
    }
}
