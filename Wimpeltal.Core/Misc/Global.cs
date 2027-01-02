/*
 * Global.cs - Some basic constants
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

using System;

namespace Wimpeltal
{
    using MapPos = UInt32;

    public static partial class Global
    {
        public const int NUM_RESOURCE_TYPES = (int)Resource.Type.MaxValueWithoutFoodGroup + 1;
        public const int NUM_SERF_TYPES = 27;
        public const int NUM_BUILDING_TYPES = (int)Building.Type.Shipyard + 1;
        // Online-only buildings are restored by command replay, never by the single-player save file.
        internal const int NUM_SAVED_BUILDING_TYPES = (int)Building.Type.Tavern + 1;
        public const int NUM_TREATMENT_LEVEL_TYPES = 4;
        public const MapPos INVALID_MAPPOS = MapPos.MaxValue;
        public const int FLAG_MAX_RES_COUNT = 8;
        public const int MAX_GAME_SPEED = 40;
    }
}
