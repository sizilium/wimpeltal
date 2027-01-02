using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.Localization;
using Good = Wimpeltal.Resource.Type;
using Works = Wimpeltal.Building.Type;

namespace Wimpeltal.Test.Core;

[TestClass]
[DoNotParallelize]
public class FirstVoyageTests
{
    static Game Start() => GameInfo.GetMission(GameInfo.VoyageLevel).Instantiate(null, null, new Random("1234567812345678"));

    static Game Reload(Game game)
    {
        using var bytes = new MemoryStream();
        GameSave.Write(bytes, game);
        bytes.Position = 0;
        var copy = HeadlessGame.Load(bytes);
        copy.Resume();
        return copy;
    }

    static MissionGoal Goal(Game game, string key) => game.MissionGoals().Single(g => g.Key == key);

    [TestMethod]
    public void TheIdentityStaysAndThePlaceCounts()
    {
        var order = Enumerable.Range(0, GameInfo.CampaignLength).Select(i => GameInfo.StepMission(1, i)).ToArray();
        CollectionAssert.AreEqual(Enumerable.Range(1, 12).Append(1202).Append(13).Append(1301).Concat(Enumerable.Range(14, 19)).ToArray(), order);
        for (int i = 0; i < order.Length; i++)
        {
            Assert.AreEqual(i + 1, GameInfo.MissionPlace(order[i]));
            Assert.IsTrue(GameInfo.IsMission(order[i]));
            Assert.AreEqual((uint)order[i] - 1, GameInfo.GetMission((uint)order[i] - 1).Level);
        }
        Assert.AreEqual(34, order.Length);
        Assert.AreEqual(32u, GameInfo.GetMissionCount());
        Assert.AreEqual(14, GameInfo.OpensAt(1301));
        Assert.AreEqual(1301, GameInfo.StepMission(13, 1));
        Assert.AreEqual(14, GameInfo.StepMission(1301, 1));
        Assert.AreEqual(32, GameInfo.StepMission(32, 1));
        // The number is reserved, the mission does not exist yet.
        foreach (int number in new[] { 0, -1, 33, 2801, 1300 }) Assert.IsFalse(GameInfo.IsMission(number), number.ToString());
    }

    [TestMethod]
    public void TheWorldTeachesWhyOneSails()
    {
        var game = Start();
        var map = game.Map;
        var me = game.GetPlayer(0);
        int home = map.IsleAt(me.CastlePosition);
        Assert.IsTrue(game.SeafaringUnlocked && map.Geometry.Archipelago && me.HasCastle && game.GetPlayer(1).HasCastle);
        Assert.AreNotEqual(home, map.IsleAt(game.GetPlayer(1).CastlePosition));

        bool Rock(uint p) => Map.IsRock(map.GetObject(p));
        var stones = map.Geometry.Where(Rock).GroupBy(p => map.IsleAt(p)).ToDictionary(g => g.Key, g => g.Count());
        // A reserve for somebody who has built with the last stone, too little and too far away to begin with.
        Assert.AreEqual(3, stones[home]);
        Assert.IsTrue(map.Geometry.Where(p => Rock(p) && map.IsleAt(p) == home).All(p => map.Distance(p, me.CastlePosition) > 12));
        Assert.IsFalse(map.Geometry.Any(p => map.IsleAt(p) == home && map.GetResourceType(p) == Map.Minerals.Stone && map.GetResourceAmount(p) > 0));
        uint near = map.Geometry.Where(p => Rock(p) && map.IsleAt(p) != home).MinBy(p => map.Distance(p, me.CastlePosition));
        int rocky = map.IsleAt(near);
        Assert.AreNotEqual(rocky, map.IsleAt(game.GetPlayer(1).CastlePosition));
        Assert.IsTrue(stones[rocky] >= 30, $"{stones[rocky]} rocks over there.");

        // Harbour and yard find their place inside the first border.
        Assert.IsNotNull(SettlementAdvisor.Coast(game, me, Works.Harbour, me.CastlePosition));
        int Plots(Works type) => map.Geometry.Count(p => game.CanBuildBuilding(p, type, me));
        Assert.IsTrue(Plots(Works.Harbour) >= 8 && Plots(Works.Shipyard) >= 3, $"{Plots(Works.Harbour)} plots for a harbour, {Plots(Works.Shipyard)} for a yard.");
        int gap = map.Geometry.Where(p => map.IsleAt(p) == rocky).Min(p => map.Distance(p, me.CastlePosition));
        Assert.IsTrue(gap <= 26, $"The other island begins {gap} steps from the castle.");

        var store = game.GetBuildingAtPosition(me.CastlePosition).Inventory;
        Assert.IsTrue(store.GetCountOf(Good.Plank) >= 50 && store.GetCountOf(Good.Stone) >= 20 && store.GetCountOf(Good.Steel) >= 3);
    }

    [TestMethod]
    public void OnlyStonesFromOverThereCount()
    {
        var game = Start();
        var ship = Shore(game, out var home, out var away);
        Assert.AreEqual(1u, Goal(game, "HarbourFounded").Current);
        int stone = (int)Good.Stone;
        ship.House = home;
        for (int i = 0; i < 5; i++) { game.RecordShipped(ship, stone, true); game.RecordShipped(ship, stone, false); }
        Assert.AreEqual(0u, Goal(game, "StoneShipped").Current, "Loaded and unloaded at home.");
        ship.House = away;
        for (int i = 0; i < 3; i++) game.RecordShipped(ship, stone, true);
        game.RecordShipped(ship, (int)Good.Plank, true);
        ship.House = home;
        game.RecordShipped(ship, stone, false);
        Assert.AreEqual(1u, Goal(game, "StoneShipped").Current);

        // The stones that are still at sea are not forgotten by a save.
        var copy = Reload(game);
        Assert.IsTrue(copy.IsFirstVoyage);
        CollectionAssert.AreEqual(game.MissionGoals(), copy.MissionGoals());
        var twin = copy.Ships.Single(s => s.Owner == 0);
        twin.House = home;
        for (int i = 0; i < 6; i++) copy.RecordShipped(twin, stone, false);
        Assert.AreEqual(3u, Goal(copy, "StoneShipped").Current);
        Assert.IsTrue(copy.WinningPlayer < 0);

        twin.House = away;
        for (int i = 0; i < 9; i++) copy.RecordShipped(twin, stone, true);
        twin.House = home;
        for (int i = 0; i < 9; i++) copy.RecordShipped(twin, stone, false);
        copy.RecordLaunch(twin);
        for (int i = 0; i < 200 && copy.WinningPlayer < 0; i++) copy.Update();
        Assert.AreEqual(0, copy.WinningPlayer);
    }

    // Two finished harbours and a ship, without waiting for them.
    static Ship Shore(Game game, out uint home, out uint away)
    {
        var me = game.GetPlayer(0);
        uint place = SettlementAdvisor.Coast(game, me, Works.Harbour, me.CastlePosition).Value;
        home = SeafaringTests.Place(game, Works.Harbour, place).Index;
        var ship = SeafaringTests.Launch(game, game.SeaPlaceOf(home).Water);
        int isle = game.Map.IsleAt(me.CastlePosition);
        uint far = game.FoundingSites(ship).First(p => game.Map.IsleAt(p) != isle);
        away = SeafaringTests.Place(game, Works.Harbour, far).Index;
        return ship;
    }

    [TestMethod]
    public void TheTextsExistInEveryLanguage()
    {
        var old = Strings.Culture;
        try
        {
            foreach (var language in "de en fr it es nl pt pl tr sv zh hi ar".Split(' '))
            {
                Strings.Culture = CultureInfo.GetCultureInfo(language);
                string subtitle = GameInfo.GetMissionText(GameInfo.VoyageLevel, MissionText.Subtitle);
                string briefing = GameInfo.GetMissionText(GameInfo.VoyageLevel, MissionText.Briefing);
                Assert.IsTrue(subtitle.Length is > 0 and <= MissionDataTests.SubtitleLimit, language);
                Assert.IsTrue(briefing.Length is > 0 and <= MissionDataTests.BriefingLimit && briefing.Contains("Balduin"), language);
                Assert.IsTrue(GameInfo.GetMissionText(GameInfo.VoyageLevel, MissionText.Epilogue).Length is > 0 and <= MissionDataTests.EpilogueLimit, language);
                foreach (var goal in GameInfo.MissionGoals(GameInfo.VoyageLevel)) Assert.AreNotEqual("", GameInfo.MissionGoalText(goal.Key), language);
                if (language != "en") Assert.AreNotEqual("The first voyage", subtitle, language);
            }
        }
        finally { Strings.Culture = old; }
    }

    // How long the mission takes for somebody who does one thing after the other with a pause
    // in between, as in the sentences of the advisor (FV_PAUSE=<seconds>).
    [TestMethod]
    public void SomebodyWhoFollowsTheAdvisorWins()
    {
        int pause = int.TryParse(Environment.GetEnvironmentVariable("FV_PAUSE"), out int p) ? p : 60;
        var game = Start();
        var seen = new List<string>();
        long next = 120;
        int step = 0;
        uint home = 0, yard = 0, away = 0;
        var me = game.GetPlayer(0);
        var map = game.Map;
        uint castle = me.CastlePosition;
        bool rivalSailed = false;
        var said = new HashSet<string>();
        Func<bool>[] steps =
        [
            () => Settle(game, Works.Lumberjack, castle, castle),
            () => Settle(game, Works.Sawmill, castle, castle),
            () => Settle(game, Works.Harbour, castle, castle) && (home = Last(Works.Harbour)) != 0,
            () => Settle(game, Works.Shipyard, castle, castle) && (yard = Last(Works.Shipyard)) != 0,
            () => Settle(game, Works.Lumberjack, castle, castle),
            () => Settle(game, Works.Forester, castle, castle),
            () => game.SeaOrder(me, 0, yard, 0),
            () => Mine() is { Built: true, Phase: ShipPhase.Docked } ship && game.SeaOrder(me, 11, ship.Index, 0),
            () => Mine() is { CanFound: true } ship && ship.Cargo.Zip(ship.Plan).All(g => g.First >= g.Second) && game.SailToFound(ship, Overseas(ship)),
            () => game.Buildings.FirstOrDefault(b => b.Index != 0 && b.Player == 0 && b.IsDone && game.IsVoyageHarbour(b)) is { } b && (away = b.Index) != 0,
            () => Settle(game, Works.Stonecutter, Rocks(game.GetBuilding(away).Position), game.GetBuilding(away).Position),
            () => Settle(game, Works.Stonecutter, Rocks(game.GetBuilding(away).Position), game.GetBuilding(away).Position)
        ];
        for (long tick = 0; game.WinningPlayer < 0 && game.GameTime < 4 * 3600; tick++)
        {
            game.Update();
            if (tick % 50 != 0) continue;
            rivalSailed |= game.Ships.Any(s => s.Owner == 1 && s.Phase == ShipPhase.Sailing);
            foreach (var hint in SettlementAdvisor.Evaluate(game, me).Where(h => h.Key.StartsWith("seaV") && said.Add(h.Key))) Mark("Jost " + hint.Key);
            foreach (var goal in game.MissionGoals()) if (goal.Current >= goal.Target && said.Add(goal.Key)) Mark("goal " + goal.Key);
            if (Goal(game, "StoneShipped").Current == 11) Save("nearly");
            if (away != 0) Save("abroad");
            if (Mine()?.Built == true) Save("launched");
            if (step < steps.Length && game.GameTime >= next && steps[step]())
            {
                Mark("step " + step++);
                next = game.GameTime + pause;
            }
        }
        Note($"pause {pause}: won by {game.WinningPlayer} after {game.GameTime / 60} minutes of game time, Balduin sailed: {rivalSailed}\n  " + string.Join("\n  ", seen));
        Assert.AreEqual(0, game.WinningPlayer, string.Join(", ", seen));
        CollectionAssert.IsSubsetOf(new[] { "seaVoyage", "seaVoyageShip", "seaVoyageStone" }, said.ToArray());

        // FV_STATES=<folder>: saves of the stages, for pictures.
        void Save(string name)
        {
            if (Environment.GetEnvironmentVariable("FV_STATES") is not { Length: > 0 } folder || !said.Add("save " + name) && name != "nearly") return;
            using var file = File.Create(Path.Combine(folder, name + ".save"));
            GameSave.Write(file, game);
        }
        void Mark(string what) => seen.Add($"{game.GameTime / 60}:{game.GameTime % 60:00} {what}");
        uint Last(Works type) => game.Buildings.Last(b => b.Index != 0 && b.Player == 0 && b.BuildingType == type).Index;
        Ship Mine() => game.Ships.Find(s => s.Owner == 0);
        uint Rocks(uint from) => map.Geometry.Where(p => Map.IsRock(map.GetObject(p))).MinBy(p => map.Distance(p, from));
        // The free coast with the nearest rocks.
        uint Overseas(Ship ship) => game.FoundingSites(ship).Where(p => map.IsleAt(p) != map.IsleAt(castle) && map.IsleAt(p) != map.IsleAt(game.GetPlayer(1).CastlePosition))
            .OrderBy(p => map.Distance(p, Rocks(p)) / 4).ThenBy(p => map.Distance(p, castle)).First();
    }

    // The nearest plot and a road to the nearest flag of the own net.
    static bool Settle(Game game, Works type, uint near, uint net)
    {
        var (map, me) = (game.Map, game.GetPlayer(0));
        uint from = map.MoveDownRight(net);
        foreach (uint site in map.Geometry.Where(p => map.HasOwner(p) && map.GetOwner(p) == 0 && map.Distance(p, near) < 24).OrderBy(p => map.Distance(p, near)).ThenBy(p => p))
        {
            if (!game.CanBuildBuilding(site, type, me)) continue;
            uint door = map.MoveDownRight(site);
            foreach (uint flag in map.Geometry.Where(p => map.HasFlag(p) && map.GetOwner(p) == 0 && map.IsleAt(p) == map.IsleAt(net)).OrderBy(p => map.Distance(p, door)).ThenBy(p => map.Distance(p, from)).Take(3))
            {
                if (flag == door) return game.BuildBuilding(site, type, me);
                var road = Pathfinder.FindShortestPath(map, flag, door, maxLength: 20, endThere: true, blockedPosition: site, landOnly: true);
                if (!road.Valid) continue;
                if (!game.BuildBuilding(site, type, me)) break;
                if (game.BuildRoad(road, me)) return true;
                game.DemolishBuilding(site, me);
                break;
            }
        }
        return false;
    }

    // FV_SEEDS=<number>: which worlds suit the mission. Prints one line for each.
    [TestMethod]
    public void SearchForAWorld()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("FV_SEEDS"), out int count)) return;
        string kept = GameInfo.FirstVoyageSeed;
        var random = new Random("2718281828451145");
        try
        {
            for (int n = 0; n < count; n++)
            {
                GameInfo.FirstVoyageSeed = new Random(random.Next(), random.Next(), random.Next()).ToString();
                Note(Describe());
            }
        }
        finally { GameInfo.FirstVoyageSeed = kept; }
    }

    static string Describe()
    {
        Game game;
        try { game = Start(); }
        catch (Exception e) { return $"{GameInfo.FirstVoyageSeed} {e.Message}"; }
        var map = game.Map;
        var me = game.GetPlayer(0);
        uint castle = me.CastlePosition;
        uint near = map.Geometry.Where(p => Map.IsRock(map.GetObject(p)) && map.IsleAt(p) != map.IsleAt(castle)).MinBy(p => map.Distance(p, castle));
        int rocky = map.IsleAt(near), home = map.IsleAt(castle);
        var land = map.Geometry.Where(p => map.IsleAt(p) == rocky).ToList();
        var coast = SettlementAdvisor.Coast(game, me, Works.Harbour, castle);
        var mine = map.Geometry.Where(p => map.HasOwner(p) && map.GetOwner(p) == 0 && game.CanBuildBuilding(p, Works.Harbour, me)).Count();
        var sites = land.Count(p => game.PlanFounding(p, me) != null);
        int rocks = land.Count(p => Map.IsRock(map.GetObject(p)));
        return $"{GameInfo.FirstVoyageSeed} gap {land.Min(p => map.Distance(p, castle))} moved {map.Distance(castle, game.HomeSites[0])} harbour {(coast is { } c ? map.Distance(c, castle) : -1)} plots {mine} yards {map.Geometry.Count(p => map.HasOwner(p) && map.GetOwner(p) == 0 && game.CanBuildBuilding(p, Works.Shipyard, me))} " +
            $"over there {land.Count} land {sites} sites {rocks} rocks, home {map.Geometry.Count(p => map.IsleAt(p) == home)}, Balduin {map.Distance(castle, game.GetPlayer(1).CastlePosition)}";
    }

    static void Note(string line)
    {
        if (Environment.GetEnvironmentVariable("SEA_NOTES") is { Length: > 0 } file) File.AppendAllText(file, line + "\n");
        Console.WriteLine(line);
    }
}
