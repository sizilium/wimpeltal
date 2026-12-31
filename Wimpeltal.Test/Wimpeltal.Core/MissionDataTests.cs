using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Wimpeltal.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

// Mission data of 2.3.77 (findings B4, B7, K1-K6): texts, landscapes, AI switches, pennant times.
[TestClass, DoNotParallelize]
public class MissionDataTests
{
    // FNV-1a over height, terrain, objects and minerals of every tile: the hash the
    // pinned values below were measured with (it used to live in MapProbeTests).
    internal static ulong MapHash(Map map)
    {
        ulong hash = 1469598103934665603UL;
        void Add(ulong v) { hash ^= v; hash *= 1099511628211UL; }
        foreach (uint p in map.Geometry)
        {
            Add(map.GetHeight(p)); Add((ulong)map.TypeUp(p)); Add((ulong)map.TypeDown(p));
            Add((ulong)map.GetObject(p)); Add((ulong)map.GetResourceType(p)); Add(map.GetResourceAmount(p));
        }
        return hash;
    }

    static ulong NewMapHash(GameInfo info, bool rivers = true, bool longValleys = true, bool richStone = true)
    {
        var game = info.Instantiate(null, null, new Random(info.RandomBase), rivers: rivers, longValleys: longValleys, richStone: richStone);
        try { return MapHash(game.Map); }
        finally { game.Close(); }
    }

    // Hashes of 2.3.76 (generator defaults), measured before the landscape presets existed.
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow("8667715887436237", 3u, "ECCA99DF36418DBB", "E0279FB2FD368268")]
    [DataRow("8667715887436237", 5u, "DDB9692861D543EA", "46E857456EC263A4")]
    [DataRow("2831713285431227", 4u, "430731B9EA4AFADA")]
    [DataRow("1234567812345678", 3u, "79F52B980A407B1F")]
    public void FreeGameSeedsKeepTheirMaps(string seed, uint size, string expected, string withRiver = null)
    {
        var game = new Game(null, null, new Random(seed));
        try
        {
            Assert.IsTrue(game.Init(size, new Random(seed)));
            Assert.AreEqual(expected, MapHash(game.Map).ToString("X16"));
        }
        finally { game.Close(); }
        // Rule 34 now selects a river on two of these maps. Keep the
        // original hashes pinned separately, including the old fish rolls.
        var info = new GameInfo(new Random(seed), aiPlayersOnly: false) { MapSize = size };
        Assert.IsNull(info.Landscape);
        var legacy = info.Instantiate(null, null, new Random(seed), fisheries: false, moreRivers: false, richStone: false);
        try { Assert.AreEqual(expected, MapHash(legacy.Map).ToString("X16")); }
        finally { legacy.Close(); }
        var classic = info.Instantiate(null, null, new Random(seed), fisheries: false, terrainV41: false, richStone: false);
        var current = info.Instantiate(null, null, new Random(seed), terrainV41: false, richStone: false);
        try
        {
            Assert.AreEqual(withRiver ?? expected, MapHash(classic.Map).ToString("X16"));
            Assert.AreEqual(withRiver != null, current.Map.FishChannel.Length > 0);
            foreach (int rule in new[] { 33, 34, 40 })
            {
                var online = OnlineMatch.Create(0, seed, null, null, mapSize: (int)size, ruleset: rule).Game;
                try
                {
                    Assert.AreEqual(rule >= 34 && withRiver != null, online.Map.FishChannel.Length > 0);
                    if (rule >= 34) Assert.AreEqual(MapHash(current.Map), MapHash(online.Map));
                }
                finally { online.Close(); }
            }
            Assert.IsTrue(current.Map.HasFishHabitat);
            foreach (uint p in classic.Map.Geometry)
            {
                Assert.AreEqual(classic.Map.GetHeight(p), current.Map.GetHeight(p));
                Assert.AreEqual(classic.Map.TypeUp(p), current.Map.TypeUp(p));
                Assert.AreEqual(classic.Map.TypeDown(p), current.Map.TypeDown(p));
                Assert.AreEqual(classic.Map.GetObject(p), current.Map.GetObject(p));
                Assert.AreEqual(classic.Map.GetResourceType(p), current.Map.GetResourceType(p));
                if (!classic.Map.IsInWater(p))
                    Assert.AreEqual(classic.Map.GetResourceAmount(p), current.Map.GetResourceAmount(p));
                else
                    Assert.IsTrue(current.Map.GetResourceFish(p) <= current.Map.FishCapacity(p));
            }
            foreach (int rule in new[] { 41, 58, 59, 60, 61 })
            {
                var fresh = OnlineMatch.Create(0, seed, null, null, mapSize: (int)size, ruleset: rule);
                try { Assert.AreEqual(MapHash(fresh.Game.Map), NewMapHash(info, longValleys: rule >= 59, richStone: rule >= 61)); }
                finally { fresh.Game.Close(); }
            }
        }
        finally { classic.Close(); current.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void MissionLandscapesUseAFewPresetsAndClassicKeepsOldMaps()
    {
        var classic = new Dictionary<uint, string>
        {
            [1] = "73F65FE1F5BB848F", [3] = "0BDD32402B3F532D", [4] = "5BF6E5AA9019E8A7",
            [7] = "FB97264C456CBAE6", [8] = "939EA35F5F9624C7", [13] = "42D46844689CB936",
            [14] = "833F1EC06C6D91D0",
            [22] = "2E0D5901532CD622", [29] = "3D90E870A5AA792C"
        };
        var used = new HashSet<MissionLandscape>();
        for (uint index = 0; index < GameInfo.GetMissionCount(); ++index)
        {
            var landscape = GameInfo.GetMissionLandscape(index);
            used.Add(landscape);
            var info = GameInfo.GetMission(index);
            Assert.AreEqual(landscape == MissionLandscape.Classic, info.Landscape == null, $"Mission {index + 1}");
            if (classic.TryGetValue(index + 1, out string expected))
            {
                Assert.AreEqual(MissionLandscape.Classic, landscape);
                Assert.AreEqual(expected, NewMapHash(info, rivers: false).ToString("X16"), $"Mission {index + 1}");
            }
        }
        Assert.AreEqual(Enum.GetValues<MissionLandscape>().Length, used.Count, "Every preset is used.");

        // Each preset is clearly different on average over all mission seeds.
        double Share(MissionLandscape preset, Func<Map.Terrain, bool> terrain)
        {
            double sum = 0;
            for (uint index = 0; index < GameInfo.GetMissionCount(); ++index)
            {
                var info = GameInfo.GetMission(index);
                info.Landscape = preset == MissionLandscape.Classic ? null : GameInfo.LandscapeOf(preset);
                var game = info.Instantiate(null, null, new Random(info.RandomBase));
                try { sum += game.Map.Geometry.Count(p => terrain(game.Map.TypeUp(p))) / (double)game.Map.Geometry.TileCount; }
                finally { game.Close(); }
            }
            return sum / GameInfo.GetMissionCount();
        }
        static bool Water(Map.Terrain t) => t <= Map.Terrain.Water3;
        static bool Mountain(Map.Terrain t) => t >= Map.Terrain.Tundra0;
        Assert.IsTrue(Share(MissionLandscape.Lakes, Water) > 3 * Share(MissionLandscape.Classic, Water));
        Assert.IsTrue(Share(MissionLandscape.Highlands, Mountain) > 1.6 * Share(MissionLandscape.Classic, Mountain));
        Assert.IsTrue(Share(MissionLandscape.LakesAndHills, Water) > 1.8 * Share(MissionLandscape.Classic, Water));
    }

    // A mission saved before its preset changed keeps its stored map: loading never asks the generator.
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SavedMissionKeepsItsOwnMapAndContinuesIdentically()
    {
        uint index = 1; // Mission 2 now uses the lakes preset.
        Assert.AreNotEqual(MissionLandscape.Classic, GameInfo.GetMissionLandscape(index));
        var info = GameInfo.GetMission(index);
        info.Landscape = null; // The map 2.3.76 created for this mission.
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        Game loaded = null, again = null;
        try
        {
            Assert.AreEqual("EB7431CCC195C775", MapHash(game.Map).ToString("X16"));
            var blue = game.GetPlayer(0);
            Assert.IsTrue(game.BuildCastle(Enumerable.Range(0, 37).Select(i => game.Map.PositionAddSpirally(0, (uint)i))
                .First(p => game.CanBuildCastle(p, blue)), blue));
            for (int i = 0; i < 20000 && game.GameTime < 120; ++i) game.Update();
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            ulong atSave = MapHash(game.Map);
            save.Position = 0;
            loaded = HeadlessGame.Load(save);
            save.Position = 0;
            again = HeadlessGame.Load(save);
            Assert.AreEqual(atSave, MapHash(again.Map));
            Assert.AreNotEqual(NewMapHash(GameInfo.GetMission(index)), MapHash(again.Map));
            // The engine does not promise that an uninterrupted game and a loaded one stay
            // identical, but every load of the same save must continue the same way.
            for (int i = 0; i < 20000 && again.GameTime < 300; ++i) again.Update();
            for (int i = 0; i < 20000 && loaded.GameTime < 300; ++i) loaded.Update();
            Assert.AreEqual(300u, loaded.GameTime);
            Assert.AreEqual(MapHash(again.Map), MapHash(loaded.Map));
            Assert.AreEqual(Serialize(again), Serialize(loaded));
        }
        finally
        {
            again?.Close();
            loaded?.Close();
            game.Close();
        }
    }

    static string Serialize(Game game)
    {
        using var stream = new MemoryStream();
        GameSave.Write(stream, game);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OnlyTheFirstOpponentsCarrySwitchesAndTheySurviveLoading()
    {
        for (uint index = 0; index < GameInfo.GetMissionCount(); ++index)
        {
            var info = GameInfo.GetMission(index);
            var game = info.Instantiate(null, null, new Random(info.RandomBase));
            Game loaded = null;
            try
            {
                for (uint slot = 1; slot < info.PlayerCount; ++slot)
                {
                    var ai = game.GetPlayer(slot).AI;
                    var expected = index switch
                    {
                        0 => (false, true, 6),
                        1 => (false, true, 10),
                        2 => (false, true, -1),
                        _ => (true, true, -1)
                    };
                    Assert.AreEqual(expected, (ai.CanAttack, ai.CanExpand, ai.MaxMilitaryBuildings), $"Mission {index + 1}");
                }
                if (index > 3) continue;
                using var save = new MemoryStream();
                GameSave.Write(save, game);
                save.Position = 0;
                loaded = HeadlessGame.Load(save);
                var original = game.GetPlayer(1).AI;
                var restored = loaded.GetPlayer(1).AI;
                Assert.AreEqual((original.CanAttack, original.CanExpand, original.MaxMilitaryBuildings),
                    (restored.CanAttack, restored.CanExpand, restored.MaxMilitaryBuildings), $"Mission {index + 1}");
            }
            finally
            {
                loaded?.Close();
                game.Close();
            }
        }
    }

    static bool IsMilitary(Building building) =>
        building.BuildingType is Building.Type.Hut or Building.Type.Tower or Building.Type.Fortress;

    // Long run with an active AI on blue next to the opponent. Saves after 20 minutes and continues from
    // the loaded game, so both the running switch and the stored one are exercised. Attacks are counted by
    // AIMatchStats (Player.TotalKnightsAttacking is used up within the same update, so it cannot show one).
    // The control run gives the same opponent slot Homen with the rules switched off and must see attacks;
    // otherwise "no attack" would prove nothing.
    [TestMethod, TestCategory("MissionRules")]
    [DataRow(0, false)]
    [DataRow(0, true)]
    [DataRow(1, false)]
    public void PeacefulOpponentNeverAttacksAndKeepsItsLimit(int index, bool control)
    {
        const uint minutes = 150;
        var info = GameInfo.GetMission((uint)index);
        info.GetPlayer(0).SetCharacter(PlayerFace.KingRolph);
        // Keep blue's army smaller in both runs. Two well-stocked fronts can
        // remain in range for the whole match without a profitable sortie.
        info.GetPlayer(0).Supplies = 20;
        var rules = info.GetPlayer(1).Rules;
        // A full army, so that only the switch keeps the opponent at home.
        info.GetPlayer(1).Supplies = 40;
        if (control)
        {
            info.GetPlayer(1).Rules = RivalRules.Default;
            info.GetPlayer(1).SetCharacter(PlayerFace.HomenDoublehorn);
            info.GetPlayer(1).Intelligence = 40;
        }
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        try
        {
            AIStates.AIMatchStats.Enable(game);
            for (int i = 0; i < 200000 && game.GameTime < 20 * 60; ++i)
                Step(game);
            int decisions = Decisions(game);
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            game.Close();
            save.Position = 0;
            game = HeadlessGame.Load(save);
            AIStates.AIMatchStats.Enable(game);
            int maxMilitary = 0, inReach = 0;
            // Blue may complete a production objective before the first contact.
            // Continue to test the attack switch for as long as both castles stand.
            for (int i = 0; i < 2000000 && game.GameTime < minutes * 60; ++i)
            {
                Step(game);
                if (i % 50 == 0)
                {
                    if (game.IsRealmEliminated(game.GetPlayer(0)) || game.IsRealmEliminated(game.GetPlayer(1))) break;
                    var rival = game.GetPlayer(1);
                    maxMilitary = Math.Max(maxMilitary, game.GetPlayerBuildings(rival).Count(IsMilitary));
                    // Samples in which the opponent could have attacked one of blue's buildings.
                    if (game.GetPlayerBuildings(game.GetPlayer(0)).Any(rival.CanAttackBuilding)) inReach++;
                }
            }
            decisions += Decisions(game);
            int issued = Issued(game);
            Console.WriteLine($"Mission {index + 1} control={control}: attack decisions {decisions}, attacks issued after loading {issued}, samples in reach {inReach}, most military {maxMilitary}, time {game.GameTime}, winner {game.WinningPlayer}");
            if (control)
            {
                Assert.IsTrue(issued > 0, "The control opponent must attack, otherwise the check sees nothing.");
                return;
            }
            Assert.IsTrue(inReach > 100, "Blue's buildings must be in the opponent's reach for a while.");
            Assert.AreEqual(0, decisions);
            Assert.AreEqual(0, issued);
            Assert.IsFalse(game.GetPlayer(1).AI.CanAttack);
            if (rules.MaxMilitaryBuildings >= 0)
                Assert.IsTrue(maxMilitary <= rules.MaxMilitaryBuildings, $"{maxMilitary} military buildings");
            Assert.IsTrue(maxMilitary > 0, "The opponent still expands.");
        }
        finally { game.Close(); }

        static void Step(Game game) => game.Update();
        static int Decisions(Game game) => AIStates.AIMatchStats.Of(game)?.For(1).AttackDecisions ?? 0;
        static int Issued(Game game) => AIStates.AIMatchStats.Of(game)?.For(1).AttacksIssued ?? 0;
    }

    // R3-Core item 1: the limit with the REAL mission data (supplies 4 and 6, not the 40 of the test
    // above) and nobody on blue, as the reviewer reproduced it: over three hours the rival of mission 1
    // placed huts number 7 and 8. Counted as the rule counts (AI.MilitaryBuildingCount: every hut,
    // tower and fortress of the realm, finished or under construction, the castle not included),
    // every game second.
    [TestMethod, TestCategory("MissionRules")]
    [DataRow(0)]
    [DataRow(1)]
    public void TheRivalNeverExceedsItsMilitaryLimitWithTheRealMissionData(int index)
    {
        const uint minutes = 180;
        var info = GameInfo.GetMission((uint)index);
        int limit = info.GetPlayer(1).Rules.MaxMilitaryBuildings;
        Assert.IsTrue(limit > 0, "This mission has a limit.");
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        try
        {
            Assert.IsNull(game.GetPlayer(0).AI, "Nobody plays blue.");
            var rival = game.GetPlayer(1);
            Assert.AreEqual(limit, rival.AI.MaxMilitaryBuildings);
            int most = 0;
            uint mostAt = 0, second = uint.MaxValue;
            for (int i = 0; i < 20_000_000 && game.GameTime < minutes * 60; ++i)
            {
                game.Update();
                if (game.GameTime == second) continue;
                second = game.GameTime;
                int count = game.GetPlayerBuildings(rival).Count(building => building.IsMilitary(false));
                if (count > most) { most = count; mostAt = game.GameTime; }
                Assert.IsTrue(count <= limit, $"Mission {index + 1}: {count} military buildings at {game.GameTime} s, limit {limit}.");
            }
            Console.WriteLine($"Mission {index + 1}: most military {most} (first at {mostAt} s), limit {limit}, time {game.GameTime}");
            Assert.AreEqual(minutes * 60, game.GameTime, "The run reached its end.");
            Assert.IsTrue(most > 0, "The rival still expands.");
        }
        finally { game.Close(); }
    }

    // R3-Core item 1, the place where the building is put down: an order for a hut that was
    // decided earlier (here handed over with its finished site search) is carried out below the
    // limit and dropped at the limit, whichever decision queued it.
    [TestMethod, TestCategory("MissionRules")]
    public void AQueuedHutOrderIsDroppedOnceTheLimitIsReached()
    {
        var info = GameInfo.GetMission(0);
        int limit = info.GetPlayer(1).Rules.MaxMilitaryBuildings;
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        try
        {
            var rival = game.GetPlayer(1);
            var ai = rival.AI;
            for (int i = 0; i < 20_000_000 && ai.MilitaryBuildingCount < limit - 1 && game.GameTime < 3 * 3600; ++i)
                game.Update();
            Assert.AreEqual(limit - 1, ai.MilitaryBuildingCount, "One below the limit.");

            // Below the limit the order is carried out (positive control).
            Assert.IsTrue(Order(out uint first), "The hut one below the limit is placed.");
            Assert.AreEqual(Building.Type.Hut, game.GetBuildingAtPosition(first)?.BuildingType);
            Assert.AreEqual(limit, ai.MilitaryBuildingCount);

            // At the limit the same kind of order is dropped and nothing is placed.
            Assert.IsFalse(Order(out uint second), "No hut beyond the limit.");
            Assert.IsNull(game.GetBuildingAtPosition(second));
            Assert.AreEqual(limit, ai.MilitaryBuildingCount);
        }
        finally { game.Close(); }

        // Pushes a hut order whose site search already found a free site and runs it once.
        bool Order(out uint site)
        {
            var player = game.GetPlayer(1);
            var map = game.Map;
            site = Global.INVALID_MAPPOS;
            for (uint pos = 0; pos < map.TileCount && site == Global.INVALID_MAPPOS; ++pos)
                if (map.HasOwner(pos) && map.GetOwner(pos) == player.Index && game.CanBuildBuilding(pos, Building.Type.Hut, player))
                    site = pos;
            Assert.AreNotEqual(Global.INVALID_MAPPOS, site, "A free site for a hut.");
            var order = new AIStates.AIStateBuildBuilding(Building.Type.Hut);
            typeof(AIStates.AIStateBuildBuilding).GetField("searchTask",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(order, System.Threading.Tasks.Task.FromResult(site));
            player.AI.PushState(order);
            order.Update(player.AI, game, player, info.GetPlayer(1), 50);
            Assert.IsTrue(order.Killed, "The order is done either way.");
            return game.GetBuildingAtPosition(site) != null;
        }
    }

    // Phone dialog limits, measured in characters for the longest of the six languages.
    internal const int SubtitleLimit = 32, BriefingLimit = 250, EpilogueLimit = 110;

    [TestMethod]
    [DataRow("en")]
    [DataRow("de")]
    [DataRow("fr")]
    [DataRow("it")]
    [DataRow("es")]
    [DataRow("nl")]
    [DataRow("pt")]
    [DataRow("pl")]
    [DataRow("tr")]
    [DataRow("sv")]
    [DataRow("ar")]
    [DataRow("zh")]
    [DataRow("hi")]
    public void EveryMissionHasShortTextsInEveryLanguage(string language)
    {
        var previous = Strings.Culture;
        try
        {
            Strings.Culture = CultureInfo.GetCultureInfo(language);
            var briefings = new HashSet<string>();
            for (uint index = 0; index < GameInfo.GetMissionCount(); ++index)
            {
                string label = $"{language} mission {index + 1}";
                string subtitle = GameInfo.GetMissionText(index, MissionText.Subtitle);
                string briefing = GameInfo.GetMissionText(index, MissionText.Briefing);
                string epilogue = GameInfo.GetMissionText(index, MissionText.Epilogue);
                foreach (var goal in GameInfo.MissionGoals((int)index))
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(GameInfo.MissionGoalText(goal.Key)), $"{label} {goal.Key}");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(GameInfo.MissionGoalText("Rule")), label);
                    if (index != GameInfo.StoneRingLevel)
                        Assert.AreNotEqual(briefing, GameInfo.GetMissionText(index, MissionText.Briefing, classic: true), label);
                    else
                        Assert.IsFalse(string.IsNullOrWhiteSpace(GameInfo.GoalRule(GameInfo.MissionGoals((int)index))), label);
                }
                foreach (var (text, limit) in new[] { (subtitle, SubtitleLimit), (briefing, BriefingLimit), (epilogue, EpilogueLimit) })
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(text), label);
                    Assert.IsLessThanOrEqualTo(limit, text.Length, $"{label}: {text}");
                    Assert.AreEqual(text.Trim(), text, label);
                    Assert.IsFalse(text.Contains('\n') || text.Contains('{'), label);
                }
                Assert.IsTrue(briefings.Add(briefing), label);
                // The briefing names every opponent by its short name.
                foreach (var rival in GameInfo.GetMission(index).Players.Skip(1))
                {
                    string name = index == GameInfo.StoneRingLevel
                        ? language switch { "zh" => "弗罗林", "ar" => "فرولين", "hi" => "फ़्रोलिन", _ => "Frollin" }
                        : ShortName(rival.Face, language);
                    Assert.IsTrue(briefing.Contains(name, StringComparison.Ordinal), $"{label}: {name} missing");
                }
            }
            Assert.AreEqual("", GameInfo.GetMissionText(GameInfo.GetMissionCount(), MissionText.Briefing));
        }
        finally { Strings.Culture = previous; }
    }

    // The part of the character name that briefings use ("Balduin der ehemalige Mönch" -> "Balduin").
    static string ShortName(PlayerFace face, string language) => face switch
    {
        PlayerFace.LadyAmalie => "Amalie",
        PlayerFace.KumpyOnefinger => "Kumpy",
        PlayerFace.CountAldaba => "Aldaba",
        PlayerFace.KingRolph => "Rolph",
        PlayerFace.HomenDoublehorn => "Homen",
        _ => face.ToString()
    };

    [TestMethod]
    public void PennantTimesClimbAndLeaveRoomForAHuman()
    {
        uint previous = 0;
        for (uint index = 0; index < GameInfo.GetMissionCount(); ++index)
        {
            var times = GameInfo.GetMissionPennantSeconds(index);
            Assert.HasCount(3, times);
            Assert.IsTrue(times[0] < times[1] && times[1] < times[2], $"Mission {index + 1}");
            Assert.IsTrue(times.All(t => t % 300 == 0), $"Mission {index + 1}");
            // AI on blue needed 109 minutes for mission 1 (report 2.3.65); a human gets more than that for one pennant.
            Assert.IsTrue(times[2] >= 150 * 60, $"Mission {index + 1}");
            if (index == GameInfo.StoneRingLevel)
                Assert.IsTrue(times[0] < previous, "The final duel is shorter than the five-landmark campaign.");
            else Assert.IsTrue(times[0] >= previous, $"Mission {index + 1}");
            previous = times[0];
        }
        Assert.IsEmpty(GameInfo.GetMissionPennantSeconds(GameInfo.GetMissionCount()));
    }
}
