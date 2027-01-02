using System.IO.Compression;
using Microsoft.JSInterop;
using Wimpeltal.UI;

namespace Wimpeltal.Web;

// Local saves and online world snapshots carry the same event log and map film.
public static partial class BrowserGame
{
    [JSInvokable]
    public static object RealmReplay() => view?.ReplayData();

    [JSInvokable]
    public static object Chronicle() => view?.ChronicleData();

    [JSInvokable]
    public static bool ChronicleJump(int index) => view?.ChronicleJump(index) == true;
}

internal sealed partial class BrowserView
{
    const int ChronicleLimit = 160;

    // First completed building of each kind worth a line, in a fixed order.
    static readonly Building.Type[] ChronicleBuildings =
    [
        Building.Type.Lumberjack, Building.Type.Stonecutter, Building.Type.Sawmill, Building.Type.Forester,
        Building.Type.Hut, Building.Type.Tower, Building.Type.Fortress, Building.Type.Stock,
        Building.Type.Fisher, Building.Type.Farm, Building.Type.Mill, Building.Type.Baker,
        Building.Type.PigFarm, Building.Type.Butcher, Building.Type.StoneMine, Building.Type.CoalMine,
        Building.Type.IronMine, Building.Type.GoldMine, Building.Type.SteelSmelter, Building.Type.GoldSmelter,
        Building.Type.WeaponSmith, Building.Type.TrainingArena, Building.Type.Residence,
        Building.Type.Brewery, Building.Type.Tavern, Building.Type.Merchant, Building.Type.Bowyer,
        Building.Type.Harbour, Building.Type.Shipyard
    ];

    // Id stays with the entry: old ones are dropped while the list is on screen.
    sealed record ChronicleEntry(int Id, uint Seconds, string Kind, int Type, int Slot, uint Position);
    int chronicleId;

    // One log per human realm: in a shared game any device can hand the world
    // so far to the others, and each player keeps the full chronicle.
    sealed class SeatLog
    {
        internal Player Player;
        internal uint From;
        internal readonly List<ChronicleEntry> Entries = [];
        internal readonly HashSet<Building.Type> Firsts = [];
        internal readonly HashSet<uint> Out = [];
        internal readonly Dictionary<uint, uint> LastPost = [];
        internal bool Castle, Winner;
    }
    readonly List<SeatLog> seatLogs = [];
    SeatLog ownLog = new();
    List<ChronicleEntry> chronicle => ownLog.Entries;
    Game chronicleGame;
    Player chroniclePlayer;
    uint chronicleSession;
    ulong chronicleScan = ulong.MaxValue;
    bool chronicleListening;
    byte[] stagedHistory;

    // Called every frame with the interface's current game (also in menus).
    // The in-game load menu keeps the same game, so its chronicle survives a
    // cancelled load; any other game drops the old one's references at once.
    void ReleaseOldGame(Game current)
    {
        if (chronicleGame != null && chronicleGame != current)
        {
            seatLogs.Clear();
            ownLog = new();
            territory.Clear();
            chronicleGame = null;
            chroniclePlayer = null;
            chronicleScan = ulong.MaxValue;
        }
        // "Again" is offered only for the game it was set up for.
        if (customGame != null && customGame != current)
        {
            customGame = null;
            customStart = null;
        }
    }

    void UpdateChronicle(Interface ui)
    {
        if (!chronicleListening)
        {
            chronicleListening = true;
            NotificationFeed.Added += ChronicleNotification;
        }
        if (ui?.Game is not { } game || ui.Player is not { } you || ui.GameInitBox?.Displayed == true || !ui.Ingame)
            return;
        if (game != chronicleGame || you != chroniclePlayer)
        {
            seatLogs.Clear();
            territory.Clear();
            sampleInterval = 15;
            chronicleGame = game;
            chroniclePlayer = you;
            chronicleSession++;
            chronicleScan = ulong.MaxValue;
            var history = stagedHistory;
            stagedHistory = null;
            if (!RestoreHistory(game, history))
            {
                seatLogs.Clear();
                territory.Clear();
                sampleInterval = 15;
                foreach (var player in game.Players)
                    if (player == you || game.Online?.IsHumanSeat((int)player.Index) == true) seatLogs.Add(NewLog(game, player));
            }
            ownLog = seatLogs.Find(log => log.Player == you);
            if (ownLog == null) seatLogs.Add(ownLog = NewLog(game, you));
        }
        // Once per game second, and again when the winner is decided: the end
        // of a game pauses it within the same second.
        ulong key = ((ulong)game.GameTime << 8) | (uint)(game.WinningPlayer + 1);
        if (key == chronicleScan && (ownLog.Castle || !you.HasCastle))
            return;
        chronicleScan = key;
        SampleTerritory(game, you);
        foreach (var log in seatLogs) FollowRealm(game, log);
    }

    static SeatLog NewLog(Game game, Player you)
    {
        var log = new SeatLog { Player = you, From = game.GameTime, Castle = you.HasCastle, Winner = game.WinningPlayer >= 0 };
        foreach (var type in ChronicleBuildings)
            if (you.GetCompletedBuildingCount(type) != 0) log.Firsts.Add(type);
        foreach (var player in game.Players)
            if (game.IsRealmEliminated(player)) log.Out.Add(player.Index);
        return log;
    }

    void FollowRealm(Game game, SeatLog log)
    {
        var you = log.Player;
        if (!log.Castle && you.HasCastle)
        {
            log.Castle = true;
            AddChronicle(log, "castle", (int)Building.Type.Castle, (int)you.Index, you.CastlePosition);
        }
        foreach(var t in game.Tribocks)
            if(t.Owner==you.Index && t.Built && !t.Burning && t.FinishedAt>log.From &&
                game.GameTime-t.FinishedAt<15 && !log.Entries.Any(e=>e.Kind=="siege"))
                AddChronicle(log,"siege",0,(int)you.Index,t.Position);
        foreach (var type in ChronicleBuildings)
        {
            if (log.Firsts.Contains(type) || you.GetCompletedBuildingCount(type) == 0)
                continue;
            log.Firsts.Add(type);
            var first = game.GetPlayerBuildings(you, type).FirstOrDefault(b => b.IsDone);
            AddChronicle(log, "first", (int)type, (int)you.Index, first?.Position ?? Global.INVALID_MAPPOS);
        }
        foreach (var player in game.Players)
        {
            if (log.Out.Contains(player.Index)) continue;
            if (!game.IsRealmEliminated(player))
            {
                if (game.AllMilitaryVictory && player.HasCastle) log.LastPost[player.Index] = player.HomePosition;
                continue;
            }
            log.Out.Add(player.Index);
            AddChronicle(log, "out", 0, (int)player.Index,
                log.LastPost.GetValueOrDefault(player.Index, player.HasCastle ? player.CastlePosition : Global.INVALID_MAPPOS));
        }
        if (!log.Winner && game.WinningPlayer >= 0)
        {
            log.Winner = true;
            var winner = game.GetPlayer((uint)game.WinningPlayer);
            AddChronicle(log, "winner", 0, game.WinningPlayer, winner?.HomePosition ?? Global.INVALID_MAPPOS);
        }
    }

    // One byte per sample: owner, kind
    // (road / settlement / castle), terrain. Coarsen time before allocating
    // more than 80 frames, retaining the first and the exact final position.
    readonly List<(uint Time, byte[] Cells)> territory = [];
    uint sampleInterval, replayOrigin;
    int replayWidth, replayHeight;

    void SampleTerritory(Game game, Player you)
    {
        if (game.GameTypeValue == (int)Game.GameType.Tutorial || ownLog.Winner) return;
        bool castle = you.HasCastle && you.CastlePosition < game.Map.TileCount;
        bool founded = castle && !ownLog.Castle;
        if (!founded && territory.Count > 0 && game.WinningPlayer < 0 &&
            game.GameTime - territory[^1].Time < sampleInterval) return;
        var map = game.Map;
        if (territory.Count == 0)
        {
            replayOrigin = map.Island ? map.PicturePosition(50, 50) : castle ? you.CastlePosition : 0;
            replayWidth = Math.Min((int)map.Columns, 112);
            replayHeight = Math.Min((int)map.Rows, 96);
        }
        else if (founded && !map.Island && replayOrigin != you.CastlePosition)
        {
            // Re-centre the actual pre-founding samples, never today's buildings.
            // The world wraps and its rows are staggered, just like ReplayCell.
            var source = new int[replayWidth * replayHeight];
            for (int i = 0; i < source.Length; i++)
                source[i] = ReplayCell(map, SamplePosition(map, you.CastlePosition, i % replayWidth, i / replayWidth));
            for (int n = 0; n < territory.Count; n++)
            {
                var (time, old) = territory[n];
                var cells = new byte[old.Length];
                for (int i = 0; i < cells.Length; i++) cells[i] = old[source[i]];
                territory[n] = (time, cells);
            }
            replayOrigin = you.CastlePosition;
        }
        // A castle founded while paused can share the timestamp of the last
        // sample. An event must seek to the updated picture at that second.
        if (territory.Count > 0 && territory[^1].Time == game.GameTime)
        {
            territory[^1] = (game.GameTime, TerritoryCells(game));
            return;
        }
        if (territory.Count == 80)
        {
            for (int i = 1; i < 40; i++) territory[i] = territory[i * 2];
            territory.RemoveRange(40, 40);
            sampleInterval *= 2;
        }
        territory.Add((game.GameTime, TerritoryCells(game)));
    }

    // Invert the staggered sample grid at the recorded origin. This can be
    // another seat's castle after a shared game has changed devices.
    int ReplayCell(Map map, uint pos)
    {
        int cols = (int)map.Columns, rows = (int)map.Rows;
        int row = (map.DistanceY(replayOrigin, pos) + rows / 2) % rows;
        int dx = map.DistanceX(replayOrigin, pos) - ((row - rows / 2) >> 1);
        int col = (dx + cols * 3 / 2) % cols;
        int x = (col * replayWidth + cols / 2) / cols % replayWidth;
        int y = (row * replayHeight + rows / 2) / rows % replayHeight;
        return y * replayWidth + x;
    }

    uint SamplePosition(Map map, uint origin, int x, int y)
    {
        int dy = y * (int)map.Rows / replayHeight - (int)map.Rows / 2;
        int dx = x * (int)map.Columns / replayWidth - (int)map.Columns / 2 + (dy >> 1);
        return map.PositionAdd(origin, dx, dy);
    }

    byte[] TerritoryCells(Game game)
    {
        var map = game.Map;
        var cells = new byte[replayWidth * replayHeight];
        for (int y = 0; y < replayHeight; y++)
        {
            for (int x = 0; x < replayWidth; x++)
            {
                uint pos = SamplePosition(map, replayOrigin, x, y);
                // 3 kinds × 9 ownership states fit in five bits. The remaining
                // three bits store terrain, or the player seat on a marker.
                int owner = map.HasOwner(pos) ? (int)map.GetOwner(pos) + 1 : 0;
                int kind = map.GetObject(pos) switch
                {
                    Map.Object.Castle => 2, // projected below, even between samples
                    Map.Object.SmallBuilding or Map.Object.LargeBuilding => 2,
                    _ => map.Paths(pos) != 0 ? 1 : 0
                };
                cells[y * replayWidth + x] = (byte)((owner + kind * 9) | (((int)map.TypeUp(pos) >> 1) << 5));
            }
        }
        // Codes 27–30 were unused in earlier films. Keep the existing castle
        // code, one byte per cell and the same frame and snapshot format.
        foreach (var building in game.Buildings)
        {
            int code = building.BuildingType switch
            {
                Building.Type.Stock or Building.Type.Harbour => 27,
                Building.Type.Hut => 28,
                Building.Type.Tower => 29,
                Building.Type.Fortress => 30,
                Building.Type.Castle => 31,
                _ => 0
            };
            if (code == 0 || building.IsBurning || building.Position >= map.TileCount) continue;
            int index = ReplayCell(map, building.Position);
            if ((cells[index] & 31) < code) cells[index] = (byte)((uint)code | (building.Player << 5));
        }
        return cells;
    }

    internal object ReplayData()
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.Game is not { } game || game != chronicleGame || ui.Player != chroniclePlayer ||
            territory.Count == 0 || replayWidth == 0 || replayHeight == 0) return null;
        var frames = territory.Select(f => new { seconds = f.Time, data = Convert.ToBase64String(f.Cells) }).ToList();
        // Include events since the most recent periodic sample, without
        // changing the cadence or memory budget of the recorded history.
        if (game.WinningPlayer < 0 && game.GameTime > territory[^1].Time)
            frames.Add(new { seconds = game.GameTime, data = Convert.ToBase64String(TerritoryCells(game)) });
        // The land itself as on the minimap, one sample for every tile.
        int columns = (int)game.Map.Columns, rows = (int)game.Map.Rows;
        var land = new uint[columns * rows];
        for (int row = 0; row < rows; row++)
            game.Map.ReadOverview(game, OverviewPosition(game.Map, replayOrigin, 0, row), land.AsSpan(row * columns, columns));
        return new { width = replayWidth, height = replayHeight, columns, rows,
            land = Convert.ToBase64String(System.Runtime.InteropServices.MemoryMarshal.AsBytes<uint>(land)),
            // The samples are square, the land is not: a tile is 32 by 20.
            aspect = game.Map.Columns * 32.0 / (game.Map.Rows * 20),
            players = game.Players.Select(p => new { slot = (int)p.Index, color = Rgb(p) }).ToArray(), frames };
    }

    void ChronicleNotification(Player player, Notification notification)
    {
        if (player.Game != chronicleGame || seatLogs.Find(entry => entry.Player == player) is not { } log)
            return;
        string kind = notification.NotificationType switch
        {
            Notification.Type.WinFight => "won",
            Notification.Type.LoseFight => "lost",
            Notification.Type.LostLand or Notification.Type.LostLandWithFire => "land",
            _ => null
        };
        if (kind != null)
            AddChronicle(log, kind, 0, (int)notification.Data, notification.Position);
    }

    // Compress deltas directly into the save. No second uncompressed film on mobile.
    internal void StoreChronicle(Game game)
    {
        if (game != chronicleGame || game.Online != null || seatLogs.Count == 0) return;
        UpdateChronicle(gui.ActiveViewer.MainInterface);
        using var bytes = new MemoryStream();
        using (var gzip = new GZipStream(bytes, CompressionLevel.Fastest, leaveOpen: true))
            WriteHistory(gzip);
        game.SavedChronicle = Convert.ToBase64String(bytes.GetBuffer(), 0, (int)bytes.Length);
    }

    internal byte[] WriteHistory()
    {
        using var bytes = new MemoryStream();
        WriteHistory(bytes);
        return bytes.ToArray();
    }

    void WriteHistory(Stream bytes)
    {
        using (var data = new BinaryWriter(bytes, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            data.Write((byte)1);
            data.Write(seatLogs.Count);
            foreach (var log in seatLogs)
            {
                data.Write(log.Player.Index);
                data.Write(log.From);
                data.Write(log.Castle);
                data.Write(log.Winner);
                data.Write(log.Firsts.Count);
                foreach (var type in log.Firsts) data.Write((int)type);
                data.Write(log.Out.Count);
                foreach (uint index in log.Out) data.Write(index);
                data.Write(log.Entries.Count);
                foreach (var entry in log.Entries)
                {
                    data.Write(entry.Seconds);
                    data.Write(entry.Kind);
                    data.Write(entry.Type);
                    data.Write(entry.Slot);
                    data.Write(entry.Position);
                }
            }
            data.Write(sampleInterval);
            data.Write(replayOrigin);
            data.Write(replayWidth);
            data.Write(replayHeight);
            data.Write(territory.Count);
            // Only the changes since the previous picture: almost all zero.
            byte[] before = null, delta = null;
            foreach (var (time, cells) in territory)
            {
                data.Write(time);
                if (before == null) data.Write(cells);
                else
                {
                    delta ??= new byte[cells.Length];
                    for (int i = 0; i < cells.Length; i++) delta[i] = (byte)(cells[i] ^ before[i]);
                    data.Write(delta);
                }
                before = cells;
            }
        }
    }

    bool RestoreHistory(Game game, byte[] history)
    {
        var encoded = game.SavedChronicle;
        game.SavedChronicle = null;
        if (history == null && encoded is not { Length: > 0 and <= 1400000 }) return false;
        try
        {
            using var bytes = new MemoryStream(history ?? Convert.FromBase64String(encoded));
            using var data = new BinaryReader(history == null ? new GZipStream(bytes, CompressionMode.Decompress) : bytes);
            int Count(int limit) => data.ReadInt32() is var n && n >= 0 && n <= limit ? n : throw new InvalidDataException();
            if (data.ReadByte() != 1) return false;
            for (int logs = Count(8); logs > 0; logs--)
            {
                uint seat = data.ReadUInt32();
                if (seat >= game.PlayerLimit) return false;
                var log = new SeatLog { Player = game.GetPlayer(seat) };
                if (log.Player == null || seatLogs.Exists(l => l.Player == log.Player)) return false;
                log.From = data.ReadUInt32();
                if (log.From > game.GameTime) return false;
                log.Castle = data.ReadBoolean();
                log.Winner = data.ReadBoolean();
                for (int n = Count(64); n > 0; n--) log.Firsts.Add((Building.Type)data.ReadInt32());
                for (int n = Count(8); n > 0; n--) log.Out.Add(data.ReadUInt32());
                for (int n = Count(ChronicleLimit); n > 0; n--)
                {
                    uint seconds = data.ReadUInt32();
                    // All event names are short ASCII strings with a one-byte length.
                    int size = data.ReadByte();
                    if (size is < 1 or > 6 || seconds > game.GameTime) return false;
                    string kind = System.Text.Encoding.ASCII.GetString(data.ReadBytes(size));
                    if (kind is not ("castle" or "first" or "out" or "winner" or "won" or "lost" or "land" or "siege")) return false;
                    int type = data.ReadInt32(), slot = data.ReadInt32();
                    if (kind == "first" && !ChronicleBuildings.Any(t => (int)t == type)) return false;
                    log.Entries.Add(new(chronicleId++, seconds, kind, type, slot, data.ReadUInt32()));
                }
                seatLogs.Add(log);
            }
            sampleInterval = Math.Max(15, data.ReadUInt32());
            replayOrigin = data.ReadUInt32();
            replayWidth = Count(112);
            replayHeight = Count(96);
            byte[] before = null;
            for (int n = Count(80); n > 0; n--)
            {
                uint time = data.ReadUInt32();
                if (replayOrigin >= game.Map.TileCount || replayWidth == 0 || replayHeight == 0 ||
                    time > game.GameTime || territory.Count != 0 && time < territory[^1].Time) return false;
                var cells = data.ReadBytes(replayWidth * replayHeight);
                if (cells.Length != replayWidth * replayHeight) return false;
                if (before != null) for (int i = 0; i < cells.Length; i++) cells[i] ^= before[i];
                territory.Add((time, cells));
                before = cells;
            }
            return data.BaseStream.ReadByte() == -1;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException) { return false; }
    }

    void AddChronicle(SeatLog log, string kind, int type, int slot, uint position)
    {
        var chronicle = log.Entries;
        chronicle.Add(new ChronicleEntry(chronicleId++, chronicleGame.GameTime, kind, type, slot, position));
        if (chronicle.Count > ChronicleLimit)
            chronicle.RemoveAt(chronicle.FindIndex(entry => entry.Kind != "castle"));
    }

    internal object ChronicleData()
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.Game is not { } game || game != chronicleGame || ui.Player is not { } you)
            return null;
        return new
        {
            from = (int)ownLog.From,
            victory = (int)game.CustomVictory.GetValueOrDefault(),
            now = (int)game.GameTime,
            entries = chronicle.Select(entry =>
            {
                var player = entry.Slot >= 0 && entry.Slot < game.PlayerLimit ? game.GetPlayer((uint)entry.Slot) : null;
                return new
                {
                    index = entry.Id,
                    t = (int)entry.Seconds,
                    kind = entry.Kind,
                    type = entry.Type,
                    you = player == you,
                    coopWinner = entry.Kind == "winner" && game.IsCoop,
                    teamWon = entry.Kind == "winner" && game.HasWon(you),
                    name = player == null ? "" : Name(player, you),
                    portrait = player == null ? -1 : Portrait(player, you),
                    color = player == null ? "" : Rgb(player),
                    place = entry.Position < game.Map.TileCount,
                    cell = entry.Position < game.Map.TileCount && territory.Count > 0 && replayWidth > 0 && replayHeight > 0
                        ? ReplayCell(game.Map, entry.Position) : -1
                };
            }).ToArray()
        };
    }

    internal bool ChronicleJump(int id)
    {
        var ui = gui.ActiveViewer.MainInterface;
        if (ui?.Game is not { } game || game != chronicleGame || chronicle.Find(e => e.Id == id) is not { } entry ||
            entry.Position >= game.Map.TileCount || !ui.Ingame)
            return false;
        ui.ClosePopup();
        ui.GotoMapPosition(entry.Position);
        return true;
    }
}
