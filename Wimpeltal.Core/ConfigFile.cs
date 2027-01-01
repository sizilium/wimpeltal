/*
 * ConfigFile.cs - Configuration file read/write
 *
 * Copyright (C) 2017  Wicked_Digger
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
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Wimpeltal
{
    using Sections = Dictionary<string, Dictionary<string, string>>;
    using Values = Dictionary<string, string>;

    public class ConfigFile
    {
        readonly Sections data = new Sections();

        public bool Load(string path)
        {
            if (!File.Exists(path))
            {
                Log.Info.Write(ErrorSystemType.Config, $"Failed to open config file '{path}'.");
                return false;
            }

            using (var reader = new StreamReader(File.OpenRead(path), Encoding.ASCII))
            {
                return Read(reader);
            }
        }

        public bool Save(string path) => Save(path, overwrite: true);

        internal bool Save(string path, bool overwrite)
        {
            string pendingPath = null;
            try
            {
                path = Path.GetFullPath(path);
                string directory = Path.GetDirectoryName(path);
                Directory.CreateDirectory(directory);
                string tempPath = Path.Combine(directory, Path.GetRandomFileName());
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write))
                {
                    pendingPath = tempPath;
                    using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true);
                    if (!Write(writer))
                        return false;
                    writer.Flush();
                    stream.Flush(flushToDisk: !OperatingSystem.IsBrowser());
                }
                File.Move(pendingPath, path, overwrite);
                pendingPath = null;
                return true;
            }
            catch (Exception ex)
            {
                Log.Error.Write(ErrorSystemType.Config, $"Failed to save config file '{path}': {ex.Message}");
                return false;
            }
            finally
            {
                if (pendingPath != null)
                {
                    try { File.Delete(pendingPath); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        public bool Read(StreamReader reader) => Read(reader, strict: false);

        internal bool Read(StreamReader reader, bool strict)
        {
            var section = new Values();
            data["global"] = section;
            uint lineNumber = 0;

            while (true)
            {
                var text = reader.ReadLine();

                if (text == null)
                    break;

                // A large save has tens of thousands of lines, some of them
                // long. Copy the key and the value, nothing in between.
                var line = text.AsSpan().Trim();
                ++lineNumber;

                if (line.IsEmpty)
                {
                    continue;
                }

                if (line[0] == '[')
                {
                    int end = line.IndexOf(']');

                    if (end == -1)
                    {
                        Log.Error.Write(ErrorSystemType.Config, $"Failed to parse config file ({lineNumber})");
                        return false;
                    }

                    string name = line[1..end].ToString();

                    if (string.IsNullOrWhiteSpace(name))
                    {
                        Log.Error.Write(ErrorSystemType.Config, $"Failed to parse config file ({lineNumber})");
                        return false;
                    }

                    name = name.ToLowerInvariant();
                    if (strict && (end != line.Length - 1 || data.ContainsKey(name)))
                        throw new InvalidDataException($"Invalid or duplicate save section at line {lineNumber}.");

                    section = new Values();

                    data[name] = section;
                }
                else if (line[0] == ';' || line[0] == '#')
                {
                    // it's a comment line. drop it for now.
                }
                else
                {
                    if (line.Length != 0)
                    {
                        int assignPosition = line.IndexOf('=');
                        if (assignPosition <= 0) return false;
                        string name = line[..assignPosition].Trim().ToString().ToLowerInvariant();
                        if (strict && section.ContainsKey(name))
                            throw new InvalidDataException($"Duplicate save property at line {lineNumber}.");
                        string val = line[(assignPosition + 1)..].Trim().ToString();
                        section[name] = val;
                    }
                }
            }

            return true;
        }

        public bool Write(StreamWriter writer)
        {
            foreach (var section in data)
            {
                writer.WriteLine("[" + section.Key + "]");

                foreach (var values in section.Value)
                {
                    writer.WriteLine("  " + values.Key + " = " + values.Value);
                }
            }

            return true;
        }

        public List<string> GetSections()
        {
            return data.Keys.ToList();
        }

        static readonly Values Nothing = new Values();
        internal Values Section(string name) => data.GetValueOrDefault(name, Nothing);

        public List<string> GetValues(string section)
        {
            if (!data.ContainsKey(section))
                return new List<string>();

            return data[section].Keys.ToList();
        }

        public bool Contains(string section, string name)
        {
            if (!data.ContainsKey(section))
                return false;

            return data[section].ContainsKey(name);
        }

        public string Value(string section, string name, string defaultValue)
        {
            return data.TryGetValue(section, out var values) && values.TryGetValue(name, out string value) ? value : defaultValue;
        }

        public T Value<T>(string section, string name, T defaultValue)
        {
            if (!Contains(section, name))
            {
                return defaultValue;
            }

            return data[section][name].GetValue<T>();
        }

        static string ValueToString<T>(T value)
        {
            if (value is string str)
                return str;
            else if (value is bool b)
                return b ? "1" : "0";
            else if (value is float f)
                return f.ToString("0.0", CultureInfo.InvariantCulture);
            else if (value is double d)
                return d.ToString("0.0", CultureInfo.InvariantCulture);
            else
                return value.ToString();
        }

        public void SetValue<T>(string section, string name, T value)
        {
            if (!data.ContainsKey(section))
            {
                var values = new Values
                {
                    [name] = ValueToString(value)
                };

                data.Add(section, values);
            }
            else
            {
                data[section][name] = ValueToString(value);
            }
        }
    }
}
