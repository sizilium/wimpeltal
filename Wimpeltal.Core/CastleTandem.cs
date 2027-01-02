namespace Wimpeltal;

internal partial class Inventory
{
    // Odd trips belong to the resident, even trips to a temporary helper.
    internal uint GateTrip, GatePorter;
    internal bool HelperOut => GateTrip is 2 or 4;

    internal bool RestoreGate(uint trip, uint porter)
    {
        if (trip > 5 || (trip == 0) != (porter == 0)) return false;
        GateTrip = trip;
        GatePorter = porter;
        return true;
    }
}

internal partial class Serf
{
    // Both walkers use the normal building states. The flag is vacated and
    // reserved again in one update, so no third traveller can slip between.
    bool ReturnThroughCastleGate(uint door)
    {
        if (Game.GetBuildingAtPosition(door) is not
            { IsBurning: false, IsDone: true, BuildingType: Building.Type.Castle, Inventory: { } store } castle ||
            castle.Player != Player || Game.Map.GetSerfIndex(Position) != Index) return false;

        bool helper = store.HelperOut;
        uint trip = store.GateTrip;
        uint resident = helper ? store.GatePorter : Index;
        if (helper) SerfType = Type.Transporter;
        EnterBuilding(helper ? -2 : 0, false);
        store.GateTrip = store.GatePorter = 0;

        if (trip == 0 && store.IsQueueFull()) trip = 1;
        if (trip is 0 or >= 5 || !store.HasResourceInQueue() || store.GetSerfQueueLength() != 0 ||
            Game.GetFlag(castle.FlagIndex) is not { } flag || !flag.HasEmptySlot() || ExitFlagBusy()) return true;

        Serf next;
        if (helper)
        {
            next = Game.GetSerf(resident);
            if (next is not { SerfType: Type.TransporterInventory, SerfState: State.WaitForResourceOut } ||
                next.Player != Player || next.Position != door) return true;
        }
        else
        {
            // As for a new road, prefer an existing idle transporter. No one
            // is called from another building or taken off a busy road.
            next = store.CallCivilian(Type.Transporter);
            if (next == null) return true;
            store.SerfAway();
            next.SerfType = Type.TransporterInventory;
        }

        store.GateTrip = trip + 1;
        store.GatePorter = resident;
        var resource = Resource.Type.None;
        uint destination = 0;
        store.GetResourceFromQueue(ref resource, ref destination, forTransport: true);
        next.Counter = 0;
        next.state.Tick = state.Tick = Game.Tick;
        next.LeaveBuilding(false, passing: true);
        next.stateData.LeavingBuilding.NextState = State.DropResourceOut;
        next.stateData.LeavingBuilding.FieldB = (int)resource + 1;
        next.stateData.LeavingBuilding.Destination = destination;
        return true;
    }
}

internal static class CastleTandem
{
    // Close beside each other, farthest apart at the midpoint. Both end exactly at
    // the same doorstep and flag used by a single porter.
    internal static void Pass(Serf serf, Building site, float t, bool entering, ref float x, ref float y)
    {
        if (site.BuildingType != Building.Type.Castle || site.Inventory is not { GateTrip: >= 2 } ||
            serf.SerfState == Serf.State.Delivering) return;
        float arc = 4 * t * (1 - t) * (entering ? 1 : -1);
        x += 3 * arc;
        y -= 1.8f * arc;
    }
}
