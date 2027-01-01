using System;
using System.Linq;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

internal partial class Player
{
    // Graduates start with a full quiver. Practice uses the same saved
    // experience as combat, including when a guard changes posts.
    internal int bowReserveTarget, bowReserveCount, bowReserveSeconds;
    internal int BowReserveTarget => bowReserveTarget;
    internal int BowReserveCount => bowReserveCount;
    internal bool BowReserveTraining => bowReserveSeconds > 0;
    internal int BowReserveMissing => Math.Max(0, bowReserveTarget - bowReserveCount - ReliefsOnRoad -
        (BowReserveTraining ? 1 : 0));
    internal int BowReserveLimit => Game.RulesV53 && Game.BowRules && Game.StandingCastle(this) is { IsDone: true }
        ? 2 + Game.GetPlayerBuildings(this).Sum(b => b.BowCapacity) : 0;

    internal void SetBowReserveTarget(int target)
    {
        if (!Game.RulesV53 || !Game.BowRules) return;
        bowReserveTarget = Math.Clamp(target, 0, BowReserveLimit);
        // Graduates keep their equipment. A cancelled lesson gives its kit back.
        if (BowReserveTraining && bowReserveTarget <= bowReserveCount &&
            Game.StandingCastle(this)?.Inventory is { } stock)
        {
            bowReserveSeconds = 0;
            stock.PushResource(Good.Bow);
            stock.PushResource(Good.ArrowBundle);
        }
    }

    // Group lessons follow the simulation clock, so reloading or switching
    // the reserve target neither restarts nor awards a lesson. No live arrows.
    internal void PracticeCastleArchery(Building castle)
    {
        uint now = Game.GameTime;
        bool reserve = now % 240 == 0 && bowReserveCount > 0;
        bool watch = now % 360 == 0 && castle.BowCapacity > 0 && castle.BowGuardEnabled;
        if (now == 0 || (!reserve && !watch) || FightingAtGate(castle.Position)) return;
        if (reserve)
        {
            for (int i = 0; i < returnedBows.Count; i++)
            {
                var kit = returnedBows[i];
                if (kit.Rank(Game) < 2)
                    returnedBows[i] = kit with { Experience = kit.Experience + 1 };
            }
            // Before their first lesson, unused recruits only occupy a counter.
            if (bowReserveCount <= Game.Map.TileCount)
                while (returnedBows.Count < bowReserveCount) returnedBows.Add(new BowKit(1, 0));
        }
        if (watch)
            foreach (var guard in castle.AllArchers) guard.Practice();
    }

    internal void UpdateBowReserve(Building castle)
    {
        if (returnedBows.Count > 0) RefillGuard(castle);
        if (!BowReserveTraining)
        {
            if ((Game.GameTime + castle.Index) % 4 != 0 || BowReserveMissing == 0 ||
                castle.Inventory is not { ResourceMode: Inventory.Mode.In } store) return;
            castle.RequestBowReserveKit();
            if (!CanReserveBowRecruit || store.SerfMode != Inventory.Mode.In || store.GetCountOf(Good.Bow) == 0 ||
                store.GetCountOf(Good.ArrowBundle) == 0 || castle.BowTrainingSeconds == -1 ||
                castle.Archers.Any(b => !b.Away && b.Ammo == 0 && b.ReloadSeconds == 0)) return;
            store.PopResource(Good.Bow);
            store.PopResource(Good.ArrowBundle);
            bowReserveSeconds = Building.BowTrainingTime;
            return;
        }
        if (bowReserveSeconds > 1) { bowReserveSeconds--; return; }
        // Enlist only when the lesson completes. Cancelling a lesson never
        // consumes a civilian or delays the next recruit on the shared clock.
        if (!CanReserveBowRecruit || castle.Inventory is not { SerfMode: Inventory.Mode.In } stock) return;
        if (!stock.HasSerf(Serf.Type.Generic) && stock.SpawnSerfGeneric() == null) return;
        if (stock.CallOutSerf(Serf.Type.Generic) is not { } recruit) return;
        // Unlike an outpost recruit this one is already in the training building.
        stock.SerfAway();
        recruit.SerfType = Serf.Type.Dead;
        Game.DeleteSerf(recruit);
        ReserveBowRecruit();
        bowReserveSeconds = 0;
        bowReserveCount++;
    }
}

internal partial class Building
{
    internal const int BowTrainingTime = 90;

    void ReduceBowReserve(bool lostCastle = false)
    {
        if (!Game.RulesV53) return;
        var owner = Game.GetPlayer(Player);
        if (lostCastle)
        {
            owner.returnedBows.Clear();
            owner.ReserveReload = 0;
            owner.bowReserveTarget = owner.bowReserveCount = owner.bowReserveSeconds = 0;
        }
        else if (owner.bowReserveTarget != 0)
            owner.SetBowReserveTarget(owner.bowReserveTarget);
    }

    bool SendBowReinforcement(bool relief = false)
    {
        var owner = Game.GetPlayer(Player);
        if (!owner.HasArmedReserve || Game.StandingCastle(owner) is not { IsDone: true } castle) return false;
        if (castle == this)
        {
            var kit = owner.DrawReserve();
            if (relief && RotateGuard(kit, out var returning))
                owner.ReturnGuard(returning);
            else if (relief || !AddArcher(kit))
            {
                owner.ReturnGuard(kit);
                return false;
            }
        }
        else
        {
            if (castle.Inventory is not { } stock ||
                !Game.SupplyStores(Game.GetFlag(FlagIndex), out _, out _, this, needsPassage: true).Contains(stock))
                return false;
            // Same road, bridge, ferry and gate reservations as a recruit.
            // The traveller represents the graduate, never a second recruit.
            var soldier = stock.SpawnSerfGeneric();
            if (soldier == null || !stock.CallOutSerf(soldier)) return false;
            bowWorker = soldier.Index;
            soldier.BowReinforcement = true;
            soldier.BowRelief = relief;
            if (relief) owner.ReliefsOnRoad++;
            soldier.BowEquipment = owner.DrawReserve();
            soldier.GoOutFromInventory(stock.Index, FlagIndex, Serf.BowEntry);
        }
        BowTrainingSeconds = 0;
        return true;
    }

    internal bool AwaitsBowReinforcement(Serf traveller) =>
        bowWorker == traveller.Index && Player == traveller.Player && BowGuardEnabled &&
        (traveller.BowRelief ? HasBowRelief && BowCapacity > 0 && ignition == 0 : BowCapacity > TrainedArchers);
}

internal partial class Serf
{
    internal bool BowReinforcement;

    // At a lost destination use the regular road home. If even that road
    // was cut, the normal lost-settler search can find another warehouse.
    bool HandleBowRouteLost()
    {
        if (!BowReinforcement || stateData.Walking.Direction1 != BowEntry) return false;
        stateData.Walking.Direction1 = -2;
        stateData.Walking.Destination = Game.StandingCastle(Game.GetPlayer(Player))?.FlagIndex ?? 0;
        Counter = 0;
        return true;
    }

    bool ReturnBowReinforcement(Inventory stock)
    {
        if (!BowReinforcement) return false;
        var owner = Game.GetPlayer(Player);
        EndBowRelief();
        if (Game.RulesV56 && Game.StandingCastle(owner) is { } castle && castle.Inventory != stock)
        {
            SetState(State.FinishedBuilding);
            state.Tick = Game.Tick;
            return true;
        }
        BowReinforcement = false;
        if (Game.StandingCastle(owner)?.Inventory != stock)
        {
            // Stranded on another network. Return the kit and civilian here.
            stock.PushResource(Good.Bow);
            if (BowEquipment.Spent == 0) stock.PushResource(Good.ArrowBundle);
            BowEquipment = default;
            return false;
        }
        owner.ReturnGuard(BowEquipment);
        SerfType = Type.Dead;
        Game.DeleteSerf(this);
        return true;
    }
}
