using System;
using System.IO;

namespace Wimpeltal;

internal sealed partial class Bridge
{
    // One or two interior nodes. The banks use ordinary road occupancy.
    readonly Serf[] walking = new Serf[2];
    internal int Step(Map map, uint pos) =>
        pos == Start ? 0 : pos == End ? Length : pos == map.Move(Start, Direction) ? 1 : 2;
    internal Serf Occupant(Map map, uint pos) => walking[Step(map, pos) - 1];
    internal void Occupy(Map map, uint pos, Serf who) => walking[Step(map, pos) - 1] = who;
}

internal partial class Serf
{
    internal Bridge Deck { get; private set; }

    void ReadDeck(SaveReaderText reader)
    {
        if (!reader.HasValue("bridge_deck")) return;
        var map = Game.Map;
        if (!map.BridgeDecks.TryGetValue(Position, out var b) || !b.Finished ||
            b.Owner != Player || b.Occupant(map, Position) != null ||
            SerfState is not (State.Walking or State.Transporting))
            throw new InvalidDataException("Invalid bridge occupant.");
        Deck = b;
        b.Occupy(map, Position, this);
    }

    void StepOnSpan(Bridge span, uint pos)
    {
        var map = Game.Map;
        Deck = pos == span.Start || pos == span.End ? null : span;
        Position = pos;
        if (Deck != null) Deck.Occupy(map, pos, this);
        else map.SetSerfIndex(pos, (int)Index);
    }

    // Same cadence, reversed incoming direction and head-on swap as ChangeDirection.
    // Never access the water tile's serf index, even during a swap.
    void CrossBridge(Bridge b, Direction dir, bool carrier)
    {
        var map = Game.Map;
        uint target = map.Move(Position, dir);
        bool landing = target == b.Start || target == b.End;
        var other = landing ? Game.GetSerfAtPosition(target) : b.Occupant(map, target);
        var inventory = landing ? GetInventoryOfFlag(Game.GetFlagAtPosition(target)) : null;
        Direction reverse = dir.Reverse(), waiting = Direction.None;
        bool swap = other != null && other.SerfState is State.Walking or State.Transporting &&
            other.IsWaiting(ref waiting) && waiting == reverse && other.SwitchWaiting(reverse);
        if (!swap && (other != null || inventory?.SerfExitRequested == true))
        {
            Animation = 81 + (int)dir;
            Counter = CounterFromAnimation[Animation];
            stateData.Walking.Direction = (int)dir - 6;
            return;
        }
        int slope = (int)map.GetHeight(target) - (int)map.GetHeight(Position);
        if (swap)
        {
            other.StepOnSpan(b, Position);
            other.Animation = GetWalkingAnimation(-slope, reverse, true);
            other.Counter = CounterFromAnimation[other.Animation];
        }
        else if (Deck == null) map.SetSerfIndex(Position, 0);
        else b.Occupy(map, Position, null);
        StepOnSpan(b, target);
        inventory?.SerfApproachedFlag();
        Animation = GetWalkingAnimation(slope, dir, swap);
        stateData.Walking.Direction = (int)reverse;
        if (!carrier) stateData.Walking.WaitCounter = 0;
        Counter += CounterFromAnimation[Animation];
        if (carrier && Counter < 0 && landing) Counter = 0;
    }

    void ContinueOnDeck()
    {
        var b = Deck;
        var next = ((Direction)stateData.Walking.Direction).Reverse();
        if (stateData.Walking.Resource == Resource.Type.None && stateData.Walking.WaitCounter >= 0 &&
            state.TrainingStage == CarrierStage.None)
        {
            // Wait on the deck, never at the boat's idle marker. Face the
            // approaching pedestrian so a head-on swap is possible.
            var start = Game.GetFlagAtPosition(b.Start);
            var end = Game.GetFlagAtPosition(b.End);
            if (start.IsScheduled(b.Direction)) next = b.Direction.Reverse();
            else if (end.IsScheduled(b.Direction.Reverse())) next = b.Direction;
            else
            {
                for (int side = 0; side < 2; side++)
                {
                    var dir = side == 0 ? b.Direction : b.Direction.Reverse();
                    uint adjacent = Game.Map.Move(Position, dir);
                    var other = adjacent == b.Start || adjacent == b.End
                        ? Game.GetSerfAtPosition(adjacent) : b.Occupant(Game.Map, adjacent);
                    var waiting = Direction.None;
                    if (other != null && other.IsWaiting(ref waiting) && waiting == dir.Reverse())
                    {
                        stateData.Walking.Direction = (int)dir - 6;
                        CrossBridge(b, dir, true);
                        return;
                    }
                }
                Animation = 81 + (int)next;
                Counter = CounterFromAnimation[Animation];
                return;
            }
        }
        CrossBridge(b, next, true);
    }

    internal void LeaveRemovedBridge(Bridge b)
    {
        if (SerfState is not (State.Transporting or State.Walking or State.Delivering)) return;
        var map = Game.Map;
        bool onDeck = Deck == b;
        if (!onDeck)
        {
            var back = (Direction)((stateData.Walking.Direction + 6) % 6);
            if (Game.BridgeAt(Position, back) != b ||
                (SerfState == State.Walking && stateData.Walking.Direction >= 0)) return;
        }
        var near = b.Step(map, Position) * 2 <= b.Length ? b.Start : b.End;
        var far = near == b.Start ? b.End : b.Start;
        if (SerfState is State.Transporting or State.Delivering && stateData.Walking.Resource != Resource.Type.None)
        {
            var cargo = stateData.Walking.Resource;
            uint dest = stateData.Walking.Destination;
            if (!Game.GetFlagAtPosition(near).DropResource(cargo, dest) &&
                !Game.GetFlagAtPosition(far).DropResource(cargo, dest))
            {
                Game.CancelTransportedResource(cargo, dest);
                Game.ReturnGoods(Player, map.MoveUpLeft(near), cargo);
            }
            if (SecondLoad != 0 && !DropSecondLoad(Game.GetFlagAtPosition(near)) &&
                !DropSecondLoad(Game.GetFlagAtPosition(far)))
            {
                Game.CancelTransportedResource(SecondGood, SecondDestination);
                Game.ReturnGoods(Player, map.MoveUpLeft(near), SecondGood);
                SecondLoad = 0;
            }
            stateData.Walking.Resource = Resource.Type.None;
        }
        SetLostState();
        if (onDeck)
        {
            Deck = null;
            Position = near;
            if (map.HasSerf(Position)) Position = far;
            if (map.HasSerf(Position))
                for (uint i = 1; i < 127; i++)
                {
                    var p = map.PositionAddSpirally(near, i);
                    if (map.HasSerf(p) || map.IsInWater(p) || !CanPassMapPosition(p) ||
                        !map.HasOwner(p) || map.GetOwner(p) != Player) continue;
                    Position = p;
                    break;
                }
            if (!map.HasSerf(Position)) map.SetSerfIndex(Position, (int)Index);
        }
        Counter = 0;
    }
}
