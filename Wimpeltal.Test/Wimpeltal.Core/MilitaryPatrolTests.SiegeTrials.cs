using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

public partial class MilitaryPatrolTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SiegeRepairSuppliesIndependentMaterialsAndSurvivesCancellation()
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            var stock = s.Castle.Inventory;
            uint stones = stock.GetCountOf(Resource.Type.Stone);
            while (stock.GetCountOf(Resource.Type.Plank) > 0) stock.PopResource(Resource.Type.Plank);
            Assert.IsFalse(s.Castle.Strike());
            Assert.IsTrue(game.SiegeOrder(s.Defender, 10, s.Castle.Index, s.Castle.Position));
            s.Advance(10);
            var repair = game.Repairs.Single();
            Assert.AreEqual((2, 0, 0), (repair.Boards, repair.Stones, repair.Work));
            Assert.AreEqual(stones - 2, stock.GetCountOf(Resource.Type.Stone));
            Assert.IsTrue(game.SiegeOrder(s.Defender, 13, s.Castle.Index, s.Castle.Position));
            var gate = game.GetFlag(s.Castle.FlagIndex);
            int returned = Enumerable.Range(0, Global.FLAG_MAX_RES_COUNT)
                .Count(i => gate.GetResourceAtSlot(i) == Resource.Type.Stone);
            Assert.AreEqual(stones, stock.GetCountOf(Resource.Type.Stone) + (uint)returned);
            Assert.AreEqual(1, s.Castle.SiegeDamage);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SiegeTrialsAiKeepsAnExitAsTheTownGrows()
    {
        var game = HeadlessGame.Create("2467715887436237");
        try
        {
            game.SetSpeed(10);
            // Rule 61 keeps the early start, before any warehouse stands.
            game.RulesV62 = false;
            game.RulesV63 = false;
            game.RulesV64 = false;
            game.RulesV76 = false;
            while (game.GameTime < 1800) game.Update();
            Assert.AreEqual(2, game.Tribocks.Count);
            foreach (var t in game.Tribocks)
            {
                Assert.AreEqual(3, t.GuardTarget);
                Assert.IsTrue(game.LandSupply(game.GetPlayer(t.Owner), game.GetFlagAtPosition(t.Works.FlagPosition)));
            }
            // The former choice still had a route on ordering. A new building
            // sealed off the entire pocket six minutes later, before loading.
            var first = game.Tribocks.Single(t => t.Owner == 0);
            bool warehouse = false;
            void Step()
            {
                game.Update();
                warehouse |= game.GetPlayer(0).GetCompletedBuildingCount(Building.Type.Stock) > 0;
                if (!warehouse && game.Tribocks.Count(t => t.Owner == 0 && !t.Burning) > 1)
                    Assert.Fail("Second order before the first warehouse opened.");
            }
            while (game.GameTime < 3600) Step();
            uint target = game.GetPlayer(1).CastlePosition;
            Assert.IsFalse(first.Burning);
            Assert.IsTrue(first.CanFireAt(target) || first.FiringRoute(target, _ => 0) != null);
            while (game.GameTime < 7200 && game.WinningPlayer < 0 && !warehouse) Step();
            Assert.IsTrue(warehouse);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SiegeTrialsAiReachesTheFrontFromRoadSites()
    {
        var s = new Scenario();
        var game = s.Game;
        try
        {
            // Keep the defending realm fixed so unrelated changes in its
            // industrial expansion or recruitment cannot decide this test.
            uint target = s.Map.Position(48, 24);
            Assert.IsTrue(game.BuildCastle(target, s.Invader));
            s.Advance(120, () => game.GetBuildingAtPosition(target).IsDone);
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 6);
            s.Castle.Inventory.SetCountOf(Resource.Type.Plank, 32);
            s.Castle.Inventory.SetCountOf(Resource.Type.Stone, 24);
            s.Castle.Inventory.SetCountOf(Resource.Type.Steel, 10);
            var road = new Road();
            road.Start(s.Map.Position(25, 25));
            for (int i = 0; i < 9; i++)
            {
                road.Extend(s.Map, Direction.Right);
                s.Map.SetOwner(road.EndPosition, s.Defender.Index);
            }
            Assert.IsTrue(game.BuildFlag(road.EndPosition, s.Defender));
            Assert.IsTrue(game.BuildRoad(road, s.Defender));
            s.PlaceReady(24, 30, Building.Type.Fortress);
            s.PlaceReady(28, 30, Building.Type.Fortress);
            s.Advance(1799 - game.GameTime);
            s.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
            s.Defender.SetAIIntelligence(40);
            s.Defender.AI = new AI(s.Defender, s.Defender.GetPlayerInfo());
            var attackers = new System.Collections.Generic.HashSet<uint>();
            var yards = new System.Collections.Generic.HashSet<uint>();
            s.Advance(3600, () =>
            {
                foreach (var t in game.Tribocks)
                    if (t.Owner == 0 && !t.Built && !t.Burning && yards.Add(t.Index))
                    {
                        Assert.IsTrue(game.LandSupply(s.Defender, game.GetFlagAtPosition(t.Works.FlagPosition)));
                        Assert.IsFalse(t.CanFireAt(target));
                    }
                foreach (var shot in game.SiegeShots)
                    if (shot.Hit && !shot.Machine && shot.Kind == Building.Type.Castle && shot.Owner == 0)
                        attackers.Add(shot.Engine);
                return game.WinningPlayer >= 0;
            });
            Assert.AreEqual(2, yards.Count);
            Assert.AreEqual(2, attackers.Count, string.Join("/", game.Tribocks.Select(t => $"{t.Phase} g{t.Guards} s{t.Stones}")));
            Assert.AreEqual(0, game.WinningPlayer);
        }
        finally { game.Close(); }
    }

    [TestMethod]
    public void SiegeTrialsAiReturnsToARealFlagWhenOutOfStones()
    {
        var (s, wagon, depot) = StoneRunScene();
        try
        {
            wagon.CancelLoading();
            wagon.Position = s.Map.Position(40, 25);
            wagon.GuardTarget = 2;
            s.AddCastleGarrison(1);
            AddSiegeReserve(s, 2);
            s.Advance(2699 - s.Game.GameTime);
            Assert.AreEqual(2, wagon.Guards);
            s.Defender.InitView(PlayerInfo.PlayerColors[0], PlayerFace.KingRolph);
            s.Defender.SetAIIntelligence(40);
            s.Defender.AI = new AI(s.Defender, s.Defender.GetPlayerInfo());
            s.Advance(1);
            Assert.AreEqual(1, s.Map.Distance(wagon.Destination, depot.Position));
            Assert.AreEqual(0, wagon.Stones);
            s.Advance(480, () => wagon.Stones >= 3);
            Assert.IsTrue(wagon.Stones >= 3);
            Assert.IsTrue(depot.Stones <= 3);
        }
        finally { s.Game.Close(); }
    }

    // Optional long run on generated maps. Each process owns its own engine
    // and output so graphics, speed changes and shared state cannot affect it.
    [TestMethod]
    public void SiegeTrialsFreePlay()
    {
        if (Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_TRIALS") is not { Length: > 0 } output) return;
        using var log = new StreamWriter(output) { AutoFlush = true };
        bool swap = Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_SWAP") == "1";
        uint rolph = uint.Parse(Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_ROLPH") ?? "40");
        uint homen = uint.Parse(Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_HOMEN") ?? "40");
        uint seconds = uint.Parse(Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_SECONDS") ?? "3600");
        string strategy = Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_CHARACTER");
        log.WriteLine("seed;seat;order;built;depart;firstShot;shots;hits;burnt;repairs;won;seconds;phase;guards;stones;steel;wood;rock;buildings;land;knights;firstHit;maxBuilt;castleHits;firstCastleHit;fell;siteShots;reloads;firstStock;maxStock;maxDepot;depotLoads;firstDepot;strategy;skill");
        foreach (var seed in (Environment.GetEnvironmentVariable("WIMPELTAL_SIEGE_SEEDS") ?? Scenario.Seed).Split(','))
        {
            var roster = new[]
            {
                PlayerInfo.Create(0, swap ? PlayerFace.HomenDoublehorn : PlayerFace.KingRolph, swap ? homen : rolph, 40),
                PlayerInfo.Create(1, swap ? PlayerFace.KingRolph : PlayerFace.HomenDoublehorn, swap ? rolph : homen, 40)
            };
            var random = new Wimpeltal.Random(seed);
            if (strategy != null) roster[swap ? 1 : 0].SelectedCharacter = Enum.Parse<PlayerFace>(strategy);
            var game = new GameInfo(random, 3, roster) { CustomTribock = true }.Instantiate(null, null, random);
            try
            {
                game.SetSpeed(10);
                uint[] ordered = new uint[2], built = new uint[2], moved = new uint[2];
                int[] shots = new int[2], hits = new int[2], burnt = new int[2], repairs = new int[2];
                var fires = new System.Collections.Generic.HashSet<uint>();
                var launched = new System.Collections.Generic.HashSet<uint>();
                var impacted = new System.Collections.Generic.HashSet<uint>();
                var started = new System.Collections.Generic.HashSet<SiegeWork>();
                uint[] firstHit = new uint[2];
                int[] maxBuilt = new int[2], castleHits = new int[2], active = new int[2];
                uint[] firstCastleHit = new uint[2];
                int[] fell = new int[2], sites = new int[2], reloads = new int[2];
                var empty = new System.Collections.Generic.HashSet<uint>();
                var ruined = new System.Collections.Generic.HashSet<uint>();
                uint[] firstStock = new uint[2];
                uint[] firstDepot = new uint[2], maxStock = new uint[2];
                int[] maxDepot = new int[2], depotLoads = new int[2];
                var loads = new System.Collections.Generic.Dictionary<uint, (uint flag, int stones)>();
                while (game.GameTime < seconds && game.WinningPlayer < 0)
                {
                    game.Update();
                    for (uint i = 0; i < 2; i++)
                    {
                        maxStock[i] = Math.Max(maxStock[i], (uint)game.GetPlayer(i).GetCompletedBuildingCount(Building.Type.Stock));
                        if (firstStock[i] == 0 && maxStock[i] > 0) firstStock[i] = game.GameTime;
                        if (game.Depots.Count == 0) continue;
                        maxDepot[i] = Math.Max(maxDepot[i], game.Depots.Count(d => d.Owner == i));
                        if (maxDepot[i] > 0 && firstDepot[i] == 0) firstDepot[i] = game.GameTime;
                    }
                    if (!game.HasSiege) continue;
                    Array.Clear(active);
                    foreach (var t in game.Tribocks)
                    {
                        if (loads.TryGetValue(t.Index, out var prev) && t.Stones > prev.stones &&
                            game.Depots.Exists(d => d.Owner == t.Owner && d.Position == prev.flag))
                            depotLoads[t.Owner] += t.Stones - prev.stones;
                        loads[t.Index] = (t.LoadFlag, t.Stones);
                        if (ordered[t.Owner] == 0) ordered[t.Owner] = game.GameTime;
                        if (built[t.Owner] == 0 && t.FinishedAt != 0) built[t.Owner] = t.FinishedAt;
                        if (moved[t.Owner] == 0 && t.Phase == SiegePhase.Moving) moved[t.Owner] = game.GameTime;
                        if (t.Burning && fires.Add(t.Index)) burnt[t.Owner]++;
                        if (t.Stones > 0 && empty.Remove(t.Index)) reloads[t.Owner]++;
                        if (t.Built && !t.Burning) maxBuilt[t.Owner] = Math.Max(maxBuilt[t.Owner], ++active[t.Owner]);
                    }
                    foreach (var s in game.SiegeShots)
                    {
                        if (launched.Add(s.Index))
                        {
                            shots[s.Owner]++;
                            if (game.Tribocks.Any(t => t.Index == s.Engine && t.Stones == 0)) empty.Add(s.Engine);
                            if (s.Machine ? game.Tribocks.Any(t => t.Index == s.Victim && !t.Built)
                                : game.GetBuildingAtPosition(s.Target) is { IsDone: false }) sites[s.Owner]++;
                        }
                        if (!s.Hit || !impacted.Add(s.Index)) continue;
                        hits[s.Owner]++;
                        if (!s.Machine && s.Kind == Building.Type.Castle)
                        {
                            if (++castleHits[s.Owner] == 1) firstCastleHit[s.Owner] = game.GameTime;
                            if (game.GetBuildingAtPosition(s.Target) is { IsBurning: true } && ruined.Add(s.Victim))
                                fell[s.Owner]++;
                        }
                        if (hits[s.Owner] == 1) firstHit[s.Owner] = game.GameTime;
                    }
                    foreach (var r in game.Repairs)
                        if (started.Add(r)) repairs[r.Owner]++;
                }
                foreach (var p in game.Players)
                {
                    uint i = p.Index;
                    var snapshot = HeadlessGame.GetPlayers(game).Single(a => a.Index == i);
                    var wagons = game.Tribocks.Where(a => a.Owner == i).ToArray();
                    long Stock(Resource.Type good) => game.GetResourceAmountInInventories(p, good);
                    log.WriteLine(string.Join(";", seed, i, ordered[i], built[i], moved[i], game.FirstTribockShots[i],
                        shots[i], hits[i], burnt[i], repairs[i], game.WinningPlayer, game.GameTime,
                        string.Join("/", wagons.Select(t => t.Phase)), wagons.Sum(t => t.Guards), wagons.Sum(t => t.Stones),
                        Stock(Resource.Type.Steel), Stock(Resource.Type.Plank), Stock(Resource.Type.Stone),
                        snapshot.CompletedBuildings, snapshot.LandArea, snapshot.Knights, firstHit[i], maxBuilt[i], castleHits[i],
                        firstCastleHit[i], fell[i], sites[i], reloads[i], firstStock[i], maxStock[i],
                        maxDepot[i], depotLoads[i], firstDepot[i], p.StrategyFace, p.AISkill));
                }
            }
            finally { game.Close(); }
        }
    }
}
