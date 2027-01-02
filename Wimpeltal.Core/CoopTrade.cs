using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// Online saves replay commands, including departures. All movement and stock
// changes are driven by the shared 50 Hz clock, never by the local view.
internal sealed class Caravan
{
    internal const int Capacity = 6;
    internal const int UnloadTicks = 35;
    internal readonly uint Id, Owner, Recipient;
    internal readonly Building Source, Destination;
    internal Good[] Load { get; private set; }
    internal bool Backhaul { get; private set; }
    internal TradeOrder Order { get; private set; }
    internal void LoadForHome(TradeOrder order)
    {
        Order = order;
        Load = order.Load;
        Backhaul = true;
        Delivered = false;
    }
    internal uint[] Path;
    internal int Leg, Elapsed, Completed, Stop, Retries;
    internal uint Last;
    internal bool Returning, Delivered;
    internal uint From => Path[Leg];
    internal uint To => Path[Math.Min(Leg + 1, Path.Length - 1)];
    internal uint Previous => Leg == 0 ? Last : Path[Leg - 1];
    internal uint Next => Path[Math.Min(Leg + 2, Path.Length - 1)];
    // The field he stands on, for whoever shoots at him.
    internal uint At => Progress < .5f ? From : To;
    internal int Count => Delivered ? 0 : Load.Length;
    internal Good Cargo => Delivered ? Good.None : Load[0];
    internal int Duration = 46;
    internal float Progress => (float)Elapsed / Duration;
    internal float Traveled => Completed + Progress;
    internal bool Waiting => Stop > 0 || From == To;

    internal Caravan(uint id, Building source, Building destination, Good[] load, uint[] path, TradeOrder order = null)
    {
        Id = id;
        Order = order;
        Source = source;
        Destination = destination;
        Owner = source.Player;
        Recipient = destination.Player;
        Load = load;
        Path = path;
        Last = path[0];
    }
}

public partial class Game
{
    readonly List<Caravan> caravans = new();
    uint nextCaravan;
    internal IReadOnlyList<Caravan> Caravans => caravans;
    internal bool BuildingAvailableTo(Building.Type type, Player player) =>
        Building.IsAvailable(type) && (type switch
        {
            Building.Type.Residence => Unlocked(3),
            Building.Type.TrainingArena => Unlocked(5),
            Building.Type.Bowyer => BowRules,
            Building.Type.Harbour or Building.Type.Shipyard => SeafaringUnlocked,
            _ => true
        }) || (type == Building.Type.Merchant && IsCoop &&
            player != null && Online != null && (Online.IsHumanSeat((int)player.Index) ||
                TeamPlanning && player.IsAI && StandingCastle(player) != null));

    internal bool ReadyMerchant(Building b) =>
        b is { BuildingType: Building.Type.Merchant, IsDone: true, IsBurning: false } &&
        BuildingAvailableTo(b.BuildingType, GetPlayer(b.Player)) &&
        GetBuilding(b.Index) == b && GetFlagAtPosition(Map.MoveDownRight(b.Position)) is { } flag &&
        flag.Index == b.FlagIndex && flag.Player == b.Player && TakesOrders(GetPlayer(b.Player));

    // A post draws from actual unreserved inventory, not the statistics of
    // goods produced, carried by porters or already booked for delivery.
    internal IEnumerable<Inventory> TradeStores(uint owner) =>
        Inventories.Where(i => i.Player == owner && GetBuilding(i.Building) is { IsBurning: false } b &&
            b.Player == owner && b.HasInventory() && b.Inventory == i);

    internal int[] TradeStock(uint owner) => StockIn(TradeStores(owner));

    internal static int[] StockIn(IEnumerable<Inventory> stores)
    {
        int[] result = new int[Global.NUM_RESOURCE_TYPES];
        foreach (var store in stores)
            for (int i = 0; i < result.Length; ++i)
                if (Resource.Goods.IsAvailable((Good)i)) result[i] += (int)store.GetCountOf((Good)i);
        return result;
    }

    internal enum TradeStatus { Sent, Invalid, Busy, Stock, NoPath, Full, Disconnected }

    internal bool CanTradeWith(Building source, uint seat) => RulesV39 && IsCoop && ReadyMerchant(source) &&
        seat < PlayerCount && seat != source.Player && AreAllies(source.Player, seat);

    // Order 37: the player picked a recipient without sending anything yet.
    internal bool ChooseTradePartner(Player player, uint post, uint pos, uint seat)
    {
        if (GetBuilding(post) is not { } source || source.Player != player.Index || source.Position != pos ||
            !CanTradeWith(source, seat)) return false;
        source.TradePartner = (int)seat;
        return true;
    }

    internal bool TryTrade(Player player, uint[] command) =>
        Trade(player, command, true) == TradeStatus.Sent;

    internal TradeStatus Trade(Player player, uint[] cmd, bool execute)
    {
        if (TeamPlanning && cmd is [28, var post, var pos])
        {
            var order = TradeOrderFor(GetBuilding(post));
            if (order == null || order.Owner != player?.Index || order.Source.Position != pos ||
                !ReadyMerchant(order.Source) || WinningPlayer >= 0) return TradeStatus.Invalid;
            if (execute) CancelTrade(order);
            return TradeStatus.Sent;
        }
        if (!IsCoop || cmd is not [26 or 27, var home, var start, var target, var end, _, ..] ||
            (cmd[0] == 27 && !TeamPlanning) ||
            cmd.Length > 5 + Caravan.Capacity || player == null || WinningPlayer >= 0)
            return TradeStatus.Invalid;
        var source = GetBuilding(home);
        var dest = GetBuilding(target);
        if (!ReadyMerchant(source) || !ReadyMerchant(dest) || source.Position != start || dest.Position != end ||
            source.Player != player.Index || dest.Player == player.Index || !AreAllies(player.Index, dest.Player))
            return TradeStatus.Invalid;
        if (TradeOrderFor(source) != null || caravans.Count(c => c.Source == source) >= DonkeysPerPost)
            return TradeStatus.Busy;
        var load = new Good[cmd.Length - 5];
        var available = TradeOffer(source, out var stock, out var limit);
        if (TeamPlanning && available.Length == 0) return TradeStatus.Disconnected;
        var allowed = (cmd[0] == 26 || TradePreorder(player.Index)) && !player.IsAI ? limit : stock;
        for (int i = 0; i < load.Length; ++i)
        {
            uint value = cmd[i + 5];
            if (value >= stock.Length || !Resource.Goods.IsAvailable((Good)value)) return TradeStatus.Invalid;
            load[i] = (Good)value;
            if (--allowed[value] < 0) return TradeStatus.Stock;
        }
        if (!CanReceive(dest.Player, load)) return TradeStatus.Full;
        var path = TradePath(Map.MoveDownRight(start), Map.MoveDownRight(end), out _, TradeDanger(player.Index));
        if (path == null) return TradeStatus.NoPath;
        if (execute)
        {
            source.TradePartner = (int)dest.Player;
            if (TeamPlanning)
            {
                tradeOrders.Add(new TradeOrder(source, dest, load, cmd[0] == 27, GameTime));
                return TradeStatus.Sent;
            }
            // Preserve immediate departures in existing rule 11 replays.
            var stores = NearestStores(player.Index, start);
            foreach (var good in load)
                stores.First(s => s.GetCountOf(good) > 0).PopResource(good);
            caravans.Add(new Caravan(++nextCaravan, source, dest, load, path));
        }
        return TradeStatus.Sent;
    }

    Inventory[] NearestStores(uint owner, uint position) => TradeStores(owner)
        .OrderBy(i => Map.Distance(position, GetBuilding(i.Building).Position)).ThenBy(i => i.Index).ToArray();

    bool CanReceive(uint owner, Good[] load)
    {
        var stores = TradeStores(owner).ToArray();
        return load.GroupBy(g => g).All(group =>
            stores.Sum(s => Math.Max(0L, 50000L - s.GetCountOf(group.Key))) >= group.Count());
    }

    internal void Unpack(Caravan c, uint owner)
    {
        var post = (c.Backhaul || owner == c.Owner ? c.Source : c.Destination);
        if (MerchantFlagRules && ReadyMerchant(post) && post.Player == owner && c.From == Map.MoveDownRight(post.Position))
        {
            // Carriers take the goods from here. What finds no room at the flag waits in the shop.
            foreach (var good in c.Load)
                if (!UnloadAtPost(owner, post.Position, good)) tradeReturns.Add((owner, post.Position, good));
        }
        else
        {
            var stores = NearestStores(owner, c.From);
            foreach (var good in c.Load)
                (stores.FirstOrDefault(s => s.GetCountOf(good) < 50000 && !s.Blocks(good)) ??
                    stores.First(s => s.GetCountOf(good) < 50000)).PushResource(good);
        }
        if (c.Backhaul || owner == c.Recipient)
        {
            uint sender = c.Backhaul ? c.Recipient : c.Owner;
            if (HasMissionGoals && sender != owner)
                foreach (var good in c.Load) RecordMissionGoods(good, owner);
            var recipient = GetPlayer(owner);
            if (c.Order?.ArrivalReported != true)
            {
                if (c.Order != null) c.Order.ArrivalReported = true;
                if (!recipient.IsAI && (Online == null || Online.Tick >= Online.ReplayUntil))
                    recipient.AddNotification(Notification.Type.TradeArrival,
                        (c.Backhaul ? c.Source : c.Destination).Position, sender, c.Load);
            }
            AIStates.AIMatchStats.Count(this, sender, a =>
            {
                a.TradeDelivered += c.Load.Length;
                if (c.Backhaul) a.ReturnDelivered += c.Load.Length;
            });
        }
        c.Delivered = true;
    }

    internal bool TradeStep(uint from, Direction d, uint to) =>
        !Map.IsInWater(to) && !Map.RoadSegmentInWater(from, d) &&
        (Map.GetObject(to) == Map.Object.Flag || Map.MapSpaceFromObject[(int)Map.GetObject(to)] == Map.Space.Open);

    // Both realms have their own road networks. The pack animal crosses
    // open land between their flags. The tile number breaks equal-cost ties
    // identically on every client, even at the seam of the wrapping map.
    // Resolve the recipient only when packing or dispatching a load. The
    // menu itself refreshes frequently and only needs the list of allies.
    internal Building NearestMerchant(Building source, uint seat, out uint[] path)
    {
        path = null;
        if (!ReadyMerchant(source) || source.Player == seat || seat >= PlayerCount ||
            !AreAllies(source.Player, seat)) return null;
        var start = Map.MoveDownRight(source.Position);
        Building best = null;
        int cost = int.MaxValue;
        foreach (var post in Buildings.Where(b => b.Player == seat && b.BuildingType == Building.Type.Merchant && ReadyMerchant(b))
            .OrderBy(b => Map.Distance(source.Position, b.Position)).ThenBy(b => b.Index))
        {
            var end = Map.MoveDownRight(post.Position);
            if (10 * Map.Distance(start, end) > cost) break;
            var route = TradePath(start, end, out int distance);
            if (route == null || distance > cost || distance == cost && post.Index >= best.Index) continue;
            best = post;
            path = route;
            cost = distance;
        }
        return best;
    }

    internal uint[] TradePath(uint start, uint end) => TradePath(start, end, out _);

    internal uint[] TradePath(uint start, uint end, out int distance, HashSet<uint> danger = null)
    {
        distance = 0;
        if (start == end) return [start];
        var frontier = new PriorityQueue<(uint Tile, int Cost), (int Estimate, uint Tile)>();
        var seen = new Dictionary<uint, (int Cost, uint Previous)> { [start] = (0, start) };
        frontier.Enqueue((start, 0), (0, start));
        while (frontier.TryDequeue(out var step, out _))
        {
            var tile = step.Tile;
            if (step.Cost != seen[tile].Cost) continue;
            if (tile == end)
            {
                distance = step.Cost;
                var path = new List<uint> { end };
                while (tile != start) path.Add(tile = seen[tile].Previous);
                path.Reverse();
                return path.ToArray();
            }
            for (Direction d = Direction.Right; d <= Direction.Up; ++d)
            {
                uint other = Map.Move(tile, d);
                if (!TradeStep(tile, d, other)) continue;
                int cost = step.Cost + 10 + Slope(tile, other) + (Map.HasSerf(other) ? 6 : 0) +
                    (danger?.Contains(other) == true ? DangerCost : 0);
                if (seen.TryGetValue(other, out var old) && old.Cost <= cost) continue;
                seen[other] = (cost, tile);
                frontier.Enqueue((other, cost), (cost + 10 * Map.Distance(other, end), other));
            }
        }
        return null;
    }

    int Slope(uint a, uint b) => Math.Abs((int)Map.GetHeight(a) - (int)Map.GetHeight(b));

    void AdvanceTrade()
    {
        for (int i = caravans.Count - 1; i >= 0; --i)
            if (MoveCaravan(caravans[i])) caravans.RemoveAt(i);
    }

    // A building ID can be recycled. Keep the actual post reference during
    // the trip so its replacement cannot inherit a consignment.
    bool MoveCaravan(Caravan c)
    {
        if (c.Stop > 0)
        {
            --c.Stop;
            if (TeamPlanning && c.Stop == 0 && c.Returning && c.Delivered && !c.Backhaul &&
                c.From == Map.MoveDownRight(c.Destination.Position))
                TakeReturnLoad(c);
            return false;
        }
        if (c.Elapsed == 0)
        {
            if (!c.Returning && (!ReadyMerchant(c.Destination) || c.Destination.Player != c.Recipient))
                c.Returning = true;
            if (!c.Returning && c.From == Map.MoveDownRight(c.Destination.Position))
            {
                if (CanReceive(c.Recipient, c.Load)) Unpack(c, c.Recipient);
                c.Returning = true;
                c.Stop = Caravan.UnloadTicks;
                return false;
            }
            if (c.Returning && (!ReadyMerchant(c.Source) || c.Source.Player != c.Owner ||
                c.From == Map.MoveDownRight(c.Source.Position))) return EndTrip(c);

            uint goal = Map.MoveDownRight((c.Returning ? c.Source : c.Destination).Position);
            if (c.Path[^1] != goal || !StepStillOpen(c.From, c.To))
            {
                var path = TradePath(c.From, goal, out _, TradeDanger(c.Owner));
                if (path == null)
                {
                    // Wait briefly for a temporary obstruction, then go home.
                    // A completely isolated pack returns its goods only once.
                    if (++c.Retries >= 5)
                    {
                        if (c.Returning) return EndTrip(c);
                        c.Returning = true;
                        c.Retries = 0;
                    }
                    c.Stop = 100;
                    return false;
                }
                c.Last = c.Previous;
                c.Leg = 0;
                c.Path = path;
                c.Retries = 0;
            }
            c.Duration = 46 + Slope(c.From, c.To) * 3;
        }
        if (++c.Elapsed >= c.Duration)
        {
            c.Leg++;
            c.Completed++;
            c.Elapsed = 0;
        }
        return false;
    }

    bool StepStillOpen(uint from, uint to)
    {
        for (Direction d = Direction.Right; d <= Direction.Up; ++d)
            if (Map.Move(from, d) == to) return TradeStep(from, d, to);
        return false;
    }

    bool EndTrip(Caravan c)
    {
        if (c.Backhaul)
        {
            bool arrived = ReadyMerchant(c.Source) && c.Source.Player == c.Owner &&
                c.From == Map.MoveDownRight(c.Source.Position) && CanReceive(c.Owner, c.Load);
            // A failed return delivery still belongs to the dispatching partner.
            if (arrived) Unpack(c, c.Owner);
            else foreach (var good in c.Load) ReturnGoods(c.Recipient, c.Destination.Position, good);
            return true;
        }
        if (!c.Delivered)
        {
            if (IsRealmEliminated(GetPlayer(c.Owner))) return true;
            // A store can fill up between departure and refund. Keep the
            // load on the animal until space is available in the realm.
            if (!CanReceive(c.Owner, c.Load)) { c.Stop = 100; return false; }
            Unpack(c, c.Owner);
        }
        return true;
    }

    internal void HashTrade(Action<uint> add)
    {
        if (TeamPlanning)
        {
            add((uint)tradeOrders.Count);
            foreach (var order in tradeOrders) order.Hash(add);
            add((uint)tradeReturns.Count);
            foreach (var (owner, pos, good) in tradeReturns) { add(owner); add(pos); add((uint)good); }
        }
        add(nextCaravan);
        add((uint)caravans.Count);
        foreach (var c in caravans)
        {
            add(c.Id); add(c.Owner); add(c.Recipient); add(c.Source.Index); add(c.Destination.Index);
            add(c.Source.Position); add(c.Destination.Position);
            add((uint)c.Leg); add((uint)c.Elapsed); add((uint)c.Duration); add((uint)c.Stop); add((uint)c.Retries);
            add(c.Returning ? 1u : 0u); add(c.Delivered ? 1u : 0u);
            if (TeamPlanning) add(c.Backhaul ? 1u : 0u);
            add((uint)c.Load.Length);
            foreach (var good in c.Load) add((uint)good);
            add((uint)c.Path.Length);
            foreach (var tile in c.Path) add(tile);
        }
    }
}

internal partial class Building
{
    // The seat a merchant last sent to or was set to, -1 for none. It decides
    // nothing in the simulation and is therefore not part of the checksum.
    internal int TradePartner { get; set; } = -1;
}
