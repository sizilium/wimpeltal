using System;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    // F5 (2.3.77): the save writer formats typed values directly. Every typed
    // overload must give the text of the old path, Convert.ToString(object,
    // InvariantCulture), also under a culture with its own minus sign, and the
    // list rules (comma separation, an empty first entry is replaced) stay.
    [TestClass]
    public class SaveWriterTests
    {
        enum Sample { Zero, One, Two }

        static string Old(params object[] values)
        {
            string first = "";
            StringBuilder list = null;
            foreach (var val in values)
            {
                string text = Convert.ToString(val, CultureInfo.InvariantCulture);
                if (first.Length == 0) first = text;
                else (list ??= new StringBuilder(first)).Append(',').Append(text);
            }
            return list?.ToString() ?? first;
        }

        static void Check<T>(Action<SaveWriterTextValue, T> write, params T[] values)
        {
            var value = new SaveWriterTextValue();
            foreach (var v in values) write(value, v);
            var boxed = Array.ConvertAll(values, v => (object)v);
            Assert.AreEqual(Old(boxed), value.Value, typeof(T).Name);
            using var text = new StringWriter();
            value.WriteTo(text);
            Assert.AreEqual(value.Value, text.ToString());
        }

        [TestMethod]
        public void TypedValues_MatchTheOldObjectPath()
        {
            var culture = CultureInfo.CurrentCulture;
            try
            {
                foreach (var name in new[] { "sv-SE", "de-CH", "ar-SA", "fa-IR" })
                {
                    CultureInfo.CurrentCulture = new CultureInfo(name);
                    Check<int>((w, v) => w.Write(v), 0, -1, int.MinValue, int.MaxValue, 42);
                    Check<uint>((w, v) => w.Write(v), 0u, uint.MaxValue, 7u);
                    Check<long>((w, v) => w.Write(v), long.MinValue, -5L, long.MaxValue, 4158686147234527L);
                    Check<ulong>((w, v) => w.Write(v), ulong.MaxValue, 0UL);
                    Check<short>((w, v) => w.Write(v), short.MinValue, (short)-1, short.MaxValue);
                    Check<ushort>((w, v) => w.Write(v), ushort.MaxValue, (ushort)0);
                    Check<byte>((w, v) => w.Write(v), (byte)0, (byte)255);
                    Check<sbyte>((w, v) => w.Write(v), sbyte.MinValue, (sbyte)0, sbyte.MaxValue);
                    Check<float>((w, v) => w.Write(v), 0f, -1.5f, 3.4028235E+38f, 1e-7f, float.NaN, float.NegativeInfinity);
                    Check<double>((w, v) => w.Write(v), -0.1, 1e300, double.NaN, 2.5);
                    Check<char>((w, v) => w.Write(v), 'a', ',', 'Z');
                    Check<string>((w, v) => w.Write(v), "", "x", null, "", "y");
                    Check<string>((w, v) => w.Write(v), null, "", "x");
                    Check<object>((w, v) => w.Write(v), 3, "a", null, 2.5);
                }
            }
            finally { CultureInfo.CurrentCulture = culture; }
        }

        static byte[] ViaConfigFile(SaveWriterTextSection root)
        {
            // Save(path) still goes through ConfigFile, the 2.3.76 text path.
            string path = Path.Combine(Path.GetTempPath(), "wimpeltal-writer-" + Guid.NewGuid().ToString("N") + ".save");
            try
            {
                Assert.IsTrue(root.Save(path, overwrite: false));
                return File.ReadAllBytes(path);
            }
            finally { File.Delete(path); }
        }

        static byte[] Direct(SaveWriterTextSection root)
        {
            using var stream = new MemoryStream();
            using (var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true))
                Assert.IsTrue(root.Write(writer));
            return stream.ToArray();
        }

        [TestMethod]
        public void DirectTextOutput_EqualsTheConfigFilePath_ForTheArchivedSaves()
        {
            foreach (int version in new[] { 0, 1, 2 })
            {
                using var file = typeof(SaveWriterTests).Assembly.GetManifestResourceStream($"format-{version}.save.gz");
                using var zip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress);
                using var source = new MemoryStream();
                zip.CopyTo(source);
                source.Position = 0;
                var game = HeadlessGame.Load(source);
                try
                {
                    using var written = new MemoryStream();
                    GameSave.Write(written, game);
                    CollectionAssert.AreEqual(ViaConfigFile(GameSave.Encode(game)), written.ToArray(), $"format-{version}");
                }
                finally { game.Close(); }
            }
        }

        // The test above compares two writers of the same build. This pins the output
        // against the untouched 2.3.76 build: SHA-256 of "load the fixture, then
        // GameSave.Write", measured on 2026-12-15 with a build of the snapshot
        // 2.3.76-vor-umsetzung on Windows. The text is normalised to CRLF before
        // hashing, so the pin holds on any platform newline.
        [TestMethod]
        [DataRow(0, "1c131f5f84d6aefb95e01bc2e14d7aa1813ade6ea6669b27b2506aecf618c00e")]
        [DataRow(1, "c914f9bf872cb648f6e0a923d49802d68e27cee8f55b192367508a5f5baf054b")]
        [DataRow(2, "21db3902d7abb61b694c828b35bbf3fb5514801e1406078f9da2a67c8d9e4bcd")]
        public void WrittenArchivedSave_NormalisedToCrlf_HashesLikeThe2_3_76Writer(int version, string sha256)
        {
            using var file = typeof(SaveWriterTests).Assembly.GetManifestResourceStream($"format-{version}.save.gz");
            using var zip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress);
            using var source = new MemoryStream();
            zip.CopyTo(source);
            source.Position = 0;
            var game = HeadlessGame.Load(source);
            try
            {
                using var written = new MemoryStream();
                GameSave.Write(written, game);
                string text = Encoding.Latin1.GetString(written.ToArray()).Replace("\r\n", "\n").Replace("\n", "\r\n");
                // Reverse only the schema changes for byte comparison. The
                // format-1 fixture contains a geologist already going home.
                if (version == 1)
                {
                    StringAssert.Contains(text, "  survey.step = 11\r\n");
                    text = text.Replace("  survey.step = 11\r\n", "  survey.step = 7\r\n");
                }
                StringAssert.Contains(text, $"  save_format = {SaveFormat.Current}\r\n");
                text = text.Replace($"  save_format = {SaveFormat.Current}\r\n", "  save_format = 2\r\n")
                    .Replace($"  game_version = {SaveFormat.WriterVersion}\r\n", "")
                    .Replace("].type = 27\r\n", "].type = 26\r\n");
                // Format 6 adds an explicit bridge count. Archived maps have
                // neither bridges nor the optional new-game fish habitat.
                StringAssert.Contains(text, "  bridges = 0\r\n");
                Assert.IsFalse(text.Contains("  fish.channel_count = "));
                text = text.Replace("  bridges = 0\r\n", "");
                // 2.3.180 adds the two beer sliders, at their defaults in older saves.
                StringAssert.Contains(text, "  beer_tavern = 65500\r\n  beer_military = 26200\r\n");
                text = text.Replace("  beer_tavern = 65500\r\n  beer_military = 26200\r\n", "");
                // Format 4 appends beer and two buildings to fixed-width tables.
                text = System.Text.RegularExpressions.Regex.Replace(text,
                    @"(?m)^  (resource_count|flag_prio|inventory_prio|resources|completed_building_count|incomplete_building_count|resource_count_history) = ([0-9,]+)\r$", match =>
                    {
                        int extra = match.Groups[1].Value switch
                        {
                            "resource_count_history" => 120,
                            "completed_building_count" or "incomplete_building_count" => 2,
                            _ => 1
                        };
                        string[] values = match.Groups[2].Value.Split(',');
                        int rank = match.Groups[1].Value switch { "flag_prio" => 3, "inventory_prio" => 9, _ => 0 };
                        foreach (var added in values[^extra..])
                            Assert.AreEqual(rank.ToString(CultureInfo.InvariantCulture), added);
                        if (rank != 0)
                            for (int i = 0; i < values.Length - 1; i++)
                            {
                                int priority = int.Parse(values[i], CultureInfo.InvariantCulture);
                                Assert.AreNotEqual(rank, priority);
                                if (priority > rank) values[i] = (priority - 1).ToString(CultureInfo.InvariantCulture);
                            }
                        return $"  {match.Groups[1].Value} = {string.Join(",", values[..^extra])}\r";
                    });
                // The independent worker table used to be interleaved with inventory priorities.
                text = System.Text.RegularExpressions.Regex.Replace(text,
                    @"(  inventory_prio = [0-9,]+\r\n)(  serf_count = [0-9,]+\r\n)", "$2$1");
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.Latin1.GetBytes(text)));
                Assert.AreEqual(sha256, hash.ToLowerInvariant(), $"format-{version}");
            }
            finally { game.Close(); }
        }

        [TestMethod]
        public void RepeatedOrEmptySections_FallBackToTheConfigFileLayout()
        {
            // ConfigFile merges a repeated "name number" into its first place and drops empty sections.
            var root = new SaveWriterTextSection("game", 0);
            root.Value("a").Write(1);
            root.AddSection("empty", 0);
            var first = root.AddSection("item", 1);
            first.Value("x").Write(1);
            root.AddSection("other", 0).Value("k").Write("v");
            var again = root.AddSection("item", 1);
            again.Value("x").Write(2);
            again.Value("y").Write(3);
            CollectionAssert.AreEqual(ViaConfigFile(root), Direct(root));
            StringAssert.Contains(Encoding.ASCII.GetString(Direct(root)), "[item 1]" + Environment.NewLine + "  x = 2" + Environment.NewLine + "  y = 3");

            var plain = new SaveWriterTextSection("game", 0);
            plain.AddSection("empty", 0);
            var list = plain.AddSection("list", 0);
            for (int i = 0; i < 300; ++i) { list.Value("n").Write(i * 37 - 500); list.Value("m").Write((uint)i); }
            CollectionAssert.AreEqual(ViaConfigFile(plain), Direct(plain));
        }

        [TestMethod]
        public void BoolsAndEnums_KeepTheirOldText()
        {
            // Old: Write(bool) wrote 1/0, Write(Enum) the name or "" for an undefined value.
            var value = new SaveWriterTextValue();
            value.Write(true); value.Write(false);
            Assert.AreEqual("1,0", value.Value);
            var generic = new SaveWriterTextValue();
            generic.Write(Sample.Two); generic.Write((Sample)7); generic.Write(Sample.Zero);
            var boxed = new SaveWriterTextValue();
            boxed.Write((Enum)Sample.Two); boxed.Write((Enum)(Sample)7); boxed.Write((Enum)Sample.Zero);
            // The undefined value as first entry is "", so the next name replaces it.
            Assert.AreEqual("Two,,Zero", generic.Value);
            Assert.AreEqual(boxed.Value, generic.Value);
            var leading = new SaveWriterTextValue();
            leading.Write((Sample)7); leading.Write(Sample.One);
            Assert.AreEqual("One", leading.Value);
        }
    }
}
