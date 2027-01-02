using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class TribockPlaygroundTests
{
    internal static Building AddFortress(Game game, Player owner)
    {
        var enemy = game.GetPlayer(1 - owner.Index);
        uint site = game.Map.Geometry.Where(p => game.CanBuildBuilding(p, Building.Type.Fortress, owner))
            .MaxBy(p => game.Map.Distance(p, enemy.CastlePosition));
        var fortress = game.PlaceBuilding(site, Building.Type.Fortress, owner);
        Assert.IsNotNull(fortress);
        Assert.IsFalse(game.CanAddTribock(owner), "A construction site grants no additional wagon");
        while (!fortress.IsDone) fortress.BuildProgress();
        Assert.IsTrue(game.CanAddTribock(owner), "One more wagon when construction finishes");
        return fortress;
    }

    internal static Building AddWarehouse(Game game, Player owner)
    {
        var road = new Road();
        road.Start(game.Map.MoveDownRight(owner.CastlePosition));
        for (int i = 0; i < 4; ++i) road.Extend(game.Map, Direction.Down);
        uint site = game.Map.MoveUpLeft(road.EndPosition);
        Assert.IsTrue(game.CanBuildBuilding(site, Building.Type.Stock, owner), "Warehouse site");
        var store = game.PlaceBuilding(site, Building.Type.Stock, owner);
        Assert.IsNotNull(store);
        Assert.IsFalse(game.CanAddTribock(owner), "A construction site grants no additional wagon");
        for (int i = 0; i < 1500 && !store.IsDone; ++i) store.BuildProgress();
        Assert.IsTrue(store.IsDone);
        store.Update(game.Tick);
        Assert.IsTrue(store.HasInventory());
        Assert.AreEqual(store.Index, store.Inventory.Building);
        Assert.IsFalse(game.CanAddTribock(owner), "A completed warehouse grants no wagon");
        Assert.IsTrue(game.BuildRoad(road, owner), "Warehouse road");
        return store;
    }

    [TestMethod]
    public void TwoLoadedTribocksOnLargeFreeMap()
    {
        const string seed = "8667715887436237";
        var other = PlayerInfo.Create(1, PlayerFace.Frollin, 4, 0);
        other.Rules = RivalRules.PeacefulWithin(1);
        var info = new GameInfo(new Wimpeltal.Random(seed), 5,
            [PlayerInfo.Create(0, PlayerFace.You, 40, 40), other]);
        var game = info.Instantiate(null, null, new Wimpeltal.Random(seed));
        try
        {
            var map = game.Map;
            var you = game.GetPlayer(0);
            var foe = game.GetPlayer(1);
            uint origin = 0;
            uint At(int x, int y) => map.PositionAdd(origin, x, y);
            string Coords(uint at) => $"({map.PositionColumn(at)}, {map.PositionRow(at)})";
            var locations = map.Geometry.Where(p =>
                map.PositionColumn(p) > 12 && map.PositionColumn(p) < map.Columns - 16 &&
                map.PositionRow(p) > 12 && map.PositionRow(p) < map.Rows - 16 &&
                game.CanBuildCastle(p, you) && game.CanBuildCastle(map.PositionAdd(p, 10, 5), foe));
            int Score(uint p)
            {
                int score = 0;
                for (int y = -3; y <= 8; ++y)
                for (int x = -2; x <= 12; ++x)
                {
                    uint at = map.PositionAdd(p, x, y);
                    if (!map.TypesWithin(at, Map.Terrain.Grass0, Map.Terrain.Grass3)) return -10000;
                    if (map.GetObject(at) == Map.Object.None) ++score;
                    score -= Math.Abs((int)map.GetHeight(p) - (int)map.GetHeight(at));
                }
                return score;
            }
            origin = locations.OrderByDescending(Score).First();
            Assert.IsTrue(Score(origin) > -10000, Coords(origin));
            for (int y = -2; y <= 8; ++y)
            for (int x = 1; x <= 11; ++x)
                map.SetObject(At(x, y), Map.Object.None, 0);
            uint castle = At(10, 5), yard = At(4, 0), flag = At(5, 1);
            Assert.IsTrue(game.BuildCastle(origin, you));
            Assert.IsTrue(game.BuildCastle(castle, foe));
            foe.SetCastleKnightsWanted(1);
            var enemyStock = game.GetBuildingAtPosition(castle).Inventory;
            enemyStock.SetCountOf(Resource.Type.Sword, 0);
            enemyStock.SetCountOf(Resource.Type.Shield, 0);
            foreach (var reserve in game.UnassignedKnights(1).Skip(1).ToArray())
            {
                enemyStock.CallInternal(reserve);
                game.RemoveKnight(reserve);
                reserve.InitGeneric(enemyStock);
                foe.IncreaseSerfCount(Serf.Type.Generic);
                enemyStock.SerfComeBack();
                enemyStock.SerfIdleInStock(reserve);
            }
            you.SetCastleKnightsWanted(2);
            var stock = game.GetBuildingAtPosition(origin).Inventory;
            foreach (var item in new[] { Resource.Type.Stone, Resource.Type.Plank, Resource.Type.Steel,
                Resource.Type.Sword, Resource.Type.Shield })
                stock.SetCountOf(item, 75);
            game.SetSpeed(10);
            void Until(Func<bool> condition, string message)
            {
                for (int i = 0; i < 2400 && !condition(); ++i) game.Update();
                Assert.IsTrue(condition(), message);
            }
            Until(() => game.GetBuildingAtPosition(origin).IsDone && game.GetBuildingAtPosition(castle).IsDone, "Castles");
            var road = new Road();
            road.Start(At(1, 1));
            for (int i = 0; i < 4; ++i) road.Extend(map, Direction.Right);
            Assert.IsTrue(game.BuildFlag(flag, you), "Flag");
            Assert.IsTrue(game.BuildRoad(road, you), "Road");
            Tribock Cart(uint tile)
            {
                Assert.IsTrue(game.SiegeOrder(you, 0, yard, 0), "Yard");
                var t = game.Tribocks.Last();
                t.Works = null;
                t.Phase = SiegePhase.Idle;
                t.Position = tile;
                t.FinishedAt = game.GameTime;
                t.AutoWatch = false;
                t.GuardTarget = 3;
                t.Stones = Tribock.Capacity;
                Assert.IsTrue(t.CanStand(tile), Coords(tile));
                return t;
            }
            var warehouse = AddWarehouse(game, you);
            AddFortress(game, you);
            var first = Cart(At(3, -1));
            Assert.IsFalse(game.SiegeOrder(you, 0, yard, 0));
            var fortress = AddFortress(game, you);
            var second = Cart(At(5, 3));
            Assert.IsFalse(game.SiegeOrder(you, 0, yard, 0));
            Assert.AreEqual(flag, game.Depots.Single().Position, "Depot");
            Until(() => first.Guards == 3 && second.Guards == 3 && game.Depots.Single().Stones == 6, "Watch and supply");
            var wood = map.Geometry.Where(p => map.Distance(p, first.Position) is >= 4 and <= 12 &&
                map.Distance(p, second.Position) is >= 4 and <= 12 && map.Distance(p, castle) >= 3 &&
                game.CanBuildBuilding(p, Building.Type.Forester, foe)).OrderBy(p => map.Distance(p, At(8, 8))).First();
            var targets = new[] { (At(7, -1), Building.Type.Mill), (At(9, 0), Building.Type.Lumberjack),
                (wood, Building.Type.Forester) };
            foreach (var (pos, type) in targets)
            {
                Assert.IsTrue(map.GetOwner(pos) == foe.Index && game.CanBuildBuilding(pos, type, foe), Coords(pos));
                var site = game.PlaceBuilding(pos, type, foe);
                Assert.IsNotNull(site);
                while (!site.IsDone) site.BuildProgress();
                Assert.IsTrue(first.CanFireAt(pos) && second.CanFireAt(pos), type.ToString());
            }
            var construction = map.Geometry.Where(p => first.CanStand(p) &&
                map.Distance(p, first.Position) is >= 4 and <= 12 &&
                map.Distance(p, second.Position) is >= 4 and <= 12 &&
                map.Distance(p, castle) >= 3 && targets.All(t => map.Distance(t.Item1, p) >= 3) &&
                game.CanBuildBuilding(p, Building.Type.Lumberjack, foe))
                .OrderBy(p => map.Distance(p, At(11, 8))).First();
            var scaffold = game.PlaceBuilding(construction, Building.Type.Lumberjack, foe);
            Assert.IsNotNull(scaffold);
            scaffold.BuildProgress();
            Assert.IsFalse(scaffold.IsDone);
            Assert.IsTrue(first.TargetsInRange().Contains(construction) && second.TargetsInRange().Contains(construction));
            Assert.IsTrue(first.CanFireAt(castle) && second.CanFireAt(castle));
            Assert.IsNotNull(first.Path(At(5, -1)));
            Assert.IsNotNull(second.Path(At(6, 4)));
            Assert.AreEqual(0, first.AvailableAttackers(1));
            game.SetSpeed(1);
            using var stream = new MemoryStream();
            GameSave.Write(stream, game);
            if (Environment.GetEnvironmentVariable("WIMPELTAL_TRIBOCK_PAIR") is { Length: > 0 } path)
            {
                File.WriteAllBytes(path, stream.ToArray());
                File.WriteAllLines(Path.ChangeExtension(path, ".txt"),
                    [$"Hauptburg {Coords(origin)}, Lager {Coords(warehouse.Position)}, Steinlager {Coords(flag)}, Baustelle {Coords(construction)}",
                    $"Triböcke {Coords(first.Position)} und {Coords(second.Position)}",
                    $"Ziele {Coords(castle)}, {string.Join(", ", targets.Select(t => Coords(t.Item1)))}"]);
            }
            stream.Position = 0;
            var loaded = HeadlessGame.Load(stream);
            try
            {
                Assert.AreEqual(2, loaded.Tribocks.Count);
                Assert.IsTrue(loaded.GetBuildingAtPosition(warehouse.Position).HasInventory());
                Assert.IsFalse(loaded.CanAddTribock(loaded.GetPlayer(0)));
                Assert.IsTrue(loaded.Tribocks.All(t => t.Guards == 3 && t.Stones == 6 && t.Phase == SiegePhase.Idle));
                loaded.Resume();
                loaded.SetSpeed(10);
                var test = loaded.Tribocks.First();
                Assert.IsTrue(test.Deploy());
                Assert.IsFalse(test.Stop());
                for (int tick=0; tick<500 && test.Phase!=SiegePhase.Ready; ++tick) loaded.Update();
                Assert.IsTrue(loaded.SiegeOrder(loaded.GetPlayer(0),7,test.Index,0));
                Assert.IsFalse(test.Stop());
                for (int tick=0; tick<500 && test.Phase!=SiegePhase.Idle; ++tick) loaded.Update();
                Assert.IsTrue(test.Aim(construction));
                for (int tick = 0; tick < 600 && (test.Phase != SiegePhase.Ready || loaded.SiegeShots.Count > 0); ++tick)
                    loaded.Update();
                Assert.IsFalse(loaded.GetBuildingAtPosition(construction) is { IsBurning:false });
                Assert.AreEqual(5, test.Stones);
                var target = loaded.GetBuildingAtPosition(castle);
                foreach (var t in loaded.Tribocks)
                    Assert.IsTrue(t.Aim(castle), $"Wagon {t.Index}");
                for (int volley = 0; volley < 4; ++volley)
                {
                    for (int tick = 0; tick < 600 && !target.IsBurning && target.SiegeDamage < 2*(volley+1); ++tick)
                        loaded.Update();
                    Assert.IsTrue(loaded.Tribocks.All(t => !t.UnderAttack(1)));
                    if (volley == 0) Assert.AreEqual(2, target.SiegeDamage);
                }
                Assert.IsTrue(target.IsBurning);
            }
            finally { loaded.Close(); }

            // Damage the original world only, keeping the exported rehearsal intact.
            Assert.IsTrue(game.DemolishBuilding(fortress.Position, you));
            Assert.IsTrue(fortress.IsBurning);
            using var loss = new MemoryStream();
            GameSave.Write(loss, game);
            loss.Position = 0;
            var reduced = HeadlessGame.Load(loss);
            try
            {
                var owner = reduced.GetPlayer(0);
                Assert.AreEqual(2, reduced.Tribocks.Count);
                Assert.IsTrue(reduced.Tribocks.All(t => t.Guards == 3 && t.Stones == 6));
                Assert.IsTrue(reduced.SiegeOrder(owner, 8, second.Index, 0));
                Assert.IsFalse(reduced.SiegeOrder(owner, 0, yard, 0), "A burning fortress grants no second slot");
                reduced.Tribocks.Single().Ignite(1);
                Assert.IsTrue(reduced.SiegeOrder(owner, 0, yard, 0), "Replace a burning wagon");
                Assert.IsFalse(reduced.CanAddTribock(owner));
            }
            finally { reduced.Close(); }
        }
        finally { game.Close(); }
    }
}
