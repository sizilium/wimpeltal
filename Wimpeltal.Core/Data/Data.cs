/*
 * Data.cs - Game resources file functions
 *
 * Copyright (C) 2014-2017  Wicked_Digger
 * Copyright (C) 2018       Robert Schneckenhaus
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
using System.Collections.Generic;
using System.IO;

namespace Wimpeltal.Data
{
    public struct DataResource
    {
        public Data.Resource Asset;
        public Data.Type Type;
        public uint Count;
        public string Name;

        internal DataResource(Data.Resource asset, Data.Type type, uint count, string name)
        {
            Asset = asset;
            Type = type;
            Count = count;
            Name = name;
        }
    }

    public class Data
    {
        public static readonly DataResource[] dataResources = new DataResource[] {
            new DataResource ( Data.Resource.None,         Data.Type.Unknown,   0,   "error"         ),
            new DataResource ( Data.Resource.ArtLandscape, Data.Type.Sprite,    1,   "art_landscape" ),
            new DataResource ( Data.Resource.Animation,    Data.Type.Animation, 200, "animation"     ),
            new DataResource ( Data.Resource.SerfShadow,   Data.Type.Sprite,    1,   "serf_shadow"   ),
            new DataResource ( Data.Resource.DottedLines,  Data.Type.Sprite,    7,   "dotted_lines"  ),
            new DataResource ( Data.Resource.ArtFlag,      Data.Type.Sprite,    7,   "art_flag"      ),
            new DataResource ( Data.Resource.ArtBox,       Data.Type.Sprite,    14,  "art_box"       ),
            new DataResource ( Data.Resource.CreditsBg,    Data.Type.Sprite,    1,   "credits_bg"    ),
            new DataResource ( Data.Resource.Logo,         Data.Type.Sprite,    1,   "logo"          ),
            new DataResource ( Data.Resource.Symbol,       Data.Type.Sprite,    16,  "symbol"        ),
            new DataResource ( Data.Resource.MapMaskUp,    Data.Type.Sprite,    81,  "map_mask_up"   ),
            new DataResource ( Data.Resource.MapMaskDown,  Data.Type.Sprite,    81,  "map_mask_down" ),
            new DataResource ( Data.Resource.PathMask,     Data.Type.Sprite,    27,  "path_mask"     ),
            new DataResource ( Data.Resource.MapGround,    Data.Type.Sprite,    33,  "map_ground"    ),
            new DataResource ( Data.Resource.PathGround,   Data.Type.Sprite,    10,  "path_ground"   ),
            new DataResource ( Data.Resource.GameObject,   Data.Type.Sprite,    279, "game_object"   ),
            new DataResource ( Data.Resource.FrameTop,     Data.Type.Sprite,    4,   "frame_top"     ),
            new DataResource ( Data.Resource.MapBorder,    Data.Type.Sprite,    10,  "map_border"    ),
            new DataResource ( Data.Resource.MapWaves,     Data.Type.Sprite,    16,  "map_waves"     ),
            new DataResource ( Data.Resource.FramePopup,   Data.Type.Sprite,    4,   "frame_popup"   ),
            new DataResource ( Data.Resource.Indicator,    Data.Type.Sprite,    8,   "indicator"     ),
            new DataResource ( Data.Resource.Font,         Data.Type.Sprite,    44,  "font"          ),
            new DataResource ( Data.Resource.FontShadow,   Data.Type.Sprite,    44,  "font_shadow"   ),
            new DataResource ( Data.Resource.Icon,         Data.Type.Sprite,    318, "icon"          ),
            new DataResource ( Data.Resource.MapObject,    Data.Type.Sprite,    194, "map_object"    ),
            new DataResource ( Data.Resource.MapShadow,    Data.Type.Sprite,    194, "map_shadow"    ),
            new DataResource ( Data.Resource.PanelButton,  Data.Type.Sprite,    145, "panel_button"  ),
            new DataResource ( Data.Resource.FrameBottom,  Data.Type.Sprite,    26,  "frame_bottom"  ),
            new DataResource ( Data.Resource.SerfTorso,    Data.Type.Sprite,    541, "serf_torso"    ),
            new DataResource ( Data.Resource.SerfHead,     Data.Type.Sprite,    630, "serf_head"     ),
            new DataResource ( Data.Resource.FrameSplit,   Data.Type.Sprite,    3,   "frame_split"   ),
            new DataResource ( Data.Resource.Sound,        Data.Type.Sound,     90,  "sound"         ),
            new DataResource ( Data.Resource.Music,        Data.Type.Music,     7,   "music"         ),
            new DataResource ( Data.Resource.Cursor,       Data.Type.Sprite,    1,   "cursor"        )
        };

        public enum Type
        {
            Unknown,
            Sprite,
            Animation,
            Sound,
            Music
        }

        public enum Resource
        {
            None,
            ArtLandscape,
            Animation,
            SerfShadow,
            DottedLines,
            ArtFlag,
            ArtBox,
            CreditsBg,
            Logo,
            Symbol,
            MapMaskUp,
            MapMaskDown,
            PathMask,
            MapGround,
            PathGround,
            GameObject,
            FrameTop,
            MapBorder,
            MapWaves,
            FramePopup,
            Indicator,
            Font,
            FontShadow,
            Icon,
            MapObject,
            MapShadow,
            PanelButton,
            FrameBottom,
            SerfTorso,
            SerfHead,
            FrameSplit,
            Sound,
            Music,
            Cursor,
            UIText, // new UI text font
            SpeedButtons // new speed buttons (custom)
        }

        protected DataSource dataSource = null;
        static Data instance = new Data();

        protected Data()
        {

        }

        public static Data GetInstance()
        {
            return instance;
        }

        public bool Load(string path)
        {
            dataSource = null;
            IEnumerable<string> searchPaths = !string.IsNullOrWhiteSpace(path)
                ? new[] { path }
                : GetStandardSearchPaths();

            foreach (var searchPath in searchPaths)
            {
                var source = new GameAssetSource(searchPath);

                if (source.Check() && source.Load().HasFlag(DataLoadResult.GraphicsLoaded))
                {
                    Log.Info.Write(ErrorSystemType.Data, $"Game data found in '{source.Path}'.");
                    dataSource = source;
                    return true;
                }
            }

            return false;
        }

        public DataSource GetDataSource()
        {
            return dataSource;
        }

        public static Type GetResourceType(Resource resource)
        {
            return dataResources[(int)resource].Type;
        }
        public static uint GetResourceCount(Resource resource)
        {
            return dataResources[(int)resource].Count;
        }

        public static string GetResourceName(Resource resource)
        {
            return dataResources[(int)resource].Name;
        }

        // Return standard game data search paths for current platform.
        static IEnumerable<string> GetStandardSearchPaths()
        {
            yield return Path.Combine(AppContext.BaseDirectory, "Daten");
            yield return AppContext.BaseDirectory;
            yield return Path.Combine(Environment.CurrentDirectory, "Daten");
            yield return Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..", "Daten"));
            yield return Environment.CurrentDirectory;
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wimpeltal");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Wimpeltal");
#if !WIMPELTAL_BROWSER
            foreach (string profile in FileSystem.Paths.PreviousProfiles)
            {
                yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), profile);
                yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), profile);
            }
#endif
        }
    }
}
