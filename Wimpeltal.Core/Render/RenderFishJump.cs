using Wimpeltal.Data;
using System;

namespace Wimpeltal.Render
{
    internal interface IFishSplashSource
    {
        Sprite CreateFishSplashFrame(int frame);
    }

    internal sealed class RenderFishJump
    {
        const int RichFishStock = 6;
        internal const int JumpDuration = 8 * GameState.DEFAULT_GAME_SPEED * Global.TICKS_PER_SEC / 5;
        const int JumpWidth = 24;
        const int JumpHeight = 20;
        static readonly double MaxPitch = Math.Atan2(4 * JumpHeight, JumpWidth);
        internal const uint FirstFrameAtlasIndex = 2100;
        internal const int FrameCount = 21;
        internal const int FrameSize = 12;
        internal const uint FirstSplashAtlasIndex = FirstFrameAtlasIndex + FrameCount;
        internal const int SplashFrameCount = 12;
        internal const int SplashWidth = 28;
        internal const int SplashHeight = 17;
        internal const int SplashWaterline = 11;
        internal const int LandingOffsetX = -JumpWidth / 2;
        internal const int SplashDuration = 3 * GameState.DEFAULT_GAME_SPEED * Global.TICKS_PER_SEC / 5;
        // The head touches the water while the tail is still visible for 100 ms.
        internal const int SplashStart = JumpDuration - GameState.DEFAULT_GAME_SPEED * Global.TICKS_PER_SEC / 10;
        const int FrameCenter = FrameSize / 2;

        readonly Position[] frameOffsets = new Position[FrameCount];
        readonly ISprite sprite;
        readonly ISprite splash;
        readonly Position[] splashOffsets;
        readonly Size viewportSize;
        ushort? previousTick;
        uint position = Global.INVALID_MAPPOS;
        int jumpProgress;
        int wait = 3 * Global.TICKS_PER_SEC;

        public RenderFishJump(Size viewportSize, ISpriteFactory spriteFactory, DataSource dataSource)
        {
            this.viewportSize = new Size(viewportSize);

            // The atlas frames reuse the original cargo fish and its palette.
            if (dataSource.GetSpriteInfo(Data.Data.Resource.GameObject, (uint)Resource.Type.Fish) == null)
                return;

            var atlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects);
            for (int i = 0; i < frameOffsets.Length; ++i)
                frameOffsets[i] = atlas.GetOffset(FirstFrameAtlasIndex + (uint)i);

            sprite = spriteFactory.Create(FrameSize, FrameSize, frameOffsets[0].X, frameOffsets[0].Y, false, false);
            if (dataSource is IFishSplashSource)
            {
                splashOffsets = new Position[SplashFrameCount];
                for (int i = 0; i < splashOffsets.Length; ++i)
                    splashOffsets[i] = atlas.GetOffset(FirstSplashAtlasIndex + (uint)i);
                splash = spriteFactory.Create(SplashWidth, SplashHeight, splashOffsets[0].X, splashOffsets[0].Y, false, false);
                splash.BaseLineOffset = SplashWaterline - SplashHeight;
            }
        }

        internal static double Pitch(int frame) => MaxPitch * (1.0 - 2.0 * frame / (FrameCount - 1));

        internal static Sprite CreateFrame(Sprite fish, int frame, double sourceCenterX = 3, double sourceCenterY = 3,
            double rotationToFaceLeft = -Math.PI / 4.0, double scale = 1.0)
        {
            // The original fish points upper left. Rotate its body around the centre
            // of the visible 7-by-7 artwork inside the padded cargo sprite.
            double angle = Pitch(frame) + rotationToFaceLeft;
            double cosine = Math.Cos(angle);
            double sine = Math.Sin(angle);
            var source = fish.GetData();
            var pixels = new byte[FrameSize * FrameSize * 4];

            for (int y = 0; y < FrameSize; ++y)
            {
                for (int x = 0; x < FrameSize; ++x)
                {
                    int dx = x - FrameCenter;
                    int dy = y - FrameCenter;
                    int sourceX = Misc.Round(sourceCenterX + (dx * cosine + dy * sine) / scale);
                    int sourceY = Misc.Round(sourceCenterY + (-dx * sine + dy * cosine) / scale);
                    if ((uint)sourceX >= fish.Width || (uint)sourceY >= fish.Height)
                        continue;

                    int sourceIndex = (sourceY * (int)fish.Width + sourceX) * 4;
                    int destinationIndex = (y * FrameSize + x) * 4;
                    Array.Copy(source, sourceIndex, pixels, destinationIndex, 4);
                }
            }

            return Sprite.CreateFromData(FrameSize, FrameSize, pixels);
        }

        public void Attach(IRenderLayer layer)
        {
            if (sprite != null)
                sprite.Layer = layer;
            if (splash != null)
                splash.Layer = layer;
        }

        // Report the crossing once, in the same update that first draws the splash.
        public uint? Update(Map map, RenderMap renderMap, ushort tick)
        {
            if (sprite == null)
                return null;

            int elapsed = unchecked((ushort)(tick - (previousTick ?? tick)));
            previousTick = tick;
            uint? impact = null;

            if (position == Global.INVALID_MAPPOS)
            {
                wait -= elapsed;
                if (wait > 0)
                    return null;

                position = FindWater(map, renderMap);
                if (position == Global.INVALID_MAPPOS)
                {
                    wait = 2 * Global.TICKS_PER_SEC;
                    return null;
                }

                jumpProgress = 0;
            }
            else
            {
                int lastProgress = jumpProgress;
                jumpProgress += elapsed;
                if (jumpProgress >= (splash == null ? JumpDuration : SplashStart))
                {
                    bool landed = lastProgress < SplashStart;
                    if (splash != null && landed)
                        jumpProgress = SplashStart;
                    int splashFrame = splash == null ? -1 : SplashFrameAt(jumpProgress);
                    if (splashFrame >= 0)
                    {
                        var water = renderMap.CoordinateSpace.TileSpaceToViewSpace(position);
                        splash.TextureAtlasOffset = splashOffsets[splashFrame];
                        splash.X = water.X + LandingOffsetX - SplashWidth / 2;
                        splash.Y = water.Y - SplashWaterline;
                        splash.Visible = true;
                        if (landed) impact = position;
                        if (jumpProgress >= JumpDuration)
                        {
                            sprite.Visible = false;
                            return impact;
                        }
                    }
                    else
                    {
                        sprite.Visible = false;
                        if (splash != null)
                            splash.Visible = false;
                        int delay = map.HasFishHabitat ? JumpDelay(map.GetResourceFish(position)) : 4;
                        wait = System.Random.Shared.Next(delay, delay + 5) * Global.TICKS_PER_SEC;
                        position = Global.INVALID_MAPPOS;
                        return null;
                    }
                }
            }

            double fraction = (double)jumpProgress / JumpDuration;
            int rise = Misc.Round(4 * JumpHeight * fraction * (1 - fraction));
            if (rise <= 0)
            {
                sprite.Visible = false;
                return null;
            }

            var surface = renderMap.CoordinateSpace.TileSpaceToViewSpace(position);
            // Start and finish fully submerged. Only draw the rows above the waterline.
            int height = Math.Min(FrameSize, rise);
            if (sprite.Height != height)
                sprite.Resize(FrameSize, height);

            // The derivative of the parabola gives the fish's head direction.
            double pitch = Math.Atan2(4 * JumpHeight * (1 - 2 * fraction), JumpWidth);
            int frame = Misc.Round((1 - pitch / MaxPitch) * (FrameCount - 1) / 2);
            sprite.TextureAtlasOffset = frameOffsets[frame];
            sprite.X = surface.X - FrameCenter + Misc.Round((0.5 - fraction) * JumpWidth);
            sprite.Y = surface.Y - rise;
            sprite.BaseLineOffset = rise - height;
            sprite.Visible = true;
            return impact;
        }

        internal static int SplashFrameAt(int progress)
        {
            int age = progress - SplashStart;
            return age >= 0 && age < SplashDuration ? age * SplashFrameCount / SplashDuration : -1;
        }

        // Cosmetic only. Never take random values from the simulation.
        internal static int JumpDelay(uint count) => count switch { >= 6 => 2, >= 4 => 5, >= 2 => 10, _ => 16 };
        internal static int JumpWeight(uint count) => (int)(Math.Min(count, 7u) * Math.Min(count, 7u));

        uint FindWater(Map map, RenderMap renderMap)
        {
            double zoom = Math.Max(1.0, renderMap.ZoomFactor);
            int width = Math.Max(1, (int)(viewportSize.Width / zoom));
            int height = Math.Max(1, (int)(viewportSize.Height / zoom));
            int left = (viewportSize.Width - width) / 2;
            int top = (viewportSize.Height - height) / 2;
            for (int attempt = 0; attempt < 24; ++attempt)
            {
                int x = left + System.Random.Shared.Next(width);
                int y = top + System.Random.Shared.Next(height);
                uint candidate = renderMap.PickTile(x, y);
                if (!map.IsInWater(candidate) || map.BridgeDecks.ContainsKey(candidate)) continue;
                uint stock = map.GetResourceFish(candidate);
                if (map.HasFishHabitat ? System.Random.Shared.Next(49) < JumpWeight(stock) : stock >= RichFishStock)
                    return candidate;
            }

            return Global.INVALID_MAPPOS;
        }
    }
}
