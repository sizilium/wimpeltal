using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

internal sealed class BowCourier(Game game)
{
    internal uint Previous, Position, Moved;
    internal int Cargo;
    internal float Progress => Math.Min(1f, (game.SimulationTicks - Moved) / (2f * Global.TICKS_PER_SEC));
}

internal partial class Building
{
    internal BowCourier BowCourier { get; private set; }
    internal int BowStock { get; private set; }
    internal int BowProduct { get; private set; }
    int BowWorkSeconds => (Game.BowRulesV24 ? 50 : 45) * (BowProduct == 1 ? 2 : 1);
    internal int BowWorkPercent => BowProduct == 0 ? 0 : 100 - workLeft * 100 / BowWorkSeconds;
    internal bool WantsBowWood { get; private set; }
    internal bool WantsBowSteel { get; private set; }
    int workLeft, arrowRuns;
    uint recipient, destination;
    uint Gate => Game.Map.MoveDownRight(Position);

    // Ready bundles for reloading are separate from the shared warehouse stock.
    // A recruit on the way can still return a reserved bundle to this rack.
    int ReadyBundleLimit => Game.RulesV27 && BuildingType == Type.Castle
        ? CastleBowSeats - (bowWorker != 0 && BowTrainingSeconds == BowTrainingTime ? 1 : 0) : 2;
    int bowsOnRoad, arrowsOnRoad;
    internal int FreightCount(Resource.Type type) => type == Resource.Type.Bow ? bowsOnRoad : arrowsOnRoad;
    internal void ReconcileFreight(Dictionary<(uint,Resource.Type),uint> loads)
    {
        if (MissingBowPlanks > 0) incomingPlanks = Math.Min(incomingPlanks,(int)loads.GetValueOrDefault((FlagIndex,Resource.Type.Plank)));
        if (MissingBowStones > 0) incomingStones = Math.Min(incomingStones,(int)loads.GetValueOrDefault((FlagIndex,Resource.Type.Stone)));
        bowsOnRoad = (int)loads.GetValueOrDefault((FlagIndex,Resource.Type.Bow));
        arrowsOnRoad = (int)loads.GetValueOrDefault((FlagIndex,Resource.Type.ArrowBundle));
    }

    internal void TrackFreight(Resource.Type type, int delta)
    {
        if (type == Resource.Type.Bow) bowsOnRoad = Math.Max(0,bowsOnRoad + delta);
        else arrowsOnRoad = Math.Max(0,arrowsOnRoad + delta);
    }

    internal bool WantsFreight(Resource.Type type) => AcceptsGoods(type == Resource.Type.Bow ? 1 : 2) &&
        FreightCount(type) == 0;

    internal bool UnloadFreight(Resource.Type type)
    {
        if (IsBurning || !IsDone) return false;
        bool bow = type == Resource.Type.Bow;
        if (BuildingType == Type.Bowyer)
        {
            TrackFreight(type,-1);
            if (bow) BowStock++;
            else bundles++;
            return true;
        }
        if (Game.BowRulesV21 && (!bow || Game.BowRulesV24) && HasInventory() && Inventory is { } stock && !AcceptsGoods(bow ? 1 : 2))
        {
            if (stock.ResourceMode != Inventory.Mode.In || stock.Blocks(type)) return false;
            TrackFreight(type,-1);
            stock.PushResource(type);
            return true;
        }
        if (BowCapacity == 0 || (bow ? BowStock >= 1 : bundles >= ReadyBundleLimit)) return false;
        TrackFreight(type,-1);
        if (bow) BowStock++;
        else bundles++;
        AIStates.AIMatchStats.Count(Game,Player,p => { if (bow) p.BowsDelivered++; else p.BundlesDelivered++; });
        return true;
    }

    int Deliveries(int product) => (product == 1 ? bowsOnRoad : arrowsOnRoad) + Game.GetPlayerBuildings(Game.GetPlayer(Player), Type.Bowyer)
        .Count(b => !b.IsBurning && b.recipient == Index && b.destination == Position &&
            (b.BowProduct == product || b.BowCourier?.Cargo == product));
    internal int BowDeliveries => Deliveries(1);
    internal int ArrowDeliveries => Deliveries(2);

    bool AcceptsGoods(int product) => !IsBurning && BowGuardEnabled && BowCapacity > 0 && (product == 1
        ? BowTrainingSeconds == -1 && BowStock == 0
        : product == 2 && bundles < ReadyBundleLimit && (ArcherCount > 0 || BowTrainingSeconds == -1 ||
            Game.RulesV27 && BuildingType == Type.Castle));

    // Lower comes first. Keep an empty quiver and the first complete kit
    // ahead of a top-up. Break ties in favour of outposts before distance.
    internal int ArrowPriority(bool stocked)
    {
        if (bundles > 0) return 5;
        if (Game.BowRulesV24 && TrainedArchers == 0 && BowTrainingSeconds == -1 &&
            (BowStock > 0 || BowDeliveries > 0)) return -2;
        if (Archers.Any(a => a.Ammo == 0 && a.ReloadSeconds == 0)) return stocked ? -1 : 1;
        return BowTrainingSeconds == -1 ? 3 : 4;
    }

    internal bool ReceiveBowGoods(int product)
    {
        if (!AcceptsGoods(product)) return false;
        if (product == 1) BowStock++;
        else bundles++;
        return true;
    }

    // Reachable flags, with the first step of the shortest land route.
    Dictionary<uint,(uint step,int distance)> BowRoads(uint start, uint? stop = null, bool returningOnFoot = false)
    {
        var map = Game.Map;
        var seen = new Dictionary<uint,(uint step,int distance)> { [start] = (start,0) };
        // Regular freight follows flag links, including shipping lanes. The tile
        // walk below only supports historical couriers still finishing a trip.
        if (Game.AutoBowRulesV20 && stop == null)
        {
            var links = new Queue<Flag>();
            if (Game.GetFlagAtPosition(start) is { } origin) links.Enqueue(origin);
            while (links.TryDequeue(out var flag))
            {
                int distance = seen[flag.Position].distance;
                for (var d = Direction.Up; d >= Direction.Right; d--)
                {
                    var next = flag.GetOtherEndFlag(d);
                    if (next == null || next.Player != Player || !seen.TryAdd(next.Position,(0,distance + 1))) continue;
                    links.Enqueue(next);
                }
            }
            return seen;
        }
        var queue = new Queue<uint>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var tile))
        {
            foreach (var d in DirectionCycleCW.CreateDefault())
            {
                if (!returningOnFoot && !map.HasPath(tile,d)) continue;
                uint next = map.Move(tile,d);
                if ((returningOnFoot && next != stop && !Serf.CanPatrolStand(map,next)) || seen.ContainsKey(next) || map.HasBuilding(next) || map.RoadSegmentInWater(tile,d) ||
                    !map.HasOwner(next) || map.GetOwner(next) != Player) continue;
                seen.Add(next,(tile == start ? next : seen[tile].step, seen[tile].distance + 1));
                if (next == stop) return seen;
                queue.Enqueue(next);
            }
        }
        return seen;
    }

    internal bool HasBowyerRoute()
    {
        var roads = BowRoads(Gate);
        return Game.GetPlayerBuildings(Game.GetPlayer(Player),Type.Bowyer)
            .Any(b => b.IsDone && !b.IsBurning && roads.ContainsKey(b.Gate));
    }

    // Coordinate raw material requests before two shops split a single recipe.
    bool OrdersFor(Building post, bool needsBow)
    {
        var owner = Game.GetPlayer(Player);
        if (owner.GetCompletedBuildingCount(Type.Bowyer) <= 1) return true;
        var routes = BowRoads(post.Gate);
        return Game.GetPlayerBuildings(owner,Type.Bowyer)
            .Where(b => b.CanWorkBowyer && !b.IsBurning && b.BowCourier == null && b.BowProduct == 0 &&
                routes.ContainsKey(b.Gate))
            .OrderByDescending(b => needsBow && (b.BowStock > 0 || b.GetResourceCountInStock(1) + b.GetRequestedInStock(1) > 0))
            .ThenByDescending(b => b.GetResourceCountInStock(0) + b.GetRequestedInStock(0) > 0)
            .ThenBy(b => routes[b.Gate].distance).ThenBy(b => b.Index).FirstOrDefault() == this;
    }

    const int StarterBows = 2, CastleBows = 5, BundlesPerBatch = 3;

    bool SharesBowReserve(bool nearbyRequest)
    {
        if (!Game.RulesV57) return Inventory.Shares(Resource.Type.Bow);
        if (!nearbyRequest || !Game.OpenForSharing(Inventory)) return false;
        return Inventory.Shares(Resource.Type.Bow) ||
            Game.SupplyStores(Game.GetFlag(FlagIndex), out _, out _, staffedOnly: true)
                .Any(s => s.Shares(Resource.Type.Bow) && Game.OpenForSharing(s));
    }

    // An open castle holds the network's spares. Without one, or under
    // rule 53, keep the two spares in the nearest accepting store.
    Building ReserveDestination(Dictionary<uint,(uint step,int distance)> roads, out int product)
    {
        product = 2;
        bool starter = Game.BowRulesV24;
        int missingBows = StarterBows, missing = 0, nearest = int.MaxValue;
        bool renew = Game.RulesV53 && Game.BowRulesV24;
        Building dest = null, bowDest = null;
        int bowDistance = int.MaxValue, warehouseBows = 0;
        bool training = false, sharingBows = false;
        var owner = Game.GetPlayer(Player);
        foreach (var site in Game.GetPlayerBuildings(owner))
        {
            if (!site.IsDone || site.IsBurning || !roads.TryGetValue(site.Gate,out var route)) continue;
            missing += site.TrainedArchers;
            if (site.BowCapacity > 0) starter = false;
            // Deliver finished bundles first. New batches account for the full
            // yield of all workshops, even if a different shop has already started.
            if (site.BuildingType == Type.Bowyer && site.AssignedWorker != null)
            {
                if (bundles == 0) missing -= site.bundles + (site.BowProduct == 2 ? BundlesPerBatch : 0);
                if ((starter || renew) && BowStock == 0) missingBows -= site.BowStock + (site.BowProduct == 1 ? 1 : 0);
            }
            if (!site.HasInventory() || site.Inventory is not { } stock) continue;
            if (Game.RulesV57 && stock.Shares(Resource.Type.Bow) && Game.OpenForSharing(stock)) sharingBows = true;
            // A stopped store cannot release bundles for a reload.
            if (Game.BowRulesV22 && stock.ResourceMode == Inventory.Mode.Stop) continue;
            missing -= (int)stock.GetCountOf(Resource.Type.ArrowBundle) + site.arrowsOnRoad;
            if (starter || renew)
            {
                int bows = (int)stock.GetCountOf(Resource.Type.Bow);
                missingBows -= bows + site.bowsOnRoad;
                if (site.BuildingType == Type.Stock) warehouseBows += bows;
            }
            if (stock.ResourceMode != Inventory.Mode.In) continue;
            if (renew && site.BuildingType == Type.Castle && owner.BowReserveMissing > 0)
                training = true;
            if (renew && !stock.Blocks(Resource.Type.Bow))
            {
                int distance = Game.RulesV54 && site.BuildingType == Type.Castle ? -1 : route.distance;
                if (distance < bowDistance ||
                    distance == bowDistance && bowDest.BuildingType != Type.Stock && site.BuildingType == Type.Stock)
                {
                    bowDistance = distance;
                    bowDest = site;
                }
            }
            if (route.distance > nearest || !renew && stock.Blocks(Resource.Type.Bow) ||
                stock.Blocks(Resource.Type.ArrowBundle)) continue;
            // Keep the castle flag clear when a warehouse is equally close.
            if (route.distance == nearest && (dest.BuildingType == Type.Stock || site.BuildingType != Type.Stock)) continue;
            nearest = route.distance;
            dest = site;
        }
        if (starter) missing += BundlesPerBatch;
        else if (training) missing++; // One kit at a time, on top of the guards’ reload stock.
        if (missing > 0 && dest != null) return dest;
        if (Game.RulesV54 && bowDest?.BuildingType == Type.Castle)
        {
            missingBows += CastleBows - StarterBows;
            // Moving an existing bow does not change the network total. Count
            // it immediately as inbound, even while it waits in the exit queue.
            // The shared reserve counts bows in every warehouse. Only training
            // and garrisons may request them back from another store.
            if (warehouseBows > 0 && Game.RulesV56 && bowDest.SharesBowReserve(sharingBows)) warehouseBows = 0;
            if (BowStock > 0) missingBows += warehouseBows;
            else if (warehouseBows > 0 && missingBows + warehouseBows > 0)
                bowDest.RequestFromStore(Resource.Type.Bow, transfer: true);
        }
        if ((starter || renew) && missingBows > 0)
        {
            product = 1;
            return renew ? bowDest : dest;
        }
        return null;
    }

    // Existing stocks keep working when a workshop closes. Outbound shipments use
    // the same two-slot queue, warehouse porter and flag as ordinary supplies.
    void RequestStoredEquipment()
    {
        if (Game.BowRulesV24 && AcceptsGoods(1) && BowDeliveries == 0)
            RequestFromStore(Resource.Type.Bow);
        if (AcceptsGoods(2) && arrowsOnRoad == 0 && ArrowDeliveries == 0)
            RequestFromStore(Resource.Type.ArrowBundle);
    }

    // The training yard uses the castle inventory, not the gallery rack.
    // Use the regular transport queue and let the garrison take deliveries first.
    internal void RequestBowReserveKit(bool arrowsOnly = false)
    {
        if (Inventory is not { ResourceMode: Inventory.Mode.In } stock || IsBurning) return;
        bool NeedsKitPart(Resource.Type item) => stock.GetCountOf(item) == 0 &&
            !stock.Blocks(item) && FreightCount(item) == 0;
        bool bow = !arrowsOnly && NeedsKitPart(Resource.Type.Bow), arrows = NeedsKitPart(Resource.Type.ArrowBundle);
        if (!bow && !arrows || !Game.Inventories.Any(i => i.Player == Player && i != stock &&
            i.ResourceMode != Inventory.Mode.Stop && (bow && Game.ForSites(i, Resource.Type.Bow) != 0 ||
            arrows && Game.ForSites(i, Resource.Type.ArrowBundle) != 0))) return;
        foreach (var store in Game.SupplyStores(this, out _, out _, connectedOnly: true))
        {
            if (store == stock || store.ResourceMode == Inventory.Mode.Stop) continue;
            if (bow && Send(Resource.Type.Bow)) bow = false;
            if (arrows && Send(Resource.Type.ArrowBundle)) arrows = false;
            if (!bow && !arrows) return;

            bool Send(Resource.Type item)
            {
                if (Game.ForSites(store, item) == 0 || store.IsQueueFull()) return false;
                store.AddToQueue(item, FlagIndex);
                TrackFreight(item, 1);
                return true;
            }
        }
    }

    void RequestFromStore(Resource.Type load, bool transfer = false)
    {
        if (!Game.Inventories.Any(i => i.Player == Player && Game.ForSites(i, load) > 0)) return;
        if (Game.RulesV27 && BuildingType == Type.Castle && load == Resource.Type.ArrowBundle)
        {
            // The castle can take local stock instantly. Give eligible posts in
            // this network a chance to queue a real shipment before that happens.
            Dictionary<uint,(uint step,int distance)> roads = null;
            int priority = ArrowPriority(true);
            foreach (var post in Game.GetPlayerBuildings(Game.GetPlayer(Player)))
            {
                if (post.BuildingType == Type.Castle || !post.AcceptsGoods(2) ||
                    post.ArrowDeliveries != 0 || post.ArrowPriority(true) > priority) continue;
                roads ??= BowRoads(Gate);
                if (!roads.ContainsKey(post.Gate)) continue;
                post.RequestFromStore(load);
                // A full outgoing queue must not let the castle claim the last bundle.
                if (post.arrowsOnRoad == 0) return;
            }
        }
        foreach (var stock in Game.SupplyStores(this,out _,out _,connectedOnly:true))
        {
            if (Game.ForSites(stock, load) == 0 || stock.ResourceMode == Inventory.Mode.Stop) continue;
            if (stock.Building == Index)
            {
                if (transfer) continue;
                stock.PopResource(load);
                if (load == Resource.Type.Bow) BowStock++;
                else bundles++;
                return;
            }
            if (stock.IsQueueFull() || HasInventory() && !Game.GetFlag(FlagIndex).AcceptsResources()) continue;
            stock.AddToQueue(load,FlagIndex);
            TrackFreight(load,1);
            return;
        }
    }

    void AdvanceBowyer()
    {
        if (!IsDone || IsBurning || !Game.BowRules) return;
        if (BowCourier != null)
        {
            AdvanceCourier(BowCourier);
            return;
        }
        if (!CanWorkBowyer) return;
        if (BowProduct != 0)
        {
            if (--workLeft > 0) return;
            StopActivity();
            if (BowProduct == 1) BowStock++;
            else bundles += BundlesPerBatch;
            BowProduct = 0;
            recipient = destination = 0;
        }
        // A newly arrived input can unblock a waiting order immediately.
        else if ((Game.GameTime + Index) % 4 != 0 &&
            !(Game.RulesV64 && (WantsBowWood || WantsBowSteel) &&
              GetResourceCountInStock(0) > 0 && (!WantsBowSteel || GetResourceCountInStock(1) > 0))) return;

        WantsBowWood = WantsBowSteel = false;
        Dictionary<uint,(uint step,int distance)> roads = null;
        Building best = null;
        int kind = 0;
        var score = (int.MaxValue,int.MaxValue,int.MaxValue,uint.MaxValue);
        foreach (var post in Game.GetPlayerBuildings(Game.GetPlayer(Player)))
        {
            if (post.BowCapacity == 0 || post.IsBurning) continue;
            if (Game.BowRulesV21 && post.HasInventory() && post.Inventory?.ResourceMode != Inventory.Mode.In) continue;
            bool bow = post.AcceptsGoods(1) && post.BowDeliveries == 0;
            bool arrows = post.AcceptsGoods(2) && post.ArrowDeliveries == 0;
            if (Game.BowRulesV21 && (arrows || Game.BowRulesV24 && bow))
            {
                post.RequestStoredEquipment();
                bow = bow && post.AcceptsGoods(1) && post.bowsOnRoad == 0;
                arrows = arrows && post.AcceptsGoods(2) && post.arrowsOnRoad == 0;
            }
            if (!bow && !arrows) continue;
            roads ??= BowRoads(Gate);
            if (!roads.TryGetValue(post.Gate,out var route)) continue;
            bool order = OrdersFor(post,bow);
            bool first = Game.BowRulesV24 && post.TrainedArchers == 0 && post.BowTrainingSeconds == -1;
            if (bow && (order || BowStock > 0))
            {
                if (BowStock == 0) WantsBowSteel = WantsBowWood = true;
                if (BowStock > 0 || GetResourceCountInStock(1) > 0)
                    Consider(1, first && (post.bundles > 0 || post.ArrowDeliveries > 0) ? -2 :
                        arrowRuns >= 3 ? 0 : first ? 1 : 2);
            }
            if (arrows && (order || bundles > 0))
            {
                if (bundles == 0) WantsBowWood = true;
                Consider(2, post.ArrowPriority(bundles > 0));
            }

            void Consider(int product, int priority)
            {
                bool stocked = product == 1 ? BowStock > 0 : bundles > 0;
                if (!stocked && GetResourceCountInStock(0) == 0) return;
                int castle = Game.RulesV27 && product == 2 && post.BuildingType == Type.Castle ? 1 : 0;
                var candidate = (priority,castle,route.distance,post.Index);
                if (candidate.CompareTo(score) >= 0) return;
                (best,kind,score) = (post,product,candidate);
            }
        }
        if (Game.BowRulesV21 && best == null && (!WantsBowWood || bundles > 0 || GetResourceCountInStock(1) == 0))
        {
            roads ??= BowRoads(Gate);
            best = ReserveDestination(roads,out kind);
            if (best != null && (kind == 1 ? BowStock : bundles) == 0)
            {
                if (!OrdersFor(best,kind == 1)) return;
                WantsBowWood = true;
                WantsBowSteel |= kind == 1;
                if (GetResourceCountInStock(0) == 0 || kind == 1 && GetResourceCountInStock(1) == 0) return;
            }
        }
        if (best == null) return;
        if (kind == 1 ? BowStock > 0 : bundles > 0)
        {
            if (Game.AutoBowRulesV20)
            {
                var load = kind == 1 ? Resource.Type.Bow : Resource.Type.ArrowBundle;
                if (Game.GetFlag(FlagIndex)?.HasEmptySlot() != true || AssignedWorker is not { } worker) return;
                worker.BringProductToFlag(load,best.FlagIndex);
                best.TrackFreight(load,1);
                if (kind == 1) BowStock--;
                else bundles--;
                WantsBowWood = WantsBowSteel = false;
                return;
            }
            if (kind == 1) BowStock--;
            else bundles--;
            BowCourier = new(Game) { Previous = Gate, Position = Gate, Moved = Game.SimulationTicks, Cargo = kind };
        }
        else
        {
            if (!TryConsumeBowInputs(kind == 2)) return;
            BowProduct = kind;
            workLeft = BowWorkSeconds;
            arrowRuns = kind == 1 ? 0 : Math.Min(3,arrowRuns + 1);
            StartActivity();
        }
        WantsBowWood = WantsBowSteel = false;
        // Order the other half while the first is being made. With several
        // workshops the normal coordination chooses the next supplier instead.
        if (Game.BowRulesV24 && best.BowCapacity > 0 && best.BowTrainingSeconds == -1 &&
            Game.GetPlayer(Player).GetCompletedBuildingCount(Type.Bowyer) == 1)
        {
            WantsBowSteel = kind == 2 && best.BowStock == 0 && best.BowDeliveries == 0 && BowStock == 0;
            WantsBowWood = WantsBowSteel ||
                kind == 1 && best.bundles == 0 && best.ArrowDeliveries == 0 && bundles == 0;
        }
        recipient = best.Index;
        destination = best.Position;
    }

    void AdvanceCourier(BowCourier courier)
    {
        if (courier.Progress < 1) return;
        var post = recipient == 0 ? null : Game.GetBuilding(recipient);
        if (post == null || post.Position != destination || post.Player != Player || !post.AcceptsGoods(courier.Cargo))
            recipient = destination = 0;
        if (recipient != 0 && courier.Position == post.Gate)
        {
            if (post.ReceiveBowGoods(courier.Cargo))
            {
                if (courier.Cargo == 1) AIStates.AIMatchStats.Count(Game,Player,p => p.BowsDelivered++);
                else AIStates.AIMatchStats.Count(Game,Player,p => p.BundlesDelivered++);
                courier.Cargo = 0;
            }
            recipient = destination = 0;
        }
        uint goal = recipient != 0 ? post.Gate : Gate;
        if (courier.Position == goal)
        {
            if (courier.Cargo == 1) BowStock++;
            if (courier.Cargo == 2) bundles++;
            BowCourier = null;
            return;
        }
        if (!BowRoads(courier.Position,goal).TryGetValue(goal,out var path))
        {
            // A demolished road cancels delivery. Only the trip home may
            // cross a meadow. If cut off entirely the cargo is lost.
            recipient = destination = 0;
            if (courier.Position == Gate) return;
            if (!BowRoads(courier.Position,Gate,true).TryGetValue(Gate,out path))
            {
                if (Game.SimulationTicks - courier.Moved >= 60 * Global.TICKS_PER_SEC) BowCourier = null;
                return;
            }
        }
        courier.Previous = courier.Position;
        courier.Position = path.step;
        courier.Moved = Game.SimulationTicks;
    }

    void ClearBowSupply()
    {
        BowCourier = null;
        BowStock = BowProduct = workLeft = arrowRuns = 0;
        recipient = destination = 0;
        WantsBowWood = WantsBowSteel = false;
    }

    void HashBowSupply(Action<uint> add)
    {
        if (BuildingType != Type.Bowyer && BowStock == 0) return;
        add((uint)BowStock);
        add((uint)BowProduct);
        add((uint)workLeft);
        add((uint)arrowRuns);
        add(recipient);
        add(destination);
        add(WantsBowWood ? 1u : 0u);
        add(WantsBowSteel ? 1u : 0u);
        add((uint)(BowCourier?.Cargo + 1 ?? 0));
        if (BowCourier is { } c) { add(c.Previous); add(c.Position); add(c.Moved); }
    }

    void WriteBowSupply(SaveWriterText writer)
    {
        if (bowsOnRoad != 0 || arrowsOnRoad != 0)
        {
            var freight = writer.Value("bow.freight");
            freight.Write(bowsOnRoad);
            freight.Write(arrowsOnRoad);
        }
        if (BuildingType != Type.Bowyer && BowStock == 0) return;
        var row = writer.Value("bow.supply");
        HashBowSupply(n => row.Write(n));
    }

    void ReadBowSupply(SaveReaderText reader)
    {
        if (reader.HasValue("bow.freight"))
        {
            bowsOnRoad = reader.Value("bow.freight")[0].ReadInt();
            arrowsOnRoad = reader.Value("bow.freight")[1].ReadInt();
        }
        if (!reader.HasValue("bow.supply")) return;
        var v = reader.Value("bow.supply");
        BowStock = Math.Clamp(v[0].ReadInt(),0,255);
        if (BuildingType != Type.Bowyer) return;
        BowProduct = Math.Clamp(v[1].ReadInt(),0,2);
        workLeft = BowProduct == 0 ? 0 : Math.Clamp(v[2].ReadInt(),1,BowWorkSeconds);
        arrowRuns = Math.Clamp(v[3].ReadInt(),0,3);
        recipient = v[4].ReadUInt();
        destination = v[5].ReadUInt();
        WantsBowWood = v[6].ReadUInt() != 0;
        WantsBowSteel = v[7].ReadUInt() != 0;
        if (v[8].ReadInt() is >= 1 and <= 3)
            BowCourier = new(Game) { Cargo = v[8].ReadInt()-1, Previous = v[9].ReadUInt(),
                Position = v[10].ReadUInt(), Moved = v[11].ReadUInt() };
    }
}
