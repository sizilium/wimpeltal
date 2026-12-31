/*
 * UserConfig.cs - User settings storage
 *
 * Copyright (C) 2019-2020  Robert Schneckenhaus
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
using Wimpeltal.Localization;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Wimpeltal
{
    public static class UserConfig
    {
        // Game
        const Option DefaultOptions = Option.MessagesImportant | Option.MessagesAll | Option.MessagesMost | Option.MessagesFew;
        // Audio
        const bool DefaultMusic = true;
        const bool DefaultSound = true;
        const float DefaultVolume = 1.0f;
        // Video
        public const int DefaultMonitorIndex = 0;
        public const int DefaultWindowX = 20;
        public const int DefaultWindowY = 40;
        const int DefaultResolutionX = 1280;
        const int DefaultResolutionY = 960;
        const bool DefaultFullscreen = false;
        // Logging
#if DEBUG
        public const Log.Level DefaultLogLevel = Log.Level.Verbose;
#else
        public const Log.Level DefaultLogLevel = Log.Level.Error;
#endif
        public const long DefaultMaxLogSize = 10 * 1024 * 1024; // 10 MB
        public const long MinLogSize = 1024;
        public const string DefaultLogFile = "Wimpeltal.log";
        const bool DefaultLogToConsole = false;
        // Multiplayer
        public const string DefaultServerName = "Wimpeltal";
        public const int MinServerNameLength = 3;
        public const int MaxServerNameLength = 12;

        public static class Game
        {
            public static Option Options { get; set; } = DefaultOptions;
            public static int LastMission { get; set; } = 1;
            public static string Language
            {
                get => LanguageSettings.Preference;
                set => LanguageSettings.Apply(value);
            }
        }

        public static class Audio
        {
            public static bool Music { get; set; } = DefaultMusic;
            public static bool Sound { get; set; } = DefaultSound;
            public static float Volume { get; set; } = DefaultVolume;
        }

        public static class Video
        {
            public static int MonitorIndex { get; set; } = DefaultMonitorIndex;
            public static int WindowX { get; set; } = DefaultWindowX;
            public static int WindowY { get; set; } = DefaultWindowY;
            public static int ResolutionWidth { get; set; } = DefaultResolutionX;
            public static int ResolutionHeight { get; set; } = DefaultResolutionY;
            public static bool Fullscreen { get; set; } = DefaultFullscreen;
        }

        public static class Logging
        {
            public static Log.Level LogLevel { get; set; } = DefaultLogLevel;
            public static long MaxLogSize { get; set; } = DefaultMaxLogSize;
            public static string LogFileName { get; set; } = DefaultLogFile;
            public static bool LogToConsole { get; set; } = DefaultLogToConsole;
        }

        public static class Multiplayer
        {
            static string serverName = DefaultServerName;

            /// <summary>
            /// Name of the own server which other players see.
            /// </summary>
            public static string ServerName
            {
                get => serverName;
                set => serverName = IsValidServerName(value) ? value : DefaultServerName;
            }

            /// <summary>
            /// Server addresses (IPs or host names) which were entered manually.
            /// They are checked for running servers in addition to the local network.
            /// </summary>
            public static List<string> ServerAddresses { get; } = new List<string>();

            /// <summary>
            /// Session of the last joined multiplayer game and the token of the own player in it.
            /// They are used to get the own player back when rejoining a running game (e.g. after a crash).
            /// </summary>
            public static ulong RejoinSession { get; set; } = 0;
            public static ulong RejoinToken { get; set; } = 0;

            /// <summary>
            /// Server names must have 3 to 12 characters and only contain letters and digits.
            /// </summary>
            public static bool IsValidServerName(string name)
            {
                return name != null &&
                    name.Length >= MinServerNameLength &&
                    name.Length <= MaxServerNameLength &&
                    name.All(IsValidServerNameCharacter);
            }

            public static bool IsValidServerNameCharacter(char c)
            {
                return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
            }
        }

        public static bool Load(string filename)
        {
            try
            {
                var configFile = new ConfigFile();

                if (!configFile.Load(filename))
                {
                    Log.Info.Write(ErrorSystemType.Config, "Fallback to default settings.");
                    SetDefaults();
                    
                    try
                    {
                        if (Save(filename))
                        {
                            Log.Info.Write(ErrorSystemType.Config, $"Saved default settings to config file '{filename}'.");
                            return false;
                        }
                    }
                    catch
                    {
                        // ignore
                    }

                    Log.Info.Write(ErrorSystemType.Config, $"Failed to save settings to config file '{filename}'.");
                    return false;
                }


                // Game
                const string game = "game";
                if (int.TryParse(configFile.Value(game, "options", ((int)DefaultOptions).ToString()), out int options))
                    Game.Options = (Option)options | Option.MessagesImportant; // MessagesImportant must be always set
                Game.LastMission = int.TryParse(configFile.Value(game, "last_mission", "1"), out int number)
                    && number > 0 && number <= GameInfo.GetMissionCount() ? number : 1;
                string language = configFile.Value(game, "language", "system");
                if (!LanguageSettings.IsSupported(language))
                {
                    Log.Warn.Write(ErrorSystemType.Config, $"Unsupported language '{language}'; using the system language.");
                    language = "system";
                }
                Game.Language = language;


                // Audio
                const string audio = "audio";
                Audio.Music = configFile.Value(audio, "music", DefaultMusic);
                Audio.Sound = configFile.Value(audio, "sound", DefaultSound);

                if (float.TryParse(configFile.Value(audio, "volume", DefaultVolume.ToString()), NumberStyles.Float, CultureInfo.InvariantCulture, out float volume))
                    Audio.Volume = volume;


                // Video
                const string video = "video";
                if (int.TryParse(configFile.Value(video, "monitor_index", DefaultMonitorIndex.ToString()), out int monitorIndex))
                    Video.MonitorIndex = monitorIndex;
                if (int.TryParse(configFile.Value(video, "window_x", DefaultWindowX.ToString()), out int windowX))
                    Video.WindowX = windowX;
                if (int.TryParse(configFile.Value(video, "window_y", DefaultWindowY.ToString()), out int windowY))
                    Video.WindowY = windowY;
                if (int.TryParse(configFile.Value(video, "resolution_width", DefaultResolutionX.ToString()), out int resolutionWidth))
                    Video.ResolutionWidth = resolutionWidth;
                if (int.TryParse(configFile.Value(video, "resolution_height", DefaultResolutionY.ToString()), out int resolutionHeight))
                    Video.ResolutionHeight = resolutionHeight;
                Video.Fullscreen = configFile.Value(video, "fullscreen", DefaultFullscreen);

                // Logging
                const string logging = "logging";
                Logging.LogLevel = configFile.Value(logging, "level", DefaultLogLevel);
                if (long.TryParse(configFile.Value(logging, "max_log_size", DefaultMaxLogSize.ToString()), out long maxLogSize))
                    Logging.MaxLogSize = maxLogSize;
                Logging.LogFileName = configFile.Value(logging, "log_file", DefaultLogFile);
                Logging.LogToConsole = configFile.Value(logging, "log_to_console", DefaultLogToConsole);

                if (Logging.MaxLogSize < MinLogSize)
                    Logging.MaxLogSize = MinLogSize;

                // Multiplayer
                const string multiplayer = "multiplayer";
                Multiplayer.ServerName = configFile.Value(multiplayer, "server_name", DefaultServerName);
#if !WIMPELTAL_BROWSER
                foreach (string profile in FileSystem.Paths.PreviousProfiles)
                {
                    if (string.Equals(Logging.LogFileName, profile + ".log", StringComparison.OrdinalIgnoreCase))
                        Logging.LogFileName = DefaultLogFile;
                    if (string.Equals(Multiplayer.ServerName, profile, StringComparison.OrdinalIgnoreCase))
                        Multiplayer.ServerName = DefaultServerName;
                }
#endif
                Multiplayer.ServerAddresses.Clear();
                Multiplayer.ServerAddresses.AddRange(configFile.Value(multiplayer, "server_addresses", "")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct());
                Multiplayer.RejoinSession = ulong.TryParse(configFile.Value(multiplayer, "rejoin_session", "0"), out ulong session) ? session : 0;
                Multiplayer.RejoinToken = ulong.TryParse(configFile.Value(multiplayer, "rejoin_token", "0"), out ulong token) ? token : 0;

                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool Save(string filename)
        {
            try
            {
                var configFile = new ConfigFile();

                // Game
                const string game = "game";
                configFile.SetValue(game, "options", Game.Options);
                configFile.SetValue(game, "last_mission", Game.LastMission);
                configFile.SetValue(game, "language", Game.Language);

                // Audio
                const string audio = "audio";
                configFile.SetValue(audio, "music", Audio.Music);
                configFile.SetValue(audio, "sound", Audio.Sound);
                configFile.SetValue(audio, "volume", Audio.Volume);

                // Video
                const string video = "video";
                configFile.SetValue(video, "monitor_index", Video.MonitorIndex);
                configFile.SetValue(video, "window_x", Video.WindowX);
                configFile.SetValue(video, "window_y", Video.WindowY);
                configFile.SetValue(video, "resolution_width", Video.ResolutionWidth);
                configFile.SetValue(video, "resolution_height", Video.ResolutionHeight);
                configFile.SetValue(video, "fullscreen", Video.Fullscreen);

                // Logging
                const string logging = "logging";
                configFile.SetValue(logging, "level", Logging.LogLevel);
                configFile.SetValue(logging, "max_log_size", Logging.MaxLogSize);
                configFile.SetValue(logging, "log_file", Logging.LogFileName);
                configFile.SetValue(logging, "log_to_console", Logging.LogToConsole);

                // Multiplayer
                const string multiplayer = "multiplayer";
                configFile.SetValue(multiplayer, "server_name", Multiplayer.ServerName);
                configFile.SetValue(multiplayer, "server_addresses", string.Join(",", Multiplayer.ServerAddresses));
                configFile.SetValue(multiplayer, "rejoin_session", Multiplayer.RejoinSession.ToString());
                configFile.SetValue(multiplayer, "rejoin_token", Multiplayer.RejoinToken.ToString());

                return configFile.Save(filename);
            }
            catch
            {
                return false;
            }
        }

        public static bool SaveLanguage(string language, string filename)
        {
            string previous = Game.Language;
            Game.Language = language;
            if (Save(filename))
                return true;

            Game.Language = previous;
            Log.Error.Write(ErrorSystemType.Config, $"Failed to save language preference to '{filename}'; restored '{previous}'.");
            return false;
        }

        public static void SetDefaults()
        {
            Game.Options = DefaultOptions;
            Game.Language = "system";

            Audio.Music = DefaultMusic;
            Audio.Sound = DefaultSound;
            Audio.Volume = DefaultVolume;

            Video.MonitorIndex = DefaultMonitorIndex;
            Video.WindowX = DefaultWindowX;
            Video.WindowY = DefaultWindowY;
            Video.ResolutionWidth = DefaultResolutionX;
            Video.ResolutionHeight = DefaultResolutionY;
            Video.Fullscreen = DefaultFullscreen;

            Logging.LogLevel = DefaultLogLevel;
            Logging.MaxLogSize = DefaultMaxLogSize;
            Logging.LogFileName = DefaultLogFile;
            Logging.LogToConsole = DefaultLogToConsole;

            Multiplayer.ServerName = DefaultServerName;
            Multiplayer.ServerAddresses.Clear();
            Multiplayer.RejoinSession = 0;
            Multiplayer.RejoinToken = 0;
        }
    }
}
