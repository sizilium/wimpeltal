using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

public partial class Game
{
    uint ChooseSiegeYard(Player player, uint[] sites, Flag[] stores, Building[] fronts)
    {
        if (sites.Length == 0) return Global.INVALID_MAPPOS;
        var goal = fronts.Where(b => b.BuildingType == Building.Type.Castle)
            .MinBy(b => Map.Distance(b.Position, sites[0])) ?? fronts.MinBy(b => Map.Distance(b.Position, sites[0]));
        int best = int.MaxValue;
        uint choice = RulesV60 ? Global.INVALID_MAPPOS : sites[0];
        // Up to 32 searches over the same country, which does not change meanwhile.
        var ways = WagonGroundCache.For(Map);
        using var unchanged = ways.Keep();
        foreach (uint site in sites)
        {
            // Check a real route before committing resources. A new road
            // flag at the foot of the yard will itself occupy one exit.
            uint gate = Map.MoveDownRight(site);
            var probe = new Tribock(this, 0, player.Index, site);
            int march = probe.CanFireAt(goal.Position) ? 0 :
                probe.FiringRoute(goal.Position, _ => 0, gate)?.Count ?? 1000;
            // Without any way to a firing position the engine would never fight.
            if (RulesV60 && march == 1000 && !fronts.OrderBy(b => Map.Distance(b.Position, site)).ThenBy(b => b.Index).Take(3)
                .Any(b => probe.CanFireAt(b.Position) || probe.FiringRoute(b.Position, _ => 0, gate) != null)) continue;
            int exits = 0;
            foreach (var d in DirectionCycleCW.CreateDefault())
                if (d != Direction.DownRight && WagonStep(site, Map.Move(site, d), d, probe)) exits++;
            int supply = stores.Min(f => Map.Distance(gate, f.Position));
            int score = march + 2 * supply + (exits == 1 ? 8 : 0);
            if (score < best)
            {
                best = score;
                choice = site;
            }
        }
        return choice;
    }

    // Only older matches grant additional engines for warehouses.
    internal Building.Type SiegeBuilding => RulesV64 ? Building.Type.Fortress : Building.Type.Stock;

    bool FanEconomyReady(Player p, bool allowFinishingMill = false) =>
        (allowFinishingMill ? HasAnyOfBuildingCompletedOrMaterialsAtPlace(p, Building.Type.Sawmill) :
            p.GetCompletedBuildingCount(Building.Type.Sawmill) > 0) &&
        p.GetCompletedBuildingCount(Building.Type.Lumberjack) > 0 &&
        p.GetCompletedBuildingCount(Building.Type.Hut) > 0 &&
        (p.GetCompletedBuildingCount(Building.Type.Stonecutter) > 0 ||
         p.GetCompletedBuildingCount(Building.Type.StoneMine) > 0);

    internal bool PlanSiegeBuilding(Player p)
    {
        if (RulesV64)
        {
            if (!TrebuchetUnlocked || IsTribockLesson || p.AI is not { CanAttack: true, CanExpand: true, BelowMilitaryLimit: true } ai ||
                !p.HasCastle || p.EmergencyProgramActive || p.CastleUnderSiege || p.IncompleteBuildingCount >= 5) return false;
            bool fan = ai.SiegePlanner;
            uint forts = p.GetTotalBuildingCount(Building.Type.Fortress);
            int target = fan ? 1 + ai.SiegeStocks : p.AISkill >= 30 ? 2 : 1;
            if (forts >= target || GameTime < (fan ? 480 : 1320) + 720 * forts ||
                p.GetIncompleteBuildingCount(Building.Type.Fortress) >= (fan && p.AISkill >= 30 ? 2 : 1)) return false;
            // A fan can start while the supplied sawmill is being finished.
            // The first wagon itself still waits for the full economy.
            return FanEconomyReady(p, allowFinishingMill: fan && forts == 0) &&
                GetFreeKnightCount(p) >= 6 + 2 * forts &&
                GetResourceAmountInInventories(p, Resource.Type.Steel) >= 4 &&
                GuardStrategy.CanSparePost(p, ai.ExpandFocus) && BuildingAvailableTo(Building.Type.Fortress, p);
        }
        if (p.AI?.SiegePlanner == true)
        {
            int stocks = (int)p.GetTotalBuildingCount(Building.Type.Stock);
            return stocks < p.AI.SiegeStocks && GameTime >= 720 + 720 * stocks &&
                p.HasCastle && !p.EmergencyProgramActive && !p.CastleUnderSiege &&
                stocks == p.GetCompletedBuildingCount(Building.Type.Stock) && p.IncompleteBuildingCount < 5 &&
                FanEconomyReady(p) && GetFreeKnightCount(p) >= 6 + 2 * stocks &&
                GetResourceAmountInInventories(p, Resource.Type.Steel) >= 4 &&
                BuildingAvailableTo(Building.Type.Stock, p);
        }
        return RulesV58 && GameTime >= 1320 && p.AISkill >= 30 && TrebuchetUnlocked && !IsTribockLesson &&
        p.AI?.CanAttack == true && p.HasCastle && !p.EmergencyProgramActive && !p.CastleUnderSiege &&
        p.GetTotalBuildingCount(Building.Type.Stock) == 0 && p.IncompleteBuildingCount < 5 &&
        p.GetCompletedBuildingCount(Building.Type.Sawmill) > 0 &&
        p.GetCompletedBuildingCount(Building.Type.Lumberjack) > 0 &&
        p.GetCompletedBuildingCount(Building.Type.Hut) > 0 &&
        GetFreeKnightCount(p) >= 8 && GetResourceAmountInInventories(p, Resource.Type.Steel) >= 6 &&
        BuildingAvailableTo(Building.Type.Stock, p);
    }

    internal uint SiegeBuildingSite(AI ai, Player player)
    {
        var type = SiegeBuilding;
        var routes = ai.LinkRoutes(type);
        var candidates = new Dictionary<uint, int>();
        var existing = !RulesV64 && ai.SiegePlanner ? GetPlayerInventories(player).Select(s => GetFlag(s.Flag)?.Position)
            .Where(pos => pos.HasValue).Select(pos => pos.Value).ToArray() : [];
        // A warehouse opens up a distant district. A fortress needs a short
        // supply line and enough distance to leave room for the workshops.
        foreach (var f in GetPlayerFlags(player).Where(f => f.LandPaths > 0)
            .OrderByDescending(f => Map.Distance(f.Position, player.CastlePosition))
            .ThenBy(f => f.Position).Take(20))
        {
            if (routes.Cost(f) == uint.MaxValue) continue;
            for (uint i = 0; i < 61; i++)
            {
                uint gate = Map.PositionAddSpirally(f.Position, i);
                uint site = Map.MoveUpLeft(gate);
                int distance = Map.Distance(player.CastlePosition, site);
                if (distance < 5 || !CanBuildBuilding(site, type, player)) continue;
                if (existing.Length > 1) distance = existing.Min(pos => Map.Distance(pos, gate));
                if (distance < 5) continue;
                int score = (RulesV64 ? -distance : Math.Min(14, distance)) - 3 * Map.Distance(f.Position, gate);
                if (!candidates.TryGetValue(site, out int old) || old < score) candidates[site] = score;
            }
        }
        foreach (var site in candidates.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).Take(12))
            if (ai.CanLinkBuildingSite(site.Key, type, routes)) return site.Key;
        return Global.INVALID_MAPPOS;
    }

    // Walled in by its own town or without a road, an engine only binds
    // knights, stones and one of the few places. Give it up for a better site.
    internal void GiveUpUselessEngines(Player p, Tribock[] group)
    {
        if (!RulesV60 || GameTime % 300 != 0) return;
        foreach (var t in group)
        {
            if (t.Phase == SiegePhase.Building)
            {
                if (t.Works is not { Work: 0 } works || GetFlagAtPosition(works.FlagPosition) is { } yard &&
                    yard.Player == p.Index && LandSupply(p, yard)) continue;
            }
            else if (t.Phase != SiegePhase.Idle || t.Fighting || GameTime - t.FinishedAt < 600 || SeaStrategy.OnWatch(t) || !WalledIn(t)) continue;
            SiegeOrder(p, 8, t.Index, 0);
        }
        // An engine that ran dry may still come back for the pile.
        if (group.Any(t => t.Built && t.Stones < 3 && Tribocks.Contains(t))) return;
        foreach (var d in Depots.Where(d => d.Owner == p.Index && d.Enabled).ToArray())
            if (!Tribocks.Any(t => !t.Burning && DepotAlly(t.Owner, d.Owner) && (Map.Distance(t.Position, d.Position) <= 6 ||
                t.Destination < Map.TileCount && Map.Distance(t.Destination, d.Position) <= 6)))
                SiegeOrder(p, 12, d.Position, 0);
    }

    // Only a small closed area counts. A long way round is no reason to stop.
    internal bool WalledIn(Tribock t)
    {
        const int enough = 400;
        var seen = new HashSet<uint> { t.Position };
        var open = new Queue<uint>();
        open.Enqueue(t.Position);
        while (open.TryDequeue(out uint at))
            foreach (var d in DirectionCycleCW.CreateDefault())
            {
                uint next = Map.Move(at, d);
                if (seen.Contains(next) || !WagonStep(at, next, d, t)) continue;
                if (seen.Count >= enough) return false;
                seen.Add(next);
                open.Enqueue(next);
            }
        var targets = Buildings.Where(b => b.Index != 0 && !b.IsBurning && !AreAllies(t.Owner, b.Player)).Select(b => b.Position)
            .Concat(Tribocks.Where(other => !other.Burning && !AreAllies(t.Owner, other.Owner)).Select(other => other.Position)).ToArray();
        foreach (uint at in seen)
            if (t.CanStand(at))
                foreach (uint target in targets)
                    if (Map.Distance(at, target) <= 12 && t.CanFireFrom(at, target)) return false;
        return true;
    }

    // Waiting for a full load only makes sense while stones can still come.
    internal bool StonesComing(Tribock t) => !RulesV60 || StonesEnRoute(t) > 0 || t.WaitingLoad is { Stones: > 0 } ||
        GetResourceAmountInInventories(GetPlayer(t.Owner), Resource.Type.Stone) > 0 ||
        GetFlagAtPosition(t.LoadFlag) is { } bank && (Depots.Exists(d => d.Enabled && d.Flag == bank.Index && d.Stones > 0) ||
            Bridge.Incoming(this, bank, Resource.Type.Stone) > 0) ||
        RulesV61 && Depots.Exists(d => d.Enabled && d.Stones > 0 && DepotAlly(t.Owner, d.Owner) && LoadsFrom(t, d.Position));

    // A supplied yard flag can serve several crews. Only reserve a pile
    // where a porter can actually reach a wagon and the town can spare it.
    void PlanStoneDepot(Player p, Tribock[] group)
    {
        if (GameTime % 120 != 0 || p.EmergencyProgramActive || p.CastleUnderSiege ||
            GetResourceAmountInInventories(p, Resource.Type.Stone) < Tribock.Capacity + 12) return;
        var depots = Depots.Where(d => d.Owner == p.Index && d.Enabled).ToArray();
        if (depots.Length >= Math.Min(group.Length, p.AI.SiegeStocks)) return;
        var wagons = group.Where(t => t.Built && t.Phase is SiegePhase.Idle or SiegePhase.Ready &&
            !depots.Any(d => Map.Distance(t.Position, d.Position) <= 6 && SafeSupplyLine(t, d.Position))).ToArray();
        if (wagons.Length == 0) return;
        var flag = GetPlayerFlags(p).Where(f => (RulesV64 || !f.HasBuilding) &&
                wagons.Any(t => Map.Distance(t.Position, f.Position) <= 6) &&
                !depots.Any(d => Map.Distance(f.Position, d.Position) < 5) && CanDepot(p, f.Position))
            .Select(f => new { f, score = wagons.Sum(t => Map.Distance(t.Position, f.Position) is > 0 and <= 6 &&
                SafeSupplyLine(t, f.Position) ? 12 - Map.Distance(t.Position, f.Position) : 0) })
            .Where(pair => pair.score > 0).OrderByDescending(pair => pair.score).ThenBy(pair => pair.f.Index)
            .FirstOrDefault()?.f;
        if (flag != null) SiegeOrder(p, 11, flag.Position, 0);
    }

    void ReturnForStones(Player player, Tribock t, Tribock[] group)
    {
        var places = new HashSet<uint>();
        foreach (var flag in GetPlayerFlags(player).OrderBy(f => Map.Distance(f.Position, t.Position))
            .Where(f => LandSupply(player, f)).Take(12))
        {
            for (int d = 0; d < 6; d++)
            {
                uint at = Map.Move(flag.Position, (Direction)d);
                if (t.CanStand(at) && (!Map.HasOwner(at) || Map.GetOwner(at) == player.Index) &&
                    !group.Any(other => other != t && other.Destination == at))
                    places.Add(at);
            }
        }
        t.SeekSupply(places);
    }

    // A crew with a clear approach can advance even if the next wagon
    // must go around the town. Keep one target for the whole battery.
    void DirectBattery(Player p, Tribock[] group)
    {
        if (group.Length == 0) return;
        var castle = Players.Where(other => !AreAllies(p.Index, other.Index))
            .Select(StandingCastle).Where(c => c is { IsDone: true, IsBurning: false })
            .OrderByDescending(c => group.Any(t => t.Target == c.Position))
            .ThenByDescending(c => c.SiegeDamage)
            .ThenBy(c => Map.Distance(p.CastlePosition, c.Position)).ThenBy(c => c.Index).FirstOrDefault();
        var ready = group.Where(t => t.Guards >= 2 && t.Stones >= 4).ToArray();
        foreach (var t in group)
        {
            if (t.Guards < 2 || t.Phase is not (SiegePhase.Ready or SiegePhase.Idle)) continue;
            if (t.Stones == 0 || castle == null ||
                Tribocks.Any(other => other.Enemy == p.Index && other.Target < Map.TileCount &&
                    !AreAllies(t.Owner, other.Owner) && t.CanFireAt(other.Position)))
            {
                DirectTribock(p, t, group);
                continue;
            }
            if (t.Stones < 4 && t.LoadFlag >= Map.TileCount) SiegeOrder(p, 6, t.Index, 0);
            bool paired = group.Any(other => other != t && other.Guards >= 2 && other.Stones > 0 &&
                (other.Target == castle.Position || other.CanFireAt(castle.Position)));
            bool inRange = t.CanStand(t.Position) && t.CanFireAt(castle.Position);
            // One full load can never destroy a castle. Keep the first crew
            // from draining the supply while the second fortress is built.
            bool needsPartner = RulesV64 && castle.SiegeDamage >= Tribock.Capacity && castle.SecondSiegeEngine == 0;
            if (needsPartner && castle.FirstSiegeEngine == t.Index && !paired)
            {
                DirectTribock(p, t, group);
                continue;
            }
            if (inRange && (paired || castle.SiegeDamage > 0 || p.AI.EarlySiegeMission && t.Stones >= 4))
            {
                t.Aim(castle.Position);
                continue;
            }
            // Before a long advance, remove a nearby post or enemy wagon
            // from a supplied position instead of driving past it.
            if (!p.AI.EarlySiegeMission && !inRange && t.CanStand(t.Position) &&
                (Tribocks.Any(other => !other.Burning && !AreAllies(t.Owner, other.Owner) && t.CanFireAt(other.Position)) ||
                 Buildings.Any(b => !b.IsBurning && b.IsMilitary() && !AreAllies(t.Owner, b.Player) && t.CanFireAt(b.Position))))
            {
                DirectTribock(p, t, group);
                continue;
            }
            int needed = needsPartner && castle.FirstSiegeEngine != t.Index ? 2 : 4;
            if (t.Stones < needed && t.LoadFlag < Map.TileCount && StonesComing(t)) continue;
            if (!inRange && (ready.Length >= 2 || p.AI.EarlySiegeMission || castle.SiegeDamage > 0) &&
                t.Stones >= Math.Min(needed, 3) && !t.Fighting)
            {
                if (GameTime % 90 != 0) continue;
                uint at = FiringPosition(t, castle, Global.INVALID_MAPPOS, group);
                if (at < Map.TileCount && t.StartRoute(at)) continue;
            }
            // Hold ammunition for an approaching partner, but never wait
            // indefinitely when terrain or a destroyed workshop cuts it off.
            if (GameTime - t.FinishedAt < 480 && (ready.Length < 2 || inRange)) continue;
            DirectTribock(p, t, group);
        }
    }

    // Orders already in flight and real destinations are the plan. No private
    // timers or remembered map searches are needed on a rejoined client.
    bool CoordinateSiege(Player player, Tribock[] group)
    {
        if (group.Length != 2) return false;
        var a = group[0];
        var b = group[1];
        bool Free(Tribock t) => t.Guards >= 2 &&
            (t.Phase == SiegePhase.Ready || t.Phase == SiegePhase.Idle && !t.Fighting);
        bool CanJoin(Tribock t) => t.Built && t.Guards >= 2 && t.Stones > 0 &&
            (Free(t) || t.Destination < Map.TileCount || t.Target < Map.TileCount);
        bool CanReach(Tribock t, uint goal) => t.Destination < Map.TileCount
            ? t.CanFireFrom(t.Destination, goal) : t.CanStand(t.Position) && t.CanFireAt(goal);
        bool NeedsLoad(Tribock t) => t.Stones < 4 && t.LoadFlag < Map.TileCount && StonesComing(t);

        if (!Free(a) && !Free(b)) return false;
        var castles = Players.Where(other => !AreAllies(player.Index, other.Index))
            .Select(StandingCastle).Where(c => c is { IsDone: true, IsBurning: false })
            .OrderByDescending(c => a.Target == c.Position || b.Target == c.Position)
            .ThenByDescending(c => CanReach(a,c.Position) || CanReach(b,c.Position))
            .ThenBy(c => Math.Max(Map.Distance(a.Position, c.Position), Map.Distance(b.Position, c.Position)))
            .ThenBy(c => c.Index).Take(2).ToArray();
        if (castles.Length == 0) return false;

        // Return fire immediately when the besieger is aiming at this realm.
        if (Tribocks.Any(enemy => enemy.Target != Global.INVALID_MAPPOS && enemy.Enemy == player.Index &&
            !AreAllies(player.Index, enemy.Owner) && group.Any(t => Free(t) && t.CanFireAt(enemy.Position))))
            return false;

        foreach (var castle in castles)
        {
            uint target = castle.Position;
            if (CanReach(a, target) && CanReach(b, target) && a.Stones > 0 && b.Stones > 0 &&
                a.Guards >= 2 && b.Guards >= 2 && a.Destination >= Map.TileCount && b.Destination >= Map.TileCount)
            {
                if (castle.SiegeDamage == 0 && a.Stones + b.Stones < 8 && (NeedsLoad(a) || NeedsLoad(b))) return true;
                foreach (var t in group)
                    if (Free(t)) t.Aim(target);
                return true;
            }
        }

        // A first crew may be ready much earlier. Don't expose it alone or
        // spend its ammunition on a cottage before the second can set out.
        if (!CanJoin(a) || !CanJoin(b) || a.Stones < 4 || b.Stones < 4)
        {
            if (a.Target < Map.TileCount || b.Target < Map.TileCount || a.Fighting || b.Fighting) return false;
            return group.All(t => !t.Built || t.LoadFlag < Map.TileCount || t.Stones >= 4) &&
                group.Any(t => t.Built && GameTime - t.FinishedAt < 1200);
        }
        if (a.Target < Map.TileCount || b.Target < Map.TileCount) return false;
        if (GameTime % 90 != 0) return true;
        foreach (var castle in castles)
        {
            uint target = castle.Position;
            uint PositionFor(Tribock t, uint reserved)
            {
                if (CanReach(t, target)) return t.Destination < Map.TileCount ? t.Destination : t.Position;
                if (!Free(t)) return Global.INVALID_MAPPOS;
                return FiringPosition(t, castle, reserved);
            }
            uint first = PositionFor(a, b.Destination);
            if (first >= Map.TileCount) continue;
            uint second = PositionFor(b, first);
            if (second >= Map.TileCount) continue;
            if (Free(a) && first != a.Position) a.StartRoute(first);
            if (Free(b) && second != b.Position) b.StartRoute(second);
            return true;
        }
        return false;
    }

    uint FiringPosition(Tribock t, Building target, uint reserved, Tribock[] group = null)
    {
        var posts = Buildings.Where(b => b.IsDone && !b.IsBurning && b.IsMilitary() &&
            !AreAllies(t.Owner, b.Player) && Map.Distance(b.Position, target.Position) <= 24).ToArray();
        int Risk(uint at)
        {
            if (at == reserved || group != null && group.Any(other => other != t && other.Destination == at)) return -1;
            int nearest = 12;
            foreach (var b in posts)
                nearest = Math.Min(nearest, Map.Distance(at, Map.MoveDownRight(b.Position)));
            // Prefer a long sortie and a position outside tower range. The
            // approach still pays actual terrain and slope costs.
            int fields = 2 * (12 - nearest) + (nearest <= 5 ? 8 : 0);
            if (Map.HasOwner(at) && !AreAllies(t.Owner, Map.GetOwner(at))) fields += 3;
            return fields * 3 * Serf.FlatStepTicks;
        }
        var path = t.FiringRoute(target.Position, Risk);
        return path == null ? Global.INVALID_MAPPOS : path[^1];
    }
}
