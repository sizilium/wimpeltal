using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

public partial class Game
{
    internal event Action<Bowman> ArcherFell;
    internal void ReportArcherFall(Bowman bow) => ArcherFell?.Invoke(bow);

    bool bowRules = true;
    internal bool ArcherPaceRules { get; set; } = true;
    internal bool RulesV26 { get; set; } = true;
    internal bool BowRulesV24 { get; set; } = true;
    internal bool BowRulesV23 { get; set; } = true;
    internal bool BowRulesV22 { get; set; } = true;
    internal bool BowRulesV21 { get; set; } = true;
    internal bool BowCostRulesV17 { get; set; } = true;
    internal bool BowFireRulesV16 { get; set; } = true;
    internal bool BowRules
    {
        get => bowRules && Unlocked(6);
        set => bowRules = value;
    }

    internal bool Unlocked(int number) => gameType != (int)GameType.Mission || MissionLevel + 1 >= number;

    internal void PlanArchery(Player player)
    {
        if (!BowRules || player.GetCompletedBuildingCount(Building.Type.Bowyer) == 0 || player.TotalKnightCount < 6 || GameTime < 900 || player.EmergencyProgramActive ||
            player.GetCompletedBuildingCount(Building.Type.Sawmill) == 0 ||
            player.GetCompletedBuildingCount(Building.Type.Lumberjack) == 0) return;
        // A frontier post with no crew takes precedence over a second seat.
        // Never fund an entire line of empty galleries while steel is scarce.
        var sites = GetPlayerBuildings(player).Where(b => b.IsMilitary() && b.IsDone && !b.IsBurning)
            .OrderByDescending(b => b.ThreatLevel).ThenBy(b => b.Index).ToArray();
        int towers = 0;
        bool vacant = false;
        foreach (var b in sites)
        {
            if (b.BowProgress < 0) continue;
            towers++;
            if (!b.BowGuardEnabled) continue;
            if (BowFireRulesV16 && b.BowProgress == 100 &&
                (b.BowTrainingSeconds < 0 || b.BowTrainingSeconds == 0 && b.ArcherCount == 0) &&
                !b.HasBowyerRoute()) continue;
            if (b.BowProgress < 100 || b.BowTrainingSeconds != 0) return;
            if (b.ArcherCount != 0 || b.AvailablePatrolKnights == 0) continue;
            if (b.TryTrainBow()) return;
            vacant = true;
        }
        if (vacant || !player.CanReserveBowRecruit) return;
        if (towers < Math.Min(6, player.TotalKnightCount / 6))
        {
            foreach (var b in sites)
            {
                if (b.BowProgress >= 0 || b.AvailablePatrolKnights < 2 || !b.CanAffordBowTower) continue;
                if (b.HasBowyerRoute() && b.TryBuildBowTower()) return;
            }
        }
        foreach (var b in sites)
            if (b.BowCapacity > b.ArcherCount && b.AvailablePatrolKnights > 0 &&
                (!BowFireRulesV16 || b.HasBowyerRoute()) && b.TryTrainBow()) return;
        if (RulesV53 && player.AISkill >= 20 && sites.Any(b => b.ArcherCount > 0))
            player.SetBowReserveTarget(player.AISkill >= 30 ? 2 : 1);
    }

    internal uint PatrolObjective(Serf patrol, Building home, int radius, uint waypoint)
    {
        if (!BowRules) return waypoint;
        int nearest = int.MaxValue;
        foreach (var post in Buildings)
        {
            if (post.ArcherCount == 0 || AreAllies(post.Player, patrol.Player)) continue;
            foreach (var bow in post.Archers)
            {
                if (bow.Aboard) continue;
                uint target = bow.ExposedAt;
                if ((ArcherPaceRules ? target == post.Position : !bow.InField) ||
                    Map.Distance(home.Position, target) > radius) continue;
                int distance = Map.Distance(patrol.Position, target);
                if (distance >= nearest || bow.HasCover) continue;
                nearest = distance;
                waypoint = target;
            }
        }
        return waypoint;
    }

    internal int BowSupportPercent(int rank) => !BowRulesV21 ? 10 + 5 * rank :
        (RulesV45 ? 45 : 40) + 10 * rank;

    // Select first, spend once. A second tower or ally can never stack another salvo.
    internal uint SupportDuel(Serf knight, uint weight) =>
        Supporter(knight)?.Fire(knight.Position, weight) ?? weight;

    // Reserve the two real shooters during the draw. Only those archers may
    // release, even if a different tower becomes ready in the meantime.
    internal bool TimedSalvos => RulesV56 && RulesV39 && RulesV26;

    internal bool BeginDraw(Serf attacker, Serf defender)
    {
        if (!RulesV26 || !BowRules) return false;
        uint a = 0, d = 0;
        if (TimedSalvos)
            foreach (var site in Buildings)
            {
                if (site.ArcherCount == 0 || (!AreAllies(site.Player, attacker.Player) &&
                    !AreAllies(site.Player, defender.Player))) continue;
                foreach (var bow in site.AllArchers) bow.FocusOnDuel(attacker.Position);
            }
        return ResolveArchery(attacker, defender, ref a, ref d, true);
    }

    internal bool ResolveArchery(Serf attacker, Serf defender, ref uint attack, ref uint defense, bool draw = false)
    {
        var target = attacker.BowAssaultTarget;
        uint reserved = RulesV26 && !draw ? attacker.Index : 0;
        var left = Supporter(attacker, fieldFirst: target?.FireReady == true, reserved: reserved);
        var right = Supporter(defender, preferred: target, reserved: reserved);
        if (left == null && right == null) return false;
        // A fire exchange is reciprocal. Never retarget a drawn fire arrow
        // at a knight if the other archer disappears before release.
        bool fire = (!TimedSalvos || reserved != 0 && left?.FireArrow == true) &&
            left is { InField: true } && right is { InField: false } && right.Home.FireReady &&
            target == right.Home && Map.Distance(left.Position, right.Position) is >= 2 and <= 4 &&
            right.ClearShot(left.Position) && (!RulesV26 || left.ClearShot(right.Position));
        if (reserved != 0 && (left?.FireArrow == true || right?.FireArrow == true) &&
            (!fire || left.Target != right.Position || right.Target != left.Position)) return false;
        if (fire && (reserved == 0 || left.FireArrow && right.FireArrow))
        {
            if (draw)
            {
                left.Aim(attacker.Index, right.Position, true);
                right.Aim(attacker.Index, left.Position, true);
                return true;
            }
            left.Fire(right.Position, attack, true);
            right.Fire(left.Position, defense, true);
            if (!TimedSalvos) right.Home.ReceiveFireArrow(RandomInt());
            return true;
        }
        // Both knights occupy one tile. Record their visible sides before the
        // fight changes state, including the lateral shift of an open duel.
        int side = Render.DuelPose.AttackerRight(attacker) ? Render.DuelPose.Stance : -Render.DuelPose.Stance;
        int centre = attacker.SerfState == Serf.State.KnightAttackingFree ? Render.RoadCurve.RecordedCentre(this, attacker.Position) : 0;
        if (draw)
        {
            left?.Aim(attacker.Index, attacker.Position, false, centre - side);
            right?.Aim(attacker.Index, defender.Position, false, centre + side);
        }
        else
        {
            if (left != null && (reserved == 0 || left.Target == attacker.Position))
                attack = left.Fire(attacker.Position, attack, impactX: centre - side);
            if (right != null && (reserved == 0 || right.Target == defender.Position))
                defense = right.Fire(defender.Position, defense, impactX: centre + side);
        }
        return true;
    }

    Bowman Supporter(Serf knight, Building preferred = null, bool fieldFirst = false, uint reserved = 0, uint lateDuel = 0)
    {
        int score = -1;
        Bowman best = null;
        foreach (var post in Buildings)
        {
            if (post.ArcherCount == 0 || post.IsBurning || !AreAllies(post.Player, knight.Player)) continue;
            foreach (var bow in post.Archers)
            {
                if (lateDuel != 0)
                {
                    if (bow.Drawing && bow.DrawingFor == lateDuel) return null;
                    if (bow.InField) continue;
                }
                int priority = bow.Rank + (fieldFirst && bow.InField || preferred == post && !bow.InField ? 3 : 0);
                if (priority <= score || !bow.CanShoot(knight.Position, reserved)) continue;
                score = priority;
                best = bow;
            }
        }
        return best;
    }
}

internal sealed partial class Bowman
{
    readonly Building home;
    internal Building Home => home;
    internal bool FireArrow { get; private set; }
    readonly Game game;
    Map Map => game.Map;
    internal uint Position { get; private set; }
    internal uint Previous { get; private set; }
    internal uint Target { get; private set; }
    // Visual only, excluded from the simulation checksum.
    internal int ImpactX { get; private set; }
    internal uint Origin { get; private set; }
    uint moved, fired, leader, experience;
    internal int Ammo { get; private set; } = 6;
    internal int ReloadSeconds { get; private set; }
    internal int Rank => Kit.Rank(game);
    internal int ShotAge => experience == 0 && SalvoPair == 0 ? int.MaxValue : (int)Math.Min(int.MaxValue, game.SimulationTicks - fired);
    // Three draws cost one bundle at release. A first hit supports a duel,
    // while fire exchanges and attacks on marching knights need all three.
    internal const int ReleaseTick = 12, SecondDraw = 125, ThirdDraw = 2 * SecondDraw, ShotEnd = 70;
    internal const int SalvoEnd = ThirdDraw + ShotEnd;
    internal uint DrawingFor, DrawStart;
    internal bool Drawing => DrawingFor != 0 && game.SimulationTicks - DrawStart < Global.TICKS_PER_SEC;
    internal void Aim(uint duel, uint target, bool fire, int impactX = 0)
    {
        DrawingFor = duel;
        DrawStart = game.SimulationTicks;
        Origin = Position;
        Target = target;
        FireArrow = fire;
        ImpactX = impactX;
    }
    internal int VisualShotAge
    {
        get
        {
            if (Drawing) return (int)Math.Min(ReleaseTick - 1, game.SimulationTicks - DrawStart);
            if (SalvoPair == CancelledSalvo) return int.MaxValue;
            int age = ShotAge;
            if (DuelVolley) return game.GetSerf((uint)SalvoPair)?.DuelShotAge(age) ?? int.MaxValue;
            if (age < SecondDraw || age > SalvoEnd) return age;
            int offset = age >= ThirdDraw ? ThirdDraw : SecondDraw;
            if (age > offset + ShotEnd) return age;
            if (ImpactX == MerchantMark) return age;
            // Do not fire again at a gallery lost to the first fire arrow.
            if (FireArrow && Origin != home.Position && game.GetBuildingAtPosition(Target) is not { BowCapacity: > 0 })
                return age;
            return age - offset;
        }
    }

    // Find the first tick at which a knight on the same edge has completed
    // the stride. This inverts Serf.SnowWalkTicks, including its initial phase.
    internal static int StrideDuration(int grade, int snow, uint start)
    {
        int ticks = Serf.WalkingDuration(grade);
        if (snow == 0) return ticks;
        int speed = Serf.SnowSpeed(snow);
        int phase = (int)(start % Serf.SnowPeriod) * (Serf.SnowPeriod - speed) % Serf.SnowPeriod;
        return ((ticks - 1) * Serf.SnowPeriod + phase) / speed + 1;
    }

    int KnightTicks
    {
        get
        {
            if (!game.BowRulesV24) return Global.TICKS_PER_SEC;
            int grade = (int)Map.GetHeight(Position) - (int)Map.GetHeight(Previous);
            if (!game.ArcherPaceRules)
                return (Serf.WalkingDuration(grade) + Global.TICKS_PER_SEC / 2) / Global.TICKS_PER_SEC * Global.TICKS_PER_SEC;
            for (var dir = Direction.Right; dir <= Direction.Up; ++dir)
                if (Map.Move(Previous, dir) == Position)
                    return StrideDuration(grade, Map.SnowCover(Previous, dir), moved);
            return Serf.WalkingDuration(grade);
        }
    }
    // Hundredths of a knight tick. Carry the fraction and any whole ticks
    // left in this update into the next stride, but never bank time at rest.
    const int Pace = 107;
    internal byte StrideCredit;
    bool QuickMarch => game.RulesV49 && game.ArcherPaceRules && game.BowRulesV24;
    int ArrivalTicks(int knightTicks) => (100 * knightTicks - StrideCredit + Pace - 1) / Pace;
    internal int StepTicks => QuickMarch ? ArrivalTicks(KnightTicks) : KnightTicks;
    internal bool JustArrived(int elapsed) => Previous != Position &&
        unchecked(game.SimulationTicks - moved - (uint)StepTicks) < elapsed;
    internal float Progress => Previous == Position ? 1f : Math.Min(1f, QuickMarch
        ? ((game.SimulationTicks - moved) * (float)Pace + StrideCredit) / (100 * KnightTicks)
        : (game.SimulationTicks - moved) / (float)StepTicks);
    internal bool Returning => Away && leader == 0;
    // The map position is the *destination* of a stride. Until both boots
    // reach the door the returner is still outside the garrison.
    internal bool AtHome => Position == home.Position && (!game.BowRulesV24 || Progress >= 1);
    internal bool Away => leader != 0 || !AtHome;
    // A marching order reserves the escort immediately. Until the first
    // step the archer still occupies the gallery and can defend the gate.
    internal bool InField => game.BowRulesV22 ? Position != home.Position : Away;

    internal Bowman(Game game, Building home)
    {
        this.game = game;
        this.home = home;
        Position = Previous = home.Position;
    }

    internal bool ReadyToFollow => Boat == 0 && home.BowGuardEnabled && home.BowCapacity > 0 && !Away && Ammo > 0 &&
        ReloadSeconds == 0;

    internal bool Follow(Serf knight)
    {
        if (!ReadyToFollow) return false;
        leader = knight.Index;
        return true;
    }

    internal void Recall() => leader = 0;

    internal bool CanShoot(uint target, uint reserved = 0, bool wandering = false)
    {
        if (game.RulesV26 && (Progress < 1 || (Drawing ? DrawingFor : 0) != reserved ||
            reserved != 0 && (Origin != Position || game.SimulationTicks - DrawStart < ReleaseTick))) return false;
        if (Aboard || DuelVolley || Returning && !wandering || !home.BowGuardEnabled || home.BowCapacity == 0 || Ammo == 0 || ReloadSeconds != 0 || ShotAge < 15 * Global.TICKS_PER_SEC) return false;
        return (!InField || leader != 0 || wandering) && WithinRange(target);
    }

    bool WithinRange(uint target)
    {
        int distance = Map.Distance(Position, target);
        if (InField && (distance < 2 || distance > 3)) return false;
        if (!InField && (distance < 1 || distance > home.BowRange)) return false;
        return ClearShot(target);
    }

    internal bool ClearShot(uint target)
    {
        int distance = Map.Distance(Position, target);
        int x = Map.DistanceX(Position, target), y = Map.DistanceY(Position, target);
        int height = (int)Map.GetHeight(Position) + (InField ? 1 : 3);
        for (int i = 1; i < distance; i++)
        {
            int Offset(int d) => Math.Sign(d) * ((Math.Abs(d) * i + distance / 2) / distance);
            uint p = Map.PositionAdd(Position, Offset(x), Offset(y));
            if (Map.MapSpaceFromObject[(int)Map.GetObject(p)] > Map.Space.Semipassable ||
                Map.GetHeight(p) > Math.Max(height, (int)Map.GetHeight(target) + 1)) return false;
        }
        return true;
    }

    internal static uint SupportedWeight(uint weight, int bonus) =>
        (uint)((ulong)weight * (uint)(100 + bonus) / 100);

    internal uint Fire(uint target, uint weight, bool fireArrow = false, int impactX = 0)
    {
        uint result = SupportedWeight(weight, SupportPercent);
        AIStates.AIMatchStats.Count(game, home.Player, p => p.Salvos++);
        if (fireArrow) AIStates.AIMatchStats.Count(game, home.Player, p => p.FireArrows++);
        FireArrow = fireArrow;
        Origin = Position;
        Target = target;
        ImpactX = impactX;
        fired = Drawing ? DrawStart : game.SimulationTicks;
        SalvoPair = AimsAtGallery || DrawingAtMarcher || AimsAtEngine ? DrawingFor : game.TimedSalvos && Drawing && !AimsAtMerchant &&
            game.GetSerf(DrawingFor) is { } duel ? duel.DuelPair : 0;
        DrawingFor = 0;
        if (!PendingSalvo) experience++;
        // The sixth volley still has two arrows on the string. Finish it
        // before returning, but honour an explicit recall in the meantime.
        if (--Ammo == 0 && !InFireExchange && !InEngineVolley) Recall();
        return result;
    }

    // One ordinary salvo per side. The panel reads this same percentage, including in older matches.
    internal int SupportPercent => game.BowSupportPercent(Rank);

    internal void Reload()
    {
        if (Ammo == 6 || Away || InFireExchange || InEngineVolley) return;
        if (ReloadSeconds == 0)
        {
            if (!home.TakeArrowBundle()) return;
            ReloadSeconds = 30;
        }
        else if (--ReloadSeconds == 0) Ammo = 6;
    }

    void Move(uint next, bool justArrived)
    {
        if (QuickMarch && justArrived)
        {
            int ticks = KnightTicks;
            int duration = ArrivalTicks(ticks);
            moved += (uint)duration;
            StrideCredit = (byte)(duration * Pace + StrideCredit - ticks * 100);
        }
        else
        {
            moved = game.BowRulesV24 && !game.ArcherPaceRules ? game.GameTime * Global.TICKS_PER_SEC : game.SimulationTicks;
            StrideCredit = 0;
        }
        Previous = Position;
        Position = next;
    }

    // A bowman has his own position, never claims a road or a flag's transport slot.
    // Use the same dry edges as patrols, including on wrapped coasts.
    uint FirstStep(uint goal, int stop)
    {
        if (Map.Distance(Position, goal) <= stop) return Position;
        if (leader == 0 && game.GetSerfAtPosition(goal) is { IsKnight: true } enemy &&
            !game.AreAllies(home.Player, enemy.Player)) return Position;
        var seen = new HashSet<uint> { Position };
        var queue = new Queue<(uint pos, uint first)>();
        queue.Enqueue((Position, Position));
        int best = Map.Distance(Position, goal);
        uint step = Position;
        // Typical pursuit takes one ring. For a return trip around a lake,
        // keep searching until the first step of the shortest route is known.
        while (queue.TryDequeue(out var node) && seen.Count < (leader == 0 ? 4096 : 512))
        {
            foreach (var d in DirectionCycleCW.CreateDefault())
            {
                uint next = Map.Move(node.pos, d);
                if (seen.Contains(next)) continue;
                if ((!Serf.CanPatrolStand(Map, next) || Map.RoadSegmentInWater(node.pos, d)) &&
                    (!game.RulesV58 || !Map.BridgeEdges.TryGetValue((node.pos, d), out var bridge) ||
                     bridge.Owner != home.Player || !bridge.Finished ||
                     leader != 0 && game.GetSerf(leader)?.SiegeTask == null)) continue;
                if (game.GetSerfAtPosition(next) is { IsKnight: true } other &&
                    !game.AreAllies(home.Player, other.Player)) continue;
                seen.Add(next);
                uint first = node.pos == Position ? next : node.first;
                int distance = Map.Distance(next, goal);
                if (distance <= stop) return first;
                if (distance < best) { best = distance; step = first; }
                queue.Enqueue((next, first));
            }
        }
        return step;
    }

    // Position already holds the next tile at the beginning of each step.
    // The enemy must reach the archer, not the tile he is walking towards.
    internal uint ExposedAt => game.ArcherPaceRules && Progress < .5f ? Previous : Position;
    internal bool HasCover => NearbyKnights(ExposedAt).guards > 0;

    (int enemies, int guards) NearbyKnights(uint tile)
    {
        int enemies = 0, guards = 0;
        void Count(uint position)
        {
            var unit = game.GetSerfAtPosition(position);
            if (unit is not { IsKnight: true }) return;
            if (game.AreAllies(unit.Player, home.Player)) guards++;
            else if (unit.SerfState == Serf.State.KnightFreeWalking) enemies++;
        }
        Count(tile);
        foreach (var d in DirectionCycleCW.CreateDefault())
            if (!Map.RoadSegmentInWater(tile, d)) Count(Map.Move(tile, d));
        return (enemies, guards);
    }

    bool CanEscort(Serf knight) => knight is { IsKnight: true } && knight.Player == home.Player &&
        (Boat == 0 || Lender is not { Recall: true }) && (Boat != 0 && knight.Boat == Boat && knight.SerfState == Serf.State.Ashore ||
        knight.SerfState is (Serf.State.KnightLeaveForWalkToFight or Serf.State.LeavingBuilding or Serf.State.KnightFreeWalking or
            Serf.State.KnightOccupyEnemyBuilding or Serf.State.KnightEngagingBuilding or
            Serf.State.KnightPrepareAttacking or Serf.State.KnightAttacking or
            Serf.State.KnightAttackingVictory or >= Serf.State.KnightEngageDefendingFree and <= Serf.State.KnightAttackingFreeWait));

    internal bool Leads(uint knight) => leader == knight;

    Serf NextAttacker(Serf fallen)
    {
        // Look only on a casualty, never on recall, an empty quiver or a routine update.
        if (fallen.BowAssaultTarget is not { } target) return null;
        Serf next = null;
        int best = int.MaxValue;
        foreach (var knight in game.Serfs)
        {
            if (knight.AssaultOrder != fallen.AssaultOrder || !CanEscort(knight) ||
                knight.PatrolHome != 0 || knight.BowAssaultTarget != target) continue;
            int distance = Map.Distance(ExposedAt, knight.Position);
            if (distance > best || distance == best && knight.Index >= next.Index) continue;
            best = distance;
            next = knight;
        }
        return next;
    }

    internal bool Advance(bool justArrived = false)
    {
        if (Aboard)
        {
            if (Lender == null) FerryHome();
            return true;
        }
        if (Boat != 0 && leader == 0 && AtHome && !Drawing && !PendingSalvo)
        {
            AdvanceToBoat(justArrived);
            return true;
        }
        if (!Away) return true;
        var escort = leader == 0 ? null : game.GetSerf(leader);
        if (game.RulesV56 && escort is { SerfType: Serf.Type.Dead } && escort.Player == home.Player &&
            Ammo > 0 && NextAttacker(escort) is { } replacement)
        {
            escort = replacement;
            leader = escort.Index;
        }
        if (!CanEscort(escort) && escort?.SiegeTask is not { Engine: not null }) Recall();
        if (escort?.SiegeTask is { Engine: null }) Recall();

        uint gate = Map.MoveDownRight(home.Position);
        uint tile = ExposedAt;
        if (tile == home.Position)
        {
            if (game.TimedSalvos && (Drawing || PendingSalvo)) return true;
            if (leader != 0 && (!game.BowRulesV24 || Progress >= 1 && escort.Position != home.Position) &&
                Map.Distance(escort.Position, gate) >= (game.BowRulesV24 ? 1 : 2)) Move(gate, justArrived);
            return true;
        }

        // Each nearby free knight can cover one attacker. A flank with no guard is lethal.
        var (enemies, guards) = NearbyKnights(tile);
        // A knight two fields ahead blocks a frontal charge, but an attacker
        // approaching the archer from behind is already past the escort.
        if (enemies > guards && leader != 0 && Map.Distance(tile, escort.Position) == 2)
        {
            foreach (var d in DirectionCycleCW.CreateDefault())
            {
                uint middle = Map.Move(tile, d);
                if (Map.Distance(middle, escort.Position) != 1 ||
                    game.GetSerfAtPosition(middle) is not { IsKnight: true, SerfState: Serf.State.KnightFreeWalking } foe ||
                    game.AreAllies(home.Player, foe.Player)) continue;
                if (DirectionCycleCW.CreateDefault().Any(edge => Map.Move(middle, edge) == escort.Position &&
                    !Map.RoadSegmentInWater(middle, edge))) guards++;
                break;
            }
        }
        if (enemies > guards) return false;
        if (enemies > 0) Recall();
        // Keep checking for exposed flanks during the stride. A recall or
        // change of leader direction cannot cut a step short.
        if (game.BowRulesV24 && Progress < 1 || Drawing) return true;
        if (game.RulesV39 && enemies == 0 && (StandsForSalvo ||
            game.TimedSalvos && leader != 0 && EngageGallery(escort) || HelpNearbyDuel() ||
            AimAtEngine(escort) || AimAtMerchant())) return true;
        if (AdvanceToBoat(justArrived)) return true;
        if (leader == 0 && Position == gate)
        {
            Move(home.Position, justArrived);
        }
        else
        {
            uint next = leader == 0 ? FirstStep(gate, 0) : FirstStep(escort.Position, 2);
            if (next != Position) Move(next, justArrived);
        }
        return true;
    }

    internal uint[] State => [Position, Previous, Target, Origin, moved, fired, leader, experience,
        (uint)Ammo, (uint)ReloadSeconds, FireArrow ? 1u : 0u];

    internal void Restore(SaveReaderTextValue v, int impactX = 0, int credit = 0)
    {
        Position = v[0].ReadUInt();
        Previous = v[1].ReadUInt();
        Target = v[2].ReadUInt();
        ImpactX = impactX == MerchantMark ? impactX : Math.Clamp(impactX, -32, 32);
        Origin = v[3].ReadUInt();
        moved = v[4].ReadUInt();
        fired = v[5].ReadUInt();
        leader = v[6].ReadUInt();
        experience = v[7].ReadUInt();
        Ammo = Math.Clamp(v[8].ReadInt(), 0, 6);
        ReloadSeconds = Math.Clamp(v[9].ReadInt(), 0, 30);
        FireArrow = v[10].ReadBool();
        StrideCredit = (byte)Math.Clamp(credit, 0, Pace - 1);
    }
}

internal partial class Building
{
    List<Bowman> archers;
    uint fireCheckAfter, ignition;
    internal int BowBurnSeconds { get; private set; }
    internal bool FireReady => BowCapacity > 0 && Game.GameTime >= fireCheckAfter && ignition == 0;

    internal void ReceiveFireArrow(ushort roll)
    {
        if (!FireReady || ArcherCount == 0) return;
        fireCheckAfter = Game.GameTime + 60;
        // One chance in eight per exchange, independent of rank and number of bows.
        if (roll < 8192) ignition = Game.GameTime + 2;
    }

    void CaptureArchery()
    {
        if (BuildingType == Type.Castle) ReduceBowReserve(lostCastle: true);
        bool intact = BowCapacity > 0 && ignition == 0;
        ClearBowConstruction();
        if (intact) bowSteps = BowWorkSteps;
        RehomeArchersAtSea();
        archers = null;
        bundles = 0;
    }

    int bundles;
    internal int ArrowBundles => bundles;
    // A reduced inland watch stands down trained archers without losing their rank or ammunition.
    internal static bool StaffArchers(int zone, int watch) => zone > 0 || watch >= 2;
    internal bool BowGuardEnabled => BuildingType == Type.Castle
        ? !Game.RulesV56 || Game.GetPlayer(Player).CastleKnightsWanted > 0
        : !Game.AutoBowRulesV20 || StaffArchers(GarrisonZone,(int)Game.GetPlayer(Player).GetKnightOccupation(Interior) >> 4);
    int TrainedArchers => archers?.Count ?? 0;
    internal IReadOnlyList<Bowman> AllArchers => archers == null ? Array.Empty<Bowman>() : archers;
    // Also those who stand down: they remain members of the realm.
    internal void CountArchers(Span<int> ranks)
    {
        if (BuildingType == Type.Castle && !IsBurning && Game.RulesV53)
        {
            Game.GetPlayer(Player).CountReserve(ranks);
            foreach (var s in Game.Serfs)
                if (s.Player == Player && s.BowReinforcement) ranks[s.BowEquipment.Rank(Game)]++;
        }
        if (archers != null)
            foreach (var bow in archers) ranks[bow.Rank]++;
    }
    internal void CountArchersHere(Span<int> ranks)
    {
        if (BuildingType == Type.Castle && !IsBurning && Game.RulesV53)
            Game.GetPlayer(Player).CountReserve(ranks);
        foreach (var bow in AllArchers)
            if (bow.AtHome) ranks[bow.Rank]++;
    }

    // Reserve and watch of a castle or warehouse, without knights on the road.
    internal void CountKnightsHere(Span<int> ranks)
    {
        if (!HasInventory() || Inventory is not { } stock) return;
        foreach (var serf in Game.Serfs)
            if (serf.IsKnight && serf.Player == Player &&
                (serf.SerfState == Serf.State.IdleInStock && serf.IdleInStockInventoryIndex == stock.Index ||
                 serf.SerfState == Serf.State.DefendingCastle && BuildingType == Type.Castle))
                ranks[serf.SerfType - Serf.Type.Knight0]++;
    }

    internal bool CheckArcherSteps => Game.TimedSalvos ? TrainedArchers != 0 : ArcherCount != 0;
    internal int ArcherCount => TrainedArchers == 0 || BowGuardEnabled ? TrainedArchers : archers.Count(a => a.Away);
    internal IReadOnlyList<Bowman> Archers => archers == null || BowGuardEnabled ? AllArchers :
        archers.Exists(a => a.Away) ? archers.Where(a => a.Away).ToArray() : Array.Empty<Bowman>();

    internal bool AddArcher(BowKit kit = default)
    {
        if (!Game.BowRules || IsBurning || TrainedArchers >= BowCapacity) return false;
        (archers ??= new(MaxBowSeats)).Add(kit == default ? new Bowman(Game, this) : new Bowman(Game, this, kit));
        return true;
    }

    internal bool TakeArrowBundle()
    {
        if (bundles == 0) return false;
        bundles--;
        return true;
    }

    internal void EscortAttack(Serf knight, int index)
    {
        if (archers == null || index % 3 != 0) return;
        foreach (var bow in archers)
            if (bow.Follow(knight)) break;
    }

    internal bool TryRecallArchers()
    {
        if (!Game.BowRules || archers == null || !archers.Exists(a => a.Away)) return false;
        foreach (var bow in archers) bow.Recall();
        return true;
    }

    // Between whole seconds only an arriving escort needs a new direction.
    // Leave supply, training, reloading and construction on the seconds clock.
    internal void UpdateArcherArrivals(int elapsed)
    {
        if (archers == null) return;
        ReleasePendingShots();
        for (int i = archers.Count - 1; i >= 0; i--)
            if (archers[i].JustArrived(elapsed))
                AdvanceBowman(i, true);
    }

    void ReleasePendingShots()
    {
        if (!Game.RulesV39) return;
        for (int i = 0; i < archers.Count; ++i)
        {
            var bow = archers[i];
            if (bow.InEngineVolley) bow.AdvanceEngineVolley();
            else if (Game.TimedSalvos && bow.InApproachVolley) bow.AdvanceApproachVolley();
            else if (Game.TimedSalvos && bow.InFireExchange)
            {
                if (!bow.AdvanceFireExchange()) LoseArcher(i--);
            }
            else if (bow.PendingSalvo) bow.AdvanceSalvo();
            else if (bow.AimsAtMerchant) bow.ReleaseAtMerchant();
            else if (bow.InField || Game.RulesV41) bow.ReleaseForDuel();
        }
    }

    void LoseArcher(int i)
    {
        var bow = archers[i];
        AIStates.AIMatchStats.Count(Game, Player, p => p.ArchersLostInField++);
        archers.RemoveAt(i);
        Game.ReportArcherFall(bow);
    }

    void AdvanceBowman(int i, bool justArrived)
    {
        var bow = archers[i];
        bool wasAway = justArrived || bow.Away;
        // Whoever came over the sea and finds no seat joins the reserve of the castle.
        if (Game.RulesV75 && Game.Map.Island && BuildingType == Type.Castle && archers.Count > BowCapacity && ignition == 0 && bow.CanLeaveWatch)
        {
            archers.RemoveAt(i);
            Game.GetPlayer(Player).ReturnGuard(bow.Kit);
            return;
        }
        if (!BowGuardEnabled && !(Game.RulesV75 && bow.Boat != 0))
        {
            if (!wasAway)
            {
                // A zero castle watch releases its guards into the actual reserve.
                // Let an already paid reload finish and preserve the shot cooldown.
                if (BuildingType == Type.Castle && ignition == 0)
                {
                    if (bow.ReloadSeconds > 0) bow.Reload();
                    if (bow.CanLeaveWatch)
                    {
                        archers.RemoveAt(i);
                        Game.GetPlayer(Player).ReturnGuard(bow.Kit);
                    }
                }
                return;
            }
            bow.Recall();
        }
        if (!bow.Advance(justArrived)) LoseArcher(i);
        else if (!bow.Away && (bow.AimAtEngine() || bow.AimAtMerchant())) return;
        else if (BowGuardEnabled && !bow.Away && BowCapacity > 0 && (bow.ReloadSeconds > 0 || bow.Ammo == 0 || wasAway))
            bow.Reload();
    }

    internal void UpdateArchery(int elapsed = 0)
    {
        if (BuildingType == Type.Bowyer)
        {
            AdvanceBowyer();
            return;
        }
        if (ignition != 0 && Game.GameTime >= ignition)
        {
            // An escort order can precede departure. Everyone still on the
            // gallery dies at ignition, including archers waiting at the door.
            archers?.RemoveAll(a => Game.BowFireRulesV16 ? a.AtHome : !a.Away);
            TryRecallArchers();
            ClearBowConstruction();
            bundles = 0;
            ignition = 0;
            AIStates.AIMatchStats.Count(Game, Player, p => p.BurnedAnnexes++);
            BowBurnSeconds = 20;
        }
        else if (BowBurnSeconds > 0) BowBurnSeconds--;
        if (Game.RulesV69 && Game.RulesV53 && BuildingType == Type.Castle && ignition == 0)
            Game.GetPlayer(Player).PracticeCastleArchery(this);
        if (BowProgress >= 0) UpdateBowConstruction();
        if (Game.BowRulesV21 && BowCapacity > 0 && (Game.GameTime + Index) % 4 == 0)
            RequestStoredEquipment();
        if (Game.RulesV53 && BuildingType == Type.Castle)
            Game.GetPlayer(Player).UpdateBowReserve(this);
        if (archers == null) return;
        ReleasePendingShots();
        for (int i = archers.Count - 1; i >= 0; i--)
            AdvanceBowman(i, Game.ArcherPaceRules && archers[i].JustArrived(elapsed));
    }

    void ClearArchery()
    {
        if (BuildingType == Type.Castle) ReduceBowReserve(lostCastle: true);
        ignition = fireCheckAfter = 0;
        BowBurnSeconds = 0;
        ClearBowSupply();
        if (BowProgress >= 0) ClearBowConstruction();
        RehomeArchersAtSea();
        archers = null;
        bundles = 0;
    }

    internal void HashArchers(Action<uint> add)
    {
        add(BowConstructionHash);
        HashBowSupply(add);
        if (bowsOnRoad != 0 || arrowsOnRoad != 0) { add((uint)bowsOnRoad); add((uint)arrowsOnRoad); }
        add(fireCheckAfter);
        add(ignition);
        add((uint)BowBurnSeconds);
        add((uint)bundles);
        add((uint)TrainedArchers);
        if (archers != null)
            foreach (var bow in archers)
            {
                foreach (uint number in bow.State) add(number);
                if (Game.RulesV49) add(bow.StrideCredit);
                if (bow.AwaitingRelief) add(1);
                if (Game.RulesV56 && bow.SalvoPair != 0)
                {
                    add((uint)bow.SalvoPair);
                    add((uint)(bow.SalvoPair >> 32));
                }
                if (bow.Drawing) { add(bow.DrawingFor); add(bow.DrawStart); }
            }
    }

    void WriteArchers(SaveWriterText writer)
    {
        WriteBowSupply(writer);
        if (fireCheckAfter > 0) writer.Value("annex.cooldown").Write(fireCheckAfter);
        if (ignition > 0) writer.Value("annex.ignition").Write(ignition);
        if (BowBurnSeconds > 0) writer.Value("annex.fire").Write(BowBurnSeconds);
        if (TrainedArchers > 0 && BowProgress < 0) writer.Value("annex.shelter").Write(1);
        if (bundles > 0) writer.Value("quivers").Write((uint)bundles);
        for (int i = 0; i < TrainedArchers; i++)
        {
            if (archers[i].AwaitingRelief) writer.Value("archer.relief." + i).Write(1);
            var row = writer.Value("archer." + i);
            foreach (uint value in archers[i].State) row.Write(value);
            if (archers[i].StrideCredit != 0) writer.Value("archer.credit." + i).Write(archers[i].StrideCredit);
            if (archers[i].SalvoPair != 0)
            {
                var salvo = writer.Value("archer.salvo." + i);
                salvo.Write((uint)archers[i].SalvoPair);
                salvo.Write((uint)(archers[i].SalvoPair >> 32));
            }
            if (archers[i].Drawing)
            {
                var aim = writer.Value("archer.draw." + i);
                aim.Write(archers[i].DrawingFor);
                aim.Write(archers[i].DrawStart);
            }
            if ((archers[i].DuelVolley || archers[i].VisualShotAge <= Bowman.SalvoEnd) && archers[i].ImpactX != 0)
                writer.Value("archer.impact." + i).Write(archers[i].ImpactX);
        }
    }

    void ReadArchers(SaveReaderText reader)
    {
        ReadBowSupply(reader);
        if (reader.HasValue("annex.cooldown")) fireCheckAfter = reader.Value("annex.cooldown").ReadUInt();
        if (reader.HasValue("annex.ignition")) ignition = reader.Value("annex.ignition").ReadUInt();
        if (reader.HasValue("annex.fire")) BowBurnSeconds = Math.Clamp(reader.Value("annex.fire").ReadInt(), 0, 20);
        if (reader.HasValue("quivers")) bundles = Math.Clamp(reader.Value("quivers").ReadInt(), 0, BuildingType == Type.Bowyer ? 255 : BuildingType == Type.Castle ? CastleBowSeats : 3);
        for (int i = 0; i < MaxBowmen && reader.HasValue("archer." + i); i++)
        {
            var bow = new Bowman(Game, this);
            bow.AwaitingRelief = Game.RulesV56 && reader.HasValue("archer.relief." + i);
            string impact = "archer.impact." + i;
            string credit = "archer.credit." + i;
            bow.Restore(reader.Value("archer." + i), reader.HasValue(impact) ? reader.Value(impact).ReadInt() : 0,
                reader.HasValue(credit) ? reader.Value(credit).ReadInt() : 0);
            if (Game.RulesV56 && reader.HasValue("archer.salvo." + i))
            {
                var salvo = reader.Value("archer.salvo." + i);
                bow.SalvoPair = salvo[0].ReadUInt() | ((ulong)salvo[1].ReadUInt() << 32);
            }
            if (Game.RulesV26 && reader.HasValue("archer.draw." + i))
            {
                var aim = reader.Value("archer.draw." + i);
                bow.DrawingFor = aim[0].ReadUInt();
                bow.DrawStart = aim[1].ReadUInt();
            }
            (archers ??= new(MaxBowSeats)).Add(bow);
        }
    }
}
