using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using Wimpeltal.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core
{
    [TestClass]
    public class LocalizationTextTests
    {
        [TestMethod]
        [DataRow("en")]
        [DataRow("de")]
        [DataRow("it")]
        [DataRow("fr")]
        [DataRow("es")]
        [DataRow("nl")]
        [DataRow("pt")]
        [DataRow("pl")]
        [DataRow("tr")]
        [DataRow("sv")]
        public void Catalog_UsesOnlyLineFeedForResourceLineBreaks(string cultureName)
        {
            var resources = new ResourceManager(Strings.ResourceManager.BaseName, typeof(Strings).Assembly);
            try
            {
                var catalog = resources.GetResourceSet(CultureInfo.GetCultureInfo(cultureName), true, true);
                Assert.IsNotNull(catalog);
                foreach (DictionaryEntry entry in catalog)
                    Assert.IsFalse(((string)entry.Value).Contains('\r'), $"Unexpected carriage return: {entry.Key}");
            }
            finally
            {
                resources.ReleaseAllResources();
            }
        }

        [TestMethod]
        [DataRow("de")]
        [DataRow("it")]
        [DataRow("fr")]
        [DataRow("es")]
        [DataRow("nl")]
        [DataRow("pt")]
        [DataRow("pl")]
        [DataRow("tr")]
        [DataRow("sv")]
        [DataRow("de-DE")]
        [DataRow("de-AT")]
        [DataRow("de-CH")]
        [DataRow("it-IT")]
        [DataRow("fr-FR")]
        [DataRow("es-ES")]
        [DataRow("nl-NL")]
        public void Catalog_ValidatesTemplatesAndResolvesRegionalCultures(string cultureName)
        {
            var resources = new ResourceManager(Strings.ResourceManager.BaseName, typeof(Strings).Assembly);
            try
            {
                var culture = CultureInfo.GetCultureInfo(cultureName);
                var localized = resources.GetResourceSet(CultureInfo.GetCultureInfo(culture.TwoLetterISOLanguageName), true, false);
                var english = resources.GetResourceSet(CultureInfo.GetCultureInfo("en"), true, true);

                Assert.IsNotNull(localized, "The satellite resource must be packaged.");
                Assert.IsNotNull(english);

                foreach (DictionaryEntry entry in localized)
                {
                    string key = (string)entry.Key;
                    string source = english.GetString(key);
                    Assert.IsNotNull(source, $"Unknown key: {key}");
                    string translation = (string)entry.Value;
                    Assert.IsFalse(string.IsNullOrWhiteSpace(translation), $"Empty translation: {key}");
                    Assert.AreEqual(CompositeFormat.Parse(source).MinimumArgumentCount,
                        CompositeFormat.Parse(translation).MinimumArgumentCount, key);
                    CollectionAssert.AreEquivalent(
                        Regex.Matches(source, @"\{(\d+)[,:}]").Select(match => match.Groups[1].Value).ToArray(),
                        Regex.Matches(translation, @"\{(\d+)[,:}]").Select(match => match.Groups[1].Value).ToArray(), key);
                }

                foreach (DictionaryEntry entry in english)
                {
                    string key = (string)entry.Key;
                    string expected = localized.GetString(key);
                    Assert.IsNotNull(expected, key);
                    Assert.AreEqual(expected, resources.GetString(key, culture), key);
                }
            }
            finally
            {
                resources.ReleaseAllResources();
            }
        }
    }
}
