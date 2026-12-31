using System;
using System.Collections.Generic;
using System.IO;
using Good = Wimpeltal.Resource.Type;

namespace Wimpeltal;

// The carrier keeps his place on the road until he returns to its flag.
// Legacy shipments may still have a porter travelling from a stock.
internal sealed class StoneRun(Serf worker, uint flag, uint origin, uint engine, uint target)
{
    internal readonly Serf Worker = worker;
    internal readonly uint Flag = flag, Origin = origin, Engine = engine, Target = target;
    internal bool Loaded, Returning;
    internal int Steps;
    internal Direction Road = Direction.None;
    internal uint OtherFlag;
    internal uint Owner => Worker.Player;

    internal Flag RoadEnd(Game game)
    {
        if (Road == Direction.None || game.GetFlagAtPosition(Origin) is not { } f ||
            f.Index != Flag || f.Player != Owner || !f.HasPath(Road) || f.IsWaterPath(Road) ||
            f.GetOtherEndFlag(Road)?.Index != OtherFlag) return null;
        return f;
    }

    internal void ForgetRoad()
    {
        Road = Direction.None;
        OtherFlag = 0;
    }

    internal StoneDepot Depot(Game game)
    {
        if (game.GetFlagAtPosition(Origin) is not { } bank || bank.Index != Flag ||
            bank.Player != Owner) return null;
        if (Destination(game)?.WaitingLoad is { } waiting && waiting.Owner == Owner && waiting.Flag == Flag) return waiting;
        if (!game.RulesV64 && bank.HasBuilding) return null;
        foreach (var d in game.Depots)
            if (d.Enabled && d.Flag == Flag && d.Owner == Owner && d.Position == Origin) return d;
        return null;
    }

    internal Tribock Destination(Game game)
    {
        foreach (var t in game.Tribocks)
            if (t.Index == Engine && game.DepotAlly(t.Owner, Owner) && game.LoadsFrom(t, Origin) && t.Position == Target &&
                !t.Burning && t.Built && t.Phase != SiegePhase.Moving && t.Stones < Tribock.Capacity) return t;
        return null;
    }
}

public partial class Game
{
    readonly List<StoneRun> stoneRuns = new();
    internal bool HasStoneRuns => stoneRuns.Count > 0;

    internal void WriteStoneRuns(BinaryWriter writer)
    {
        // A porter lost since the last tick has no run any more. Writing must
        // not change the game, the next tick clears him away.
        var runs = stoneRuns.FindAll(run => GetSerf(run.Worker.Index) == run.Worker);
        bool roads = runs.Exists(run => run.Road != Direction.None);
        writer.Write(roads ? ~runs.Count : runs.Count);
        foreach (var run in runs)
        {
            writer.Write(run.Worker.Index);
            writer.Write(run.Flag);
            writer.Write(run.Origin);
            writer.Write(run.Engine);
            writer.Write(run.Target);
            writer.Write(run.Loaded);
            writer.Write(run.Returning);
            writer.Write(run.Steps);
            if (roads)
            {
                writer.Write((sbyte)run.Road);
                writer.Write(run.OtherFlag);
            }
        }
    }

    internal void ReadStoneRuns(BinaryReader reader)
    {
        foreach (var old in stoneRuns) old.Worker.StoneRun = null;
        stoneRuns.Clear();
        int count = reader.ReadInt32();
        bool roads = count < 0;
        if (roads) count = ~count;
        if (count is < 0 or > 65535) throw new InvalidDataException("Invalid stone delivery count.");
        for (int i = 0; i < count; i++)
        {
            if (GetSerf(reader.ReadUInt32()) is not { SerfType: Serf.Type.Transporter, StoneRun: null } porter)
                throw new InvalidDataException("Invalid stone porter.");
            var run = new StoneRun(porter, reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32())
            {
                Loaded = reader.ReadBoolean(), Returning = reader.ReadBoolean(), Steps = reader.ReadInt32()
            };
            if (roads)
            {
                run.Road = (Direction)reader.ReadSByte();
                run.OtherFlag = reader.ReadUInt32();
                if (run.Road is < Direction.None or > Direction.Up || (run.Road == Direction.None) != (run.OtherFlag == 0))
                    throw new InvalidDataException("Invalid stone carrier road.");
            }
            if (run.Origin >= Map.TileCount || run.Target >= Map.TileCount || run.Steps is < -1 or > 6 ||
                run.Steps == -1 && (!run.Returning || !run.Loaded) ||
                run.Engine == 0 || run.Flag == 0 || run.Loaded && !run.Returning && porter.SerfState != Serf.State.FreeWalking)
                throw new InvalidDataException("Invalid stone delivery.");
            porter.StoneRun = run;
            stoneRuns.Add(run);
        }
    }

    internal void ReleaseStoneRun(StoneRun run)
    {
        run.Worker.StoneRun = null;
        stoneRuns.Remove(run);
    }

    // Removing and rebuilding a road between the same two flags creates a
    // new job. A porter already in the field must not take the new job too.
    internal void ForgetStoneRoad(Flag flag, Direction direction)
    {
        foreach (var run in stoneRuns)
            if (run.Flag == flag.Index && run.Road == direction) run.ForgetRoad();
    }

    internal void UpdateStoneRuns(int ticks)
    {
        if (ticks <= 0) return;
        for (int i = stoneRuns.Count - 1; i >= 0; --i)
        {
            var run = stoneRuns[i];
            if (GetSerf(run.Worker.Index) != run.Worker)
            {
                ReleaseStoneRun(run);
                continue;
            }
            if (run.Returning && run.Worker.SerfState == Serf.State.IdleInStock)
            {
                if (run.Loaded) GetInventory(run.Worker.IdleInStockInventoryIndex).PushResource(Good.Stone);
                ReleaseStoneRun(run);
                continue;
            }
            if (run.Returning) continue;
            if (run.Destination(this) != null && run.Depot(this) != null && run.Worker.OnStoneRoute) continue;
            if (run.Loaded) run.Returning = true;
            else
            {
                if (GetFlagAtPosition(run.Origin) is {} f && f.Index == run.Flag)
                    run.Worker.ResetTransport(f);
                ReleaseStoneRun(run);
            }
        }
    }

    // LoadFlag names the first source. Every other stone depot in reach helps
    // at the same time, each with the carriers of its own roads.
    internal bool LoadsFrom(Tribock t, uint origin) => t.LoadFlag == origin ||
        RulesV61 && t.LoadFlag < Map.TileCount && Map.Distance(t.Position, origin) <= 6;

    internal int StonesEnRoute(Tribock t, bool loadedOnly = false)
    {
        int incoming = 0;
        foreach (var run in stoneRuns)
            if (!run.Returning && run.Engine == t.Index && (!loadedOnly || run.Loaded)) ++incoming;
        return incoming;
    }

    // Sleeping carriers look for ammunition once a second. A carrier already
    // arriving at the flag can take the very stone it just delivered.
    internal bool CheckStoneLoads => Tribocks.Count != 0 && state.GameTimeTicksOfSecond < tickDifference;

    internal Tribock StonePickup(Flag bank)
    {
        if (Tribocks.Count == 0 || bank == null) return null;
        foreach (var t in Tribocks)
        {
            if (!LoadsFrom(t, bank.Position) || !DepotAlly(t.Owner, bank.Player) || !t.Built || t.Burning ||
                t.Phase == SiegePhase.Moving || t.Stones >= Tribock.Capacity) continue;
            var pile = t.LoadFlag == bank.Position ? t.WaitingLoad : null;
            if (pile == null)
                foreach (var d in Depots)
                    if (d.Flag == bank.Index && d.Enabled && d.Owner == bank.Player && d.Position == bank.Position)
                    { pile = d; break; }
            if (pile != null && pile.Owner == bank.Player && pile.Flag == bank.Index && CanSendStone(t, pile, bank) &&
                (t.LoadFlag == bank.Position || SafeSupplyLine(t, bank.Position))) return t;
        }
        return null;
    }

    bool CanSendStone(Tribock t, StoneDepot depot, Flag bank)
    {
        // Stones already waiting at the wagon's own flag belong to its load.
        int waiting = t.LoadFlag == bank.Position ? 0 : t.WaitingLoad?.Stones ?? 0;
        if (depot.Stones == 0 || t.Stones + waiting + StonesEnRoute(t) >= Tribock.Capacity) return false;
        int available = depot.Stones, busy = 0;
        foreach (var run in stoneRuns)
        {
            if (run.Engine == t.Index && (!RulesV61 || run.Flag == bank.Index)) ++busy;
            if (run.Flag == bank.Index && !run.Returning && !run.Loaded && run.Depot(this) == depot) --available;
        }
        // On a one-step trip the same porter can shuttle straight back.
        // A second one would wait in the way at the opposite end.
        return busy < (Map.Distance(t.Position, bank.Position) == 1 ? 1 : 3) && available > 0;
    }

    internal void RegisterStoneRun(StoneRun run) => stoneRuns.Add(run);

    // Bound the search by actual steps, including bends, and check every
    // edge. Two passable shores can still share a submerged edge.
    internal (Direction first, int distance) StonePath(uint owner, uint from, uint to, int limit,
        bool home = false, bool avoidFirst = false)
    {
        if (from == to || Map.Distance(from, to) > limit) return (Direction.None, 0);
        var seen = new HashSet<uint> { from };
        var queue = new Queue<(uint tile, Direction first, int steps)>();
        queue.Enqueue((from, Direction.None, 0));
        while (queue.TryDequeue(out var node))
        {
            foreach (var d in DirectionCycleCW.CreateDefault())
            {
                uint tile = Map.Move(node.tile, d);
                if (Map.Distance(tile, to) + node.steps + 1 > limit || seen.Contains(tile) ||
                    tile != to && OccupiedByTribock(tile) ||
                    !Serf.CanPatrolStand(Map, tile) || Map.RoadSegmentInWater(node.tile, d) ||
                    Map.BridgeEdges.ContainsKey((node.tile, d)) ||
                    !home && Map.HasOwner(tile) && !DepotAlly(owner, Map.GetOwner(tile)) ||
                    avoidFirst && node.steps == 0 && Map.HasSerf(tile)) continue;
                var first = node.steps == 0 ? d : node.first;
                if (tile == to) return (first, node.steps + 1);
                seen.Add(tile);
                queue.Enqueue((tile, first, node.steps + 1));
            }
        }
        return (Direction.None, 0);
    }
}

internal partial class Serf
{
    internal const int StoneEntry = -6;
    internal StoneRun StoneRun;

    bool TryCarryStone(Flag flag, Direction direction)
    {
        if (SerfType != Type.Transporter || SerfState != State.Transporting || StoneRun != null ||
            state.TrainingStage is not (CarrierStage.None or CarrierStage.Trained or CarrierStage.ResidentWorking) ||
            stateData.Walking.WaitCounter < 0 || stateData.Walking.PickupSlot != 0 ||
            stateData.Walking.FerryPeer != 0 || SecondLoad != 0 || (uint)direction >= 6 ||
            flag.Player != Player || !flag.HasPath(direction) || flag.IsWaterPath(direction) ||
            flag.GetOtherEndFlag(direction) is not { } other || Game.StonePickup(flag) is not { } wagon) return false;
        if (stateData.Walking.Resource != Good.None)
        {
            if (!flag.DropResource(stateData.Walking.Resource, stateData.Walking.Destination)) return false;
            stateData.Walking.Resource = Good.None;
            stateData.Walking.Destination = 0;
        }
        StoneRun = new StoneRun(this, flag.Index, Position, wagon.Index, wagon.Position)
            { Road = direction, OtherFlag = other.Index };
        if (!TakeDepotStone())
        {
            StoneRun = null;
            return false;
        }
        Game.RegisterStoneRun(StoneRun);
        return true;
    }

    void FinishStoneRun(StoneRun run)
    {
        Game.ReleaseStoneRun(run);
        if (run.RoadEnd(Game) is { } flag && Position == flag.Position && flag.FreeTransporterCount(run.Road) > 0)
        {
            SetState(State.Transporting);
            stateData.Walking.Direction = (int)run.Road;
            stateData.Walking.WaitCounter = 0;
            stateData.Walking.Resource = Good.None;
            state.Tick = Game.Tick;
            Counter = 0;
        }
        else FindInventory();
    }

    // The home flag vanished, became inaccessible or cannot accept a
    // returned stone. Unstaff the road before looking for an inventory.
    void LeaveStoneRoad(StoneRun run)
    {
        if (run.RoadEnd(Game) is { } flag)
        {
            flag.TransporterToServe(run.Road);
            flag.GetOtherEndFlag(run.Road).TransporterToServe(flag.GetOtherEndDirection(run.Road));
            run.ForgetRoad();
        }
        if (run.Loaded) run.Steps = -1;
        else Game.ReleaseStoneRun(run);
        FindInventory();
    }

    internal bool OnStoneRoute => SerfState switch
    {
        State.ReadyToLeaveInventory => stateData.ReadyToLeaveInventory.Mode == StoneEntry,
        State.LeavingBuilding => stateData.LeavingBuilding.FieldB == StoneEntry,
        State.Walking => stateData.Walking.Direction1 == StoneEntry,
        State.FreeWalking => true,
        _ => false
    };

    bool HandleStoneDepot()
    {
        if (stateData.Walking.Direction1 != StoneEntry) return false;
        if (StoneRun != null && TakeDepotStone()) return true;
        if (StoneRun != null) Game.ReleaseStoneRun(StoneRun);
        FindInventory();
        return true;
    }

    bool TakeDepotStone()
    {
        var run = StoneRun;
        if (run.Origin != Position || run.Destination(Game) is not { } t ||
            run.Depot(Game) is not { Stones: > 0 } depot || !Game.SafeSupplyLine(t, Position)) return false;
        --depot.Stones;
        run.Steps = 0;
        run.Loaded = true;
        run.Returning = false;
        SetState(State.FreeWalking);
        state.Tick = Game.Tick;
        Animation = 82;
        Counter = 25;
        return true;
    }

    // On the only way to a wagon the empty carrier lets the loaded one pass.
    bool PassStoneCarrier(uint tile, Direction step)
    {
        var map = Game.Map;
        if (!Game.RulesV61 || Game.GetSerfAtPosition(tile) is not { SerfState: State.FreeWalking, Animation: 82,
                StoneRun: { Returning: false, Steps: >= 0 } load } other ||
            Game.StonePath(other.Player, tile, load.Target, 6 - load.Steps).first is var way && way != step.Reverse()) return false;
        int rise = (int)map.GetHeight(tile) - (int)map.GetHeight(Position);
        void Move(Serf walker, uint to, Direction direction, int height)
        {
            walker.Position = to;
            map.SetSerfIndex(to, (int)walker.Index);
            walker.Animation = GetWalkingAnimation(height, direction, true);
            walker.Counter = CounterFromAnimation[walker.Animation];
            walker.state.Tick = Game.Tick;
        }
        ++load.Steps;
        Move(other, Position, step.Reverse(), -rise);
        Move(this, tile, step, rise);
        return true;
    }

    bool HandleStoneRun()
    {
        if (SerfState != State.FreeWalking) return false;
        // An isolated worker finding his own way back uses the normal lost
        // worker walk until he actually enters a stock with his stone.
        if (StoneRun.Steps < 0) return false;
        Counter -= ElapsedWalkingTicks();
        if (Counter >= 0) return true;
        var run = StoneRun;
        var map = Game.Map;
        if (!run.Returning)
        {
            if (run.Destination(Game) is not { } engine || run.Depot(Game) == null)
                run.Returning = true;
            else if (Position == run.Target)
            {
                ++engine.Stones;
                if (engine.Stones == 1) engine.WarnInRange();
                run.Loaded = false;
                run.Returning = true;
                Animation = 82;
                Counter = 30;
                return true;
            }
        }
        if (run.Returning && Position == run.Origin)
        {
            if (run.Loaded)
            {
                if (run.Depot(Game) is { Stones: < Tribock.Capacity } depot) ++depot.Stones;
                else if (Game.GetFlagAtPosition(Position) is not { } bank || bank.Player != Player ||
                         !bank.DropResource(Good.Stone, 0))
                {
                    LeaveStoneRoad(run);
                    return true;
                }
                run.Loaded = false;
            }
            else if (run.RoadEnd(Game) != null && run.Destination(Game) is { } engine &&
                engine.Stones + Game.StonesEnRoute(engine) < Tribock.Capacity && TakeDepotStone()) return true;
            FinishStoneRun(run);
            return true;
        }
        uint goal = run.Returning ? run.Origin : run.Target;
        int limit = run.Returning ? 12 : 6 - run.Steps;
        var (step, _) = Game.StonePath(Player, Position, goal, limit, run.Returning);
        if (step == Direction.None)
        {
            if (!run.Returning)
            {
                run.Returning = true;
                Animation = 82;
                Counter = 0;
            }
            else LeaveStoneRoad(run);
            return true;
        }
        uint next = map.Move(Position, step);
        if (map.HasSerf(next))
        {
            // Wait one tile short of the wagon while the previous porter
            // hands over his stone. Circling the same occupied goal is futile.
            if (!run.Returning && next == goal)
            {
                Animation = 82;
                Counter = 36;
                return true;
            }
            var alternative = Game.StonePath(Player, Position, goal, limit, run.Returning, true);
            if (alternative.first == Direction.None)
            {
                if (run.Returning && PassStoneCarrier(next, step)) return true;
                stateData.FreeWalking.DistanceX = map.DistanceX(Position, next);
                stateData.FreeWalking.DistanceY = map.DistanceY(Position, next);
                Animation = 82;
                Counter = 20;
                return true;
            }
            step = alternative.first;
        }
        if (!run.Returning) ++run.Steps;
        StartWalking(step, 32, true);
        return true;
    }
}
