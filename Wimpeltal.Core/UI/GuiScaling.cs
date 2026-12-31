using System;

namespace Wimpeltal
{
    /// <summary>
    /// Central place for the mapping between GUI space and virtual screen space.
    /// The 640x480 GUI is scaled uniformly to fit and centered.
    /// </summary>
    public readonly struct GuiScaling
    {
        public const int DesignWidth = 640;
        public const int DesignHeight = 480;

        public float Scale { get; }
        public int OffsetX { get; }
        public int OffsetY { get; }
        public int LogicalWidth { get; }
        public int LogicalHeight { get; }

        public GuiScaling(Size virtualScreen, float magnification = 1)
        {
            float width = virtualScreen.Width;
            float height = virtualScreen.Height;
            Scale = Math.Min(width / DesignWidth, height / DesignHeight) * magnification;
            LogicalWidth = Math.Min(DesignWidth, (int)MathF.Round(width / Scale));
            LogicalHeight = Math.Min(DesignHeight, (int)MathF.Round(height / Scale));

            OffsetX = Misc.Round((width - LogicalWidth * Scale) / 2.0f);
            OffsetY = Misc.Round((height - LogicalHeight * Scale) / 2.0f);
        }

        public static GuiScaling For(Size virtualScreen) => new GuiScaling(virtualScreen);

        public Position ToGui(Position position)
        {
            return new Position((int)Math.Floor((position.X - OffsetX) / Scale), (int)Math.Floor((position.Y - OffsetY) / Scale));
        }

        public Size DeltaToGui(Size delta)
        {
            return new Size(Misc.Round(delta.Width / Scale), Misc.Round(delta.Height / Scale));
        }
    }
}
