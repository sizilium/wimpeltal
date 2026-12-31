using System;
using System.Collections.Generic;

namespace Wimpeltal;

public partial class Game
{
    internal event Action<uint, Resource.Type> BonusDelivered;
    internal void ReportBonusDelivery(uint flagPosition, Resource.Type good) => BonusDelivered?.Invoke(flagPosition, good);

    internal bool FarmerRulesV25 { get; set; } = true;
}

internal enum TavernStage : byte
{
    None, Outbound, Entering, Seated, Returning, OnFoot, EnteringHome
}

internal partial class Building
{
    internal const int TavernSeats = 4;

    // A reservation holds a seat and a drink. The drink leaves stock at entry,
    // so an interrupted approach never spends it and an occupied seat is stable.
    Serf Booking(int slot)
    {
        uint id = state.TavernBookings[slot];
        return id != 0 && Game.GetSerf(id) is { } guest && guest.IsBookedHere(this) ? guest : null;
    }

    internal Serf TavernGuest(int slot) => (uint)slot < TavernSeats && Booking(slot) is { IsInsideTavern: true } guest ? guest : null;

    internal IEnumerable<Serf> TavernGuests()
    {
        for (int slot = 0; slot < TavernSeats; slot++)
            if (TavernGuest(slot) is { } guest)
                yield return guest;
    }

    internal int TavernReservationCount => CountBookings(false);
    internal int TavernGuestCount => CountBookings(true);

    int CountBookings(bool seatedOnly)
    {
        int count = 0;
        for (int slot = 0; slot < TavernSeats; slot++)
            if (Booking(slot) is { } guest && (!seatedOnly || guest.IsInsideTavern))
                count++;
        return count;
    }

    internal bool BookTavernSeat(Serf guest)
    {
        if (BuildingType != Type.Tavern || !IsDone || IsBurning || Player != guest.Player ||
            state.Stock[0].Available == 0) return false;

        int empty = -1, approaching = 0;
        for (int slot = 0; slot < TavernSeats; slot++)
        {
            if (Booking(slot) is not { } existing)
            {
                if (empty < 0) empty = slot;
            }
            else if (!existing.IsInsideTavern) approaching++;
        }

        if (empty < 0 || approaching >= state.Stock[0].Available) return false;
        state.TavernBookings[empty] = guest.Index;
        return true;
    }

    internal void ReleaseTavernSeat(uint guest)
    {
        for (int slot = 0; slot < TavernSeats; slot++)
            if (state.TavernBookings[slot] == guest)
                state.TavernBookings[slot] = 0;
    }

    void UpdateTavern()
    {
        // Workers with no inputs can wait inside indefinitely. Check for
        // those too, even when no one is completing a shift.
        if (Game.ConstTick % 32 != Index % 32 || state.Stock[0].Available == 0 ||
            Game.GetFlag(FlagIndex) is not { LandPaths: > 0 } entrance) return;
        int booked = TavernReservationCount;
        int places = Math.Min(TavernSeats - booked, state.Stock[0].Available - booked + TavernGuestCount);
        if (places <= 0) return;

        FlagSearch.Single(entrance, (flag, _) =>
        {
            if (flag.Building is not { AssignedWorker: { } worker } home || home.Player != Player ||
                !worker.CanVisitTavern(home) || !BookTavernSeat(worker)) return false;
            worker.BeginTavernVisit(home, this);
            return --places == 0;
        }, land: true, transporter: false, null);
    }

    // The second unit waits indoors and makes its own trip to the flag.
    internal Resource.Type ExtraOutput
    {
        get => (Resource.Type)(state.ExtraOutput - 1);
        set => state.ExtraOutput = (byte)(value + 1);
    }

    void WriteTavernState(SaveWriterText writer)
    {
        if (state.ExtraOutput != 0) writer.Value("extra_output").Write((uint)state.ExtraOutput);
        if (BuildingType != Type.Tavern || IsBurning) return;
        for (int i = 0; i < TavernSeats; i++)
            writer.Value("tavern.seats").Write(Booking(i)?.Index ?? 0);
    }

    void ReadTavernState(SaveReaderText reader)
    {
        if (reader.HasValue("extra_output"))
            state.ExtraOutput = (byte)reader.Value("extra_output").ReadUInt();
        if (BuildingType != Type.Tavern || !reader.HasValue("tavern.seats")) return;
        for (int i = 0; i < TavernSeats; i++)
            state.TavernBookings[i] = reader.Value("tavern.seats")[i].ReadUInt();
    }
}

internal partial class Serf
{
    internal const uint TavernBonusDuration = 30 * 60;
    internal static uint BonusDuration(Game game) => game.BalanceRulesV8 ? TavernBonusDuration : 20 * 60;
    // Distinct from an absolute expiry, including after a save on the way back.
    const uint PendingTavernBonus = uint.MaxValue;
    // A jug lasts longer in the garrison since rule 39, so the brewer takes longer too:
    // one brewery keeps supplying a settlement of the same size.
    const int BrewingTime = 3300;
    internal bool HasTavernBadge => state.TavernBonusUntil > Game.GameTime;
    internal uint? TavernCheerTick { get; private set; }
    internal const uint TavernStayDuration = 40;
    internal uint TavernBonusSeconds => state.TavernBonusUntil != PendingTavernBonus &&
        state.TavernBonusUntil > Game.GameTime ? state.TavernBonusUntil - Game.GameTime : 0;
    internal uint TavernStaySeconds => state.TavernUntil > Game.GameTime ? state.TavernUntil - Game.GameTime : 0;
    internal bool IsVisitingTavern => state.TavernStage != TavernStage.None;
    internal bool IsInsideTavern => state.TavernStage == TavernStage.Seated;
    internal bool IsBookedHere(Building tavern) => tavern.Player == Player && state.TavernTarget == tavern.Index &&
        state.TavernStage is TavernStage.Outbound or TavernStage.Entering or TavernStage.Seated;

    Building TavernHome => Game.GetBuilding(state.TavernHome) is { } home && home.AssignedWorker == this ? home : null;
    Building TavernTarget => Game.GetBuilding(state.TavernTarget) is
        { BuildingType: Building.Type.Tavern, IsDone: true, IsBurning: false } tavern && tavern.Player == Player ? tavern : null;

    internal bool CanVisitTavern(Building home) =>
        !IsVisitingTavern && TavernBonusSeconds == 0 && Position == home.Position &&
        (SerfState is State.PlanningLogging or State.PlanningPlanting or State.PlanningFarming ||
         SerfState == State.Baking && home.BuildingType == Building.Type.Baker && stateData.Baking.Mode == 0 ||
         SerfState == State.Mining && !home.MinePaused && stateData.Mining.Substate == 0) &&
        !Game.Map.HasSerf(Position) && !ExitFlagBusy();

    // A short opportunity between two shifts, including a mine without any idle time.
    void CheckForTavern()
    {
        if (SerfType is not (Type.Lumberjack or Type.Forester or Type.Farmer or Type.Miner or Type.Baker) ||
            Game.GetPlayer(Player).GetCompletedBuildingCount(Building.Type.Tavern) == 0 ||
            GetBuildingAtPosition() is not { } home || !CanVisitTavern(home) ||
            Game.GetFlag(home.FlagIndex) is not { LandPaths: > 0 } entrance) return;

        Building booked = null;
        FlagSearch.Single(entrance, (flag, _) =>
        {
            if (flag.Building is not { } tavern || !tavern.BookTavernSeat(this)) return false;
            booked = tavern;
            return true;
        }, land: true, transporter: false, null);
        if (booked != null) BeginTavernVisit(home, booked);
    }

    internal void BeginTavernVisit(Building home, Building tavern)
    {
        state.TavernHome = home.Index;
        state.TavernTarget = tavern.Index;
        state.TavernStage = TavernStage.Outbound;
        LeaveForVisit(tavern.FlagIndex);
    }

    void ClearTavernVisit()
    {
        if (state.TavernBonusUntil == PendingTavernBonus)
            state.TavernBonusUntil = Game.GameTime + TavernBonusDuration;
        state.TavernHome = state.TavernTarget = state.TavernUntil = 0;
        state.TavernStage = TavernStage.None;
    }

    void ReturnFromTavern()
    {
        var home = TavernHome;
        TavernTarget?.ReleaseTavernSeat(Index);
        if (home == null) ClearTavernVisit();
        else state.TavernStage = TavernStage.Returning;

        if (SerfState == State.LeavingBuilding)
            stateData.LeavingBuilding.Destination = home?.FlagIndex ?? 0;
        else if (home == null)
            FindInventory();
        else if (SerfState == State.Walking)
        {
            stateData.Walking.Destination = home.FlagIndex;
            stateData.Walking.Direction1 = -2;
        }
        else ReturnToWorkOnFoot();
    }

    void ReturnToWorkOnFoot()
    {
        SetState(State.Walking);
        state.TavernStage = TavernStage.OnFoot;
        stateData.Walking.Direction = 0;
        stateData.Walking.Direction1 = -2;
        state.Tick = Game.Tick;
        Counter = 0;
    }

    bool UpdateTavernVisit()
    {
        if (!IsVisitingTavern || OffRoadPassenger) return false;
        var home = TavernHome;
        switch (state.TavernStage)
        {
            case TavernStage.Seated:
                if (home != null && TavernTarget != null && state.TavernUntil != 0)
                {
                    if (TavernStaySeconds != 0) return true;
                    state.TavernBonusUntil = Game.BalanceRulesV8 ? PendingTavernBonus : Game.GameTime + BonusDuration(Game);
                }
                state.TavernUntil = 0;
                if (Game.Map.HasSerf(Position) || ExitFlagBusy()) return true;
                TavernTarget?.ReleaseTavernSeat(Index);
                if (home == null) ClearTavernVisit();
                else state.TavernStage = TavernStage.Returning;
                // Celebrate outside the tavern, even for workers who spend
                // the next shift entirely indoors. Never replay after loading.
                if (HasTavernBadge) TavernCheerTick = Game.SimulationTicks;
                LeaveForVisit(home?.FlagIndex ?? 0);
                return true;
            case TavernStage.Entering:
            case TavernStage.EnteringHome:
                if (SerfState != State.EnteringBuilding) ReturnFromTavern();
                break;
            case TavernStage.Outbound:
                if (home == null || TavernTarget == null || SerfState is not (State.Walking or State.LeavingBuilding))
                    ReturnFromTavern();
                break;
            case TavernStage.Returning:
                if (home == null || SerfState is not (State.Walking or State.LeavingBuilding))
                    ReturnFromTavern();
                break;
            case TavernStage.OnFoot:
                if (home == null) ReturnFromTavern();
                else AdvanceVisitReturnOnFoot(home, arena: false);
                return true;
        }
        return false;
    }

    bool HandleTavernRouteLost()
    {
        if (state.TavernStage == TavernStage.Outbound) ReturnFromTavern();
        else if (state.TavernStage == TavernStage.Returning) ReturnToWorkOnFoot();
        else return false;
        return true;
    }

    bool HandleTavernDestination()
    {
        if (state.TavernStage is not (TavernStage.Outbound or TavernStage.Returning)) return false;
        bool returning = state.TavernStage == TavernStage.Returning;
        var destination = returning ? TavernHome : TavernTarget;
        if (destination == null || Game.Map.MoveDownRight(destination.Position) != Position) ReturnFromTavern();
        else if (Game.Map.HasSerf(destination.Position))
        {
            Animation = 85;
            Counter = 16;
        }
        else
        {
            state.TavernStage = returning ? TavernStage.EnteringHome : TavernStage.Entering;
            EnterBuilding(0, false);
        }
        return true;
    }

    bool FinishTavernEntry()
    {
        if (state.TavernStage == TavernStage.EnteringHome)
        {
            ClearTavernVisit();
            return false; // Normal shift start. FieldB == 0 keeps stocks and orders.
        }
        if (state.TavernStage != TavernStage.Entering) return false;
        Game.Map.SetSerfIndex(Position, 0);
        state.TavernStage = TavernStage.Seated;
        SetState(State.Walking);
        if (TavernHome != null && TavernTarget is { } tavern && tavern.Position == Position && tavern.UseResourceInStock(0))
            state.TavernUntil = Game.GameTime + TavernStayDuration;
        return true;
    }

    void WriteTavernVisit(SaveWriterText writer)
    {
        if (carryingTavernExtra) writer.Value("tavern.extra").Write(1u);
        if (state.TavernBonusUntil > Game.GameTime) writer.Value("tavern.bonus").Write(state.TavernBonusUntil);
        if (!IsVisitingTavern) return;
        writer.Value("tavern.stage").Write((uint)state.TavernStage);
        writer.Value("tavern.home").Write(state.TavernHome);
        writer.Value("tavern.target").Write(state.TavernTarget);
        writer.Value("tavern.until").Write(state.TavernUntil);
    }

    void ReadTavernVisit(SaveReaderText reader)
    {
        carryingTavernExtra = reader.HasValue("tavern.extra") && reader.Value("tavern.extra").ReadUInt() != 0;
        if (reader.HasValue("tavern.bonus")) state.TavernBonusUntil = reader.Value("tavern.bonus").ReadUInt();
        if (!reader.HasValue("tavern.stage")) return;
        state.TavernStage = (TavernStage)reader.Value("tavern.stage").ReadUInt();
        state.TavernHome = reader.Value("tavern.home").ReadUInt();
        state.TavernTarget = reader.Value("tavern.target").ReadUInt();
        state.TavernUntil = reader.Value("tavern.until").ReadUInt();
    }

    // One extra work tick for each pair of normal ticks, including at 1x and
    // when the 16-bit simulation counter rolls over. Walking is unchanged.
    int WorkTicks(bool eligible = true)
    {
        int elapsed = (ushort)(Game.Tick - state.Tick);
        if (eligible && TavernBonusSeconds > 0)
            elapsed += (elapsed + (state.Tick & 1)) / 2;
        state.Tick = Game.Tick;
        return elapsed;
    }

    // Presentation only. This follows the second trip even if the boost
    // expires while the worker is waiting for room at the flag.
    bool carryingTavernExtra;

    void TryExtraOutput(Building building, Resource.Type output)
    {
        if (TavernBonusSeconds == 0 || building?.AssignedWorker != this || (Game.RandomInt() & 3) != 0) return;
        building.ExtraOutput = output;
    }

    bool TryCollectExtraOutput()
    {
        if (stateData.EnteringBuilding.FieldB != 0 || GetBuildingAtPosition() is not { } home ||
            home.ExtraOutput == Resource.Type.None || home.AssignedWorker != this) return false;

        var extra = home.ExtraOutput;
        home.ExtraOutput = Resource.Type.None;
        Game.Map.SetSerfIndex(Position, 0);
        SetState(State.MoveResourceOut);
        carryingTavernExtra = extra != Resource.Type.Beer;
        stateData.MoveResourceOut.Resource = 1 + (uint)extra;
        stateData.MoveResourceOut.ResourceDestination = 0;
        stateData.MoveResourceOut.NextState = State.DropResourceOut;
        if (extra == Resource.Type.GoldOre) Game.AddGoldTotal(1);
        Game.GetPlayer(Player).IncreaseResourceCount(extra);
        return true;
    }
}
