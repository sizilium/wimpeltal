using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

internal partial class Serf
{
    internal uint PatrolHome => state.PatrolHome;
    internal bool IsManualPatrol => state.ManualPatrol;

    internal bool IsApproachingMilitary => IsKnight && SerfState is State.KnightFreeWalking or
        State.KnightEngagingBuilding or State.KnightOccupyEnemyBuilding;

    internal bool ThreatensMilitaryOf(uint player) => IsApproachingMilitary && GetAssaultTarget()?.Player == player;
    internal Building ActiveAssault => IsApproachingMilitary ? GetAssaultTarget() : null;

    internal bool ThreatensPatrolAlly(uint defender) =>
        Game.TeamPlanning && ActiveAssault is { } target && Game.AreAllies(defender, target.Player);

    internal static bool CanPatrolStand(Map map, uint position) =>
        !map.IsInWater(position) && Map.MapSpaceFromObject[(int)map.GetObject(position)] <= Map.Space.Semipassable;

    void ObserveMilitaryAssault()
    {
        if (!IsKnight || PatrolHome != 0 || state.ReturningPatrol)
            return;

        if (SerfState == State.KnightFreeWalking && stateData.FreeWalking.NegDistance1 == -128)
        {
            state.AssaultTarget = 0;
            AssaultOrder = 0;
            return;
        }

        var map = Game.Map;
        if (state.AssaultTarget == 0)
        {
            // Attacks already underway in older saves have only a walking destination.
            var target = SerfState switch
            {
                State.KnightFreeWalking when stateData.FreeWalking.NegDistance1 != -128 =>
                    map.MoveUpLeft(map.PositionAdd(Position, stateData.FreeWalking.DistanceX, stateData.FreeWalking.DistanceY)),
                State.KnightEngagingBuilding or State.KnightOccupyEnemyBuilding => map.MoveUpLeft(Position),
                _ => Global.INVALID_MAPPOS
            };

            if (target == Global.INVALID_MAPPOS || Game.GetBuildingAtPosition(target) is not { } castle ||
                !castle.IsMilitary() || Game.AreAllies(castle.Player, Player))
                return;

            state.AssaultTarget = castle.Index;
        }

        if (SerfState is State.KnightFreeWalking or State.KnightEngagingBuilding or State.KnightOccupyEnemyBuilding or
            State.KnightPrepareAttacking or State.KnightAttacking or State.KnightAttackingVictory or
            State.KnightEngageAttackingFree or State.KnightEngageAttackingFreeJoin or State.KnightPrepareAttackingFree or
            State.KnightAttackingFree or State.KnightAttackingVictoryFree or State.KnightAttackingFreeWait or
            State.KnightEngageDefendingFree or State.KnightPrepareDefendingFree or State.KnightPrepareDefendingFreeWait or
            State.KnightDefendingFree or State.KnightDefendingVictoryFree)
        {
            if (GetAssaultTarget() is { SupportsPatrols: true } target &&
                map.Distance(Position, target.Position) <= target.DefensivePatrolRadius + 4)
                target.ObserveDefensivePatrolAttack();
        }
    }

    internal long AssaultOrder;
    internal Building BowAssaultTarget => GetAssaultTarget();

    Building GetAssaultTarget()
    {
        var target = state.AssaultTarget == 0 ? null : Game.GetBuilding(state.AssaultTarget);
        return target is { IsBurning: false } && (target.IsDone || target.IsColonySite) && !Game.AreAllies(target.Player, Player) &&
            (target.IsMilitary() || target.BuildingType == Building.Type.Harbour) ? target : null;
    }

    bool ResumeMilitaryAssault()
    {
        if (GetAssaultTarget() is not { } castle)
            return false;

        var map = Game.Map;
        uint flag = map.MoveDownRight(castle.Position);
        SetState(State.KnightFreeWalking);
        stateData.FreeWalking.DistanceX = map.DistanceX(Position, flag);
        stateData.FreeWalking.DistanceY = map.DistanceY(Position, flag);
        stateData.FreeWalking.NegDistance1 = 0;
        stateData.FreeWalking.NegDistance2 = 0;
        stateData.FreeWalking.Flags = Position == flag ? 8 : 0;
        return true;
    }

    internal void StartMilitaryPatrol(Building castle, Direction sector, bool manual)
    {
        state.PatrolHome = castle.Index;
        state.PatrolSector = (byte)sector;
        state.ManualPatrol = manual;
        state.AssaultTarget = 0;
        AssaultOrder = 0;
        state.Tick = Game.Tick;
        Counter = 0;

        LeaveBuilding(false);
        stateData.LeavingBuilding.FieldB = 0;
        stateData.LeavingBuilding.Destination = 0;
        stateData.LeavingBuilding.Destination2 = 0;
        stateData.LeavingBuilding.Direction = 0;
        stateData.LeavingBuilding.NextState = State.KnightFreeWalking;
    }

    internal void CancelMilitaryPatrol()
    {
        if (PatrolHome != 0 && !IsManualPatrol && Game.GetBuilding(PatrolHome) is
            { BuildingType: Building.Type.Tower, IsBurning: false } tower && tower.Player == Player)
            tower.RequestedKnightDefeatOnWalk();

        state.PatrolHome = 0;
        state.ManualPatrol = false;
        state.ReturningPatrol = false;
    }

    internal void ReturnToTowerGarrison(uint firstKnight)
    {
        SetState(State.DefendingTower);
        stateData.Defending.NextKnight = firstKnight;
        Counter = 6000;
    }

    bool FinishDefensivePatrolReturn(Building building)
    {
        if (IsManualPatrol || PatrolHome == 0 || building.Index != PatrolHome || building.Player != Player)
            return false;

        state.PatrolHome = 0;
        Game.Map.SetSerfIndex(Position, 0);
        building.ReturnPatrolKnight(this);
        return true;
    }

    Flag GetMainCastleFlag()
    {
        var player = Game.GetPlayer(Player);
        if (player.HasCastle && Game.StandingCastle(player) is { IsDone: true } castle)
            return Game.GetFlag(castle.FlagIndex);

        return null;
    }

    void BeginReturnToMainCastle()
    {
        CancelMilitaryPatrol();
        var flag = GetMainCastleFlag();
        if (flag == null)
        {
            FindInventory();
            return;
        }

        var map = Game.Map;
        state.ReturningPatrol = true;
        stateData.FreeWalking.DistanceX = map.DistanceX(Position, flag.Position);
        stateData.FreeWalking.DistanceY = map.DistanceY(Position, flag.Position);
        stateData.FreeWalking.NegDistance1 = -128;
        stateData.FreeWalking.NegDistance2 = 0;
        stateData.FreeWalking.Flags = Position == flag.Position ? 8 : 0;
    }

    bool FinishReturnToMainCastle()
    {
        if (GetMainCastleFlag() is not { } flag || Position != flag.Position)
            return false;

        if (Game.Map.HasSerf(flag.Building.Position))
        {
            Animation = 85;
            Counter = 32;
        }
        else
        {
            state.ReturningPatrol = false;
            EnterBuilding(-2, false);
        }

        return true;
    }

    void WalkBackToMainCastle()
    {
        if (GetMainCastleFlag() is not { } destination)
        {
            CancelMilitaryPatrol();
            FindInventory();
            return;
        }

        if (FinishReturnToMainCastle())
            return;

        if (Game.GetFlagAtPosition(Position) is { } origin && origin.Player == Player && origin.CanLeaveOnFootOrByFerry() &&
            FlagSearch.Single(origin, (flag, _) => flag == destination, land: true, transporter: false, null, ferries: true))
        {
            SetState(State.Walking);
            stateData.Walking.Destination = destination.Index;
            stateData.Walking.Direction1 = -2;
            stateData.Walking.Direction = 0;
            stateData.Walking.WaitCounter = 0;
            Counter = 0;
            return;
        }

        if (TryFindLandStep(position => position == destination.Position, 16, out var step))
        {
            Counter = 0;
            StartWalking(step, 32, true);
            var map = Game.Map;
            stateData.FreeWalking.DistanceX = map.DistanceX(Position, destination.Position);
            stateData.FreeWalking.DistanceY = map.DistanceY(Position, destination.Position);
            stateData.FreeWalking.Flags = 0;
            return;
        }

        HandleFreeWalkingCommon();
        if (SerfState != State.KnightFreeWalking)
            state.ReturningPatrol = false;
    }

    bool PatrolOpponent(Serf enemy, Building home)
    {
        if (Game.RulesV58) return CanIntercept(enemy);
        if (Game.AreAllies(enemy.Player, Player) || !enemy.IsApproachingMilitary) return false;
        return IsManualPatrol
            ? enemy.ThreatensMilitaryOf(Player) || enemy.PatrolHome != 0 || enemy.ThreatensPatrolAlly(Player)
            : enemy.state.AssaultTarget == home.Index;
    }

    void UpdateMilitaryPatrol()
    {
        var home = Game.GetBuilding(PatrolHome);
        if (IsManualPatrol && (home?.ManualPatrolActive != true || home.Player != Player))
        {
            BeginReturnToMainCastle();
            return;
        }

        // On guard at a new harbour, or on the way into it now that it stands.
        bool site = !IsManualPatrol && home is { BuildingType: Building.Type.Harbour } && Game.RulesV74;
        if (site && (home.Player != Player || !home.IsColonySite && !home.IsOpenHarbour))
        {
            state.PatrolHome = 0;
            LeaveSite(Position);
            return;
        }

        if (home is not { IsBurning: false } || home.Player != Player ||
            !site && !(IsManualPatrol ? home.SupportsManualPatrols : home.SupportsPatrols))
        {
            CancelMilitaryPatrol();
            // The site was pulled down while he fought for it: the ship takes him, for there is no store on this island.
            if (home == null && Game.RulesV74 && Game.SeaPlaces.Count != 0 &&
                !Game.Inventories.Any(s => s.Player == Player && Game.Map.IsleAt(Game.GetBuilding(s.Building).Position) == Game.Map.IsleAt(Position)))
                LeaveSite(Position);
            else FindInventory();
            return;
        }

        var map = Game.Map;
        bool returning = site ? !home.IsColonySite : !IsManualPatrol && !home.DefensivePatrolActive;
        int radius = site ? Math.Max(Building.SitePatrolRadius, map.Distance(Position, home.Position)) : IsManualPatrol ? Building.ManualPatrolRadius : home.DefensivePatrolRadius;
        uint entrance = map.MoveDownRight(home.Position);
        if (returning && Position == entrance)
        {
            if (!map.HasSerf(home.Position))
            {
                if (site) state.PatrolHome = 0;
                EnterBuilding(site ? -2 : -1, false);
            }
            else
            {
                Animation = 85;
                Counter = 32;
            }
            return;
        }

        // Patrols use the same walking animations and free-knight fights as other knights.
        // The local search keeps them within their patrol area, even when walking around obstacles.
        var sector = (Direction)state.PatrolSector;
        uint waypoint = home.Position;
        int patrolDistance = site ? Building.SitePatrolRadius - 1 : IsManualPatrol ? radius - 2 : radius - 1;
        for (int step = 0; step < patrolDistance; ++step)
            waypoint = map.Move(waypoint, sector);

        var visited = new HashSet<uint> { Position };
        var pending = new Queue<(uint Position, Direction First)>();
        pending.Enqueue((Position, Direction.None));
        Direction best = Direction.None;
        uint destination = returning ? entrance : Game.PatrolObjective(this, home, radius, waypoint);
        int bestDistance = map.Distance(Position, destination);

        while (pending.TryDequeue(out var node))
        {
            foreach (var direction in DirectionCycleCW.CreateDefault())
            {
                uint next = map.Move(node.Position, direction);
                if (map.Distance(next, home.Position) > radius || !CanPatrolStand(map, next) ||
                    map.RoadSegmentInWater(node.Position, direction))
                    continue;

                if (map.HasSerf(next))
                {
                    if ((!returning || site && Game.RulesV75) && Game.GetSerfAtPosition(next) is { } enemy && PatrolOpponent(enemy, home))
                    {
                        if (node.First == Direction.None)
                        {
                            Intercept(enemy, direction);
                            return;
                        }

                        StartWalking(node.First, 32, true);
                        return;
                    }

                    continue;
                }

                // The gate and the jetty belong to the builder and the crew.
                if (!visited.Add(next) || site && !returning && (next == entrance || map.IsQuay(next) && !map.IsQuay(node.Position)))
                    continue;

                var first = node.First == Direction.None ? direction : node.First;
                int distance = map.Distance(next, destination);
                if (distance < bestDistance)
                {
                    best = first;
                    bestDistance = distance;
                }

                pending.Enqueue((next, first));
            }
        }

        if (best != Direction.None)
            StartWalking(best, 32, true);
        else
        {
            if (!returning)
                state.PatrolSector = (byte)sector.Turn(1);
            Animation = 82;
            Counter = 32;
        }
    }

    void ReadCastlePatrol(SaveReaderText reader)
    {
        AssaultOrder = reader.HasValue("assault_order") ? reader.Value("assault_order").ReadLong() : 0;
        state.AssaultTarget = reader.HasValue("military_assault") ? reader.Value("military_assault").ReadUInt() : 0;
        state.PatrolHome = reader.HasValue("military_patrol.home") ? reader.Value("military_patrol.home").ReadUInt() : 0;
        state.PatrolSector = reader.HasValue("military_patrol.sector") ? (byte)(reader.Value("military_patrol.sector").ReadUInt() % 6) : (byte)0;
        state.ManualPatrol = reader.HasValue("military_patrol.manual") && reader.Value("military_patrol.manual").ReadBool();
        state.ReturningPatrol = reader.HasValue("military_patrol.returning") && reader.Value("military_patrol.returning").ReadBool();
    }

    void WriteCastlePatrol(SaveWriterText writer)
    {
        if (AssaultOrder != 0) writer.Value("assault_order").Write(AssaultOrder);
        if (state.AssaultTarget != 0)
            writer.Value("military_assault").Write(state.AssaultTarget);
        if (state.ReturningPatrol)
            writer.Value("military_patrol.returning").Write(true);
        if (PatrolHome != 0)
        {
            writer.Value("military_patrol.home").Write(PatrolHome);
            writer.Value("military_patrol.sector").Write((uint)state.PatrolSector);
            writer.Value("military_patrol.manual").Write(state.ManualPatrol);
        }
    }
}
