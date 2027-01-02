/*
 * MapGeometry.cs - Map geometry functions
 *
 * Copyright (C) 2013-2016  Jon Lund Steffensen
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

using System;
using System.Collections;
using System.Collections.Generic;

namespace Wimpeltal
{
    // MapPos is a compact composition of column and row values that
    // uniquely identifies a vertex in the map space. It is also used
    // directly as index to map data arrays.
    using MapPos = UInt32;

    // Map directions
    //
    //    A ______ B
    //     /\    /
    //    /  \  /
    // C /____\/ D
    //
    // Six standard directions:
    // RIGHT: A to B
    // DOWN_RIGHT: A to D
    // DOWN: A to C
    // LEFT: D to C
    // UP_LEFT: D to A
    // UP: D to B
    //
    // Non-standard directions:
    // UP_RIGHT: C to B
    // DOWN_LEFT: B to C
    public enum Direction : sbyte
    {
        None = -1,

        Right = 0,
        DownRight,
        Down,
        Left,
        UpLeft,
        Up
    }

    public static class DirectionExtensions
    {
        // Return the given direction turned clockwise a number of times.
        //
        // Return the resulting direction from turning the given direction
        // clockwise in 60 degree increment the specified number of times.
        // If times is a negative number the direction will be turned counter
        // clockwise.
        public static Direction Turn(this Direction direction, int times)
        {
            if (direction == Direction.None)
            {
                throw new WimpeltalException(ErrorSystemType.Map, "Failed to turn uninitialised direction");
            }

            int turnedDirection = ((int)direction + times) % 6;

            if (turnedDirection < 0)
                turnedDirection += 6;

            return (Direction)turnedDirection;
        }

        // Return the given direction reversed.
        public static Direction Reverse(this Direction direction)
        {
            return Turn(direction, 3);
        }

        internal static Direction DirectionTo(this Map map, MapPos position, MapPos otherPosition)
        {
            var cycle = DirectionCycleCW.CreateDefault();

            foreach (var direction in cycle)
            {
                if (map.Move(position, direction) == otherPosition)
                    return direction;
            }

            return Direction.None;
        }
    }

    // Cycle direction (clockwise or counter-clockwise)
    public enum Cycle
    {
        CW,
        CCW
    }

    public abstract class DirectionCycle : IEquatable<DirectionCycle>, IEqualityComparer<DirectionCycle>, IEnumerable<Direction>
    {
        public abstract class Iterator : Iterator<Direction>
        {
            protected DirectionCycle cycle;
            protected int offset;

            protected Iterator(DirectionCycle cycle, int offset)
            {
                this.cycle = cycle;
                this.offset = offset;
            }

            protected Iterator(Iterator other)
            {
                if (other == null)
                    throw new NullReferenceException("Iterator construction with null reference.");

                cycle = other.cycle;
                offset = other.offset;
            }

            public override bool Equals(Iterator<Direction> other)
            {
                if (!(other is Iterator))
                    return false;

                var iter = other as Iterator;

                return cycle == iter.cycle &&
                    offset == iter.offset;
            }

            protected override void Increment()
            {
                if (offset < (int)cycle.length)
                    ++offset;
            }
        }

        protected Direction start;
        protected uint length;

        public DirectionCycle(Direction start, uint length)
        {
            if (start == Direction.None)
            {
                throw new WimpeltalException(ErrorSystemType.Map, "Failed to init DirectionCycle with uninitialised direction");
            }

            this.start = start;
            this.length = length;
        }

        public DirectionCycle(DirectionCycle other)
        {
            start = other.start;
            length = other.length;
        }

        public bool Equals(DirectionCycle other)
        {
            return this == other;
        }

        public static bool operator ==(DirectionCycle self, DirectionCycle rhs)
        {
#pragma warning disable IDE0041
            if (ReferenceEquals(self, null))
                return ReferenceEquals(rhs, null);

            if (ReferenceEquals(rhs, null))
                return false;
#pragma warning restore IDE0041

            return self.start == rhs.start && self.length == rhs.length;
        }

        public static bool operator !=(DirectionCycle self, DirectionCycle rhs)
        {
            return !(self == rhs);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as DirectionCycle);
        }

        public override int GetHashCode()
        {
            unchecked // Overflow is fine, just wrap
            {
                int hash = 17;

                hash = hash * 23 + start.GetHashCode();
                hash = hash * 23 + length.GetHashCode();

                return hash;
            }
        }

        public bool Equals(DirectionCycle x, DirectionCycle y)
        {
            return x == y;
        }

        public int GetHashCode(DirectionCycle obj)
        {
            return (obj == null) ? 0 : obj.GetHashCode();
        }

        public abstract IEnumerator<Direction> GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }

    public class DirectionCycleCW : DirectionCycle
    {
        Direction Start => base.start;

        public class IteratorCW : Iterator
        {
            internal IteratorCW(DirectionCycle cycle, int offset)
                : base(cycle, offset)
            {

            }

            public IteratorCW(Iterator other)
                : base(other as IteratorCW)
            {

            }

            public override Direction Current => (Direction)(((int)(cycle as DirectionCycleCW).Start + offset) % 6);
        }

        public DirectionCycleCW(Direction start, uint length)
            : base(start, length)
        {

        }

        public DirectionCycleCW(DirectionCycleCW other)
            : base(other)
        {

        }

        public static DirectionCycleCW CreateDefault()
        {
            return new DirectionCycleCW(Direction.Right, 6);
        }

        public static DirectionCycleCW CreateWithout(Direction direction)
        {
            return new DirectionCycleCW((Direction)(((int)direction + 1) % 6), 5);
        }

        public IteratorCW Begin()
        {
            return new IteratorCW(this, 0);
        }

        public IteratorCW End()
        {
            return new IteratorCW(this, (int)length);
        }

        public override IEnumerator<Direction> GetEnumerator()
        {
            var iter = Begin() as Iterator<Direction>;
            var end = End() as Iterator<Direction>;

            while (iter != end)
            {
                yield return iter.Current;

                ++iter;
            }
        }
    }

    public class DirectionCycleCCW : DirectionCycle
    {
        Direction Start => base.start;

        public class IteratorCCW : Iterator
        {
            internal IteratorCCW(DirectionCycle cycle, int offset)
                : base(cycle, offset)
            {

            }

            public IteratorCCW(Iterator other)
                : base(other as IteratorCCW)
            {

            }

            public override Direction Current => (Direction)((((int)(cycle as DirectionCycleCCW).Start - offset) % 6 + 6) % 6);
        }

        public DirectionCycleCCW(Direction start, MapPos length)
            : base(start, length)
        {

        }

        public DirectionCycleCCW(DirectionCycleCCW other)
            : base(other)
        {

        }

        public static DirectionCycleCCW CreateDefault()
        {
            return new DirectionCycleCCW(Direction.Up, 6);
        }

        public IteratorCCW Begin()
        {
            return new IteratorCCW(this, 0);
        }

        public IteratorCCW End()
        {
            return new IteratorCCW(this, (int)length);
        }

        public override IEnumerator<Direction> GetEnumerator()
        {
            var iter = Begin() as Iterator<Direction>;
            var end = End() as Iterator<Direction>;

            while (iter != end)
            {
                yield return iter.Current;

                ++iter;
            }
        }
    }

    public class MapGeometry : IEquatable<MapGeometry>, IEqualityComparer<MapGeometry>, IEnumerable<MapPos>
    {
        public class Iterator : Iterator<MapPos>
        {
            readonly MapGeometry mapGeometry;
            MapPos position;

            internal Iterator(MapGeometry mapGeometry, MapPos position)
            {
                this.mapGeometry = mapGeometry;
                this.position = position;
            }

            public Iterator(Iterator other)
            {
                mapGeometry = other.mapGeometry;
                position = other.position;
            }

            public override MapPos Current => position;

            public override bool Equals(Iterator<MapPos> other)
            {
                if (!(other is Iterator))
                    return false;

                var iter = other as Iterator;

                return mapGeometry == iter.mapGeometry &&
                    position == iter.position;
            }

            protected override void Increment()
            {
                if (position < mapGeometry.TileCount)
                    ++position;
            }
        }

        // Derived members
        protected MapPos[] directions = new MapPos[6];

        public uint Size { get; protected set; }
        protected uint ColumnSize { get; set; }
        protected uint RowSize { get; set; }
        public uint Columns { get; protected set; }
        public uint Rows { get; protected set; }
        // Classic maps only, whose sides are powers of two.
        protected uint ColumnMask { get; set; }
        protected uint RowMask { get; set; }
        protected int RowShift { get; set; }
        public uint TileCount { get; protected set; }

        // New free and online maps are as high as they are wide on the screen:
        // a tile is 32 by 20 pixels. Columns and rows stay multiples of the
        // 16 tiles used by the generator and the save blocks. The area grows
        // like that of the classic sizes.
        static readonly (uint Columns, uint Rows)[] SquareSizes =
            [(48, 80), (64, 112), (96, 160), (144, 224), (192, 320)];
        // An island of the same size adds the sea around it, so that the land
        // stays about as large as on an endless map.
        static readonly (uint Columns, uint Rows)[] IslandSizes =
            [(64, 112), (96, 144), (128, 192), (176, 272), (224, 352)];
        // Room for several islands and the water between them.
        static readonly (uint Columns, uint Rows)[] ArchipelagoSizes =
            [(112, 176), (144, 224), (176, 272), (208, 320), (224, 352)];
        const uint FirstSquareSize = 3;
        // Exact row of every dense position: position * rowReciprocal >> 32.
        uint rowReciprocal;

        public bool Square { get; }
        // Sea closes the seam all round. Nothing may cross it, and distances
        // never take the way over it.
        public bool Island { get; }

        // Rule 73: several islands. Everything that holds for one island holds here.
        internal bool Archipelago { get; }

        internal static bool HasSquare(uint size) =>
            size >= FirstSquareSize && size < FirstSquareSize + SquareSizes.Length;

        public MapGeometry(uint size, bool square = false, bool island = false, bool archipelago = false)
        {
            Size = size;
            Square = square && HasSquare(size);
            Archipelago = archipelago && Square;
            Island = island && Square || Archipelago;

            Init();
        }

        public MapGeometry(MapGeometry other)
            : this(other.Size, other.Square, other.Island, other.Archipelago)
        {

        }
        /// <summary>
        /// Extract column from MapPos.
        /// </summary>
        /// <param name="position"></param>
        /// <returns></returns>
        public uint PositionColumn(MapPos position)
        {
            return Square ? SquareColumn(position) : position & ColumnMask;
        }

        /// <summary>
        /// Extract row from MapPos.
        /// </summary>
        /// <param name="position"></param>
        /// <returns></returns>
        public uint PositionRow(MapPos position)
        {
            return Square ? SquareRow(position) : (position >> RowShift) & RowMask;
        }

        uint SquareRow(MapPos position)
        {
            if (position >= TileCount) position %= TileCount;
            return (uint)((ulong)position * rowReciprocal >> 32);
        }

        uint SquareColumn(MapPos position)
        {
            if (position >= TileCount) position %= TileCount;
            return position - (uint)((ulong)position * rowReciprocal >> 32) * Columns;
        }

        /// <summary>
        /// Translate column, row coordinate to MapPos value.
        /// </summary>
        /// <param name="x"></param>
        /// <param name="y"></param>
        /// <returns></returns>
        public MapPos Position(uint x, uint y)
        {
            return Square ? y * Columns + x : (y << RowShift) | x;
        }

        /// <summary>
        /// Addition of two map positions.
        /// </summary>
        /// <param name="position"></param>
        /// <param name="x"></param>
        /// <param name="y"></param>
        /// <returns></returns>
        public MapPos PositionAdd(MapPos position, int x, int y)
        {
            if (Square)
                return SquareAdd(position, x, y);

            return Position((uint)((int)Columns + (int)PositionColumn(position) + x) & ColumnMask, (uint)((int)Rows + (int)PositionRow(position) + y) & RowMask);
        }

        /// <summary>
        /// Addition of two map positions.
        /// </summary>
        /// <param name="position"></param>
        /// <param name="offset"></param>
        /// <returns></returns>
        public MapPos PositionAdd(MapPos position, MapPos offset)
        {
            if (Square)
                return SquareAdd(position, offset);

            return Position((PositionColumn(position) + PositionColumn(offset)) & ColumnMask,
                    (PositionRow(position) + PositionRow(offset)) & RowMask);
        }

        MapPos SquareAdd(MapPos position, int x, int y) =>
            Wrap(x + (int)SquareColumn(position), Columns) + Wrap(y + (int)SquareRow(position), Rows) * Columns;

        // Both are dense positions, like the offsets of the spiral pattern.
        MapPos SquareAdd(MapPos position, MapPos offset)
        {
            if (position >= TileCount) position %= TileCount;
            uint sum = position + offset;
            if (SquareColumn(position) + SquareColumn(offset) >= Columns) sum -= Columns;
            return sum >= TileCount ? sum - TileCount : sum;
        }

        static uint Wrap(int value, uint count)
        {
            if ((uint)value < count) return (uint)value;
            value %= (int)count;
            return (uint)(value < 0 ? value + (int)count : value);
        }

        MapPos SquareMove(MapPos position, Direction direction)
        {
            // The most frequent step of the whole engine: no calls in here.
            uint count = TileCount, columns = Columns;
            if (position >= count) position %= count;
            switch (direction)
            {
                case Direction.Right:
                    return ++position % columns == 0 ? position - columns : position;
                case Direction.DownRight:
                    if (++position % columns == 0) position -= columns;
                    goto case Direction.Down;
                case Direction.Down:
                    position += columns;
                    return position < count ? position : position - count;
                case Direction.Left:
                    return position % columns == 0 ? position + columns - 1 : position - 1;
                case Direction.UpLeft:
                    position = position % columns == 0 ? position + columns - 1 : position - 1;
                    goto case Direction.Up;
                case Direction.Up:
                    return position >= columns ? position - columns : position + count - columns;
                default:
                    throw new IndexOutOfRangeException();
            }
        }

        /// <summary>
        /// Shortest signed distance between map positions.
        /// </summary>
        /// <param name="position1"></param>
        /// <param name="position2"></param>
        /// <returns></returns>
        public int DistanceX(MapPos position1, MapPos position2)
        {
            if (Island)
                return OpenColumn(position2) - OpenColumn(position1);

            if (Square)
                return (int)Columns / 2 - (int)Wrap((int)Columns / 2 + (int)SquareColumn(position1) - (int)SquareColumn(position2), Columns);

            return (int)Columns / 2 - (int)(((int)Columns / 2 + (int)PositionColumn(position1) - (int)PositionColumn(position2)) & ColumnMask);
        }

        public int DistanceY(MapPos position1, MapPos position2)
        {
            if (Island)
                return (int)SquareRow(position2) - (int)SquareRow(position1);

            if (Square)
                return (int)Rows / 2 - (int)Wrap((int)Rows / 2 + (int)SquareRow(position1) - (int)SquareRow(position2), Rows);

            return (int)Rows / 2 - (int)(((int)Rows / 2 + (int)PositionRow(position1) - (int)PositionRow(position2)) & RowMask);
        }

        /// <summary>
        /// Movement of map position according to directions.
        /// </summary>
        /// <param name="position"></param>
        /// <param name="direction"></param>
        /// <returns></returns>
        public MapPos Move(MapPos position, Direction direction)
        {
            if (Square)
                return SquareMove(position, direction);

            return PositionAdd(position, directions[(int)direction]);
        }

        public MapPos MoveRight(MapPos position)
        {
            return Move(position, Direction.Right);
        }

        public MapPos MoveDownRight(MapPos position)
        {
            return Move(position, Direction.DownRight);
        }

        public MapPos MoveDown(MapPos position)
        {
            return Move(position, Direction.Down);
        }

        public MapPos MoveLeft(MapPos position)
        {
            return Move(position, Direction.Left);
        }

        public MapPos MoveUpLeft(MapPos position)
        {
            return Move(position, Direction.UpLeft);
        }

        public MapPos MoveUp(MapPos position)
        {
            return Move(position, Direction.Up);
        }

        public MapPos MoveRightN(MapPos position, int count)
        {
            if (Square)
                return SquareAdd(position, count, 0);

            return PositionAdd(position, (MapPos)(directions[(int)Direction.Right] * count));
        }

        public MapPos MoveDownN(MapPos position, int count)
        {
            if (Square)
                return SquareAdd(position, 0, count);

            return PositionAdd(position, (MapPos)(directions[(int)Direction.Down] * count));
        }

        // Columns from the left edge of the picture, where every second row
        // begins one tile further right.
        internal int ScreenColumn(MapPos position)
        {
            int column = (int)PositionColumn(position) - (int)(PositionRow(position) >> 1);
            return column < 0 ? column + (int)Columns : column;
        }

        // The column on a plane that is not rolled up at the sides.
        int OpenColumn(MapPos position) => ScreenColumn(position) + (int)(SquareRow(position) >> 1);

        // An even share of the 16-bit roll for every column and row.
        internal uint RandomColumn(ushort roll) => Square ? roll * Columns >> 16 : roll & ColumnMask;
        internal uint RandomRow(ushort roll) => Square ? roll * Rows >> 16 : roll & RowMask;

        // Original binary saves pack both coordinates and know classic sizes only.
        internal MapPos PositionFromSavedValue(uint value)
        {
            value >>= 2;
            return Position(value & ColumnMask, (value >> (RowShift + 1)) & RowMask);
        }

        public Iterator Begin()
        {
            return new Iterator(this, 0);
        }

        public Iterator End()
        {
            return new Iterator(this, TileCount);
        }

        protected void Init()
        {
            if (Size > 23)
            {
                throw new WimpeltalException(ErrorSystemType.Map, "Above size 23 the map positions can no longer fit into a 32-bit integer.");
            }

            if (Square)
            {
                (Columns, Rows) = (Archipelago ? ArchipelagoSizes : Island ? IslandSizes : SquareSizes)[Size - FirstSquareSize];
                TileCount = Columns * Rows;
                rowReciprocal = uint.MaxValue / Columns + 1;
                return;
            }

            ColumnSize = 5 + Size / 2;
            RowSize = 5 + (Size - 1) / 2;
            Columns = 1u << (int)ColumnSize;
            Rows = 1u << (int)RowSize;
            TileCount = Columns * Rows;

            ColumnMask = Columns - 1;
            RowMask = Rows - 1;
            RowShift = (int)ColumnSize;

            // Setup direction offsets
            directions[(int)Direction.Right] = 1u & ColumnMask;
            directions[(int)Direction.Left] = (MapPos)(-1 & ColumnMask);
            directions[(int)Direction.Down] = (1 & RowMask) << RowShift;
            directions[(int)Direction.Up] = (MapPos)(-1 & RowMask) << RowShift;

            directions[(int)Direction.DownRight] = directions[(int)Direction.Right] | directions[(int)Direction.Down];
            directions[(int)Direction.UpLeft] = directions[(int)Direction.Left] | directions[(int)Direction.Up];
        }

        public bool Equals(MapGeometry other)
        {
            return this == other;
        }

        public static bool operator ==(MapGeometry self, MapGeometry other)
        {
#pragma warning disable IDE0041
            if (ReferenceEquals(self, null))
                return ReferenceEquals(other, null);

            if (ReferenceEquals(other, null))
                return false;
#pragma warning restore IDE0041

            return self.Size == other.Size && self.Square == other.Square && self.Island == other.Island && self.Archipelago == other.Archipelago;
        }

        public static bool operator !=(MapGeometry self, MapGeometry other)
        {
            return !(self == other);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as MapGeometry);
        }

        public override int GetHashCode()
        {
            return Size.GetHashCode() ^ (Square ? 0x100 : 0) ^ (Island ? 0x200 : 0) ^ (Archipelago ? 0x400 : 0);
        }

        public bool Equals(MapGeometry x, MapGeometry y)
        {
            return x == y;
        }

        public int GetHashCode(MapGeometry obj)
        {
            return (obj == null) ? 0 : obj.GetHashCode();
        }

        public IEnumerator<MapPos> GetEnumerator()
        {
            var iter = Begin() as Iterator<MapPos>;
            var end = End() as Iterator<MapPos>;

            while (iter != end)
            {
                yield return iter.Current;

                ++iter;
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
