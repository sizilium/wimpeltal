using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class MissionSweepTests
{
    private sealed class Errors() : Log.Logger(Log.Level.Error, "Error")
    {
        public readonly List<string> Messages = new();
        public override void Write(ErrorSystemType subsystem, string message) => Messages.Add($"{subsystem}: {message}");
    }

    // Opt-in extended test. Use separate hosts for parallel runs because engine logging is global.
    [TestMethod, TestCategory("MissionSweep")]
    public void CampaignSimulation()
    {
        string folder = Environment.GetEnvironmentVariable("WIMPELTAL_MISSION_OUTPUT");
        if (string.IsNullOrWhiteSpace(folder))
            Assert.Inconclusive("Set WIMPELTAL_MISSION_OUTPUT to run the extended campaign simulation.");
        Directory.CreateDirectory(folder);
        bool active = Environment.GetEnvironmentVariable("WIMPELTAL_MISSION_AI") == "1";
        int minutes = int.Parse(Environment.GetEnvironmentVariable("WIMPELTAL_MISSION_MINUTES") ?? "10");
        Assert.IsTrue(minutes > 0 && minutes % 10 == 0, "Choose a positive multiple of 10 minutes.");
        string selection = Environment.GetEnvironmentVariable("WIMPELTAL_MISSIONS");
        int[] numbers = string.IsNullOrWhiteSpace(selection)
            ? Enumerable.Range(1, (int)GameInfo.GetMissionCount()).ToArray()
            : selection.Split(',').Select(int.Parse).ToArray();
        var failures = new List<string>();
        var previous = Log.Error;
        try
        {
            foreach (int number in numbers)
            {
                var errors = new Errors();
                Log.Error = errors;
                try
                {
                    Run(number, active, minutes, folder, errors);
                    Assert.AreEqual(0, errors.Messages.Count, errors.Messages.FirstOrDefault());
                }
                catch (Exception ex)
                {
                    // WimpeltalException.ToString() only returns the short player message.
                    using var details = File.CreateText(Path.Combine(folder, $"{number}.error"));
                    for (Exception cause = ex; cause != null; cause = cause.InnerException)
                    {
                        details.WriteLine(cause);
                        foreach (var key in cause.Data.Keys)
                            details.WriteLine($"{key} = {cause.Data[key]}");
                        details.WriteLine(cause.StackTrace);
                    }
                    failures.Add($"{number}: {ex.Message}");
                }
            }
        }
        finally { Log.Error = previous; }
        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures));
    }

    // Terrain at game start. Ignore territory and temporary obstacles such as other settlers.
    static HashSet<uint> ReachableLand(Map map, uint start)
    {
        var reached = new HashSet<uint> { start };
        var queue = new Queue<uint>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out uint pos))
        {
            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                uint next = map.Move(pos, direction);
                if (!map.IsInWater(next) && Map.MapSpaceFromObject[(int)map.GetObject(next)] <= Map.Space.Semipassable &&
                    reached.Add(next))
                    queue.Enqueue(next);
            }
        }
        return reached;
    }

    static void Run(int number, bool active, int minutes, string folder, Errors errors)
    {
        var info = GameInfo.GetMission((uint)number - 1);
        var blue = info.GetPlayer(0);
        Assert.AreEqual(PlayerFace.You, blue.Face);
        if (active) blue.SetCharacter(PlayerFace.KingRolph);
        var game = info.Instantiate(null, null, new Random(info.RandomBase));
        try
        {
            var player = game.GetPlayer(0);
            var stats = AIStates.AIMatchStats.Enable(game);
            Assert.AreEqual(active, player.IsAI);
            var map = game.Map;
            var near = Enumerable.Range(0, 37).Select(i => map.PositionAddSpirally(0, (uint)i))
                .Where(p => game.CanBuildCastle(p, player)).ToArray();
            int sites = map.Geometry.Count(p => game.CanBuildCastle(p, player));
            int rocks = map.Geometry.Count(p => Map.IsRock(map.GetObject(p)));
            var minerals = map.Geometry.Where(p => map.GetResourceType(p) != Map.Minerals.None && map.GetResourceAmount(p) > 0)
                .GroupBy(map.GetResourceType).ToDictionary(g => g.Key.ToString(), g => g.Count());
            uint start = player.HasCastle ? player.CastlePosition :
                Environment.GetEnvironmentVariable("WIMPELTAL_MISSION_START") == "last" ? near.Last() : near.First();
            var reached = ReachableLand(map, map.MoveDownRight(start));
            if (!player.HasCastle) Assert.IsTrue(game.BuildCastle(start, player));
            for (int minute = 10; minute <= minutes; minute += 10)
            {
                for (int n = 0; game.GameTime < 60 * minute && game.WinningPlayer < 0 && n < 60000; n++)
                    game.Update();
                var players = HeadlessGame.GetPlayers(game).Select(p =>
                {
                    var who = game.GetPlayer(p.Index);
                    return new
                    {
                        p.Index, Face = p.Face.ToString(), p.HasCastle, p.CastleEstablished,
                        p.CompletedBuildings, p.IncompleteBuildings, p.LandArea, p.MilitaryScore, p.Serfs, p.Knights,
                        Distance = p.HasCastle ? map.Distance(start, who.CastlePosition) : -1,
                        Connected = p.HasCastle && reached.Contains(map.MoveDownRight(who.CastlePosition)),
                        goals = game.MissionGoals(p.Index),
                        monuments = game.GetPlayerBuildings(who).Where(b => b.IsMonument && !b.IsBurning)
                            .Select(b => new { type = b.BuildingType.ToString(), b.IsDone }).ToArray(),
                        who.EmergencyProgramActive,
                        Attacks = stats.For(p.Index).AttacksIssued,
                        stats.For(p.Index).Disputes, stats.For(p.Index).Counterattacks, stats.For(p.Index).QuickCounters,
                        AttackWarnings = who.PendingMessages(type => type == Notification.Type.UnderAttack),
                        Captures = stats.For(p.Index).Conquests,
                        Buildings = game.GetPlayerBuildings(who).Where(b => b.IsDone && !b.IsBurning)
                            .Select(b => b.BuildingType.ToString()).ToArray(),
                        Sites = game.GetPlayerBuildings(who).Where(b => b.BuildingType != Building.Type.None && !b.IsDone && !b.IsBurning)
                            .Select(b => b.BuildingType.ToString()).ToArray(),
                        Beer = Game.HistorySum(who, Resource.Type.Beer),
                        MilitaryBeer = game.GetPlayerBuildings(who).Sum(b => b.MilitaryBeerCount),
                        BoostedWorkers = game.GetPlayerSerfs(who).Count(s => s.TavernBonusSeconds > 0),
                        // Inventory totals alone hide stockpiles in blocked transport networks.
                        Logistics = new
                        {
                            Flags = game.GetPlayerFlags(who).Count(f => f.Index != 0),
                            Full = game.GetPlayerFlags(who).Count(f => !f.HasEmptySlot()),
                            Queued = game.GetPlayerFlags(who).Sum(f => f.ResourceCount),
                            BlockedDrops = game.GetPlayerSerfs(who).Count(s => s.SerfState == Serf.State.Transporting &&
                                s.WalkingWaitCounter < 0 && map.HasFlag(s.Position) && !game.GetFlagAtPosition(s.Position).HasEmptySlot()),
                            Crews = game.GetPlayerSerfs(who).Where(s => s.Index != 0).GroupBy(s => s.SerfState.ToString())
                                .ToDictionary(g => g.Key, g => g.Count()),
                            GrainReleased = who.CanSpareBrewingGrain(),
                            Resources = new[] { Resource.Type.Coal, Resource.Type.Flour, Resource.Type.Fish, Resource.Type.Meat,
                                Resource.Type.GoldOre, Resource.Type.IronOre, Resource.Type.Lumber, Resource.Type.Beer }
                                .ToDictionary(r => GameInfo.GoalKey(r), r => game.GetResourceAmountInInventories(who, r)),
                            Workshops = game.GetPlayerBuildings(who).Where(b => !b.IsBurning && !b.IsMilitary() &&
                                b.BuildingType != Building.Type.None && b.IsDone && !b.HasInventory()).Select(b => new
                                {
                                    b.Index, Type = b.BuildingType.ToString(), b.HasSerf, b.IsActive,
                                    Input = new[] { b.GetResourceCountInStock(0), b.GetResourceCountInStock(1) },
                                    OnWay = new[] { b.GetRequestedInStock(0), b.GetRequestedInStock(1) }
                                }).ToArray()
                        },
                        StoredBread = game.GetResourceAmountInInventories(who, Resource.Type.Bread),
                        StoredWheat = game.GetResourceAmountInInventories(who, Resource.Type.Wheat),
                        StoredStone = game.GetResourceAmountInInventories(who, Resource.Type.Stone),
                        StoredPlanks = game.GetResourceAmountInInventories(who, Resource.Type.Plank),
                        Planks = Game.HistorySum(who, Resource.Type.Plank),
                        Stones = Game.HistorySum(who, Resource.Type.Stone),
                        Swords = Game.HistorySum(who, Resource.Type.Sword)
                    };
                }).ToArray();
                var sample = new
                {
                    number, active, game.GameTime, game.WinningPlayer, goals = game.MissionGoals(), seed = info.RandomBase.ToString(),
                    info.MapSize, blue.Supplies, skill = info.GetPlayer(1).Intelligence,
                    start, sites, near = near.Length, rocks, minerals, reachable = reached.Count, players, errors = errors.Messages
                };
                File.WriteAllText(Path.Combine(folder, $"{number}-{minute}.json"), JsonSerializer.Serialize(sample));
                if (game.WinningPlayer >= 0) break;
                Assert.AreEqual((uint)(minute * 60), game.GameTime);
                if (minute == 10)
                {
                    if (blue.HasCastle)
                        Assert.AreEqual(map.Position((uint)blue.CastlePosition.Column, (uint)blue.CastlePosition.Row), start);
                    else Assert.IsTrue(near.Length >= 4);
                    Assert.IsTrue(rocks > 0 && minerals.Count == 4);
                    Assert.AreEqual(info.PlayerCount, (uint)players.Length);
                    foreach (var p in players)
                    {
                        Assert.IsTrue(p.HasCastle && p.LandArea > 0, p.Face);
                        Assert.IsTrue(p.Connected, $"No initial land route to {p.Face}");
                        Assert.AreEqual(p.Index, game.GetFlagForBuildingAtPosition(game.GetPlayer(p.Index).CastlePosition).Player);
                        if (active || p.Index > 0) Assert.IsTrue(p.CompletedBuildings > 0, p.Face);
                    }
                }
            }
            if (Environment.GetEnvironmentVariable("WIMPELTAL_MISSION_REQUIRE_GOALS") == "1")
            {
                Assert.IsTrue(game.WinningPlayer >= 0, $"No winner after {minutes} minutes");
                var goals = game.MissionGoals((uint)game.WinningPlayer);
                Assert.IsTrue(goals.Any() && goals.All(goal => goal.Current >= goal.Target),
                    "Conquest alone does not verify the supply chain.");
            }
        }
        finally { game.Close(); }
    }
}
