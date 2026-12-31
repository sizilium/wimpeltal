using Wimpeltal.Render;
using Wimpeltal.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class ViewportDragTests
    {
        [TestMethod]
        public void SmallDragEventsAtHighZoomAccumulateWithoutDrift()
        {
            float remainderX = 0, remainderY = 0;
            int x = 0, y = 0;
            for (int i = 0; i < 20; ++i)
            {
                var step = Gui.DeltaToGame(new Size(1, -1), 3.0f, ref remainderX, ref remainderY);
                x += step.Width;
                y += step.Height;
            }

            Assert.AreEqual(8, x);
            Assert.AreEqual(-8, y);
        }

        [TestMethod]
        public void PixelPanningStaysContinuousAcrossTileBoundariesAndDirectionChanges()
        {
            var pan = new RenderMap.MapPan();

            Assert.AreEqual((0, 0), pan.Move(7.5, 4.25));
            Assert.AreEqual((7.5, 4.25), (pan.X, pan.Y));
            Assert.AreEqual((1, 1), pan.Move(26, 16));
            Assert.AreEqual((1.5, 0.25), (pan.X, pan.Y));
            Assert.AreEqual((-1, -1), pan.Move(-2, -1));
            Assert.AreEqual((31.5, 19.25), (pan.X, pan.Y));
            Assert.AreEqual((0, 0), pan.Move(0, 0));
            Assert.AreEqual((31.5, 19.25), (pan.X, pan.Y));
        }

        [TestMethod]
        public void PixelAlignmentUsesTheTileOriginAcrossTileBoundaries()
        {
            const double scale = 1.3;
            const double tileWidth = RenderMap.TILE_WIDTH;
            double before = RenderMap.AlignScrollToPixels(0, tileWidth - 0.05, scale);
            double after = tileWidth + RenderMap.AlignScrollToPixels(tileWidth, 0.1, scale);

            Assert.AreEqual(42.0, before * scale, 0.000001);
            Assert.AreEqual(42.0, after * scale, 0.000001);
        }

        [TestMethod]
        public void SecondGestureStartsWithoutTheFirstGesturesRemainder()
        {
            var drag = new Viewport.MapDrag();
            Assert.AreEqual((0, 0), drag.Move(RenderMap.TILE_WIDTH - 1, RenderMap.TILE_HEIGHT - 1));

            drag = default;
            Assert.AreEqual((0, 0), drag.Move(1, 1));
            Assert.AreEqual((1, 1), drag.Move(RenderMap.TILE_WIDTH - 1, RenderMap.TILE_HEIGHT - 1));
            Assert.AreEqual((-1, -1), drag.Move(-RenderMap.TILE_WIDTH, -RenderMap.TILE_HEIGHT));
        }
    }
}

