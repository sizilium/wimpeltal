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

    internal bool HouseNext => Game.RulesV65 && turn == HouseWaits && Building is { IsDone: true, IsBurning: false } && FreeSlots <= 1;

    internal void HouseGoodWaits()
    {
        if (Game.RulesV65 && FreeSlots <= 1) turn |= HouseWaits;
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
