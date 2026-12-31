/*
 * State.cs - Basic state interfaces
 *
 * Copyright (C) 2019  Robert Schneckenhaus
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

using System.Collections.Generic;

namespace Wimpeltal.Serialize
{
    internal interface IState
    {
        bool Dirty { get; }
        IReadOnlyList<string> DirtyProperties { get; }

        void ResetDirtyFlag();
    }


    internal abstract class State : IState, System.IComparable
    {
        /// <summary>
        /// Only the native network server sends partial states. The browser
        /// synchronizes orders, so its tiles, settlers and buildings keep no
        /// record of their changed properties. That record was three extra
        /// objects for each of the 65,536 tiles of a large map.
        /// </summary>
        internal static readonly bool Tracking = !System.OperatingSystem.IsBrowser();

        // Created when needed: most tiles never change after the map is made.
        private Dictionary<string, IState> trackedProperties;
        private List<string> dirtyProperties;
        protected object dirtyLock => this;
        // Counters and ticks are marked again on almost every update. The names
        // are compiled constants, so comparing references settles most calls
        // without the lock and the search. Cleared together with the list.
        private string lastDirty, previousDirty;

        public bool Dirty => DirtyProperties.Count != 0;

        public IReadOnlyList<string> DirtyProperties
        {
            get
            {
                if (trackedProperties != null)
                    foreach (var trackedProperty in trackedProperties)
                    {
                        if (trackedProperty.Value.Dirty && dirtyProperties?.Contains(trackedProperty.Key) != true)
                            (dirtyProperties ??= new List<string>()).Add(trackedProperty.Key);
                    }

                return dirtyProperties == null ? System.Array.Empty<string>() : dirtyProperties.AsReadOnly();
            }
        }

        protected void TrackProperty(string name, IState propertyState)
        {
            (trackedProperties ??= new Dictionary<string, IState>()).Add(name, propertyState);
        }

        /// <summary>
        /// Is increased by every change of any state. This is used to
        /// detect whether some code (e.g. the AI) has changed the game state.
        /// </summary>
        internal static long ChangeCount = 0;

        protected virtual void MarkPropertyAsDirty(string name)
        {
            ++ChangeCount;

            if (!Tracking) return;

            if (ReferenceEquals(name, lastDirty) || ReferenceEquals(name, previousDirty))
                return;

            lock (dirtyLock)
            {
                if (dirtyProperties == null)
                    dirtyProperties = new List<string> { name };
                else if (!IsListed(name))
                    dirtyProperties.Add(name);
                previousDirty = lastDirty;
                lastDirty = name;
            }
        }

        private bool IsListed(string name)
        {
            for (int i = 0; i < dirtyProperties.Count; ++i)
                if (ReferenceEquals(dirtyProperties[i], name))
                    return true;
            return dirtyProperties.Contains(name);
        }

        public virtual void ResetDirtyFlag()
        {
            lock (dirtyLock)
            {
                ResetDirtyFlagUnlocked();
            }
        }

        protected void ResetDirtyFlagUnlocked()
        {
            dirtyProperties?.Clear();
            lastDirty = previousDirty = null;

            if (trackedProperties == null) return;

            foreach (var trackedProperty in trackedProperties)
                trackedProperty.Value.ResetDirtyFlag();
        }

        public virtual int CompareTo(object obj)
        {
            if (obj == null)
                return 1;

            // we only support reference comparison here
            // its only purpose is to be useable in DirtyArray and DirtyMap values
            if (this == obj)
                return 0;

            var hashCodeResult = GetHashCode().CompareTo(obj.GetHashCode());

            if (hashCodeResult == 0) // not equal but same hash code
            {
                Log.Error.Write(ErrorSystemType.Application, "Different object with same hash code.");
                return -1; // hopefully it works
            }

            return hashCodeResult;
        }
    }
}
