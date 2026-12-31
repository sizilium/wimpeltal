using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void BeerInsertedOnceIntoCustomFormatThreePriorities()
    {
        using var file = typeof(SaveFormatTests).Assembly.GetManifestResourceStream("format-3.save.gz");
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(zip, Encoding.Latin1);
        var ranks = Enumerable.Range(1, 26).Reverse().ToArray();
        string text = Regex.Replace(reader.ReadToEnd(), @"(?m)^(  (?:flag|inventory)_prio = )[0-9,]+",
            match => match.Groups[1].Value + string.Join(",", ranks));
        using var input = new MemoryStream(Encoding.Latin1.GetBytes(text));
        var loaded = HeadlessGame.Load(input);
        try
        {
            var owner = loaded.Players.Single();
            var flags = owner.GetFlagPriorities();
            var inventory = owner.GetInventoryPriorities();
            for (int i = 0; i < ranks.Length; i++)
            {
                Assert.AreEqual(ranks[i] < 3 ? ranks[i] : ranks[i] + 1, (int)flags[i]);
                Assert.AreEqual(ranks[i] < 9 ? ranks[i] : ranks[i] + 1, (int)inventory[i]);
            }
            Assert.AreEqual(3, (int)flags[Resource.Type.Beer]);
            Assert.AreEqual(9, (int)inventory[Resource.Type.Beer]);
            owner.MoveTransportItemPriority(true, true, flags, Resource.Type.Beer);
            owner.MoveTransportItemPriority(false, true, inventory, Resource.Type.Beer);
            var resumed = ReloadGame(loaded);
            try
            {
                var player = resumed.Players.Single();
                for (int i = 0; i <= (int)Resource.Type.Beer; i++)
                {
                    Assert.AreEqual(flags[i], player.GetFlagPriorities()[i]);
                    Assert.AreEqual(inventory[i], player.GetInventoryPriorities()[i]);
                }
            }
            finally { resumed.Close(); }
        }
        finally { loaded.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void WaitingBakerWithoutSavedWorkplaceCanVisitAndReturn()
    {
        var scene = new Scenario();
        var game = scene.Game;
        try
        {
            var tavern = scene.PlaceReady(28, 24, Building.Type.Tavern);
            var bakery = scene.PlaceReady(32, 24, Building.Type.Baker);
            scene.LinkToCastle(tavern);
            scene.LinkBuildings(tavern, bakery);
            scene.Castle.Inventory.SetCountOf(Resource.Type.Flour, 0);
            scene.Advance(300, () => bakery.AssignedWorker?.SerfState == Serf.State.Baking);
            Assert.AreEqual(Serf.State.Baking, bakery.AssignedWorker?.SerfState);
            using var save = new MemoryStream();
            GameSave.Write(save, game);
            // Reproduce a missing link even after a legacy game has been saved again.
            string text = Regex.Replace(Encoding.Latin1.GetString(save.ToArray()), @"(?m)^  assigned_worker = \d+\r?\n", "");
            using var input = new MemoryStream(Encoding.Latin1.GetBytes(text));
            var loaded = HeadlessGame.Load(input);
            try
            {
                var home = loaded.GetBuilding(bakery.Index);
                var pub = loaded.GetBuilding(tavern.Index);
                var baker = loaded.GetSerf(bakery.AssignedWorker.Index);
                Assert.IsNull(home.AssignedWorker);
                pub.SetInitialResourcesInStock(0, 1);
                loaded.SetSpeed(10);
                uint until = loaded.GameTime + 200;
                while (loaded.GameTime < until && (baker.TavernBonusSeconds == 0 || baker.IsVisitingTavern))
                    loaded.Update();
                Assert.IsTrue(baker.TavernBonusSeconds > 0);
                Assert.AreSame(baker, home.AssignedWorker);
                Assert.AreEqual(Serf.State.Baking, baker.SerfState);
                Assert.AreEqual(home.Position, baker.Position);
                Assert.AreEqual(0u, pub.GetResourceCountInStock(0));
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }
}
