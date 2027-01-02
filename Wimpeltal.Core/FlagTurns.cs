namespace Wimpeltal;

// Rule 65, zip merging at a full flag. The house beside it and the goods passing
// through take the free places in turn. Before, a carrier waiting next to the flag
// took every place while the finished steel stayed in the smelter.
internal partial class Flag
{
    const byte HouseWaits = 1, HouseWasLast = 2;
    byte turn;
    internal uint Turn => turn;
    internal Direction WayOut(int slot) => state.Slots[slot].Direction;

    // Rule 74: the finished good of a workshop or mine always goes first. Stores keep taking turns,
    // for their queue hardly ever ends.
    internal bool HouseFirst => Game.RulesV74 && (turn & HouseWaits) != 0 && !HasInventory() && Building is { IsDone: true, IsBurning: false };

    // Whoever brings a good to a full flag and takes another away never frees a place.
    // While the house there waits, the carrier comes with empty hands and only fetches.
    // Where both ends are full and both houses wait, somebody has to exchange, or the road would stop for ever.
    bool OnlyFetchAhead(Direction road) => !(FreeSlots == 0 && HouseFirst) && GetOtherEndFlag(road) is { FreeSlots: 0, HouseFirst: true } next &&
        next.HasOutgoingPickup(GetOtherEndDirection(road));

    internal bool LeavesGoodFor(Direction road, bool empty) => (empty || HasEmptySlot()) && OnlyFetchAhead(road);

    // Rule 74: a lumberjack rests while his logs do not get away: three of them lie at his own flag,
    // or the next flag is full, and mostly of logs.
    internal bool LogsPileUp()
    {
        if (!Game.RulesV74 || HasInventory()) return false;
        if (Logs >= 3) return true;
        for (var d = Direction.Right; d <= Direction.Up; d++)
            if (HasPath(d) && GetOtherEndFlag(d) is { FreeSlots: 0, Logs: >= 4 } next && !next.HasInventory()) return true;
        return false;
    }

    int Logs
    {
        get
        {
            int logs = 0;
            foreach (var slot in state.Slots) if (slot.Type == Resource.Type.Lumber) logs++;
            return logs;
        }
    }

    internal bool HouseNext => Game.RulesV65 && (turn == HouseWaits || HouseFirst) && Building is { IsDone: true, IsBurning: false } && FreeSlots <= 1;

    internal void HouseGoodWaits()
    {
        if (Game.RulesV65 && FreeSlots <= 1) turn |= HouseWaits;
    }

    // The last place was taken while the door was open, and the good went back inside. It asks again when it comes out.
    internal void HouseGoodTurnedBack()
    {
        if (Game.RulesV74) turn &= HouseWasLast;
    }

    internal void HouseGoodPlaced()
    {
        if (Game.RulesV65) turn = HouseWasLast;
    }

    internal bool RestoreTurn(uint value)
    {
        if (value > (HouseWaits | HouseWasLast)) return false;
        turn = (byte)value;
        return true;
    }
}
