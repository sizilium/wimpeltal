using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Wimpeltal.UI;
using Works = Wimpeltal.Building.Type;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

// Opt in with an absolute WIMPELTAL_ADVISOR_PLAYTHROUGHS output folder.
// WIMPELTAL_ADVISOR_LONG=1 runs only Follow and Scarce (90 minutes each).
// Uses Node and the source tree. No browser, saves, local profile or audio.
[TestClass]
public sealed class AdvisorPlaythroughTests
{
    // Exercise the real check(), present(), acted() and cooldowns. Simulate a
    // returning player with the advisor on, no dialogs and no input blocking
    // the next check. A simulated action may finish the guide after 5 seconds.
    // Skip only timer ticks on which check() would return before invoking .NET.
    const string Driver = """
        const fs = require('node:fs'), readline = require('node:readline');
        const source = fs.readFileSync(process.argv[1],'utf8')
            .replace(/^(?:import |export [{]).*$/gm,'').replaceAll('export function ', 'function ')
            .replace('import("./advisor-panel.js")','Promise.resolve({createAdvisor:()=>mock})');
        const history = new Map(), adviceAvailable = k => (history.get(k) ?? 0) < 3;
        const offerAdvice = (k, show) => {
            if (!adviceAvailable(k) || !show()) return false;
            history.set(k, (history.get(k) ?? 0) + 1);
            return true;
        };
        const profileSettings = () => ({advisor:true}), profileKey = x => x, labels = {de:[]};
        const document = {documentElement:{lang:'de'},querySelector:()=>null};
        const window = {addEventListener(){}}, localStorage = {getItem:()=>null,setItem(){}};
        const setInterval = ()=>1, clearInterval = ()=>{}, fetch = async()=>({json:()=>({})});
        let time=0, shown, row, evaluated, markerOnly;
        Date.now = () => 1e9 + time;
        const mock = {active:()=>false, close(){}, lang:'de', show(h){
            shown=h.key;markerOnly=!!h.markerOnly;return true;
        }};
        const invoke = key => {
            if(key==='AdvisorSites') return row.stamp;
            if(key==='AdvisorHints'){evaluated=true;return row.hints}
            if(key==='AdvisorListening' || key==='PointAdvice') return true;
            throw Error(key);
        };
        eval(source + `
            environment={invoke,sound:()=>false}; founded=introduced=true; configure();
            (async()=>{
                for await(const line of readline.createInterface({input:process.stdin})){
                    row=JSON.parse(line);time=row.time;shown=null;evaluated=false;markerOnly=false;
                    if(row.acted) acted();
                    if(row.poll){check();await loading;}
                    const due=Math.ceil((Math.min(probeAt,next)-1e9)/350)*350;
                    console.log(JSON.stringify({due,shown,evaluated,markerOnly}));
                }
            })();
        `);
        """;

    static Process StartClock([CallerFilePath] string source = "")
    {
        var info = new ProcessStartInfo("node")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
        };
        info.ArgumentList.Add("-e");
        info.ArgumentList.Add(Driver);
        info.ArgumentList.Add(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source), "../../Wimpeltal.Web/wwwroot/advisor.js")));
        return Process.Start(info);
    }

    enum Style { Wait, NoRoad, Houses, Bakeries, Follow, Fast, Scarce, Connected, Independent }

    [TestMethod]
    public void AdvisorPlaythroughs()
    {
        string folder = Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_PLAYTHROUGHS");
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        string[] seeds = ["8667715887436237", "2831713285431227", "1463527186735241", "7183754624181627"];
        string selected = Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_SEED");
        if (!string.IsNullOrEmpty(selected)) seeds = [selected];
        bool longRun = Environment.GetEnvironmentVariable("WIMPELTAL_ADVISOR_LONG") == "1";
        foreach (var seed in seeds)
            foreach (var style in longRun ? new[] { Style.Follow, Style.Scarce } : Enum.GetValues<Style>())
                Play(seed, style, folder, longRun);
    }

    static Works BuildingType(string key) => key switch
    {
        "moveFishery" => Works.Fisher, "pigsNeedFarm" => Works.Farm, "arena" => Works.TrainingArena,
        "expand" => Works.Hut, _ => Enum.TryParse<Works>(key, true, out var type) ? type : Works.None
    };

    static void Play(string seed, Style style, string folder, bool longRun)
    {
        using var clock = StartClock();
        using var log = new StreamWriter(Path.Combine(folder, $"{seed}-{style}.tsv")) { AutoFlush = true };
        log.WriteLine("ms\tgameSeconds\tprobe\tshown\taction\tgaps\tboards\tstone\tcandidates\tbuildings" +
            "\tlogs\twheat\tpigs\tflour\tcastleDistance\tcoal\tironOre\tgoldOre\tfish\tbread\tmeat\tsigns\texpansion\tmarkerOnly");
        uint supplies = style switch { Style.Scarce => 0, Style.Connected => 20, _ => 40 };
        var game = HeadlessGame.Create(seed, style == Style.Connected ? 4u : 3u,
            [new PlayerInfo(PlayerFace.KingRolph, PlayerInfo.PlayerColors[0], 40, supplies),
             new PlayerInfo(PlayerFace.HomenDoublehorn, PlayerInfo.PlayerColors[1], 40, supplies)]);
        try
        {
            var player = game.GetPlayer(0);
            var map = game.Map;
            var speed = style is Style.Fast or Style.Independent ? 8u : 2u;
            game.SetSpeed(speed);
            for (int n = 0; n < 30000 && !player.HasCastle; ++n) game.Update();
            Assert.IsTrue(player.HasCastle, seed);
            var castle = game.StandingCastle(player);
            if (style != Style.Independent)
            {
                player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                player.AI = null;
            }
            string Pos(uint tile) => tile >= map.TileCount ? "-" : $"{map.PositionColumn(tile)},{map.PositionRow(tile)}";
            string Describe(AdvisorHint h) => $"{h.Key}:{h.Priority}@{Pos(h.Position)}" +
                (h.End < map.TileCount ? ">" + Pos(h.End) : "") +
                (h.Resource < map.TileCount ? $"+{h.ResourceType}@{Pos(h.Resource)}" : "") +
                (h.Subject != 0 ? $"#{h.Subject}" : "");
            var duration = longRun ? 5_400_000 : style switch
            {
                Style.Independent or Style.Follow or Style.Scarce or Style.Connected => 1_800_000,
                Style.Fast => 1_200_000, _ => 660_000
            };
            int now = 0, due = 0, sample = 0, taskAt = int.MaxValue, orders = 0, adviceCount = 0;
            AdvisorHint pending = default;
            uint mountain = Global.INVALID_MAPPOS;
            while (now <= duration && game.WinningPlayer < 0 && player.HasCastle)
            {
                int time = Math.Min(Math.Min(due, sample), taskAt);
                if (time > duration) break;
                while (now < time && game.WinningPlayer < 0 && player.HasCastle)
                {
                    game.Update();
                    now += Global.TICK_LENGTH;
                }
                if (game.WinningPlayer >= 0 || !player.HasCastle) break;
                if (time == sample) sample += 15000;
                var face = player.Face;
                var priority = player.AttackPriority;
                // Pause AI decisions only for this read. Restore the face and the
                // attack order reset by InitView before advancing the engine.
                if (style == Style.Independent) player.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
                string action = "";
                bool acted = false;
                if (time == taskAt)
                {
                    taskAt = int.MaxValue;
                    var current = SettlementAdvisor.Evaluate(game, player);
                    bool stillOffered = current.Any(h => h.Key == pending.Key && h.Subject == pending.Subject &&
                        h.Zone == pending.Zone && h.End == pending.End && (h.Subject != 0 || h.Position == pending.Position));
                    var typeAtClick = BuildingType(pending.Key);
                    // Someone who already saw the marker can still build on the
                    // indicated plot even when VisitAdvice now favours another.
                    bool stillLegal = typeAtClick != Works.None && game.CanBuildBuilding(pending.Position, typeAtClick, player) ||
                        pending.Key == "road" && pending.End < map.TileCount &&
                        game.GetFlagAtPosition(pending.Position) is { LandPaths: 0 } &&
                        game.GetFlagAtPosition(pending.End) is { } end && (end.HasInventory() || end.LandPaths != 0) &&
                        RoadTo(game, player, pending.Position, pending.End) != null;
                    if (!stillOffered && !stillLegal)
                        action = (typeAtClick == Works.None ? "changed:" : "invalid:") + Describe(pending);
                    else
                    {
                        bool taken = Follow(game, player, pending);
                        action = (!taken ? "skip:" : stillOffered ? "ok:" : "legal:") + Describe(pending);
                        acted = taken && pending.Subject == 0 && pending.Key is not ("geologist" or "shortcut" or "rotate");
                        if (taken && pending.Key == "expand" && pending.ResourceType == Works.StoneMine)
                            mountain = pending.Resource;
                        if (style == Style.Connected && taken && BuildingType(pending.Key) != Works.None)
                        {
                            uint gate = map.MoveDownRight(pending.Position);
                            var route = ClosestRoad(game, player, gate);
                            if (game.GetFlagAtPosition(gate).LandPaths == 0 && route != null && game.BuildRoad(route, player))
                                action += $"+road@{Pos(gate)}>{Pos(route.EndPosition)}";
                        }
                    }
                }
                if (castle.IsDone && time >= 15000 + orders * 15000 &&
                    (style is Style.Houses or Style.Bakeries && orders < 3 || style == Style.NoRoad && orders == 0))
                {
                    var type = style switch { Style.Houses => Works.Residence, Style.Bakeries => Works.Baker, _ => Works.Lumberjack };
                    var tile = map.Geometry.Where(p => game.CanBuildBuilding(p, type, player))
                        .OrderBy(p => map.Distance(castle.Position, p)).FirstOrDefault(Global.INVALID_MAPPOS);
                    if (tile != Global.INVALID_MAPPOS && game.BuildBuilding(tile, type, player))
                        action = $"placed:{type}@{Pos(tile)}";
                    orders++;
                }

                var buildings = game.GetPlayerBuildings(player).Where(b => !b.IsBurning).ToArray();
                int stamp = 0;
                foreach (var b in buildings.Where(b => !b.IsDone)) stamp = unchecked(stamp * 31 + (int)b.Position + 1);
                buildings = buildings.Where(b => b.BuildingType != Works.None).ToArray();
                var candidates = SettlementAdvisor.Evaluate(game, player);
                foreach (var h in candidates)
                {
                    Assert.IsTrue(h.Position < map.TileCount, Describe(h));
                    var type = BuildingType(h.Key);
                    if (type != Works.None) Assert.IsTrue(game.CanBuildBuilding(h.Position, type, player), Describe(h));
                    if (h.Key == "road" && h.End < map.TileCount) Assert.IsNotNull(RoadTo(game, player, h.Position, h.End), Describe(h));
                }
                string shown = "", distance = "";
                bool evaluated = false, markerOnly = false;
                if (time == due || acted)
                {
                    var hints = candidates.Select(h => $"{h.Key},{h.Position},{h.Priority},{h.Zone},{h.Subject},{(int)h.End},{(int)h.Resource},{h.ResourceType}");
                    clock.StandardInput.WriteLine(JsonSerializer.Serialize(new { time, stamp, hints, acted, poll = time == due }));
                    using var answer = JsonDocument.Parse(clock.StandardOutput.ReadLine());
                    var reply = answer.RootElement;
                    due = reply.GetProperty("due").GetInt32();
                    Assert.IsGreaterThan(time, due);
                    evaluated = reply.GetProperty("evaluated").GetBoolean();
                    markerOnly = reply.GetProperty("markerOnly").GetBoolean();
                    shown = reply.GetProperty("shown").GetString() ?? "";
                    if (shown != "" && !shown.StartsWith("story"))
                    {
                        var hint = candidates.Single(h => h.Key == shown);
                        distance = map.Distance(castle.Position, hint.Position).ToString();
                        adviceCount++;
                        if (style is Style.Follow or Style.Fast or Style.Scarce or Style.Connected)
                        {
                            pending = hint;
                            taskAt = time + 5000;
                        }
                    }
                }
                // Diagnostic opportunities only. Missing raw materials, occupied
                // ground or pending building work can legitimately prevent advice.
                string gaps = "";
                if (castle.IsDone)
                {
                    if (!buildings.Any(b => b.BuildingType == Works.Lumberjack) &&
                        !candidates.Any(h => h.Key == "lumberjack" || h.ResourceType == Works.Lumberjack)) gaps += "wood ";
                    if (buildings.Any(b => b.BuildingType == Works.Lumberjack && b.IsDone) &&
                        !buildings.Any(b => b.BuildingType == Works.Sawmill) &&
                        !candidates.Any(h => h.Key is "sawmill" or "clearRoadSawmill" or "clearHouseSawmill" ||
                            h.ResourceType == Works.Sawmill)) gaps += "mill ";
                    if (buildings.Any(b => !b.IsDone && (int)game.GetFlag(b.FlagIndex).Paths() == 0) &&
                        !candidates.Any(h => h.Key is "road" or "dryFishery" or "moveFishery" ||
                            h.Key.StartsWith("early") || h.Key.StartsWith("cancel"))) gaps += "road ";
                    if (candidates.Count == 0 && buildings.All(b => b.IsDone) && buildings.Length < 9)
                        gaps += "quiet ";
                }
                var stock = castle.Inventory;
                string signs = "", expansion = "";
                if (mountain < map.TileCount && time % 15000 == 0)
                    expansion = $"{Pos(mountain)}:{(map.HasOwner(mountain) ? map.GetOwner(mountain) : -1L)}:" +
                        $"{map.GetObject(mountain)}:{game.OrderSurvey(player, mountain, false, out _, previewReservations: [])}:" +
                        $"{game.CanBuildBuilding(mountain, Works.CoalMine, player)}";
                if (time % 60000 == 0 || shown == "geologist" || shown.EndsWith("Mine"))
                    signs = string.Join(" ", map.Geometry.Where(p => map.GetOwner(p) == player.Index &&
                        map.GetObject(p) is >= Map.Object.SignLargeGold and <= Map.Object.SignEmpty)
                        .Select(p => $"{map.GetObject(p)}@{Pos(p)}"));
                log.WriteLine($"{time}\t{game.GameTime}\t{evaluated}\t{shown}\t{action}\t{gaps.Trim()}\t" +
                    $"{stock?.GetCountOf(Good.Plank)}\t{stock?.GetCountOf(Good.Stone)}\t" +
                    string.Join(" ", candidates.Select(Describe)) + "\t" +
                    string.Join(" ", buildings.Select(b => $"{b.BuildingType}@{Pos(b.Position)}{(b.IsDone ? "" : "*")}")) +
                    $"\t{stock?.GetCountOf(Good.Lumber)}\t{stock?.GetCountOf(Good.Wheat)}\t{stock?.GetCountOf(Good.Pig)}\t{stock?.GetCountOf(Good.Flour)}\t{distance}" +
                    $"\t{stock?.GetCountOf(Good.Coal)}\t{stock?.GetCountOf(Good.IronOre)}\t{stock?.GetCountOf(Good.GoldOre)}" +
                    $"\t{stock?.GetCountOf(Good.Fish)}\t{stock?.GetCountOf(Good.Bread)}\t{stock?.GetCountOf(Good.Meat)}\t{signs}\t{expansion}\t{markerOnly}");
                if (style == Style.Independent)
                {
                    player.InitView(PlayerInfo.PlayerColors[0], face);
                    player.AttackPriority = priority;
                }
                if (time == duration) break;
            }
            Console.WriteLine($"{seed} {style} {now}ms {game.GameTime}s {adviceCount} tips");
            File.WriteAllText(Path.Combine(folder, $"{seed}-{style}.txt"),
                $"seed={seed} style={style} speed={speed} supplies={supplies} elapsedMs={now} gameSeconds={game.GameTime} " +
                $"tips={adviceCount} winner={game.WinningPlayer} castle={player.HasCastle} land={player.LandArea}");
            if (style is Style.Follow or Style.Fast or Style.Wait)
                Assert.IsGreaterThan(0, adviceCount, $"{seed} {style}");
        }
        finally
        {
            clock.StandardInput.Close();
            if (!clock.WaitForExit(3000)) clock.Kill();
            game.Close();
        }
    }

    internal static Road RoadTo(Game game, Player player, uint start, uint end)
    {
        var trace = new Road();
        trace.Start(start);
        var road = Viewport.FindRoadRoute(player, trace, end);
        uint destination = 0;
        bool water = false;
        return road is { Valid: true, Length: > 0 } && game.CanBuildRoad(road, player, ref destination, ref water) == 1 &&
            !water && end == destination ? road : null;
    }

    static Road ClosestRoad(Game game, Player player, uint start) =>
        game.GetPlayerFlags(player).Where(f => f.Position != start && (f.LandPaths != 0 || f.HasInventory()))
            .OrderBy(f => game.Map.Distance(start, f.Position))
            .Select(f => RoadTo(game, player, start, f.Position)).FirstOrDefault(r => r != null);

    static bool Follow(Game game, Player player, AdvisorHint h)
    {
        var type = BuildingType(h.Key);
        if (type != Works.None) return game.BuildBuilding(h.Position, type, player);
        if (h.Key is "promote" or "promoteCastle")
        {
            var carrier = game.GetSerf(h.Subject);
            return carrier?.FindTrainingResidence() is { } home && carrier.TryQueueCarrierPromotion(player, home);
        }
        if (h.Key is "pauseMine" or "megaJam" or "resumeMine")
            return game.GetBuildingAtPosition(h.Position).SetMinePaused(h.Key != "resumeMine");
        if (h.Key == "rotate") return player.SwapKnights((uint)h.Zone);
        if (h.Key == "geologist")
            return game.OrderSurvey(player, h.Position, true, out _, spread: true) == Game.SurveyResult.Sent;
        if (h.Key == "prioritize") return game.GetBuildingAtPosition(h.Position).SetConstructionPriority(true);
        if (h.Key is not ("road" or "shortcut")) return false;
        var road = h.End < game.Map.TileCount ? RoadTo(game, player, h.Position, h.End) : ClosestRoad(game, player, h.Position);
        return road != null && game.BuildRoad(road, player);
    }
}
