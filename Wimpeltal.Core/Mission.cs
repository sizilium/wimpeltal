/*
 * Mission.cs - Predefined game mission maps
 *
 * Copyright (C) 2013-2017  Jon Lund Steffensen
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
using System.Collections.Generic;
using System.Linq;
using Wimpeltal.Localization;

namespace Wimpeltal
{
    using MapPos = UInt32;

    internal class Character
    {
        public Character(PlayerFace face, Func<string> name, Func<string> characterization)
        {
            Face = face;
            getName = name;
            getCharacterization = characterization;
        }

        public PlayerFace Face;
        readonly Func<string> getName;
        readonly Func<string> getCharacterization;
        public string Name => getName();
        public string Characterization => getCharacterization();
        public string Trait => Strings.ResourceManager.GetString($"Trait_{Face}", Strings.Culture);
        public string TraitHint => Strings.ResourceManager.GetString($"Trait_{Face}_Hint", Strings.Culture);
    }

    public class PlayerInfo
    {
        internal static readonly Character[] Characters =
        [
            new Character(PlayerFace.None, () => Strings.Character_None_Name, () => Strings.Character_None_Description),
            new Character(PlayerFace.LadyAmalie, () => Strings.Character_LadyAmalie_Name, () => Strings.Character_LadyAmalie_Description),
            new Character(PlayerFace.KumpyOnefinger, () => Strings.Character_KumpyOnefinger_Name, () => Strings.Character_KumpyOnefinger_Description),
            new Character(PlayerFace.Balduin, () => Strings.Character_Balduin_Name, () => Strings.Character_Balduin_Description),
            new Character(PlayerFace.Frollin, () => Strings.Character_Frollin_Name, () => Strings.Character_Frollin_Description),
            new Character(PlayerFace.Kallina, () => Strings.Character_Kallina_Name, () => Strings.Character_Kallina_Description),
            new Character(PlayerFace.Rasparuk, () => Strings.Character_Rasparuk_Name, () => Strings.Character_Rasparuk_Description),
            new Character(PlayerFace.CountAldaba, () => Strings.Character_CountAldaba_Name, () => Strings.Character_CountAldaba_Description),
            new Character(PlayerFace.KingRolph, () => Strings.Character_KingRolph_Name, () => Strings.Character_KingRolph_Description),
            new Character(PlayerFace.HomenDoublehorn, () => Strings.Character_HomenDoublehorn_Name, () => Strings.Character_HomenDoublehorn_Description),
            new Character(PlayerFace.Sollok, () => Strings.Character_Sollok_Name, () => Strings.Character_Sollok_Description),
            new Character(PlayerFace.Enemy, () => Strings.Character_Enemy_Name, () => Strings.Character_Enemy_Description),
            new Character(PlayerFace.You, () => Strings.Character_You_Name, () => Strings.Character_You_Description),
            new Character(PlayerFace.Friend, () => Strings.Character_Friend_Name, () => Strings.Character_Friend_Description)
        ];

        internal static readonly Color[] PlayerColors =
        [
            new() {Red = 0x00, Green = 0xe3, Blue = 0xe3}, // Blue
            new() {Red = 0xcf, Green = 0x63, Blue = 0x63}, // Red
            new() {Red = 0xdf, Green = 0x7f, Blue = 0xef}, // Magenta
            new() {Red = 0xef, Green = 0xef, Blue = 0x8f}, // Yellow
            new() {Red = 88, Green = 205, Blue = 87},    // Green
            new() {Red = 255, Green = 147, Blue = 45},   // Orange
            new() {Red = 86, Green = 135, Blue = 255},   // Royal blue
            new() {Red = 248, Green = 241, Blue = 235}   // Ivory
        ];

        public static PlayerInfo Create(uint playerIndex, PlayerFace character, uint intelligence, uint supplies)
        {
            int colorIndex = character.GetColorIndex();

            if (colorIndex == -1)
                colorIndex = (int)playerIndex;

            return new PlayerInfo(character, PlayerColors[colorIndex], intelligence, supplies);
        }

        internal struct Position
        {
            public Position(int column, int row)
            {
                Column = column;
                Row = row;
            }

            public int Column;
            public int Row;

            public static readonly Position None = new Position() { Column = -1, Row = -1 };
        }

        internal struct Preset
        {
            public Preset(uint character, uint intelligence, uint supplies, Position castlePosition)
                : this(character, intelligence, supplies, castlePosition, RivalRules.Default)
            {
            }

            public Preset(uint character, uint intelligence, uint supplies, Position castlePosition, RivalRules rules)
            {
                Character = Characters[character];
                Intelligence = intelligence;
                Supplies = supplies;
                Castle = castlePosition;
                Rules = rules;
            }

            public Character Character;
            public uint Intelligence;
            public uint Supplies;
            public Position Castle;
            public RivalRules Rules;
        }

        public uint Intelligence { get; set; }
        public uint Supplies { get; set; }
        public PlayerFace Face { get; private set; }
        // Missions and online seats inherit their portrait's strategy. A free
        // game can assign any strategy, including the neutral one (None).
        internal PlayerFace? SelectedCharacter { get; set; }
        internal PlayerFace Strategy => SelectedCharacter ?? Face;
        internal Color Color { get; set; }
        internal Position CastlePosition { get; set; }
        // Only used when a mission creates its AI. The AI saves the switches itself.
        internal RivalRules Rules { get; set; } = RivalRules.Default;

        internal PlayerInfo(Random random)
        {
            var character = (((random.Next() * 10u) >> 16) + 1u) & 0xFFu;

            SetCharacter((PlayerFace)character);

            Intelligence = ((random.Next() * 41u) >> 16) & 0xFFu;
            Supplies = ((random.Next() * 41u) >> 16) & 0xFFu;
            _ = random.Next(); // Keep the original four draws per slot for existing map seeds.
            CastlePosition = Position.None;
        }

        internal PlayerInfo(PlayerFace character, Color color,
             uint intelligence, uint supplies)
        {
            SetCharacter(character);

            Color = color;
            Intelligence = intelligence;
            Supplies = supplies;
            CastlePosition = Position.None;
        }

        public void SetCharacter(PlayerFace character)
        {
            Face = character;
        }

        public bool HasCastle => CastlePosition.Column >= 0;
    }

    internal enum RiverAmount { None, Few, Many }
    internal enum VictoryCondition { Castle, AllMilitary }

    public partial class GameInfo
    {
        internal struct Mission
        {
            internal Mission(Func<string> name, Random random, params PlayerInfo.Preset[] players)
            {
                Name = name;
                Random = random;
                Players = players;
                Landscape = MissionLandscape.Classic;
                TextKey = null;
                PennantMinutes = null;
            }

            public Func<string> Name;
            public bool IsIntro;
            public Random Random;
            public PlayerInfo.Preset[] Players;
            public MissionLandscape Landscape;
            // Resource stem of subtitle, briefing and epilogue, e.g. "Mission_Start".
            public string TextKey;
            // A win within [0] minutes earns three pennants, within [1] two, within [2] one.
            public uint[] PennantMinutes;
        }

        static readonly Mission IntroMission = new Mission
        (
            () => Strings.Mission_Intro,
            new Random(),
            new PlayerInfo.Preset(1, 0, 10, PlayerInfo.Position.None),
            new PlayerInfo.Preset(2, 0, 10, PlayerInfo.Position.None),
            new PlayerInfo.Preset(3, 0, 10, PlayerInfo.Position.None),
            new PlayerInfo.Preset(4, 0, 10, PlayerInfo.Position.None)
        ) { IsIntro = true };

        // One opponent of a campaign mission. Intelligence and supplies are separate:
        // intelligence makes a careful builder (site search, fewer wrong decisions,
        // recruiting pace), supplies set the starting army. Supplies 0/10/20/30/40 give
        // 10/30/60/100/200 sword and shield sets (Inventory.SuppliesTemplates), and in
        // measurements the army decided the fights while intelligence hardly did.
        readonly record struct Rival(PlayerFace Face, uint Intelligence, uint Supplies, RivalRules? Rules = null);

        static Rival R(PlayerFace face, uint intelligence, uint supplies, RivalRules? rules = null) =>
            new(face, intelligence, supplies, rules);

        // Each stage is a fresh map. Preserve level numbers,
        // seeds and localized names so campaign progress and saved games keep their identity.
        static Mission Campaign(string code, string seed, MissionLandscape landscape, uint[] pennantMinutes,
            params Rival[] rivals)
        {
            int index = missionCount++;
            var players = new PlayerInfo.Preset[rivals.Length + 1];
            // Blue keeps the starting reserve of earlier versions: 40, falling to 34 from mission 13.
            uint supplies = Math.Max(34u, 40 - (uint)index / 2);
            players[0] = new PlayerInfo.Preset((uint)PlayerFace.You, 40, supplies, PlayerInfo.Position.None);
            for (int i = 0; i < rivals.Length; ++i)
                players[i + 1] = new PlayerInfo.Preset((uint)rivals[i].Face, rivals[i].Intelligence, rivals[i].Supplies,
                    PlayerInfo.Position.None, rivals[i].Rules ?? RivalRules.Default);
            string key = "Mission_" + code;
            return new Mission(() => Strings.ResourceManager.GetString(key, Strings.Culture), new Random(seed), players)
            {
                Landscape = landscape,
                // Texts use their own prefix: "Mission_" keys are the untranslated mission codes.
                TextKey = "MissionText_" + code,
                PennantMinutes = pennantMinutes
            };
        }

        static int missionCount;
        internal const int StoneRingLevel = 31;

        // Pennant times (minutes for three, two and one pennants) follow one rule:
        // reference R = 45 + 10 per rival + a third of the rivals' starting knights,
        // three pennants within R, two within 1.5 R, one within 2.5 R (rounded up to 5).
        // A human needs longer than the AI on blue (mission 1 took it 109 min with a
        // larger rival army), so the one-pennant time is generous.
        static readonly Mission[] missions =
        [
            // Mean rival intelligence rises each mission, including transitions
            // to larger groups. Rival supplies, personalities and rules are independent.
            // 1-10: duels. Small armies, competent builders; 1-3 never attack.
            Campaign("Start", "6851231761241723", MissionLandscape.Classic, [65, 95, 155],
                R(PlayerFace.Balduin, 20, 4, RivalRules.PeacefulWithin(6))),
            Campaign("Station", "3571145853242552", MissionLandscape.Lakes, [65, 95, 160],
                R(PlayerFace.LadyAmalie, 22, 6, RivalRules.PeacefulWithin(10))),
            Campaign("Unity", "5255183871528368", MissionLandscape.Classic, [65, 100, 160],
                R(PlayerFace.KumpyOnefinger, 24, 8, RivalRules.Peaceful)),
            Campaign("Wave", "2148837876542462", MissionLandscape.Classic, [65, 100, 165],
                R(PlayerFace.Frollin, 25, 10)),
            Campaign("Export", "7481174511656141", MissionLandscape.Highlands, [70, 105, 170],
                R(PlayerFace.Kallina, 26, 12)),
            Campaign("Option", "7658682285642153", MissionLandscape.LakesAndHills, [70, 105, 175],
                R(PlayerFace.Rasparuk, 27, 14)),
            Campaign("Record", "8741522265745558", MissionLandscape.Classic, [75, 110, 180],
                R(PlayerFace.CountAldaba, 28, 16)),
            Campaign("Scale", "3466712254821231", MissionLandscape.Classic, [75, 110, 185],
                R(PlayerFace.KingRolph, 29, 18)),
            Campaign("Sign", "2325651488512437", MissionLandscape.LakesAndHills, [75, 115, 190],
                R(PlayerFace.HomenDoublehorn, 30, 20)),
            Campaign("Acorn", "2186713225885213", MissionLandscape.Lakes, [80, 120, 195],
                R(PlayerFace.Sollok, 31, 22)),
            // 11-21: two rivals, one careful builder and one with the larger army.
            Campaign("Chopper", "8115255747432164", MissionLandscape.Highlands, [95, 140, 235],
                R(PlayerFace.LadyAmalie, 33, 12), R(PlayerFace.Balduin, 30, 16)),
            Campaign("Gate", "4682144832344481", MissionLandscape.LakesAndHills, [95, 145, 240],
                R(PlayerFace.KumpyOnefinger, 33, 13), R(PlayerFace.Frollin, 31, 17)),
            Campaign("Island", "1748482627331142", MissionLandscape.Classic, [100, 150, 245],
                R(PlayerFace.Balduin, 34, 14), R(PlayerFace.Rasparuk, 31, 18)),
            Campaign("Legion", "7516388234147731", MissionLandscape.Classic, [100, 150, 250],
                R(PlayerFace.Kallina, 34, 15), R(PlayerFace.LadyAmalie, 32, 19)),
            Campaign("Piece", "8888577587531661", MissionLandscape.LakesAndHills, [105, 155, 255],
                R(PlayerFace.Frollin, 35, 16), R(PlayerFace.CountAldaba, 32, 20)),
            Campaign("Rival", "2143826575368646", MissionLandscape.Lakes, [105, 155, 260],
                R(PlayerFace.KumpyOnefinger, 35, 17), R(PlayerFace.KingRolph, 33, 21)),
            Campaign("Savage", "1626428424375742", MissionLandscape.Classic, [110, 160, 265],
                R(PlayerFace.Rasparuk, 36, 18), R(PlayerFace.Kallina, 33, 22)),
            Campaign("Xaver", "2554648721588814", MissionLandscape.Lakes, [110, 165, 270],
                R(PlayerFace.Balduin, 36, 19), R(PlayerFace.HomenDoublehorn, 34, 23)),
            Campaign("Blade", "4611377881351255", MissionLandscape.Highlands, [115, 170, 280],
                R(PlayerFace.LadyAmalie, 37, 20), R(PlayerFace.Sollok, 34, 24)),
            Campaign("Beacon", "1563575811511138", MissionLandscape.Classic, [115, 170, 285],
                R(PlayerFace.Kallina, 37, 21), R(PlayerFace.KingRolph, 35, 25)),
            Campaign("Pasture", "8264176523346364", MissionLandscape.Highlands, [120, 175, 290],
                R(PlayerFace.CountAldaba, 38, 22), R(PlayerFace.HomenDoublehorn, 35, 26)),
            // 22-26: three rivals.
            Campaign("Omnus", "5824768177786551", MissionLandscape.Classic, [130, 195, 325],
                R(PlayerFace.Balduin, 37, 16), R(PlayerFace.LadyAmalie, 35, 18), R(PlayerFace.Frollin, 39, 20)),
            Campaign("Tribute", "8145165511542741", MissionLandscape.Lakes, [135, 200, 335],
                R(PlayerFace.Kallina, 37, 17), R(PlayerFace.Rasparuk, 36, 19), R(PlayerFace.KumpyOnefinger, 39, 21)),
            Campaign("Fountain", "7246255846154152", MissionLandscape.LakesAndHills, [140, 205, 340],
                R(PlayerFace.LadyAmalie, 38, 18), R(PlayerFace.KingRolph, 36, 20), R(PlayerFace.Balduin, 39, 22)),
            Campaign("Chude", "8848182118675726", MissionLandscape.Classic, [140, 210, 350],
                R(PlayerFace.Frollin, 38, 19), R(PlayerFace.Kallina, 36, 21), R(PlayerFace.HomenDoublehorn, 40, 23)),
            Campaign("Trailer", "6415765782868162", MissionLandscape.LakesAndHills, [145, 215, 360],
                R(PlayerFace.Rasparuk, 39, 20), R(PlayerFace.KumpyOnefinger, 36, 22), R(PlayerFace.CountAldaba, 40, 24)),
            // 27-31: four rivals, ending with the strongest builders.
            Campaign("Canyon", "6778312251133471", MissionLandscape.LakesAndHills, [175, 260, 430],
                R(PlayerFace.KingRolph, 39, 18), R(PlayerFace.Frollin, 37, 20), R(PlayerFace.Sollok, 40, 22), R(PlayerFace.Balduin, 38, 24)),
            Campaign("Repress", "6474687882256538", MissionLandscape.Classic, [180, 265, 440],
                R(PlayerFace.HomenDoublehorn, 39, 19), R(PlayerFace.CountAldaba, 37, 21), R(PlayerFace.LadyAmalie, 40, 23), R(PlayerFace.KumpyOnefinger, 39, 25)),
            Campaign("Yoki", "7538524342484531", MissionLandscape.Classic, [185, 275, 455],
                R(PlayerFace.Kallina, 39, 20), R(PlayerFace.Sollok, 38, 22), R(PlayerFace.Rasparuk, 40, 24), R(PlayerFace.KingRolph, 39, 26)),
            Campaign("Passive", "7776454683513662", MissionLandscape.Lakes, [190, 280, 470],
                R(PlayerFace.CountAldaba, 40, 21), R(PlayerFace.KingRolph, 39, 23), R(PlayerFace.HomenDoublehorn, 40, 25), R(PlayerFace.Kallina, 39, 27)),
            Campaign("Pyrdacor", "5263784753748468", MissionLandscape.Highlands, [195, 290, 480],
                R(PlayerFace.Sollok, 40, 22), R(PlayerFace.HomenDoublehorn, 40, 24), R(PlayerFace.KingRolph, 40, 26), R(PlayerFace.CountAldaba, 40, 28)),
            Campaign("StoneRing", "6482472353186732", MissionLandscape.Classic, [85, 125, 210],
                R(PlayerFace.Frollin, 40, 36)),
        ];

        // A handful of clearly different landscapes. Classic keeps the generator defaults
        // (and the exact maps of earlier versions for the same seed).
        // Measured over the 31 mission seeds (share of the map, mean): Classic 5 % water and
        // 19 % mountains; Lakes 21 % and 6 %; Highlands 1 % and 36 %; LakesAndHills 11 % and 12 %.
        // A lower spikyness lifts the terrain (more mountains), a higher water level floods
        // more basins and a larger lake area lets each basin grow further.
        internal static LandscapeParameters LandscapeOf(MissionLandscape landscape) => landscape switch
        {
            MissionLandscape.Lakes => new(60, 30, 0x9999),
            MissionLandscape.Highlands => new(20, 14, 0x7800),
            MissionLandscape.LakesAndHills => new(60, 30, 0x8000),
            _ => LandscapeParameters.Classic
        };

        /// <summary>Subtitle, briefing or epilogue of a campaign mission in the current language.</summary>
        public static string GetMissionText(uint mission, MissionText part, bool classic = false, bool previous = false, bool rivers = true)
        {
            if (mission == TribockLevel)
                return Strings.ResourceManager.GetString("MissionText_Tribock_" + part, Strings.Culture) ?? "";
            if (mission >= missions.Length) return "";
            string key = missions[mission].TextKey + "_" + part;
            if (rivers && !classic && !previous && mission is 6 or 14 && part != MissionText.Subtitle &&
                Strings.ResourceManager.GetString("River" + key, Strings.Culture) is string riverText)
                return riverText;
            if (classic && Strings.ResourceManager.GetString("Classic" + key, Strings.Culture) is string oldText)
                return oldText;
            if (previous && Strings.ResourceManager.GetString("Previous" + key, Strings.Culture) is string previousText)
                return previousText;
            return Strings.ResourceManager.GetString(key, Strings.Culture) ?? "";
        }

        public static string MissionGoalText(string key) =>
            Strings.ResourceManager.GetString("MissionGoal_" + key, Strings.Culture) ?? "";

        public static MissionLandscape GetMissionLandscape(uint mission) =>
            mission < missions.Length ? missions[mission].Landscape : MissionLandscape.Classic;

        /// <summary>Seconds of game time for three, two and one pennants (ascending).</summary>
        public static uint[] GetMissionPennantSeconds(uint mission) => mission == TribockLevel ? [600, 1200, 1800] : mission < missions.Length
            ? missions[mission].PennantMinutes.Select(minutes => (minutes * WarTime(mission) + 499) / 500 * 5 * 60).ToArray() : [];

        // Percent of the table above since missions from 6 onward demand conquests (2.3.176).
        static uint WarTime(uint mission) => mission switch { < FirstWarLevel => 100, < 9 => 120, < 24 => 140, _ => 200 };

        /* Tutorials 1-6 (Amiga mission_table entries 0..5): one human
           player, castle placed by the player. */
        static readonly Mission[] tutorials = new Mission[]
        {
            new Mission(
                () => Strings.Mission_Tutorial1,
                new Random("3762665523225478"),
                new PlayerInfo.Preset(12, 40, 30, PlayerInfo.Position.None)
            ),
            new Mission(
                () => Strings.Mission_Tutorial2,
                new Random("1616118277634871"),
                new PlayerInfo.Preset(12, 40, 30, PlayerInfo.Position.None)
            ),
            new Mission(
                () => Strings.Mission_Tutorial3,
                new Random("2418554743842118"),
                new PlayerInfo.Preset(12, 40, 30, PlayerInfo.Position.None)
            ),
            new Mission(
                () => Strings.Mission_Tutorial4,
                new Random("4454333314864658"),
                new PlayerInfo.Preset(12, 40, 30, PlayerInfo.Position.None)
            ),
            new Mission(
                () => Strings.Mission_Tutorial5,
                new Random("4264118313621432"),
                new PlayerInfo.Preset(12, 40, 30, PlayerInfo.Position.None)
            ),
            new Mission(
                () => Strings.Mission_Tutorial6,
                new Random("2487251185361288"),
                new PlayerInfo.Preset(12, 40, 30, PlayerInfo.Position.None)
            )
        };

        public uint MapSize { get; set; }
        internal RiverAmount Rivers { get; set; } = RiverAmount.Few;
        internal VictoryCondition? CustomVictory { get; set; }
        internal bool? CustomTribock { get; set; }

        // Map generation advances the seed. Keep the menu choices independent
        // of the running game and start every rematch from a fresh copy.
        internal GameInfo CopyCustomSetup() => new GameInfo(new Random(Seed), MapSize,
            Players.Where(p => p != null).Select(p =>
                new PlayerInfo(p.Face, p.Color, p.Intelligence, p.Supplies)
                { SelectedCharacter = p.SelectedCharacter }).ToArray())
        { Rivers = Rivers, CustomVictory = CustomVictory, CustomTribock = CustomTribock };

        public string Seed => RandomBase.ToString();

        internal Random RandomBase { get; private set; }

        public uint PlayerCount => (uint)players.Count;
        public uint MultiplayerPlayerCount => (uint)players.Count(p => p != null);
        public uint FirstFreeMultiplayerPlayerIndex
        {
            get
            {
                var firstFreeSlot = players.Select((p, index) => new { p, index }).FirstOrDefault(r => r.p == null);

                if (firstFreeSlot != null)
                    return (uint)firstFreeSlot.index;

                return PlayerCount;
            }
        }

        public IReadOnlyList<PlayerInfo> Players => players.AsReadOnly();

        readonly List<PlayerInfo> players = new(4);
        readonly string name = "";
        readonly Func<string> missionName;
        readonly bool intro = false;
        // Only campaign presets override the classic landscape parameters.
        internal LandscapeParameters? Landscape { get; set; }
        int gameType; // Game.GameType
        uint level = 0;

        GameInfo(Mission missionPreset)
        {
            // Double the available land for the final five-player missions.
            MapSize = missionPreset.Players.Length == 5 ? 4u : 3u;
            missionName = missionPreset.Name;
            RandomBase = missionPreset.Random;
            intro = missionPreset.IsIntro;
            Landscape = missionPreset.Landscape == MissionLandscape.Classic
                ? null : LandscapeOf(missionPreset.Landscape);
            gameType = (int)Game.GameType.Mission;

            for (int i = 0; i < missionPreset.Players.Length; ++i)
            {
                var playerInfo = missionPreset.Players[i];
                var character = playerInfo.Character.Face;
                var player = new PlayerInfo(character, PlayerInfo.PlayerColors[i],
                    playerInfo.Intelligence, playerInfo.Supplies);
                player.CastlePosition = playerInfo.Castle;
                player.Color = PlayerInfo.PlayerColors[i];
                player.Rules = playerInfo.Rules;
                AddPlayer(player);
            }
        }

        public static GameInfo CreateServerGameInfo()
        {
            var serverGameInfo = new GameInfo(new Random(), false);
            serverGameInfo.RemoveAllPlayers();

            return serverGameInfo;
        }

        internal GameInfo(Random randomBase, bool aiPlayersOnly)
        {
            MapSize = 3;
            name = randomBase.ToString();
            gameType = (int)Game.GameType.OnePlayer;
            SetRandomBase(randomBase, aiPlayersOnly);
        }

        internal GameInfo(Random randomBase, uint mapSize, IReadOnlyList<PlayerInfo> playerInfos)
        {
            MapSize = mapSize;
            RandomBase = randomBase;
            name = randomBase.ToString();
            gameType = (int)Game.GameType.OnePlayer;
            players.AddRange(playerInfos);
        }

        public PlayerInfo GetPlayer(uint player)
        {
            return players[(int)player];
        }

        internal void SetRandomBase(Random randomBase, bool aiPlayersOnly)
        {
            var random = new Random(randomBase);
            RandomBase = randomBase;

            players.Clear();

            // Player 0
            players.Add(new PlayerInfo(random));

            if (!aiPlayersOnly)
            {
                players[0].SetCharacter(PlayerFace.You);
                players[0].Intelligence = 40;
            }

            PlayerInfo playerInfo;

            // Player 1

            do
            {
                playerInfo = new PlayerInfo(random);
            }
            while (playerInfo.Face == players[0].Face);

            players.Add(playerInfo);

            uint value = random.Next();

            if ((value & 7) != 0)
            {
                // Player 2

                do
                {
                    playerInfo = new PlayerInfo(random);
                }
                while (playerInfo.Face == players[0].Face || playerInfo.Face == players[1].Face);

                players.Add(playerInfo);

                value = random.Next();

                if ((value & 3) == 0)
                {
                    // Player 3

                    do
                    {
                        playerInfo = new PlayerInfo(random);
                    }
                    while (playerInfo.Face == players[0].Face || playerInfo.Face == players[1].Face || playerInfo.Face == players[2].Face);

                    players.Add(playerInfo);
                }
            }

            int i = 0;

            foreach (var info in players)
            {
                info.Color = PlayerInfo.PlayerColors[i++];
            }
        }

        public void AddPlayer(PlayerInfo player)
        {
            players.Add(player);
        }

        internal void AddPlayer(PlayerFace character, Color color, uint intelligence, uint supplies)
        {
            AddPlayer(new PlayerInfo(character, color, intelligence, supplies));
        }

        public void ReplacePlayer(int playerIndex, PlayerInfo player)
        {
            players[playerIndex] = player;
        }

        internal void RemoveAllPlayers()
        {
            players.Clear();
        }

        internal bool SelectOpponent(uint slot, PlayerFace character)
        {
            if (slot == 0 || slot >= PlayerCount || character > PlayerFace.Sollok &&
                !(character == PlayerFace.TribockFan && CustomTribock == true)) return false;
            var player = GetPlayer(slot);
            if (player == null || player.Face.IsHuman()) return false;
            player.SelectedCharacter = character;
            return true;
        }

        public void RemovePlayer(uint index, bool multiplayer)
        {
            if (index >= players.Count)
                return;

            if (multiplayer)
                players[(int)index] = null;
            else if (index == players.Count - 1)
                players.RemoveAt((int)index);
            else
            {
                for (int i = (int)index; i < players.Count - 1; ++i)
                {
                    players[i] = players[i + 1];
                    players[i].Color = PlayerInfo.PlayerColors[i]; // update color for the slot
                }

                players.RemoveAt(players.Count - 1);
            }
        }

        internal static GameInfo GetIntroMission()
        {
            return new GameInfo(IntroMission);
        }

        public static GameInfo GetMission(uint mission)
        {
            if (mission == TribockLevel) return new GameInfo(TribockPreset()) { level = mission };
            if (mission >= GetMissionCount())
            {
                return null;
            }

            var gameInfo = new GameInfo(missions[(int)mission]);
            gameInfo.level = mission;
            if (mission == 30) gameInfo.MapSize = 5;
            if (mission == StoneRingLevel)
            {
                // A short, dry approach leaves the supply wagons exposed on both flanks.
                gameInfo.GetPlayer(0).CastlePosition = new(44, 52);
                gameInfo.GetPlayer(1).CastlePosition = new(55, 41);
                gameInfo.GetPlayer(1).SelectedCharacter = PlayerFace.TribockFan;
            }

            return gameInfo;
        }

        public static uint GetMissionCount()
        {
            return (uint)missions.Length;
        }

        /* Tutorials 1-6 (Amiga mission_table entries 0..5): one human
           player, castle placed by the player. */
        internal static GameInfo GetTutorial(uint tutorial)
        {
            if (tutorial >= GetTutorialCount())
            {
                return null;
            }

            var gameInfo = new GameInfo(tutorials[(int)tutorial]);
            gameInfo.gameType = (int)Game.GameType.Tutorial;
            gameInfo.level = tutorial + 1;

            return gameInfo;
        }

        internal static uint GetTutorialCount()
        {
            return (uint)tutorials.Length;
        }

        // Reserve the original six IDs for saved tutorials and the desktop menu.
        internal const int IntroductionLevel = 7;

        internal static GameInfo GetIntroduction() => new GameInfo(tutorials[0])
        {
            gameType = (int)Game.GameType.Tutorial,
            level = IntroductionLevel
        };

        internal int GameType => gameType;
        internal uint Level => level;
        internal string Name => missionName != null ? missionName() : name;

        internal Character GetCharacter(uint character)
        {
            if (character >= GetCharacterCount())
            {
                return null;
            }

            return PlayerInfo.Characters[character];
        }

        internal uint GetCharacterCount()
        {
            return (uint)PlayerInfo.Characters.Length;
        }

        /// <summary>Creates a game with the rendering and audio interfaces supplied by the host.</summary>
        public Game Instantiate(Render.IRenderView renderView, Audio.IAudioInterface audioInterface) =>
            Instantiate(renderView, audioInterface, null);

        internal Game Instantiate(Render.IRenderView renderView, Audio.IAudioInterface audioInterface, Random headlessSeed,
            bool coop = false, bool rivers = true, bool fisheries = true, bool longRivers = true, bool moreRivers = true,
            bool terrainV41 = true, bool longValleys = true, bool richStone = true)
        {
            var game = new Game(renderView, audioInterface, headlessSeed) { IsCoop = coop };

            var landscape = Landscape ?? LandscapeParameters.Classic;
            bool freeMap = rivers && game.BridgeRules && gameType == (int)Game.GameType.OnePlayer && Landscape == null;
            if (freeMap)
                landscape = landscape with { Rivers = Rivers, LongRivers = longRivers, MoreRivers = moreRivers,
                    TerrainV41 = terrainV41 && longRivers && moreRivers,
                    LongValleys = longValleys && terrainV41 && longRivers && moreRivers,
                    RichStone = richStone };
            var course = rivers && game.BridgeRules && gameType == (int)Game.GameType.Mission && !intro &&
                (Landscape ?? LandscapeParameters.Classic) == LandscapeOf(GetMissionLandscape(level))
                ? CampaignRiver.For((int)level) : null;
            // Free maps retain the lake fish rules even when no rivers are requested.
            if (!game.Init(MapSize, RandomBase, landscape, fisheries && freeMap, course))
            {
                return null;
            }

            game.SetGameType(gameType, (int)level);
            if (gameType == (int)Game.GameType.OnePlayer)
            {
                game.CustomVictory = CustomVictory;
                game.CustomTribock = CustomTribock;
            }
            game.StartMissionGoals();

            uint playerIndex = 0u;

            // Initialize player and build initial castle 
            foreach (var playerInfo in players)
            {
                if (playerInfo != null)
                {
                    var player = game.InsertPlayer(playerIndex, playerInfo.Intelligence, playerInfo.Supplies);

                    if (!playerInfo.Face.IsHuman()) // not you or your partner
                    {
                        player.Recruiting = 2;
                        if (intro)
                            player.AI = new IntroAI(player, playerInfo);
                        else if (playerInfo.Rules != RivalRules.Default)
                            player.AI = new MissionAI(player, playerInfo, playerInfo.Rules);
                        else
                            player.AI = new AI(player, playerInfo);
                    }

                    player.InitView(playerInfo.Color, playerInfo.Face);
                }

                ++playerIndex;

                if (playerIndex == game.PlayerLimit)
                    break;
            }

            game.InitKnights();

            ////Build Castles with predetermined positions
            foreach (var playerInfo in players.Where(p => p != null && p.HasCastle))
            {
                var player = game.Players.GetOrInsert((uint)players.IndexOf(playerInfo));
                var castlePos = playerInfo.CastlePosition;
                var position = game.Map.Position((MapPos)castlePos.Column, (MapPos)castlePos.Row);
                game.BuildCastle(position, player);
            }

            if (game.IsTribockLesson) game.StartTribockLesson();
            if (gameType == (int)Game.GameType.Tutorial && level == 6)
            {
                game.InitTutorialEnemy(PlayerInfo.PlayerColors[1]);
            }

            return game;
        }
    }

    public enum MissionText
    {
        Subtitle,
        Briefing,
        Epilogue
    }

    // Landscape preset of a campaign mission (only consulted when a new mission map is made).
    public enum MissionLandscape
    {
        Classic,
        Lakes,
        Highlands,
        LakesAndHills
    }

    // Mission switches for an AI opponent. The AI saves them itself
    // (can_attack, can_expand, max_military_buildings), so they survive loading.
    internal readonly record struct RivalRules(bool CanAttack, bool CanExpand, int MaxMilitaryBuildings)
    {
        internal static readonly RivalRules Default = new(true, true, -1);
        // Never attacks, but builds and defends normally.
        internal static readonly RivalRules Peaceful = new(false, true, -1);
        // Never attacks and keeps at most this many military buildings.
        internal static RivalRules PeacefulWithin(int militaryBuildings) => new(false, true, militaryBuildings);
    }

    internal sealed class MissionAI : AI
    {
        public MissionAI(Player player, PlayerInfo playerInfo, RivalRules rules)
            : base(player, playerInfo)
        {
            CanAttack = rules.CanAttack;
            CanExpand = rules.CanExpand;
            MaxMilitaryBuildings = rules.MaxMilitaryBuildings;
        }
    }
}
