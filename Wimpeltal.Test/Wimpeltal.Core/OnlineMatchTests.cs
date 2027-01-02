using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize]
public class OnlineMatchTests
{
    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(false)]
    [DataRow(true)]
    public void Rules59ApplyHostChoicesIdenticallyOnBothClients(bool coop)
    {
        const string seed = "8667715887436237";
        OnlineMatch Create(int seat, bool enabled, int[] faces) =>
            OnlineMatch.Create(seat, seed, null, null, ai: 2, mapSize: 5, ruleset: 59, coop: coop,
                rivers: 2, victory: 1, tribock: enabled, characters: [20, 0], faces: faces);
        Assert.IsNull(Create(0, false, [2, 3]));
        Assert.IsNull(Create(0, true, [3, 3]));
        var host = Create(0, true, [2, 3]);
        var guest = Create(1, true, [2, 3]);
        try
        {
            foreach (var match in new[] { host, guest })
            {
                Assert.AreEqual(2, match.InitialRivers);
                Assert.IsTrue(match.Game.AllMilitaryVictory);
                Assert.AreEqual(true, match.Game.CustomTribock);
                Assert.AreEqual((PlayerFace)2, match.Game.GetPlayer(2).Face);
                Assert.AreEqual(PlayerFace.TribockFan, match.Game.GetPlayer(2).StrategyFace);
                Assert.AreEqual((PlayerFace)0, match.Game.GetPlayer(3).StrategyFace);
                match.Advance(32);
            }
            Assert.AreEqual(host.Checksum(), guest.Checksum());
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(63, false)]
    [DataRow(63, true)]
    [DataRow(64, false)]
    [DataRow(64, true)]
    public void TribockOrdersFollowTheOriginalRoomAfterRejoining(int rule, bool coop)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null,
            ai: coop ? 2 : 0, mapSize: 5, ruleset: rule, coop: coop, tribock: true);
        var host = Create(0);
        var guest = Create(1);
        try
        {
            Assert.IsTrue(host.Apply(0, [1, host.Sites[0]]));
            Assert.IsTrue(host.Apply(1, [1, host.Sites[1]]));
            var game = host.Game;
            var player = game.GetPlayer(0);
            uint Site(Building.Type kind) => game.Map.Geometry.First(p => game.CanBuildBuilding(p, kind, player));
            void Complete(Building.Type kind)
            {
                var building = game.PlaceBuilding(Site(kind), kind, player);
                Assert.IsNotNull(building);
                while (!building.IsDone) building.BuildProgress();
            }
            Assert.AreEqual(rule == 63, game.CanAddTribock(player));
            Complete(Building.Type.Stock);
            Assert.AreEqual(rule == 63, game.CanAddTribock(player));
            Complete(Building.Type.Fortress);
            uint yard = game.Map.Geometry.First(p => game.CanBuildTribock(player, p));
            Assert.IsTrue(host.Apply(0, [39, 0, yard, 0]));
            Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(host)));
            foreach (var match in new[] { host, guest })
            {
                var local = match.Game;
                var owner = local.GetPlayer(0);
                Assert.AreEqual(rule == 63, local.CanAddTribock(owner));
                Assert.AreEqual(rule == 63, local.CanAddTribock(local.GetPlayer(1)));
                Assert.IsTrue(match.Apply(0, [39, 8, local.Tribocks.Single().Index, 1]));
                Assert.IsTrue(match.Apply(0, [39, 0, yard, 0]));
                match.Advance(100);
            }
            Assert.AreEqual(host.Checksum(), guest.Checksum());
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ReplayRulesPreserveStrategyBeerArenaAndDefense()
    {
        const string seed = "8667715887436237";
        foreach (int ruleset in Enumerable.Range(1, 57))
        {
            var match = OnlineMatch.Create(0, seed, null, null, ai: 1, ruleset: ruleset);
            try
            {
                Assert.AreEqual(ruleset >= 42 ? AttackOrder.Middle : AttackOrder.Weakest, match.Game.GetPlayer(0).AttackPriority);
                Assert.AreEqual(AttackOrder.Weakest, match.Game.GetPlayer(2).AttackPriority);
                Assert.IsTrue(match.Apply(0, [20, 1]));
                Assert.AreEqual(AttackOrder.Strongest, match.Game.GetPlayer(0).AttackPriority);
                Assert.AreEqual(ruleset >= 42, match.Apply(0, [20, 2]));
                Assert.AreEqual(ruleset >= 42 ? AttackOrder.Middle : AttackOrder.Strongest, match.Game.GetPlayer(0).AttackPriority);
                Assert.IsFalse(match.Apply(0, [20, 3]));
                Assert.IsTrue(match.Apply(0, [20, 0]));
                Assert.AreEqual(AttackOrder.Weakest, match.Game.GetPlayer(0).AttackPriority);
                Assert.AreEqual(ruleset >= 33, match.Game.RulesV33);
                Assert.AreEqual(ruleset >= 35, match.Game.BurnSiteRules);
                Assert.AreEqual(ruleset >= 36, match.Game.MerchantFlagRules);
                Assert.AreEqual(ruleset >= 37, match.Game.SupplyRules);
                Assert.AreEqual(ruleset >= 38, match.Game.StoreRules);
                Assert.AreEqual(ruleset >= 39, match.Game.RulesV39);
                Assert.AreEqual(ruleset >= 40, match.Game.RulesV40);
                Assert.AreEqual(ruleset >= 41, match.Game.RulesV41);
                Assert.AreEqual(ruleset >= 43, match.Game.RulesV43);
                Assert.AreEqual(ruleset >= 44, match.Game.RulesV44);
                Assert.AreEqual(ruleset >= 45, match.Game.RulesV45);
                Assert.AreEqual(ruleset >= 46, match.Game.RulesV46);
                Assert.AreEqual(ruleset >= 47, match.Game.RulesV47);
                Assert.AreEqual(ruleset >= 48, match.Game.RulesV48);
                Assert.AreEqual(ruleset >= 49, match.Game.RulesV49);
                Assert.AreEqual(ruleset >= 50, match.Game.RulesV50);
                Assert.AreEqual(ruleset >= 51, match.Game.RulesV51);
                Assert.AreEqual(ruleset >= 52, match.Game.RulesV52);
                Assert.AreEqual(ruleset >= 53, match.Game.RulesV53);
                Assert.AreEqual(ruleset >= 54, match.Game.RulesV54);
                Assert.AreEqual(ruleset >= 55, match.Game.RulesV55);
                Assert.AreEqual(ruleset >= 56, match.Game.RulesV56);
                Assert.AreEqual(ruleset >= 57, match.Game.RulesV57);
                Assert.AreEqual(ruleset >= 41 ? 1u : 2u, match.Game.GetPlayer(0).Recruiting);
                Assert.AreEqual(ruleset >= 41 ? 1u : 2u, match.Game.GetPlayer(1).Recruiting);
                Assert.AreEqual(2u, match.Game.GetPlayer(2).Recruiting);
                Assert.AreEqual(ruleset >= 4, match.Game.StrategicAI);
                Assert.AreEqual(ruleset >= 5, match.Game.BalanceRulesV5);
                Assert.AreEqual(ruleset >= 6, match.Game.BalanceRulesV6);
                Assert.AreEqual(ruleset >= 7, match.Game.BalanceRulesV7);
                Assert.AreEqual(ruleset >= 8, match.Game.BalanceRulesV8);
                Assert.AreEqual(ruleset >= 9, match.Game.TransportRulesV9);
                Assert.AreEqual(ruleset >= 10, match.Game.LandWalkRulesV10);
                Assert.AreEqual(ruleset >= 13, match.Game.RoadReliefRulesV13);
                Assert.AreEqual(ruleset >= 15, match.Game.BowRules);
                Assert.AreEqual(ruleset >= 16, match.Game.BowFireRulesV16);
                Assert.AreEqual(ruleset >= 17, match.Game.BowCostRulesV17);
                Assert.AreEqual(ruleset >= 18, match.Game.HarvestRulesV18);
                Assert.AreEqual(ruleset >= 21, match.Game.BowRulesV21);
                Assert.AreEqual(ruleset >= 22, match.Game.BowRulesV22);
                Assert.AreEqual(ruleset >= 23, match.Game.BowRulesV23);
                Assert.AreEqual(ruleset >= 24, match.Game.BowRulesV24);
                Assert.AreEqual(ruleset >= 25, match.Game.FarmerRulesV25);
                Assert.AreEqual(ruleset >= 26, match.Game.RulesV26);
                Assert.AreEqual(ruleset >= 27, match.Game.RulesV27);
                Assert.AreEqual(ruleset >= 28, match.Game.BridgeRules);
                Assert.AreEqual(ruleset >= 29, match.Game.BridgePlanning);
                Assert.AreEqual(ruleset >= 30, match.Game.Map.HasFishHabitat);
                Assert.AreEqual(ruleset >= 30, match.Game.ArcherPaceRules);
                Assert.AreEqual(ruleset >= 30, match.Game.BoatRules);
                Assert.AreEqual(ruleset >= 20, match.Game.AutoBowRulesV20);
                Assert.AreEqual(ruleset >= 19, match.Game.AnnexOrdersV19);
            }
            finally { match.Game.Close(); }
        }
        Assert.IsNotNull(OnlineMatch.Create(0, seed, null, null, ruleset: 58));
        Assert.IsNotNull(OnlineMatch.Create(0, seed, null, null, ruleset: 60));
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 61).Game.DirectGrading);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 62).Game.DirectGrading);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 62).Game.RulesV63);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 63).Game.RulesV63);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 63).Game.RulesV64);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 64).Game.RulesV64);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 64).Game.RulesV65);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 65).Game.RulesV65);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 65).Game.RulesV66);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 66).Game.RulesV66);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 66).Game.RulesV67);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 67).Game.RulesV67);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 67).Game.RulesV68);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 68).Game.RulesV68);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 68).Game.RulesV69);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 69).Game.RulesV69);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 69).Game.RulesV70);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 70).Game.RulesV70);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 70).Game.RulesV71);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 71).Game.RulesV71);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 71).Game.Map.Geometry.Square);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 72).Game.Map.Geometry.Square);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 72).Game.RulesV73);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 73).Game.RulesV73);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 73).Game.RulesV74);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 74).Game.RulesV74);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 74).Game.RulesV75);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 75).Game.RulesV75);
        Assert.IsFalse(OnlineMatch.Create(0, seed, null, null, ruleset: 75).Game.RulesV76);
        Assert.IsTrue(OnlineMatch.Create(0, seed, null, null, ruleset: 76).Game.RulesV76);
        Assert.IsNull(OnlineMatch.Create(0, seed, null, null, ruleset: 77));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(52)]
    [DataRow(53)]
    [DataRow(54)]
    [DataRow(55)]
    [DataRow(56)]
    public void BowReserveOrdersWaitForConfirmationAndStayWithTheirSeat(int ruleset)
    {
        var match = OnlineMatch.Create(1, "8667715887436237", null, null, ruleset: ruleset);
        try
        {
            Assert.IsFalse(match.Apply(1, [38, 1]));
            for (int i = 0; i < 2; ++i) Assert.IsTrue(match.Apply(i, [1, match.Sites[i]]));
            match.Advance(2500);
            var host = match.Game.GetPlayer(0);
            var guest = match.Game.GetPlayer(1);
            string before = match.Checksum();
            if (ruleset < 53)
            {
                Assert.IsFalse(match.Queue(38, 1));
                Assert.IsFalse(match.Apply(1, [38, 1]));
                Assert.AreEqual(before, match.Checksum());
                return;
            }
            Assert.IsFalse(match.Apply(1, [38, (uint)guest.BowReserveLimit + 1]));
            Assert.IsFalse(match.Apply(1, [38, uint.MaxValue]));
            Assert.IsFalse(match.Apply(1, [38, 1, 0]));
            Assert.IsTrue(match.Queue(38, 1));
            Assert.IsTrue(match.Queue(38, 2));
            match.Pending.Clear(); // Sent, but not yet acknowledged.
            Assert.AreEqual(2, match.DisplayedBowReserveTarget(guest));
            Assert.AreEqual(before, match.Checksum());
            Assert.IsTrue(match.Apply(0, [38, 1]));
            Assert.AreEqual(1, match.DisplayedBowReserveTarget(host));
            Assert.AreEqual(2, match.DisplayedBowReserveTarget(guest));
            Assert.IsTrue(match.Apply(1, [38, 1]));
            Assert.AreEqual(1, guest.BowReserveTarget);
            Assert.AreEqual(2, match.DisplayedBowReserveTarget(guest));
            Assert.IsTrue(match.Apply(1, [38, 2]));
            Assert.AreEqual(2, guest.BowReserveTarget);
            Assert.IsTrue(match.Apply(1, [38, 0]));
            Assert.AreEqual(0, match.DisplayedBowReserveTarget(guest));
            Assert.AreEqual(1, host.BowReserveTarget);
        }
        finally { match.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void TransportRanksIncludeArcheryOnlyFromRule24()
    {
        foreach (var rules in new[] { 23, 24 })
        {
            var match = OnlineMatch.Create(0, "8667715887436237", null, null, 2, 2, 5,
                [30, 30, 20, 20], [20, 20], ruleset: rules, coop: true);
            var game = match.Game;
            try
            {
                var player = game.GetPlayer(0);
                var original = player.TransportOrder();
                Assert.AreEqual(rules == 24 ? 19 : 17, original.Length);
                Assert.IsFalse(match.Apply(0, [22, (uint)Resource.Type.GroupFood, 1]));
                Assert.AreEqual(rules == 24, match.Apply(0, [22, (uint)Resource.Type.Bow, 1]));
                Assert.AreEqual(rules == 24, match.Apply(0, [22, (uint)Resource.Type.ArrowBundle, 19]));
                if (rules == 23) continue;
                Assert.AreEqual(Resource.Type.Bow, player.TransportOrder().First());
                Assert.AreEqual(Resource.Type.ArrowBundle, player.TransportOrder().Last());
                Assert.IsTrue(match.Apply(0, [25, 0]));
                CollectionAssert.AreEqual(original, player.TransportOrder());
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(63, 3, 4)]
    [DataRow(64, 4, 5)]
    public void CastleGalleryKeepsItsWatchAndRangeOnRejoin(int rule, int seats, int range)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null, ruleset: rule);
        var host = Create(0);
        var guest = Create(1);
        try
        {
            for (int i = 0; i < 2; ++i) Assert.IsTrue(host.Apply(i, [1, host.Sites[i]]));
            host.Advance(3600);
            var castle = host.Game.GetBuildingAtPosition(host.Sites[0]);
            Assert.IsTrue(host.Apply(0, [29, castle.Index, castle.Position, 0]));
            host.Advance(9000);
            for (int i = 0; i < seats; ++i) Assert.IsTrue(castle.AddArcher());
            Assert.IsFalse(castle.AddArcher());
            Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(host)));
            var restored = guest.Game.GetBuilding(castle.Index);
            Assert.AreEqual((seats, seats, range), (restored.BowCapacity, restored.ArcherCount, restored.BowRange));
            Assert.AreEqual(seats + 2, guest.Game.GetPlayer(0).BowReserveLimit);
            host.Advance(100);
            guest.Advance(100);
            Assert.AreEqual(host.Checksum(), guest.Checksum());
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(24)]
    [DataRow(53)]
    [DataRow(54)]
    [DataRow(55)]
    [DataRow(56)]
    [DataRow(63)]
    [DataRow(64)]
    public void CoopBowAnnexCompletesFromNormalBuildingAndRoadCommands(int ruleset)
    {
        OnlineMatch Create(int seat) => OnlineMatch.Create(seat, "8667715887436237", null, null, 2, 2, 5,
            [30, 30, 20, 20], [20, 20], ruleset: ruleset, coop: true);
        var match = Create(0);
        var game = match.Game;
        try
        {
            for (int i = 0; i < 2; i++) Assert.IsTrue(match.Apply(i, [1, match.Sites[i]]));
            var map = game.Map;
            var player = game.GetPlayer(0);
            uint start = map.MoveDownRight(player.CastlePosition);
            Building post = null;
            foreach (int i in Enumerable.Range(7, 84))
            {
                uint site = map.PositionAddSpirally(player.CastlePosition, (uint)i);
                if (!game.CanBuildBuilding(site, Building.Type.Hut, player)) continue;
                uint end = map.MoveDownRight(site);
                var road = Pathfinder.FindShortestPath(map, start, end, endThere: true, landOnly: true);
                if (!road.Valid || road.Length is < 2 or > 8) continue;
                if (!match.Apply(0, [2, site, (uint)Building.Type.Hut])) continue;
                post = game.GetBuildingAtPosition(site);
                road = Pathfinder.FindShortestPath(map, start, end, endThere: true, landOnly: true);
                Assert.IsTrue(road.Valid);
                Assert.IsTrue(match.Apply(0, [4, start, 0, ..road.Directions.Reverse().Select(d => (uint)d)]));
                break;
            }
            Assert.IsNotNull(post);
            for (int i = 0; i < 600 && !post.IsActive; ++i) match.Advance(100);
            Assert.IsTrue(post.IsDone && post.IsActive);
            if (ruleset >= 53)
            {
                player.SetKnightOccupation(Building.Interior, 0x22);
                var stock = game.StandingCastle(player).Inventory;
                stock.SetCountOf(Resource.Type.Bow, 1);
                stock.SetCountOf(Resource.Type.ArrowBundle, 1);
                Assert.IsTrue(match.Apply(0, [38, 1]));
                for (int i = 0; i < 200 && player.BowReserveCount == 0; ++i) match.Advance(100);
                Assert.AreEqual(1, player.BowReserveCount);
            }
            uint[] annex = [29, post.Index, post.Position, 0];
            Assert.IsFalse(match.Apply(1, annex));
            Assert.IsTrue(match.Apply(0, annex));
            Assert.AreEqual(ruleset >= 64 ? (2, 1) : ruleset >= 45 ? (3, 2) : (4, 2), (post.BowPlanks, post.BowStones));
            Assert.IsFalse(match.Apply(0, annex));
            uint[] priority = [15, post.Index, post.Position, 1];
            Assert.IsFalse(match.Apply(1, priority));
            Assert.IsTrue(match.Apply(0, priority));
            Assert.IsTrue(post.ConstructionPriority);
            bool worked = false;
            for (int i = 0; i < 600 && post.BowCapacity == 0; ++i)
            {
                match.Advance(100);
                worked |= game.Serfs.Any(s => s.BuildingBowTower && s.Position == post.Position);
            }
            Assert.IsTrue(worked);
            Assert.AreEqual(0, post.MissingBowPlanks);
            Assert.AreEqual(0, post.MissingBowStones);
            Assert.AreEqual(1, post.BowCapacity);
            Assert.IsFalse(post.ConstructionPriority);
            Assert.IsFalse(match.Apply(0, priority));
            if (ruleset < 53) return;

            // Resume from a snapshot while the trained archer is on his way.
            for (int i = 0; i < 100 && player.BowReserveCount != 0; ++i) match.Advance(10);
            var traveller = game.Serfs.Single(s => s.Player == 0 && s.BowReinforcement);
            var guest = Create(1);
            try
            {
                Assert.IsTrue(MatchSnapshot.Restore(guest, MatchSnapshot.Write(match)));
                Assert.IsTrue(guest.Game.GetSerf(traveller.Index).BowReinforcement);
                match.Advance(3000);
                guest.Advance(3000);
                Assert.AreEqual(1, guest.Game.GetBuilding(post.Index).ArcherCount);
                Assert.AreEqual(match.Checksum(), guest.Checksum());
                if (ruleset < 56)
                {
                    Assert.IsFalse(match.Apply(0, [36, 3]));
                    return;
                }
                player.ReturnGuard(new(24, 2));
                Assert.IsFalse(match.Apply(1, [36, 3]));
                Assert.IsTrue(match.Apply(0, [36, 3]));
                Assert.IsFalse(match.Apply(0, [36, 3]));
                for (int i = 0; i < 70 && player.ReliefsOnRoad == 0; i++) match.Advance(5);
                Assert.AreEqual(1, player.ReliefsOnRoad);
                var rejoined = Create(1);
                try
                {
                    var snapshot = MatchSnapshot.Write(match);
                    Assert.IsTrue(MatchSnapshot.Restore(rejoined, snapshot));
                    CollectionAssert.AreEqual(snapshot, MatchSnapshot.Write(rejoined));
                    match.Advance(8000);
                    rejoined.Advance(8000);
                    Assert.AreEqual(0, player.ReliefsOnRoad);
                    Assert.AreEqual(1, player.BowReserveCount);
                    Assert.AreEqual(new BowKit(24, 2), post.Archers.Single().Kit);
                    Assert.AreEqual(match.Checksum(), rejoined.Checksum());
                }
                finally { rejoined.Game.Close(); }
            }
            finally { guest.Game.Close(); }
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void FourAIRunnerUsesOnlineTicksWithoutOpeningWebSeats()
    {
        const string seed = "8667715887436237";
        PlayerFace[] faces = [PlayerFace.Frollin, PlayerFace.Kallina, PlayerFace.KingRolph, PlayerFace.CountAldaba];
        var players = faces.Select((face, i) => PlayerInfo.Create((uint)i, face, 30, 20)).ToArray();
        Assert.IsNull(OnlineMatch.Create(0, seed, null, null, 0, 4, 4));
        var measured = OnlineMatch.CreateHeadless(seed, 4, players);
        var plain = OnlineMatch.CreateHeadless(seed, 4, players);
        try
        {
            var stats = AIStates.AIMatchStats.Enable(measured.Game);
            Assert.IsTrue(measured.Game.StrategicAI);
            Assert.IsTrue(measured.Game.BalanceRulesV5);
            Assert.IsTrue(measured.Game.BalanceRulesV6);
            Assert.IsTrue(measured.Game.BalanceRulesV7);
            Assert.IsFalse(measured.Apply(0, [19, 1]));
            Assert.AreEqual(0, measured.Sites.Length);
            while (measured.Game.GameTime < 1200 && measured.Tick < 60000)
            {
                measured.Advance(1);
                stats.Observe(measured.Game);
            }
            plain.Advance(measured.Tick);
            Assert.AreEqual(plain.Checksum(), measured.Checksum());
            Assert.AreEqual(4, stats.Players.Count);
            Assert.IsTrue(stats.Players.Values.All(s => s.FoundedSecond != null && s.Production.Count > 0));
        }
        finally { measured.Game.Close(); plain.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void IndividualSettingsReachTheCastleAndAIAndReplay()
    {
        const string seed = "8667715887436237";
        OnlineMatch Start(int seat) => OnlineMatch.Create(seat, seed, null, null, 2, 2, 4, [0, 40, 16, 34], [0, 40]);
        var host = Start(0);
        var guest = Start(1);
        var swapped = OnlineMatch.Create(0, seed, null, null, 2, 2, 4, [0, 40, 16, 34], [40, 0]);
        try
        {
            foreach (var match in new[] { host, guest })
            {
                var game = match.Game;
                for (int i = 0; i < 2; i++)
                    Assert.IsTrue(match.Apply(i, [1, match.Sites[i]]));
                uint Fish(uint slot) => game.GetPlayerInventories(game.GetPlayer(slot)).Single().GetCountOf(Resource.Type.Fish);
                Assert.AreEqual(0u, Fish(0));
                Assert.AreEqual(30u, Fish(1));
                Assert.AreEqual(16u, game.GetPlayer(2).InitialSupplies);
                Assert.AreEqual(34u, game.GetPlayer(3).InitialSupplies);
                Assert.AreEqual(0u, game.GetPlayer(2).GetPlayerInfo().Intelligence);
                Assert.AreEqual(40u, game.GetPlayer(3).GetPlayerInfo().Intelligence);
            }
            for (int i = 0; i < 2000; i++) host.Advance(5);
            guest.Advance(10000);
            Assert.AreEqual(host.Checksum(), guest.Checksum());
            Assert.IsTrue(host.Game.Players.All(p => p.HasCastle));
            // Hold the face, supplies, map and human commands fixed for each
            // rival. The stronger setting must speed recruitment on either seat.
            for (int i = 0; i < 2; i++)
                Assert.IsTrue(swapped.Apply(i, [1, swapped.Sites[i]]));
            swapped.Advance(10000);
            Assert.IsTrue(swapped.Game.GetPlayer(2).TotalKnightCount > host.Game.GetPlayer(2).TotalKnightCount);
            Assert.IsTrue(host.Game.GetPlayer(3).TotalKnightCount > swapped.Game.GetPlayer(3).TotalKnightCount);
        }
        finally { host.Game.Close(); guest.Game.Close(); swapped.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void PlayerSettingsValidateLengthsRangesAndLegacyDefaults()
    {
        const string seed = "8667715887436237";
        OnlineMatch Start(int[] supplies, int[] skills) => OnlineMatch.Create(0, seed, null, null, 2, 1, 3, supplies, skills);
        Assert.IsNull(Start(null, [0]));
        Assert.IsNull(Start([20, 20, 20], null));
        Assert.IsNull(Start([20, 20], [0]));
        Assert.IsNull(Start([20, 20, 20], []));
        Assert.IsNull(Start([20, 20, 20], [0, 40]));
        Assert.IsNull(Start([20, 20, 20], [-1]));
        Assert.IsNull(Start([20, 20, 20], [41]));
        Assert.IsNull(Start([20, -1, 20], [0]));
        Assert.IsNull(Start([20, 20, 41], [0]));
        var legacy = OnlineMatch.Create(0, seed, null, null, 2, 1, 3);
        var configured = Start([20, 20, 20], [30]);
        try
        {
            legacy.Advance(10000);
            configured.Advance(10000);
            Assert.AreEqual(legacy.Checksum(), configured.Checksum());
        }
        finally { legacy.Game.Close(); configured.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(2, 0)]
    [DataRow(3, 0)]
    [DataRow(2, 1)]
    public void WinnerWaitsForEveryOnlineRealmToFound(int humans, int ai)
    {
        var match = OnlineMatch.Create(0, "8667715887436237", null, null, humans, ai);
        var game = match.Game;
        void LoseCastle(uint seat)
        {
            var player = game.GetPlayer(seat);
            Assert.IsTrue(game.DemolishBuilding(player.CastlePosition, player));
            game.PlayerDefeated(seat);
        }
        try
        {
            Assert.IsTrue(match.Apply(0, [1, match.Sites[0]]));
            Assert.IsTrue(match.Apply(1, [1, match.Sites[1]]));
            match.Advance(1000);
            LoseCastle(1);
            if (humans + ai == 3)
            {
                Assert.AreEqual(-1, game.WinningPlayer);
                Assert.IsFalse(game.IsGameEndPending);
                Assert.IsTrue(game.IsDefeatPending(game.GetPlayer(1)));
                if (ai == 0) Assert.IsTrue(match.Apply(2, [1, match.Sites[2]]));
                else match.Advance(10000);
                Assert.IsTrue(game.GetPlayer(2).HasCastle);
                Assert.AreEqual(-1, game.WinningPlayer);
                LoseCastle(2);
            }
            Assert.AreEqual(0, game.WinningPlayer);
            Assert.IsTrue(game.IsGameEndPending);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(4, 0, 3)]
    [DataRow(3, 1, 4)]
    [DataRow(2, 2, 5)]
    public void ConfiguredRoomsReplayAcrossSeats(int humans, int ai, int size)
    {
        const string seed = "8667715887436237";
        var host = OnlineMatch.Create(0, seed, null, null, humans, ai, size);
        var guest = OnlineMatch.Create(humans - 1, seed, null, null, humans, ai, size);
        try
        {
            Assert.AreEqual((uint)size, host.Game.Map.Size);
            Assert.AreEqual(ai, host.Game.Players.Count(p => p.IsAI));
            Assert.AreEqual(humans, host.Sites.Distinct().Count());
            CollectionAssert.AreEqual(host.Sites, guest.Sites);
            for (int seat = humans - 1; seat >= 0; --seat)
            {
                Assert.IsTrue(host.Apply(seat, [1, host.Sites[seat]]));
                Assert.IsTrue(guest.Apply(seat, [1, guest.Sites[seat]]));
            }
            Assert.IsFalse(host.Apply(humans, [19, 1]));
            Assert.IsFalse(host.Apply(-1, [19, 1]));
            for (int quarter = 0; quarter < 4; quarter++)
            {
                host.Advance(2500);
                for (int n = 0; n < 500; n++) guest.Advance(5);
                Assert.AreEqual(host.Checksum(), guest.Checksum());
            }
            Assert.IsTrue(host.Game.Players.All(p => p.HasCastle));
            Assert.IsTrue(host.Game.Players.Where(p => p.IsAI).All(p =>
                host.Game.GetPlayerBuildings(p).Any(b => b.BuildingType != Building.Type.Castle && b.Index != 0)));
        }
        finally { host.Game.Close(); guest.Game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow(0, 1, 2, 3)]
    [DataRow(2, 2, 2, 3)]
    [DataRow(0, 4, 1, 3)]
    [DataRow(1, 2, -1, 3)]
    [DataRow(0, 3, 1, 2)]
    [DataRow(0, 3, 1, 6)]
    public void CannotStartInvalidRoomsOrControlAI(int seat, int humans, int ai, int size)
    {
        Assert.IsNull(OnlineMatch.Create(seat, "1234567812345678", null, null, humans, ai, size));
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void OnlyOwnerMayPauseCompletedMineFromRule33()
    {
        foreach (int rule in new[] {32,33})
        {
            var match = OnlineMatch.Create(0, "1234567812345678", null, null, ruleset:rule);
            var game = match.Game;
            try
            {
                var owner = game.GetPlayer(0);
                Assert.IsTrue(match.Apply(0, [1, match.Sites[0]]));
                var site = game.Map.Geometry.First(x => game.CanBuildBuilding(x, Building.Type.TrainingArena, owner));
                var mine = game.PlaceBuilding(site, Building.Type.CoalMine, owner);
                Assert.IsFalse(match.Apply(0, [32,mine.Index,site,1]));
                while (!mine.IsDone) mine.BuildProgress();
                Assert.IsFalse(match.Apply(1, [32,mine.Index,site,1]));
                Assert.IsFalse(match.Apply(0, [32,mine.Index,site+1,1]));
                Assert.IsFalse(match.Apply(0, [32,mine.Index,site,2]));
                Assert.AreEqual(rule == 33, match.Apply(0, [32,mine.Index,site,1]));
                Assert.AreEqual(rule == 33, mine.MinePaused);
                Assert.AreEqual(rule == 33, match.Apply(0, [32,mine.Index,site,0]));
                Assert.IsFalse(mine.MinePaused);
            }
            finally { game.Close(); }
        }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void ArenaRapidTapsRemainClearedUntilAllFourOrdersAreConfirmed()
    {
        var match = OnlineMatch.Create(0, "1234567812345678", null, null, ruleset: 33);
        var game = match.Game;
        try
        {
            var owner = game.GetPlayer(0);
            Assert.IsTrue(match.Apply(0, [1, match.Sites[0]]));
            var site = game.Map.Geometry.First(x => game.CanBuildBuilding(x, Building.Type.TrainingArena, owner));
            var arena = game.PlaceBuilding(site, Building.Type.TrainingArena, owner);
            while (!arena.IsDone) arena.BuildProgress();
            for (int i = 0; i < 4; ++i)
            {
                int next = match.DisplayedArenaRanks(arena) ^ (1 << i);
                Assert.IsTrue(match.Queue(16, arena.Index, arena.Position, (uint)next));
            }
            var batch = match.Pending.ToArray();
            match.Pending.Clear();
            Assert.AreEqual(15, arena.ArenaRanks);
            Assert.AreEqual(0, match.DisplayedArenaRanks(arena));
            foreach (var order in batch)
            {
                Assert.IsTrue(match.Apply(0, order));
                Assert.AreEqual(0, match.DisplayedArenaRanks(arena));
            }
            Assert.AreEqual(0, arena.ArenaRanks);
            Assert.IsTrue(match.Apply(0, [16, arena.Index, arena.Position, 8]));
            Assert.AreEqual(8, match.DisplayedArenaRanks(arena));
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void SurveyReservationsSurviveDrainAndTransportOrdersUseAbsoluteRanks()
    {
        var match = OnlineMatch.Create(0, "1234567812345678", null, null);
        var game = match.Game;
        try
        {
            var p = game.GetPlayer(0);
            Assert.IsTrue(match.Apply(0, [1, match.Sites[0]]));
            uint site = game.Map.Geometry.First(x => game.CanSurvey(x) && game.Map.HasOwner(x) &&
                game.Map.GetOwner(x) == 0 && game.Map.Distance(x, p.CastlePosition) < 4);
            var feedback = new System.Collections.Generic.List<string>();
            match.SurveyFeedback += feedback.Add;
            var hash = match.Checksum();
            Assert.AreEqual(Game.SurveyResult.Blocked, match.QueueSurvey(p.CastlePosition));
            Assert.AreEqual(Game.SurveyResult.Outside, match.QueueSurvey(match.Sites[1]));
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(Game.SurveyResult.Sent, match.QueueSurvey(site));
                match.Pending.Clear();
            }
            Assert.AreEqual(Game.SurveyResult.Limit, match.QueueSurvey(site));
            Assert.AreEqual(0, feedback.Count);
            Assert.AreEqual(hash, match.Checksum());
            for (int i = 0; i < 3; i++)
                Assert.IsTrue(match.Apply(0, [9, site]));
            CollectionAssert.AreEqual(new[] { "sent", "nearby", "nearby" }, feedback);
            Assert.AreEqual(Game.SurveyResult.Limit, match.QueueSurvey(site));
            var worker = game.GetPlayerSerfs(p).First(s => s.SerfType == Serf.Type.Geologist);
            match.QueueCancel(worker.Index);
            Assert.IsTrue(match.Apply(0, match.Pending.Single()));
            Assert.AreEqual("cancelled", feedback.Last());
            Assert.AreEqual(Game.SurveyResult.Sent, match.QueueSurvey(site));
            Assert.IsTrue(match.Apply(0, [22, (uint)Resource.Type.Plank, 1]));
            Assert.IsTrue(match.Apply(0, [22, (uint)Resource.Type.Plank, 4]));
            Assert.IsTrue(match.Apply(0, [22, (uint)Resource.Type.Plank, 4]));
            var order = Enumerable.Range(0, Global.NUM_RESOURCE_TYPES).Select(i => (Resource.Type)i)
                .Where(Resource.Goods.IsAvailable).OrderByDescending(p.GetFlagPriority).ToArray();
            Assert.AreEqual(Resource.Type.Plank, order[3]);
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    public void NewRoadWithFlagIsAtomicAndRejectsStaleOrders()
    {
        var match = OnlineMatch.Create(0, "1234567812345678", null, null);
        var game = match.Game;
        try
        {
            Assert.IsTrue(match.Apply(0, [1, match.Sites[0]]));
            var p = game.GetPlayer(0);
            uint start = game.Map.MoveDownRight(p.CastlePosition);
            var road = Enumerable.Range(7, 54).Select(i => game.Map.PositionAddSpirally(start, (uint)i))
                .Where(x => game.CanBuildFlag(x, p))
                .Select(x => Pathfinder.FindShortestPath(game.Map, start, x, endThere:true, landOnly:true))
                .First(r => r.Valid && match.QueueRoad(r, OnlineMatch.RoadEnd.NewFlag));
            var command = match.Pending.Single();
            Assert.IsFalse(game.Map.HasFlag(road.EndPosition));
            Assert.IsFalse(match.Apply(1, command));
            Assert.IsFalse(game.Map.HasFlag(road.EndPosition));
            Assert.IsTrue(match.Apply(0, command));
            Assert.AreNotEqual(0, game.GetFlagAtPosition(road.EndPosition).LandPaths);
            var hash = match.Checksum();
            Assert.IsFalse(match.Apply(0, command));
            Assert.IsFalse(match.Apply(0, [4, start, 2, 7]));
            Assert.IsFalse(match.Apply(0, [6, p.CastlePosition, game.GetBuildingAtPosition(p.CastlePosition).Index]));
            Assert.IsFalse(match.Apply(0, [1, uint.MaxValue]));
            Assert.IsFalse(match.Apply(1, [9, p.CastlePosition]));
            Assert.AreEqual(hash, match.Checksum());
        }
        finally { game.Close(); }
    }

    [TestMethod, TestCategory("HeadlessSmoke")]
    [DataRow("1234567812345678")]
    [DataRow("8667715887436237")]
    [DataRow("1111111111111111")]
    public void TwoHumanSettlementsAndReplay(string seed)
    {
        var a = OnlineMatch.Create(0, seed, null, null);
        var b = OnlineMatch.Create(1, seed, null, null);
        var c = OnlineMatch.Create(1, seed, null, null);
        try
        {
            Assert.AreEqual(a.Checksum(), b.Checksum());
            Assert.IsTrue(a.Game.Players.All(p => !p.IsAI));
            Assert.AreNotEqual(a.Sites[0], a.Sites[1]);
            var log = new System.Collections.Generic.List<(int tick, int seat, uint[] order)>();
            void Order(int seat, params uint[] order)
            {
                log.Add((a.Tick, seat, order));
                Assert.IsTrue(a.Apply(seat, order), string.Join(",", order));
                Assert.IsTrue(b.Apply(seat, order));
                Assert.AreEqual(a.Checksum(), b.Checksum());
            }
            foreach (int seat in new[] { 1, 0 })
            {
                Order(seat, 1, a.Sites[seat]);
                Assert.IsFalse(a.Apply(1-seat, [1, a.Sites[seat]]));
                var player = a.Game.GetPlayer((uint)seat);
                Assert.IsTrue(player.HasCastle);
                uint start = a.Game.Map.MoveDownRight(player.CastlePosition);
                var site = Enumerable.Range(7, 54).Select(i => a.Game.Map.PositionAddSpirally(player.CastlePosition, (uint)i))
                    .First(pos => a.Game.CanBuildBuilding(pos, Building.Type.Forester, player));
                Assert.IsFalse(a.Apply(1-seat, [2, site, (uint)Building.Type.Forester]));
                Order(seat, 2, site, (uint)Building.Type.Forester);
                var target = a.Game.GetBuildingAtPosition(site);
                Assert.IsFalse(a.Apply(1-seat, [6, site, target.Index]));
                Assert.IsFalse(a.Apply(1-seat, [15, target.Index, site, 1]));
                Order(seat, 15, target.Index, site, 1);
                var road = Pathfinder.FindShortestPath(a.Game.Map, start, a.Game.Map.MoveDownRight(site), landOnly:true);
                Assert.IsTrue(road.Valid);
                Order(seat, [4, start, 0, ..road.Directions.Reverse().Select(d => (uint)d)]);
                Order(seat, 19, 1);
                Order(seat, 20, 1);
                a.Advance(240);
                for (int i=0;i<48;i++) b.Advance(5);
                Assert.AreEqual(a.Checksum(), b.Checksum());
            }
            a.Advance(7500);
            b.Advance(7500);
            Assert.IsTrue(a.Game.Players.All(p => a.Game.GetPlayerBuildings(p, Building.Type.Forester).Single().IsDone));
            Assert.AreEqual(a.Checksum(), b.Checksum());
            foreach (var (tick, seat, order) in log)
            {
                c.Advance(tick - c.Tick);
                Assert.IsTrue(c.Apply(seat, order));
            }
            c.Advance(a.Tick - c.Tick);
            Assert.AreEqual(a.Checksum(), c.Checksum());
        }
        finally { a.Game.Close(); b.Game.Close(); c.Game.Close(); }
    }
}
