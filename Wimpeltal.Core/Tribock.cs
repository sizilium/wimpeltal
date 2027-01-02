using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace Wimpeltal;

internal enum SiegePhase : byte { Building, Idle, Moving, Deploying, Ready, Winding, Releasing, Packing, Burning }

internal sealed class SiegeShot
{
    public uint Index, Engine, Owner, Origin, Target, Victim, Enemy;
    public int Age, Duration;
    public bool Hit, Machine;
    public Building.Type Kind;
    // A ship, and where the stone comes down in its units.
    public uint Prey;
    public int AimX, AimY;
}

internal sealed partial class Tribock
{
    readonly Game game;
    const uint None = Global.INVALID_MAPPOS;
    public const int Capacity = 6;
    public uint Index, Owner, Position, To = None, Target = None, FinishedAt;
    public int Direction, Stones, GuardTarget = 2;
    public SiegePhase Phase;
    public bool Built => Phase != SiegePhase.Building;
    public bool Burning => Phase == SiegePhase.Burning;
    public bool HasWorker => Works?.Working == true;
    // The builder has used up what was delivered and waits for the next load.
    internal bool AwaitingGoods => Works is { Missing: > 0 } yard && yard.Work >= yard.Limit(game);
    internal const int YardBoards = 6, YardSteel = 2, YardGoods = YardBoards + YardSteel;
    internal SiegeWork Works;
    internal uint Destination = None, LoadFlag = None, Victim, Enemy;
    internal bool Machine, StopRequested;
    internal int Elapsed, TravelTicks;
    internal List<uint> Route = new();
    internal int RouteStep;
    // Stationary turns extend the step instead of stealing time from the drive.
    float StepClock => Phase == SiegePhase.Moving && TravelTicks > 0 ? Math.Clamp((float)Elapsed / TravelTicks, 0, 1) : 0;
    internal int TurnSteps, WheelSteps, WheelTurns, BrakeStart = -1;
    // Angle reference only. A spent shot never becomes a new order.
    internal uint LastAim = None;
    const float Curve = .42f;
    bool Rolling => WheelSteps > 0 && Math.Abs(TurnSteps) < 3;
    int TurnUnits => TurnSteps == 0 || Rolling ? 0 : 1 + Math.Abs(TurnSteps);
    const int ExtraTurnTicks = 60;
    int TurnTicks => Math.Min(TravelTicks * 3 / 4, (100 + ExtraTurnTicks) * TurnUnits * (game.RulesV76 ? 5 : 6) / 6);
    float TurnPhase => TurnTicks == 0 ? 1 : Math.Clamp((float)Elapsed / TurnTicks, 0, 1);
    float TurnFraction => TurnPhase * TurnPhase * (3 - 2 * TurnPhase);
    float Braking
    {
        get
        {
            if (!StopRequested || To==None || !CanStand(To)) return 0;
            if (BrakeStart<0) return 1;
            float u=Math.Clamp((float)(Elapsed-BrakeStart)/Math.Max(1,Math.Min(146,TravelTicks-BrakeStart)),0,1);
            return u*u*(3-2*u);
        }
    }
    Vector2 Travel(uint from, uint to, bool flat)
    {
        var map = game.Map;
        int j = map.DistanceY(from, to);
        int rise = flat ? 0 : (int)map.GetHeight(from) - (int)map.GetHeight(to);
        return new(32 * map.DistanceX(from, to) - 16 * j, 20 * j + 4 * rise);
    }
    // Drawing only. A wagon set alight between two tiles burns where it stands.
    (Vector2 Offset, Vector2 Flat, float Bearing, float Wheel)? wreck;
    internal (SiegePhase Phase, float Progress, float Rolled, uint Target)? Fallen;
    // A rolling corner uses one quadratic curve, half on each side of
    // the tile boundary. The old and new steps have the same tangent there.
    public (Vector2 Offset,float Bearing,float Steering,float WheelAngle) DrivePose(bool flat = false)
    {
        const float sector = MathF.PI / 3;
        if (Burning && wreck is { } rest) return (flat ? rest.Flat : rest.Offset, rest.Bearing, 0, rest.Wheel);
        var map=game.Map;
        Vector2 Delta(uint from,uint to) => Travel(from, to, flat);
        // Undo the renderer's 5:8 ground projection before measuring a heading.
        // Both halves of a rounded corner use the tangent of the same curve.
        static float Heading(Vector2 v) => MathF.Atan2(v.Y, .625f*v.X);
        static float Arc(float a) => MathF.Atan2(MathF.Sin(a), MathF.Cos(a));
        var previous=map.Move(Position,(Wimpeltal.Direction)((Direction-TurnSteps+9)%6));
        var incoming=Delta(previous,Position);
        if(Phase!=SiegePhase.Moving || To==None)
            return (default,Heading(incoming),0,WheelTurns*sector+Arc(Heading(incoming)-Direction*sector));
        float t=Progress;
        float steer=Math.Sign(TurnSteps)*1.66f*TurnPhase*(1-TurnPhase);
        var forward=Delta(Position,To);
        float heading=Heading(forward);
        float turn=Arc(Heading(incoming)-heading);
        // At a U-turn both signs are equally short. Keep the steering side.
        if(TurnSteps==-3 && turn<0)turn+=2*MathF.PI;
        float angle=turn*(1-TurnFraction);
        var offset=t*forward;
        void Bend(Vector2 change,int steps,float u,bool leaving)
        {
            float a=leaving?u:1-u;
            offset+=change*(Curve*a*a);
            angle=Arc(Heading(forward+change*(leaving?u:u-1))-heading);
            steer=Math.Sign(steps)*MathF.Min(.51f,.34f*Math.Abs(steps))*4*u*(1-u);
        }
        if(t<Curve && Rolling)
            Bend(forward-incoming,TurnSteps,.5f+.5f*t/Curve,false);
        else if(t>1-Curve && RouteStep<Route.Count)
        {
            uint next=Route[RouteStep];
            for(int d=0;d<6;d++)
                if(map.Move(To,(Wimpeltal.Direction)d)==next)
                {
                    int bend=(d-Direction+9)%6-3;
                    if(bend!=-3) Bend(Delta(To,next)-forward,bend,.5f*(t-1+Curve)/Curve,true);
                    if(StopRequested)
                    {
                        float brake=Braking;
                        offset=Vector2.Lerp(offset,t*forward,brake);
                        angle*=1-brake;
                        steer*=1-brake;
                    }
                    break;
                }
        }
        float facing=heading+angle;
        float wheel=(WheelTurns+TurnSteps)*sector+Arc(heading-Direction*sector)+angle;
        return (offset,facing,steer,wheel);
    }
    public float Progress
    {
        get
        {
            if (Phase != SiegePhase.Moving || Elapsed <= TurnTicks) return 0;
            float t = Math.Clamp((float)(Elapsed - TurnTicks) / (TravelTicks - TurnTicks), 0, 1);
            // Local ramps leave the middle of the step unaffected by Stop.
            const float ramp = .18f;
            static float Roll(float u) => u * (u / ramp) * (2 - u / ramp);
            if (t < ramp && !Rolling) return Roll(t);
            if (t > 1 - ramp && (RouteStep >= Route.Count || StopRequested))
                return t+(1-Roll(1-t)-t)*(RouteStep >= Route.Count ? 1 : Braking);
            return t;
        }
    }
    public float PhaseProgress => Phase == SiegePhase.Building ? (Works?.Work ?? 0) / 100f :
        Math.Clamp((float)Elapsed / Math.Max(1, PhaseLength), 0, 1);
    int PhaseLength => Phase switch
    {
        SiegePhase.Deploying => 2250, SiegePhase.Winding => 2700, SiegePhase.Releasing => 84,
        SiegePhase.Packing => 950, SiegePhase.Burning => 600, SiegePhase.Moving => TravelTicks, _ => 1
    };
    public Tribock(Game game, uint index, uint owner, uint position)
    {
        this.game = game;
        Index = index;
        Owner = owner;
        Position = position;
    }

    public void Ignite(uint attacker)
    {
        if (Burning) return;
        bool arrived = StepClock >= .5f && To != None;
        Fallen = (Phase, PhaseProgress, Progress, Target);
        if (Phase == SiegePhase.Moving && To != None)
        {
            var pose = DrivePose();
            var ground = DrivePose(flat: true);
            wreck = (pose.Offset - (arrived ? Travel(Position, To, false) : default),
                ground.Offset - (arrived ? Travel(Position, To, true) : default), pose.Bearing, pose.WheelAngle);
        }
        if (arrived) Position = To;
        TurnSteps = 0;
        if (Works != null) Works.Close(game, false);
        Works = null;
        CancelLoading();
        To = Destination = Target = None;
        TreeQueue.Clear();
        Enter(SiegePhase.Burning);
        foreach (var player in game.Players) player.EndSiegeAlert(Index);
        ReleaseWatch();
    }

    void Enter(SiegePhase phase)
    {
        Phase = phase;
        Elapsed = 0;
    }

    internal bool CanStand(uint tile, bool ignoreWagons = false) =>
        game.WagonGround(tile, this, ignoreWagons: ignoreWagons) && game.Map.Paths(tile) == 0 &&
        !game.Map.HasFlag(tile);
    const int Pace = 3, DesertCost = 5;
    internal static readonly int MaxTravelTicks = Pace * DesertCost * Serf.WalkingDuration(3) + 4 * ExtraTurnTicks;

    // Match the terrain of the actual edge, not the decoration on the shore.
    // The planner and the moving wagon both pay for the same slope and sand.
    internal int StepTicks(uint from, uint to, Direction direction) => StepTicks(game.Map, from, to, direction);
    internal static int StepTicks(Map map, uint from, uint to, Direction direction)
    {
        var (a, b) = map.EdgeTerrain(from, direction);
        int scale = Map.IsSand(a) || Map.IsSand(b) ? DesertCost : 1;
        return Pace * scale * Serf.WalkingDuration((int)map.GetHeight(to) - (int)map.GetHeight(from));
    }

    // siege-ui.js draws and names these in the same order.
    internal enum BarrierKind { Tree, Rock, House, Flag, Mountain, Water, Slope, Bridge, Plant, Road, Wagon, Goods }

    // One step over enemy land weighs as much as three at home. The choice of
    // targets by the AI has its own risk and stays as it is.
    const int EnemyLand = 2 * Pace * Serf.FlatStepTicks;
    int Danger(uint tile) => game.RulesV70 && game.Map.HasOwner(tile) && !game.AreAllies(Owner, game.Map.GetOwner(tile)) &&
        !game.GetPlayer(Owner).IsAI ? EnemyLand : 0;

    internal List<uint> Path(uint end)
    {
        if (CuttingTrees || end >= game.Map.TileCount || !CanStand(end)) return null;
        if (Phase == SiegePhase.Moving && To != None)
        {
            // Finish only the reserved edge. Do not reset wheel rotation, position
            // or the crew's movement when the player gives a new destination.
            var rest = SearchRoute(end, 0, null, int.MaxValue, To);
            rest?.Insert(0, To);
            return rest;
        }
        return end == Position ? null : SearchRoute(end, 0, null, int.MaxValue, Position);
    }

    // The player's own choice of route: a trip around half the valley is refused
    // like an unreachable place. The direct way and everything on it that has
    // to go are shown instead: trees can be felled by the knights at once.
    // Only a suggestion for the map, StartRoute still accepts any route.
    internal List<uint> SensibleRoute(uint end, List<(uint Tile, BarrierKind Kind)> barriers = null, List<uint> direct = null)
    {
        const int flat = Pace * Serf.FlatStepTicks;
        uint start = RouteStart;
        if (CuttingTrees || end >= game.Map.TileCount || end == start) return Path(end);
        var path = Path(end);
        int cost = path == null ? int.MaxValue : RouteTicks(start, path);
        if (cost <= flat * (game.Map.Distance(start, end) * 3 / 2 + 6)) return path;
        if (path == null && barriers == null) return null;
        var found = new List<(uint, BarrierKind)>();
        var way = ThroughBarriers(start, end, found);
        if (path != null && (found.Count == 0 || cost <= 2 * RouteTicks(start, way) + 8 * flat)) return path;
        barriers?.AddRange(found);
        direct?.AddRange(way);
        return null;
    }

    int RouteTicks(uint start, List<uint> path)
    {
        int ticks = 0;
        foreach (uint tile in path)
        {
            for (int d = 0; d < 6 && tile != start; d++)
                if (game.Map.Move(start, (Wimpeltal.Direction)d) == tile)
                {
                    ticks += StepTicks(start, tile, (Wimpeltal.Direction)d) + Danger(tile);
                    break;
                }
            start = tile;
        }
        return ticks;
    }

    // What stops the wagon on this step, and how many flat steps of detour it is worth.
    // A tree is quickly felled, a flag, rock or house can go too, a mountain never.
    (uint Tile, BarrierKind Kind, int Steps) Barrier(uint from, uint to, Direction direction)
    {
        if (game.WagonStep(from, to, direction, this)) return (None, default, 0);
        var map = game.Map;
        var obj = map.GetObject(to);
        bool Open(uint tile) => !map.BridgeDecks.ContainsKey(tile) &&
            map.TypesWithin(tile, Map.Terrain.Grass0, Map.Terrain.Desert2);
        if (!Open(to))
            return (to, map.BridgeDecks.ContainsKey(to) ? BarrierKind.Bridge :
                map.TypesWithin(to, Map.Terrain.Grass0, Map.Terrain.Snow1) ? BarrierKind.Mountain : BarrierKind.Water,
                Open(from) ? 20 : 3);
        if (map.BridgeEdges.ContainsKey((from, direction))) return (to, BarrierKind.Bridge, 20);
        if (map.RoadSegmentInWater(from, direction)) return (to, BarrierKind.Water, 20);
        if (Math.Abs((int)map.GetHeight(to) - (int)map.GetHeight(from)) > 3) return (to, BarrierKind.Slope, 20);
        uint wall = game.WagonWall(to, from);
        if (wall != None) return (wall, BarrierKind.House, 16);
        if (game.OccupiedByTribock(to, this)) return (to, BarrierKind.Wagon, 14);
        return obj switch
        {
            >= Map.Object.Tree0 and <= Map.Object.Pine7 => (to, BarrierKind.Tree, 1),
            // The goods are soon carried on, so this is hardly worth a detour.
            Map.Object.Flag => game.RulesV71 ? (to, BarrierKind.Goods, 2) : (to, BarrierKind.Flag, 14),
            >= Map.Object.LargeRock and <= Map.Object.Sandstone1 or Map.Object.Stone or Map.Object.Sandstone3
                => (to, BarrierKind.Rock, 14),
            >= Map.Object.Palm0 and <= Map.Object.Palm3 or >= Map.Object.FelledPine0 and <= Map.Object.NewTree or
                Map.Object.DeadTree or Map.Object.Stub => (to, BarrierKind.Tree, 14),
            _ => (to, BarrierKind.Plant, 14)
        };
    }

    // The way the player had in mind, straight through whatever is in between.
    List<uint> ThroughBarriers(uint start, uint end, List<(uint, BarrierKind)> found)
    {
        const int flat = Pace * Serf.FlatStepTicks;
        var map = game.Map;
        var open = new PriorityQueue<(uint tile, int cost),(int,uint)>();
        var back = new Dictionary<uint,(uint from, int cost)> { [start] = (start,0) };
        open.Enqueue((start,0),(0,start));
        while (open.TryDequeue(out var step, out _) && step.tile != end)
        {
            if (step.cost != back[step.tile].cost) continue;
            for (int d = 0; d < 6; d++)
            {
                var direction = (Wimpeltal.Direction)d;
                uint next = map.Move(step.tile, direction);
                int cost = step.cost + StepTicks(step.tile, next, direction) + Danger(next) + flat * Barrier(step.tile, next, direction).Steps;
                if (back.TryGetValue(next, out var earlier) && earlier.cost <= cost) continue;
                back[next] = (step.tile, cost);
                open.Enqueue((next, cost), (cost + flat * map.Distance(next, end), next));
            }
        }
        var path = new List<uint>();
        for (uint at = end; at != start; at = back[at].from) path.Add(at);
        path.Reverse();
        Obstacles(start, path, found);
        return path;
    }

    // Everything in the way at this moment, and how many steps are free before it.
    // The map asks again while it shows the way: a felled tree opens the next part.
    internal int Obstacles(uint start, List<uint> path, List<(uint Tile, BarrierKind Kind)> found)
    {
        var map = game.Map;
        int free = path.Count;
        uint previous = start;
        for (int i = 0; i < path.Count; i++)
        {
            uint tile = path[i];
            for (int d = 0; d < 6; d++)
            {
                if (map.Move(previous, (Wimpeltal.Direction)d) != tile) continue;
                var block = Barrier(previous, tile, (Wimpeltal.Direction)d);
                if (block.Tile == None) break;
                free = Math.Min(free, i);
                if (!found.Contains((block.Tile, block.Kind))) found.Add((block.Tile, block.Kind));
                break;
            }
            previous = tile;
        }
        // A road or flag is fine to cross but not to park on.
        if (path.Count != 0 && (map.Paths(path[^1]) != 0 || map.HasFlag(path[^1])) && !found.Exists(b => b.Tile == path[^1]))
        {
            found.Add((path[^1], map.HasFlag(path[^1]) ? BarrierKind.Flag : BarrierKind.Road));
            free = Math.Min(free, path.Count - 1);
        }
        return free;
    }

    internal uint RouteStart => Phase == SiegePhase.Moving && To != None ? To : Position;

    // Rule 71: nobody steps under a passing wagon. It holds the tile ahead and
    // the one it is leaving until the cart has cleared it. A wagon that stands
    // still on a road lets people past as before.
    bool Passing => Phase == SiegePhase.Moving && !Fighting && !Leaderless;
    internal bool RollsOver(uint tile) => Passing &&
        (tile == To || tile == Position && Elapsed * 10 < TravelTicks * 7);

    // No new goods on a flag the wagon reaches within its next two steps.
    internal bool Nears(uint tile)
    {
        if (!Passing) return false;
        for (int i = RouteStep; i < Route.Count && i < RouteStep + 2; i++)
            if (Route[i] == tile) return true;
        return false;
    }

    // Search all reachable firing positions together. A bounded search keeps
    // an inaccessible island from triggering a complete map scan every turn.
    internal List<uint> FiringRoute(uint target, Func<uint, int> risk, uint futureFlag = None) =>
        SearchRoute(target, 12, at => CanFireFrom(at, target) ? risk(at) : -1, 2048, futureFlag: futureFlag);

    // A single outward search picks the quickest reachable loading place,
    // even if a nearer flag is cut off by water or rocks.
    internal bool SeekSupply(HashSet<uint> places)
    {
        if (places.Count == 0 || Fighting || Phase is not (SiegePhase.Idle or SiegePhase.Ready)) return false;
        var path = SearchRoute(Position, int.MaxValue, at => places.Contains(at) ? 0 : -1, 2048);
        return path != null && FollowRoute(path);
    }

    List<uint> SearchRoute(uint end, int radius, Func<uint, int> risk, int budget, uint start = None, uint futureFlag = None) =>
        SearchRoute(end, radius, risk, budget, start, futureFlag, false, out _);

    List<uint> SearchRoute(uint end, int radius, Func<uint, int> risk, int budget, uint start, uint futureFlag,
        bool ignoreWagons, out int score)
    {
        if (start == None) start = Position;
        var map = game.Map;
        var ways = WagonGroundCache.For(map);
        using var unchanged = ways.Keep();
        var open = ways.Start(start);
        open.Enqueue((start,0), start);
        uint best = None;
        score = int.MaxValue;
        while (budget-- > 0 && open.TryDequeue(out var step,out var estimate))
        {
            uint cur = step.Tile;
            if (step.Cost != ways.Cost(cur)) continue;
            if ((int)(estimate >> 32) >= score) break;
            if (risk == null && cur == end) { best = cur; score = step.Cost; break; }
            if (risk != null && cur != start && map.Distance(cur,end) <= radius && CanStand(cur, ignoreWagons) && cur != futureFlag)
            {
                int penalty = risk(cur);
                if (penalty >= 0 && step.Cost + penalty < score)
                {
                    best = cur;
                    score = step.Cost + penalty;
                }
            }
            for (int d=0;d<6;d++)
            {
                var direction = (Wimpeltal.Direction)d;
                int ticks = ways.Ticks(game, cur, direction);
                if (ticks == 0) continue;
                uint next = map.Move(cur, direction);
                // Without regard for other wagons this is a future tree, which always blocks.
                if (next == futureFlag && (ignoreWagons || !game.RulesV71)) continue;
                bool seen = ways.Reached(next, out int earlier);
                if (seen && earlier <= step.Cost + Pace * Serf.FlatStepTicks) continue;
                if (!ignoreWagons && !game.WagonFree(next, this, ways)) continue;
                int cost = step.Cost + ticks + (risk == null ? Danger(next) : 0);
                if (seen && earlier <= cost) continue;
                ways.Reach(next, cur, cost);
                int remaining = Math.Max(0, map.Distance(next,end) - radius);
                open.Enqueue((next,cost), (ulong)(uint)(cost + Pace * Serf.FlatStepTicks * remaining) << 32 | next);
            }
        }
        // An unfinished search cannot prove that a pass has no short bypass.
        if (ignoreWagons && budget < 0 && open.TryPeek(out _, out var pending)) score = Math.Min(score, (int)(pending >> 32));
        if (best == None) return null;
        var path = new List<uint>();
        for (; best != start; best = ways.Before(best)) path.Add(best);
        path.Reverse();
        return path;
    }

    internal bool StartRoute(uint end)
    {
        if (Fighting || WaitingToFire || Phase is not (SiegePhase.Idle or SiegePhase.Ready or SiegePhase.Moving) ||
            Path(end) is not { } path) return false;
        if (Phase != SiegePhase.Moving) return FollowRoute(path);
        if (end == To) return Stop();
        Destination = end;
        Route = path;
        RouteStep = 1;
        StopRequested = false;
        BrakeStart = -1;
        return true;
    }

    bool FollowRoute(List<uint> path)
    {
        if (CuttingTrees) return false;
        Destination = path[^1];
        CancelLoading();
        Route = path;
        RouteStep = 0;
        WheelSteps = WheelTurns = 0;
        if (Phase == SiegePhase.Ready) Enter(SiegePhase.Packing);
        else Step();
        return true;
    }

    void Step()
    {
        if (Phase == SiegePhase.Packing)
            foreach (var player in game.Players) player.EndSiegeAlert(Index);
        LastAim = None;
        BrakeStart = -1;
        var map = game.Map;
        if (Destination == Position || Destination == None || StopRequested && CanStand(Position))
        {
            Halt();
            return;
        }
        if (Drive()) return;
        var detour = NextRoute();
        if (detour.Count == 0 && GoodsAhead && !(WaitsForGoods && Elapsed >= GoodsWait))
        {
            // The carriers fetch the goods first. The order stays.
            if (Phase != SiegePhase.Idle) Enter(SiegePhase.Idle);
            return;
        }
        Route = detour;
        RouteStep = 0;
        if (Drive()) return;
        if (game.RulesV71 && map.HasFlag(Position))
            for (int d = 0; d < 6; d++)
            {
                // The way closed while the wagon was on the flag. It clears the flag again.
                uint aside = map.Move(Position, (Wimpeltal.Direction)d);
                if (!CanStand(aside) || !game.WagonStep(Position, aside, (Wimpeltal.Direction)d, this)) continue;
                Destination = aside;
                Route = [aside];
                RouteStep = 0;
                if (Drive()) return;
            }
        Halt();
    }

    bool Drive()
    {
        if (RouteStep >= Route.Count) return false;
        uint next = Route[RouteStep];
        if (!LeavesFlag(next)) return false;
        for (int d = 0; d < 6; d++)
        {
            var dir = (Wimpeltal.Direction)d;
            if (game.Map.Move(Position, dir) != next || !game.WagonStep(Position, next, dir, this)) continue;
            TurnSteps = (d - Direction + 9) % 6 - 3;
            Direction = d;
            To = next;
            TravelTicks = StepTicks(Position, next, dir) + ExtraTurnTicks * TurnUnits;
            // Rule 76: a fifth faster. Ships come and go quickly.
            if (game.RulesV76) TravelTicks = TravelTicks * 5 / 6;
            RouteStep++;
            Enter(SiegePhase.Moving);
            return true;
        }
        return false;
    }

    // A flag is only crossed when the step behind it is open too.
    bool LeavesFlag(uint flag)
    {
        if (!game.RulesV71 || !game.Map.HasFlag(flag)) return true;
        if (RouteStep + 1 >= Route.Count) return false;
        for (int d = 0; d < 6; d++)
            if (game.Map.Move(flag, (Wimpeltal.Direction)d) == Route[RouteStep + 1])
                return game.WagonStep(flag, Route[RouteStep + 1], (Wimpeltal.Direction)d, this);
        return false;
    }

    const int GoodsWait = 2400;
    bool GoodsAhead => game.RulesV71 && !StopRequested && RouteStep < Route.Count && !game.EmptyFlag(Route[RouteStep]) &&
        CanStand(Position) && CanStand(Destination);
    // Idle with a destination: the wagon stands in front of a flag with goods.
    bool WaitsForGoods => game.RulesV71 && Phase == SiegePhase.Idle && Destination != None;

    // Something came into the way. Rule 70: a wagon of the player drives around
    // it, but not around half the valley. It stops there and the player decides.
    List<uint> NextRoute()
    {
        var path = Path(Destination) ?? [];
        if (!game.RulesV70 || path.Count == 0 || RouteStep >= Route.Count || game.GetPlayer(Owner).IsAI || !CanStand(Position))
            return path;
        int rest = RouteTicks(Position, Route.GetRange(RouteStep, Route.Count - RouteStep));
        return RouteTicks(Position, path) <= 2 * rest + 8 * Pace * Serf.FlatStepTicks ? path : [];
    }

    internal void Halt()
    {
        bool up = Phase is SiegePhase.Winding or SiegePhase.Ready or SiegePhase.Releasing;
        if (Phase==SiegePhase.Releasing || Phase==SiegePhase.Winding && PhaseProgress>=.35f)
            LastAim=Target;
        else if (!up) LastAim=None;
        Target = To = Destination = None;
        Route.Clear();
        StopRequested = false;
        RouteStep = 0;
        TurnSteps = 0;
        Enter(up ? SiegePhase.Ready : SiegePhase.Idle);
    }

    // A standing cart keeps its original target between shots. The AI already
    // chooses when to fire again, move or conserve its stones.
    bool RepeatFire => game.RulesV63 && Target != None && !game.GetPlayer(Owner).IsAI;
    internal bool WaitingToFire => Phase == SiegePhase.Ready && RepeatFire;
    internal bool CanStop => !StopRequested && (Phase is SiegePhase.Moving or SiegePhase.Winding ||
        WaitingToFire || Phase == SiegePhase.Releasing && RepeatFire);

    internal bool Stop()
    {
        if (WaitingToFire || Phase == SiegePhase.Releasing && RepeatFire)
        {
            // After launch the projectile is independent. Finish the recoil.
            if (Phase == SiegePhase.Releasing && Elapsed >= 24) StopRequested = true;
            else Halt();
            return true;
        }
        if (Phase is not (SiegePhase.Moving or SiegePhase.Winding)) return false;
        if (Phase == SiegePhase.Moving)
        {
            if(!StopRequested) BrakeStart=Elapsed;
            StopRequested = true;
        }
        else Halt();
        return true;
    }

    internal void LoseTarget()
    {
        if (Phase == SiegePhase.Deploying) Target = None;
        else if (WaitingToFire || Phase == SiegePhase.Winding || Phase == SiegePhase.Releasing && Elapsed < 24) Halt();
        else if (Phase == SiegePhase.Releasing && RepeatFire) StopRequested = true;
    }

    internal IEnumerable<uint> TargetsInRange() => TargetsInRange(Position);
    internal IEnumerable<uint> TargetsInRange(uint from)
    {
        for (int y = -12; y <= 12; y++)
        for (int x = Math.Max(-12, y - 12); x <= Math.Min(12, y + 12); x++)
        {
            uint at = game.Map.PositionAdd(from, x, y);
            if (game.Map.HasBuilding(at) && CanFireFrom(from, at)) yield return at;
        }
        foreach (var other in game.Tribocks)
            if (CanFireFrom(from, other.Position)) yield return other.Position;
    }
    internal bool CanFireAt(uint tile) => CanFireFrom(Position, tile);

    internal bool CanFireFrom(uint origin, uint tile, bool ship = false)
    {
        var map = game.Map;
        if (tile >= map.TileCount) return false;
        int dist = map.Distance(origin,tile);
        if (dist is < 4 or > 12) return false;
        if (!ship && game.GetBuildingAtPosition(tile) is { IsBurning:false } b ? game.AreAllies(Owner,b.Player)
            : !ship && game.TribockTarget(tile, Owner) == null) return false;
        int dx=map.DistanceX(origin,tile), dy=map.DistanceY(origin,tile);
        for(int i=1;i<dist;i++)
        {
            int Offset(int x) => Math.Sign(x)*(Math.Abs(x)*i+dist/2)/dist;
            uint p=map.PositionAdd(origin,Offset(dx),Offset(dy));
            long height=(long)map.GetHeight(origin)*(dist-i)+(long)map.GetHeight(tile)*i;
            if ((long)map.GetHeight(p)*dist > height+3*dist+4*i*(dist-i)) return false;
        }
        return true;
    }

    bool ValidTarget() => Prey != 0 ? Target != None && Huntable(PreyShip) : Target != None && CanFireAt(Target) && (Machine ?
        game.TribockTarget(Target,Owner) is { } engine && engine.Index == Victim && engine.Owner == Enemy :
        game.GetBuildingAtPosition(Target) is { } b && b.Index == Victim && b.Player == Enemy);

    // During pause or a single online command batch recalled operators
    // are still aboard until UpdateWatch runs.
    internal bool HasOperators => GuardTarget >= 2 && Guards >= 2;

    internal bool Aim(uint tile)
    {
        if (WaitingToFire || Phase == SiegePhase.Idle && CuttingTrees || !CanFireAt(tile) || Stones < 1 || (Fighting && Phase != SiegePhase.Ready) || !HasOperators ||
            Phase is not (SiegePhase.Idle or SiegePhase.Ready) || !CanStand(Position)) return false;
        Target = tile;
        Prey = 0;
        if (game.GetBuildingAtPosition(tile) is { } b)
        {
            Victim = b.Index; Enemy = b.Player; Machine = false;
        }
        else
        {
            var engine = game.TribockTarget(tile,Owner);
            Victim = engine.Index; Enemy = engine.Owner; Machine = true;
        }
        if (Phase == SiegePhase.Idle) BeginDeployment();
        else
        {
            game.GetPlayer(Enemy).WarnOfSiege(this);
            Enter(SiegePhase.Winding);
        }
        return true;
    }

    // The donkeys stop when the last guard is gone and wait for the next one.
    internal bool Leaderless => game.RulesV62 && GuardTarget > 0 && Guards == 0;

    internal bool Deploy()
    {
        if (Phase != SiegePhase.Idle || CuttingTrees || !HasOperators || Fighting || !CanStand(Position)) return false;
        BeginDeployment();
        return true;
    }

    void BeginDeployment()
    {
        Destination = None;
        Route.Clear();
        RouteStep = 0;
        Enter(SiegePhase.Deploying);
        WarnInRange();
    }

    internal void WarnInRange()
    {
        if (Phase is not (SiegePhase.Ready or SiegePhase.Deploying) || Stones == 0 || Guards < 2 || Fighting) return;
        foreach (var tile in TargetsInRange())
        {
            uint victim = game.GetBuildingAtPosition(tile)?.Player ?? game.TribockTarget(tile, Owner).Owner;
            game.GetPlayer(victim).WarnOfSiege(this);
        }
    }

    internal void Update(int ticks, bool second)
    {
        if (Phase == SiegePhase.Building)
        {
            if (second && Works.Update(game))
            {
                Works.Close(game,false);
                LoadFlag = Works.FlagPosition;
                Works = null;
                FinishedAt = game.GameTime;
                Enter(SiegePhase.Idle);
            }
            return;
        }
        if (!Burning)
        {
            UpdateWatch(second);
            if (second) DispatchCutters();
            if (second && LoadFlag == None && Stones < Capacity && Phase != SiegePhase.Moving && game.GameTime % 3 == Index % 3)
                game.LoadAtDepot(this);
            if (second && LoadFlag != None) game.LoadTribock(this);
        }
        if (Machine && Target != None && !ValidTarget()) LoseTarget();
        TrackPrey();
        if (WaitingToFire)
        {
            // Wait for impact before winding again. A captured or rebuilt
            // building on the same tile must never inherit the order.
            if (!ValidTarget()) Halt();
            else if (Stones > 0 && HasOperators && CanStand(Position) &&
                !game.SiegeShots.Exists(s => s.Engine == Index && s.Age < s.Duration))
                Enter(SiegePhase.Winding);
            return;
        }
        if (WaitsForGoods && !Fighting && !Leaderless)
        {
            if (Elapsed < GoodsWait) Elapsed += ticks;
            if (CuttingTrees) Halt();
            else if (second && (Elapsed >= GoodsWait || !GoodsAhead))
            {
                CancelLoading();
                Step();
            }
            return;
        }
        if (Phase is SiegePhase.Ready or SiegePhase.Idle) return;
        if (Phase == SiegePhase.Releasing && Elapsed < 24 && RepeatFire && !HasOperators) return;
        if (Phase == SiegePhase.Moving && (Fighting || Leaderless) ||
            Phase is SiegePhase.Winding or SiegePhase.Deploying && Guards < 2) return;
        // Wound up, and the ship still out of reach: the trigger stays in the hand.
        if (LiesInWait && HoldsFire) return;
        int was = Elapsed;
        Elapsed += ticks;
        if (Phase == SiegePhase.Releasing && was < 24 && Elapsed >= 24)
        {
            if (!ValidTarget() || Stones == 0 || Guards < 2) { Halt(); return; }
            Stones--;
            game.Launch(this);
        }
        if (Elapsed < PhaseLength) return;
        switch (Phase)
        {
            case SiegePhase.Moving:
                WheelTurns += TurnSteps;
                WheelSteps++;
                TurnSteps = 0;
                if (!game.WagonStep(Position,To,(Wimpeltal.Direction)Direction,this))
                {
                    To = None;
                    Route.Clear();
                    Step();
                    return;
                }
                Position = To; To = None; Step(); break;
            case SiegePhase.Deploying:
                if (ValidTarget()) Enter(SiegePhase.Winding);
                else { Target = None; Enter(SiegePhase.Ready); }
                break;
            case SiegePhase.Winding:
                if (ValidTarget() && Stones > 0 && HoldsFire) Elapsed = PhaseLength;
                else if (ValidTarget() && Stones > 0) Enter(SiegePhase.Releasing);
                else Halt();
                break;
            case SiegePhase.Releasing:
                if (!StopRequested && RepeatFire && ValidTarget())
                {
                    LastAim = Target;
                    Enter(SiegePhase.Ready);
                }
                else Halt();
                break;
            case SiegePhase.Packing: Step(); break;
            case SiegePhase.Burning: game.Tribocks.Remove(this); break;
        }
    }
}
