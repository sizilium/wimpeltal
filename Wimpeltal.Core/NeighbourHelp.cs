using System;
using System.Collections.Generic;

namespace Wimpeltal;

// Rule 70: a carrier whose road no longer needs him goes straight to a nearby road
// that does. Before, he walked home and somebody else came from a distant store,
// typically after a new flag had cut a busy road and left one half without anybody.
// Nothing new is stored: he is an ordinary carrier on his way to a road, or a
// house helper with another reserved road.
internal partial class Flag
{
    // The same test by which a flag calls for a carrier in Update.
    internal bool RoadNeedsCarrier(Direction direction)
    {
        if (!HasPath(direction) || IsWaterPath(direction) || GetOtherEndFlag(direction) is not { } other || other.Player != Player)
            return false;
        uint carriers = FreeTransporterCount(direction);
        return carriers == 0 || carriers < MaxTransporters[LengthCategory(direction)] &&
            Math.Max(CountQueuedForRoad(direction), other.CountQueuedForRoad(GetOtherEndDirection(direction))) >= Serf.OverloadedRoadBacklog;
    }

    // Somebody was called to this road. A man who stands at its end, or is nearer
    // by a usual road or more, takes his place. The margin keeps two men from
    // sending each other home in turn.
    const int WorthRecalling = 4;
    internal bool CanTakeOverRequest(Direction direction, uint distance)
    {
        if (!SerfRequested(direction)) return true;
        var coming = ComingCarriers(direction);
        foreach (var serf in coming)
            if (Game.Map.Distance(serf.Position, Position) < (distance == 0 ? 1 : distance + WorthRecalling)) return false;
        return coming.Count != 0;
    }

    internal void RecallComingCarriers(Direction direction)
    {
        if (SerfRequested(direction))
            foreach (var serf in ComingCarriers(direction)) serf.ForgetRoadOrder();
        CancelSerfRequest(direction);
        GetOtherEndFlag(direction).CancelSerfRequest(GetOtherEndDirection(direction));
    }

    List<Serf> ComingCarriers(Direction direction)
    {
        var other = GetOtherEndFlag(direction);
        var reverse = GetOtherEndDirection(direction);
        var coming = new List<Serf>();
        foreach (var serf in Game.Serfs)
            if (serf.TryGetTransportAssignment(out var end, out var road, out bool pending) && pending &&
                (end == this && road == direction || end == other && road == reverse)) coming.Add(serf);
        return coming;
    }

    // A carrier has just been released beside this road and will take it at the
    // next flag. Nobody has to set out from the store for that.
    bool ReleasedCarrierIsNear(Direction direction, Flag other)
    {
        foreach (var serf in Game.Serfs.Snapshot())
        {
            if (serf.Player != Player || !serf.IsLeavingRoad ||
                Game.Map.Distance(serf.Position, Position) > Serf.MaxResidentApproachRoadLength &&
                Game.Map.Distance(serf.Position, other.Position) > Serf.MaxResidentApproachRoadLength) continue;
            var road = Game.GetRoadFromPathAtPosition(serf.Position);
            if (road != null && (road.StartPosition == Position || road.EndPosition == Position ||
                road.StartPosition == other.Position || road.EndPosition == other.Position)) return true;
        }
        return false;
    }
}

internal partial class Serf
{
    // Released from his road and walking to its next flag. With a load he may find
    // that flag full and turn round, and behind somebody else he may wait for long:
    // nobody should count on him then.
    internal bool IsLeavingRoad => SerfType == Type.Transporter && SerfState == State.Transporting && StoneRun == null && Deck == null &&
        stateData.Walking.WaitCounter < 0 && stateData.Walking.Direction >= 0 && stateData.Walking.Resource == Resource.Type.None &&
        state.TrainingStage is CarrierStage.None or CarrierStage.ResidentWorking && !Game.Map.HasFlag(Position);

    // The player has chosen him for a promotion. He stays on his road.
    internal bool IsTrainedCarrier => SerfType == Type.Transporter && state.TrainingStage is >= CarrierStage.Queued and <= CarrierStage.Trained;

    // Somebody else took the road he was called to. A house helper sees at his next
    // step that he has no road, anyone else walks to the nearest store.
    internal void ForgetRoadOrder()
    {
        if (IsResidenceCarrier) ClearCarrierRoad();
        else if (TryGetTransportAssignment(out var end, out var direction, out _)) PathDeleted(end.Index, direction);
    }

    bool GoesHome => SerfType == Type.Transporter && StoneRun == null && state.TavernStage == TavernStage.None &&
        (state.TrainingStage == CarrierStage.ResidentReturning && HasResidentHouse ||
         state.TrainingStage == CarrierStage.None && stateData.Walking.Direction1 == -2);

    // At a flag, with empty hands and no road of his own. The nearest road in need
    // counts, one without any carrier first.
    bool TryNextRoad(Flag here)
    {
        if (!Game.RulesV70 || here == null || here.Player != Player || SerfType != Type.Transporter || StoneRun != null) return false;
        bool helper = IsResidenceCarrier && HasResidentHouse;
        if (!helper && state.TrainingStage != CarrierStage.None) return false;

        Flag end = null;
        var direction = Direction.None;
        bool unserved = false;
        uint length = 0;
        var shortest = new Dictionary<Flag, uint> { [here] = 0 };
        var pending = new PriorityQueue<Flag, (uint Length, uint FlagIndex)>();
        pending.Enqueue(here, (0, here.Index));
        while (pending.TryDequeue(out var flag, out var cost))
        {
            if (shortest[flag] != cost.Length) continue;
            foreach (var next in DirectionCycleCW.CreateDefault())
            {
                if (!flag.HasPath(next) || flag.IsWaterPath(next) || flag.GetOtherEndFlag(next) is not { } other ||
                    other.Player != Player || flag.GetRoad(next) is not { } road) continue;
                bool empty = flag.FreeTransporterCount(next) == 0;
                if ((end == null || empty && !unserved) && flag.RoadNeedsCarrier(next) &&
                    (!helper || HelpsOnRoad(flag, next, empty)) && flag.CanTakeOverRequest(next, cost.Length))
                    (end, direction, unserved, length) = (flag, next, empty, cost.Length);
                uint total = cost.Length + road.Length;
                if (total > MaxResidentApproachRoadLength || shortest.TryGetValue(other, out uint prior) && total >= prior) continue;
                shortest[other] = total;
                pending.Enqueue(other, (total, other.Index));
            }
        }
        if (end == null) return false;

        end.RecallComingCarriers(direction);
        if (length == 0)
        {
            JoinRoad(end, direction);
            return true;
        }

        var opposite = end.GetOtherEndFlag(direction);
        end.SetRoadRequest(direction, true);
        opposite.SetRoadRequest(end.GetOtherEndDirection(direction), true);
        if (SerfState != State.Walking)
        {
            SetState(State.Walking);
            stateData.Walking.WaitCounter = 0;
            Counter = 0;
        }
        stateData.Walking.Destination = end.Index;
        if (helper)
        {
            state.TrainingRoadFlag = end.Index;
            state.TrainingRoadDirection = (byte)direction;
            state.TrainingRoadEnd = opposite.Index;
            state.TrainingStage = CarrierStage.ResidentToRoad;
            stateData.Walking.Direction1 = -2;
        }
        else stateData.Walking.Direction1 = (int)direction;
        return true;
    }

    // A helper stays in the neighbourhood of his house, however many roads he
    // serves one after the other. The same distance counts when he is called there.
    bool HelpsOnRoad(Flag end, Direction direction, bool empty) => empty ||
        end.GetRoadBacklog(direction) != 0 && Game.Map.Distance(end.Position, ResidentHouse.Position) <= Flag.MaxResidenceDistance;

    // Standing at the end of the road, perhaps with a load that goes along or is
    // exchanged for the good waiting there.
    void JoinRoad(Flag end, Direction direction)
    {
        bool only = end.FreeTransporterCount(direction) == 0;
        end.CompleteSerfRequest(direction);
        end.GetOtherEndFlag(direction).CompleteSerfRequest(end.GetOtherEndDirection(direction));
        if (SerfState != State.Transporting)
        {
            SetState(State.Transporting);
            stateData.Walking.Resource = Resource.Type.None;
            stateData.Walking.Destination = 0;
        }
        stateData.Walking.Direction = (int)direction;
        stateData.Walking.Direction1 = 0;
        stateData.Walking.WaitCounter = 0;
        ClearCarrierRoad();
        if (IsResidenceCarrier)
        {
            state.TrainingStage = CarrierStage.ResidentWorking;
            // Rule 67: the only carrier of a road is its regular one.
            if (only) TakeOverCarrierRoad();
        }
        TransporterMoveToFlag(end);
    }

    // Goods wait at this flag for a road nobody serves, which soon blocks every
    // road leading here. One of two carriers takes it over on the spot.
    bool TryServeEmptyRoad(Flag here)
    {
        if (!Game.RulesV70 || here == null || here.Player != Player || SerfType != Type.Transporter || StoneRun != null ||
            state.TrainingStage is not (CarrierStage.None or CarrierStage.ResidentWorking)) return false;
        bool released = stateData.Walking.WaitCounter < 0;
        var own = (Direction)stateData.Walking.Direction;
        foreach (var direction in DirectionCycleCW.CreateDefault())
        {
            if (direction == own && !released || !here.HasPath(direction) || here.FreeTransporterCount(direction) != 0 ||
                !here.IsScheduled(direction) || here.PickupInProgress(direction) ||
                !here.RoadNeedsCarrier(direction) || !here.CanTakeOverRequest(direction, 0)) continue;
            if (!released)
            {
                if (!here.HasPath(own) || here.FreeTransporterCount(own) < 2 ||
                    state.TrainingStage == CarrierStage.None && !CanLeaveCarrierRoad(here, own)) return false;
                var other = here.GetOtherEndFlag(own);
                here.TransporterToServe(own);
                other.TransporterToServe(here.GetOtherEndDirection(own));
            }
            here.RecallComingCarriers(direction);
            JoinRoad(here, direction);
            return true;
        }
        return false;
    }
}
