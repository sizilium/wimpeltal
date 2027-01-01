using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// The campaign maps of 2.3.77 to 2.4.10. Saves from that time hold them, with
// the objectives of their revision. New missions no longer start on them.
internal static class LegacyCampaign
{
    internal static readonly LandscapeParameters Lakes = new(60, 30, 0x9999), Highlands = new(20, 14, 0x7800), LakesAndHills = new(60, 30, 0x8000);

    static readonly (string Seed, LandscapeParameters? Landscape)[] maps =
    [
        ("6851231761241723", null), ("3571145853242552", Lakes), ("5255183871528368", null), ("2148837876542462", null),
        ("7481174511656141", Highlands), ("7658682285642153", LakesAndHills), ("8741522265745558", null), ("3466712254821231", null),
        ("2325651488512437", LakesAndHills), ("2186713225885213", Lakes), ("8115255747432164", Highlands), ("4682144832344481", LakesAndHills),
        ("1748482627331142", null), ("7516388234147731", null), ("8888577587531661", LakesAndHills), ("2143826575368646", Lakes),
        ("1626428424375742", null), ("2554648721588814", Lakes), ("4611377881351255", Highlands), ("1563575811511138", null),
        ("8264176523346364", Highlands), ("5824768177786551", null), ("8145165511542741", Lakes), ("7246255846154152", LakesAndHills),
        ("8848182118675726", null), ("6415765782868162", LakesAndHills), ("6778312251133471", LakesAndHills), ("6474687882256538", null),
        ("7538524342484531", null), ("7776454683513662", Lakes), ("5263784753748468", Highlands), ("6482472353186732", null)
    ];

    internal static LandscapeParameters? Landscape(uint level) => level < maps.Length ? maps[level].Landscape : null;

    /// <summary>The mission as it began before the worlds of 2.4.11.</summary>
    internal static GameInfo GetMission(uint level)
    {
        var info = GameInfo.GetMission(level);
        if (info?.World == null) return info;
        info.World = null;
        info.Island = false;
        info.RandomBase = new Random(maps[level].Seed);
        info.Landscape = maps[level].Landscape;
        info.MapSize = level == 30 ? 5u : info.PlayerCount == 5 ? 4u : 3u;
        if (level != GameInfo.StoneRingLevel) return info;
        info.GetPlayer(0).CastlePosition = new(44, 52);
        info.GetPlayer(1).CastlePosition = new(55, 41);
        return info;
    }
}
