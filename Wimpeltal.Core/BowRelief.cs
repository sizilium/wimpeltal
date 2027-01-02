using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Default is a freshly trained archer. A relief never creates ammunition.
internal readonly record struct BowKit(uint Experience, int Spent)
{
    // Old saves contain only combat experience. Rule 69 also counts practice.
    internal int Rank(Game game)
    {
        if (!game.RulesV57) return Experience >= 24 ? 2 : Experience >= 8 ? 1 : 0;
        return Experience >= 12 ? 2 : Experience >= 4 ? 1 : 0;
    }
}

internal sealed partial class Bowman
{
    internal bool AwaitingRelief;
    internal bool CanLeaveWatch => Boat == 0 && !Away && !Drawing && !PendingSalvo && ReloadSeconds == 0 &&
        ShotAge >= 15 * Global.TICKS_PER_SEC;
    internal BowKit Kit => new(experience, 6 - Ammo);

    internal void Practice()
    {
        if (CanLeaveWatch && Rank < 2) ++experience;
    }

    internal Bowman(Game game, Building home, BowKit kit) : this(game, home)
    {
        experience = kit.Experience;
        Ammo = 6 - kit.Spent;
        // Only rested guards can leave their post. Do not replay their last shot.
        fired = unchecked(game.SimulationTicks - 15u * Global.TICKS_PER_SEC);
    }
}

internal partial class Player
{
    // bowReserveCount includes the unnamed graduates. Keep extra data only
    // for guards with experience or spent ammunition.
    internal readonly List<BowKit> returnedBows = new();
    // Derived from the travelling serfs on load. Never scan the population
    // in the bowyer's supply calculation or for each waiting outpost.
    internal int ReliefsOnRoad;
    internal int ReserveReload;
    internal bool HasArmedReserve => bowReserveCount > returnedBows.Count ||
        returnedBows.Exists(k => k.Spent < 6);

    internal void RefillGuard(Building castle)
    {
        if (ReserveReload == 0)
        {
            if (!returnedBows.Exists(k => k.Spent == 6) || castle.Inventory is not
                { ResourceMode: Inventory.Mode.In } store) return;
            if (store.GetCountOf(Resource.Type.ArrowBundle) == 0)
            {
                if ((Game.GameTime + castle.Index) % 4 == 0) castle.RequestBowReserveKit(arrowsOnly: true);
                return;
            }
            store.PopResource(Resource.Type.ArrowBundle);
            ReserveReload = 30;
        }
        else if (--ReserveReload == 0)
        {
            int slot = returnedBows.FindIndex(k => k.Spent == 6);
            returnedBows[slot] = returnedBows[slot] with { Spent = 0 };
        }
    }

    // To the front the best one goes. Aboard a ship the one that the military menu names.
    internal BowKit DrawReserve(bool byChoice = false)
    {
        bowReserveCount--;
        if (returnedBows.Count == 0) return default;
        if (byChoice)
        {
            bool recruits = bowReserveCount >= returnedBows.Count;
            int pick = Enumerable.Range(0, returnedBows.Count).Where(i => returnedBows[i].Spent < 6)
                .OrderBy(i => ArcherPreference(returnedBows[i].Rank(Game))).ThenBy(i => i).DefaultIfEmpty(-1).First();
            if (pick < 0 || recruits && ArcherPreference(0) < ArcherPreference(returnedBows[pick].Rank(Game))) return default;
            var chosen = returnedBows[pick];
            returnedBows.RemoveAt(pick);
            return chosen;
        }
        int best = 0;
        for (int i = 1; i < returnedBows.Count; ++i)
        {
            var a = returnedBows[i];
            var b = returnedBows[best];
            if (a.Spent < 6 && (b.Spent == 6 || a.Experience > b.Experience ||
                a.Experience == b.Experience && a.Spent < b.Spent)) best = i;
        }
        var kit = returnedBows[best];
        if (kit.Spent == 6 && bowReserveCount >= returnedBows.Count) return default;
        returnedBows.RemoveAt(best);
        return kit;
    }

    internal void ReturnGuard(BowKit kit)
    {
        if (kit != default) returnedBows.Add(kit);
        bowReserveCount++;
        if (BowReserveTraining && bowReserveCount >= bowReserveTarget) SetBowReserveTarget(bowReserveTarget);
    }

    internal void CountReserve(Span<int> ranks)
    {
        ranks[0] += bowReserveCount - returnedBows.Count;
        foreach (var kit in returnedBows) ranks[kit.Rank(Game)]++;
    }

    internal int BowSwapStatus()
    {
        if (!Game.RulesV56 || !Game.RulesV53 || !Game.BowRules || !Game.Unlocked(Game.Lessons.SwapKnights))
            return 0;
        if (ReliefsOnRoad > 0) return 8 | 16;
        bool ready = false;
        bool enabled = HasArmedReserve && !CastleUnderSiege &&
            Game.StandingCastle(this)?.Inventory is { SerfMode: Inventory.Mode.In };
        foreach (var post in Game.GetPlayerBuildings(this))
        {
            if (post.AllArchers.Count == 0) continue;
            if (post.HasBowRelief) return 8 | 16;
            if (enabled && !ready && post.CanChangeWatch && post.HasReliefRoute(this)) ready = true;
        }
        return ready ? 8 : 8 | 32;
    }

    internal bool SwapArchers()
    {
        if (BowSwapStatus() != 8) return false;
        bool ordered = false;
        foreach (var post in Game.GetPlayerBuildings(this))
        {
            if (!post.CanChangeWatch || !post.HasReliefRoute(this)) continue;
            foreach (var bow in post.AllArchers)
                if (bow.CanLeaveWatch) ordered = bow.AwaitingRelief = true;
        }
        return ordered;
    }
}

internal partial class Building
{
    internal bool HasBowRelief => archers?.Exists(a => a.AwaitingRelief) == true;
    internal bool CanChangeWatch => archers is { Count: > 0 } && BowCapacity > 0 && ignition == 0 &&
        BowGuardEnabled && archers.Exists(a => a.CanLeaveWatch);

    internal bool HasReliefRoute(Player owner) =>
        Game.StandingCastle(owner) is { IsDone: true } castle && (castle == this ||
        Game.GetFlag(castle.FlagIndex) is { } gate && gate.AcceptsSerfs() &&
        Array.IndexOf(Game.SupplyStores(Game.GetFlag(FlagIndex), out _, out _, this,
            needsPassage: true), castle.Inventory) >= 0);

    void DispatchRelief()
    {
        var owner = Game.GetPlayer(Player);
        if (CanChangeWatch && !owner.CastleUnderSiege &&
            Game.StandingCastle(owner)?.Inventory is { SerfMode: Inventory.Mode.In })
        {
            if (!owner.HasArmedReserve)
            {
                if (owner.ReliefsOnRoad > 0 || owner.ReserveReload > 0) return;
            }
            else if (SendBowReinforcement(relief: true)) return;
        }
        CancelRelief();
    }

    void CancelRelief()
    {
        if (archers != null)
            foreach (var guard in archers) guard.AwaitingRelief = false;
    }

    // Keep the old guard in place until the new one is actually inside.
    // A replacement is a new instance and cannot be picked again by this order.
    bool RotateGuard(BowKit replacement, out BowKit returning)
    {
        returning = default;
        if (!CanChangeWatch) return false;
        int slot = archers.FindIndex(a => a.AwaitingRelief && a.CanLeaveWatch);
        if (slot < 0) return false;
        returning = archers[slot].Kit;
        archers[slot] = new Bowman(Game, this, replacement);
        return true;
    }

    internal void TakeOverWatch(Serf soldier)
    {
        if (bowWorker != soldier.Index || Player != soldier.Player) return;
        bowWorker = 0;
        if (RotateGuard(soldier.BowEquipment, out var returning))
            soldier.BowEquipment = returning;
        else CancelRelief();
    }
}

internal partial class Serf
{
    internal BowKit BowEquipment;
    internal bool BowRelief;

    internal void EndBowRelief()
    {
        if (!BowRelief) return;
        BowRelief = false;
        Game.GetPlayer(Player).ReliefsOnRoad--;
    }

    void LeaveWatch()
    {
        Game.Map.SetSerfIndex(Position, 0);
        GoOutFromBuilding(Game.StandingCastle(Game.GetPlayer(Player))?.FlagIndex ?? 0, 0, -2);
    }

    // If a broken road leads to a warehouse instead, wait inside. A guard
    // with a bow must never join the civilian pool or turn into a fresh kit.
    bool WaitingForCastle()
    {
        if (!BowReinforcement || !Game.RulesV56) return false;
        if (GetBuildingAtPosition() is not { IsBurning: false, Inventory: not null } stop ||
            stop.Player != Player || Game.StandingCastle(Game.GetPlayer(Player)) is not { } castle)
            return false;
        if (unchecked((ushort)(Game.Tick - state.Tick)) < 4 * Global.TICKS_PER_SEC) return true;
        state.Tick = Game.Tick;
        if (stop.HasReliefRoute(Game.GetPlayer(Player)))
            GoOutFromBuilding(castle.FlagIndex, 0, -2);
        return true;
    }
}
