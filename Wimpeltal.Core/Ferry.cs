using System.Collections.Generic;

namespace Wimpeltal;

public partial class Game
{
    internal bool BoatRules { get; set; } = true;
}

internal partial class Flag
{
    // Count both docks, including the first reserved parcel and riders.
    // Called only for a staffed route without a pending second assignment.
    bool NeedsSecondBoat(Direction direction)
    {
        if (GetOtherEndFlag(direction) is not { } other) return false;
        var back = GetOtherEndDirection(direction);
        int waiting = CountQueuedForRoad(direction) + other.CountQueuedForRoad(back);
        return waiting >= 3 || waiting + WaitingRiders(direction) + other.WaitingRiders(back) >= 3;
    }

    int WaitingRiders(Direction direction)
    {
        if (ferryQueue == null) return 0;
        int n = 0;
        foreach (var s in ferryQueue)
            if (s.WaitingForFerry && s.Position == Position && s.FerryDirection == direction &&
                s.Player == Player && Game.GetSerf(s.Index) == s) ++n;
        return n;
    }

    // The queue is only an index. The walker's saved order owns the reservation.
    List<Serf> ferryQueue;
    internal bool CanFerry(Direction direction) => HasPath(direction) && IsWaterPath(direction) &&
        FreeTransporterCount(direction) != 0 && GetOtherEndFlag(direction) is { } other && other.Player == Player;

    internal bool CanLeaveOnFootOrByFerry()
    {
        if (LandPaths != 0) return true;
        for (Direction d = Direction.Right; d <= Direction.Up; ++d)
            if (CanFerry(d)) return true;
        return false;
    }

    internal void EnqueuePassenger(Serf passenger)
    {
        ferryQueue ??= new();
        if (ferryQueue.Contains(passenger)) return;
        int i = 0;
        while (i < ferryQueue.Count && (ferryQueue[i].WalkingWaitCounter > passenger.WalkingWaitCounter ||
            ferryQueue[i].WalkingWaitCounter == passenger.WalkingWaitCounter && ferryQueue[i].Index < passenger.Index))
            ++i;
        ferryQueue.Insert(i, passenger);
    }

    internal Serf NextPassenger(Direction direction)
    {
        if (ferryQueue == null) return null;
        for (int i = 0; i < ferryQueue.Count;)
        {
            var candidate = ferryQueue[i];
            if (!candidate.WaitingForFerry || candidate.Position != Position || candidate.Player != Player ||
                Game.GetSerf(candidate.Index) != candidate)
                ferryQueue.RemoveAt(i);
            else if (candidate.FerryDirection == direction)
                return candidate;
            else ++i;
        }
        return null;
    }

    internal bool HasPassenger(Direction direction) => NextPassenger(direction) != null;

    // All crossings share the same landing. Reading the queue for drawing must
    // never remove a reservation or call NextPassenger, which cleans the index.
    internal int PassengerPlace(Serf rider)
    {
        int place = 0;
        if (ferryQueue != null)
            foreach (var other in ferryQueue)
            {
                if (other == rider) break;
                if (other.WaitingForFerry && other.Position == Position && other.Player == Player &&
                    Game.GetSerf(other.Index) == other) ++place;
            }
        return place;
    }
}

internal partial class Serf
{
    // Derive half ticks from the simulation clock, including across saves and tick wrap.
    internal static int RowingTicks(int ticks, ushort now) => 2 * ticks + (ticks + 1 - (now & 1)) / 2;
    internal Direction IdleBoatHeading => Game.RulesV56 &&
        Game.Map.NextPathDirection(Position, BoatBack) is var toward && toward != Direction.None
            ? toward.Reverse() : stateData.IdleOnPath.ReverseDirection;

    // A walker keeps the original assignment through all crossings. Only the
    // boat owns the map cell. Dock codes 1..6 are departures, 7 is a landing.
    const byte Landing = 7;
    internal bool OffRoadPassenger => SerfState == State.Walking && stateData.Walking.FerryDock != 0;
    // The same edge as BrowserView.DrawGroundTrails.
    internal bool LeavesGroundTracks => Animation is >= 0 and < 81 &&
        Game.Map.TrackCover(Position, ((Direction)(Animation / 9 % 6)).Reverse()) != 0;
    internal bool WaitingForFerry => OffRoadPassenger && stateData.Walking.FerryDock < Landing && stateData.Walking.FerryPeer == 0;
    internal Direction FerryDirection => (Direction)(stateData.Walking.FerryDock - 1);
    internal Serf Passenger
    {
        get
        {
            if (SerfState != State.Transporting || SerfType != Type.Sailor || stateData.Walking.FerryPeer == 0) return null;
            var rider = Game.GetSerf(stateData.Walking.FerryPeer);
            return rider?.OffRoadPassenger == true && rider.Player == Player && rider.stateData.Walking.FerryPeer == Index ? rider : null;
        }
    }

    void WaitForFerry(Direction direction)
    {
        stateData.Walking.FerryDock = (byte)((int)direction + 1);
        stateData.Walking.WaitCounter = 0;
        stateData.Walking.Direction = (int)direction;
        Animation = 81 + (int)direction;
        Counter = 0;
        if (Game.Map.GetSerfIndex(Position) == Index) Game.Map.SetSerfIndex(Position, 0);
        GetFlagAtPosition().EnqueuePassenger(this);
    }

    bool UpdateFerryPassenger()
    {
        if (!OffRoadPassenger) return false;
        var walk = stateData.Walking;
        state.Tick = Game.Tick;
        if (walk.FerryPeer != 0)
        {
            var boat = Game.GetSerf(walk.FerryPeer);
            if (boat?.Passenger == this)
            {
                Position = boat.Position;
                return true;
            }
            walk.FerryPeer = 0;
            walk.FerryDock = Landing;
        }
        if (WaitingForFerry && GetFlagAtPosition() is { } flag && flag.Player == Player &&
            flag.CanFerry(FerryDirection) && Game.GetFlag(walk.Destination)?.Player == Player)
        {
            flag.EnqueuePassenger(this);
            if (walk.WaitCounter < int.MaxValue) ++walk.WaitCounter;
            return true;
        }
        if (Game.Map.HasSerf(Position)) return true;
        // The crossing was lost with one of its shores. Nobody can walk out of
        // open water, so the passenger reaches the nearest free bank.
        if (Game.TransportRulesV9 && Game.Map.IsInWater(Position) && !Game.Map.HasFlag(Position))
            for (uint i = 1; i < 295; ++i)
            {
                uint bank = Game.Map.PositionAddSpirally(Position, i);
                if (!CanPatrolStand(Game.Map, bank) || Game.Map.HasSerf(bank) || Game.Map.AcrossTheSea(Position, bank)) continue;
                Position = bank;
                break;
            }
        Game.Map.SetSerfIndex(Position, (int)Index);
        walk.FerryDock = 0;
        walk.WaitCounter = 0;
        if (!Game.Map.HasFlag(Position))
        {
            SetLostState();
            return true;
        }
        Counter = -1;
        return false;
    }

    bool BoardPassenger(Flag flag, Direction direction)
    {
        var walk = stateData.Walking;
        byte bit = (byte)(1 << (int)direction);
        if (flag.NextPassenger(direction) is not { } rider || !flag.CanFerry(direction) ||
            (flag.IsScheduled(direction) && (walk.PassengerTurns & bit) != 0))
        {
            walk.PassengerTurns &= (byte)~bit;
            return false;
        }
        if (walk.Resource != Resource.Type.None)
        {
            if (!flag.DropResource(walk.Resource, walk.Destination)) return false;
            walk.Resource = Resource.Type.None;
            walk.Destination = 0;
        }
        walk.PassengerTurns |= bit;
        walk.WaitCounter = 0;
        walk.FerryPeer = rider.Index;
        rider.stateData.Walking.FerryPeer = Index;
        return true;
    }

    void LandPassenger()
    {
        if (Passenger is { } rider)
        {
            rider.Position = Position;
            rider.stateData.Walking.FerryPeer = 0;
            rider.stateData.Walking.FerryDock = Landing;
        }
        stateData.Walking.FerryPeer = 0;
    }
}
