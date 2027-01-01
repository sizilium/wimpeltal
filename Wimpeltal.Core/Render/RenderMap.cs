/*
 * RenderMap.cs - Handles map rendering
 *
 * Copyright (C) 2018  Robert Schneckenhaus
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

using Wimpeltal.Data;
using System.Collections.Generic;

/*
 * The texture atlas for map tile graphics contains 155 sprites.
 * - 33 tile graphics
 * - 61 masks for up triangles
 * - 61 masks for down triangles
 */

namespace Wimpeltal.Render
{
    using Data = Data.Data;
    using MapPos = System.UInt32;

    /// <summary>
    /// The tiles whose people, buildings and flags can reach into the picture. The
    /// margins cover the tallest building on the highest ground and leave walkers
    /// several strides to settle into their lane before they are seen.
    /// The terrain area is the largest picture at any zoom, so only scrolling changes it.
    /// </summary>
    internal sealed class DrawArea
    {
        const int MarginTop = 6;
        const int MarginBottom = 14;
        const int MarginX = 6;
        bool[] tiles;
        readonly System.Collections.Generic.List<MapPos> marked = new();

        // Without a camera everything counts as visible.
        public bool Contains(MapPos position) => tiles == null || tiles[position];

        public void Clear()
        {
            tiles = null;
            marked.Clear();
        }

        public void Update(Map map, RenderMap renderMap)
        {
            if (tiles?.Length != (int)map.TileCount)
            {
                tiles = new bool[map.TileCount];
                marked.Clear();
            }
            foreach (var position in marked)
                tiles[position] = false;
            marked.Clear();

            int columns = (int)renderMap.NumVisibleColumns + MarginX;
            int rows = (int)renderMap.NumVisibleRows + MarginBottom;
            for (int r = -MarginTop; r < rows; ++r)
            {
                int row = (int)renderMap.ScrollY + r;
                // The same as RenderMap.GetMapOffset: the first column moves right every second row.
                int first = (int)renderMap.ScrollX + (row >> 1);
                for (int c = -MarginX; c < columns; ++c)
                {
                    var position = map.WrappedPosition(first + c, row);
                    if (tiles[position]) continue;
                    tiles[position] = true;
                    marked.Add(position);
                }
            }
        }
    }

    internal partial class RenderMap
    {
        internal const int TILE_WIDTH = 32;
        internal const int TILE_HEIGHT = 20;
        internal const int TILE_RENDER_MAX_HEIGHT = 41; // the heighest mask is 41 pixels height
        const int MAX_HEIGHT_OFFSET = 4 * 31; // 31 is the max height of a tile (this value is in negative y-direction)
        const int MAX_HEIGHT_OFFSET_ROWS = (MAX_HEIGHT_OFFSET + TILE_HEIGHT - 1) / TILE_HEIGHT;
        const int MAX_OVERLAP_Y = MAX_HEIGHT_OFFSET; // the last tile may have a negative offset of this
        const int ADDITIONAL_Y_TILES = MAX_HEIGHT_OFFSET_ROWS + 1;
        const int ADDITIONAL_X_TILES = 2;
        const uint WaveMaskFull = 16u;
        const uint WaveMaskUp = 17u;
        const uint WaveMaskDown = 18u;

        static readonly int[] TileMaskUp = new int[81]
        {
            0,  1,  3,  6,  7, -1, -1, -1, -1,
            0,  1,  2,  5,  6,  7, -1, -1, -1,
            0,  1,  2,  3,  5,  6,  7, -1, -1,
            0,  1,  2,  3,  4,  5,  6,  7, -1,
            0,  1,  2,  3,  4,  4,  5,  6,  7,
            -1,  0,  1,  2,  3,  4,  5,  6,  7,
            -1, -1,  0,  1,  2,  4,  5,  6,  7,
            -1, -1, -1,  0,  1,  2,  5,  6,  7,
            -1, -1, -1, -1,  0,  1,  4,  6,  7
        };

        static readonly int[] TileMaskDown = new int[81]
        {
            0,  0,  0,  0,  0, -1, -1, -1, -1,
            1,  1,  1,  1,  1,  0, -1, -1, -1,
            3,  2,  2,  2,  2,  1,  0, -1, -1,
            6,  5,  3,  3,  3,  2,  1,  0, -1,
            7,  6,  5,  4,  4,  3,  2,  1,  0,
            -1,  7,  6,  5,  4,  4,  4,  2,  1,
            -1, -1,  7,  6,  5,  5,  5,  5,  4,
            -1, -1, -1,  7,  6,  6,  6,  6,  6,
            -1, -1, -1, -1,  7,  7,  7,  7,  7
        };

        static readonly uint[] TileSprites = new uint[]
        {
            32, 32, 32, 32, 32, 32, 32, 32,
            32, 32, 32, 32, 32, 32, 32, 32,
            32, 32, 32, 32, 32, 32, 32, 32,
            32, 32, 32, 32, 32, 32, 32, 32,
            0, 1, 2, 3, 4, 5, 6, 7,
            0, 1, 2, 3, 4, 5, 6, 7,
            0, 1, 2, 3, 4, 5, 6, 7,
            0, 1, 2, 3, 4, 5, 6, 7,
            24, 25, 26, 27, 28, 29, 30, 31,
            24, 25, 26, 27, 28, 29, 30, 31,
            24, 25, 26, 27, 28, 29, 30, 31,
            8, 9, 10, 11, 12, 13, 14, 15,
            8, 9, 10, 11, 12, 13, 14, 15,
            8, 9, 10, 11, 12, 13, 14, 15,
            16, 17, 18, 19, 20, 21, 22, 23,
            16, 17, 18, 19, 20, 21, 22, 23
        };

        // we put the masks in the same texture atlas as the tiles
        // up masks start after tiles at index 33. there are 61 valid up masks.
        static readonly int[] MaskUpSprites = new int[81]
        {
            33, 34, 35, 36, 37, -1, -1, -1, -1,
            38, 39, 40, 41, 42, 43, -1, -1, -1,
            44, 45, 46, 47, 48, 49, 50, -1, -1,
            51, 52, 53, 54, 55, 56, 57, 58, -1,
            59, 60, 61, 62, 63, 64, 65, 66, 67,
            -1, 68, 69, 70, 71, 72, 73, 74, 75,
            -1, -1, 76, 77, 78, 79, 80, 81, 82,
            -1, -1, -1, 83, 84, 85, 86, 87, 88,
            -1, -1, -1, -1, 89, 90, 91, 92, 93
        };

        // down masks start after up masks at index 33 + 61. there are 61 valid down masks.
        static readonly int[] MaskDownSprites = new int[81]
        {
             94,  95,  96,  97,  98,  -1,  -1,  -1,  -1,
             99, 100, 101, 102, 103, 104,  -1,  -1,  -1,
            105, 106, 107, 108, 109, 110, 111,  -1,  -1,
            112, 113, 114, 115, 116, 117, 118, 119,  -1,
            120, 121, 122, 123, 124, 125, 126, 127, 128,
             -1, 129, 130, 131, 132, 133, 134, 135, 136,
             -1,  -1, 137, 138, 139, 140, 141, 142, 143,
             -1,  -1,  -1, 144, 145, 146, 147, 148, 149,
             -1,  -1,  -1,  -1, 150, 151, 152, 153, 154
        };

        readonly Dictionary<uint, Position> maskOffsets = new Dictionary<MapPos, Position>(81 + 81);
        readonly Size viewportSize;
        readonly uint numColumns = 0;
        readonly uint numRows = 0;
        // The view scrolls over an endless plane. After this many columns and
        // rows it shows the same tiles again, and the same place in the ground
        // pattern, which repeats every 32 columns and 64 rows.
        readonly int scrollColumns, scrollRows;
        Map map = null;
        ITextureAtlas textureAtlasTiles = null;
        ITextureAtlas textureAtlasWaves = null;
        readonly List<ITriangle> triangles = null;
        readonly TerrainLighting lighting;
        readonly List<IMaskedSprite> waves = null;

        readonly RenderFishJump fishJump;
        MapPan pan;

        public (double X, double Y) ScrollRemainder => (pan.X, pan.Y);

        public (double X, double Y) GetPixelAlignedScroll(double scaleX, double scaleY) =>
            (AlignScrollToPixels(ScrollX * TILE_WIDTH, pan.X, scaleX),
             AlignScrollToPixels(ScrollY * TILE_HEIGHT, pan.Y, scaleY));

        internal static double AlignScrollToPixels(double tileOrigin, double remainder, double displayScale)
        {
            // Round the total displacement so entering a new tile preserves the screen pixel grid.
            double originInPixels = tileOrigin * displayScale;
            return (System.Math.Round(originInPixels + remainder * displayScale) - originInPixels) / displayScale;
        }

        public uint ScrollX { get; private set; } = 0;
        public uint ScrollY { get; private set; } = 0;
        public uint NumVisibleColumns => numColumns + ADDITIONAL_X_TILES;
        public uint NumVisibleRows => numRows + ADDITIONAL_Y_TILES;
        public float ZoomFactor { get; set; } = 1.0f;
        public CoordinateSpace CoordinateSpace { get; } = null;
        internal IReadOnlyList<Position> RepeatOffsets { get; }

        public RenderMap(Size viewportSize, Map map,
            ITriangleFactory triangleFactory, ISpriteFactory spriteFactory,
            ITextureAtlas textureAtlasTiles, ITextureAtlas textureAtlasWaves,
            DataSource dataSource)
        {
            CoordinateSpace = new CoordinateSpace(map, this);
            RepeatOffsets = CoordinateSpace.GetMapRepeatOffsets(viewportSize);

            scrollColumns = CommonMultiple((int)map.Columns, 32);
            scrollRows = CommonMultiple(CommonMultiple((int)map.Rows, 2 * (int)map.Columns), 64);

            ScrollX = 0;
            ScrollY = 0;
            this.viewportSize = new Size(viewportSize);
            numColumns = (uint)(viewportSize.Width / TILE_WIDTH);
            numRows = (uint)(viewportSize.Height / TILE_HEIGHT);
            this.map = map;
            this.textureAtlasTiles = textureAtlasTiles;
            this.textureAtlasWaves = textureAtlasWaves;
            fishJump = new RenderFishJump(viewportSize, spriteFactory, dataSource);

            // store map sprite offsets
            for (uint i = 0; i < 81; ++i)
            {
                var spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapMaskUp, i);

                if (spriteInfo != null)
                    maskOffsets.Add(i, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));

                spriteInfo = dataSource.GetSpriteInfo(Data.Resource.MapMaskDown, i);

                if (spriteInfo != null)
                    maskOffsets.Add(81u + i, new Position(spriteInfo.OffsetX, spriteInfo.OffsetY));
            }

            uint numTriangles = (numColumns + ADDITIONAL_X_TILES) * (numRows + ADDITIONAL_Y_TILES) * 2u;

            triangles = new List<ITriangle>((int)numTriangles);
            waves = new List<IMaskedSprite>((int)numTriangles / 2);

            for (uint column = 0; column < numColumns + ADDITIONAL_X_TILES; ++column)
            {
                for (int i = 0; i < 2; ++i) // up and down row
                {
                    for (uint row = 0; row < numRows + ADDITIONAL_Y_TILES; ++row)
                    {
                        // the triangles are created with the max mask height of 41.
                        // also see comments in TextureAtlasManager.AddAll for further details.

                        var triangle = triangleFactory.Create(TILE_WIDTH, TILE_RENDER_MAX_HEIGHT, 0, 0);

                        triangle.X = (int)(column * TILE_WIDTH) - TILE_WIDTH / 2 + i * TILE_WIDTH / 2;
                        triangle.Y = (int)(row * TILE_HEIGHT);
                        triangle.Visible = true;

                        triangles.Add(triangle);
                    }
                }
            }

            for (uint column = 0; column < numColumns + ADDITIONAL_X_TILES; ++column)
            {
                for (uint row = 0; row < numRows + ADDITIONAL_Y_TILES; ++row)
                {
                    var wave = spriteFactory.Create(48, 19, 0, 0, true, false) as IMaskedSprite;

                    wave.X = (int)(column * TILE_WIDTH) - TILE_WIDTH / 2;
                    wave.Y = (int)(row * TILE_HEIGHT);
                    wave.Visible = false;

                    waves.Add(wave);
                }
            }

            if (triangles[0] is ILitTriangle) lighting = new TerrainLighting(map);
            UpdatePosition();
        }

        void UpdateWave(MapPos position, int index, int tick, int x, int y)
        {
            int sprite = ((int)(position ^ 5) + (tick >> 3)) & 0xf;

            // The open sea has a swell of its own, see sea.js.
            if (map.IsSalt(position))
            {
                waves[index].Visible = false;
            }
            else if (map.TypeUp(position) <= Map.Terrain.Water3 && map.TypeDown(position) <= Map.Terrain.Water3)
            {
                waves[index].X = x;
                waves[index].Y = y;
                waves[index].TextureAtlasOffset = textureAtlasWaves.OffsetFor(waves[index].TextureAtlasOffset, (uint)sprite);
                waves[index].MaskTextureAtlasOffset = textureAtlasWaves.GetOffset(WaveMaskFull);
                waves[index].Visible = true;
            }
            else if (map.TypeDown(position) <= Map.Terrain.Water3)
            {
                waves[index].X = x + maskOffsets[81 + 40].X + TILE_WIDTH / 2;
                waves[index].Y = y + maskOffsets[81 + 40].Y + TILE_HEIGHT;
                waves[index].TextureAtlasOffset = textureAtlasWaves.OffsetFor(waves[index].TextureAtlasOffset, (uint)sprite);
                waves[index].MaskTextureAtlasOffset = textureAtlasWaves.GetOffset(WaveMaskDown);
                waves[index].Visible = true;
            }
            else if (map.TypeUp(position) <= Map.Terrain.Water3)
            {
                waves[index].X = x + maskOffsets[40].X;
                waves[index].Y = y + maskOffsets[40].Y;
                waves[index].TextureAtlasOffset = textureAtlasWaves.OffsetFor(waves[index].TextureAtlasOffset, (uint)sprite);
                waves[index].MaskTextureAtlasOffset = textureAtlasWaves.GetOffset(WaveMaskUp);
                waves[index].Visible = true;
            }
            else
            {
                waves[index].Visible = false;
            }
        }

        void UpdateEvenWaveColumn(MapPos position, ref int index, int tick, int x, int y)
        {
            position = map.MoveDown(position);

            for (int i = 0; i < (numRows + ADDITIONAL_Y_TILES) / 2; ++i)
            {
                UpdateWave(map.MoveUp(position), index++, tick, x, y);

                y += TILE_HEIGHT;

                position = map.MoveDownRight(position);

                UpdateWave(map.MoveUpLeft(position), index++, tick, x - TILE_WIDTH / 2, y);

                y += TILE_HEIGHT;

                position = map.MoveDown(position);
            }

            if ((numRows + ADDITIONAL_Y_TILES) % 2 == 1)
            {
                UpdateWave(map.MoveUp(position), index++, tick, x, y);
            }
        }

        void UpdateOddWaveColumn(MapPos position, ref int index, int tick, int x, int y)
        {
            position = map.MoveDownRight(position);

            for (int i = 0; i < (numRows + ADDITIONAL_Y_TILES) / 2; ++i)
            {
                UpdateWave(map.MoveUpLeft(position), index++, tick, x - TILE_WIDTH / 2, y);

                y += TILE_HEIGHT;

                position = map.MoveDown(position);

                UpdateWave(map.MoveUp(position), index++, tick, x, y);

                y += TILE_HEIGHT;

                position = map.MoveDownRight(position);
            }

            if ((numRows + ADDITIONAL_Y_TILES) % 2 == 1)
            {
                UpdateWave(map.MoveUpLeft(position), index++, tick, x - TILE_WIDTH / 2, y);
            }
        }

        public MapPos? UpdateWaves(int tick)
        {
            bool odd = ScrollY % 2 == 1;
            int index = 0;
            var position = GetMapOffset();
            int x = -TILE_WIDTH / 2;

            for (uint c = 0; c < numColumns + ADDITIONAL_X_TILES; ++c)
            {
                if (odd)
                    UpdateOddWaveColumn(position, ref index, tick, x, 0);
                else
                    UpdateEvenWaveColumn(position, ref index, tick, x, 0);

                position = map.MoveRight(position);
                x += TILE_WIDTH;
            }

            return fishJump.Update(map, this, (ushort)tick);
        }

        public void AttachToRenderLayer(IRenderLayer renderLayerTiles, IRenderLayer renderLayerWaves, IRenderLayer renderLayerObjects)
        {
            foreach (var triangle in triangles)
                triangle.Layer = renderLayerTiles;

            foreach (var wave in waves)
                wave.Layer = renderLayerWaves;

            fishJump.Attach(renderLayerObjects);
        }

        public void DetachFromRenderLayer()
        {
            foreach (var triangle in triangles)
                triangle.Layer = null;

            foreach (var wave in waves)
                wave.Layer = null;

            fishJump.Attach(null);
        }

        internal struct MapPan
        {
            public double X { get; private set; }
            public double Y { get; private set; }

            public (int Columns, int Rows) Move(double dx, double dy)
            {
                double x = X + dx;
                double y = Y + dy;
                // Keep the remainder nonnegative so the camera only needs extra terrain to the right and below.
                int columns = (int)System.Math.Floor(x / TILE_WIDTH);
                int rows = (int)System.Math.Floor(y / TILE_HEIGHT);
                X = x - columns * TILE_WIDTH;
                Y = y - rows * TILE_HEIGHT;
                return (columns, rows);
            }
        }

        public bool ScrollByPixels(double dx, double dy)
        {
            if (map.Island) return MoveCamera(dx, dy);
            var (columns, rows) = pan.Move(dx, dy);
            if (columns == 0 && rows == 0)
                return false;

            Scroll(columns, rows);
            return true;
        }

        public MapPos PickTile(int x, int y) =>
            CoordinateSpace.ViewSpaceToTileSpace(Misc.Round(x + pan.X), Misc.Round(y + pan.Y));

        public void Scroll(int x, int y)
        {
            if (map.Island) MoveCamera(x * TILE_WIDTH, y * TILE_HEIGHT);
            else SetScrollPosition((int)ScrollX + x, (int)ScrollY + y);
        }

        public void ScrollTo(uint x, uint y)
        {
            pan = default;
            SetScrollPosition((int)x, (int)y);
            if (map.Island) MoveCamera(0, 0);
        }

        static int CommonMultiple(int a, int b)
        {
            int multiple = a;
            while (multiple % b != 0) multiple += a;
            return multiple;
        }

        static uint Wrap(int value, int count)
        {
            value %= count;
            return (uint)(value < 0 ? value + count : value);
        }

        void SetScrollPosition(int x, int y)
        {
            uint column = Wrap(x, scrollColumns), row = Wrap(y, scrollRows);
            if (ScrollX == column && ScrollY == row)
                return;

            ScrollX = column;
            ScrollY = row;

            UpdatePosition();
        }

        public void ScrollToMapPosition(MapPos position)
        {
            pan = default;
            ScrollY = map.PositionRow(position);
            ScrollX = Wrap((int)map.PositionColumn(position) - (int)ScrollY / 2, scrollColumns);

            UpdatePosition();
        }

        public void CenterMapPosition(MapPos position)
        {
            int columns = (int)numColumns / 2;
            int rows = (int)numRows / 2;

            ScrollToMapPosition(map.PositionAdd(position, -columns - rows / 2, -rows));
            if (map.Island) MoveCamera(0, 0);
        }

        uint LightTile(int index, uint sprite, uint apex, uint left, int apexY, int leftY, int rightY, bool up)
        {
            if (lighting == null) return sprite;
            var triangle = (ILitTriangle)triangles[index];
            if (sprite == 32) // A reused land triangle may now cover water.
            {
                triangle.SetWater();
                return sprite;
            }
            var (corners, edges) = up
                ? lighting.Surfaces(apex, left, map.TypeUp(apex), map.TypeDown(map.MoveLeft(apex)), map.TypeDown(apex), map.TypeDown(left))
                : lighting.Surfaces(apex, left, map.TypeDown(left), map.TypeUp(left), map.TypeUp(map.MoveRight(left)), map.TypeUp(map.MoveUp(left)));
            triangle.SetLand(lighting.Plane(apex, left, apexY, leftY, rightY), corners, edges,
                apexY + 64 * (apexY + leftY) + 4096 * (apexY + rightY));
            return (sprite & ~7u) + 4; // Neutral material, lit by the shader.
        }

        void UpdateTriangleUp(int index, int yOffset, int height, int left, int right, MapPos position)
        {
            if (((left - height) < -4) || ((left - height) > 4))
            {
                throw new WimpeltalException(ErrorSystemType.Render, "Failed to draw triangle up (1).");
            }
            if (((right - height) < -4) || ((right - height) > 4))
            {
                throw new WimpeltalException(ErrorSystemType.Render, "Failed to draw triangle up (2).");
            }

            int mask = 4 + height - left + 9 * (4 + height - right);

            if (TileMaskUp[mask] < 0)
            {
                throw new WimpeltalException(ErrorSystemType.Render, "Failed to draw triangle up (3).");
            }

            var apex = map.MoveUp(position);
            var terrain = map.TypeUp(apex);
            int spriteIndex = (int)terrain * 8 + TileMaskUp[mask];
            uint sprite = TileSprites[spriteIndex];

            triangles[index].Y = yOffset + maskOffsets[(uint)mask].Y;
            sprite = LightTile(index, sprite, apex, position, yOffset - triangles[index].Y,
                TILE_HEIGHT + 4 * (height - left), TILE_HEIGHT + 4 * (height - right), true);
            triangles[index].TextureAtlasOffset = textureAtlasTiles.OffsetFor(triangles[index].TextureAtlasOffset, sprite);
            triangles[index].MaskTextureAtlasOffset = textureAtlasTiles.GetOffset((uint)MaskUpSprites[mask]);
        }

        void UpdateTriangleDown(int index, int yOffset, int height, int left, int right, MapPos position)
        {
            if (((left - height) < -4) || ((left - height) > 4))
            {
                throw new WimpeltalException(ErrorSystemType.Render, "Failed to draw triangle down (1).");
            }
            if (((right - height) < -4) || ((right - height) > 4))
            {
                throw new WimpeltalException(ErrorSystemType.Render, "Failed to draw triangle down (2).");
            }

            int mask = 4 + left - height + 9 * (4 + right - height);

            if (TileMaskDown[mask] < 0)
            {
                throw new WimpeltalException(ErrorSystemType.Render, "Failed to draw triangle down (3).");
            }

            var leftPoint = map.MoveUpLeft(position);
            var terrain = map.TypeDown(leftPoint);
            int spriteIndex = (int)terrain * 8 + TileMaskDown[mask];
            uint sprite = TileSprites[spriteIndex];

            triangles[index].Y = yOffset + TILE_HEIGHT + maskOffsets[81u + (uint)mask].Y;
            sprite = LightTile(index, sprite, position, leftPoint, yOffset + TILE_HEIGHT - triangles[index].Y,
                -TILE_HEIGHT + 4 * (height - left), -TILE_HEIGHT + 4 * (height - right), false);
            triangles[index].TextureAtlasOffset = textureAtlasTiles.OffsetFor(triangles[index].TextureAtlasOffset, sprite);
            triangles[index].MaskTextureAtlasOffset = textureAtlasTiles.GetOffset((uint)MaskDownSprites[mask]);
        }

        void UpdateUpTileColumn(MapPos position, ref int index, int yOffset)
        {
            int height = (int)map.GetHeight(position);

            position = map.MoveDown(position);

            int left = (int)map.GetHeight(position);
            int right = (int)map.GetHeight(map.MoveRight(position));

            for (int i = 0; i < (numRows + ADDITIONAL_Y_TILES) / 2; ++i)
            {
                UpdateTriangleUp(index++, yOffset - 4 * height, height, left, right, position);

                yOffset += TILE_HEIGHT;

                position = map.MoveDownRight(position);
                height = (int)map.GetHeight(position);

                UpdateTriangleDown(index++, yOffset - 4 * height, height, left, right, position);

                yOffset += TILE_HEIGHT;

                position = map.MoveDown(position);

                left = (int)map.GetHeight(position);
                right = (int)map.GetHeight(map.MoveRight(position));
            }

            if ((numRows + ADDITIONAL_Y_TILES) % 2 == 1)
            {
                UpdateTriangleUp(index++, yOffset - 4 * height, height, left, right, position);
            }
        }

        void UpdateDownTileColumn(MapPos position, ref int index, int yOffset)
        {
            int left = (int)map.GetHeight(position);
            int right = (int)map.GetHeight(map.MoveRight(position));

            position = map.MoveDownRight(position);

            int m = (int)map.GetHeight(position);

            for (int i = 0; i < (numRows + ADDITIONAL_Y_TILES) / 2; ++i)
            {
                UpdateTriangleDown(index++, yOffset - 4 * m, m, left, right, position);

                yOffset += TILE_HEIGHT;

                position = map.MoveDown(position);

                left = (int)map.GetHeight(position);
                right = (int)map.GetHeight(map.MoveRight(position));

                UpdateTriangleUp(index++, yOffset - 4 * m, m, left, right, position);

                yOffset += TILE_HEIGHT;

                position = map.MoveDownRight(position);

                m = (int)map.GetHeight(position);
            }

            if ((numRows + ADDITIONAL_Y_TILES) % 2 == 1)
            {
                UpdateTriangleDown(index++, yOffset - 4 * m, m, left, right, position);
            }
        }

        public MapPos GetMapOffset()
        {
            return map.WrappedPosition((int)(ScrollX + ScrollY / 2), (int)ScrollY);
        }

        /// <summary>
        /// Checks if a map position is inside the visible part of the map.
        /// The zoom scales the view around its center.
        /// </summary>
        public bool IsVisible(MapPos position)
        {
            // Objects are a bit larger than a tile, so add a small margin.
            return IsTileOnScreen(position, ZoomFactor, TILE_WIDTH, TILE_HEIGHT);
        }

        internal bool IsTileOnScreen(MapPos position, double zoom, int marginX = 0, int marginY = 0,
            System.Func<double, double, bool> visible = null)
        {
            var tile = CoordinateSpace.TileSpaceToViewSpace(position);
            if (Inside(0, 0))
                return true;

            foreach (var offset in RepeatOffsets)
                if (Inside(offset.X, offset.Y))
                    return true;

            return false;

            bool Inside(int offsetX, int offsetY)
            {
                double centerX = viewportSize.Width * 0.5;
                double centerY = viewportSize.Height * 0.5;
                double x = (tile.X + offsetX - pan.X - centerX) * zoom + centerX;
                double y = (tile.Y + offsetY - pan.Y - centerY) * zoom + centerY;
                return x >= -marginX && x < viewportSize.Width + marginX && y >= -marginY && y < viewportSize.Height + marginY &&
                    (visible == null || visible(x, y));
            }
        }

        public float GetBuildingSoundGain(MapPos position) => BuildingFalloff(GetPositionalSoundGain(position, 0));

        // Keep the centre unchanged. Squaring the outer ramp reduces a source
        // at 90% of the camera radius from 20% amplitude to 4%.
        internal static float BuildingFalloff(float gain) => gain * gain;

        internal float GetPositionalSoundGain(MapPos position, int horizontalOffset)
        {
            const double focusEdge = 0.25;
            const double screenEdge = 0.5;
            var tile = CoordinateSpace.TileSpaceToViewSpace(position);
            double zoom = System.Math.Max(1.0, ZoomFactor);
            double x = tile.X + horizontalOffset - pan.X - viewportSize.Width * 0.5;
            double y = tile.Y - pan.Y - viewportSize.Height * 0.5;

            double distance = Distance(0, 0);
            foreach (var offset in RepeatOffsets)
                distance = System.Math.Min(distance, Distance(offset.X, offset.Y));
            return (float)System.Math.Clamp((screenEdge - distance) / (screenEdge - focusEdge), 0.0, 1.0);

            double Distance(int offsetX, int offsetY) => zoom * System.Math.Max(
                System.Math.Abs(x + offsetX) / viewportSize.Width,
                System.Math.Abs(y + offsetY) / viewportSize.Height);
        }

        public MapPos GetCenteredPosition()
        {
            // Use the same sub-tile pan as picking. Otherwise sharing a view
            // repeatedly moves its centre uphill by the discarded pixels.
            return PickTile(viewportSize.Width / 2, viewportSize.Height / 2);
        }

        /// <summary>
        /// Updates the visible terrain (e.g. after the map data was replaced).
        /// </summary>
        public void Refresh() => UpdatePosition();

        void UpdatePosition()
        {
            lighting?.Clear();
            bool odd = ScrollY % 2 == 1;
            int index = 0;
            var position = GetMapOffset();

            for (uint column = 0; column < numColumns + ADDITIONAL_X_TILES; ++column)
            {
                if (column > 0 || !odd) // (1): this and (2) avoids x-change when scrolled to odd row numbers
                    UpdateUpTileColumn(position, ref index, 0);

                UpdateDownTileColumn(position, ref index, 0);

                position = map.MoveRight(position);

                if (column == numColumns + ADDITIONAL_X_TILES - 1 && odd) // (2): see (1)
                    UpdateUpTileColumn(position, ref index, 0);
            }
        }
    }
}
