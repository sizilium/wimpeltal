using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class TribockDefenceTests
{
    [TestMethod]
    public void DefendTheCastleBySortieOrCounterfire()
    {
        const string seed = "8667715887436237";
        // The red player's one siege order is scripted. No AI sends a second
        // attack or gives the defenders a head start during scene preparation.
        var info = new GameInfo(new Wimpeltal.Random(seed), 5,
            [PlayerInfo.Create(0, PlayerFace.You, 40, 40), PlayerInfo.Create(1, PlayerFace.YouRed, 40, 40)]);
        // The scripted approach and the sortie use the original valley at (13, 94).
        var game = info.Instantiate(null, null, new Wimpeltal.Random(seed), longValleys: false, squareMap: false);
        using var save = new MemoryStream();
        uint castle = game.Map.Position(13, 94);
        try
        {
            var map = game.Map;
            var blue = game.GetPlayer(0);
            var red = game.GetPlayer(1);
            uint At(int x, int y) => map.PositionAdd(castle, x, y);
            for (int y = -2; y <= 8; y++)
            for (int x = 1; x <= 11; x++)
                map.SetObject(At(x, y), Map.Object.None, 0);
            Assert.IsTrue(game.BuildCastle(castle, blue));
            Assert.IsTrue(game.BuildCastle(At(10, 5), red));
            var home = game.GetBuildingAtPosition(castle);
            blue.SetCastleKnightsWanted(2);
            red.SetCastleKnightsWanted(2);
            foreach (var item in new[] { Resource.Type.Stone, Resource.Type.Plank, Resource.Type.Steel,
                Resource.Type.Sword, Resource.Type.Shield })
                home.Inventory.SetCountOf(item, 75);
            game.SetSpeed(10);
            void Until(Func<bool> ready, string message)
            {
                for (int i = 0; i < 2400 && !ready(); ++i) game.Update();
                Assert.IsTrue(ready(), message);
            }
            Until(() => home.IsDone, "Castle");
            Assert.IsTrue(home.TryBuildBowTower());
            Until(() => home.BowCapacity != 0, "Archery tower");
            for (int i = 0; i < home.BowCapacity; i++) Assert.IsTrue(home.AddArcher());
            var road = new Road();
            road.Start(At(1, 1));
            for (int i = 0; i < 4; ++i) road.Extend(map, Direction.Right);
            Assert.IsTrue(game.BuildFlag(At(5, 1), blue));
            Assert.IsTrue(game.BuildRoad(road, blue));
            var enemyRoad = new Road();
            enemyRoad.Start(At(11, 6));
            for (int i = 0; i < 3; ++i) enemyRoad.Extend(map, Direction.Up);
            Assert.IsTrue(game.BuildFlag(At(11, 3), red), "Red flag");
            Assert.IsTrue(game.BuildRoad(enemyRoad, red), "Red road");
            Tribock Cart(Player owner, uint tile)
            {
                Assert.IsTrue(game.SiegeOrder(owner, 0, owner == red ? At(10, 2) : At(4, 0), 0), "Yard");
                var wagon = game.Tribocks.Last();
                wagon.Works = null;
                wagon.Phase = SiegePhase.Idle;
                wagon.Position = tile;
                wagon.FinishedAt = game.GameTime;
                wagon.AutoWatch = false;
                wagon.GuardTarget = owner == red ? 2 : 3;
                wagon.Stones = Tribock.Capacity;
                Assert.IsTrue(wagon.CanStand(tile));
                return wagon;
            }
            TribockPlaygroundTests.AddWarehouse(game, blue);
            TribockPlaygroundTests.AddFortress(game, blue);
            var north = Cart(blue, At(3, -1));
            TribockPlaygroundTests.AddFortress(game, blue);
            var south = Cart(blue, At(5, 3));
            TribockPlaygroundTests.AddFortress(game, red);
            var enemy = Cart(red, At(7, -2));
            Assert.AreEqual(At(5, 1), game.Depots.Single(d => d.Owner == 0).Position);
            Until(() => game.Tribocks.All(t => t.Guards == t.GuardTarget) && game.Depots.Single(d => d.Owner == 0).Stones == 6, "Supplies");
            Assert.IsTrue(north.Deploy() && south.Deploy());
            Until(() => north.Phase == SiegePhase.Ready && south.Phase == SiegePhase.Ready, "Deployment");
            // Leave the player the attack warning, without the earlier stock opening.
            while (blue.HasAnyNotification) blue.PopNotification();
            Assert.IsTrue(enemy.Aim(castle));
            Until(() => enemy.PhaseProgress >= .45f, "Enemy deployment");
            Assert.AreEqual(1, blue.PendingMessages(Notification.IsAlarm));
            Assert.IsTrue(blue.HasNotificationOfType(Notification.Type.UnderSiege));
            game.SetSpeed(1);
            GameSave.Write(save, game);
        }
        finally { game.Close(); }

        foreach (var tactic in new[] { "repair", "sortie", "counterfire" })
        {
            save.Position = 0;
            var loaded = HeadlessGame.Load(save);
            try
            {
                var home = loaded.GetBuildingAtPosition(castle);
                var red = loaded.Tribocks.Single(t => t.Owner == 1);
                var blue = loaded.GetPlayer(0);
                Assert.AreEqual(1, blue.PendingMessages(Notification.IsAlarm));
                Assert.IsTrue(blue.HasNotificationOfType(Notification.Type.UnderSiege));
                Assert.IsTrue(red.AvailableAttackers(0) >= 6);
                var bows = red.EscortCandidates(0, 6).ToArray();
                Assert.AreEqual(4, bows.Length);
                var guns = loaded.Tribocks.Where(t => t.Owner == 0).ToArray();
                Assert.AreEqual(2, guns.Length);
                Assert.IsTrue(guns.All(t => t.Phase == SiegePhase.Ready && t.CanFireAt(red.Position)));
                loaded.Resume();
                loaded.SetSpeed(10);
                if (tactic == "sortie")
                    Assert.IsTrue(loaded.SiegeOrder(blue, 9, red.Index, 6, bows.Select(b => b.Id).ToArray()));
                if (tactic == "counterfire")
                    Assert.IsTrue(loaded.SiegeOrder(blue, 3, guns.First().Index, red.Position));
                uint start = loaded.GameTime;
                bool volley = false;
                for (int i = 0; i < 1800 && home.SiegeDamage == 0 && !red.Burning; i++)
                {
                    loaded.Update();
                    volley |= bows.Any(b => b.Archer.InEngineVolley && !b.Archer.Drawing);
                }
                Console.WriteLine($"{tactic} {loaded.GameTime - start}s");
                if (tactic == "repair")
                {
                    Assert.AreEqual(1, home.SiegeDamage);
                    Assert.AreEqual(1, blue.PendingMessages(Notification.IsAlarm));
                    Assert.IsTrue(loaded.GameTime - start is >= 80 and <= 84);
                    Assert.IsFalse(home.IsBurning);
                    // Repair an isolated hit after the attacker ceases fire.
                    Assert.IsTrue(loaded.SiegeOrder(loaded.GetPlayer(red.Owner), 4, red.Index, 0));
                    Assert.IsTrue(loaded.SiegeOrder(blue, 10, home.Index, castle));
                    for (int i = 0; i < 1600 && home.SiegeDamage > 0; ++i) loaded.Update();
                    Assert.AreEqual(0, home.SiegeDamage);
                }
                else
                {
                    Assert.IsTrue(red.Burning, $"Defence {tactic}, {loaded.GameTime - start}s, {red.Phase} {red.Guards} guards, fighting={red.Fighting}, volley={volley}");
                    Assert.AreEqual(0, home.SiegeDamage);
                    if (tactic == "sortie") Assert.IsTrue(volley, "No arrows fired at the engine");
                }
            }
            finally { loaded.Close(); }
        }
        if (Environment.GetEnvironmentVariable("WIMPELTAL_TRIBOCK_ATTACK") is { Length: > 0 } path)
            File.WriteAllBytes(path, save.ToArray());
    }
}
