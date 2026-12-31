using Wimpeltal.Serialize;

namespace Wimpeltal;

internal partial class Serf
{
    /// <summary>
    /// A settler who finds no way home for this long gives up and dies. Without an
    /// end the lost ones gather in the open and stand on every building site.
    /// </summary>
    internal const uint LostLimit = 10 * 60;

    // Game time at which the search began, 0 while the settler has a place.
    // MatchSnapshot writes it on its own behind the mark of rule 39.
    internal uint LostSince { get; set; }

    // Wandering and trying a road home belong to the same search.
    static bool StillSearching(State state) => state is State.Lost or State.LostSailor or State.FreeWalking or
        State.KnightFreeWalking or State.FreeSailing or State.EscapeBuilding or State.Walking;

    void KeepSearch(State next)
    {
        if (LostSince != 0 && !StillSearching(next)) LostSince = 0;
    }

    // Asked only while the settler stands and looks for the next stretch.
    bool GivesUpSearch()
    {
        if (!Game.RulesV39) return false;
        if (LostSince == 0) LostSince = System.Math.Max(1, Game.GameTime);
        if (Game.GameTime - LostSince < LostLimit) return false;
        SerfType = Type.Dead;
        Game.DeleteSerf(this);
        return true;
    }

    void WriteSearch(SaveWriterText writer)
    {
        if (LostSince != 0) writer.Value("lost_since").Write(LostSince);
    }

    void ReadSearch(SaveReaderText reader)
    {
        if (reader.HasValue("lost_since")) LostSince = reader.Value("lost_since").ReadUInt();
    }
}
