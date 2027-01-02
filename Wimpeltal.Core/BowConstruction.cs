using System;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

internal partial class Building
{
    // Separate from the ordinary construction stocks. A garrison must keep its
    // gold, its knights, and its own entrance while the annex is being built.
    const int BowWorkSteps = 3 * 8;
    int BowKitMultiplier => Game.BowCostRulesV17 ? 2 : 1;
    // Keep the original bill of materials for unfinished annexes in older saves.
    int savedBowPlanks;
    internal const int MaxBowSeats = 4;
    internal int BowRange => Game.RulesV64 && BuildingType == Type.Castle ? 5 : 4;
    internal uint BowFieldSize => BowRange == 5 ? 91u : 61u;
    internal int CastleBowSeats => Game.RulesV64 ? MaxBowSeats : 3;
    internal int BowPlanks => BuildingType switch
    {
        Type.Castle => BowKitMultiplier * 8 - (Game.SupplyRules ? 2 : 0),
        Type.Hut or Type.Tower when savedBowPlanks > 0 => savedBowPlanks,
        Type.Hut or Type.Tower when Game.RulesV45 => Game.RulesV64 ? 2 : 3,
        _ => BowKitMultiplier * 2
    };
    internal int BowStones => BuildingType is Type.Hut or Type.Tower && BowPlanks == 2 ? 1 :
        BowKitMultiplier * (BuildingType == Type.Castle ? 5 : 1);
    uint bowWorker;
    int bowSteps = -1;
    internal int MissingBowPlanks { get; private set; }
    internal int MissingBowStones { get; private set; }
    int incomingPlanks, incomingStones;
    internal int IncomingBowPlanks => incomingPlanks;
    internal int IncomingBowStones => incomingStones;
    internal int BowBuilderStatus => bowWorker != 0 && Game.GetSerf(bowWorker) is { } worker &&
        worker.Player == Player && worker.OnBowAssignment(this) ? worker.BuildingBowTower ? 2 : 1 : 0;
    public int BowProgress => bowSteps < 0 ? -1 : 100 * bowSteps / BowWorkSteps;
    public int BowCapacity => BowProgress == 100 && IsDone && !IsBurning ? BuildingType switch
    {
        Type.Hut or Type.Tower => 1,
        Type.Fortress => 2,
        Type.Castle => CastleBowSeats,
        _ => 0
    } : 0;
    public int BowTrainingSeconds { get; private set; }
    internal uint BowConstructionHash => unchecked((bowWorker * 31 + (uint)(bowSteps + 1)) * 97 + (uint)BowTrainingSeconds) ^
        (uint)(MissingBowPlanks | MissingBowStones << 8 | incomingPlanks << 16 | incomingStones << 24);

    int DeliveredBowGoods => BowPlanks + BowStones - MissingBowPlanks - MissingBowStones;
    // Every delivered board and stone carries its share of the work.
    int BowStepsReady => Game.RulesV39 ? BowWorkSteps * DeliveredBowGoods / (BowPlanks + BowStones)
        : MissingBowPlanks + MissingBowStones > 0 ? 0 : BowWorkSteps;
    internal bool BowWorkWaits => bowSteps < BowWorkSteps && bowSteps >= BowStepsReady;

    bool BowSiteAvailable => Game.BowRules && BowBurnSeconds == 0 && ignition == 0 &&
        bowSteps < 0 && IsDone && !IsBurning && IsMilitary();

    Inventory BowWorkshop()
    {
        if (!BowSiteAvailable) return null;
        var stores = Game.SupplyStores(this, out uint boards, out uint stones, connectedOnly: true, reserveBridges: true);
        if (boards != 0 && Game.HasPendingBridge(Player) && !BowMaterialAvailable(stores, Good.Plank, boards, BowPlanks))
            return null;
        if (stores.Sum(i => (long)Game.ForSites(i, Good.Plank)) < boards + BowPlanks ||
            stores.Sum(i => (long)Game.ForSites(i, Good.Stone)) < stones + BowStones) return null;
        return stores.FirstOrDefault(i => Game.ForSites(i, Good.Plank) >= BowPlanks +
            (i.Index == Game.GetPlayer(Player).CastleInventoryIndex ? Wimpeltal.Player.SawmillPlankReserve : 0)
            && Game.ForSites(i, Good.Stone) >= BowStones);
    }

    internal bool CanBuildBowTower => Game.AnnexOrdersV19 ? BowSiteAvailable : BowWorkshop() != null;
    internal bool CanAffordBowTower => BowGuardEnabled && BowWorkshop() != null;
    internal bool CanTrainBow => Game.BowRules && BowTrainingSeconds == 0 && (!Game.RulesV53 || bowWorker == 0) &&
        BowCapacity > TrainedArchers && BowGuardEnabled;

    internal bool TryBuildBowTower()
    {
        var stock = BowWorkshop();
        if (stock == null || (Game.AutoBowRulesV20 && stock.Building != Index) || !DispatchBowBuilder(stock))
        {
            if (!Game.AnnexOrdersV19 || !BowSiteAvailable || (Game.GetPlayer(Player).IsAI && (!Game.AutoBowRulesV20 || stock == null))) return false;
            bowSteps = 0;
            MissingBowPlanks = BowPlanks;
            MissingBowStones = BowStones;
            OrderBowMaterials();
            if (Game.BowRulesV23) RequestBowBuilder();
            return true;
        }
        // A single kit travels with the builder. A broken road only requires
        // reassigning labour, never buying the same kit twice.
        for (int i = 0; i < BowPlanks; i++) stock.PopResource(Good.Plank);
        for (int i = 0; i < BowStones; i++) stock.PopResource(Good.Stone);
        bowSteps = 0;
        return true;
    }

    internal bool CanCancelBowTower => Game.SupplyRules && bowSteps is >= 0 and < BowWorkSteps && IsDone && !IsBurning;

    // Unused material goes back to the store of the castle or down at the flag,
    // where two places stay free. The builder finds no work left and goes home,
    // and goods still on the road look for another place.
    internal bool CancelBowTower()
    {
        if (!CanCancelBowTower) return false;
        int planks = BowPlanks - MissingBowPlanks, stones = BowStones - MissingBowStones;
        if (Game.RulesV39)
        {
            // Work may have begun with one good alone, so share the whole use.
            int Used(int kit) => (kit * bowSteps + BowWorkSteps - 1) / BowWorkSteps;
            int used = Used(BowPlanks + BowStones);
            int usedStones = Math.Min(stones, Math.Max(Used(BowStones), used - planks));
            stones -= usedStones;
            planks -= Math.Min(planks, used - usedStones);
        }
        else
        {
            planks = planks * (BowWorkSteps - bowSteps) / BowWorkSteps;
            stones = stones * (BowWorkSteps - bowSteps) / BowWorkSteps;
        }
        ClearBowConstruction();
        var store = HasInventory() ? Inventory : null;
        var flag = Game.GetFlag(FlagIndex);
        void Return(Good good, int count)
        {
            for (; count > 0; count--)
                if (store != null) store.PushResource(good);
                else if (flag is not { FreeSlots: > 2 } || !flag.DropResource(good, 0)) return;
        }
        Return(Good.Plank, planks);
        Return(Good.Stone, stones);
        return true;
    }

    bool BowMaterialAvailable(Inventory[] stores, Good good, uint reserved, int amount = 1)
    {
        if (Game.BowRulesV24 && reserved != 0 && good == Good.Plank)
        {
            var castle = stores.FirstOrDefault(s => s.Index == Game.GetPlayer(Player).CastleInventoryIndex);
            if (castle != null) reserved += Math.Min(castle.GetCountOf(good), Wimpeltal.Player.SawmillPlankReserve);
        }
        return stores.Sum(s => (long)Game.ForSites(s, good)) >= reserved + amount;
    }

    // The warehouse dispatch search can only see roads with carriers.
    // Reserve the same goods as a direct order, even while a carrier is
    // still walking to the last road of a priority site.
    internal bool OrderWouldSpendReserve(Good good)
    {
        if (ConstructionPriority || !NeedsBowMaterial(good) &&
            (good != Good.Plank || !Game.HasPendingBridge(Player) || Game.GetPlayer(Player).EmergencyProgramActive)) return false;
        var stores = Game.SupplyStores(this, out uint boards, out uint stones, connectedOnly: true, reserveBridges: true);
        uint reserved = good == Good.Plank ? boards : stones;
        return reserved != 0 && !BowMaterialAvailable(stores, good, reserved);
    }

    void OrderBowMaterials()
    {
        if (MissingBowPlanks == incomingPlanks && MissingBowStones == incomingStones) return;
        var stores = Game.SupplyStores(this, out uint boards, out uint stones, connectedOnly: true, reserveBridges: true);
        // Equal-priority sites must not block one another on the last delivery.
        if (ConstructionPriority) boards = stones = 0;
        void Order(Good good, int missing, ref int incoming, uint reserved)
        {
            if (missing <= incoming) return;
            if (!BowMaterialAvailable(stores, good, reserved)) return;
            foreach (var store in stores)
            {
                uint reserve = good == Good.Plank && store.Index == Game.GetPlayer(Player).CastleInventoryIndex
                    ? Wimpeltal.Player.SawmillPlankReserve : 0;
                if (Game.ForSites(store, good) <= reserve) continue;
                if (store.Building == Index)
                {
                    store.PopResource(good);
                    if (good == Good.Plank) MissingBowPlanks--;
                    else MissingBowStones--;
                }
                else
                {
                    if (store.IsQueueFull() || (reserved != 0 && store.HasResourceInQueue())) continue;
                    store.AddToQueue(good, FlagIndex);
                    incoming++;
                }
                return;
            }
        }
        Order(Good.Plank, MissingBowPlanks, ref incomingPlanks, boards);
        Order(Good.Stone, MissingBowStones, ref incomingStones, stones);
    }

    // The normal flag search can route a sawmill or quarry's output directly
    // to the gallery. Count the same reservations as the warehouse orders.
    bool NeedsBowMaterial(Good good) => Game.BowRulesV23 && bowSteps is >= 0 and < BowWorkSteps && !IsBurning &&
        (BuildingType != Type.Castle || ConstructionPriority) && (good == Good.Plank && MissingBowPlanks > incomingPlanks ||
            good == Good.Stone && MissingBowStones > incomingStones);

    void RequestBowBuilder()
    {
        foreach (var stock in Game.SupplyStores(this, out _, out _, connectedOnly: true))
            if (DispatchBowBuilder(stock)) break;
    }

    bool ReceiveBowMaterial(Good good, bool delivered)
    {
        if (good == Good.Plank && incomingPlanks > 0)
        {
            incomingPlanks--;
            if (delivered) MissingBowPlanks--;
            return true;
        }
        if (good == Good.Stone && incomingStones > 0)
        {
            incomingStones--;
            if (delivered) MissingBowStones--;
            return true;
        }
        return false;
    }

    bool DispatchBowBuilder(Inventory stock)
    {
        if (stock.CallCivilian(Serf.Type.Builder) is not { } worker) return false;
        bowWorker = worker.Index;
        worker.GoOutFromInventory(stock.Index, FlagIndex, Serf.BowEntry);
        return true;
    }

    internal bool TryTrainBow()
    {
        if (!CanTrainBow) return false;
        BowTrainingSeconds = -1;
        return true;
    }

    bool SendBowRecruit()
    {
        if (BowStock == 0 || bundles == 0 || !Game.GetPlayer(Player).CanReserveBowRecruit) return false;
        if (bundles == 1 && Archers.Any(a => !a.Away && a.Ammo == 0 && a.ReloadSeconds == 0)) return false;
        var stock = Game.SupplyStores(this, out _, out _, connectedOnly: true)
            .FirstOrDefault(i => i.SerfMode == Inventory.Mode.In);
        if (stock == null) return false;
        if (!stock.HasSerf(Serf.Type.Generic) && stock.SpawnSerfGeneric() == null) return false;
        if (stock.CallOutSerf(Serf.Type.Generic) is not { } recruit) return false;
        Game.GetPlayer(Player).ReserveBowRecruit();
        BowStock--;
        bundles--;
        BowTrainingSeconds = BowTrainingTime;
        bowWorker = recruit.Index;
        recruit.GoOutFromInventory(stock.Index, FlagIndex, Serf.BowEntry);
        return true;
    }

    internal void ClearBowConstruction()
    {
        bool losesSeats = bowSteps == BowWorkSteps;
        CancelRelief();
        bowsOnRoad = arrowsOnRoad = 0;
        MissingBowPlanks = MissingBowStones = incomingPlanks = incomingStones = 0;
        bowWorker = 0;
        if (bowSteps >= 0) state.ConstructionPriority = false;
        bowSteps = -1;
        savedBowPlanks = 0;
        BowStock = 0;
        BowTrainingSeconds = 0;
        if (losesSeats) ReduceBowReserve();
    }

    internal void UpdateBowConstruction()
    {
        if (bowSteps < 0 || IsBurning || !IsDone) return;
        // The crew and its supplies travel independently. A worker already
        // on site must not suppress the next order after a delivery or road cut.
        bool needsMaterials = MissingBowPlanks + MissingBowStones > 0;
        if (Game.BowRulesV23 && needsMaterials && (Game.GameTime + Index) % 4 == 0) OrderBowMaterials();
        if (bowWorker != 0)
        {
            var worker = Game.GetSerf(bowWorker);
            if (worker != null && worker.Player == Player && worker.OnBowAssignment(this) &&
                (!worker.BowReinforcement || AwaitsBowReinforcement(worker))) return;
            if (HasBowRelief) CancelRelief();
            // A broken approach cancels the recruit, but his reserved kit
            // never left this post. Capture and fire clear the assignment first.
            if (Game.BowRulesV22 && BowTrainingSeconds == BowTrainingTime && BowCapacity > 0)
            {
                BowStock++;
                bundles++;
            }
            bowWorker = 0;
            BowTrainingSeconds = 0;
        }
        if (bowSteps < BowWorkSteps)
        {
            if (!Game.BowRulesV23 && needsMaterials)
            {
                if ((Game.GameTime + Index) % 4 == 0) OrderBowMaterials();
                return;
            }
            if ((Game.GameTime + Index) % 8 == 0) RequestBowBuilder();
            return;
        }
        if (HasBowRelief && BowTrainingSeconds <= 0 && (Game.GameTime + Index) % 4 == 0)
        {
            DispatchRelief();
            if (bowWorker != 0) return;
        }
        if (Game.AutoBowRulesV20)
        {
            if (BowTrainingSeconds == -1 && !BowGuardEnabled) BowTrainingSeconds = 0;
            if (CanTrainBow) TryTrainBow();
        }
        if (BowTrainingSeconds == -1)
        {
            if (Game.RulesV53 && SendBowReinforcement()) return;
            SendBowRecruit();
            return;
        }
        if (BowTrainingSeconds > 0 && --BowTrainingSeconds == 0 && !AddArcher())
            BowTrainingSeconds = 1;
    }

    internal bool AcceptBowWorker(Serf worker)
    {
        if (bowWorker != worker.Index || !IsDone || IsBurning || Player != worker.Player) return false;
        if (worker.SerfType == Serf.Type.Builder) return bowSteps is >= 0 and < BowWorkSteps;
        if (worker.BowReinforcement)
        {
            if (!AwaitsBowReinforcement(worker) || !AddArcher(worker.BowEquipment)) return false;
            bowWorker = 0;
            return true;
        }
        if (worker.SerfType != Serf.Type.Generic || BowTrainingSeconds == 0) return false;
        bowWorker = 0;
        return true;
    }

    internal bool FinishBowStroke(Serf builder)
    {
        if (!AcceptBowWorker(builder) || ++bowSteps == BowWorkSteps)
        {
            if (bowSteps == BowWorkSteps)
            {
                state.ConstructionPriority = false;
                savedBowPlanks = 0;
            }
            if (bowWorker == builder.Index) bowWorker = 0;
            return true;
        }
        return false;
    }

    void WriteBowConstruction(SaveWriterText writer)
    {
        if (bowSteps < 0) return;
        writer.Value("annex.steps").Write(bowSteps);
        if (bowSteps < BowWorkSteps && BowPlanks is 2 or 3 && BuildingType is Type.Hut or Type.Tower)
            writer.Value("annex.planks").Write(BowPlanks);
        writer.Value("annex.worker").Write(bowWorker);
        writer.Value("annex.training").Write(BowTrainingSeconds);
        if (MissingBowPlanks + MissingBowStones > 0)
        {
            var row = writer.Value("annex.material");
            row.Write(MissingBowPlanks);
            row.Write(MissingBowStones);
            row.Write(incomingPlanks);
            row.Write(incomingStones);
        }
    }

    void ReadBowConstruction(SaveReaderText reader)
    {
        if (!reader.HasValue("annex.steps")) return;
        bowSteps = Math.Clamp(reader.Value("annex.steps").ReadInt(), 0, BowWorkSteps);
        // Before rule 45, four boards were implicit. The board count uniquely
        // identifies the kit, including the stone already delivered to the site.
        if (bowSteps < BowWorkSteps && BuildingType is Type.Hut or Type.Tower)
            savedBowPlanks = reader.HasValue("annex.planks") ? Math.Clamp(reader.Value("annex.planks").ReadInt(), 2, 4) : 4;
        bowWorker = reader.Value("annex.worker").ReadUInt();
        BowTrainingSeconds = Math.Clamp(reader.Value("annex.training").ReadInt(), -1, BowTrainingTime);
        if (bowSteps < BowWorkSteps && reader.HasValue("annex.material"))
        {
            var row = reader.Value("annex.material");
            MissingBowPlanks = Math.Clamp(row[0].ReadInt(), 0, BowPlanks);
            MissingBowStones = Math.Clamp(row[1].ReadInt(), 0, BowStones);
            incomingPlanks = Math.Clamp(row[2].ReadInt(), 0, MissingBowPlanks);
            incomingStones = Math.Clamp(row[3].ReadInt(), 0, MissingBowStones);
        }
    }
}

internal partial class Serf
{
    internal const int BowEntry = -4;
    const uint BowMaterial = 64;
    internal bool BuildingBowTower => SerfState == State.Building && stateData.Building.MaterialStep == BowMaterial;

    internal bool OnBowAssignment(Building site) => SerfState switch
    {
        State.ReadyToLeaveInventory => stateData.ReadyToLeaveInventory.Mode == BowEntry &&
            stateData.ReadyToLeaveInventory.Destination == site.FlagIndex,
        State.LeavingBuilding => stateData.LeavingBuilding.FieldB == BowEntry &&
            stateData.LeavingBuilding.Destination == site.FlagIndex,
        State.Walking => stateData.Walking.Direction1 == BowEntry && stateData.Walking.Destination == site.FlagIndex,
        State.ReadyToEnter => stateData.ReadyToEnter.FieldB == BowEntry,
        State.EnteringBuilding => stateData.EnteringBuilding.FieldB == BowEntry,
        State.Building => BuildingBowTower && stateData.Building.Index == site.Index,
        _ => false
    };

    bool FinishBowEntry()
    {
        if (stateData.EnteringBuilding.FieldB != BowEntry) return false;
        var site = GetBuildingAtPosition();
        if (BowRelief)
        {
            site?.TakeOverWatch(this);
            LeaveWatch();
            return true;
        }
        if (site?.AcceptBowWorker(this) != true)
        {
            if (Game.RulesV56 && BowReinforcement)
            {
                LeaveWatch();
                return true;
            }
            SetState(State.FinishedBuilding);
            Counter = 0;
            return true;
        }
        Game.Map.SetSerfIndex(Position, 0);
        if (SerfType == Type.Generic)
        {
            // The recruit now belongs to the training slot, not the civilian pool.
            SerfType = Type.Dead;
            Game.DeleteSerf(this);
            return true;
        }
        SetState(State.Building);
        stateData.Building.Index = site.Index;
        stateData.Building.MaterialStep = BowMaterial;
        stateData.Building.Mode = -1;
        Animation = Game.BowRulesV23 && site.BowWorkWaits ? 98 : 102;
        Counter = CounterFromAnimation[Animation];
        state.Tick = Game.Tick;
        return true;
    }

    void BuildBowTower()
    {
        Counter -= BuilderWorkTicks(state.Tick, Game.Tick);
        state.Tick = Game.Tick;
        while (Counter < 0)
        {
            var site = Game.GetBuilding(stateData.Building.Index);
            if (Game.BowRulesV23 && site != null && site.Position == Position &&
                site.BowWorkWaits && site.AcceptBowWorker(this))
            {
                // Use the ordinary builder's waiting pose on the bare platform.
                Animation = 98;
                Counter = CounterFromAnimation[Animation];
                return;
            }
            // The wait itself is no work: he first lifts the hammer again.
            bool resumes = Game.RulesV39 && Animation == 98;
            if (site == null || site.Position != Position ||
                (resumes ? !site.AcceptBowWorker(this) : site.FinishBowStroke(this)))
            {
                SetState(State.FinishedBuilding);
                Counter = 0;
                return;
            }
            Animation = 102 + (Game.RandomInt() & 3);
            Counter += CounterFromAnimation[Animation];
        }
    }
}
