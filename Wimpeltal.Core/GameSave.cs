using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Wimpeltal;

/// <summary>Reads and writes Wimpeltal saves independently of their storage location.</summary>
public static class GameSave
{
    /// <summary>Writes the regular save format and leaves the destination stream open.</summary>
    public static void Write(Stream destination, Game game)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(game);
        using var writer = new StreamWriter(destination, Encoding.ASCII, leaveOpen: true);
        Encode(game).Write(writer);
    }

    /// <summary>Loads a paused game and leaves the source stream open. Amiga saves require a seekable stream.</summary>
    public static Game Load(Stream source, bool legacyAmiga = false) =>
        Load(source, legacyAmiga, CreateHeadlessGame);

    /// <summary>Loads a paused game with interfaces supplied by the host and leaves the source stream open.</summary>
    public static Game Load(Stream source, Render.IRenderView renderView, Audio.IAudioInterface audioInterface, bool legacyAmiga = false)
    {
        ArgumentNullException.ThrowIfNull(renderView);
        ArgumentNullException.ThrowIfNull(audioInterface);
        return Load(source, legacyAmiga, () => new Game(renderView, audioInterface));
    }

    internal static Game CreateHeadlessGame() => new Game(null, null, new Random(0xa349, 0x92d8, 0x67cb));

    internal static SaveWriterTextSection Encode(Game game)
    {
        var writer = new SaveWriterTextSection("game", 0);
        writer.Value(SaveFormat.VersionKey).Write(SaveFormat.Current);
        // Informational only. Compatibility is decided solely by save_format.
        writer.Value("game_version").Write(SaveFormat.WriterVersion);
        game.WriteTo(writer);
        writer.AddSection("save_end", 0).Value("complete").Write(true);
        return writer;
    }

    internal static Game Load(Stream source, bool legacyAmiga, Func<Game> createGame)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (legacyAmiga && !source.CanSeek)
            throw new ArgumentException("Amiga saves require a seekable stream.", nameof(source));

        bool binary = legacyAmiga || LooksLikeLegacyBinary(source);
        Game game = createGame();
        try
        {
            if (binary)
            {
                ReadBinary(source, game);
                FinishLoad(game);
            }
            else
            {
                using var reader = new StreamReader(source, Encoding.ASCII, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                ReadText(reader, game);
            }
            return game;
        }
        catch
        {
            game.Close();
            throw;
        }
    }

    // Historical binary games sometimes have a .save extension. Never retry
    // malformed text as binary after partially constructing a game.
    static bool LooksLikeLegacyBinary(Stream source)
    {
        if (!source.CanSeek || source.Length - source.Position < 250 + 4 * 8628) return false;
        long start = source.Position;
        try
        {
            Span<byte> header = stackalloc byte[192];
            source.ReadExactly(header);
            return header[190] is >= 3 and <= 10 && header[191] == 0 && header[..74].Contains((byte)0);
        }
        finally { source.Position = start; }
    }

    internal static void EnsureCanReplace(string path)
    {
        if (GameStore.IsLegacyPath(path))
            throw new InvalidDataException("Keep imported games in a separate .save file.");
        using var reader = new StreamReader(path, Encoding.ASCII, detectEncodingFromByteOrderMarks: true);
        SaveFormat.Read(reader, fullGame: true);
    }

    internal static void ReadText(StreamReader reader, Game game)
    {
        game.ReadFrom(new SaveReaderTextFile(reader, fullGame: true));
        FinishLoad(game);
    }

    static void FinishLoad(Game game)
    {
        foreach (var soldier in game.Serfs)
            if (soldier.BowRelief) game.GetPlayer(soldier.Player).ReliefsOnRoad++;
        foreach (var player in game.Players)
        {
            // A player whose castle was destroyed still has the castle flag.
            var castle = player.HasCastle ? game.GetPlayerBuildings(player, Building.Type.Castle).FirstOrDefault() : null;
            if (castle != null)
            {
                player.CastlePosition = castle.Position;
                // Older saves did not keep the castle inventory.
                if (player.CastleInventoryIndex == 0 && castle.Inventory != null)
                    player.CastleInventoryIndex = castle.Inventory.Index;
            }
            if (player.BowReserveTarget != 0 || player.BowReserveTraining || player.BowReserveCount != 0)
            {
                if (player.BowReserveLimit == 0)
                    throw new InvalidDataException("Archer reserve without a castle.");
                player.SetBowReserveTarget(player.BowReserveTarget);
            }
            player.RefreshKnightMorale();
        }
    }

    static void ReadBinary(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, Encoding.UTF8, leaveOpen: true);
        game.ReadFrom(new SaveReaderBinary(reader));
    }
}
