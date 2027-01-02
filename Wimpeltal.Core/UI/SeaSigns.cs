using System.Collections.Generic;

namespace Wimpeltal.UI;

// Where the overlay of building sites shows an anchor: a harbour or a shipyard could stand
// there. The search for a berth is long, so it looks at a few sites at a time and keeps the answers.
internal sealed class SeaSigns
{
    internal const int Marker = 52, Budget = 24, Lasting = 30;
    readonly Dictionary<uint, (bool Fits, int At)> known = [];
    Game game;
    int pass, left;
    internal int Searches { get; private set; }

    internal void Begin(Game current)
    {
        if (game != current) { game = current; known.Clear(); }
        ++pass;
        left = Budget;
    }

    internal bool Fits(uint position, Player player)
    {
        if (!game.SeafaringUnlocked) return false;
        bool seen = known.TryGetValue(position, out var last);
        // Not all of them grow old in the same moment.
        if (seen && pass - last.At < Lasting + position % 17 || left == 0) return seen && last.Fits;
        --left;
        ++Searches;
        bool fits = game.CanBuildSeaHouse(position, Building.Type.Harbour, player) || game.CanBuildSeaHouse(position, Building.Type.Shipyard, player);
        known[position] = (fits, pass);
        return fits;
    }

    internal void Forget() => known.Clear();
}
