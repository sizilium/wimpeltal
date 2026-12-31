using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using Wimpeltal;
using Wimpeltal.AIStates;

namespace Wimpeltal.Headless;

internal static class Program
{
    internal const string DefaultSeed = "8667715887436237";
    internal const uint SmokeSeconds = 600;
    const uint MatchSeconds = 14_400;

    static int Main(string[] args)
    {
        if (args.Length == 0 || args is ["--help"] or ["-h"])
        {
            PrintUsage(Console.Out);
            return 0;
        }

        using var cancelled = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancelled.Cancel();
        };
        Log.MaxSize = null;
        Log.SetStream(Console.OpenStandardError());
        var errors = new ErrorCounter();
        Log.Error = errors;
        Log.SetLevel(Log.Level.Warn);

        try
        {
            if (args is ["export-music", var dataPath, var outputPath])
            {
                using var module = new Wimpeltal.Data.GameAssetSource(dataPath).GetMusic(0)
                    ?? throw new InvalidDataException("The original Amiga music module could not be decoded.");
                File.WriteAllBytes(outputPath, module.Unfix());
                return 0;
            }
            if (args is ["online-replay"])
            {
                OnlineReplay.Run(Console.OpenStandardInput(), cancelled.Token);
                return errors.Count == 0 ? 0 : 1;
            }
            var options = Parse(args);
            var result = Run(options, errors, cancelled.Token);
            if (options.Json)
                Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
            else
                PrintResult(result);

            if (result.Outcome == Outcome.Cancelled)
                return 130;
            return result.SmokePassed == false || result.EngineErrors != 0 ? 1 : 0;
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            PrintUsage(Console.Error);
            return 2;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    static MatchResult Run(Options options, ErrorCounter errors, CancellationToken cancelled)
    {
        var watch = Stopwatch.StartNew();
        var online = options.Online ? OnlineMatch.CreateHeadless(options.Seed, options.MapSize, options.Roster) : null;
        var game = online != null ? online.Game : options.SavePath != null
            ? HeadlessGame.Load(options.SavePath)
            : options.Roster == null
                ? HeadlessGame.Create(options.Seed, options.MapSize, options.PlayerCount)
                : HeadlessGame.Create(options.Seed, options.MapSize, options.Roster);

        try
        {
            // Measurement only: the counters read the game and are never saved.
            var stats = AIMatchStats.Enable(game);
            var samples = new List<MatchSample>();
            long allocationStart = GC.GetTotalAllocatedBytes(precise: true);
            long updateStart = Stopwatch.GetTimestamp();
            uint startSeconds = game.GameTime;
            ulong nextSample = (ulong)startSeconds + options.SampleSeconds;
            while ((options.Seconds == null || unchecked(game.GameTime - startSeconds) < options.Seconds.Value) &&
                game.WinningPlayer < 0 && !cancelled.IsCancellationRequested)
            {
                if (online != null) online.Advance(1);
                else game.Update();
                stats.Observe(game);
                if (game.IsPaused)
                    throw new InvalidOperationException("The headless game paused before reaching its result.");
                if (options.SampleSeconds != 0 && game.GameTime >= nextSample)
                {
                    samples.Add(new MatchSample(game.GameTime, HeadlessGame.GetPlayers(game), stats.Snapshot(game), online?.Checksum()));
                    nextSample += options.SampleSeconds;
                }
            }

            double updateSeconds = Stopwatch.GetElapsedTime(updateStart).TotalSeconds;
            long updateBytes = GC.GetTotalAllocatedBytes(precise: true) - allocationStart;
            var players = HeadlessGame.GetPlayers(game);
            Outcome outcome = game.WinningPlayer >= 0 ? Outcome.Victory :
                cancelled.IsCancellationRequested ? Outcome.Cancelled : Outcome.TimeLimit;
            bool? smokePassed = options.Smoke
                ? errors.Count == 0 && players.All(player => player.CastleEstablished && player.Serfs > 0 &&
                    player.CompletedBuildings > 0 && player.LandArea > 0)
                : null;
            if (options.SaveTo != null && errors.Count == 0 && outcome != Outcome.Cancelled)
            {
                // Never overwrite an existing fixture or a player's save.
                using var snapshot = new MemoryStream();
                GameSave.Write(snapshot, game);
                using var file = new FileStream(options.SaveTo, FileMode.CreateNew, FileAccess.Write);
                snapshot.Position = 0;
                snapshot.CopyTo(file);
            }
            return new MatchResult(options.Seed, options.SavePath, game.MapSize, options.Seconds, startSeconds, game.GameTime, game.ConstTick,
                watch.Elapsed.TotalSeconds, updateSeconds, updateBytes, outcome, game.WinningPlayer < 0 ? null : game.WinningPlayer,
                smokePassed, errors.Count, options.Roster, players, samples, stats.Snapshot(game), online?.Checksum());
        }
        finally
        {
            game.Close();
        }
    }

    static Options Parse(string[] args)
    {
        if (args[0] is not ("smoke" or "match"))
            throw new ArgumentException("Choose smoke or match.");

        bool smoke = args[0] == "smoke";
        bool json = false;
        bool online = false;
        string seed = null;
        string savePath = null, saveTo = null;
        bool mapSizeSpecified = false;
        uint seconds = smoke ? SmokeSeconds : MatchSeconds;
        bool secondsSpecified = false;
        bool untilVictory = false;
        uint mapSize = 3;
        uint sampleSeconds = 0;
        int count = 2;
        bool countSpecified = false;
        string[] rosterNames = null;

        for (int index = 1; index < args.Length; index++)
        {
            string option = args[index];
            if (option == "--online")
            {
                online = true;
                continue;
            }
            if (option == "--json")
            {
                json = true;
                continue;
            }

            if (option == "--until-victory")
            {
                untilVictory = true;
                continue;
            }

            if (++index == args.Length)
                throw new ArgumentException($"Missing value for {option}.");
            string value = args[index];

            switch (option)
            {
                case "--seed": seed = value; break;
                case "--save-to": saveTo = value; break;
                case "--load": savePath = value; break;
                case "--seconds":
                    seconds = ParseNumber(option, value, 1, 86_400);
                    secondsSpecified = true;
                    break;
                case "--map-size": mapSize = ParseNumber(option, value, 3, Game.MaxMapSize); mapSizeSpecified = true; break;
                case "--players":
                    count = (int)ParseNumber(option, value, 2, Game.MAX_PLAYER_COUNT);
                    countSpecified = true;
                    break;
                case "--roster": rosterNames = value.Split(',', StringSplitOptions.TrimEntries); break;
                case "--sample-seconds": sampleSeconds = ParseNumber(option, value, 1, 86_400); break;
                default: throw new ArgumentException($"Unknown option {option}.");
            }
        }

        if (untilVictory && (smoke || secondsSpecified))
            throw new ArgumentException("--until-victory is for match and replaces --seconds.");

        if (savePath != null && (smoke || seed != null || mapSizeSpecified || countSpecified || rosterNames != null))
            throw new ArgumentException("--load is for match and replaces --seed, --map-size, --players and --roster.");

        PlayerInfo[] roster = null;
        if (rosterNames != null)
        {
            if (countSpecified || rosterNames.Length < 2 || rosterNames.Length > Game.MAX_PLAYER_COUNT)
                throw new ArgumentException($"--roster needs 2 to {Game.MAX_PLAYER_COUNT} AI names and replaces --players.");

            roster = rosterNames.Select(ParsePlayer).ToArray();
        }

        if (online)
        {
            if (smoke || savePath != null || saveTo != null || untilVictory)
                throw new ArgumentException("--online requires a bounded match without saves.");
            string[] defaultAI = ["Frollin:30:20", "Kallina:30:20", "KingRolph:30:20", "CountAldaba:30:20"];
            if (count > 4) throw new ArgumentException("--online supports up to four AIs.");
            roster ??= defaultAI.Take(count).Select(ParsePlayer).ToArray();
        }
        return new Options(smoke, json, savePath == null ? seed ?? DefaultSeed : null, savePath,
            untilVictory ? null : seconds, mapSize, count, roster, sampleSeconds, saveTo, online);
    }

    static PlayerInfo ParsePlayer(string value, int slot)
    {
        string[] fields = value.Split(':', StringSplitOptions.TrimEntries);
        string name = fields[0];
        if (fields.Length is not (1 or 3))
            throw new ArgumentException("Use NAME or NAME:INTELLIGENCE:SUPPLIES for each AI.");
        if (!Enum.TryParse(name, ignoreCase: true, out PlayerFace face) ||
            face is < PlayerFace.LadyAmalie or > PlayerFace.Sollok ||
            !string.Equals(face.ToString(), name, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Unknown AI name '{name}'.");

        return fields.Length == 1
            ? PlayerInfo.Create((uint)slot, face, 40, 40)
            : PlayerInfo.Create((uint)slot, face, ParseNumber("Intelligence", fields[1], 0, 40),
                ParseNumber("Supplies", fields[2], 0, 40));
    }

    static uint ParseNumber(string option, string value, uint min, uint max)
    {
        if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) || number < min || number > max)
            throw new ArgumentException($"{option} requires an integer from {min} to {max}.");
        return number;
    }

    static void PrintUsage(System.IO.TextWriter output)
    {
        output.WriteLine($"Wimpeltal.Headless smoke|match [--seed {DefaultSeed}] [--seconds N | --until-victory] [--map-size 3..{Game.MaxMapSize}]");
        output.WriteLine($"  [--players 2..{Game.MAX_PLAYER_COUNT} | --roster LadyAmalie,KumpyOnefinger] [--sample-seconds N] [--json]");
        output.WriteLine("  Roster entries accept NAME:INTELLIGENCE:SUPPLIES (each setting 0..40).");
        output.WriteLine("  match --online simulates 2–4 AIs with online victory rules on map 3–5. No saves.");
        output.WriteLine("Wimpeltal.Headless online-replay < timeline.json   (see Wimpeltal.Test/online_replay.py)");
        output.WriteLine("Wimpeltal.Headless match --load PATH [--seconds N | --until-victory] [--sample-seconds N] [--json]");
        output.WriteLine("smoke checks early AI development. match runs until a castle victory or its time limit.");
        output.WriteLine("  --save-to PATH writes the final position to a new file for reproducible benchmarks.");
        output.WriteLine("With --load, --seconds counts from the saved game time.");
        output.WriteLine("Wimpeltal.Headless export-music DATA_DIRECTORY OUTPUT_MOD");
    }

    static void PrintResult(MatchResult result)
    {
        string winner = result.Winner.HasValue ? $", winner #{result.Winner}" : "";
        string source = result.SavePath == null ? $"seed {result.Seed}" :
            $"save {result.SavePath}, started at {result.StartGameSeconds}s";
        Console.WriteLine(FormattableString.Invariant(
            $"{result.Outcome}{winner}, {source}, {result.GameSeconds} game seconds in {result.WallSeconds:F2} wall seconds."));
        foreach (var sample in result.Samples)
        {
            var metrics = sample.Players.Select(player =>
                $"#{player.Index} buildings={player.CompletedBuildings}, land={player.LandArea}, military={player.MilitaryScore}");
            Console.WriteLine($"{sample.GameSeconds}s: {string.Join(" | ", metrics)}");
        }
        foreach (var player in result.Players)
        {
            Console.WriteLine($"#{player.Index} {player.Face}: castle {player.HasCastle}, " +
                $"{player.CompletedBuildings} completed, {player.IncompleteBuildings} under construction, " +
                $"{player.LandArea} territory, {player.Serfs} serfs, {player.Knights} knights, {player.MilitaryScore} military.");
        }
        if (result.EngineErrors != 0)
            Console.WriteLine($"Engine errors: {result.EngineErrors}. See stderr.");
        if (result.SmokePassed.HasValue)
            Console.WriteLine(result.SmokePassed.Value ? "Smoke checks passed." : "Smoke checks failed.");
    }

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    sealed class ErrorCounter() : Log.Logger(Log.Level.Error, "Error")
    {
        int count;
        public int Count => Volatile.Read(ref count);

        public override void Write(ErrorSystemType subsystem, string message)
        {
            Interlocked.Increment(ref count);
            base.Write(subsystem, message);
        }
    }

    enum Outcome { Victory, TimeLimit, Cancelled }

    sealed record Options(bool Smoke, bool Json, string Seed, string SavePath, uint? Seconds, uint MapSize, int PlayerCount,
        PlayerInfo[] Roster, uint SampleSeconds, string SaveTo, bool Online);
    sealed record MatchSample(uint GameSeconds, IReadOnlyList<HeadlessPlayerSnapshot> Players, object AIStats, string Hash);
    sealed record MatchResult(string Seed, string SavePath, uint MapSize, uint? TimeLimitSeconds,
        uint StartGameSeconds, uint GameSeconds, uint Updates,
        double WallSeconds, double UpdateSeconds, long UpdateBytes, Outcome Outcome, int? Winner, bool? SmokePassed, int EngineErrors,
        IReadOnlyList<PlayerInfo> ConfiguredRoster, IReadOnlyList<HeadlessPlayerSnapshot> Players, IReadOnlyList<MatchSample> Samples,
        object AIStats, string Hash);
}
