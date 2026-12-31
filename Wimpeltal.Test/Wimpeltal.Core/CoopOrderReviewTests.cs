using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal.Test.Core;

[TestClass, DoNotParallelize, TestCategory("HeadlessSmoke")]
public class CoopOrderReviewTests
{
    static Notification[] Arrivals(Player player)
    {
        var letters = new System.Collections.Generic.List<Notification>();
        while (player.HasAnyNotification)
        {
            var letter = player.PopNotification();
            if (letter.NotificationType == Notification.Type.TradeArrival) letters.Add(letter);
        }
        return letters.ToArray();
    }

    // Use the legal opening from the browser replay, including real road construction.
    static OnlineMatch Start(int seat = 0)
    {
        var match = OnlineMatch.Create(seat, "8667715887436237", null, null, 2, 2, 5, ruleset: 12, coop: true);
        Assert.IsTrue(match.Apply(0, [1, 126]));
        Assert.IsTrue(match.Apply(1, [1, 2567]));
        Assert.IsTrue(match.Apply(0, [2, 383, (uint)Building.Type.Merchant]));
        Assert.IsTrue(match.Apply(0, [4, 255, 0, 1, 2]));
        Assert.IsTrue(match.Apply(1, [2, 2697, (uint)Building.Type.Merchant]));
        Assert.IsTrue(match.Apply(1, [4, 2696, 0, 1, 0]));
        match.Advance(15000);
        return match;
    }

    [TestMethod]
    public void InspectingTheMerchantDuringLoadingDoesNotChangeReplay()
    {
        var host = Start();
        var guest = Start(1);
        try
        {
            uint[] command = [26, 3, 383, 4, 2697, 7, 7, 7, 7, 7, 7];
            foreach (var match in new[] { host, guest })
            {
                match.Advance(24800 - match.Tick);
                Assert.IsTrue(match.Apply(0, command));
            }
            var source = host.Game.GetBuilding(3);
            int departure = 0, arrival = 0, home = 0;
            while (host.Tick < 36250)
            {
                _ = host.Game.TradeStock(source);
                host.Advance(25);
                if (departure == 0 && host.Game.Caravans.Count > 0) departure = host.Tick;
                if (arrival == 0 && host.Game.Caravans.Any(c => c.Delivered)) arrival = host.Tick;
                if (home == 0 && arrival != 0 && host.Game.Caravans.Count == 0) home = host.Tick;
                if (host.Tick != 30250 && host.Tick != 36250) continue;
                guest.Advance(host.Tick - guest.Tick);
                Assert.AreEqual(host.Checksum(), guest.Checksum());
            }
            System.Console.WriteLine($"Departure {departure}, arrival {arrival}, home {home}.");
            Assert.IsTrue(departure > 0 && departure < arrival && arrival < home);
            Assert.AreEqual(0, host.Game.Caravans.Count);
        }
        finally { guest.Game.Close(); host.Game.Close(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void CancelWithFullStoreRefundsExactlyOnceAfterSpaceOpens(bool fullFlag)
    {
        var match = Start();
        var game = match.Game;
        try
        {
            var stock = game.TradeStores(0).Single();
            stock.SetCountOf(Good.Beer, 1);
            Assert.IsTrue(match.Apply(0, [27, 3, 383, 4, 2697, (uint)Good.Beer, (uint)Good.Plank]));
            var order = game.TradeOrders.Single();
            for (int i = 0; i < 5000 && order.State[0] != TradeOrder.Received; ++i) match.Advance(1);
            Assert.AreEqual(TradeOrder.Received, order.State[0]);
            Assert.AreEqual(0, game.Caravans.Count);
            Assert.AreEqual(0u, stock.GetCountOf(Good.Beer));
            var flag = game.GetFlag(order.Source.FlagIndex);
            if (fullFlag)
                while (flag.DropResource(Good.Stone, 0)) { }
            stock.SetCountOf(Good.Beer, 50000);
            Assert.IsTrue(match.Apply(0, [28, 3, 383]));
            Assert.IsFalse(match.Apply(0, [28, 3, 383]));
            match.Advance(4500);
            stock.SetCountOf(Good.Beer, 49998);
            match.Advance(12000);
            Assert.AreEqual(49999u, stock.GetCountOf(Good.Beer));
            Assert.AreEqual(0u, game.TradeStores(1).Single().GetCountOf(Good.Beer));
            Assert.AreEqual(0, game.TradeOrders.Count);
            Assert.AreEqual(0, game.Caravans.Count);
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(true), DataRow(false)]
    public void OneOffRequestsReserveOnlyMissingWeaponsAndBeerAndCanBeCancelled(bool cancel)
    {
        var match = Start();
        var game = match.Game;
        try
        {
            var stock = game.TradeStores(0).Single();
            var items = new[] { Good.Sword, Good.Shield, Good.Beer };
            foreach (var item in items) stock.SetCountOf(item, 0);
            uint[] command = [26, 3, 383, 4, 2697, ..items.Select(item => (uint)item)];
            Assert.IsFalse(match.Apply(0, command));
            game.PriorityTrade = true;
            Assert.IsFalse(match.Apply(0, command));
            Assert.IsFalse(match.Apply(0, [27, 3, 383, 4, 2697, (uint)Good.Beer]));
            foreach (var item in items) stock.PushResource(item);
            Assert.IsTrue(match.Apply(0, command));
            foreach (var item in items)
            {
                Assert.AreEqual(0u, game.LocalStock(stock, item));
                stock.PushResource(item);
                Assert.AreEqual(1u, game.LocalStock(stock, item));
                stock.PopResource(item);
            }
            Assert.AreEqual(0u, stock.TrainingSets);
            if (cancel)
            {
                Assert.IsTrue(match.Apply(0, [28, 3, 383]));
                Assert.AreEqual(1u, stock.TrainingSets);
                Assert.AreEqual(1u, game.LocalStock(stock, Good.Beer));
                return;
            }
            // Fresh beer on the staffed road should go straight to the post.
            stock.PopResource(Good.Beer);
            var origin = game.GetFlagAtPosition(255);
            Assert.IsTrue(origin.DropResource(Good.Beer, 0));
            origin.Update();
            Assert.AreEqual(1u, game.TradeOrders.Single().EnRoute(Good.Beer));
            match.Advance(15000);
            CollectionAssert.AreEquivalent(items, Arrivals(game.GetPlayer(1)).Single().Cargo);
            Assert.AreEqual(0, game.TradeOrders.Count);
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(26u, true), DataRow(27u, true), DataRow(27u, false)]
    public void WeaponsCanBeOrderedBeforeTheyExistAndRecruitsLeaveThem(uint kind, bool rules)
    {
        var match = Start();
        var game = match.Game;
        try
        {
            game.PriorityTrade = true;
            game.StoreRules = rules;
            var stock = game.TradeStores(0).Single();
            var pair = new[] { Good.Sword, Good.Shield };
            foreach (var item in pair) stock.SetCountOf(item, rules ? 0u : 1u);
            uint[] command = [kind, 3, 383, 4, 2697, ..pair.Select(item => (uint)item)];
            Assert.IsTrue(match.Apply(0, command));
            if (!rules)
            {
                Assert.AreEqual(1u, stock.TrainingSets);
                return;
            }
            foreach (var item in pair) stock.PushResource(item);
            Assert.AreEqual(0u, stock.TrainingSets);
            foreach (var item in pair) stock.PushResource(item);
            Assert.AreEqual(1u, stock.TrainingSets);
            foreach (var item in pair) stock.PopResource(item);
            match.Advance(15000);
            CollectionAssert.AreEquivalent(pair, Arrivals(game.GetPlayer(1)).Single().Cargo);
            if (kind == 26) Assert.AreEqual(0, game.TradeOrders.Count);
            else Assert.IsTrue(match.Apply(0, [28, 3, 383]));
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(false, true), DataRow(true, true), DataRow(false, false)]
    public void ExpressTradeBeatsNormalCargoOnlyForNewOneOffOrders(bool repeat, bool enabled)
    {
        var match = Start();
        var game = match.Game;
        try
        {
            game.PriorityTrade = enabled;
            var stock = game.TradeStores(0).Single();
            stock.SetCountOf(Good.Beer, 2);
            Assert.IsTrue(match.Apply(0, [repeat ? 27u : 26u, 3, 383, 4, 2697, (uint)Good.Beer]));
            var order = game.TradeOrders.Single();
            order.State[0] = TradeOrder.InTransit;
            uint dest = order.Source.FlagIndex;
            Assert.IsFalse(game.IsExpressTrade(0, Good.Beer, game.GetFlagAtPosition(255).Index));
            Assert.IsFalse(game.IsExpressTrade(0, Good.Plank, dest));
            Assert.IsFalse(game.IsExpressTrade(1, Good.Beer, dest));
            Assert.AreEqual(enabled && !repeat, game.IsExpressTrade(0, Good.Beer, dest));
            stock.AddToQueue(Good.Plank, 0);
            stock.AddToQueue(Good.Beer, dest);
            Good first = Good.None;
            uint address = 0;
            stock.GetResourceFromQueue(ref first, ref address, forTransport:true);
            Assert.AreEqual(enabled && !repeat ? Good.Beer : Good.Plank, first);
            var origin = game.GetFlagAtPosition(255);
            Assert.IsTrue(origin.DropResource(Good.Plank, dest));
            Assert.IsTrue(origin.DropResource(Good.Beer, dest));
            origin.Update();
            var direction = Direction.DownRight;
            Assert.IsTrue(origin.IsScheduled(direction));
            Assert.AreEqual(first, origin.GetResourceAtSlot((int)origin.ScheduledSlot(direction)));
            Assert.IsTrue(match.Apply(0, [28, 3, 383]));
            Assert.IsFalse(game.IsExpressTrade(0, Good.Beer, dest));
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(false, true), DataRow(true, true), DataRow(false, false)]
    public void PreferredSiteComesBeforeAMerchantOrderUnderRule39(bool repeat, bool rules)
    {
        var match = Start();
        var game = match.Game;
        try
        {
            game.PriorityTrade = true;
            game.RulesV39 = rules;
            var stock = game.TradeStores(0).Single();
            stock.SetCountOf(Good.Beer, 2);
            Assert.IsTrue(match.Apply(0, [repeat ? 27u : 26u, 3, 383, 4, 2697, (uint)Good.Beer]));
            var order = game.TradeOrders.Single();
            order.State[0] = TradeOrder.InTransit;
            uint dest = order.Source.FlagIndex;
            Assert.AreEqual(repeat ? 12 : 24, game.TradeBonus(0, Good.Beer, dest));
            Assert.AreEqual(0, game.TradeBonus(0, Good.Plank, dest));
            Assert.AreEqual(0, game.TradeBonus(1, Good.Beer, dest));

            uint place = 0;
            while (!match.Apply(0, [2, place, (uint)Building.Type.Sawmill])) ++place;
            var site = game.Buildings.Last(b => b.BuildingType == Building.Type.Sawmill && b.Player == 0);
            if (!site.CanPrioritizeConstruction) site.DoneLeveling();
            Assert.IsTrue(site.SetConstructionPriority(true));
            stock.AddToQueue(Good.Beer, dest);
            stock.AddToQueue(Good.Plank, site.FlagIndex);
            Good first = Good.None;
            uint address = 0;
            stock.GetResourceFromQueue(ref first, ref address, forTransport: true);
            Assert.AreEqual(rules || repeat ? Good.Plank : Good.Beer, first);
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(true), DataRow(false)]
    public void StandingOrderRespectsPlankReserveWhilePreparingNextLoad(bool replay)
    {
        var match = Start();
        var game = match.Game;
        try
        {
            var stock = game.TradeStores(0).Single();
            var partner = game.TradeStores(1).Single();
            uint before = partner.GetCountOf(Good.Plank);
            if (replay) match.ReplayUntil = match.Tick + 8500;
            stock.SetCountOf(Good.Plank, Player.SawmillPlankReserve + 1);
            Assert.IsTrue(match.Apply(0, [27, 3, 383, 4, 2697, (uint)Good.Plank]));
            match.Advance(8500);
            Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Good.Plank));
            Assert.AreEqual(before + 1, partner.GetCountOf(Good.Plank));
            stock.PushResource(Good.Plank);
            match.Advance(8500);
            Assert.AreEqual(Player.SawmillPlankReserve, stock.GetCountOf(Good.Plank));
            Assert.AreEqual(before + 2, partner.GetCountOf(Good.Plank));
            Assert.AreEqual(replay ? 0 : 1, Arrivals(game.GetPlayer(1)).Length);
            Assert.AreEqual(0, Arrivals(game.GetPlayer(0)).Length);
        }
        finally { game.Close(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void BackhaulIsCountedOnceAndRefundedToPartnerOnLossOfHomePost(bool loseHome)
    {
        var match = Start();
        var game = match.Game;
        try
        {
            var a = game.TradeStores(0).Single();
            var b = game.TradeStores(1).Single();
            uint plankBefore = b.GetCountOf(Good.Plank);
            b.SetCountOf(Good.Beer, 1);
            Assert.IsTrue(match.Apply(0, [26, 3, 383, 4, 2697, (uint)Good.Plank]));
            for (int i = 0; i < 5000 && game.Caravans.Count == 0; ++i) match.Advance(1);
            var trip = game.Caravans.Single();
            Assert.IsTrue(match.Apply(1, [26, 4, 2697, 3, 383, (uint)Good.Beer]));
            for (int i = 0; i < 5000 && !trip.Backhaul; ++i) match.Advance(1);
            Assert.IsTrue(trip.Backhaul);
            Assert.AreEqual(1, game.Caravans.Count);
            Assert.AreEqual(0, game.TradeOrders.Count);
            Assert.AreEqual(1, CoopStrategy.ProjectedStock(game, game.GetPlayer(0))[(int)Good.Beer]);
            Assert.AreEqual(0, CoopStrategy.ProjectedStock(game, game.GetPlayer(1))[(int)Good.Beer]);
            Assert.AreEqual(0u, a.GetCountOf(Good.Beer));
            Assert.AreEqual(0u, b.GetCountOf(Good.Beer));
            if (loseHome) Assert.IsTrue(match.Apply(0, [6, 383, 3]));
            match.Advance(9000);
            Assert.AreEqual(0, game.Caravans.Count);
            Assert.AreEqual(loseHome ? 0u : 1u, a.GetCountOf(Good.Beer));
            Assert.AreEqual(loseHome ? 1u : 0u, b.GetCountOf(Good.Beer));
            Assert.AreEqual(plankBefore + 1, b.GetCountOf(Good.Plank));
            var outbound = Arrivals(game.GetPlayer(1)).Single();
            Assert.AreEqual(2697u, outbound.Position);
            CollectionAssert.AreEqual(new[] { Good.Plank }, outbound.Cargo);
            var returned = Arrivals(game.GetPlayer(0));
            Assert.AreEqual(loseHome ? 0 : 1, returned.Length);
            if (!loseHome) CollectionAssert.AreEqual(new[] { Good.Beer }, returned.Single().Cargo);
        }
        finally { game.Close(); }
    }
}
