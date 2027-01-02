using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// Rule 38: the castle and every warehouse can refuse single goods. Goods on
// their way look for another store. What lies inside stays usable.
public partial class Game
{
    internal bool StoreRules { get; set; } = true;

    // True once in so many ticks, for every flag at another moment. Holds at every game speed.
    internal bool Due(uint index, int every) => tickDifference == 0 || (ushort)(Tick + index * 7) % every < tickDifference;

    internal bool AnyStoreTakes(uint player, Good good)
    {
        foreach (var store in Inventories)
            if (store.Player == player && GetFlag(store.Flag)?.Accepts(good) == true) return true;
        return false;
    }

    internal bool CanShareGoods(Inventory store)
    {
        if (!RulesV56 || !StoreRules || store == null ||
            GetBuilding(store.Building) is not { IsBurning: false } site || site.Inventory != store) return false;
        if (site.BuildingType == Building.Type.Stock) return RulesV57 && site.IsDone;
        return site.BuildingType == Building.Type.Castle && Inventories.Any(other => other.Player == store.Player &&
            GetBuilding(other.Building) is { BuildingType: Building.Type.Stock, IsDone: true, IsBurning: false } warehouse &&
            warehouse.Inventory == other);
    }

    // Rule 74: at a harbour the third choice sends the good to the other end of the route.
    internal bool Sends(Inventory store, Good good) => RulesV74 && store?.Shares(good) == true && IsHarbour(store);

    // What the sites, posts and depots beside a store may take. A harbour that sends a good gives them nothing.
    internal uint ForSites(Inventory store, Good good) => Sends(store, good) ? 0 : store.GetCountOf(good);

    internal bool SetGoodMode(Inventory store, Good good, int mode)
    {
        if (RulesV74 && IsHarbour(store))
        {
            if (mode is < 0 or > 2 || !store.Block(good, mode == 1)) return false;
            if (mode == 2) store.RestoreShared(store.Shared | (1u << (int)good));
            if (mode != 0 && (int)good < Ship.Goods && SeaPlaceOf(store.Building) is { } place) place.Wanted[(int)good] = 0;
            return true;
        }
        if (mode is 0 or 1) return store.Block(good, mode == 1);
        if (mode != 2 || !CanShareGoods(store) || !store.Block(good, false)) return false;
        store.RestoreShared(store.Shared | (1u << (int)good));
        return true;
    }

    internal bool OpenForSharing(Inventory store) =>
        !(RulesV74 && IsHarbour(store)) && store.ResourceMode == Inventory.Mode.In && GetFlag(store.Flag).AcceptsResources();

    internal bool CanSpare(Inventory store, Good good) =>
        !(good == Good.Plank && GetPlayer(store.Player).HasOnlyReservePlanks(store)) &&
        LocalStock(store, good) > 0;

    // The normal scheduler gets first choice of stock and exit slots. Keep a slot
    // free for urgent orders and send at most one balancing load per network pass.
    internal void BalanceStores()
    {
        if (!RulesV56) return;
        Dictionary<(uint Flag, Good Good), int> incoming = null;
        HashSet<uint> handled = null;
        foreach (var origin in Inventories)
        {
            if (origin.Shared == 0 || RulesV74 && IsHarbour(origin) || handled?.Contains(origin.Index) == true) continue;
            if (!CanShareGoods(origin))
            {
                origin.RestoreShared(0);
                continue;
            }

            if (RulesV57 && !OpenForSharing(origin)) continue;

            // Multiple stores can request sharing in the same network. Merge
            // their requests once so a second donor never acts on stale counts.
            var network = SupplyStores(GetFlag(origin.Flag), out _, out _, staffedOnly: true);
            uint shared = origin.Shared;
            if (RulesV57)
                foreach (var other in network)
                {
                    if (other == origin || other.Shared == 0 || !OpenForSharing(other) || !CanShareGoods(other)) continue;
                    (handled ??= new()).Add(other.Index);
                    shared |= other.Shared;
                }
            var stores = network.Where(OpenForSharing).ToArray();
            if (stores.Length < 2) continue;
            if (incoming == null)
            {
                incoming = new();
                VisitShipments((good, flag) =>
                {
                    if (flag != 0 && GetFlag(flag)?.HasInventory() == true) incoming[(flag, good)] = incoming.GetValueOrDefault((flag, good)) + 1;
                });
            }

            // Vary the first candidate even if a busy workshop keeps using up one good.
            int count = BitOperations.PopCount(shared);
            int skip = (int)(SimulationTicks / 64 % count);
            uint pending = shared;
            for (int n = 0; n < skip; n++) pending &= pending - 1;
            for (int n = 0; n < count; ++n)
            {
                if (pending == 0) pending = shared;
                int index = BitOperations.TrailingZeroCount(pending);
                pending &= pending - 1;
                var good = (Good)index;
                Inventory donor = null, receiver = null;
                int high = 0, low = int.MaxValue;
                foreach (var store in stores)
                {
                    if (store.Blocks(good)) continue;
                    int stock = (int)store.GetCountOf(good);
                    int expected = stock + incoming.GetValueOrDefault((store.Flag, good));
                    if (expected < low)
                    {
                        low = expected;
                        receiver = store;
                    }
                    if (stock <= high || store.HasResourceInQueue() || GetFlag(store.Flag).FreeSlots < 3 ||
                        !CanSpare(store, good)) continue;
                    high = stock;
                    donor = store;
                }
                // With odd totals leave the extra unit where it is.
                if (high - low < 2) continue;
                donor.AddToQueue(good, receiver.Flag);
                if (Resource.Goods.IsBowCargo(good)) GetBuilding(receiver.Building).TrackFreight(good, 1);
                break;
            }
        }
    }
}

internal partial class Inventory
{
    // One bit per good, so that the bow and the arrow bundle fit in as well.
    internal uint Blocked { get; private set; }
    internal uint Shared { get; private set; }
    internal bool Shares(Good good) => (Shared & (1u << (int)good)) != 0;

    internal void RestoreShared(uint mask)
    {
        Shared = 0;
        for (int i = 0; i < 32; ++i)
            if ((mask & ~Blocked & (1u << i)) != 0 && CanBlock((Good)i)) Shared |= 1u << i;
    }

    internal static bool CanBlock(Resource.Type good) =>
        good is >= 0 and <= Resource.Type.MaxValueWithoutFoodGroup && !Resource.Goods.IsRetired(good) ||
        Resource.Goods.IsBowCargo(good);

    internal bool Blocks(Resource.Type good) => (int)good is >= 0 and < 32 && (Blocked >> (int)good & 1) != 0;

    internal bool Block(Resource.Type good, bool blocked)
    {
        if (!CanBlock(good)) return false;
        uint bit = 1u << (int)good;
        Shared &= ~bit;
        Blocked = blocked ? Blocked | bit : Blocked & ~bit;
        return true;
    }

    internal void RestoreBlocked(uint mask)
    {
        Blocked = 0;
        for (int good = 0; good < 32; good++)
            if ((mask >> good & 1) != 0) Block((Resource.Type)good, true);
    }
}

internal partial class Flag
{
    // The archer tower of the castle still receives what it has ordered.
    internal bool Accepts(Resource.Type good) => AcceptsResources() &&
        !(Building is { } house && house.HasInventory() && (house.Inventory?.Blocks(good) == true ||
            house.BuildingType == Building.Type.Harbour && house.Inventory is { } quay && Game.HarbourRoom(quay, good) == 0) && !house.Needs(good));
}

internal partial class Building
{
    internal bool Needs(Resource.Type good) => Resource.Goods.IsBowCargo(good)
        ? AcceptsGoods(good == Resource.Type.Bow ? 1 : 2) : GetRequested(good) > 0;
}
