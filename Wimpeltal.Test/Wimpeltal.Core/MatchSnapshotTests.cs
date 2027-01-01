using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Wimpeltal;

namespace Wimpeltal.Test;

/// <summary>
/// A world snapshot replaces the replay of a shared match. It must be exact:
/// the same bytes after loading and the same checksums from there on.
/// </summary>
[TestClass, DoNotParallelize]
public class MatchSnapshotTests
{
    sealed class Recording
    {
        readonly JsonElement data;
        readonly (int Tick, int Seat, uint[] Command)[] events;

        internal Recording()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            string file = null;
            for (; folder != null && !File.Exists(file); folder = folder.Parent)
                file = Path.Combine(folder.FullName, "Wimpeltal.Test", "Fixtures", "Saves", "coop-2.3.173.json");
            if (!File.Exists(file)) file = Path.Combine(SourceFolder(), "Fixtures", "Saves", "coop-2.3.173.json");
            data = JsonDocument.Parse(File.ReadAllText(file)).RootElement;
            events = [.. data.GetProperty("events").EnumerateArray().Select(e =>
                (e[0].GetInt32(), e[1].GetInt32(), JsonSerializer.Deserialize<uint[]>(e[2].GetString())))];
        }

        static string SourceFolder([System.Runtime.CompilerServices.CallerFilePath] string path = "") =>
            Path.GetDirectoryName(Path.GetDirectoryName(path));

        int[] Setup(string name, int index)
        {
            var setup = data.GetProperty("setup");
            return (setup.ValueKind == JsonValueKind.Object ? setup.GetProperty(name) : setup[index]).Deserialize<int[]>();
        }

        internal OnlineMatch Fresh(int seat) => OnlineMatch.Create(seat, data.GetProperty("seed").GetString(), null, null,
            data.GetProperty("humans").GetInt32(), data.GetProperty("ai").GetInt32(), data.GetProperty("mapSize").GetInt32(),
            Setup("supplies", 0), Setup("skills", 1), data.GetProperty("ruleset").GetInt32(), true);

        internal void Play(OnlineMatch match, int until)
        {
            int from = match.Tick;
            foreach (var (tick, seat, command) in events.Where(e => e.Tick > from && e.Tick <= until))
            {
                match.Advance(tick - match.Tick);
                match.Apply(seat, command);
            }
            match.Advance(until - match.Tick);
        }
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(41)]
    [DataRow(42)]
    [DataRow(43)]
    [DataRow(44)]
    [DataRow(45)]
    [DataRow(46)]
    [DataRow(47)]
    [DataRow(48)]
    [DataRow(49)]
    [DataRow(50)]
    [DataRow(51)]
    [DataRow(52)]
    [DataRow(53)]
    [DataRow(54)]
    [DataRow(55)]
    [DataRow(56)]
    [DataRow(57)]
    [DataRow(58)]
    [DataRow(61)]
    [DataRow(62)]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(66)]
    [DataRow(67)]
    [DataRow(68)]
    [DataRow(69)]
    [DataRow(70)]
    [DataRow(71)]
    [DataRow(72)]
    public void GallerySupportFollowsTheOriginalRoom(int ruleset)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null, ruleset: ruleset);
        var host = Create(0);
        host.Advance(100);
        var guest = Create(1);
        Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(host)));
        Assert.AreEqual(ruleset >= 41, guest.Game.RulesV41);
        Assert.AreEqual(ruleset >= 43, guest.Game.RulesV43);
        Assert.AreEqual(ruleset >= 44, guest.Game.RulesV44);
        Assert.AreEqual(ruleset >= 45, guest.Game.RulesV45);
        Assert.AreEqual(ruleset >= 46, guest.Game.RulesV46);
        Assert.AreEqual(ruleset >= 47, guest.Game.RulesV47);
        Assert.AreEqual(ruleset >= 48, guest.Game.RulesV48);
        Assert.AreEqual(ruleset >= 49, guest.Game.RulesV49);
        Assert.AreEqual(ruleset >= 50, guest.Game.RulesV50);
        Assert.AreEqual(ruleset >= 51, guest.Game.RulesV51);
        Assert.AreEqual(ruleset >= 52, guest.Game.RulesV52);
        Assert.AreEqual(ruleset >= 53, guest.Game.RulesV53);
        Assert.AreEqual(ruleset >= 54, guest.Game.RulesV54);
        Assert.AreEqual(ruleset >= 55, guest.Game.RulesV55);
        Assert.AreEqual(ruleset >= 56, guest.Game.RulesV56);
        Assert.AreEqual(ruleset >= 57, guest.Game.RulesV57);
        Assert.AreEqual(ruleset >= 58, guest.Game.RulesV58);
        Assert.AreEqual(ruleset >= 62, guest.Game.DirectGrading);
        Assert.AreEqual(ruleset >= 63, guest.Game.RulesV63);
        Assert.AreEqual(ruleset >= 64, guest.Game.RulesV64);
        Assert.AreEqual(ruleset >= 65, guest.Game.RulesV65);
        Assert.AreEqual(ruleset >= 66, guest.Game.RulesV66);
        Assert.AreEqual(ruleset >= 67, guest.Game.RulesV67);
        Assert.AreEqual(ruleset >= 68, guest.Game.RulesV68);
        Assert.AreEqual(ruleset >= 69, guest.Game.RulesV69);
        Assert.AreEqual(ruleset >= 70, guest.Game.RulesV70);
        Assert.AreEqual(ruleset >= 71, guest.Game.RulesV71);
        Assert.AreEqual(ruleset >= 72, guest.Game.Map.Geometry.Square);
        foreach (var match in new[] { host, guest })
        {
            Assert.IsTrue(match.Apply(0, [1, match.Sites[0]]));
            var player = match.Game.GetPlayer(0);
            Assert.AreEqual(ruleset >= 44 ? 30u : 3u, player.TotalKnightCount);
            Assert.AreEqual(60u, player.TotalKnightCount + player.KnightEquipmentSets());
        }
        host.Advance(100);
        guest.Advance(100);
        Assert.AreEqual(host.Checksum(), guest.Checksum());
        host.Game.Close();
        guest.Game.Close();
    }

    [TestMethod]
    [DataRow(54)]
    [DataRow(55)]
    [DataRow(56)]
    [DataRow(57)]
    public void RivalHistoryIsSharedOnlyInNewRooms(int ruleset)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null, ai: 1, ruleset: ruleset);
        var host = Create(0);
        var guest = Create(1);
        try
        {
            host.Advance(2000);
            string before = host.Checksum();
            byte[] original = MatchSnapshot.Write(host);
            if (ruleset == 54) Assert.AreEqual("46c2c0f1f9736963", before);
            var ai = host.Game.GetPlayer(2).Persona;
            var human = host.Game.GetPlayer(0).Persona;
            ai.LostPost = 87; ai.LostAt = 5;
            ai.PreviousPost = 43; ai.PreviousAt = 3;
            ai.BorderPost = 28; ai.BorderAt = 2;
            Assert.AreEqual(ruleset == 54, host.Checksum() == before);
            string withoutLetter = host.Checksum();
            human.LastLetter = 7; human.LetterCount = 1; human.LetterVariants = 16;
            Assert.AreEqual(ruleset == 54, host.Checksum() == withoutLetter);
            human.Greeting = 19; human.Outpost = 11; human.LetterCount = 3;
            string previousGreeting = host.Checksum();
            human.Greeting = 20;
            Assert.AreEqual(ruleset == 54, host.Checksum() == previousGreeting);
            byte[] state = MatchSnapshot.Write(host);
            if (ruleset == 54) CollectionAssert.AreEqual(original, state);
            Assert.IsTrue(MatchSnapshot.Restore(guest, state));
            var memory = guest.Game.GetPlayer(2).Persona;
            var inbox = guest.Game.GetPlayer(0).Persona;
            Assert.AreEqual(ruleset == 54 ? (0u, 0u, 0u, 0u, 0u, 0u) : (87u, 5u, 43u, 3u, 28u, 2u),
                (memory.LostPost, memory.LostAt, memory.PreviousPost, memory.PreviousAt, memory.BorderPost, memory.BorderAt));
            Assert.AreEqual(ruleset == 54 ? (0u, 0u, 0u, 0u, 0u) : (7u, 3u, 16u, 20u, 11u),
                (inbox.LastLetter, inbox.LetterCount, inbox.LetterVariants, inbox.Greeting, inbox.Outpost));
            CollectionAssert.AreEqual(state, MatchSnapshot.Write(guest));
            for (int step = 0; step < 4; ++step)
            {
                host.Advance(500);
                guest.Advance(500);
                Assert.AreEqual(host.Checksum(), guest.Checksum());
            }
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod]
    [DataRow(55)]
    [DataRow(56)]
    [DataRow(57)]
    public void JoiningArcherKeepsTheAttackOrder(int ruleset)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null, ai: 1, ruleset: ruleset);
        var host = Create(0);
        var guest = Create(1);
        try
        {
            host.Advance(2000);
            var knight = host.Game.Serfs.First(k => k.IsKnight);
            long order = ((long)host.Game.SimulationTicks << 32) | knight.Index;
            string before = host.Checksum();
            byte[] previous = MatchSnapshot.Write(host);
            knight.AssaultOrder = order;
            Assert.AreEqual(ruleset == 55, before == host.Checksum());
            byte[] state = MatchSnapshot.Write(host);
            if (ruleset == 55) CollectionAssert.AreEqual(previous, state);
            Assert.IsTrue(MatchSnapshot.Restore(guest, state));
            Assert.AreEqual(ruleset >= 56 ? order : 0L, guest.Game.GetSerf(knight.Index).AssaultOrder);
            CollectionAssert.AreEqual(state, MatchSnapshot.Write(guest));
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, DataRow(53), DataRow(68), DataRow(69), DataRow(70), DataRow(71)]
    public void ReserveTrainingSurvivesJoiningFromAnotherSeat(int ruleset)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null, ruleset: ruleset);
        var host = Create(0);
        var guest = Create(1);
        try
        {
            Assert.IsTrue(host.Apply(0, [1, host.Sites[0]]));
            host.Advance(2500);
            var player = host.Game.GetPlayer(0);
            var stock = host.Game.StandingCastle(player).Inventory;
            stock.SetCountOf(Resource.Type.Bow, 2);
            stock.SetCountOf(Resource.Type.ArrowBundle, 2);
            string before = host.Checksum();
            Assert.IsTrue(host.Apply(0, [38, 2]));
            Assert.AreNotEqual(before, host.Checksum());
            for (int i = 0; i < 300 && !(player.BowReserveCount == 1 && player.BowReserveTraining); ++i)
                host.Advance(100);
            Assert.IsTrue(player.BowReserveTraining);
            var world = MatchSnapshot.Write(host);
            Assert.IsTrue(MatchSnapshot.Restore(guest, world));
            var resumed = guest.Game.GetPlayer(0);
            Assert.AreEqual(2, resumed.BowReserveTarget);
            Assert.AreEqual(1, resumed.BowReserveCount);
            Assert.AreEqual(player.bowReserveSeconds, resumed.bowReserveSeconds);
            CollectionAssert.AreEqual(world, MatchSnapshot.Write(guest));
            host.Advance(5000);
            guest.Advance(5000);
            Assert.AreEqual(2, resumed.BowReserveCount);
            Assert.AreEqual(host.Checksum(), guest.Checksum());
            if (ruleset >= 68)
            {
                host.Advance(14000);
                var trained = MatchSnapshot.Write(host);
                guest.Game.Close();
                guest = Create(1);
                Assert.IsTrue(MatchSnapshot.Restore(guest, trained));
                Assert.AreEqual(ruleset >= 69 ? 2 : 0, guest.Game.GetPlayer(0).returnedBows.Count);
                Assert.AreEqual(host.Checksum(), guest.Checksum());
                CollectionAssert.AreEqual(trained, MatchSnapshot.Write(guest));
            }
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, DataRow(48), DataRow(49), DataRow(50)]
    public void ReturningArcherKeepsHisPaceWhenAnotherSeatResumes(int ruleset)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null, ruleset: ruleset);
        var host = Create(0);
        var guest = Create(1);
        var game = host.Game;
        Assert.IsTrue(host.Apply(0, [1, host.Sites[0]]));
        host.Advance(2500);
        var castle = game.GetBuildingAtPosition(host.Sites[0]);
        Assert.IsTrue(castle.TryBuildBowTower());
        host.Advance(12000);
        Assert.IsTrue(castle.AddArcher());
        var archer = castle.Archers.Single();
        uint gate = game.Map.MoveDownRight(castle.Position);
        archer.Restore(new SaveReaderTextValue($"{castle.Position},{gate},0,0,{game.SimulationTicks - 100},0,0,0,6,0,0"),
            credit: ruleset >= 49 ? 80 : 0);
        Assert.IsTrue(archer.Returning);
        Assert.AreEqual(ruleset >= 49 ? 239 : 256, archer.StepTicks);
        var snapshot = MatchSnapshot.Write(host);
        Assert.IsTrue(MatchSnapshot.Restore(guest, snapshot));
        var resumed = guest.Game.GetBuilding(castle.Index).Archers.Single();
        Assert.AreEqual(archer.Progress, resumed.Progress);
        CollectionAssert.AreEqual(snapshot, MatchSnapshot.Write(guest));
        host.Advance(500);
        guest.Advance(500);
        Assert.IsTrue(resumed.AtHome);
        Assert.AreEqual(host.Checksum(), guest.Checksum());
        host.Game.Close();
        guest.Game.Close();
    }

    [TestMethod]
    public void AnotherSeatContinuesExactlyFromTheSnapshot()
    {
        var recording = new Recording();
        var original = recording.Fresh(0);
        recording.Play(original, 40000);
        var world = MatchSnapshot.Write(original);
        var loaded = recording.Fresh(1);
        Assert.IsTrue(MatchSnapshot.Restore(loaded, world));
        Assert.AreEqual(40000, loaded.Tick);
        CollectionAssert.AreEqual(world, MatchSnapshot.Write(loaded));
        foreach (int tick in new[] { 40500, 45000, 60000 })
        {
            recording.Play(original, tick);
            recording.Play(loaded, tick);
            Assert.AreEqual(original.Checksum(), loaded.Checksum(), $"tick {tick}");
        }
    }

    // Loading a save of an earlier release: the host switches the current rules on.
    [TestMethod]
    public void SavedMatchTakesOverTheCurrentRules()
    {
        var recording = new Recording();
        var host = recording.Fresh(0);
        var guest = recording.Fresh(1);
        recording.Play(host, 40000);
        recording.Play(guest, 40000);
        var before = MatchSnapshot.Write(host);
        Assert.IsFalse(host.Game.RulesV33);
        guest.QueueCurrentRules();
        Assert.AreEqual(0, guest.Pending.Count);
        host.QueueCurrentRules();
        host.QueueCurrentRules();
        CollectionAssert.AreEqual(new uint[] { 33, 40 }, host.Pending.Single());
        Assert.IsFalse(host.Apply(1, [33, 40]));
        Assert.IsFalse(host.Apply(0, [33, 41]));
        Assert.IsFalse(host.Apply(0, [33, 43]));
        Assert.IsFalse(host.Apply(0, [23, 5, 0]));
        foreach (var match in new[] { host, guest })
        {
            // By way of 36, as a match saved with 2.3.179 has it.
            Assert.IsTrue(match.Apply(0, [33, 36]));
            Assert.IsFalse(match.Apply(0, [33, 36]) || match.Game.SupplyRules);
            Assert.IsTrue(match.Apply(0, [33, 37]));
            Assert.IsFalse(match.Apply(0, [33, 37]) || match.Game.StoreRules);
            Assert.IsTrue(match.Apply(0, [33, 38]));
            Assert.IsFalse(match.Apply(0, [33, 38]) || match.Game.RulesV39);
            Assert.IsTrue(match.Apply(0, [33, 39]));
            Assert.IsFalse(match.Apply(0, [33, 39]) || match.Game.RulesV40);
            Assert.IsTrue(match.Apply(0, [33, 40]));
            Assert.IsFalse(match.Apply(0, [33, 40]) || match.Apply(0, [33, 39]) || match.Apply(0, [33, 38]) || match.Apply(0, [33, 37]) || match.Apply(0, [33, 36]));
            Assert.IsTrue(match.Apply(0, [23, 5, 6550]));
        }
        recording.Play(host, 45000);
        recording.Play(guest, 45000);
        Assert.AreEqual(host.Checksum(), guest.Checksum());

        // A device that joins later has only the first rules of the match and the world.
        var late = recording.Fresh(1);
        Assert.IsTrue(MatchSnapshot.Restore(late, MatchSnapshot.Write(host)));
        Assert.IsTrue(late.Game.RulesV33 && late.Game.PriorityTrade && late.Game.BurnSiteRules && late.Game.MerchantFlagRules && late.Game.SupplyRules && late.Game.StoreRules && late.Game.RulesV39 && late.Game.RulesV40);
        Assert.IsFalse(late.Game.RulesV43);
        Assert.AreEqual(6550u, late.Game.GetPlayer(0).BeerMilitary);
        var earlier = recording.Fresh(1);
        Assert.IsTrue(MatchSnapshot.Restore(earlier, before));
        Assert.IsFalse(earlier.Game.RulesV33 || earlier.Game.BurnSiteRules || earlier.Game.MerchantFlagRules || earlier.Game.SupplyRules);
        foreach (int tick in new[] { 50000, 60000 })
        {
            recording.Play(host, tick);
            recording.Play(late, tick);
            Assert.AreEqual(host.Checksum(), late.Checksum(), $"tick {tick}");
        }
    }

    // A stored world of an earlier release (WIMPELTAL_OLD_WORLD) that must stay readable.
    [TestMethod]
    public void WorldOfAnEarlierReleaseStaysReadable()
    {
        if (Environment.GetEnvironmentVariable("WIMPELTAL_OLD_WORLD") is not { Length: > 0 } file)
        {
            Assert.Inconclusive("Set WIMPELTAL_OLD_WORLD to a stored world.");
            return;
        }
        var match = new Recording().Fresh(0);
        using var packed = new System.IO.Compression.GZipStream(File.OpenRead(file), System.IO.Compression.CompressionMode.Decompress);
        using var world = new MemoryStream();
        packed.CopyTo(world);

        // Use the real header, tick and checksum. A hard-coded offset into
        // the checksum allowed this opt-in test to miss the first fields.
        Assert.IsTrue(MatchSnapshot.Restore(match, world.ToArray()), "Earlier recording must resume with the same checksum.");
    }

    [TestMethod]
    public void DamagedOrForeignSnapshotsAreRefusedWithoutAnException()
    {
        var recording = new Recording();
        var original = recording.Fresh(0);
        recording.Play(original, 3000);
        var world = MatchSnapshot.Write(original);
        Assert.IsFalse(MatchSnapshot.Restore(recording.Fresh(1), []));
        Assert.IsFalse(MatchSnapshot.Restore(recording.Fresh(1), world[..(world.Length / 2)]));
        var random = new System.Random(7);
        int refused = 0;
        for (int i = 0; i < 12; i++)
        {
            var broken = (byte[])world.Clone();
            for (int n = 0; n < 40; n++) broken[random.Next(broken.Length)] ^= (byte)random.Next(1, 256);
            if (!MatchSnapshot.Restore(recording.Fresh(1), broken)) refused++;
        }
        Assert.AreEqual(12, refused);
    }

    // Written by 2.4.10. A new field of the engine that the picture alone needs
    // belongs into MatchSnapshot.Local, else every stored match is replayed in full.
    [TestMethod]
    public void WorldOfTheReleaseBeforeStaysReadable()
    {
        using var file = typeof(MatchSnapshotTests).Assembly.GetManifestResourceStream("world-2.4.10.bin.gz");
        using var unpacked = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        unpacked.CopyTo(bytes);
        var match = OnlineMatch.Create(0, "8667715887436237", null, null, 2, 2, 3, [30, 30, 30, 30], [35, 35], 71, false, 1, 1, true, [1, 2], [4, 5]);
        Assert.IsTrue(MatchSnapshot.Restore(match, bytes.ToArray()));
        Assert.AreEqual(60000, match.Tick);
        Assert.AreEqual("cdf18922d370c3ba", match.Checksum());
    }
}
