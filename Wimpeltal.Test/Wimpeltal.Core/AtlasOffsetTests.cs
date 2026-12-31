using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Render;

namespace Wimpeltal.Test.Core
{
    // F4 (2.3.77): renderers assign an atlas offset to the same sprite on every
    // simulation step. The browser atlas reuses the sprite's own unchanged
    // offset instead of allocating a copy (about 94,000 copies per second in a
    // 90-minute five-realm game, 12 % of all managed allocation).
    [TestClass]
    public class AtlasOffsetTests
    {
        sealed class CopyingAtlas : ITextureAtlas
        {
            public Texture Texture => null;
            public Position GetOffset(uint spriteIndex) => new Position((int)spriteIndex, 7);
        }

        [TestMethod]
        public void Reuse_KeepsTheCallersInstanceOnlyWhileTheOffsetIsUnchanged()
        {
            var current = new Position(12, 34);
            Assert.AreSame(current, AtlasOffset.Reuse(current, 12, 34));

            var moved = AtlasOffset.Reuse(current, 12, 35);
            Assert.AreNotSame(current, moved);
            Assert.AreEqual((12, 35), (moved.X, moved.Y));
            // Never shift the old instance: another sprite or a text renderer may hold it.
            Assert.AreEqual((12, 34), (current.X, current.Y));

            var created = AtlasOffset.Reuse(null, 0, 0);
            Assert.IsNotNull(created);
            Assert.AreEqual((0, 0), (created.X, created.Y));
        }

        [TestMethod]
        public void DefaultOffsetFor_StillReturnsAFreshCopy()
        {
            // The desktop atlas does not override OffsetFor; it keeps its old behaviour.
            ITextureAtlas atlas = new CopyingAtlas();
            var current = new Position(5, 7);
            var result = atlas.OffsetFor(current, 5);
            Assert.AreNotSame(current, result);
            Assert.AreEqual((5, 7), (result.X, result.Y));
        }

        [TestMethod]
        public void RenderObjects_AssignAtlasOffsetsThroughOffsetFor()
        {
            var folder = Path.Combine(SourceRoot(), "Wimpeltal.Core", "Render");
            var direct = new Regex(@"\.TextureAtlasOffset = [\w.()\[\]]+\.GetOffset\(");
            var offenders = Directory.GetFiles(folder, "*.cs")
                .SelectMany(file => File.ReadLines(file).Select((line, index) => (file, line, index)))
                .Where(x => direct.IsMatch(x.line))
                .Select(x => $"{Path.GetFileName(x.file)}:{x.index + 1}")
                .ToArray();
            Assert.AreEqual(0, offenders.Length, "Use OffsetFor(sprite.TextureAtlasOffset, index): " + string.Join(", ", offenders));
        }

        static string SourceRoot([CallerFilePath] string path = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", ".."));
    }
}
