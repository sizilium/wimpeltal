using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Wimpeltal;

// Version the persisted schema independently of the product and IndexedDB.
// Steps operate only on the parsed document, never on the original file.
internal static class SaveFormat
{
    // Append only. Entry N converts format N to N+1. A new format cannot be
    // advertised by the writer without also supplying its migration.
    static readonly Action<ConfigFile, string>[] Upgrades =
    [
        UpgradeLegacyText,          // 0 -> 1
        IntroducePickupReservations, // 1 -> 2
        ExpandSurveySteps,          // 2 -> 3
        IntroduceBeer,              // 3 -> 4
        IntroduceArchery,           // 4 -> 5
        IntroduceBridges,           // 5 -> 6
        IntroduceBowReserve,        // 6 -> 7
        IntroducePersona,           // 7 -> 8
        IntroduceAssaultOrdersAndSharedGoods, // 8 -> 9
        IntroduceCustomVictory,      // 9 -> 10
        IntroduceSiege,              // 10 -> 11
        IntroduceSquareMaps,         // 11 -> 12
        IntroduceSeafaring           // 12 -> 13
    ];

    internal static int Current => Upgrades.Length;
    internal static string WriterVersion { get; set; } = typeof(GameSave).Assembly.GetName().Version!.ToString(3);
    internal const string VersionKey = "save_format";
    const string EndSection = "save_end 0";

    internal static ConfigFile Read(StreamReader reader, bool fullGame)
    {
        var file = new ConfigFile();
        if (!file.Read(reader, strict: true))
            throw new InvalidDataException("The save is malformed.");
        if (!fullGame) return file; // Standalone AI and map records.

        var headers = file.GetSections().Where(s => s == "game" || s.StartsWith("game ", StringComparison.Ordinal)).ToList();
        if (headers.Count != 1) throw new InvalidDataException("Expected exactly one game header.");
        string header = headers[0];
        int version = 0;
        if (file.Contains(header, VersionKey) &&
            (!int.TryParse(file.Value(header, VersionKey, ""), NumberStyles.None, CultureInfo.InvariantCulture, out version)
            || version < 1 || version > Current))
            throw new InvalidDataException("Unsupported save format. Try a newer version of Wimpeltal.");

        if (version == 0 && file.GetSections().Contains(EndSection))
            throw new InvalidDataException("Missing save version.");
        bool predatesAiRecords = version == 0 && !file.Contains(header, "mission_level")
            && !file.GetSections().Any(s => s.StartsWith("player_ai", StringComparison.Ordinal));
        while (version < Current)
        {
            Upgrades[version](file, header);
            file.SetValue(header, VersionKey, ++version);
        }
        // A migration may add sections. Validate the resulting document.
        var sections = file.GetSections();
        if (file.Value(EndSection, "complete", "") != "1" || sections[^1] != EndSection)
            throw new InvalidDataException("Incomplete save. The final record is missing.");
        Validate(file, header, sections, predatesAiRecords);
        return file;
    }

    static void UpgradeLegacyText(ConfigFile file, string header)
    {
        if (!file.Contains(header, "map.size"))
        {
            uint columns = Number(file, header, "map.col_size");
            uint rows = Number(file, header, "map.row_size");
            if (columns > 31 || rows > 31 || columns + rows < 9)
                throw new InvalidDataException("Invalid legacy map dimensions.");
            file.SetValue(header, "map.size", columns + rows - 9);
        }
        if (!file.Contains(header, "game_type") && !file.Contains(header, "mission_level"))
            file.SetValue(header, "game_type", (int)Game.GameType.OnePlayer);
        file.SetValue(EndSection, "complete", 1);
    }

    static void IntroducePickupReservations(ConfigFile file, string _)
    {
        // No in-flight reservation existed in v1. Keep already collected cargo.
        if (file.GetSections().Any(s => s.StartsWith("serf ", StringComparison.Ordinal) && file.Contains(s, "state.pickup_slot")))
            throw new InvalidDataException("Unexpected reservation in an older save.");
    }

    static void IntroduceBeer(ConfigFile file, string _)
    {
        // The old virtual food group occupied the ID now assigned to beer.
        // It occurs in building input slots, never in physical cargo.
        foreach (string section in file.GetSections())
        {
            if (!section.StartsWith("building ", StringComparison.Ordinal)) continue;
            if (file.Value(section, "stock[0].type", "") == "26") file.SetValue(section, "stock[0].type", 27);
            if (file.Value(section, "stock[1].type", "") == "26") file.SetValue(section, "stock[1].type", 27);
        }
    }

    static void IntroduceBridges(ConfigFile file, string header)
    {
        file.SetValue(header, "bridges", 0);
    }

    static void IntroduceSiege(ConfigFile file, string header)
    {
        if (file.Contains(header, "siege") || file.Contains(header, "tribock"))
            throw new InvalidDataException("Unexpected siege state in an older save.");
    }

    static void IntroduceSquareMaps(ConfigFile file, string header)
    {
        // Earlier worlds keep their sides. Only a new map carries the mark.
        if (file.Contains(header, "map.square") || file.Contains(header, "map.island"))
            throw new InvalidDataException("Unexpected map shape in an older save.");
    }

    static void IntroduceSeafaring(ConfigFile file, string header)
    {
        // Until now all land of a map was one piece.
        if (file.Contains(header, "map.homes"))
            throw new InvalidDataException("Unexpected islands in an older save.");
    }

    static void IntroduceCustomVictory(ConfigFile file, string header)
    {
        // No choice in old saves. Keep their original castle-only rule.
        if (file.Contains(header, "victory"))
            throw new InvalidDataException("Unexpected victory condition in an older save.");
    }

    static void IntroduceAssaultOrdersAndSharedGoods(ConfigFile file, string header)
    {
        // A missing shared_goods mask keeps ordinary warehouse routing.
        // Older marches share order zero. An archer can still identify the
        // friendly attackers headed for the same post in that saved game.
    }

    static void IntroducePersona(ConfigFile file, string header)
    {
        // Earlier saves have no lost posts or letters to remember.
        // A missing persona row is the initial state for every player.
    }

    static void IntroduceBowReserve(ConfigFile file, string header)
    {
        // No castle reserve or posted reservists existed in format 6.
        // Absent bow.reserve and bow.reinforcement records start at zero.
    }

    static void IntroduceArchery(ConfigFile file, string header)
    {
        // Old posts have no annex, builder, training slot or ammo to restore.
        // Absence of these optional records is the initial state in format 5.
    }

    static void ExpandSurveySteps(ConfigFile file, string _)
    {
        // The old return leg must never send a returning survey back out.
        foreach (var section in file.GetSections())
            if (section.StartsWith("serf ", StringComparison.Ordinal) && file.Contains(section, "survey.step")
                && Number(file, section, "survey.step") >= 7)
                file.SetValue(section, "survey.step", Serf.SurveyReturn);
    }

    static uint Number(ConfigFile file, string section, string key) =>
        uint.TryParse(file.Value(section, key, ""), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? n : throw new InvalidDataException($"Invalid {section}.{key}.");

    static readonly string[] RequiredTileFields =
        ["height", "type.up", "type.down", "paths", "object", "serf", "resource.type", "resource.amount"];

    static void Validate(ConfigFile file, string header, List<string> sections, bool predatesAiRecords)
    {
        foreach (string key in new[] { "tick", "game_stats_counter", "history_counter", "flag_search_counter" })
            Number(file, header, key);
        if (!file.Contains(header, "game_type") || string.IsNullOrWhiteSpace(file.Value(header, "random", "")))
            throw new InvalidDataException("Missing game metadata.");
        if (file.Contains(header, "victory") && (Number(file, header, "game_type") != (uint)Game.GameType.OnePlayer ||
            Number(file, header, "victory") > (uint)VictoryCondition.AllMilitary))
            throw new InvalidDataException("Invalid victory condition.");
        if (file.Contains(header, "tribock") && (Number(file, header, "game_type") != (uint)Game.GameType.OnePlayer ||
            Number(file, header, "tribock") > 1 || Number(file, header, "tribock") == 0 && file.Contains(header, "siege") && !file.Contains(header, "sea")))
            throw new InvalidDataException("Invalid trebuchet rule.");
        if (file.Contains(header, "ships") && (Number(file, header, "game_type") != (uint)Game.GameType.OnePlayer ||
            Number(file, header, "ships") > 1 || !file.Contains(header, "map.island")))
            throw new InvalidDataException("Invalid rule for ships.");
        uint size = Number(file, header, "map.size");
        if (size is < 3 or > Game.MaxMapSize) throw new InvalidDataException("Unsupported map size.");
        bool square = file.Contains(header, "map.square");
        if (square && (Number(file, header, "map.square") != 1 || !MapGeometry.HasSquare(size)))
            throw new InvalidDataException("Invalid map shape.");
        bool island = file.Contains(header, "map.island");
        if (island && (Number(file, header, "map.island") != 1 || !square))
            throw new InvalidDataException("Invalid island.");
        bool archipelago = file.Contains(header, "map.homes");
        if (archipelago && !island) throw new InvalidDataException("Invalid islands.");
        var geometry = new MapGeometry(size, square, island, archipelago);
        if (archipelago && file.Value(header, "map.homes", "").Split(',').Any(text =>
            !uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var site) || site >= geometry.TileCount))
            throw new InvalidDataException("Invalid home island.");
        uint spans = Number(file, header, "bridges");
        if (spans > geometry.TileCount) throw new InvalidDataException("Invalid bridge count.");
        for (int i = 0; i < spans; i++)
        {
            string key = $"bridge.{i}.";
            if (Number(file, header, key + "start") >= geometry.TileCount ||
                Number(file, header, key + "end") >= geometry.TileCount ||
                Number(file, header, key + "owner") >= Game.MAX_PLAYER_COUNT ||
                Number(file, header, key + "dir") >= 6 ||
                Number(file, header, key + "length") is < 2 or > 3 ||
                Number(file, header, key + "progress") > 100)
                throw new InvalidDataException("Invalid bridge parameters.");
        }
        var blocks = new HashSet<(uint, uint)>();
        var aiSlots = new HashSet<int>();
        var records = new HashSet<(string, int)>();
        const int side = Map.SAVE_MAP_TILE_SIZE;
        foreach (string section in sections)
        {
            int space = section.IndexOf(' ');
            string name = space < 0 ? section : section[..space];
            int id = 0;
            if (space >= 0 && !int.TryParse(section.AsSpan(space + 1), NumberStyles.None, CultureInfo.InvariantCulture, out id)
                || !records.Add((name, id)))
                throw new InvalidDataException($"Invalid or duplicate record {section}.");
            if (name is "player" or "player_ai" && id >= Game.MAX_PLAYER_COUNT)
                throw new InvalidDataException("Invalid player slot.");
            if (name == "player" && (Number(file, section, "flags") & 0x80) != 0)
                aiSlots.Add(id);
            if (name == "player" && file.Contains(section, "persona"))
                new PersonaState().Read(new SaveReaderTextValue(file.Value(section, "persona", "")),
                    geometry.TileCount, Number(file, header, "game_time"));
            if (name == "player" && file.Contains(section, "bow.reserve"))
            {
                var reserve = file.Value(section, "bow.reserve", "").Split(',');
                if (reserve.Length != 3 || !uint.TryParse(reserve[0], out uint target) || target > geometry.TileCount ||
                    !uint.TryParse(reserve[1], out uint count) || count > geometry.TileCount ||
                    !uint.TryParse(reserve[2], out uint time) || time > Building.BowTrainingTime || time != 0 && count >= target)
                    throw new InvalidDataException("Invalid castle archer reserve.");
            }
            if (name == "serf" && file.Contains(section, "bow.reinforcement") &&
                (Number(file, section, "bow.reinforcement") != 1 || Number(file, section, "type") != (uint)Serf.Type.Generic))
                throw new InvalidDataException("Invalid archer assignment.");
            if (name == "player_ai" && Number(file, section, "player") != id)
                throw new InvalidDataException("AI record refers to a different player slot.");
            if (name == "serf" && file.Contains(section, "survey.target") &&
                Number(file, section, "survey.step") > Serf.SurveyReturn)
                throw new InvalidDataException("Invalid survey step.");
            if (name == "building")
            {
                if (file.Contains(section, "bow.supply"))
                {
                    var supply = new SaveReaderTextValue(file.Value(section, "bow.supply", ""));
                    if (supply.Count < 9 || supply[8].ReadUInt() > 3 ||
                        supply.Count != (supply[8].ReadUInt() == 0 ? 9 : 12) ||
                        supply[5].ReadUInt() >= geometry.TileCount ||
                        (supply.Count == 12 && (supply[9].ReadUInt() >= geometry.TileCount ||
                            supply[10].ReadUInt() >= geometry.TileCount || supply[1].ReadUInt() != 0)))
                        throw new InvalidDataException("Invalid bowyer delivery.");
                }
                for (int i = 0; i < Building.MaxBowmen && file.Contains(section, "archer." + i); i++)
                {
                    var row = new SaveReaderTextValue(file.Value(section, "archer." + i, ""));
                    if (row.Count != 11 || row[8].ReadUInt() > 6 || row[9].ReadUInt() > 30 ||
                        row[10].ReadUInt() > 1 || !(file.Contains(section, "annex.steps") || file.Contains(section, "annex.shelter")))
                        throw new InvalidDataException("Invalid archer record.");
                    for (int j = 0; j < 4; j++)
                        if (row[j].ReadUInt() >= geometry.TileCount)
                            throw new InvalidDataException("Archer position outside map.");
                }
            }
            if (name != "map") continue;
            foreach (string field in RequiredTileFields)
            {
                var values = file.Value(section, field, "").AsSpan().TrimEnd(',');
                if (values.IsEmpty || values[0] == ',' || values.Count(',') != side * side - 1 || values.IndexOf(",,".AsSpan()) >= 0)
                    throw new InvalidDataException($"Incomplete tile data in {section}.{field}.");
            }
            string[] pos = file.Value(section, "pos", "").Split(',');
            if (pos.Length != 2 || !uint.TryParse(pos[0], out uint x) || !uint.TryParse(pos[1], out uint y)
                || x >= geometry.Columns || y >= geometry.Rows || x % side != 0 || y % side != 0 || !blocks.Add((x, y)))
                throw new InvalidDataException($"Invalid or duplicate map block {section}.");
        }
        if (blocks.Count != geometry.TileCount / (side * side))
            throw new InvalidDataException("The save is missing map blocks.");
        foreach (var (name, id) in records)
            if (name == "player_ai" && !aiSlots.Remove(id))
                throw new InvalidDataException("AI has no matching player.");
        if (aiSlots.Count > 0 && !predatesAiRecords)
            throw new InvalidDataException("Missing AI records.");
    }
}
