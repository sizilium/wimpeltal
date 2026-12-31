/*
 * Paths.cs - Default Wimpeltal paths
 *
 * Copyright (C) 2019 Robert Schneckenhaus
 *
 * This file is part of freeserf.net.freeserf.net is based on freeserf.
 *
 * freeserf.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * freeserf.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with freeserf.net. If not, see<http://www.gnu.org/licenses/>.
 */

using System;
using System.IO;

namespace Wimpeltal.FileSystem
{
    public static class Paths
    {
        public static readonly string UserConfigPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Wimpeltal", "user.cfg");

        public static readonly string SaveGameFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", "Wimpeltal");

#if !WIMPELTAL_BROWSER
        // Previous profiles are read in newest-first order, never moved or deleted.
        internal static readonly string[] PreviousProfiles = ["Siedler", "freeserf"];
        internal static readonly string[] PreviousSaveFolders = Array.ConvertAll(PreviousProfiles, profile =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", profile));

        public static string ConfigToRead()
        {
            if (System.IO.File.Exists(UserConfigPath))
                return UserConfigPath;

            foreach (string profile in PreviousProfiles)
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    profile, "user.cfg");
                if (System.IO.File.Exists(path))
                    return path;
            }
            return UserConfigPath;
        }
#endif

        public static readonly string GameDataFolder = AppContext.BaseDirectory;
    }
}
