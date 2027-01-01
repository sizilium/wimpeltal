using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Hashes measured with 2.4.2, before large rocks existed. Published online rules
// replay a match from its seed, so their maps must never change.
[TestClass, DoNotParallelize]
public class RockFrozenMapTests
{
    static string[] Seeds()
    {
        var random = new Random("4835227678513462");
        var seeds = new string[16];
        for (int i = 0; i < seeds.Length; i++) seeds[i] = new Random(random.Next(), random.Next(), random.Next()).ToString();
        return seeds;
    }

    static ulong Fold(ulong hash, Game game)
    {
        try { return (hash ^ MissionDataTests.MapHash(game.Map)) * 1099511628211UL; }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(1, "F65DF1257574F722")]
    [DataRow(28, "32ED783077758923")]
    [DataRow(30, "AE591EE4E0EB2025")]
    [DataRow(31, "6FEA5F704F0A57E7")]
    [DataRow(34, "83907E8EFE19A271")]
    [DataRow(41, "4E3B627E3C2890B9")]
    [DataRow(59, "42EE3D3B0E0AE22E")]
    [DataRow(60, "42EE3D3B0E0AE22E")]
    public void PublishedRulesKeepTheirMaps(int rule, string expected)
    {
        ulong hash = 1469598103934665603UL;
        foreach (string seed in Seeds())
            for (int size = 3; size <= (rule >= 59 ? 6 : 5); size++)
                for (int rivers = 0; rivers <= (rule >= 59 ? 2 : 0); rivers++)
                    hash = Fold(hash, OnlineMatch.Create(0, seed, null, null, mapSize: size, ruleset: rule, rivers: rivers).Game);
        Assert.AreEqual(expected, hash.ToString("X16"), $"Rule {rule}");
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void MissionsAndTutorialsKeepTheirMaps()
    {
        ulong hash = 1469598103934665603UL;
        void Add(GameInfo info) => hash = Fold(hash, info.Instantiate(null, null, new Random(info.RandomBase)));
        for (uint i = 0; i < GameInfo.GetMissionCount(); i++) Add(LegacyCampaign.GetMission(i));
        for (uint i = 0; i < GameInfo.GetTutorialCount(); i++) Add(GameInfo.GetTutorial(i));
        Add(GameInfo.GetIntroduction());
        Assert.AreEqual("ACFD85A09120AA45", hash.ToString("X16"));
        // The siege lesson now starts with a completed fortress.
        Add(GameInfo.GetMission(GameInfo.TribockLevel));
        Assert.AreEqual("206CF18CFD267EC7", hash.ToString("X16"));
    }
}
