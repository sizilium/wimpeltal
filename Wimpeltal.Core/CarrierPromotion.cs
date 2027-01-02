using System.Collections.Generic;

namespace Wimpeltal
{
    internal enum CarrierStage : byte
    {
        None,
        Queued,
        ToHouse,
        Entering,
        Inside,
        Leaving,
        Returning,
        Trained,
        ResidentHome,
        ResidentReady,
        ResidentLeaving,
        ResidentToRoad,
        ResidentWorking,
        ResidentReturning,
        ResidentEntering
    }

    internal partial class Serf
    {
        const int CarrierTrainingTicks = 80;
        internal const int OverloadedRoadBacklog = 3;
        // One additional step leads from the door to the house flag.
        internal const int MaxResidentApproachRoadLength = 9;

        internal bool ReservesResidence(uint buildingIndex) =>
            state.TrainingHouse == buildingIndex && buildingIndex != 0 && SerfType == Type.Transporter &&
            state.TrainingStage is >= CarrierStage.Queued and <= CarrierStage.Trained;

        Building TrainingResidence
        {
            get
            {
                var house = state.TrainingHouse == 0 ? null : Game.GetBuilding(state.TrainingHouse);
                return house?.CanTrainCarrier == true && house.Player == Player && house.TrainingCarrier == Index
                    ? house : null;
            }
        }

        internal bool IsAdvancedCarrier => SerfType == Type.Transporter && HasCarrierTraining;
        bool HasCarrierTraining => IsResidenceCarrier
            ? ResidentHouse?.ResidenceOccupant == this
            : state.TrainingStage is >= CarrierStage.Leaving and <= CarrierStage.Trained && TrainingResidence != null;

        internal void RestoreCarrierResidence()
        {
            if (state.TrainingStage != CarrierStage.Trained || TrainingResidence != null)
                return;

            if (Position == Global.INVALID_MAPPOS)
            {
                CancelCarrierPromotion();
                return;
            }

            var source = GetReservedCarrierRoad(out _, out _) ??
                (SerfState is State.IdleOnPath or State.WaitIdleOnPath
                    ? Game.GetFlag(stateData.IdleOnPath.FlagIndex)
                    : Game.GetFlagAtPosition(Position));
            if (source == null && Game.GetRoadFromPathAtPosition(Position) is { } road)
                source = Game.GetFlagAtPosition(road.StartPosition);

            ReleaseTrainingResidence();
            foreach (var flag in GetConnectedCarrierFlags(source))
            {
                if (flag.Building is not { CanTrainCarrier: true, HasTrainingCarrier: false } house || house.Player != Player)
                    continue;

                state.TrainingHouse = house.Index;
                house.TrainingCarrier = Index;
                return;
            }

            CancelCarrierPromotion();
        }

        internal bool IsResidenceCarrier => state.TrainingStage >= CarrierStage.ResidentHome;

        // Only checked when an extra porter is about to leave. A residence
        // helper will go home as soon as the backlog clears.
        internal bool CanLeaveCarrierRoad(Flag end, Direction direction)
        {
            if (!Game.RulesV67 || SerfType != Type.Transporter) return true;
            var other = end.GetOtherEndFlag(direction);
            if (other == null) return false;
            var reverse = end.GetOtherEndDirection(direction);
            uint regular = System.Math.Min(end.FreeTransporterCount(direction), other.FreeTransporterCount(reverse));
            if (regular <= 1) return false;
            foreach (var house in Game.Buildings.Snapshot())
            {
                if (house.Player != Player || house.ResidentCarrier == 0 ||
                    Game.GetSerf(house.ResidentCarrier) is not { } helper ||
                    helper.state.TrainingStage != CarrierStage.ResidentWorking ||
                    !helper.TryGetTransportAssignment(out var flag, out var dir, out bool pending) || pending)
                    continue;
                if (flag == end && dir == direction || flag == other && dir == reverse)
                {
                    regular--;
                    if (regular == 1) return false;
                }
            }
            return true;
        }

        // Keep the current cargo and the road slot. Only the house assignment
        // ends, so the house can recruit a new helper and training stays manual.
        internal void TakeOverCarrierRoad()
        {
            if (state.TrainingStage != CarrierStage.ResidentWorking) return;
            if (ResidentHouse is { } house && house.ResidentCarrier == Index)
                house.SetResidentCarrier(0);
            state.TrainingStage = CarrierStage.None;
            state.TrainingHouse = 0;
            state.CarrierWalkRemainder = 0;
            ClearCarrierRoad();
        }

        internal bool IsTrainingInside => state.TrainingStage is
            CarrierStage.Inside or CarrierStage.ResidentHome or CarrierStage.ResidentReady;

        internal bool IsResidentCarrierReady => state.TrainingStage == CarrierStage.ResidentHome && HasResidentHouse;

        internal bool IsWaitingForTraining => state.TrainingStage is
            CarrierStage.Queued or CarrierStage.ToHouse or CarrierStage.Entering or CarrierStage.Inside;

        bool IsOnCarrierRoad => SerfType == Type.Transporter &&
            SerfState is State.Transporting or State.Delivering or State.IdleOnPath or State.WaitIdleOnPath;

        // Only a carrier standing or working on its own road section takes clicks from
        // the map. One on the way home, to another section or to a house does not.
        internal bool TakesCarrierClicks => IsOnCarrierRoad;

        IEnumerable<Flag> GetConnectedCarrierFlags(Flag start)
        {
            if (start == null || start.Player != Player)
                yield break;

            var pending = new Queue<Flag>();
            var visited = new HashSet<uint> { start.Index };
            pending.Enqueue(start);

            while (pending.Count != 0)
            {
                var flag = pending.Dequeue();
                yield return flag;

                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    if (!flag.HasPath(direction) || flag.IsWaterPath(direction))
                        continue;

                    var next = flag.GetOtherEndFlag(direction);
                    if (next != null && next.Player == Player && visited.Add(next.Index))
                        pending.Enqueue(next);
                }
            }
        }

        bool TryGetCarrierRoad(out Flag endpoint, out Direction direction)
        {
            endpoint = null;
            direction = Direction.None;
            if (!IsOnCarrierRoad || state.TrainingStage != CarrierStage.None)
                return false;

            if (SerfState is State.IdleOnPath or State.WaitIdleOnPath)
            {
                endpoint = Game.GetFlag(stateData.IdleOnPath.FlagIndex);
                direction = stateData.IdleOnPath.ReverseDirection;
            }
            else
            {
                var map = Game.Map;
                int walkingDirection = stateData.Walking.Direction;
                direction = (Direction)(walkingDirection < 0 ? walkingDirection + 6 : walkingDirection);
                if (direction is < Direction.Right or > Direction.Up)
                    return false;

                if (map.HasFlag(Position))
                    endpoint = GetFlagAtPosition();
                else if (map.HasPath(Position, direction))
                    endpoint = Game.TracePathAndGetFlagAtEnd(Position, direction, out direction);
            }

            return endpoint != null && direction is >= Direction.Right and <= Direction.Up &&
                endpoint.HasPath(direction) && !endpoint.IsWaterPath(direction);
        }

        internal int GetCarrierRoadBacklog(out Flag endpoint) => TryGetCarrierRoad(out endpoint, out var direction)
            ? endpoint.GetRoadBacklog(direction) : 0;

        // An end of his road is full and nothing there is for him to fetch: faster legs only add to the jam.
        internal bool FeedsAJam => TryGetCarrierRoad(out var end, out var road) &&
            (Stuck(end, road) || Stuck(end.GetOtherEndFlag(road), end.GetOtherEndDirection(road)));

        static bool Stuck(Flag end, Direction road) => end is { FreeSlots: 0 } && !end.HasOutgoingPickup(road);

        internal Building FindTrainingResidence() => FindTrainingResidence(out _);

        internal Building FindTrainingResidence(out bool onRoad)
        {
            onRoad = TryGetCarrierRoad(out var endpoint, out _);
            if (!onRoad)
                return null;

            foreach (var flag in GetConnectedCarrierFlags(endpoint))
            {
                var house = flag.Building;
                if (house?.CanTrainCarrier == true && house.Player == Player && !house.HasTrainingCarrier)
                    return house;
            }

            return null;
        }

        internal bool TryQueueCarrierPromotion(Player player, Building house)
        {
            if (player == null || player.Index != Player || !Game.TakesOrders(player) || house?.CanTrainCarrier != true ||
                house.Player != Player || house.HasTrainingCarrier ||
                !TryGetCarrierRoad(out var endpoint, out _))
                return false;

            foreach (var flag in GetConnectedCarrierFlags(endpoint))
            {
                if (flag.Index != house.FlagIndex)
                    continue;

                state.TrainingHouse = house.Index;
                state.TrainingStage = CarrierStage.Queued;
                house.TrainingCarrier = Index;
                return true;
            }

            return false;
        }

        void ReleaseTrainingResidence()
        {
            var house = state.TrainingHouse == 0 ? null : Game.GetBuilding(state.TrainingHouse);
            if (house?.TrainingCarrier == Index)
                house.TrainingCarrier = 0;
            state.TrainingHouse = 0;
        }

        Flag GetReservedCarrierRoad(out Direction direction, out Flag otherEnd)
        {
            direction = (Direction)state.TrainingRoadDirection;
            otherEnd = null;
            if (state.TrainingRoadFlag == 0)
                return null;

            var flag = Game.GetFlag(state.TrainingRoadFlag);
            if (flag == null || !flag.HasPath(direction))
                return null;

            otherEnd = flag.GetOtherEndFlag(direction);
            return otherEnd?.Index == state.TrainingRoadEnd ? flag : null;
        }

        void ReleaseCarrierRoad()
        {
            if (state.TrainingStage != CarrierStage.Trained)
            {
                var flag = GetReservedCarrierRoad(out var direction, out var otherEnd);
                if (flag != null)
                {
                    var reverse = flag.GetOtherEndDirection(direction);
                    flag.TransporterToServe(direction);
                    otherEnd.TransporterToServe(reverse);
                }
            }

            ClearCarrierRoad();
        }

        void ClearCarrierRoad()
        {
            state.TrainingRoadFlag = 0;
            state.TrainingRoadEnd = 0;
            state.TrainingRoadDirection = 0;
        }

        internal void CancelCarrierPromotion()
        {
            if (state.TrainingStage == CarrierStage.None)
                return;

            if (IsResidenceCarrier)
            {
                ReleaseResidentRoad();
                var house = ResidentHouse;
                if (house?.ResidentCarrier == Index)
                    house.SetResidentCarrier(0);
                state.TrainingHouse = 0;
            }
            else
            {
                ReleaseCarrierRoad();
                ReleaseTrainingResidence();
            }
            state.TrainingStage = CarrierStage.None;
            state.CarrierWalkRemainder = 0;
        }

        bool TryDepartForCarrierTraining(Flag source, Direction direction)
        {
            if (state.TrainingStage != CarrierStage.Queued || stateData.Walking.WaitCounter < 0)
                return false;

            var house = TrainingResidence;
            var otherEnd = source.GetOtherEndFlag(direction);
            if (house == null || otherEnd == null || source.IsWaterPath(direction) ||
                !CanReachCarrierFlag(source, house.FlagIndex))
            {
                CancelCarrierPromotion();
                return false;
            }

            if (stateData.Walking.Resource != Resource.Type.None &&
                !source.DropResource(stateData.Walking.Resource, stateData.Walking.Destination))
                return false;

            // Keep this transporter's place on its road while it is away.
            state.TrainingRoadFlag = source.Index;
            state.TrainingRoadEnd = otherEnd.Index;
            state.TrainingRoadDirection = (byte)direction;
            state.TrainingStage = CarrierStage.ToHouse;
            SetState(State.Walking);
            stateData.Walking.Resource = Resource.Type.None;
            stateData.Walking.Direction1 = -2;
            stateData.Walking.Direction = (int)direction;
            stateData.Walking.Destination = house.FlagIndex;
            stateData.Walking.WaitCounter = 0;
            Counter = 0;
            return true;
        }

        bool CanReachCarrierFlag(Flag start, uint destination)
        {
            foreach (var flag in GetConnectedCarrierFlags(start))
            {
                if (flag.Index == destination)
                    return true;
            }

            return false;
        }

        void AdvanceCarrierWalkingTime()
        {
            int elapsed = ElapsedWalkingTicks();
            // The sailor carries the boat at walking pace until reaching the water route.
            if (Animation is >= 0 and < 81 && SerfType == Type.Sailor && SerfState == State.Transporting)
                elapsed = Game.BoatRules ? RowingTicks(elapsed, Game.Tick) : elapsed * 2;
            else if ((Animation < 81 || FlagPickupDirection != Direction.None) && IsAdvancedCarrier)
            {
                // Preserve fractional ticks so short updates still average exactly 8/5 speed.
                int scaled = elapsed * 8 + state.CarrierWalkRemainder;
                elapsed = scaled / 5;
                state.CarrierWalkRemainder = (byte)(scaled % 5);
            }
            Counter -= elapsed;
        }

        bool UpdateCarrierPromotion()
        {
            if (IsResidenceCarrier)
                return UpdateResidentCarrier();

            switch (state.TrainingStage)
            {
                case CarrierStage.None:
                    return false;
                case CarrierStage.Trained:
                    if (TrainingResidence == null ||
                        (!IsOnCarrierRoad && SerfState is not (State.WakeOnPath or State.WakeAtFlag)))
                        CancelCarrierPromotion();
                    return false;
                case CarrierStage.Queued:
                    if (TrainingResidence == null || !IsOnCarrierRoad)
                        CancelCarrierPromotion();
                    return false;
            }

            if (SerfState != State.Walking || SerfType == Type.Dead)
            {
                CancelCarrierPromotion();
                return false;
            }

            switch (state.TrainingStage)
            {
                case CarrierStage.ToHouse:
                    var house = TrainingResidence;
                    if (house == null)
                    {
                        ReleaseTrainingResidence();
                        StartCarrierReturn();
                    }
                    else
                        stateData.Walking.Destination = house.FlagIndex;
                    return false;
                case CarrierStage.Returning:
                    if (GetReservedCarrierRoad(out _, out _) == null)
                        FinishCarrierTrip(false);
                    else
                        stateData.Walking.Destination = state.TrainingRoadFlag;
                    return false;
                case CarrierStage.Entering:
                case CarrierStage.Inside:
                    AdvanceCarrierWalkingTime();
                    if (Counter >= 0)
                        return true;

                    if (state.TrainingStage == CarrierStage.Entering)
                    {
                        state.TrainingStage = CarrierStage.Inside;
                        Counter = TrainingResidence == null ? 0 : CarrierTrainingTicks;
                        return true;
                    }

                    var map = Game.Map;
                    if (map.HasSerf(map.MoveDownRight(Position)) ||
                        Game.TransportRulesV9 && map.HasOtherSerf(Position, this))
                    {
                        // The resident at the flag wants in. Clear the doorway, otherwise
                        // both wait for each other and the carrier's road stays unserved.
                        if (Game.TransportRulesV9 && map.GetSerfIndex(Position) == Index)
                            map.SetSerfIndex(Position, 0);
                        Counter = 10;
                        return true;
                    }

                    if (TrainingResidence == null)
                        ReleaseTrainingResidence();
                    state.TrainingStage = CarrierStage.Leaving;
                    Counter = 0;
                    StartWalking(Direction.DownRight, 32, true);
                    stateData.Walking.Direction = (int)Direction.UpLeft;
                    return true;
                case CarrierStage.Leaving:
                    AdvanceCarrierWalkingTime();
                    if (Counter >= 0)
                        return true;

                    StartCarrierReturn();
                    return true;
                default:
                    return false;
            }
        }

        void StartCarrierReturn()
        {
            if (state.TrainingRoadFlag == 0)
            {
                FinishCarrierTrip(false);
                return;
            }

            state.TrainingStage = CarrierStage.Returning;
            stateData.Walking.Destination = state.TrainingRoadFlag;
            stateData.Walking.Direction1 = -2;
            stateData.Walking.WaitCounter = 0;
            Counter = 0;
        }

        bool HandleCarrierPromotionDestination()
        {
            if (IsResidenceCarrier)
                return HandleResidentCarrierDestination();

            if (state.TrainingStage == CarrierStage.ToHouse)
            {
                var house = TrainingResidence;
                if (house == null || house.FlagIndex != Game.Map.GetObjectIndex(Position) ||
                    Game.Map.MoveUpLeft(Position) != house.Position)
                {
                    ReleaseTrainingResidence();
                    StartCarrierReturn();
                }
                else if (Game.Map.HasSerf(house.Position))
                {
                    Animation = 85;
                    Counter = 10;
                }
                else
                {
                    state.TrainingStage = CarrierStage.Entering;
                    Counter = 0;
                    StartWalking(Direction.UpLeft, 32, true);
                }
                return true;
            }

            if (state.TrainingStage != CarrierStage.Returning)
                return false;

            var flag = GetReservedCarrierRoad(out var direction, out _);
            bool resume = flag != null && flag.Position == Position && flag.Player == Player &&
                flag.FreeTransporterCount(direction) != 0;
            FinishCarrierTrip(resume);
            if (resume)
            {
                SetState(State.Transporting);
                stateData.Walking.Direction = (int)direction;
                TransporterMoveToFlag(flag);
            }
            return true;
        }

        void FinishCarrierTrip(bool resumeService)
        {
            bool trained = resumeService && HasCarrierTraining;
            if (!resumeService)
                ReleaseCarrierRoad();

            if (!trained)
            {
                ReleaseTrainingResidence();
                state.CarrierWalkRemainder = 0;
                if (resumeService)
                    ClearCarrierRoad();
            }
            state.TrainingStage = trained ? CarrierStage.Trained : CarrierStage.None;
            stateData.Walking.Destination = 0;
            stateData.Walking.Direction1 = -2;
            stateData.Walking.WaitCounter = 0;
            Counter = 0;
        }

        bool HandleCarrierPromotionRouteLost()
        {
            if (state.TrainingStage == CarrierStage.ResidentToRoad)
            {
                BeginResidentReturn();
                return true;
            }

            if (state.TrainingStage == CarrierStage.ResidentReturning)
                CancelCarrierPromotion();

            if (state.TrainingStage == CarrierStage.ToHouse)
            {
                ReleaseTrainingResidence();
                StartCarrierReturn();
                return true;
            }

            if (state.TrainingStage != CarrierStage.Returning)
                return false;

            FinishCarrierTrip(false);
            return true;
        }

        Building ResidentHouse => state.TrainingHouse == 0 ? null : Game.GetBuilding(state.TrainingHouse);

        internal bool BelongsToResidence(Building house) =>
            IsResidenceCarrier && house?.CanTrainCarrier == true && state.TrainingHouse == house.Index &&
            house.Player == Player && house.ResidentCarrier == Index && SerfType == Type.Transporter;

        bool HasResidentHouse => BelongsToResidence(ResidentHouse);

        void MoveResidentInside(Building house)
        {
            Game.Map.SetSerfIndex(Position, 0);
            SetState(State.Walking);
            state.TrainingHouse = house.Index;
            state.TrainingStage = CarrierStage.ResidentHome;
            stateData.Walking.Destination = 0;
            stateData.Walking.Direction1 = -2;
            stateData.Walking.WaitCounter = 0;
            Counter = 0;
            house.SetResidentCarrier(Index);
        }

        internal bool TryDispatchResidentCarrier(Flag roadEnd, Direction direction)
        {
            var house = ResidentHouse;
            // Rule 39: a helper on his way home takes the next road without going inside first.
            // He starts from the flag he stands on, so the road has to be near that one.
            bool returning = Game.RulesV39 && state.TrainingStage == CarrierStage.ResidentReturning && SerfState == State.Walking;
            if (!returning && state.TrainingStage != CarrierStage.ResidentHome || !BelongsToResidence(house) ||
                roadEnd?.GetOtherEndFlag(direction) is not { } otherEnd ||
                !TryFindResidentApproach(returning ? Game.GetFlagAtPosition(Position) : Game.GetFlag(house.FlagIndex), roadEnd, out _))
                return false;

            state.TrainingRoadFlag = roadEnd.Index;
            state.TrainingRoadDirection = (byte)direction;
            state.TrainingRoadEnd = otherEnd.Index;
            state.TrainingStage = returning ? CarrierStage.ResidentToRoad : CarrierStage.ResidentReady;
            if (returning) stateData.Walking.Destination = roadEnd.Index;
            return true;
        }

        bool TryFindResidentApproach(Flag start, Flag destination, out Direction firstDirection)
        {
            firstDirection = Direction.None;
            if (start == null || destination == null || start.Player != Player || destination.Player != Player ||
                Game.Map.Distance(start.Position, destination.Position) > MaxResidentApproachRoadLength)
                return false;

            if (start == destination)
                return true;

            var shortest = new Dictionary<Flag, uint> { [start] = 0 };
            var pending = new PriorityQueue<(Flag Flag, Direction First), (uint Length, Direction First, uint FlagIndex)>();
            pending.Enqueue((start, Direction.None), (0, Direction.None, start.Index));
            while (pending.TryDequeue(out var current, out var cost))
            {
                if (shortest[current.Flag] != cost.Length)
                    continue;

                if (current.Flag == destination)
                {
                    firstDirection = current.First;
                    return true;
                }

                foreach (var direction in DirectionCycleCW.CreateDefault())
                {
                    if (!current.Flag.HasPath(direction) || current.Flag.IsWaterPath(direction) ||
                        current.Flag.GetOtherEndFlag(direction) is not { } next || next.Player != Player ||
                        current.Flag.GetRoad(direction) is not { } road)
                        continue;

                    uint length = cost.Length + road.Length;
                    if (length > MaxResidentApproachRoadLength || (shortest.TryGetValue(next, out uint prior) && length >= prior))
                        continue;

                    var first = current.First == Direction.None ? direction : current.First;
                    shortest[next] = length;
                    pending.Enqueue((next, first), (length, first, next.Index));
                }
            }

            return false;
        }

        void ReleaseResidentRoad()
        {
            var flag = GetReservedCarrierRoad(out var direction, out var otherEnd);
            if (flag != null)
            {
                var reverse = flag.GetOtherEndDirection(direction);
                if (state.TrainingStage == CarrierStage.ResidentWorking)
                {
                    flag.TransporterToServe(direction);
                    otherEnd.TransporterToServe(reverse);
                }
                else
                {
                    flag.CancelSerfRequest(direction);
                    otherEnd.CancelSerfRequest(reverse);
                }
            }
            ClearCarrierRoad();
        }

        void BeginResidentReturn()
        {
            ReleaseResidentRoad();
            SetState(State.Walking);
            Counter = 0;
            stateData.Walking.Direction1 = -2;
            stateData.Walking.WaitCounter = 0;
            if (HasResidentHouse)
            {
                state.TrainingStage = CarrierStage.ResidentReturning;
                stateData.Walking.Destination = ResidentHouse.FlagIndex;
            }
            else
            {
                CancelCarrierPromotion();
                stateData.Walking.Destination = 0;
            }
        }

        bool UpdateResidentCarrier()
        {
            if (state.TrainingStage == CarrierStage.ResidentWorking)
            {
                if (!IsOnCarrierRoad && SerfState is not (State.WakeOnPath or State.WakeAtFlag))
                    CancelCarrierPromotion();
                return false;
            }

            if (SerfState != State.Walking || SerfType != Type.Transporter)
            {
                CancelCarrierPromotion();
                return false;
            }

            var map = Game.Map;
            if (state.TrainingStage is CarrierStage.ResidentHome or CarrierStage.ResidentReady && !HasResidentHouse)
            {
                CancelCarrierPromotion();
                SetState(State.EscapeBuilding);
                return true;
            }

            switch (state.TrainingStage)
            {
                case CarrierStage.ResidentHome:
                    return true;
                case CarrierStage.ResidentReady:
                    var roadEnd = GetReservedCarrierRoad(out var direction, out _);
                    if (roadEnd == null || roadEnd.GetRoadBacklog(direction) == 0 &&
                        !(Game.RulesV70 && roadEnd.FreeTransporterCount(direction) == 0) ||
                        !TryFindResidentApproach(Game.GetFlag(ResidentHouse.FlagIndex), roadEnd, out _))
                    {
                        ReleaseResidentRoad();
                        state.TrainingStage = CarrierStage.ResidentHome;
                        return true;
                    }

                    if (map.HasSerf(Position) || map.HasSerf(map.MoveDownRight(Position)))
                        return true;

                    state.Tick = Game.Tick;
                    Counter = 0;
                    state.TrainingStage = CarrierStage.ResidentLeaving;
                    stateData.Walking.Direction = (int)Direction.UpLeft;
                    StartWalking(Direction.DownRight, 32, true);
                    return true;
                case CarrierStage.ResidentLeaving:
                    AdvanceCarrierWalkingTime();
                    if (Counter < 0)
                    {
                        state.TrainingStage = CarrierStage.ResidentToRoad;
                        stateData.Walking.Destination = state.TrainingRoadFlag;
                        Counter = 0;
                    }
                    return true;
                case CarrierStage.ResidentToRoad:
                    // ResetTransport can clear the generic walking target while
                    // the resident still owns a valid road reservation. Restore
                    // it before Walking attempts to route to a nearby warehouse.
                    if (GetReservedCarrierRoad(out _, out _) == null || !HasResidentHouse)
                        BeginResidentReturn();
                    else
                        stateData.Walking.Destination = state.TrainingRoadFlag;
                    return false;
                case CarrierStage.ResidentReturning:
                    if (!HasResidentHouse)
                        BeginResidentReturn();
                    else
                        stateData.Walking.Destination = ResidentHouse.FlagIndex;
                    return false;
                case CarrierStage.ResidentEntering:
                    AdvanceCarrierWalkingTime();
                    if (Counter < 0)
                    {
                        if (HasResidentHouse)
                            MoveResidentInside(ResidentHouse);
                        else
                        {
                            CancelCarrierPromotion();
                            SetState(State.EscapeBuilding);
                        }
                    }
                    return true;
                default:
                    return false;
            }
        }

        bool HandleResidentCarrierDestination()
        {
            if (state.TrainingStage == CarrierStage.ResidentToRoad)
            {
                var flag = GetReservedCarrierRoad(out var direction, out var otherEnd);
                // Rule 70: he may also be called to a road nobody serves yet.
                bool only = Game.RulesV70 && flag?.FreeTransporterCount(direction) == 0;
                if (flag == null || flag.Position != Position || !HasResidentHouse ||
                    !only && (flag.GetRoadBacklog(direction) == 0 || flag.FreeTransporterCount(direction) == 0))
                {
                    BeginResidentReturn();
                    return true;
                }

                flag.CompleteSerfRequest(direction);
                otherEnd.CompleteSerfRequest(flag.GetOtherEndDirection(direction));
                state.TrainingStage = CarrierStage.ResidentWorking;
                SetState(State.Transporting);
                stateData.Walking.Resource = Resource.Type.None;
                stateData.Walking.Destination = 0;
                stateData.Walking.Direction = (int)direction;
                stateData.Walking.Direction1 = 0;
                stateData.Walking.WaitCounter = 0;
                if (only) TakeOverCarrierRoad();
                TransporterMoveToFlag(flag);
                return true;
            }

            if (state.TrainingStage != CarrierStage.ResidentReturning)
                return false;

            if (!HasResidentHouse || ResidentHouse.Position != Game.Map.MoveUpLeft(Position))
            {
                CancelCarrierPromotion();
                stateData.Walking.Destination = 0;
            }
            else if (Game.Map.HasSerf(ResidentHouse.Position))
            {
                Animation = 85;
                Counter = 10;
            }
            else
            {
                state.TrainingStage = CarrierStage.ResidentEntering;
                Counter = 0;
                StartWalking(Direction.UpLeft, 32, true);
            }

            return true;
        }

        bool TryReturnResidentFromRoad(Flag flag)
        {
            if (state.TrainingStage != CarrierStage.ResidentWorking ||
                stateData.Walking.Resource != Resource.Type.None)
                return false;

            var direction = (Direction)stateData.Walking.Direction;
            if (HasResidentHouse && (flag.GetRoadBacklog(direction) != 0 || Game.StonePickup(flag) != null))
                return false;

            // A split can move this carrier to a new segment before it reaches a flag.
            var otherEnd = flag.GetOtherEndFlag(direction);
            if (otherEnd != null)
            {
                state.TrainingRoadFlag = flag.Index;
                state.TrainingRoadDirection = (byte)direction;
                state.TrainingRoadEnd = otherEnd.Index;
            }
            else
                ClearCarrierRoad();

            if (Game.RulesV70)
            {
                ReleaseResidentRoad();
                if (TryNextRoad(flag)) return true;
            }
            BeginResidentReturn();
            return true;
        }

        void ReadCarrierPromotion(SaveReaderText reader)
        {
            if (!reader.HasValue("carrier.training_stage"))
                return;

            state.TrainingStage = (CarrierStage)reader.Value("carrier.training_stage").ReadUInt();
            state.TrainingHouse = reader.Value("carrier.house").ReadUInt();
            state.TrainingRoadFlag = reader.Value("carrier.road_flag").ReadUInt();
            state.TrainingRoadEnd = reader.Value("carrier.road_end").ReadUInt();
            state.TrainingRoadDirection = (byte)reader.Value("carrier.road_direction").ReadUInt();
            state.CarrierWalkRemainder = (byte)reader.Value("carrier.walk_remainder").ReadUInt();
        }

        void WriteCarrierPromotion(SaveWriterText writer)
        {
            if (state.TrainingStage == CarrierStage.None)
                return;

            writer.Value("carrier.training_stage").Write((uint)state.TrainingStage);
            writer.Value("carrier.house").Write(state.TrainingHouse);
            writer.Value("carrier.road_flag").Write(state.TrainingRoadFlag);
            writer.Value("carrier.road_end").Write(state.TrainingRoadEnd);
            writer.Value("carrier.road_direction").Write((uint)state.TrainingRoadDirection);
            writer.Value("carrier.walk_remainder").Write((uint)state.CarrierWalkRemainder);
        }
    }
}

