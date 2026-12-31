using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wimpeltal;

public partial class Game
{
    internal readonly List<Render.FadingLog> FadingLogs = new();

    internal void LeaveLog(uint tile) => FadingLogs.Add(new(this, tile, SimulationTicks));
}

internal enum TimberStage : byte { Fell, Carry, Lower, Return }

// The order stays with the actual guard, including a recall after the tree
// has fallen. The serf already saves the work phase, animation and clock.
internal sealed class TimberOrder(uint tree, uint wagon)
{
    internal readonly uint Tree = tree, Wagon = wagon;
    internal TimberStage Stage;
    internal bool Ground;
    // Six walking steps plus twelve waits. Count detours as well, so two
    // blocked destinations cannot keep resetting the same journey.
    internal const int AttemptLimit = 6 + 12;
    internal byte Attempts;

    internal void Finish()
    {
        Stage = TimberStage.Return;
        Attempts = 0;
    }

    internal void Write(BinaryWriter data)
    {
        data.Write(Tree);
        data.Write(Wagon);
        data.Write((byte)Stage);
        data.Write(Ground);
        data.Write(Attempts);
    }

    internal static TimberOrder Read(Game game, SiegeOrder order, BinaryReader data)
    {
        var job = new TimberOrder(data.ReadUInt32(), data.ReadUInt32())
        {
            Stage = (TimberStage)data.ReadByte(), Ground = data.ReadBoolean(), Attempts = data.ReadByte()
        };
        if (!game.RulesV63 || job.Tree >= game.Map.TileCount || job.Wagon >= game.Map.TileCount ||
            !Enum.IsDefined(job.Stage) || order.Aboard ||
            order.Engine is { } t && (!order.Guard || t.ActiveCutters >= 2 || t.Footprint != job.Wagon) ||
            order.Knight.SerfState == Serf.State.Logging &&
            (order.Knight.Position != job.Tree || job.Stage != TimberStage.Fell || order.Knight.Animation is < 116 or > 120))
            throw new InvalidDataException("Invalid timber order.");
        return job;
    }

    // Both picking and delivery use the same bounded walk, in step order.
    internal static IEnumerable<uint> Reachable(Map map, uint owner, uint start, bool avoidOccupied = false)
    {
        var queue = new Queue<(uint Tile, int Steps)>();
        var seen = new HashSet<uint> { start };
        queue.Enqueue((start, 0));
        while (queue.TryDequeue(out var node))
            foreach (var d in DirectionCycleCW.CreateDefault())
            {
                uint next = map.Move(node.Tile, d);
                if (seen.Contains(next) || avoidOccupied && map.HasSerf(next) ||
                    !SiegeOrder.CanStep(map, owner, node.Tile, d)) continue;
                seen.Add(next);
                yield return next;
                if (node.Steps < 5) queue.Enqueue((next, node.Steps + 1));
            }
    }
}

internal sealed partial class Tribock
{
    // Rule 63 saves may have two guards in the field. Keep their logs and
    // return routes, but let only one swing a sword at a time on resumption.
    internal int CutterLimit => game.RulesV64 ? 1 : 2;
    internal bool AnotherIsChopping(SiegeOrder order)
    {
        foreach (var other in party)
            if (other.Timber != null && other.Knight.Index < order.Knight.Index &&
                other.Knight.SerfState == Serf.State.Logging) return true;
        return false;
    }

    // A returning guard still blocks travel, but has no cancellable work left.
    internal bool CanStopCutting => TreeQueue.Count != 0 || party.Any(o => o.Knight.CanStopTreeWork);
    internal int ActiveCutters => party.Count(o => o.Timber != null);
    internal IEnumerable<uint> ActiveTrees => party.Where(o => o.Timber != null).Select(o => o.Timber.Tree);

    internal IEnumerable<uint> TreesInReach()
    {
        if (!game.RulesV63) yield break;
        foreach (uint tile in TimberOrder.Reachable(game.Map, Owner, Footprint))
            if (game.Map.GetObject(tile) is >= Map.Object.Tree0 and <= Map.Object.Pine7)
                yield return tile;
    }

    internal bool CanCutTree(uint tile) => tile < game.Map.TileCount && game.Map.Distance(Footprint, tile) <= 6 &&
        game.Map.GetObject(tile) is >= Map.Object.Tree0 and <= Map.Object.Pine7 && TreesInReach().Contains(tile);

    internal bool CutTree(uint tile)
    {
        if (Phase is not (SiegePhase.Idle or SiegePhase.Ready) || Fighting || GuardTarget == 0 ||
            ActiveCutters >= CutterLimit || game.Map.HasSerf(Footprint) || !CanCutTree(tile) ||
            party.LastOrDefault(o => o.Guard && o.Aboard && o.Knight.IsKnight) is not { } order ||
            game.Tribocks.Any(t => t.ActiveTrees.Contains(tile))) return false;
        order.Timber = new(tile, Footprint);
        order.Knight.StartTreeWork(order);
        return true;
    }

    internal void CancelCutting()
    {
        foreach (var order in party)
            if (order.Timber != null) order.Knight.StopTreeWork();
    }
}

internal partial class Serf
{
    internal bool CarryingSiegeLog => SiegeTask?.Timber?.Stage is TimberStage.Carry or TimberStage.Lower;
    internal bool LoweringSiegeLog => SiegeTask?.Timber?.Stage == TimberStage.Lower;

    internal void StartTreeWork(SiegeOrder order)
    {
        StepOffEngine(order.Engine.Footprint);
        WalkSiegeRoute(order, order.Timber.Tree);
    }

    internal bool CanStopTreeWork => SiegeTask?.Timber?.Stage == TimberStage.Fell &&
        (SerfState != State.Logging || Animation <= 116);

    internal void StopTreeWork()
    {
        if (!CanStopTreeWork) return;
        var job = SiegeTask.Timber;
        if (SerfState == State.Logging)
        {
            SetState(State.KnightFreeWalking);
            Counter = 0;
            Animation = 82;
        }
        job.Finish();
    }

    internal void ContinueTreeWork(SiegeOrder order)
    {
        // The woodcutter changes the tree itself in five steps, then starts
        // walking home. Intercept only that last transition.
        if (Game.RulesV64 && order.Engine?.AnotherIsChopping(order) == true)
        {
            state.Tick = Game.Tick;
            return;
        }
        HandleSerfLoggingState(sword: Game.RulesV64);
        if (SerfState == State.Logging) return;
        SetState(State.KnightFreeWalking);
        order.Timber.Stage = TimberStage.Carry;
        order.Timber.Attempts = 0;
        ChooseLogDestination(order);
        FollowTimberOrder(order);
    }

    bool CanReceiveLog(uint tile) => Game.GetFlagAtPosition(tile) is { FreeSlots: > 0 } flag && flag.Player == Player;

    void ChooseLogDestination(SiegeOrder order, uint avoid = Global.INVALID_MAPPOS)
    {
        var job = order.Timber;
        var map = Game.Map;
        uint ground = Position;
        int best = 4;
        order.Steps.Clear();
        // After a blocked approach consider only routes that are clear now.
        bool retry = job.Attempts >= TimberOrder.AttemptLimit;
        foreach (uint tile in TimberOrder.Reachable(map, Player, Position, retry))
        {
            if (tile == avoid || tile == job.Tree) continue;
            if (CanReceiveLog(tile))
            {
                job.Ground = false;
                order.Goal = tile;
                return;
            }
            // Prefer a clearing off the road. In dense forest still carry
            // the log to another tile under the canopy, away from the wheels.
            if (best == 0 || map.HasSerf(tile) || map.HasFlag(tile) || Game.OccupiedByTribock(tile) ||
                map.BridgeDecks.ContainsKey(tile)) continue;
            int score = map.Distance(tile, job.Wagon) >= 2 ? 0 : 2;
            if (map.Paths(tile) != 0 || map.GetObject(tile) is not (Map.Object.None or Map.Object.Stub)) ++score;
            if (score < best)
            {
                best = score;
                ground = tile;
            }
        }
        job.Ground = true;
        order.Goal = ground;
    }

    // Even the alternative clearing filled up. Take one unoccupied step
    // immediately, so that another worker cannot claim that spot en route.
    void SetDownNearby(SiegeOrder order)
    {
        var map = Game.Map;
        order.Timber.Ground = true;
        order.Steps.Clear();
        foreach (var d in DirectionCycleCW.CreateDefault())
        {
            uint next = map.Move(Position, d);
            if (next == order.Timber.Tree || map.HasSerf(next) || map.HasFlag(next) ||
                Game.OccupiedByTribock(next) || map.BridgeDecks.ContainsKey(next) ||
                !SiegeOrder.CanStep(map, Player, Position, d)) continue;
            order.Goal = next;
            StartWalking(d, 32, true);
            return;
        }
        order.Goal = Position;
        WaitAtEngine();
    }

    bool FollowTimberOrder(SiegeOrder order)
    {
        var job = order.Timber;
        var map = Game.Map;
        if (job.Stage == TimberStage.Fell)
        {
            var tree = map.GetObject(job.Tree);
            if (tree is >= Map.Object.Tree0 and <= Map.Object.Pine7)
            {
                if (Position == job.Tree)
                {
                    SetState(State.Logging);
                    stateData.FreeWalking.NegDistance1 = tree < Map.Object.Pine0 ? -1 : 0;
                    stateData.FreeWalking.NegDistance2 = 0;
                    Animation = 116;
                    Counter = CounterFromAnimation[Animation];
                    return true;
                }
                if (job.Attempts < TimberOrder.AttemptLimit && WalkTimberRoute(order, job.Tree)) return true;
            }
            job.Finish();
        }
        if (job.Stage == TimberStage.Lower)
        {
            if (Position != order.Goal) job.Stage = TimberStage.Carry;
            else if (job.Ground)
            {
                Game.LeaveLog(Position);
                job.Finish();
            }
            else if (CanReceiveLog(Position) && Game.GetFlagAtPosition(Position).DropResource(Resource.Type.Lumber, 0))
            {
                Game.GetPlayer(Player).IncreaseResourceCount(Resource.Type.Lumber);
                job.Finish();
            }
            else job.Stage = TimberStage.Carry;
        }
        if (job.Stage == TimberStage.Carry)
        {
            if (order.Goal >= map.TileCount || !job.Ground && !CanReceiveLog(order.Goal))
                ChooseLogDestination(order);
            if (Position != order.Goal)
            {
                // A single alternative trip. The saved counter includes the
                // turn spent replanning, even if the first route broke early.
                const int retryAt = TimberOrder.AttemptLimit;
                const int finishAt = retryAt + 1 + TimberOrder.AttemptLimit;
                if (job.Attempts != retryAt && job.Attempts < finishAt && WalkTimberRoute(order, order.Goal))
                    return true;
                if (job.Attempts <= retryAt)
                {
                    job.Attempts = retryAt + 1;
                    ChooseLogDestination(order, order.Goal);
                    WaitAtEngine();
                }
                else SetDownNearby(order);
                return true;
            }
            job.Stage = TimberStage.Lower;
            Animation = 82;
            Counter = Render.OutdoorWorkPose.LogLiftTicks - 1;
            stateData.FreeWalking.DistanceX = stateData.FreeWalking.DistanceY = 0;
            return true;
        }
        // Once the log is down the knight can catch up like an ordinary
        // guard if a permanent obstruction prevents him from boarding.
        if (order.Engine == null || ++job.Attempts > 2 * TimberOrder.AttemptLimit) order.Timber = null;
        return false; // Ordinary last step, boarding and release in HandleSiegeOrder.
    }

    bool WalkTimberRoute(SiegeOrder order, uint tile)
    {
        ++order.Timber.Attempts;
        return WalkSiegeRoute(order, tile);
    }
}
