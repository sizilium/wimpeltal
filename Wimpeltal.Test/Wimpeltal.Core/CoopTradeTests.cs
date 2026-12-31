using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize, TestCategory("HeadlessSmoke")]
public class CoopTradeTests
{
    const string Seed = "8667715887436237";
    const uint Post = (uint)Building.Type.Merchant;
    const uint Wood = (uint)Good.Plank;

    [TestMethod]
    public void EveryMerchantKeepsItsRecipientAlsoInASavedWorld()
    {
        using var s = new Scene(humans: 3, ruleset: 39);
        var third = s.Build(2, false);
        Assert.AreEqual(-1, s.A.TradePartner);
        string before = s.Match.Checksum();
        Assert.IsTrue(s.Match.Apply(0, [37, s.A.Index, s.A.Position, 2]));
        Assert.AreEqual(2, s.A.TradePartner);
        Assert.AreEqual(before, s.Match.Checksum());
        Assert.IsFalse(s.Match.Apply(1, [37, s.A.Index, s.A.Position, 2]));
        Assert.IsFalse(s.Match.Apply(0, [37, s.A.Index, s.A.Position, 0]));
        Assert.IsFalse(s.Match.Apply(0, [37, s.A.Index, s.A.Position, 3]));
        Assert.IsFalse(s.Match.Apply(0, [37, s.A.Index, s.A.Position + 1, 1]));
        Assert.IsFalse(s.Match.Apply(0, [37, s.A.Index, s.A.Position, 99]));
        Assert.AreEqual(2, s.A.TradePartner);

        var late = OnlineMatch.Create(1, Seed, null, null, 3, 3, 6, ruleset: 39, coop: true);
        Assert.IsTrue(MatchSnapshot.Restore(late, MatchSnapshot.Write(s.Match)));
        Assert.AreEqual(2, late.Game.GetBuilding(s.A.Index).TradePartner);
        Assert.AreEqual(-1, late.Game.GetBuilding(third.Index).TradePartner);

        // A shipment is remembered too, long after it has left.
        using var road = new Scene(construct: true, ruleset: 39);
        road.Match.Advance(15000);
        road.Stock(0).SetCountOf(Good.Plank, 50);
        Assert.IsTrue(road.Match.Apply(0, road.Send(Wood)));
        Assert.AreEqual(1, road.A.TradePartner);
        Assert.IsTrue(road.Match.Apply(0, [28, road.A.Index, road.A.Position]));
        Assert.AreEqual(1, road.A.TradePartner);
    }

    sealed class Scene : IDisposable
    {
        public readonly OnlineMatch Match;
        public readonly Building A, B;
        public Game Game => Match.Game;

        public Scene(int seat = 0, bool construct = false, int humans = 2, int ruleset = 11, bool distant = false)
        {
            Match = OnlineMatch.Create(seat, Seed, null, null, humans, humans, humans + 3,
                ruleset: ruleset, coop: true);
            for (int i = 0; i < humans; ++i)
            {
                uint site = Match.Sites[i];
                if (i == 1 && distant)
                    site = Game.Map.Geometry.First(x => Game.Map.Distance(x, Match.Sites[0]) == 60 &&
                        Game.CanBuildCastle(x, Game.GetPlayer(1)) &&
                        Game.TradePath(Game.Map.MoveDownRight(Match.Sites[0]),Game.Map.MoveDownRight(x)) != null);
                Assert.IsTrue(Match.Apply(i, [1, site]));
            }
            A = Build(0, construct);
            B = Build(1, construct);
        }

        public Building Build(int seat, bool construct, Building.Type type = Building.Type.Merchant)
        {
            var player = Game.GetPlayer((uint)seat);
            var map = Game.Map;
            uint start = map.MoveDownRight(player.CastlePosition);
            foreach (int i in Enumerable.Range(7, 54))
            {
                uint site = map.PositionAddSpirally(player.CastlePosition, (uint)i);
                if (!Game.CanBuildBuilding(site, type, player)) continue;
                uint end = map.MoveDownRight(site);
                var road = Pathfinder.FindShortestPath(map, start, end, endThere:true, landOnly:true);
                if (!road.Valid || road.Length < 2 || road.Length > 6) continue;
                if (!Match.Apply(seat, [2, site, (uint)type])) continue;
                var post = Game.GetBuildingAtPosition(site);
                if (construct)
                {
                    var route = Pathfinder.FindShortestPath(map, start, end, endThere:true, landOnly:true);
                    Assert.IsTrue(route.Valid);
                    uint[] order = [4, start, 0, ..route.Directions.Reverse().Select(d => (uint)d)];
                    Assert.IsTrue(Match.Apply(seat, order));
                    Console.WriteLine($"seat {seat} castle {player.CastlePosition} site {site} post {post.Index} road {string.Join(',',order)}");
                }
                else while (!post.IsDone) post.BuildProgress();
                return post;
            }
            throw new AssertFailedException("Expected a legal trading site.");
        }

        public uint[] Send(params uint[] goods) => [26, A.Index, A.Position, B.Index, B.Position, ..goods];
        public Inventory Stock(uint owner) => Game.TradeStores(owner).Single();
        public void Finish()
        {
            for (int i = 0; i < 500 && Game.Caravans.Count > 0; ++i) Match.Advance(100);
            Assert.AreEqual(0, Game.Caravans.Count);
        }
        public void Dispose() => Game.Close();
    }

    [TestMethod]
    public void MissionReceiptsExcludeInitialSuppliesAndReturnedGoods()
    {
        using var s = new Scene(ruleset: 42);
        var game = s.Game;
        game.SetGameType((int)Game.GameType.Mission, 7);
        game.StartMissionGoals();
        uint Boards(uint owner) => game.MissionGoals(owner).Single(g => g.Key == "Plank").Current;
        Assert.AreEqual(0u, Boards(0));
        Assert.AreEqual(0u, Boards(1));
        uint start = game.Map.MoveDownRight(s.A.Position), end = game.Map.MoveDownRight(s.B.Position);
        game.Unpack(new Caravan(1, s.A, s.B, [Good.Plank], [start]), 0);
        Assert.AreEqual(0u, Boards(0));
        game.Unpack(new Caravan(2, s.A, s.B, [Good.Plank,Good.Plank], [end]), 1);
        Assert.AreEqual(2u, Boards(1));
        var flag = game.GetFlagAtPosition(end);
        flag.Player = 0;
        flag.ResetDestinationOfStolenResources();
        Assert.AreEqual(2u, Boards(0));
        Assert.AreEqual(2u, Boards(1));
    }

    // From rule 36 a load is put down at the flag. The rest waits in the shop until carriers made room.
    [TestMethod]
    public void ArrivingGoodsLieAtTheFlagAndTheRestWaitsInTheShop()
    {
        foreach (int rule in new[] { 35, 36 })
        {
            using var scene = new Scene(ruleset: rule);
            var game = scene.Game;
            var store = scene.Stock(1);
            uint boards = store.GetCountOf(Good.Plank);
            var flag = game.GetFlagAtPosition(game.Map.MoveDownRight(scene.B.Position));
            int Lying() => Enumerable.Range(0, Global.FLAG_MAX_RES_COUNT).Count(i => flag.GetResourceAtSlot(i) == Good.Plank);
            // The shop has no road yet: nobody carries anything away.
            var trip = new Caravan(900, scene.A, scene.B, [.. Enumerable.Repeat(Good.Plank, 6)],
                [game.Map.MoveDownRight(scene.B.Position)]);
            game.Unpack(trip, 1);
            if (rule == 35)
            {
                Assert.AreEqual(boards + 6, store.GetCountOf(Good.Plank));
                Assert.AreEqual(0, Lying());
                continue;
            }
            Assert.AreEqual(boards, store.GetCountOf(Good.Plank));
            Assert.AreEqual(6, Lying());
            game.Unpack(new Caravan(901, scene.A, scene.B, [Good.Stone, Good.Beer],
                [game.Map.MoveDownRight(scene.B.Position)]), 1);
            Assert.AreEqual(2, game.TradeReturns.Count);
            scene.Match.Advance(300);
            Assert.AreEqual(2, game.TradeReturns.Count);
            Assert.AreEqual(6, Lying());
            uint destination = 0;
            for (int i = 0; i < 2; i++)
            {
                var good = Good.None;
                flag.PickUpResource((uint)i, ref good, ref destination);
            }
            scene.Match.Advance(300);
            Assert.AreEqual(0, game.TradeReturns.Count);
            Assert.AreEqual(4, Lying());
        }
    }

    [TestMethod, TestCategory("CoopSimulation")]
    public void MeasureMerchantCapacity()
    {
        if (Environment.GetEnvironmentVariable("WIMPELTAL_DONKEY_RUN") != "1")
            Assert.Inconclusive("Optional continuous freight benchmark");
        foreach (var count in new[] { 1, 6 })
        foreach (var reciprocal in new[] { false, true })
        {
            using var s = new Scene(construct:true, ruleset:12,
                distant:Environment.GetEnvironmentVariable("WIMPELTAL_LONG") == "1");
            s.Match.Advance(15000);
            s.Stock(0).SetCountOf(Good.Plank, 3000);
            s.Stock(1).SetCountOf(Good.Stone, 3000);
            long before = s.Stock(1).GetCountOf(Good.Plank) + s.Stock(0).GetCountOf(Good.Stone);
            uint[] order = s.Send(Enumerable.Repeat(Wood,count).ToArray());
            order[0] = 27;
            Assert.IsTrue(s.Match.Apply(0, order));
            if (reciprocal)
                Assert.IsTrue(s.Match.Apply(1, [27, s.B.Index, s.B.Position, s.A.Index, s.A.Position,
                    ..Enumerable.Repeat((uint)Good.Stone,count)]));
            int waiting = 0, peak = 0;
            var returns = new System.Collections.Generic.HashSet<uint>();
            var trips = new System.Collections.Generic.HashSet<uint>();
            for (int i = 0; i < 1800; ++i)
            {
                s.Match.Advance(50);
                if (s.Game.TradeOrderFor(s.A)?.State.All(b => b == TradeOrder.Received) == true) ++waiting;
                foreach (uint owner in new uint[] { 0, 1 })
                    peak = Math.Max(peak, s.Game.Caravans.Count(c => c.Owner == owner));
                foreach (var c in s.Game.Caravans)
                {
                    trips.Add(c.Id);
                    if (c.Backhaul) returns.Add(c.Id);
                }
            }
            long total = s.Stock(1).GetCountOf(Good.Plank) + s.Stock(0).GetCountOf(Good.Stone) - before;
            var length = s.Game.TradePath(s.Game.Map.MoveDownRight(s.A.Position), s.Game.Map.MoveDownRight(s.B.Position)).Length - 1;
            Console.WriteLine($"FREIGHT limit={Game.DonkeysPerPost} distance={length} size={count} both={reciprocal} delivered={total} busy={waiting} peak={peak} trips={trips.Count} back={returns.Count}");
            Assert.IsTrue(total > 0 && peak <= Game.DonkeysPerPost);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PrioritySiteProtectsMaterialsUntilReleased(bool repeat)
    {
        using var s = new Scene(construct:true, ruleset:12);
        s.Match.Advance(15000);
        var site = s.Build(0, true);
        var stock = s.Stock(0);
        stock.SetCountOf(Good.Plank, 4);
        stock.SetCountOf(Good.Stone, 1);
        uint[] order = s.Send((uint)Good.Stone, Wood, Wood);
        if (repeat) order[0] = 27;
        Assert.IsTrue(s.Match.Apply(0, order));
        Assert.IsTrue(s.Match.Apply(0, [15, site.Index, site.Position, 1]));
        s.Match.Advance(1);
        var state = s.Game.TradeOrderFor(s.A).State;
        Assert.AreEqual(TradeOrder.Waiting, state[0]);
        Assert.AreEqual(TradeOrder.InTransit, state[1]);
        Assert.AreEqual(TradeOrder.Waiting, state[2]);
        Assert.IsTrue(s.Match.Apply(0, [15, site.Index, site.Position, 0]));
        stock.SetCountOf(Good.Stone, 5);
        stock.SetCountOf(Good.Plank, 8);
        for (int i = 0; i < 450 && s.Game.Caravans.Count == 0; i++) s.Match.Advance(25);
        Assert.AreEqual(1, s.Game.Caravans.Count);
        Assert.AreEqual(3, s.Game.Caravans[0].Count);
    }

    [TestMethod]
    public void SkilledPartnerAnticipatesDemandButCountsSuppliesAlreadyBooked()
    {
        using var s = new Scene(construct:true, ruleset:12);
        s.Match.Advance(15000);
        var a = s.Game.GetPlayer(0);
        var b = s.Game.GetPlayer(1);
        s.Stock(1).SetCountOf(Good.Plank, 0);
        s.Stock(1).SetCountOf(Good.Sword, 0);
        s.Stock(1).SetCountOf(Good.Shield, 2);
        s.Stock(0).SetCountOf(Good.Plank, 10);
        s.Stock(0).SetCountOf(Good.Sword, 4);
        var stock = new int[Global.NUM_RESOURCE_TYPES];
        stock[(int)Good.Plank] = 10;
        stock[(int)Good.Sword] = 4;
        Good[] Help(int skill) => CoopStrategy.Pack(s.Game, a, b, skill, stock).load;
        Assert.IsTrue(CoopStrategy.ReviewInterval(40) < CoopStrategy.ReviewInterval(6));
        Assert.IsTrue(CoopStrategy.OpeningMinute(40) < CoopStrategy.OpeningMinute(6));
        Assert.AreEqual(0, Help(6).Length);
        Assert.AreEqual(1, Help(20).Length);
        CollectionAssert.AreEquivalent(new[] { Good.Plank, Good.Plank, Good.Sword, Good.Sword }, Help(40));
        Assert.IsTrue(s.Match.Apply(0, s.Send(Wood, Wood, (uint)Good.Sword, (uint)Good.Sword)));
        CollectionAssert.AreEqual(new[] { Good.Plank }, Help(40));
        stock[(int)Good.Plank] = 8;
        Assert.AreEqual(0, Help(40).Length);
    }

    [TestMethod]
    [DataRow((int)Building.Type.WeaponSmith)]
    [DataRow((int)Building.Type.Brewery)]
    [DataRow((int)Building.Type.Mill)]
    public void OnlyCommittedLocalOutputCanBeReservedAtZero(int kind)
    {
        var type = (Building.Type)kind;
        using var s = new Scene(construct:true, ruleset:32);
        var workshop = s.Build(0, true, type);
        var stock = s.Stock(0);
        Good[] items = type switch
        {
            Building.Type.WeaponSmith => [Good.Sword, Good.Shield],
            Building.Type.Brewery => [Good.Beer, Good.Beer],
            _ => [Good.Flour]
        };
        foreach (var item in items) stock.SetCountOf(item, 0);
        foreach (var input in new[] { Good.Coal, Good.Steel, Good.Wheat }) stock.SetCountOf(input, 0);
        s.Match.Advance(25000);
        Assert.IsNotNull(workshop.AssignedWorker);
        var command = s.Send(items.Select(g => (uint)g).ToArray());
        Assert.IsFalse(s.Match.Apply(0, command));
        stock.PushResource(Good.Coal);
        stock.PushResource(Good.Steel);
        stock.PushResource(Good.Wheat);
        for (int i = 0; i < 1500; ++i)
        {
            s.Match.Advance(10);
            s.Game.TradeOffer(s.A, out _, out var offer);
            if (offer[(int)items[0]] > 0) break;
        }
        foreach (var item in items) Assert.AreEqual(0u, stock.GetCountOf(item));
        Assert.IsFalse(s.Match.Apply(0, [..command, (uint)items[0]]));
        Assert.IsFalse(s.Match.Apply(0, [27, ..command[1..]]));
        Assert.IsTrue(s.Match.Apply(0, command));
        s.Game.TradeOffer(s.A, out _, out var remaining);
        Assert.AreEqual(0, remaining[(int)items[0]]);
        for (int i = 0; i < 1200 && s.Game.Caravans.Count == 0; i++) s.Match.Advance(25);
        CollectionAssert.AreEquivalent(items, s.Game.Caravans.Single().Load);
    }

    [TestMethod]
    [DataRow(32)]
    [DataRow(33)]
    public void NearestMerchantChosenAtDepartureOnlyUnderNewRules(int ruleset)
    {
        using var s = new Scene(construct:true, ruleset:ruleset);
        s.Build(0,true);
        var nearer = s.Build(1,true);
        s.Match.Advance(15000);
        Assert.IsTrue(nearer.IsDone);
        Assert.AreSame(nearer,s.Game.NearestMerchant(s.A,1,out var path));
        Assert.AreEqual(s.Game.Map.MoveDownRight(nearer.Position),path[^1]);
        Assert.IsNull(s.Game.NearestMerchant(s.A,0,out _));
        Assert.IsNull(s.Game.NearestMerchant(s.A,2,out _));
        Assert.IsTrue(s.Match.Apply(0,s.Send(Wood)));
        for (int i = 0; i < 300 && s.Game.Caravans.Count == 0; ++i) s.Match.Advance(10);
        Assert.AreSame(ruleset >= 33 ? nearer : s.B,s.Game.Caravans.Single().Destination);
    }

    [TestMethod]
    [DataRow(32, true)]
    [DataRow(33, false)]
    [DataRow(33, true)]
    public void LosingPostBeforeDispatchKeepsOrderOnlyWithAnEligibleReplacement(int ruleset, bool replacement)
    {
        using var s = new Scene(construct:true, ruleset:ruleset);
        var fallback = replacement ? s.Build(1,true) : null;
        s.Match.Advance(15000);
        Assert.IsTrue(s.Match.Apply(0,s.Send(Wood)));
        Assert.IsTrue(s.Match.Apply(1,[6,s.B.Position,s.B.Index]));
        s.Match.Advance(1);
        if (ruleset < 33 || !replacement)
        {
            Assert.IsNull(s.Game.TradeOrderFor(s.A));
            Assert.AreEqual(0,s.Game.Caravans.Count);
            return;
        }
        Assert.AreSame(fallback,s.Game.TradeOrderFor(s.A)?.Destination);
        for (int i = 0; i < 300 && s.Game.Caravans.Count == 0; ++i) s.Match.Advance(10);
        Assert.AreSame(fallback,s.Game.Caravans.Single().Destination);
        s.Finish();
        Assert.IsNull(s.Game.TradeOrderFor(s.A));
    }

    [TestMethod]
    public void EachPostSendsOneDonkeyAndRunsItsOwnOrder()
    {
        using var s = new Scene(construct:true, ruleset:12);
        var second = s.Build(0, true);
        s.Match.Advance(15000);
        Assert.IsTrue(second.IsDone);
        uint before = s.Stock(1).GetCountOf(Good.Plank);
        Assert.IsTrue(s.Match.Apply(0,s.Send(Wood)));
        Assert.IsTrue(s.Match.Apply(0,[26, second.Index, second.Position, s.B.Index, s.B.Position, Wood]));
        for (int i = 0; i < 300 && s.Game.Caravans.Count < 2; ++i) s.Match.Advance(10);
        Assert.AreEqual(2, s.Game.Caravans.Count);
        Assert.AreEqual(2, s.Game.Caravans.Select(c => c.Source).Distinct().Count());
        Assert.IsFalse(s.Match.Apply(0,s.Send(Wood)));
        Assert.IsFalse(s.Match.Apply(0,[26, second.Index, second.Position, s.B.Index, s.B.Position, Wood]));
        s.Finish();
        Assert.AreEqual(before+2, s.Stock(1).GetCountOf(Good.Plank));
    }

    [TestMethod]
    public void OrdinaryMultiplayerDoesNotOfferTradeOrAcceptTradeOrders()
    {
        var match = OnlineMatch.Create(0, Seed, null, null, ruleset:11);
        try
        {
            Assert.IsTrue(match.Apply(0,[1,match.Sites[0]]));
            var game = match.Game;
            var player = game.GetPlayer(0);
            uint site = game.Map.Geometry.First(x => game.CanBuildBuilding(x,Building.Type.Residence,player));
            Assert.IsFalse(game.CanBuildBuilding(site,Building.Type.Merchant,player));
            Assert.IsFalse(match.Apply(0,[2,site,Post]));
            Assert.IsFalse(match.Apply(0,[26,1,site,2,site,Wood]));
        }
        finally { match.Game.Close(); }
    }

    [TestMethod]
    public void CarriersSupplyBothLoadsAndAnActiveTripFinishesAfterStop()
    {
        using var host = new Scene(construct:true, ruleset:12);
        using var guest = new Scene(1, construct:true, ruleset:12);
        var command = host.Send(Wood,Wood,Wood,0,2,5);
        command[0] = 27;
        uint[] stop = [28,host.A.Index,host.A.Position];
        foreach (var s in new[] { host, guest })
        {
            s.Match.Advance(15000);
            s.Stock(0).SetCountOf(Good.Bread, 2);
            uint stock = s.Stock(0).GetCountOf(Good.Plank);
            Assert.IsTrue(s.Match.Apply(0, command));
            Assert.IsFalse(s.Match.Apply(1, stop));
            Assert.IsFalse(s.Match.Apply(0, command));
            Assert.AreEqual(stock, s.Stock(0).GetCountOf(Good.Plank));
            Assert.AreEqual(0, s.Game.Caravans.Count);
        }
        uint before = host.Stock(1).GetCountOf(Good.Plank);
        bool partial = false, queued = false;
        int ticks = 0;
        while (ticks < 35000 && !host.Game.Caravans.Any(c => c.Id == 2))
        {
            host.Match.Advance(25);
            ticks += 25;
            var states = host.Game.TradeOrderFor(host.A).State;
            queued |= states.Contains(TradeOrder.InTransit);
            partial |= states.Contains(TradeOrder.Received) && !host.Game.Caravans.Any();
        }
        Console.WriteLine($"Second departure after {ticks} ticks");
        Assert.IsTrue(queued && partial);
        Assert.AreEqual(2u, host.Game.Caravans.Single().Id);
        guest.Match.Advance(ticks);
        Assert.AreEqual(host.Match.Checksum(), guest.Match.Checksum());
        foreach (var s in new[] { host, guest })
        {
            Assert.IsTrue(s.Match.Apply(0,stop));
            Assert.IsFalse(s.Match.Apply(0,stop));
            s.Finish();
            s.Match.Advance(1000);
            Assert.AreEqual(before + 6,s.Stock(1).GetCountOf(Good.Plank));
            Assert.AreEqual(0,s.Game.TradeOrders.Count);
        }
        Assert.AreEqual(host.Match.Checksum(), guest.Match.Checksum());
    }

    [TestMethod]
    public void NoRoadNoStockAndOldCoopKeepsItsRules()
    {
        using var s = new Scene(ruleset:12);
        Assert.AreEqual(Game.TradeStatus.Disconnected, s.Game.Trade(s.Game.GetPlayer(0),s.Send(Wood),true));
        Assert.IsFalse(s.Game.TradeStock(s.A).Any(i => i > 0));
        using var old = new Scene();
        var repeat = old.Send(Wood);
        repeat[0] = 27;
        Assert.IsFalse(old.Match.Apply(0,repeat));
        Assert.IsFalse(old.Match.Apply(0,[28,old.A.Index,old.A.Position]));
        Assert.IsFalse(old.Game.BuildingAvailableTo(Building.Type.Merchant,old.Game.GetPlayer(2)));
        Assert.IsTrue(old.Match.Apply(0,old.Send(Wood)));
        Assert.AreEqual(1,old.Game.Caravans.Count);
    }

    [TestMethod]
    public void SixItemsTravelOnceAndCanBeReplayedMidTrip()
    {
        using var host = new Scene(construct:true);
        using var guest = new Scene(1,construct:true);
        foreach (var s in new[]{host,guest})
        {
            Assert.IsFalse(s.Match.Apply(0,s.Send(Wood)));
            s.Match.Advance(15000);
            Assert.IsTrue(s.A.IsDone && s.B.IsDone);
            s.Stock(0).SetCountOf(Good.Beer,2);
        }
        uint[] cmd = host.Send(Wood,Wood,Wood,26,26,9);
        uint start = host.Stock(0).GetCountOf(Good.Plank), end = host.Stock(1).GetCountOf(Good.Plank);
        Assert.IsTrue(host.Match.Apply(0,cmd));
        Assert.IsFalse(host.Match.Apply(0,cmd));
        Assert.AreEqual(6,host.Game.Caravans.Single().Count);
        Assert.AreEqual(start-3,host.Stock(0).GetCountOf(Good.Plank));
        Assert.AreEqual(end,host.Stock(1).GetCountOf(Good.Plank));
        host.Match.Advance(401);
        Assert.IsTrue(guest.Match.Apply(0,cmd));
        guest.Match.Advance(123);
        guest.Match.Advance(278);
        Assert.AreEqual(host.Match.Checksum(),guest.Match.Checksum());
        host.Finish();
        guest.Finish();
        Assert.AreEqual(host.Match.Checksum(),guest.Match.Checksum());
        Assert.AreEqual(2u,host.Stock(1).GetCountOf(Good.Beer));
        Assert.AreEqual(0u,host.Stock(0).GetCountOf(Good.Beer));
        Assert.AreEqual(end+3,host.Stock(1).GetCountOf(Good.Plank));
        Assert.IsTrue(host.Match.Apply(0,host.Send(Wood)));
    }

    [TestMethod]
    public void InvalidOrdersNeverDebitTheSenderEvenWithThreeAllies()
    {
        using var s = new Scene(humans:3);
        var before = s.Match.Checksum();
        Assert.IsFalse(s.Match.Apply(0,s.Send()));
        Assert.IsFalse(s.Match.Apply(0,s.Send(Wood,Wood,Wood,Wood,Wood,Wood,Wood)));
        Assert.IsFalse(s.Match.Apply(1,s.Send(Wood)));
        Assert.IsFalse(s.Match.Apply(3,s.Send(Wood)));
        Assert.IsFalse(s.Match.Apply(0,[26,s.A.Index,s.A.Position,s.A.Index,s.A.Position,Wood]));
        Assert.IsFalse(s.Match.Apply(0,[26,s.A.Index,s.A.Position,s.B.Index,s.B.Position+1,Wood]));
        Assert.IsFalse(s.Match.Apply(0,[26,uint.MaxValue,s.A.Position,s.B.Index,s.B.Position,Wood]));
        foreach (var bad in new[]{8u,23u,27u,256u,uint.MaxValue})
            Assert.IsFalse(s.Match.Apply(0,s.Send(Wood,bad)));
        Assert.AreEqual(before,s.Match.Checksum());
        s.Stock(0).SetCountOf(Good.Plank,1);
        Assert.IsFalse(s.Match.Apply(0,s.Send(Wood,Wood)));
        Assert.AreEqual(1u,s.Stock(0).GetCountOf(Good.Plank));
        Assert.IsTrue(s.Match.Apply(0,s.Send(Wood)));
    }

    [TestMethod]
    public void LosingTheDestinationReturnsTheWholeLoadOnce()
    {
        using var s = new Scene();
        var a = s.Stock(0);
        var b = s.Stock(1);
        a.SetCountOf(Good.Beer,6);
        Assert.IsTrue(s.Match.Apply(0,s.Send(26,26,26,26,26,26)));
        s.Match.Advance(175);
        Assert.AreEqual(0u,a.GetCountOf(Good.Beer));
        Assert.IsTrue(s.Match.Apply(1,[6,s.B.Position,s.B.Index]));
        s.Finish();
        s.Match.Advance(500);
        Assert.AreEqual(6u,a.GetCountOf(Good.Beer));
        Assert.AreEqual(0u,b.GetCountOf(Good.Beer));
    }

    [TestMethod]
    public void TwoIncomingDonkeysAndAnOutgoingOneUseSeparateStocks()
    {
        using var s = new Scene(humans:3);
        var c = s.Build(2,false);
        var a = s.Stock(0);
        var b = s.Stock(1);
        var third = s.Stock(2);
        a.SetCountOf(Good.Beer,6);
        b.SetCountOf(Good.Beer,3);
        third.SetCountOf(Good.Beer,2);
        Assert.IsTrue(s.Match.Apply(0,[26,s.A.Index,s.A.Position,c.Index,c.Position,26,26,26,26,26,26]));
        Assert.IsTrue(s.Match.Apply(1,[26,s.B.Index,s.B.Position,c.Index,c.Position,26,26,26]));
        Assert.IsTrue(s.Match.Apply(2,[26,c.Index,c.Position,s.B.Index,s.B.Position,26,26]));
        Assert.AreEqual(3,s.Game.Caravans.Count);
        s.Finish();
        Assert.AreEqual(0u,a.GetCountOf(Good.Beer));
        Assert.AreEqual(2u,b.GetCountOf(Good.Beer));
        Assert.AreEqual(9u,third.GetCountOf(Good.Beer));
    }

    [TestMethod]
    public void NewlyBlockedPathReplansAndFullDestinationReturnsGoods()
    {
        using var s = new Scene();
        var a = s.Stock(0);
        var b = s.Stock(1);
        a.SetCountOf(Good.Beer,2);
        Assert.IsTrue(s.Match.Apply(0,s.Send(26,26)));
        var pack = s.Game.Caravans.Single();
        uint blocked = pack.Path.Skip(2).First(t => s.Game.Map.GetObject(t) == Map.Object.None && s.Game.Map.Paths(t) == 0);
        s.Game.Map.SetObject(blocked,Map.Object.Tree0,-1);
        b.SetCountOf(Good.Beer,49999);
        for (int i=0; i<20000 && s.Game.Caravans.Count != 0; ++i)
        {
            s.Match.Advance(1);
            Assert.AreNotEqual(blocked,pack.From);
        }
        Assert.AreEqual(0,s.Game.Caravans.Count);
        Assert.AreEqual(2u,a.GetCountOf(Good.Beer));
        Assert.AreEqual(49999u,b.GetCountOf(Good.Beer));
    }

    [TestMethod]
    public void BlockedFlagAndTreesAreNotTraversed()
    {
        using var s = new Scene();
        var map = s.Game.Map;
        var flag = map.MoveDownRight(s.B.Position);
        var amount = s.Stock(0).GetCountOf(Good.Plank);
        for (Direction d = Direction.Right; d <= Direction.Up; ++d)
        {
            var tile = map.Move(flag,d);
            if (!map.HasBuilding(tile) && !map.HasFlag(tile))
                map.SetObject(tile,Map.Object.Tree0,-1);
        }
        Assert.AreEqual(Game.TradeStatus.NoPath,s.Game.Trade(s.Game.GetPlayer(0),s.Send(Wood),true));
        Assert.AreEqual(amount,s.Stock(0).GetCountOf(Good.Plank));
        Assert.AreEqual(0,s.Game.Caravans.Count);
    }
}
