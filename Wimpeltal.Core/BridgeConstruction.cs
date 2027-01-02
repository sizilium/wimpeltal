using System;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

internal sealed partial class Bridge
{
    uint worker;
    int planks;
    internal int PlankCost { get; set; }
    internal int MissingPlanks => Finished ? 0 : PlankCost - planks;
    internal bool NeedsPlanks => !Finished && planks < PlankCost;
    // Two and a half points a second from rule 60 on, before that three.
    internal static int Pace(Game game) => game.RulesV60 && (game.GameTime & 1) != 0 ? 2 : 3;
    internal bool Working => Progress < 100 * planks / PlankCost;

    internal static bool CanSupply(Game game, Flag start) =>
        game.SupplyStores(start, out _, out _, firstOnly: true).Length != 0;

    internal bool Assigned(Serf builder) =>
        worker == builder.Index && builder.Player == Owner && builder.Position == Start && Progress < 100;

    // A flag can still serve a building. Fulfil its outstanding orders first,
    // then unload at the bridge without walking through a fictitious doorway.
    internal static bool ReceivePlank(Game game, Flag flag)
    {
        if (game.Bridges.Count == 0 || flag.HasInventory() || flag.Building?.GetRequested(Good.Plank) > 0)
            return false;
        foreach (var span in game.Bridges)
            if (span.Start == flag.Position && span.Owner == flag.Player &&
                span.Progress < 100 && span.planks < span.PlankCost)
            {
                span.planks++;
                return true;
            }
        return false;
    }

    // Derive reservations from real cargo. A severed road or a rerouted
    // delivery must not leave the site permanently waiting on a stale count.
    internal static int Incoming(Game game, Flag bank, Good item = Good.Plank)
    {
        int count = 0;
        foreach (var inventory in game.Inventories)
            foreach (var (good, destination) in inventory.GetQueuedResources())
                if (good == item && destination == bank.Index) count++;
        foreach (var flag in game.Flags)
            for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; i++)
                if (flag.GetResourceAtSlot(i) == item && flag.GetResourceDestinationAtSlot(i) == bank.Index)
                    count++;
        foreach (var serf in game.Serfs)
            if (serf.GetTransportedResource(out var good, out uint destination) &&
                good == item && destination == bank.Index) count++;
        return count - (int)(bank.Building?.GetRequested(item) ?? 0);
    }

    // A bank can serve several spans. Count the cargo bound for that flag
    // only once, including boards routed straight from a sawmill.
    internal static uint Outstanding(Game game, Flag bank)
    {
        int missing = 0;
        foreach (var span in game.Bridges)
            if (span.Start == bank.Position && span.Owner == bank.Player && span.NeedsPlanks)
                missing += span.PlankCost - span.planks;
        if (missing == 0) return 0;
        if (bank.HasInventory() && !bank.Accepts(Good.Plank))
        {
            var stock = bank.Building.Inventory;
            uint reserve = stock.Index == game.GetPlayer(bank.Player).CastleInventoryIndex ? Player.SawmillPlankReserve : 0;
            return (uint)Math.Clamp((long)game.ForSites(stock, Good.Plank) - reserve, 0, missing);
        }
        return (uint)Math.Max(0, missing - Math.Max(0, Incoming(game, bank)));
    }

    void RequestPlank(Game game, Flag bank, Inventory[] stores, uint reserved)
    {
        // Share one stream of deliveries when two sites use the same bank.
        foreach (var other in game.Bridges)
        {
            if (other == this) break;
            if (other.Start == Start && other.Progress < 100 && other.planks < other.PlankCost) return;
        }
        uint castle = game.GetPlayer(Owner).CastleInventoryIndex;
        long Available(Inventory stock) => Math.Max(0L, (long)game.ForSites(stock, Good.Plank) -
            (stock.Index == castle ? Player.SawmillPlankReserve : 0));
        if (stores.Sum(Available) <= reserved) return;
        foreach (var stock in stores)
        {
            if (Available(stock) == 0) continue;
            if (stock.Flag == bank.Index)
            {
                stock.PopResource(Good.Plank);
                planks++;
                return;
            }
            if (stock.IsQueueFull() || reserved != 0 && stock.HasResourceInQueue()) continue;
            // A warehouse at this bank receives ordinary inbound shipments.
            if (bank.HasInventory() && !bank.Accepts(Good.Plank)) return;
            if (Incoming(game, bank) < PlankCost - planks)
                stock.AddToQueue(Good.Plank, bank.Index);
            return;
        }
    }

    internal void UpdateConstruction(Game game)
    {
        if (game.GetFlagAtPosition(Start) is not { } bank || bank.Player != Owner || Progress >= 100) return;
        var builder = worker == 0 ? null : game.GetSerf(worker);
        if (builder == null || builder.Player != Owner || !builder.OnBridgeAssignment(bank)) worker = 0;
        HasBuilder = worker != 0 && builder.BuildingBridge;
        if (HasBuilder && Working)
        {
            Progress = Math.Min(Progress + Pace(game), 100 * planks / PlankCost);
            if (Progress == 100)
            {
                // The worker is at the far end of the completed deck. He
                // returns via the new land connection once the flag is free.
                builder.Position = End;
                worker = 0;
                HasBuilder = false;
                return;
            }
        }
        // Earlier replays made one combined search every four seconds.
        if (game.RulesV43 || worker != 0 && !NeedsPlanks || (game.GameTime + bank.Index) % 4 != 0) return;
        var stores = game.SupplyStores(bank, out uint reserved, out _, needsPassage: worker == 0);
        if (worker == 0) CallBuilder(bank, stores);
        if (NeedsPlanks) RequestPlank(game, bank, stores, reserved);
    }

    void CallBuilder(Flag bank, Inventory[] stores)
    {
        foreach (var stock in stores)
            if (stock.CallCivilian(Serf.Type.Builder) is { } next)
            {
                worker = next.Index;
                next.GoOutFromInventory(stock.Index, bank.Index, Serf.BridgeEntry);
                break;
            }
    }

    internal void RequestBuilder(Game game, Flag bank) =>
        CallBuilder(bank, game.SupplyStores(bank, out _, out _, needsPassage: true));

    internal void OrderSupplies(Game game, Flag bank)
    {
        // A busy ferry may delay the worker. Goods and manual reservations
        // on the other bank still count in the same supply network.
        if (worker == 0) RequestBuilder(game, bank);
        if (!NeedsPlanks) return;
        var stores = game.SupplyStores(bank, out uint reserved, out _);
        RequestPlank(game, bank, stores, reserved);
    }

    internal void CancelConstruction(Game game)
    {
        if (Progress >= 100) return;
        if (worker != 0 && game.GetFlagAtPosition(Start) is { } bank && game.GetSerf(worker) is { } builder &&
            builder.Player == Owner && builder.OnBridgeAssignment(bank))
            builder.ResetTransport(bank);
        worker = 0;
        HasBuilder = false;
        // Keep installed boards in the demolished work. Return unused ones
        // at the original bank and let the existing network reroute cargo.
        int installed = (Progress * PlankCost + 99) / 100;
        for (int i = installed; i < planks; i++)
            game.ReturnGoods(Owner, game.Map.MoveUpLeft(Start), Good.Plank);
        planks = 0;
    }

    internal void WriteConstruction(SaveWriterText writer, string key)
    {
        var row = writer.Value(key + "construction");
        row.Write(worker);
        row.Write(planks);
        row.Write(HasBuilder);
    }

    internal void ReadConstruction(SaveReaderText reader, string key)
    {
        var row = reader.Value(key + "construction");
        worker = row[0].ReadUInt();
        // An older save may already have more than two boards at the bank.
        // Keep them accounted for on cancellation, without ordering more.
        planks = Math.Clamp(row[1].ReadInt(), 0, Length + 1);
        PlankCost = Math.Max(PlankCost, planks);
        HasBuilder = row[2].ReadBool();
    }

    internal void ConstructionHash(Action<uint> add)
    {
        add(worker);
        add((uint)planks);
        add(HasBuilder ? 1u : 0u);
    }
}

public partial class Game
{
    internal bool IsBridgeShipment(uint owner, Good good, uint destination)
    {
        if (!RulesV43 || good != Good.Plank || destination == 0 || bridges.Count == 0 ||
            GetFlag(destination) is not { } bank || bank.Player != owner) return false;
        foreach (var span in bridges)
            if (span.Start == bank.Position && span.Owner == owner && span.NeedsPlanks) return true;
        return false;
    }

    internal bool HasPendingBridge(uint owner)
    {
        if (RulesV43)
            foreach (var span in bridges)
                if (span.Owner == owner && !span.Finished) return true;
        return false;
    }
}

internal partial class Serf
{
    internal const int BridgeEntry = -5;
    // Builders waiting at the same gate can trade places without recalling
    // anyone who has already departed, even after a priority toggle.
    int BuilderPriority()
    {
        var trip = stateData.ReadyToLeaveInventory;
        if (trip.Mode == BridgeEntry) return 1;
        if (trip.Mode is -1 or BowEntry && Game.GetFlag(trip.Destination)?.Building is { ConstructionPriority: true } site &&
            (trip.Mode != -1 || !Game.Map.HasSerf(site.Position))) return 2;
        return 0;
    }

    bool YieldToPriorityBuilder(Inventory stock)
    {
        if (SerfType != Type.Builder || stock.GetSerfQueueLength() < 2 || !Game.HasPendingBridge(Player)) return false;
        int priority = BuilderPriority();
        if (priority == 2) return false;
        foreach (var other in Game.Serfs)
            if (other.SerfType == Type.Builder && other.SerfState == State.ReadyToLeaveInventory &&
                other.stateData.ReadyToLeaveInventory.InventoryIndex == stock.Index && other.BuilderPriority() > priority)
                return true;
        return false;
    }

    const uint BridgeMaterial = 65;
    internal bool BuildingBridge => SerfState == State.Building && stateData.Building.MaterialStep == BridgeMaterial;
    internal Bridge BridgeSite
    {
        get
        {
            foreach (var span in Game.Bridges)
                if (span.Assigned(this)) return span;
            return null;
        }
    }

    internal bool OnBridgeAssignment(Flag bank) => SerfType == Type.Builder && SerfState switch
    {
        State.ReadyToLeaveInventory => stateData.ReadyToLeaveInventory.Mode == BridgeEntry &&
            stateData.ReadyToLeaveInventory.Destination == bank.Index,
        State.LeavingBuilding => stateData.LeavingBuilding.FieldB == BridgeEntry &&
            stateData.LeavingBuilding.Destination == bank.Index,
        State.Walking => stateData.Walking.Direction1 == BridgeEntry && stateData.Walking.Destination == bank.Index,
        State.Building => BuildingBridge && Position == bank.Position,
        _ => false
    };

    bool HandleBridgeDestination()
    {
        if (stateData.Walking.Direction1 != BridgeEntry) return false;
        if (Game.SiegeWorker(this))
        {
            Game.Map.SetSerfIndex(Position,0);
            SetState(State.Building);
            stateData.Building.MaterialStep=BridgeMaterial;
            Animation=102;
            Counter=CounterFromAnimation[Animation];
            state.Tick=Game.Tick;
            return true;
        }
        if (BridgeSite is not { } span)
        {
            stateData.Walking.Direction1 = -2;
            stateData.Walking.Destination = 0;
            Counter = 0;
            return true;
        }
        Game.Map.SetSerfIndex(Position, 0);
        SetState(State.Building);
        stateData.Building.MaterialStep = BridgeMaterial;
        span.HasBuilder = true;
        Animation = span.Working ? 102 : 98;
        Counter = CounterFromAnimation[Animation];
        state.Tick = Game.Tick;
        return true;
    }

    void WorkOnBridge()
    {
        Counter -= BuilderWorkTicks(state.Tick, Game.Tick);
        state.Tick = Game.Tick;
        if (Game.SiegeWorker(this))
        {
            if (Counter < 0) Counter = CounterFromAnimation[Animation];
            return;
        }
        var span = BridgeSite;
        if (span == null && !Game.Map.HasSerf(Position))
        {
            Game.Map.SetSerfIndex(Position, (int)Index);
            FindInventory();
            Animation = 82;
            Counter = 0;
            return;
        }
        bool hammering = span?.Working == true;
        if (Counter >= 0 && hammering == (Animation != 98)) return;
        Animation = hammering ? 102 + ((Animation - 101) & 3) : 98;
        Counter = CounterFromAnimation[Animation];
    }
}
