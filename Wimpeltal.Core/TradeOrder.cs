using System;
using System.Collections.Generic;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// The shop can accept six different goods, including exact kinds of food.
// A request is a normal stock dispatch. Only its last carrier can mark it ready.
internal sealed class TradeOrder
{
    internal const byte Waiting = 0, InTransit = 1, Received = 2;
    internal readonly Building Source;
    internal Building Destination;
    internal readonly uint Owner, Recipient, Created;
    internal readonly Good[] Load;
    internal readonly byte[] State;
    internal readonly bool Repeat;
    internal uint NextCheck;
    internal bool Paused;
    // Presentation only. Rebuilt from successful deliveries during replay.
    internal bool ArrivalReported;

    internal TradeOrder(Building source, Building destination, Good[] load, bool repeat, uint now)
    {
        Source = source;
        Destination = destination;
        Owner = source.Player;
        Recipient = destination.Player;
        Load = load;
        State = new byte[load.Length];
        Repeat = repeat;
        Created = NextCheck = now;
    }

    internal int WaitingFor(Good good)
    {
        int count = 0;
        for (int i = 0; i < Load.Length; ++i)
            if (Load[i] == good && State[i] == Waiting) ++count;
        return count;
    }

    internal uint EnRoute(Good good)
    {
        uint count = 0;
        for (int i = 0; i < Load.Length; ++i)
            if (Load[i] == good && State[i] == InTransit) ++count;
        return count;
    }

    internal bool Receive(Good good, bool delivered)
    {
        for (int i = 0; i < Load.Length; ++i)
        {
            if (State[i] != InTransit || Load[i] != good) continue;
            State[i] = delivered ? Received : Waiting;
            return true;
        }
        return false;
    }

    internal void Reconcile(Dictionary<(uint, Good), uint> shipments)
    {
        for (int i = 0; i < Load.Length; ++i)
            if (State[i] == InTransit && EnRoute(Load[i]) > shipments.GetValueOrDefault((Source.FlagIndex, Load[i])))
                State[i] = Waiting;
    }

    internal void Hash(Action<uint> add)
    {
        add(Source.Index); add(Source.Position); add(Destination.Index); add(Destination.Position);
        add(Owner); add(Recipient); add(Created); add(NextCheck);
        add(Repeat ? 1u : 0u); add(Paused ? 1u : 0u); add((uint)Load.Length);
        for (int i = 0; i < Load.Length; ++i) { add((uint)Load[i]); add(State[i]); }
    }
}

public partial class Game
{
    readonly List<TradeOrder> tradeOrders = new();
    readonly List<(uint Owner, uint Position, Good Good)> tradeReturns = new();
    internal IReadOnlyList<(uint Owner, uint Position, Good Good)> TradeReturns => tradeReturns;
    internal const int DonkeysPerPost = 1;
    internal IReadOnlyList<TradeOrder> TradeOrders => tradeOrders;
    internal TradeOrder TradeOrderFor(Building source) => tradeOrders.Find(order => order.Source == source);

    bool PreferMerchant(Good good) =>
        PriorityTrade && good is Good.Sword or Good.Shield or Good.Beer;

    // The limit is shared by all posts on these roads. Include only output
    // already committed to a production cycle, never an idle workshop's recipe.
    internal Inventory[] TradeOffer(Building source, out int[] stock, out int[] limit)
    {
        int[] production = PriorityTrade ? new int[Global.NUM_RESOURCE_TYPES] : null;
        var stores = SupplyStores(source, out _, out _, production: production);
        stock = StockIn(stores);
        limit = production ?? stock;
        if (production != null)
            for (int i = 0; i < limit.Length; ++i)
                limit[i] = TradePreorder(source.Player) && Resource.Goods.IsAvailable((Good)i) ? Caravan.Capacity
                    : Math.Max(0, stock[i] + production[i]);
        return stores;
    }

    // Rule 38: a player may order goods that nobody has made yet. They wait for them.
    internal bool TradePreorder(uint owner) => StoreRules && PriorityTrade && !GetPlayer(owner).IsAI;

    // Protect only outstanding pieces in the connected network. Do not remove
    // them from inventory until a carrier slot opens, so cancellation is free.
    // A standing order keeps swords and shields as well, but gives way to a single order.
    internal uint LocalStock(Inventory store, Good good, bool standing = false)
    {
        uint count = store.GetCountOf(good);
        // Waiting for the next ship.
        if (count != 0 && SeaPlaces.Count != 0 && SeaPlaceOf(store.Building) is { } quay)
            count -= Math.Min(count, (uint)KeptForShips(quay, store, good));
        if (count == 0 || !PreferMerchant(good)) return count;
        int demand = 0;
        Inventory[] connected = null;
        foreach (var order in tradeOrders)
        {
            if (order.Owner != store.Player || order.Paused || order.Repeat &&
                (standing || good is not (Good.Sword or Good.Shield) || !TradePreorder(order.Owner))) continue;
            int missing = order.WaitingFor(good);
            if (missing == 0) continue;
            var network = SupplyStores(order.Source);
            if (!network.Contains(store)) continue;
            connected ??= network;
            demand += missing;
        }
        if (demand == 0) return count;
        foreach (var other in connected)
        {
            if (other == store) break;
            demand -= (int)other.GetCountOf(good);
            if (demand <= 0) return count;
        }
        return count - Math.Min(count, (uint)demand);
    }

    // Use regular staffed roads directly from the producer before a garrison,
    // tavern or warehouse claims a freshly made item.
    internal uint BookTradeOutput(Flag origin, Good good)
    {
        if (!PriorityTrade || !Resource.Goods.IsAvailable(good)) return 0;
        foreach (var order in tradeOrders)
        {
            if (order.Repeat || order.Owner != origin.Player || order.Paused || order.WaitingFor(good) == 0 ||
                !ReadyMerchant(order.Source) || !ReadyMerchant(order.Destination)) continue;
            if (good is Good.Plank or Good.Stone)
            {
                SupplyStores(order.Source, out uint boards, out uint stones);
                if ((good == Good.Plank ? boards : stones) != 0) continue;
            }
            uint destination = order.Source.FlagIndex;
            if (!FlagSearch.Single(origin, (candidate, _) => candidate.Index == destination, false, true, null))
                continue;
            for (int i = 0; i < order.Load.Length; i++)
                if (order.Load[i] == good && order.State[i] == TradeOrder.Waiting)
                {
                    order.State[i] = TradeOrder.InTransit;
                    return destination;
                }
        }
        return 0;
    }

    // Rule 39: "somewhat higher" is worth so many skipped pickups, for a standing order half.
    const int TradePickups = 6;
    internal int TradeBonus(uint owner, Good good, uint destination)
    {
        if (tradeOrders.Count == 0 || destination == 0) return 0;
        foreach (var order in tradeOrders)
            if (order.Owner == owner && order.Source.FlagIndex == destination && order.EnRoute(good) != 0)
                return order.Repeat ? 2 * TradePickups : 4 * TradePickups;
        return 0;
    }

    internal bool IsExpressTrade(uint owner, Good good, uint destination)
    {
        if (!PriorityTrade || destination == 0) return false;
        foreach (var order in tradeOrders)
            if (!order.Repeat && order.Owner == owner && order.Source.FlagIndex == destination &&
                order.EnRoute(good) != 0) return true;
        return false;
    }

    // Read-only BFS. A local shop inspection must never change the flag search
    // counters used by the simulation. Both boat and overland routes carry goods.
    internal Inventory[] SupplyStores(Building source) => SupplyStores(source, out _, out _);

    internal Inventory[] SupplyStores(Building source, out uint boards, out uint stones, bool connectedOnly = false, int[] production = null,
        bool reserveBridges = false)
    {
        boards = stones = 0;
        if (!TeamPlanning && !connectedOnly) return NearestStores(source.Player, source.Position);
        return SupplyStores(GetFlag(source.FlagIndex), out boards, out stones, source, production: production,
            reserveBridges: reserveBridges && !source.ConstructionPriority && HasPendingBridge(source.Player));
    }

    internal Inventory[] SupplyStores(Flag origin, out uint boards, out uint stones, Building source = null,
        bool needsPassage = false, bool firstOnly = false, int[] production = null, bool reserveBridges = false, bool staffedOnly = false)
    {
        boards = stones = 0;
        if (origin == null) return [];
        uint owner = source?.Player ?? origin.Player;
        var stores = new List<Inventory>();
        var seen = new HashSet<uint> { origin.Index };
        var next = new Queue<Flag>();
        next.Enqueue(origin);
        while (next.TryDequeue(out var flag))
        {
            if (reserveBridges) boards += Bridge.Outstanding(this, flag);
            if (production != null && flag.HasBuilding && flag.Building is { IsDone: true, IsBurning: false } bld &&
                bld.Player == owner)
            {
                if (bld.BuildingType == Building.Type.Merchant)
                {
                    if (TradeOrderFor(bld) is { Repeat: false } other)
                        for (int j = 0; j < other.Load.Length; ++j)
                            if (other.State[j] == TradeOrder.Waiting) --production[(int)other.Load[j]];
                }
                else bld.AssignedWorker?.CountCommittedOutput(bld, production);
            }
            if (PriorityYard(owner, flag.Index) is { } yard) boards += (uint)yard.Boards;
            if (flag.HasBuilding && flag.Building is { ConstructionPriority: true } site && site.Player == owner)
            {
                if (!site.IsDone)
                {
                    boards += Player.GetMaterialsToDeliver(site, 0);
                    stones += Player.GetMaterialsToDeliver(site, 1);
                }
                else if (site != source)
                {
                    // The garrison's regular stock slots hold gold and beer.
                    boards += (uint)site.MissingBowPlanks - site.GetRequested(Good.Plank);
                    stones += (uint)site.MissingBowStones - site.GetRequested(Good.Stone);
                }
            }
            if (flag.HasInventory() && flag.Building is { IsBurning: false } b &&
                b.Inventory is { } stock && stock.Player == owner && stock.Building == b.Index)
            {
                if (firstOnly) return [stock];
                stores.Add(stock);
            }
            for (Direction d = Direction.Right; d <= Direction.Up; ++d)
                if (flag.HasPath(d) && (!staffedOnly || flag.HasTransporter(d)) && (!needsPassage || !flag.IsWaterPath(d) || flag.CanFerry(d)) &&
                    flag.GetOtherEndFlag(d) is { } other &&
                    other.Player == owner && seen.Add(other.Index))
                    next.Enqueue(other);
        }
        return stores.ToArray();
    }

    internal int[] TradeStock(Building source) => StockIn(SupplyStores(source));

    void CancelTrade(TradeOrder order)
    {
        tradeOrders.Remove(order);
        // The road network redirects rejected and uncollected deliveries.
        // Only return stock that actually passed through the shop entrance.
        for (int i = 0; i < order.Load.Length; ++i)
            if (order.State[i] == TradeOrder.Received) ReturnGoods(order.Owner, order.Source.Position, order.Load[i]);
    }

    internal void ReturnGoods(uint owner, uint pos, Good good)
    {
        if (!TryReturn(owner, pos, good)) tradeReturns.Add((owner, pos, good));
    }

    // Two places stay free, so that the shop never blocks the road past its flag.
    bool UnloadAtPost(uint owner, uint pos, Good good) =>
        GetFlagAtPosition(Map.MoveDownRight(pos)) is { } flag && flag.Player == owner &&
        flag.FreeSlots > 2 && flag.DropResource(good, 0);

    bool TryReturn(uint owner, uint pos, Good good)
    {
        // Goods stored in a standing shop leave it over its flag only.
        if (MerchantFlagRules && GetBuildingAtPosition(pos) is { } shop && shop.Player == owner && ReadyMerchant(shop))
            return UnloadAtPost(owner, pos, good);
        var stores = NearestStores(owner, pos);
        var store = stores.FirstOrDefault(s => s.GetCountOf(good) < 50000 && !s.Blocks(good) && (!IsHarbour(s) || HarbourRoom(s, good) > 0)) ??
            stores.FirstOrDefault(s => s.GetCountOf(good) < 50000);
        if (store == null) return IsRealmEliminated(GetPlayer(owner));
        var flag = GetFlagAtPosition(Map.MoveDownRight(pos));
        // An unaddressed return can be routed to any stock. Avoid sending
        // it to a full one, where PushResource would discard it.
        if (flag != null && flag.Player == owner && stores.All(s => s.GetCountOf(good) < 50000 - Caravan.Capacity) &&
            flag.DropResource(good, 0)) return true;
        store.PushResource(good);
        return true;
    }

    void RetryTradeReturns()
    {
        if (MerchantFlagRules)
        {
            // What came first leaves first.
            for (int i = 0; i < tradeReturns.Count;)
            {
                var (owner, pos, good) = tradeReturns[i];
                if (TryReturn(owner, pos, good)) tradeReturns.RemoveAt(i);
                else ++i;
            }
            return;
        }
        for (int i = tradeReturns.Count - 1; i >= 0; --i)
        {
            var (owner, pos, good) = tradeReturns[i];
            if (TryReturn(owner, pos, good)) tradeReturns.RemoveAt(i);
        }
    }

    void TakeReturnLoad(Caravan visitor)
    {
        // A visitor can only collect a confirmed, complete order addressed
        // to its own post. No access to a partner's uncommitted stock.
        var order = TradeOrderFor(visitor.Destination);
        if (order == null || order.Destination != visitor.Source || order.Owner != visitor.Recipient ||
            order.Recipient != visitor.Owner || !ReadyMerchant(order.Source) || !ReadyMerchant(order.Destination) ||
            !order.State.All(s => s == TradeOrder.Received) || !CanReceive(visitor.Owner, order.Load)) return;
        visitor.LoadForHome(order);
        Dispatched(order);
    }

    void Dispatched(TradeOrder order)
    {
        if (!order.Repeat) { tradeOrders.Remove(order); return; }
        Array.Clear(order.State);
        order.NextCheck = GameTime + 2;
        order.Paused = false;
    }

    const uint LateTrade = 1200;

    void SupplyMerchants()
    {
        for (int i = tradeOrders.Count - 1; i >= 0; --i)
        {
            var order = tradeOrders[i];
            if (GameTime < order.NextCheck) continue;
            var source = order.Source;
            var dest = order.Destination;
            order.NextCheck = GameTime + 2;
            var player = GetPlayer(order.Owner);
            if (!ReadyMerchant(source) || source.Player != order.Owner ||
                (player.IsAI && GameTime - order.Created >= 240 &&
                    // Rule 39: what is already on the road or in the shop is not sent home again.
                    (!RulesV39 || order.State.All(s => s == TradeOrder.Waiting) || GameTime - order.Created >= LateTrade)))
            {
                CancelTrade(order);
                continue;
            }
            // Before departure the player chose an ally, not an individual post.
            // Keep the cargo and outstanding reservations if another post can take it.
            bool choosePost = RulesV33 && !player.IsAI;
            uint[] path = null;
            if (!ReadyMerchant(dest) || dest.Player != order.Recipient)
            {
                if (!choosePost || NearestMerchant(source, order.Recipient, out path) is not { } replacement)
                {
                    CancelTrade(order);
                    continue;
                }
                order.Destination = dest = replacement;
            }
            if (!CanReceive(order.Recipient, order.Load))
            {
                order.Paused = true;
                order.NextCheck = GameTime + 15;
                continue;
            }
            order.Paused = false;
            if (order.State.Contains(TradeOrder.Waiting))
            {
                var stores = SupplyStores(source, out uint boards, out uint stones);
                if (stores.Length == 0)
                {
                    order.Paused = true;
                    order.NextCheck = GameTime + 8;
                    continue;
                }
                // Keep an outbound slot free for urgent construction and let
                // the same connected stores cover its outstanding costs first.
                bool priority = boards != 0 || stones != 0;
                bool CanSend(Inventory s, Good good)
                {
                    if (s.IsQueueFull() || (priority && s.HasResourceInQueue() && (order.Repeat || !PreferMerchant(good))) ||
                        (order.Repeat ? LocalStock(s, good, standing: true) : s.GetCountOf(good)) == 0)
                        return false;
                    if (good != Good.Plank) return true;
                    if (player.IsAI) return s.GetCountOf(good) > Player.SawmillPlankReserve;
                    return !order.Repeat || !player.HasOnlyReservePlanks(s);
                }
                for (int j = 0; j < order.Load.Length; ++j)
                {
                    if (order.State[j] != TradeOrder.Waiting) continue;
                    var good = order.Load[j];
                    uint reserved = good == Good.Plank ? boards : good == Good.Stone ? stones : 0;
                    if (reserved != 0 && stores.Sum(s => (long)s.GetCountOf(good)) <= reserved) continue;
                    var store = stores.FirstOrDefault(s => CanSend(s, good));
                    if (store == null) continue;
                    store.AddToQueue(good, source.FlagIndex);
                    order.State[j] = TradeOrder.InTransit;
                    if (priority) order.NextCheck = GameTime + 8;
                    break; // leave queue capacity for regular settlement deliveries
                }
                continue;
            }
            if (order.State.Contains(TradeOrder.InTransit)) continue;
            // Prepare the next load on the road network while the pack
            // animal is away. Give an arriving visitor first choice of it.
            if (caravans.Count(c => c.Source == source) >= DonkeysPerPost) continue;
            // Each departure can use a newly built or newly accessible shop.
            if (!choosePost)
                path = TradePath(Map.MoveDownRight(source.Position), Map.MoveDownRight(dest.Position), out _, TradeDanger(order.Owner));
            else if (path == null)
            {
                dest = NearestMerchant(source, order.Recipient, out path);
                if (dest != null) order.Destination = dest;
            }
            if (caravans.Any(c => c.Source == dest && c.Destination == source && c.Retries == 0 &&
                    (!c.Returning || (c.Delivered && !c.Backhaul && c.From == Map.MoveDownRight(source.Position)))))
                continue;
            if (path == null)
            {
                order.Paused = true;
                order.NextCheck = GameTime + 20;
                continue;
            }
            caravans.Add(new Caravan(++nextCaravan, source, dest, order.Load, path, order));
            Dispatched(order);
        }
    }
}

internal partial class Serf
{
    internal void CountCommittedOutput(Building site, int[] output)
    {
        void Count(Good good, int amount = 1)
        {
            if (Resource.Goods.IsAvailable(good)) output[(int)good] += amount;
        }

        Count(site.ExtraOutput);
        // Steel and fuel pay for a pair. The second half of a pair owes
        // only a shield. A bowyer shares the state but makes neither.
        if (site.BuildingType == Building.Type.WeaponSmith && site.FreeShieldPossible)
            Count(Good.Shield);

        switch (SerfState)
        {
            case State.MakingWeapon when site.BuildingType == Building.Type.WeaponSmith &&
                stateData.MakingWeapon.Mode != 0 && !site.FreeShieldPossible:
                Count(Good.Sword);
                Count(Good.Shield);
                break;
            case State.Baking when stateData.Baking.Mode != 0:
                if (site.BuildingType == Building.Type.Brewery) Count(Good.Beer, 2);
                else Count(Good.Bread);
                break;
            case State.Milling when stateData.Milling.Mode != 0: Count(Good.Flour); break;
            case State.Sawing when stateData.Sawing.Mode != 0: Count(Good.Plank); break;
            case State.Butchering when stateData.Butchering.Mode != 0: Count(Good.Meat); break;
            case State.Smelting when stateData.Smelting.Mode != 0:
                Count(stateData.Smelting.Type == 0 ? Good.Steel : Good.GoldBar);
                break;
            case State.FreeWalking or State.StoneCutterFreeWalking
                when FreeWalkingNegDistance1 == -128 && FreeWalkingNegDistance2 > 0:
                Count(site.BuildingType switch
                {
                    Building.Type.Lumberjack => Good.Lumber,
                    Building.Type.Stonecutter => Good.Stone,
                    Building.Type.Fisher => Good.Fish,
                    Building.Type.Farm => Good.Wheat,
                    _ => Good.None
                });
                break;
            // Do not predict a random catch, mine yield, pig or tavern bonus.
            case State.Mining or State.ReadyToLeave or State.LeavingBuilding or State.MoveResourceOut or State.DropResourceOut:
                var held = GetHeldResource(out uint target);
                if (target == 0) Count(held);
                break;
        }
    }
}
