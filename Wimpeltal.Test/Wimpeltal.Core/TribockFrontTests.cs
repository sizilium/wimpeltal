using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass]
public class TribockFrontTests
{
    [TestMethod]
    public void ExportAdvancedTribockFront()
    {
        if (Environment.GetEnvironmentVariable("WIMPELTAL_TRIBOCK_FRONT") is not { Length: > 0 } file) return;
        const string seed = "1467715887436237";
        var game = HeadlessGame.Create(seed);
        try
        {
            var a = game.GetPlayer(0);
            var b = game.GetPlayer(1);
            var map = game.Map;
            string XY(uint p) => $"({map.PositionColumn(p)}, {map.PositionRow(p)})";
            // Grow the original economy before staging the batteries with current rules.
            game.RulesV64 = false;
            game.RulesV58 = false;
            game.SetSpeed(10);
            while (game.GameTime < 6400 && game.WinningPlayer < 0) game.Update();
            game.RulesV58 = true;
            foreach (var player in new[] { a, b })
            {
                var ai = player.AI;
                bool Own(uint pos) => map.HasOwner(pos) && map.GetOwner(pos) == player.Index;
                void Add(Building.Type kind, uint count)
                {
                    while (player.GetCompletedBuildingCount(kind) < count)
                    {
                        var routes = ai.LinkRoutes(kind);
                        uint site = map.Geometry.Where(p => Own(p) && game.CanBuildBuilding(p, kind, player))
                            .OrderBy(p => map.Distance(p, player.CastlePosition))
                            .FirstOrDefault(p => ai.CanLinkBuildingSite(p, kind, routes), Global.INVALID_MAPPOS);
                        Assert.IsTrue(site < map.TileCount, $"No {kind} site for {player.Index}");
                        var house = game.PlaceBuilding(site, kind, player);
                        Assert.IsNotNull(house);
                        var flag = game.GetFlag(house.FlagIndex);
                        if (!game.LandSupply(player, flag)) Assert.IsTrue(ai.LinkFlag(flag), $"Link {kind}");
                        while (!house.IsDone) house.BuildProgress();
                        house.Update(game.Tick);
                        Console.WriteLine($"Front {player.Index} {kind} {XY(site)}");
                    }
                }
                Add(Building.Type.Fortress, 4);
                Add(Building.Type.Tower, 1);
                Add(Building.Type.Stock, 2);
                var stock = game.GetBuildingAtPosition(player.CastlePosition).Inventory;
                stock.SetCountOf(Resource.Type.Stone, 80);
            }
            // Let the new garrisons settle their borders before choosing supply flags.
            var enemyAI = b.AI;
            a.InitView(PlayerInfo.PlayerColors[0], PlayerFace.You);
            b.InitView(PlayerInfo.PlayerColors[1], PlayerFace.YouRed);
            a.AI = b.AI = null;
            while (game.GameTime < 7000) game.Update();
            game.RulesV64 = true;
            foreach (var player in new[] { a, b })
            {
                var rival = player == a ? b : a;
                int ToFront(uint pos) => map.Distance(pos, rival.CastlePosition);
                bool Own(uint pos) => map.HasOwner(pos) && map.GetOwner(pos) == player.Index;
                var roads = map.Geometry.Where(p => Own(p) && map.Paths(p) != 0 &&
                    (game.CanDepot(player, p) || game.CanBuildFlag(p, player))).OrderBy(ToFront).ToArray();
                var scout = new Tribock(game, 0, player.Index, player.CastlePosition);
                uint[] line = null;
                uint gate = Global.INVALID_MAPPOS;
                foreach (uint f in roads)
                {
                    var places = new System.Collections.Generic.List<uint>();
                    var tiles = Enumerable.Range(1, 126).Select(i => map.PositionAddSpirally(f, (uint)i))
                        .Where(p => Own(p) && game.WagonGround(p, null) && map.Paths(p) == 0 &&
                            game.StonePath(player.Index, f, p, 6).distance > 0 && scout.TargetsInRange(p).Any() &&
                            DirectionCycleCW.CreateDefault().Any(d => game.WagonStep(p, map.Move(p, d), d, null)))
                        .OrderBy(p => Math.Abs(ToFront(p) - 14)).ThenBy(p => map.Distance(f, p));
                    foreach (var pos in tiles)
                    {
                        if (places.Any(o => map.Distance(pos, o) < 3)) continue;
                        // A parked engine can block the only supply path to another.
                        places.Add(pos);
                        int start = game.Tribocks.Count;
                        foreach (var tile in places) game.Tribocks.Add(new Tribock(game, 0, player.Index, tile));
                        bool supplied = places.All(tile => game.StonePath(player.Index, f, tile, 6).distance > 0);
                        game.Tribocks.RemoveRange(start, places.Count);
                        if (!supplied) places.RemoveAt(places.Count - 1);
                        if (places.Count == 3) break;
                    }
                    if (places.Count < 3) continue;
                    if (!map.HasFlag(f) && !game.BuildFlag(f, player)) continue;
                    if (!game.LandSupply(player, game.GetFlagAtPosition(f)) || !game.SiegeOrder(player, 11, f, 0)) continue;
                    game.Depots.Last().Stones = Tribock.Capacity;
                    gate = f;
                    line = places.ToArray();
                    break;
                }
                Assert.IsNotNull(line, $"No front {player.Index}");
                Console.WriteLine($"Front {player.Index} depot {XY(gate)}");
                foreach (uint pos in line)
                {
                    uint yard = map.Geometry.Where(p => Own(p) && game.CanBuildTribock(player, p) &&
                            !line.Contains(p) && !line.Contains(map.MoveDownRight(p)))
                        .OrderBy(p => map.Distance(p, player.CastlePosition)).FirstOrDefault(Global.INVALID_MAPPOS);
                    Assert.IsTrue(game.SiegeOrder(player, 0, yard, 0), $"Yard {player.Index} at {yard}, fortresses {player.GetCompletedBuildingCount(Building.Type.Fortress)}");
                    // The yard can open a second depot. Keep only the prepared forward depot.
                    uint foot = map.MoveDownRight(yard);
                    if (foot != gate) Assert.IsTrue(game.SiegeOrder(player, 12, foot, 0));
                    var t = game.Tribocks.Last();
                    t.Works = null;
                    t.Position = pos;
                    t.FinishedAt = game.GameTime;
                    t.Phase = SiegePhase.Idle;
                    t.AutoWatch = false;
                    t.GuardTarget = 4;
                    t.Stones = Tribock.Capacity;
                    Assert.IsTrue(t.CanStand(pos));
                    Console.WriteLine($"Front {player.Index} {XY(pos)} targets={t.TargetsInRange().Count()}");
                }
            }
            while (game.GameTime < 7900 && game.Tribocks.Any(t => t.Guards < 4))
                game.Update();
            b.InitView(PlayerInfo.PlayerColors[1], PlayerFace.HomenDoublehorn);
            b.AI = enemyAI;
            Console.WriteLine($"Front {game.GameTime}: guards {string.Join(",", game.Tribocks.Select(t => t.Guards))}, depots {string.Join(",", game.Depots.Select(d => d.Stones))}");
            Assert.IsTrue(game.Tribocks.All(t => t.Guards == 4 && t.Stones == 6));
            Assert.IsTrue(game.Depots.All(d => d.Stones == 6));
            game.SetSpeed(1);
            using var bytes = new MemoryStream();
            GameSave.Write(bytes, game);
            bytes.Position = 0;
            var loaded = HeadlessGame.Load(bytes);
            try
            {
                Assert.IsFalse(loaded.GetPlayer(0).IsAI);
                Assert.IsTrue(loaded.GetPlayer(1).IsAI);
                Assert.AreEqual(6, loaded.Tribocks.Count);
                Assert.IsTrue(loaded.Tribocks.All(t => t.Guards == 4 && t.Stones == 6 && t.CanStand(t.Position)));
                Assert.AreEqual(2, loaded.Depots.Count);
                Assert.IsTrue(loaded.Depots.All(d => d.Stones == 6));
                foreach (var p in loaded.Players)
                {
                    var houses = loaded.GetPlayerBuildings(p).Where(h => h.IsDone && !h.IsBurning).ToArray();
                    Console.WriteLine($"Front {p.Index} castle {XY(p.CastlePosition)} {houses.Length} houses, {p.TotalKnightCount} knights");
                    Assert.IsTrue(houses.Length >= 30 && p.TotalKnightCount >= 100);
                    foreach (var type in new[] { Building.Type.Hut, Building.Type.Tower, Building.Type.Fortress })
                        Assert.IsTrue(houses.Any(h => h.BuildingType == type && h.KnightCount > 0), type.ToString());
                    Assert.IsTrue(houses.Count(h => h.BuildingType == Building.Type.Stock && h.HasInventory()) >= 2);
                    Assert.AreEqual(3, loaded.Tribocks.Count(t => t.Owner == p.Index));
                    var depot = loaded.Depots.Single(d => d.Owner == p.Index);
                    foreach (var t in loaded.Tribocks.Where(t => t.Owner == p.Index))
                    {
                        Assert.AreEqual(depot.Position, loaded.FindLoadingFlag(t)?.Position, $"No supply at {XY(t.Position)}");
                        Assert.IsTrue(t.TargetsInRange().Any());
                        Assert.IsTrue(DirectionCycleCW.CreateDefault().Any(d => t.Path(map.Move(t.Position, d)) != null),
                            $"No exit {t.Index}");
                    }
                }
                // Play the copy only. The saved scene opens before either side acts.
                var first = loaded.Tribocks.First(t => t.Owner == 0);
                Assert.IsTrue(first.Aim(first.TargetsInRange().First()));
                loaded.SetSpeed(10);
                uint stop = loaded.GameTime + 210;
                while (loaded.GameTime < stop && loaded.FirstTribockShots.Take(2).Any(time => time == 0))
                    loaded.Update();
                Assert.IsTrue(loaded.FirstTribockShots.Take(2).All(time => time > 0));
                File.WriteAllBytes(file, bytes.ToArray());
            }
            finally { loaded.Close(); }
        }
        finally { game.Close(); }
    }
}
