using Microsoft.JSInterop;
using System.IO.Compression;
using System.Text.Json;

namespace Wimpeltal.Web;

public static partial class BrowserGame
{
    static OnlineMatch Match => GameManager.Instance.GetCurrentGame()?.Online;

    [JSInvokable] public static bool MultiplayerStart(int seat, string seed) =>
        MultiplayerStartConfigured(seat, seed, 2, 0, 3);

    [JSInvokable]
    public static bool MultiplayerStartConfigured(int seat, string seed, int humans, int ai, int mapSize) =>
        view?.StartOnline(seat, seed, humans, ai, mapSize) == true;

    [JSInvokable]
    public static bool MultiplayerStartPlayers(int seat, string seed, int humans, int ai, int mapSize,
        int[] supplies, int[] skills, int ruleset) =>
        supplies != null && skills != null &&
        view?.StartOnline(seat, seed, humans, ai, mapSize, supplies, skills, ruleset) == true;

    [JSInvokable]
    public static bool MultiplayerStartRules(int seat, string seed, int humans, int ai, int mapSize,
        int[] supplies, int[] skills, int ruleset, bool coop, int rivers, int victory,
        bool tribock, int[] characters, int[] faces, int island) =>
        ruleset >= 59 && supplies != null && skills != null && characters != null && faces != null &&
        view?.StartOnline(seat,seed,humans,ai,mapSize,supplies,skills,ruleset,coop,
            rivers,victory,tribock,characters,faces,island) == true;

    [JSInvokable]
    public static bool MultiplayerStartCoop(int seat, string seed, int humans, int ai, int mapSize,
        int[] supplies, int[] skills, int ruleset) =>
        supplies != null && skills != null &&
        view?.StartOnline(seat, seed, humans, ai, mapSize, supplies, skills, ruleset, coop: true) == true;

    [JSInvokable]
    public static void MultiplayerReplayUntil(int tick)
    {
        if (Match is { } match) match.ReplayUntil = tick;
    }

    /// <summary>A long replay is over: show the own castle instead of the start site.</summary>
    [JSInvokable] public static void MultiplayerLoaded() => view?.ShowOwnCastle();

    /// <summary>World and chronicle of the current tick, compressed. Null: not available.</summary>
    [JSInvokable]
    public static byte[] MultiplayerWorld()
    {
        if (Match is not { } match) return null;
        try
        {
            using var packed = new MemoryStream();
            using (var zip = new BinaryWriter(new GZipStream(packed, CompressionLevel.Fastest)))
            {
                foreach (var part in new[] { MatchSnapshot.Write(match), view.WriteHistory() })
                {
                    zip.Write(part.Length);
                    zip.Write(part);
                }
            }
            return packed.ToArray();
        }
        catch (NotSupportedException e)
        {
            Log.Warn.Write(ErrorSystemType.Savegame, "No match snapshot: " + e.Message);
            return null;
        }
    }

    /// <summary>The next shared match starts from this world if it is sound, otherwise at tick 0.</summary>
    [JSInvokable]
    public static void MultiplayerStageWorld(byte[] packed, int tick, string hash) =>
        view?.StageWorld(packed, tick, hash);

    [JSInvokable] public static int MultiplayerTick() => Match?.Tick ?? -1;

    [JSInvokable] public static void MultiplayerStop() => view?.StopOnline();

    [JSInvokable]
    public static string[] MultiplayerDrain()
    {
        if (Match is not { } match) return [];
        match.QueueLegacyTraining();
        match.QueueCurrentRules();
        if (match.Pending.Count == 0) return [];
        var result = match.Pending.Select(a => "[" + string.Join(",", a) + "]").ToArray();
        match.Pending.Clear();
        return result;
    }

    static uint[] ParseOrder(string text)
    {
        if (text is not { Length: >= 5 and <= 6144 }) return null;
        using var doc = JsonDocument.Parse(text);
        var array = doc.RootElement;
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() is < 2 or > 512) return null;
        var result = new uint[array.GetArrayLength()];
        int i = 0;
        foreach (var part in array.EnumerateArray())
            if (part.ValueKind != JsonValueKind.Number || !part.TryGetUInt32(out result[i++])) return null;
        return result;
    }

    [JSInvokable]
    public static bool MultiplayerStep(int seat, string command)
    {
        if (Match is not { } match) return false;
        if (seat == -1)
        {
            if (!int.TryParse(command, out int count) || count is < 0 or > 5000) return false;
            match.Advance(count);
            return true;
        }
        try
        {
            if (!match.IsHumanSeat(seat) || ParseOrder(command) is not { } order) return false;
            if (match.Apply(seat, order)) view.OnlineChanged(seat, order[0]);
            return true;
        }
        catch (JsonException) { return false; }
    }

    // Most live frames advance only the clock. Keep absolute tick and
    // distance checks without constructing and reparsing a one-entry log.
    [JSInvokable]
    public static bool MultiplayerAdvanceTo(int tick)
    {
        if (Match is not { } match || tick < match.Tick || tick - match.Tick > 5000) return false;
        match.Advance(tick - match.Tick);
        view.RecordReplay(match);
        return true;
    }

    [JSInvokable]
    public static string MultiplayerChecksum() => Match?.Checksum();

    // Validate the whole batch first so a malformed tail cannot advance the clock.
    [JSInvokable]
    public static bool MultiplayerAdvance(string batch)
    {
        if (Match is not { } match || batch is not { Length: > 0 and <= 1048576 }) return false;
        try
        {
            using var doc = JsonDocument.Parse(batch);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return false;
            var orders = new List<(int tick, int seat, uint[] command)>();
            int cursor = match.Tick;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() != 3 ||
                    item[0].ValueKind != JsonValueKind.Number || !item[0].TryGetInt32(out int tick) ||
                    tick < cursor || tick - match.Tick > 5000 || item[1].ValueKind != JsonValueKind.Number ||
                    !item[1].TryGetInt32(out int seat) || (seat != -1 && !match.IsHumanSeat(seat))) return false;
                var cmd = item[2];
                var order = seat == -1 ? null : ParseOrder(cmd.ValueKind == JsonValueKind.String ? cmd.GetString() : cmd.GetRawText());
                if (seat >= 0 && order == null) return false;
                orders.Add((tick, seat, order));
                cursor = tick;
            }
            foreach (var (tick, seat, order) in orders)
            {
                match.Advance(tick - match.Tick);
                if (seat >= 0 && match.Apply(seat, order)) view.OnlineChanged(seat, order[0]);
            }
            view.RecordReplay(match);
            return true;
        }
        catch (JsonException) { return false; }
    }

    [JSInvokable]
    public static object MultiplayerDigest()
    {
        if (Match is not { } match) return null;
        var game = match.Game;
        return new {
            seat = match.Seat, tick = match.Tick, hash = match.Checksum(), winner = game.WinningPlayer,
            bridges = game.Bridges.Select(b => new { start = b.Start, end = b.End, owner = b.Owner, progress = b.Progress }).ToArray(),
            coop = game.IsCoop, sites = match.Sites, humans = match.Sites.Length, ai = game.Players.Count(p => p.IsAI),
            supplies = game.Players.Select(p => p.InitialSupplies).ToArray(),
            island = game.Map.Geometry.Archipelago ? 2 : game.Map.Island ? game.CustomShips == true ? 3 : 1 : 0, rivers = match.InitialRivers, victory = (int)game.CustomVictory.GetValueOrDefault(), tribock = game.CustomTribock.GetValueOrDefault(),
            characters = game.Players.Where(p => p.IsAI).Select(p => (int)p.StrategyFace).ToArray(),
            faces = game.Players.Where(p => p.IsAI).Select(p => (int)p.Face).ToArray(),
            skills = game.Players.Where(p => p.IsAI).Select(p => p.GetPlayerInfo().Intelligence).ToArray(),
            ships = game.Ships.Select(s => new { id = s.Index, owner = s.Owner, phase = (int)s.Phase, loaded = s.Loaded, house = s.House }).ToArray(),
            quays = game.SeaPlaces.Select(p => new { house = p.House, wanted = p.Wanted.Sum(),
                stored = game.GetBuilding(p.House)?.Inventory is { } store ? p.Wanted.Select((n, i) => n == 0 ? 0 : Math.Min(n, (int)store.GetCountOf((Resource.Type)i))).Sum() : 0 }).ToArray(),
            mapSize = game.Map.Size, players = game.Players.Select(p => new {
                ai = p.IsAI, castle = p.HasCastle, land = p.LandArea, buildings = game.GetPlayerBuildings(p).Count(b => b.Index != 0),
                serfs = game.GetPlayerSerfs(p).Count(s => s.Index != 0),
                flagSite = p.HasCastle ? Enumerable.Range(7, 54).Select(i => game.Map.PositionAddSpirally(p.CastlePosition, (uint)i))
                    .FirstOrDefault(x => game.CanBuildFlag(x, p), Global.INVALID_MAPPOS) : Global.INVALID_MAPPOS
            }).ToArray()
        };
    }
}

internal sealed partial class BrowserView
{
    internal bool StartOnline(int seat, string seed, int humans, int ai, int mapSize,
        int[] supplies = null, int[] skills = null, int ruleset = 1, bool coop = false,
        int rivers = 1, int victory = 0, bool tribock = false, int[] characters = null, int[] faces = null, int island = 0)
    {
        // Only for this start. A world left behind by a refused one would fill the next match.
        var arrived = stagedWorld;
        stagedWorld = null;
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.GameInitBox?.Displayed != true || choosingSave) return false;
        var match = OnlineMatch.Create(seat, seed, this, this, humans, ai, mapSize, supplies, skills, ruleset, coop,
            rivers,victory,tribock,characters,faces,island != 0,island == 2,island == 3);
        byte[] history = null;
        if (arrived is { } staged)
        {
            // A refused world leaves a half filled match behind: start over.
            if (match != null && !(MatchSnapshot.Restore(match, staged.World) && match.Tick == staged.Tick && match.Checksum() == staged.Hash))
                match = OnlineMatch.Create(seat, seed, this, this, humans, ai, mapSize, supplies, skills, ruleset, coop,
            rivers,victory,tribock,characters,faces,island != 0,island == 2,island == 3);
            else history = staged.History;
        }
        if (match == null || !GameManager.Instance.StartMultiplayerGame(match.Game)) return false;
        ui = gui.ActiveViewer.MainInterface;
        ui.SetPlayer((uint)seat);
        ui.CloseGameInit();
        ui.Viewport.MoveToMapPosition(match.Sites[seat], true);
        ui.UpdateMapCursorPosition(match.Sites[seat]);
        match.SurveySent += worker => surveys.Add(worker);
        match.SurveyFeedback += report => { if (match.Tick >= match.ReplayUntil) BrowserInterop.ReportSurvey(report); };
        customGame = null;
        customStart = null;
        stagedHistory = history;
        // A command-only reconnect can replay hundreds of ticks before the
        // first frame. Record the starting map before pumping those commands.
        ListenForCastleFire(match.Game);
        UpdateChronicle(ui);
        return true;
    }

    (byte[] World, byte[] History, int Tick, string Hash)? stagedWorld;

    internal void StageWorld(byte[] packed, int tick, string hash)
    {
        const int Limit = 24 << 20;
        stagedWorld = null;
        try
        {
            using var zip = new BinaryReader(new GZipStream(new MemoryStream(packed), CompressionMode.Decompress));
            byte[] Part()
            {
                int size = zip.ReadInt32();
                if (size is < 0 or > Limit) throw new InvalidDataException();
                var part = zip.ReadBytes(size);
                return part.Length == size ? part : throw new EndOfStreamException();
            }
            stagedWorld = (Part(), Part(), tick, hash);
        }
        catch (Exception e) when (e is IOException or InvalidDataException) { }
    }

    internal void ShowOwnCastle() => gui.ActiveViewer.MainInterface?.GotoCastle();

    // Nothing is drawn during a long replay. The chronicle and the territory
    // film still need their samples of the match so far.
    internal void RecordReplay(OnlineMatch match)
    {
        if (match.Tick < match.ReplayUntil) UpdateChronicle(gui.ActiveViewer.MainInterface);
    }

    internal void OnlineChanged(int seat, uint opcode)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui.Player?.Index != seat || ui.IsBuildingRoad) return;
        if (opcode == 1) ui.ResetPossibleBuilds();
        if (opcode is 30 or 31 && FollowBridge(ui)) return;
        if (opcode is <= 10 or 30 or 31) ui.UpdateMapCursorPosition(ui.MapCursorPosition);
    }

    internal void StopOnline()
    {
        if (gui.ActiveViewer.MainInterface is { Game.Online: not null } ui) Leave(ui);
    }
}
