/*
 * Savegame.cs - Loading and saving of save games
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

using Wimpeltal.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Wimpeltal
{
    using Readers = List<SaveReaderText>;
    using ReaderSections = List<SaveReaderTextSection>;
    using ReaderValues = Dictionary<string, SaveReaderTextValue>;
    using Sections = List<SaveWriterTextSection>;
    using WriterValues = Dictionary<string, SaveWriterTextValue>;

    internal class SaveReaderBinary
    {
        readonly BinaryReader reader;
        readonly long size;

        public SaveReaderBinary(SaveReaderBinary reader)
        {
            this.reader = reader.reader;
            size = reader.size;
        }

        public SaveReaderBinary(BinaryReader reader)
        {
            this.reader = reader;
            this.size = reader.BaseStream.Length;
        }

        public byte ReadByte()
        {
            if (!HasDataLeft(1))
                throw new SavegameDataParseException("Invalid read past end.");

            return reader.ReadByte();
        }

        public ushort ReadWord()
        {
            if (!HasDataLeft(2))
                throw new SavegameDataParseException("Invalid read past end.");

            return reader.ReadUInt16();
        }

        public uint ReadDWord()
        {
            if (!HasDataLeft(4))
                throw new SavegameDataParseException("Invalid read past end.");

            return reader.ReadUInt32();
        }

        public void Reset()
        {
            reader.BaseStream.Position = 0;
        }

        public void Skip(uint count)
        {
            reader.BaseStream.Position += count;
        }

        public SaveReaderBinary Extract(uint size)
        {
            if (!HasDataLeft(size))
            {
                throw new SavegameDataParseException("Invalid extract past end.");
            }

            var subStream = new SubStream(this.reader.BaseStream, size);
            var reader = new SaveReaderBinary(new BinaryReader(subStream));

            this.reader.BaseStream.Position += size;

            return reader;
        }

        public byte[] Read(uint size)
        {
            if (!HasDataLeft(size))
                throw new SavegameDataParseException("Invalid read past end.");

            return reader.ReadBytes((int)size);
        }

        public bool HasDataLeft(uint size)
        {
            return reader.BaseStream.Length - reader.BaseStream.Position >= size;
        }
    }

    // A map has millions of numeric cells. Keep one string per list and only
    // index the separators. Accessing a cell never copies its remaining suffix.
    internal readonly struct SaveReaderTextValue
    {
        readonly ReadOnlyMemory<char> value;
        readonly Range[] parts;

        public SaveReaderTextValue(string text)
        {
            value = text.AsMemory();
            int separators = text.AsSpan().Count(',');
            if (separators == 0) return;
            if (text.EndsWith(',')) value = value[..^1];
            parts = new Range[separators + (text.EndsWith(',') ? 0 : 1)];
            value.Span.Split(parts, ',');
        }

        SaveReaderTextValue(ReadOnlyMemory<char> part) => value = part;

        public int ReadInt() => Digits(value.Span, out int number) ? number : int.Parse(value.Span, CultureInfo.InvariantCulture);
        public uint ReadUInt() => Digits(value.Span, out int number) ? (uint)number : uint.Parse(value.Span, CultureInfo.InvariantCulture);
        // Nearly every cell is a short plain number. Everything else takes the
        // general parser with its own errors.
        static bool Digits(ReadOnlySpan<char> text, out int number)
        {
            number = 0;
            if (text.Length is 0 or > 9) return false;
            foreach (char c in text)
            {
                int digit = c - '0';
                if ((uint)digit > 9) return false;
                number = 10 * number + digit;
            }
            return true;
        }
        public bool ReadBool() => ReadInt() != 0;
        public long ReadLong() => long.Parse(value.Span, CultureInfo.InvariantCulture);
        public ushort ReadWord() => ushort.Parse(value.Span, CultureInfo.InvariantCulture);
        public string ReadString() => value.ToString();
        public Direction ReadDirection() => ReadEnum<Direction>();
        public Resource.Type ReadResource() => ReadEnum<Resource.Type>();
        public Building.Type ReadBuilding() => ReadEnum<Building.Type>();
        public Serf.State ReadSerfState() => ReadEnum<Serf.State>();
        public T ReadEnum<T>() where T : struct, Enum => Enum.Parse<T>(value.Span, true);
        public int Count => parts?.Length ?? 0;
        public SaveReaderTextValue this[int index] => (uint)index < Count
            ? new SaveReaderTextValue(value[parts[index]])
            : throw new InvalidDataException("Missing entry in a save value list.");
    }

    internal sealed class SaveWriterTextValue
    {
        string first = "";
        // Plain characters. A builder costs several calls per number, which an
        // interpreted runtime feels in every checkpoint of a large world.
        char[] list;
        int length;
        public string Value => list != null ? new string(list, 0, length) : first;
        internal int Order;
        internal string Name;

        // F5 (2.3.77): the browser checkpoint stalls the frame for the whole
        // text serialization (about 295,000 values in a large game). The typed
        // overloads below format straight into the list without boxing or an
        // intermediate string. Each one produces exactly the text of the old
        // Write(object) path (Convert.ToString with the invariant culture);
        // every primitive type that previously went through Write(object) has
        // its own exact overload, so no argument binds to a wider numeric type.
        // SaveWriterTests and the byte-identical resave comparison pin this.
        public void Write(object val) => Append(Convert.ToString(val, CultureInfo.InvariantCulture));
        public void Write(string val) => Append(val ?? "");
        public void Write(char val) => Append(val.ToString());
        public void Write(int val) { if (val >= 0) AppendDigits((uint)val); else AppendFormatted(val); }
        public void Write(uint val) => AppendDigits(val);
        public void Write(long val) => AppendFormatted(val);
        public void Write(ulong val) => AppendFormatted(val);
        public void Write(short val) => AppendFormatted(val);
        public void Write(ushort val) => AppendDigits(val);
        public void Write(byte val) => AppendDigits(val);
        public void Write(sbyte val) => AppendFormatted(val);
        public void Write(float val) => AppendFormatted(val);
        public void Write(double val) => AppendFormatted(val);

        public void Write(Enum val) => Write(Enum.GetName(val.GetType(), val));
        // Same name as Write(Enum) (null for undefined values, written as ""), without boxing.
        public void Write<T>(T val) where T : struct, Enum => Write(Enum.GetName(val));
        public void Write(bool val) => Append(val ? "1" : "0");

        void Append(string text)
        {
            if (first.Length == 0) first = text;
            else AppendPart(text);
        }

        // Room for a comma and the next entry.
        char[] Reserve(int count)
        {
            if (list == null)
            {
                list = new char[Math.Max(64, 2 * (first.Length + count + 1))];
                first.CopyTo(0, list, 0, first.Length);
                length = first.Length;
            }
            else if (length + count + 1 > list.Length)
                Array.Resize(ref list, Math.Max(2 * list.Length, length + count + 1));
            return list;
        }

        void AppendPart(ReadOnlySpan<char> text)
        {
            var chars = Reserve(text.Length);
            chars[length++] = ',';
            text.CopyTo(chars.AsSpan(length));
            length += text.Length;
        }

        static readonly string[] SmallNumbers = CreateSmallNumbers();

        static string[] CreateSmallNumbers()
        {
            var numbers = new string[100];
            for (int i = 0; i < numbers.Length; ++i)
                numbers[i] = i.ToString(CultureInfo.InvariantCulture);
            return numbers;
        }

        // Most map and serf values are 0..99 (about nine in ten in a large game);
        // the digits are the invariant decimal text, as for any other number.
        void AppendDigits(uint val)
        {
            if (first.Length == 0)
            {
                first = val < 100u ? SmallNumbers[val] : val.ToString(CultureInfo.InvariantCulture);
                return;
            }
            var chars = list;
            if (chars == null || length + 11 > chars.Length) chars = Reserve(10);
            int end = length;
            chars[end++] = ',';
            if (val >= 10u)
            {
                int digits = 2;
                for (uint rest = val / 100u; rest != 0; rest /= 10u) digits++;
                for (int i = end + digits - 1; i > end; i--, val /= 10u) chars[i] = (char)('0' + val % 10u);
                chars[end] = (char)('0' + val);
                end += digits;
            }
            else chars[end++] = (char)('0' + val);
            length = end;
        }

        void AppendFormatted<T>(T val) where T : ISpanFormattable
        {
            if (first.Length == 0)
            {
                first = val.ToString(null, CultureInfo.InvariantCulture);
                return;
            }
            Span<char> buffer = stackalloc char[64];
            if (!val.TryFormat(buffer, out int written, default, CultureInfo.InvariantCulture))
            {
                Append(val.ToString(null, CultureInfo.InvariantCulture));
                return;
            }
            AppendPart(buffer[..written]);
        }

        internal void WriteTo(TextWriter writer)
        {
            if (list != null) writer.Write(list, 0, length);
            else writer.Write(first);
        }
    }

    internal abstract class SaveReaderText
    {
        public abstract string Name { get; }
        public abstract int Number { get; }

        public abstract SaveReaderTextValue Value(string name);
        public abstract Readers GetSections(string name);
        public abstract bool HasValue(string name);

        // The whole list at once, or false if it is not exactly that many short plain numbers.
        public virtual bool ReadNumbers(string name, Span<int> numbers) => false;
    }

    internal abstract class SaveWriterText
    {
        public abstract string Name { get; }
        public abstract uint Number { get; }

        public abstract SaveWriterTextValue Value(string name);
        public abstract SaveWriterText AddSection(string name, uint number);
    }

    internal class GameStore
    {
        public class SaveInfo
        {
            public enum Type
            {
                Legacy,
                Regular
            }

            public string Name = "";
            public string Path = "";
            public Type SaveType = Type.Legacy;

            public override string ToString()
            {
                return Name;
            }
        }

        readonly string[] previousFolders;
        readonly HashSet<string> unreadableSlots = new(OperatingSystem.IsWindows() ?
            StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        protected void EnsureCanReplace(string path)
        {
            if (unreadableSlots.Contains(Path.GetFullPath(path)))
                throw new InvalidDataException("Load this save successfully before replacing it.");
            GameSave.EnsureCanReplace(path);
        }

        protected GameStore(string folderPath = null, params string[] previousFolders)
        {
            FolderPath = folderPath ?? FileSystem.Paths.SaveGameFolder;
            this.previousFolders = previousFolders;
#if !WIMPELTAL_BROWSER
            if (folderPath == null)
                this.previousFolders = FileSystem.Paths.PreviousSaveFolders;
#endif

            if (!Directory.Exists(FolderPath))
            {
                try
                {
                    Directory.CreateDirectory(FolderPath);
                }
                catch
                {
                    throw new WimpeltalException(ErrorSystemType.Savegame, "Failed to create folder");
                }
            }
        }

        protected static GameStore instance = null;

        public string FolderPath { get; protected set; } = "";
        protected List<SaveInfo> savedGames = new List<SaveInfo>();

        public enum LastOperationStatus
        {
            None,
            SaveSuccess,
            SaveFail,
            LoadSuccess,
            LoadFail
        }

        public LastOperationStatus LastOperationResult { get; protected set; } = LastOperationStatus.None;

        public static GameStore Instance
        {
            get
            {
                if (instance == null)
                    instance = new GameStore();

                return instance;
            }
        }

        public List<SaveInfo> GetSavedGames()
        {
            savedGames.Clear();

            Update();

            return savedGames;
        }

        /* Generic save/load function that will try to detect the right
         format on load and save to the best format on write. */
        public virtual bool Save(string path, Game game, bool overwrite = true)
        {
            path = path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            path = path.ReplaceInvalidPathChars('_');

            try
            {
                bool replace = overwrite && File.Exists(path);
                if (replace) EnsureCanReplace(path);
                bool success = GameSave.Encode(game).Save(path, replace);

                LastOperationResult = success ? LastOperationStatus.SaveSuccess : LastOperationStatus.SaveFail;

                return success;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                LastOperationResult = LastOperationStatus.SaveFail;
                Log.Error.Write(ErrorSystemType.Savegame, ex.Message);
                return false;
            }
            catch
            {
                LastOperationResult = LastOperationStatus.SaveFail;

                throw;
            }
        }

        public bool Load(string path, Func<Game> gameCreator, out Game game)
        {
            game = null;

            try
            {
                if (!File.Exists(path))
                {
                    LastOperationResult = LastOperationStatus.LoadFail;
                    Log.Error.Write(ErrorSystemType.Savegame, $"Unable to open save game file: '{path}'");
                    return false;
                }

                using var stream = File.OpenRead(path);
                string slot = Path.GetFullPath(path);
                try
                {
                    game = GameSave.Load(stream, IsLegacyPath(path), gameCreator);
                    unreadableSlots.Remove(slot);
                }
                catch
                {
                    unreadableSlots.Add(slot);
                    throw;
                }
                LastOperationResult = LastOperationStatus.LoadSuccess;
                return true;
            }
            catch (Exception ex)
            {
                LastOperationResult = LastOperationStatus.LoadFail;
                Log.Error.Write(ErrorSystemType.Savegame, "Failed to load save game: " + ex.Message);
                game?.Close();
                game = null;
                return false;
            }
        }

        internal static bool IsLegacyPath(string path) =>
            string.Equals(Path.GetExtension(path), ".DS", StringComparison.OrdinalIgnoreCase);

        internal bool SaveImportedGame(string legacyPath, Game game, out string savedPath)
        {
            string basename = Path.ChangeExtension(legacyPath, null);
            string target = basename + ".save";
            for (int suffix = 2; File.Exists(target) || Directory.Exists(target); ++suffix)
                target = $"{basename}-{suffix}.save";

            if (Save(target, game, overwrite: false))
            {
                savedPath = target;
                return true;
            }

            savedPath = null;
            return false;
        }

        /// <summary>What a save list can show without loading the game:
        /// game type, mission and tutorial level, played seconds. -1 means
        /// unknown, e.g. for binary Amiga saves or unreadable files.</summary>
        public readonly record struct SaveSummary(int GameType, int MissionLevel, int TutorialLevel, long GameSeconds)
        {
            public static readonly SaveSummary Unknown = new(-1, -1, -1, -1);
        }

        /// <summary>Reads only the leading [game 0] values of a text save.
        /// Never loads the game and never throws.</summary>
        public static SaveSummary ReadSummary(string path)
        {
            try
            {
                if (IsLegacyPath(path))
                    return SaveSummary.Unknown;
                using var stream = File.OpenRead(path);
                var head = new byte[8192];
                int length = stream.Read(head, 0, head.Length);
                return ParseSummary(Encoding.ASCII.GetString(head, 0, length));
            }
            catch (Exception)
            {
                return SaveSummary.Unknown;
            }
        }

        internal static SaveSummary ParseSummary(string head)
        {
            var lines = head.Split('\n');
            if (lines.Length == 0 || lines[0].Trim().TrimStart('\uFEFF') != "[game 0]")
                return SaveSummary.Unknown;
            int type = -1, mission = -1, tutorial = -1;
            long seconds = -1;
            bool hasMission = false;
            for (int i = 1; i < lines.Length; ++i)
            {
                string line = lines[i].Trim();
                if (line.StartsWith('['))
                    break;
                int split = line.IndexOf('=');
                if (split <= 0)
                    continue;
                string key = line[..split].Trim(), value = line[(split + 1)..].Trim();
                bool number = long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) &&
                    parsed >= 0 && parsed <= int.MaxValue;
                switch (key)
                {
                    case "game_type" when number: type = (int)parsed; break;
                    case "mission_level" when number: mission = (int)parsed; hasMission = true; break;
                    case "tutorial_level" when number: tutorial = (int)parsed; break;
                    case "game_time" when number: seconds = parsed; break;
                }
            }
            // Mirrors Game.ReadFrom: saves without a game type of their own
            // are free games.
            if (!hasMission)
            {
                type = (int)Game.GameType.OnePlayer;
                mission = tutorial = 0;
            }
            if (type != (int)Game.GameType.Mission) mission = type < 0 ? -1 : 0;
            if (type != (int)Game.GameType.Tutorial) tutorial = type < 0 ? -1 : 0;
            return new SaveSummary(type, mission, tutorial, seconds);
        }

        public bool QuickSave(string prefix, Game game) => QuickSave(prefix, game, out _);

        public bool QuickSave(string prefix, Game game, out string savedPath)
        {
            // Build filename including time stamp. 
            string name = DateTime.Now.ToString("dd-MM-yy-HH-mm-ss", CultureInfo.InvariantCulture);

            string stem = Path.Combine(FolderPath, prefix + "-" + name);
            savedPath = stem + ".save";
            for (int suffix = 2; File.Exists(savedPath) || Directory.Exists(savedPath); ++suffix)
                savedPath = $"{stem}-{suffix}.save";
            return Save(savedPath, game, overwrite: false);
        }

        public bool Read(StreamReader reader, Game game)
        {
            try
            {
                GameSave.ReadText(reader, game);

                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool Write(StreamWriter writer, Game game)
        {
            return GameSave.Encode(game).Write(writer);
        }

        internal string SaveTarget(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            string directory = Path.GetDirectoryName(path);
            foreach (string folder in previousFolders)
                if (string.Equals(directory, folder, StringComparison.OrdinalIgnoreCase))
                    return Path.Combine(FolderPath, Path.GetFileName(path));

            return path;
        }

        void Update()
        {
            var names = new HashSet<string>(OperatingSystem.IsBrowser() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
            FindLegacy(FolderPath);
            FindRegular(FolderPath, names);
            foreach (string previousFolder in previousFolders)
            {
                if (!Directory.Exists(previousFolder))
                    continue;
                FindLegacy(previousFolder);
                FindRegular(previousFolder, names);
            }
        }

        void FindLegacy(string folder)
        {
            string archive = Path.Combine(folder, "ARCHIV.DS");

            if (!File.Exists(archive))
                return;

            using (var stream = File.OpenRead(archive))
            using (var reader = new BinaryReader(stream))
            {
                for (int i = 0; i < 10 && stream.Length - stream.Position >= 16; i++)
                {
                    var name = Encoding.ASCII.GetString(reader.ReadBytes(15)).TrimEnd('\0', ' ');
                    byte used = reader.ReadByte();

                    if (used == 1)
                    {
                        var info = new SaveInfo()
                        {
                            Name = name,
                            Path = Path.Combine(folder, $"SAVE{i}.DS"),
                            SaveType = SaveInfo.Type.Legacy
                        };

                        savedGames.Add(info);
                    }
                }
            }
        }

        void FindRegular(string folder, HashSet<string> names)
        {
            foreach (var file in Directory.GetFiles(folder, "*.save", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileNameWithoutExtension(file);

                // A save game with the same name in the current folder is newer.
                if (!names.Add(name))
                    continue;

                var info = new SaveInfo()
                {
                    Name = name,
                    Path = file,
                    SaveType = SaveInfo.Type.Regular
                };

                savedGames.Add(info);
            }
        }
    }

    class SaveWriterTextSection : SaveWriterText
    {
        protected readonly string name = "";
        protected readonly uint number;
        protected readonly WriterValues values = new WriterValues();
        protected readonly Sections sections = new Sections();

        public override string Name => name;

        public override uint Number => number;

        public SaveWriterTextSection(string name, uint number)
        {
            this.name = name;
            this.number = number;
        }

        // Writers fill their lists key after key in a fixed cycle (the map writes
        // nine keys per tile, 256 tiles per section). The key after the last one
        // is checked by reference first (literals are interned); the dictionary
        // stays the authority, so a miss only costs the usual lookup.
        readonly List<SaveWriterTextValue> order = new();
        int lastIndex = -1;

        public override SaveWriterTextValue Value(string name)
        {
            int next = lastIndex + 1;
            if (next >= order.Count) next = 0;
            if (next < order.Count && ReferenceEquals(order[next].Name, name))
            {
                lastIndex = next;
                return order[next];
            }

            if (values.TryGetValue(name, out var existing))
            {
                lastIndex = existing.Order;
                return existing;
            }

            var value = new SaveWriterTextValue { Order = order.Count, Name = name };
            order.Add(value);
            lastIndex = value.Order;

            values.Add(name, value);

            return value;
        }

        public bool Save(string path, bool overwrite)
        {
            var file = new ConfigFile();

            Save(file);

            return file.Save(path, overwrite);
        }

        public bool Write(StreamWriter writer)
        {
            // F5 (2.3.77): stream the sections directly instead of copying every
            // value into a ConfigFile first. ConfigFile drops sections without
            // values and merges sections with the same "name number"; the direct
            // path skips empty sections the same way and falls back to
            // ConfigFile if a key repeats, so the bytes never change.
            var sectionsInOrder = new List<SaveWriterTextSection>();
            Collect(sectionsInOrder);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var section in sectionsInOrder)
            {
                if (!keys.Add(section.Key))
                {
                    var file = new ConfigFile();
                    Save(file);
                    return file.Write(writer);
                }
            }

            foreach (var section in sectionsInOrder)
            {
                writer.Write('[');
                writer.Write(section.Key);
                writer.WriteLine(']');
                foreach (var value in section.values)
                {
                    writer.Write("  ");
                    writer.Write(value.Key);
                    writer.Write(" = ");
                    value.Value.WriteTo(writer);
                    writer.WriteLine();
                }
            }

            return true;
        }

        string Key => name + " " + number;

        // Depth-first, in the order ConfigFile receives them; a section without
        // values never reaches ConfigFile.
        void Collect(List<SaveWriterTextSection> result)
        {
            if (values.Count > 0)
                result.Add(this);
            foreach (var section in sections)
                section.Collect(result);
        }


        public override SaveWriterText AddSection(string subName, uint subNumber)
        {
            var section = new SaveWriterTextSection(subName, subNumber);

            sections.Add(section);

            return section;
        }

        protected void Save(ConfigFile file)
        {
            string str = name + " " + number;

            foreach (var value in values)
            {
                file.SetValue(str, value.Key, value.Value.Value);
            }

            foreach (var writer in sections)
            {
                writer.Save(file);
            }
        }
    }

    class SaveReaderTextSection : SaveReaderText
    {
        protected readonly string name = "";
        protected readonly int number;
        // Split only what is asked for. Map lists are read straight from the text.
        readonly Dictionary<string, string> texts;
        protected readonly ReaderValues values = new ReaderValues();

        public override string Name => name;

        public override int Number => number;

        public SaveReaderTextSection(ConfigFile file, string name)
        {
            this.name = name;
            number = 0;

            var spacePosition = name.IndexOf(' ');

            if (spacePosition != -1)
            {
                string value = name.Substring(spacePosition + 1, name.Length - spacePosition - 1);

                this.name = this.name.Substring(0, spacePosition);

                number = int.Parse(value);
            }

            texts = file.Section(name);
        }

        public override SaveReaderTextValue Value(string name)
        {
            if (values.TryGetValue(name, out var value)) return value;
            if (!texts.TryGetValue(name, out string text))
            {
                throw new WimpeltalException(ErrorSystemType.Savegame, "Failed to load value: " + name);
            }

            return values[name] = new SaveReaderTextValue(text);
        }

        public override bool ReadNumbers(string name, Span<int> numbers)
        {
            if (!texts.TryGetValue(name, out string text)) return false;
            int count = 0, number = 0, digits = 0;
            foreach (char c in text)
            {
                int digit = c - '0';
                if ((uint)digit <= 9)
                {
                    if (++digits > 9) return false;
                    number = 10 * number + digit;
                }
                else
                {
                    if (c != ',' || digits == 0 || count == numbers.Length) return false;
                    numbers[count++] = number;
                    number = digits = 0;
                }
            }
            // A list may end with a separator.
            if (digits != 0)
            {
                if (count == numbers.Length) return false;
                numbers[count++] = number;
            }
            return count == numbers.Length;
        }

        public override Readers GetSections(string name)
        {
            throw new WimpeltalException(ErrorSystemType.Savegame, "Recursive sections are not allowed");
        }

        public override bool HasValue(string name)
        {
            return texts.ContainsKey(name);
        }
    }

    class SaveReaderTextFile : SaveReaderText
    {
        protected readonly ReaderSections sections = new ReaderSections();
        protected readonly ReaderValues values = new ReaderValues();

        public override string Name => "";

        public override int Number => 0;

        public SaveReaderTextFile(StreamReader reader, bool fullGame = false)
        {
            var file = SaveFormat.Read(reader, fullGame);
            var sections = file.GetSections();

            foreach (string name in sections)
            {
                var section = new SaveReaderTextSection(file, name);

                this.sections.Add(section);
            }

            var values = file.GetValues("main");

            foreach (string vname in values)
            {
                if (!this.values.ContainsKey(vname))
                    this.values.Add(vname, new SaveReaderTextValue(file.Value("main", vname, "")));
            }
        }

        public override SaveReaderTextValue Value(string name)
        {
            if (!values.ContainsKey(name))
            {
                throw new WimpeltalException(ErrorSystemType.Savegame, "Failed to load value: " + name);
            }

            return values[name];
        }

        public override Readers GetSections(string name)
        {
            var result = new Readers();

            foreach (var reader in sections)
            {
                if (reader.Name == name)
                {
                    result.Add(reader);
                }
            }

            return result;
        }

        public override bool HasValue(string name)
        {
            return values.ContainsKey(name);
        }
    }
}
