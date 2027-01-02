using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, TestCategory("HeadlessSmoke")]
public class SaveFormatTests
{
    sealed class Store(string folder) : GameStore(folder) { }

    [TestMethod]
    public void MapAboveCustomLimitStillLoads()
    {
        using var save = new MemoryStream();
        var original = HeadlessGame.Create("8667715887436237", mapSize: 7, playerCount: 2);
        try { GameSave.Write(save, original); }
        finally { original.Close(); }
        save.Position = 0;
        var restored = HeadlessGame.Load(save);
        try
        {
            Assert.AreEqual(7u, restored.Map.Size);
            for (int i = 0; i < 100; ++i) restored.Update();
            Assert.IsTrue(restored.GameTime > 0);
        }
        finally { restored.Close(); }
    }

    [TestMethod]
    public void OnlyLegacyStepSevenMeansReturn()
    {
        foreach (int version in new[] { 2, 3 })
        {
            using var stream = new MemoryStream(Encoding.ASCII.GetBytes(
                Fixture(3).Replace("save_format = 3", $"save_format = {version}")));
            using var reader = new StreamReader(stream);
            var file = SaveFormat.Read(reader, true);
            var steps = file.GetSections().Where(s => file.Contains(s, "survey.step"))
                .Select(s => file.Value(s, "survey.step", "")).ToArray();
            string expected = version == 2 ? "11" : "7";
            CollectionAssert.AreEqual(new[] { expected, "6", expected }, steps);
        }
    }

    [TestMethod]
    public void GroupFoodMovesOnlyInLegacyStocks()
    {
        foreach (int version in new[] { 3, 4 })
        {
            string text = Fixture(version).Replace("stock[0].type = 0", "stock[0].type = 26");
            using var stream = new MemoryStream(Encoding.ASCII.GetBytes(text));
            using var reader = new StreamReader(stream);
            var file = SaveFormat.Read(reader, true);
            string expected = version == 3 ? "27" : "26";
            Assert.IsTrue(file.GetSections().Any(s => file.Value(s, "stock[0].type", "") == expected));
            if (version == 3)
                Assert.IsFalse(file.GetSections().Any(s => file.Value(s, "stock[0].type", "") == "26"));
        }
    }

    [TestMethod]
    public void ProductVersionDoesNotChooseTheMigration()
    {
        string text = Fixture(3).Replace("save_format = 3", "save_format = 3\n  game_version = 99.0.0");
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(text));
        using var reader = new StreamReader(stream);
        var file = SaveFormat.Read(reader, true);
        Assert.AreEqual(SaveFormat.Current.ToString(), file.Value("game 0", "save_format", ""));
        Assert.AreEqual("99.0.0", file.Value("game 0", "game_version", ""));
    }

    static string Fixture(int version)
    {
        using var file = typeof(SaveFormatTests).Assembly.GetManifestResourceStream($"format-{version}.save.gz");
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(zip);
        return reader.ReadToEnd();
    }

    // SHA-256 of the archived fixtures as committed. Historical saves are never
    // regenerated or replaced; a changed byte is a test failure.
    static readonly (string Name, string Sha256)[] ArchivedFixtures =
    [
        ("format-13.save.gz", "2061d3db9accb77d4175402203f71203f94af929d49a4bf962776b94c7f25143"),
        ("format-12.save.gz", "9a63c503d347be315f34a700c01f9815974adb1e277d5579ad11cfa429341050"),
        ("format-11.save.gz", "4364a2d268fc07358c696536d88919083997bfd0eeca60cddab68e793246f4ec"),
        ("format-10.save.gz", "213c41776365704ee0c0be9bd0b92860d9bb37b713ce8a9fe9f739a244e322ec"),
        ("format-9.save.gz", "65ab944e9668e81f35dc74697cafcecf6b8c7a9a53a4bbdb314c4aa4883d8de7"),
        ("format-8.save.gz", "fac0435e146b9419abf499f8da0513070d4e0265ec79ab5ac9ff9badbeec12c6"),
        ("format-7.save.gz", "64d40ff1b398d6491e294cec873f15ad16db8ed72fa37a49d0dc0a7ea08e56e5"),
        ("format-6.save.gz", "075c91778d28568eef5fbbc36fede76072f69204c32c2c08c2a905ab567995dc"),
        ("format-5.save.gz", "89b08a11e8b461a1265122c3c99f9c0c356d6d721a9ae7cbbab9786997a661ae"),
        ("format-4.save.gz", "fa2103521296f4fcae4920e18ca12d0daf2cb3495479986f55d7de3a816a921d"),
        ("format-0.save.gz", "76c69280e25f32b36be617cdca7c82db6cd5261bec4fad6536ec838e9942d05a"),
        ("format-1.save.gz", "ffd71e61e602bf45c48c644f78d2e0ad20a800669e4e4b01699348d145ca7529"),
        ("format-3.save.gz", "2a3da1c08829b135b32919fdc8a97dc3cf1c8a1f2444abe07212d59a1ca72c4a"),
        ("format-2.save.gz", "15c858b4cbed31d408914caf6dfb220c88245b6fb09cc69e8d7ebd42a1e19118"),
    ];

    [TestMethod]
    public void ArchivedFixturesAreUnchangedAndCoverEveryFormat()
    {
        var assembly = typeof(SaveFormatTests).Assembly;
        var embedded = assembly.GetManifestResourceNames().Where(n => n.EndsWith(".save.gz", StringComparison.Ordinal)).Order().ToArray();
        CollectionAssert.AreEqual(ArchivedFixtures.Select(f => f.Name).Order().ToArray(), embedded,
            "Every archived fixture needs an entry in ArchivedFixtures (and vice versa).");
        foreach (var (name, expected) in ArchivedFixtures)
        {
            using var file = assembly.GetManifestResourceStream(name);
            string actual = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(file));
            Assert.AreEqual(expected, actual, $"{name} was changed. Historical saves must stay byte-identical.");
        }
        for (int format = 0; format <= SaveFormat.Current; ++format)
            Assert.IsTrue(ArchivedFixtures.Any(f => f.Name == $"format-{format}.save.gz"),
                $"No archived reference save for format {format}.");
    }

    [TestMethod]
    [DataRow(0, 360, 5, true)]
    [DataRow(1, 420, 5, true)]
    // Format 2 comes from the occupied-flag scenario: one human player, saved after 8 ticks.
    [DataRow(2, 0, 1, false)]
    [DataRow(3, 469, 1, false)]
    [DataRow(4, 284, 2, false)]
    [DataRow(5, 355, 2, false)]
    [DataRow(6, 173, 2, false)]
    [DataRow(7, 507, 2, false)]
    [DataRow(8, 617, 2, false)]
    [DataRow(9, 369, 2, false)]
    [DataRow(10, 281, 2, false)]
    [DataRow(11, 316, 2, false)]
    [DataRow(12, 300, 2, true)]
    [DataRow(13, 74, 2, false)]
    public void ArchivedGameResumesAndRoundTrips(int version, int seconds, int players, bool allAi)
    {
        string original = Fixture(version);
        StringAssert.Contains(original, version == 0 ? "[game 0]" : $"save_format = {version}");
        using var source = new MemoryStream(Encoding.ASCII.GetBytes(original), writable: false);
        var game = HeadlessGame.Load(source);
        try
        {
            Assert.AreEqual((uint)seconds, game.GameTime);
            Assert.AreEqual(version >= 12, game.Map.Geometry.Square);
            if (version == 11) Assert.AreEqual(2,game.Tribocks.Single().Guards);
            if (version == 10)
            {
                Assert.IsTrue(game.AllMilitaryVictory);
                var human = game.GetPlayer(0);
                Assert.IsNull(game.StandingCastle(human));
                Assert.IsTrue(game.TakesOrders(human));
                Assert.AreEqual(-1, game.WinningPlayer);
            }
            else if (version != 13) Assert.IsNull(game.CustomVictory);
            if (version == 13)
            {
                var ship = game.Ships.Single();
                Assert.AreEqual((ShipPhase.Sailing, 9), (ship.Phase, ship.Loaded));
                Assert.AreEqual(2, game.SeaPlaces.Count);
            }
            if (version == 9)
            {
                var order = game.Serfs.Where(s => s.AssaultOrder != 0).ToArray();
                Assert.AreEqual(2, order.Length);
                Assert.AreEqual(order[0].AssaultOrder, order[1].AssaultOrder);
                Assert.AreEqual(1, game.Buildings.Sum(b => b.ArcherCount));
            }
            if (version == 5) Assert.AreEqual(2, game.Buildings.Sum(b => b.ArcherCount));
            if (version == 6) Assert.AreSame(game.Bridges.Single(), game.Serfs.Single(s => s.Deck != null).Deck);
            Assert.AreEqual(version == 7 ? 1 : 0, game.Players.Sum(p => p.BowReserveTarget));
            Assert.AreEqual(version == 7 ? 1 : 0, game.Serfs.Count(s => s.BowReinforcement));
            if (version == 8)
            {
                var rival = game.GetPlayer(1);
                Assert.AreEqual(PlayerFace.Sollok, rival.Face);
                Assert.AreEqual((3426u, 617u), (rival.Persona.LostPost, rival.Persona.LostAt));
            }
            else
                Assert.IsTrue(game.Players.All(p => p.Persona.LostAt == 0 && p.Persona.PreviousAt == 0 &&
                    p.Persona.BorderAt == 0 && p.Persona.LetterCount == 0));
            Assert.AreEqual(players, game.PlayerCount);
            Assert.AreEqual(allAi, game.Players.All(p => p.IsAI));
            for (int i = 0; i < 250; ++i) game.Update();
            Assert.IsTrue(game.GameTime > seconds);
            using var output = new MemoryStream();
            GameSave.Write(output, game);
            string saved = Encoding.ASCII.GetString(output.ToArray());
            StringAssert.Contains(saved, $"save_format = {SaveFormat.Current}");
            StringAssert.Contains(saved, $"game_version = {typeof(GameSave).Assembly.GetName().Version!.ToString(3)}");
            output.Position = 0;
            var restored = HeadlessGame.Load(output);
            try
            {
                Assert.AreEqual(game.GameTime, restored.GameTime);
                Assert.AreEqual(game.CustomVictory, restored.CustomVictory);
                if (version == 8)
                {
                    var current = game.GetPlayer(1).Persona;
                    var memory = restored.GetPlayer(1).Persona;
                    Assert.AreEqual((current.LostPost, current.LostAt), (memory.LostPost, memory.LostAt));
                }
                CollectionAssert.AreEqual(HeadlessGame.GetPlayers(game).ToArray(), HeadlessGame.GetPlayers(restored).ToArray());
                static uint[] Stocks(Game state) => state.Players.SelectMany(player => state.GetPlayerInventories(player))
                    .OrderBy(stock => stock.Index).SelectMany(stock => new[] { stock.GetCountOf(Resource.Type.Plank),
                        stock.GetCountOf(Resource.Type.GoldBar), stock.GetCountOf(Resource.Type.Shield) }).ToArray();
                CollectionAssert.AreEqual(Stocks(game), Stocks(restored));
                restored.Update();
            }
            finally { restored.Close(); }
            Assert.AreEqual(original, Encoding.ASCII.GetString(source.ToArray()));
        }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow("victory = 1", "victory = 2")]
    [DataRow("victory = 1", "victory = -1")]
    [DataRow("game_type = 2", "game_type = 0")]
    [DataRow("save_format = 10", "save_format = 9")]
    public void RejectInvalidCustomVictory(string from, string to)
    {
        string original = Fixture(10);
        StringAssert.Contains(original, from);
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(original.Replace(from, to)));
        Assert.ThrowsExactly<InvalidDataException>(() => GameSave.Load(stream));
    }

    [TestMethod]
    [DataRow("23,1")]
    [DataRow("4294967295,1,0,0,0,0,0,0,0")]
    [DataRow("0,1,0,0,0,0,0,0,-1")]
    [DataRow("0,1,0,0,0,0,508,1,1")]
    [DataRow("0,1,0,0,0,0,20,5,31")]
    [DataRow("0,1,0,0,0,0,20,1,3")]
    [DataRow("0,1,0,0,0,0,20,1,4194304")]
    [DataRow("0,1,0,0,0,0,20,1,0,1")]
    [DataRow("0,1,0,0,0,0,20,1,0,23,0")]
    [DataRow("0,1,0,0,0,0,20,1,0,0,1")]
    [DataRow("0,1,0,0,0,0,20,1,0,5,1")]
    [DataRow("0,1,0,0,0,0,20,2,0,5,23")]
    public void RejectInvalidRivalHistory(string row)
    {
        string text = Fixture(7).Replace("save_format = 7", "save_format = 8")
            .Replace("[player 0]", $"[player 0]\n  persona = {row}");
        StringAssert.Contains(text, "persona = ");
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(text));
        Assert.ThrowsExactly<InvalidDataException>(() => GameSave.Load(stream));
    }

    [TestMethod]
    [DataRow("bow.reserve = 1,0,0", "bow.reserve = 1,-1,0")]
    [DataRow("bow.reserve = 1,0,0", "bow.reserve = 1,0,91")]
    [DataRow("bow.reserve = 1,0,0", "bow.reserve = 0,0,90")]
    [DataRow("bow.reinforcement = 1", "bow.reinforcement = 2")]
    public void RejectInvalidBowReserve(string from, string to)
    {
        var text = Fixture(7);
        StringAssert.Contains(text, from);
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(text.Replace(from, to)));
        Assert.ThrowsExactly<InvalidDataException>(() => GameSave.Load(stream));
    }

    [TestMethod]
    public void ReservedPickupSurvivesReloadOnBothSidesOfContact()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(Fixture(2)));
        var game = HeadlessGame.Load(stream);
        try
        {
            game.SetSpeed(8);
            Assert.IsTrue(game.GetFlag(1).PickupInProgress(Direction.Left));
            Assert.AreEqual(Resource.Type.None, game.GetSerf(1).TransportedResource);
            Assert.AreEqual(Resource.Type.GoldBar, game.GetFlag(1).GetResourceAtSlot(1));
            for (int i = 0; i < 30; i++) game.Update();
            Assert.AreEqual(Serf.PickupContactCounter, game.GetSerf(1).Counter);
            Assert.AreEqual(Resource.Type.None, game.GetFlag(1).GetResourceAtSlot(1));
            Assert.AreEqual(Resource.Type.GoldBar, game.GetSerf(1).TransportedResource);
            using var lifted = new MemoryStream();
            GameSave.Write(lifted, game);
            lifted.Position = 0;
            game.Close();
            game = HeadlessGame.Load(lifted);
            game.SetSpeed(8);
            for (int i = 0; i < 300; i++) game.Update();
            Assert.AreEqual(1u, game.GetFlag(2).Building.Inventory.GetCountOf(Resource.Type.GoldBar));
            Assert.AreEqual(Resource.Type.None, game.GetSerf(1).TransportedResource);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void OlderDimensionsStillLoad()
    {
        string text = Fixture(0).Replace("map.size = 3", "map.col_size = 6\n  map.row_size = 6");
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(text));
        var game = HeadlessGame.Load(stream);
        try { Assert.AreEqual(5, game.PlayerCount); }
        finally { game.Close(); }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(4)]
    public void RejectTruncatedLegacyAIStack(int slot)
    {
        string text = Fixture(0);
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(text[..text.IndexOf($"[player_ai {slot}]", StringComparison.Ordinal)]));
        Assert.ThrowsExactly<InvalidDataException>(() => GameSave.Load(stream));
    }

    [TestMethod]
    [DataRow("player = 4", "player = 2")]
    [DataRow("save_format = 1", "save_format = 9999")]
    [DataRow("save_format = 1", "save_format = 1\n  save_format = 1")]
    [DataRow("save_format = 1", "")]
    [DataRow("complete = 1", "complete = 0")]
    [DataRow("[map 1]", "[map 00]")]
    [DataRow("resource.type = ", "resource.type = 0,")]
    [DataRow("tick = 21000", "tick = broken")]
    public void BadSaveCannotReplaceGameOrBeOverwritten(string oldValue, string newValue)
    {
        string text = Fixture(1);
        StringAssert.Contains(text, oldValue);
        string invalid = text.Replace(oldValue, newValue);
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(invalid));
        Assert.ThrowsExactly<InvalidDataException>(() => GameSave.Load(stream));
        var folder = Directory.CreateTempSubdirectory();
        var manager = new GameManager(new Store(folder.FullName));
        try
        {
            var running = HeadlessGame.Create("8667715887436237");
            manager.StartMultiplayerGame(running);
            string path = Path.Combine(folder.FullName, "future.save");
            File.WriteAllText(path, invalid);
            Viewer viewer = null;
            Assert.IsFalse(manager.LoadGame(path, null, null, ref viewer));
            Assert.AreSame(running, manager.GetCurrentGame());
            Assert.IsFalse(manager.SaveCurrentGame(path));
            Assert.AreEqual(invalid, File.ReadAllText(path));
        }
        finally
        {
            manager.CloseGame();
            folder.Delete(true);
        }
    }
}
