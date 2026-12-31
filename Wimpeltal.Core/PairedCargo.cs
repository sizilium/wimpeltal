namespace Wimpeltal;

internal partial class Serf
{
    // One word in snapshots. The lower bits keep the previous beer encoding
    // (destination plus one). A return load can change the first hand's good.
    const uint WheatLoad = 1u << 31;
    internal uint SecondLoad
    {
        get => SerfState is State.Transporting or State.Delivering &&
            stateData.Walking.Resource != Resource.Type.None ? stateData.Walking.SecondLoad : 0;
        set
        {
            if (value == 0 && SerfState is not (State.Transporting or State.Delivering)) return;
            stateData.Walking.SecondLoad = value;
        }
    }

    internal Resource.Type SecondGood => SecondLoad == 0 ? Resource.Type.None :
        (SecondLoad & WheatLoad) != 0 ? Resource.Type.Wheat : Resource.Type.Beer;
    internal uint SecondDestination
    {
        get => SecondLoad == 0 ? 0 : (SecondLoad & ~WheatLoad) - 1;
        set => SecondLoad = (SecondLoad & WheatLoad) | (value + 1);
    }
    internal bool CarriesPair => SecondLoad != 0 && stateData.Walking.Resource == SecondGood;

    // Visual origin of the second item while lifting at a busy junction.
    internal int SecondPickupSlot { get; private set; } = -1;

    void TakeSecondLoad(Flag source, Direction direction)
    {
        var load = stateData.Walking;
        bool eligible = SerfType == Type.Sailor ? Game.RulesV50 && load.FerryPeer == 0 : Game.RulesV47 && IsAdvancedCarrier;
        if (!eligible || load.Resource is not (Resource.Type.Beer or Resource.Type.Wheat) ||
            load.SecondLoad != 0 || source.GetOtherEndFlag(direction) is not { } next ||
            load.Destination == source.Index) return;
        uint extra = source.PickUpSecondLoad(direction, next, load.Destination, load.Resource, out int slot);
        if (extra == 0) return;
        SecondPickupSlot = slot;
        // Deliver at the next door first, even if it was the second pickup.
        if (extra == next.Index) (load.Destination, extra) = (extra, load.Destination);
        load.SecondLoad = (extra + 1) | (load.Resource == Resource.Type.Wheat ? WheatLoad : 0);
    }

    bool DropSecondLoad(Flag stop)
    {
        if (SecondLoad == 0) return true;
        if (!stop.DropResource(SecondGood, SecondDestination)) return false;
        SecondLoad = 0;
        return true;
    }

    // One hand may still have a delivery for another building.
    void FinishDelivery()
    {
        var load = stateData.Walking;
        if (SecondLoad == 0)
        {
            load.Resource = Resource.Type.None;
            return;
        }
        load.Destination = SecondDestination;
        load.Resource = SecondGood;
        SecondLoad = 0;
    }

    bool SecondLoadDue(Flag flag) => SecondDestination == flag.Index && SecondLoad != 0 &&
        (!flag.HasInventory() || flag.Accepts(SecondGood));
}

internal partial class Flag
{
    internal uint PickUpSecondLoad(Direction direction, Flag next, uint firstDestination, Resource.Type type, out int best)
    {
        // Never wait for a pair, skip a different road or take a passenger's boat.
        // Leave space for both items at a transfer, but not at the final door.
        best = -1;
        for (int i = 0; i < Global.FLAG_MAX_RES_COUNT; i++)
        {
            var slot = state.Slots[i];
            if (slot.Type != type || slot.Direction != direction ||
                slot.DestinationObjectIndex == 0 || slot.DestinationObjectIndex == Index) continue;
            int required = (firstDestination == next.Index ? 0 : 1) + (slot.DestinationObjectIndex == next.Index ? 0 : 1);
            if (required != 0 && next.FreeSlots < required) continue;
            if (best < 0 || slot.PickupWait > state.Slots[best].PickupWait) best = i;
        }
        var good = Resource.Type.None;
        uint destination = 0;
        return best >= 0 && PickUpResource((uint)best, ref good, ref destination) ? destination : 0;
    }
}
