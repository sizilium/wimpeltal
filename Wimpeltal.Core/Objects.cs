/*
 * Objects.cs - Game objects collection template
 *
 * Copyright (C) 2015  Wicked_Digger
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

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal
{
    internal interface IGameObject
    {
        uint Index { get; }
        Game Game { get; }
        /// <summary>
        /// This is called after the game object has been
        /// deserialized.
        /// </summary>
        /// <param name="onlyData">If true the game object is only deserialized for data storage (i.e. as the last game state backup). Otherwise this is the real game state (with visuals etc).</param>
        void PostDeserialize(bool onlyData);
    }

    internal abstract class GameObject : Serialize.State, IGameObject
    {
        public const uint INVALID_INDEX = uint.MaxValue;

        private uint index;

        public uint Index
        {
            get => index;
            protected set
            {
                if (index != value)
                {
                    index = value;
                    MarkPropertyAsDirty(nameof(Index));
                }
            }
        }
        public Game Game { get; protected set; }

        public GameObject(Game game, uint index)
        {
            Game = game;
            Index = index;
        }

        public virtual void PostDeserialize(bool onlyData)
        {
            // Override in derived classes if needed.
        }
    }

    static class ObjectFactory<T> where T : class, IGameObject
    {
        static readonly System.Type type = typeof(T);

        static bool IsType<U>()
        {
            return type == typeof(U);
        }

        public static T Create(Game game, uint index)
        {
            if (IsType<Serf>())
                return (T)(object)new Serf(game, index);
            else if (IsType<Building>())
                return (T)(object)new Building(game, index);
            else if (IsType<Flag>())
                return (T)(object)new Flag(game, index);
            else if (IsType<Player>())
                return (T)(object)new Player(game, index);
            else if (IsType<Inventory>())
                return (T)(object)new Inventory(game, index);

            return null;
        }
    }

    internal class Collection<T> : IEnumerable<T> where T : class, IGameObject, Serialize.IState
    {
        readonly object objectsLock = new object();
        internal Game Game { get; }
        uint firstFreeIndex = 0;
        readonly Dictionary<uint, T> objects = new Dictionary<uint, T>();
        // The same objects by index, for the lookups of every simulation step.
        // Indices are reused, so the table stays dense. An index beyond the limit
        // (a damaged save) is found in the dictionary only.
        const uint TableLimit = 1 << 20;
        volatile T[] table = new T[64];

        // Call with objectsLock held.
        void Store(uint index, T obj)
        {
            if (index >= TableLimit) return;
            var slots = table;
            if (index < (uint)slots.Length)
            {
                slots[index] = obj;
                return;
            }
            if (obj == null) return;
            Array.Resize(ref slots, (int)Math.Max(index + 1, 2 * (uint)slots.Length));
            slots[index] = obj;
            table = slots;
        }
        // The objects are always enumerated in index order (like the arrays of the original game).
        // The order of the dictionary depends on the history of insertions and removals. So it
        // would differ between a multiplayer server and its clients after a game state update.
        // Publish the keys and references together. A nested update can invalidate
        // this view, but never changes the arrays that an outer update is using.
        sealed class OrderedView
        {
            public readonly uint[] Indices;
            public readonly T[] Values;

            public OrderedView(Dictionary<uint, T> source)
            {
                Indices = source.Keys.ToArray();
                Array.Sort(Indices);
                Values = new T[Indices.Length];
                for (int i = 0; i < Indices.Length; ++i)
                    Values[i] = source[Indices[i]];
            }
        }

        volatile OrderedView ordered;
        internal SortedSet<uint> FreeIndices { get; } = new SortedSet<uint>();

        public Collection(Game game)
        {
            Game = game;
        }

        // used by state deserialization
        internal void UpdateFreeIndices(uint[] freeIndices)
        {
            FreeIndices.Clear();

            foreach (var freeIndex in freeIndices)
                FreeIndices.Add(freeIndex);

            // All indices below the first free index are used or in the free index list.
            // This must be restored as well, otherwise new objects would get other
            // indices than in the game of the multiplayer server.
            uint maxIndex = 0;
            bool hasIndices = false;

            lock (objectsLock)
            {
                foreach (var index in objects.Keys.Concat(FreeIndices))
                {
                    if (!hasIndices || index > maxIndex)
                        maxIndex = index;

                    hasIndices = true;
                }
            }

            firstFreeIndex = hasIndices ? maxIndex + 1 : 0;
        }

        // Match snapshots: which indices are taken and which are handed out next.
        internal void WriteMembers(System.IO.BinaryWriter data)
        {
            var indices = GetOrdered().Indices;
            data.Write7BitEncodedInt(indices.Length);
            foreach (uint index in indices) data.Write7BitEncodedInt((int)index);
            data.Write7BitEncodedInt((int)firstFreeIndex);
            data.Write7BitEncodedInt(FreeIndices.Count);
            foreach (uint index in FreeIndices) data.Write7BitEncodedInt((int)index);
        }

        // Objects that exist already keep their identity, such as the players
        // known to the interface.
        internal void ReadMembers(System.IO.BinaryReader data)
        {
            uint Next(uint limit)
            {
                int value = data.Read7BitEncodedInt();
                if (value < 0 || (uint)value > limit) throw new System.IO.InvalidDataException("Invalid object index.");
                return (uint)value;
            }
            var indices = new HashSet<uint>();
            for (uint count = Next(TableLimit); count > 0; --count) indices.Add(Next(TableLimit - 1));
            foreach (uint index in GetOrdered().Indices)
                if (!indices.Contains(index)) Erase(index);
            foreach (uint index in indices) GetOrInsert(index);
            uint free = Next(TableLimit);
            FreeIndices.Clear();
            for (uint count = Next(TableLimit); count > 0; --count) FreeIndices.Add(Next(TableLimit - 1));
            firstFreeIndex = free;
        }

        public T Allocate()
        {
            T obj;

            if (FreeIndices.Count > 0)
            {
                var index = FreeIndices.First();

                if (index == uint.MaxValue)
                    throw new WimpeltalException(ErrorSystemType.Game, "Invalid game object index.");

                obj = ObjectFactory<T>.Create(Game, index);
                FreeIndices.Remove(index);
            }
            else
            {
                if (firstFreeIndex == uint.MaxValue)
                    throw new WimpeltalException(ErrorSystemType.Game, "Invalid game object index.");

                obj = ObjectFactory<T>.Create(Game, firstFreeIndex++);
            }

            lock (objectsLock)
            {
                objects.Add(obj.Index, obj);
                Store(obj.Index, obj);
                ordered = null;
            }

            return obj;
        }

        public T GetOrInsert(uint index)
        {
            if (!objects.ContainsKey(index))
            {
                if (index == uint.MaxValue)
                    throw new WimpeltalException(ErrorSystemType.Game, "Invalid game object index.");

                lock (objectsLock)
                {
                    var created = ObjectFactory<T>.Create(Game, index);
                    objects.Add(index, created);
                    Store(index, created);
                    ordered = null;
                }

                if (FreeIndices.Contains(index))
                    FreeIndices.Remove(index);

                if (index >= firstFreeIndex)
                {
                    for (uint i = firstFreeIndex; i < index; ++i)
                        FreeIndices.Add(i);

                    firstFreeIndex = index + 1;
                }
            }

            return objects[index];
        }

        public T this[uint index]
        {
            get
            {
                var slots = table;
                if (index < (uint)slots.Length)
                    return slots[index];
                if (index < TableLimit)
                    return null;

                lock (objectsLock)
                {
                    objects.TryGetValue(index, out var value);
                    return value;
                }
            }
        }

        public void Erase(uint index)
        {
            if (objects.ContainsKey(index))
            {
                if (index == firstFreeIndex - 1)
                    --firstFreeIndex;
                else
                    FreeIndices.Add(index);

                lock (objectsLock)
                {
                    objects.Remove(index);
                    Store(index, null);
                    ordered = null;
                }
            }
        }

        /// <summary>
        /// Clears the collection.
        /// 
        /// Note that the objects are not disposed / deleted from the game
        /// automatically. You have to do so before calling this.
        /// </summary>
        public void Clear()
        {
            lock (objectsLock)
            {
                FreeIndices.Clear();
                objects.Clear();
                table = new T[64];
                ordered = null;
                firstFreeIndex = 0;
            }
        }

        OrderedView GetOrdered()
        {
            var view = ordered;
            if (view != null) return view;
            lock (objectsLock)
                return ordered ??= new OrderedView(objects);
        }

        public IEnumerator<T> GetEnumerator()
        {
            // Note: Objects may be removed or added while enumerating.
            // Removed objects are skipped and added objects are not enumerated.
            var view = GetOrdered();
            for (int i = 0; i < view.Indices.Length; ++i)
            {
                // Look up by index only after a structural change. In particular
                // a deleted object may already have been replaced at its index.
                var obj = view == ordered ? view.Values[i] : this[view.Indices[i]];
                if (obj != null) yield return obj;
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        // Snapshot membership is fixed for the duration of a simulation pass.
        internal ReadOnlySpan<T> Snapshot() => GetOrdered().Values;

        public List<T> ToList()
        {
            return new List<T>(GetOrdered().Values);
        }

        public T First
        {
            get
            {
                var values = GetOrdered().Values;
                return values.Length == 0 ? null : values[0];
            }
        }

        public int Size => objects.Count;

        public bool Exists(uint index) => objects.ContainsKey(index);
    }
}
