namespace Wimpeltal.Render;

// Music and toast sounds sample the same clock as the hands. A seat belongs
// to a particular guest for the whole visit, even when another seat empties.
internal static class TavernScene
{
    internal const int Steps = 16;
    internal enum Action { Talk, Toast, Drink, Play }
    const int Second = Global.TICKS_PER_SEC;

    // Centres of the two painted tables, measured from the left of the facade.
    // Furniture and guests both use these, also in front of the two landmark inns.
    internal static (int Left, int Right) Tables(Building inn, int width) =>
        (inn.Monument is { } project ? MonumentFacade.For(project.Cell).TerraceLeft : 11, width - 13);

    static int Clock(Building inn) => (int)((inn.Game.SimulationTicks + inn.Index * 137) % (32 * Second));

    static int Musician(Building inn)
    {
        if (Clock(inn) >= 6 * Second || inn.TavernGuestCount < 2) return -1;
        for (int seat = 0; seat < Building.TavernSeats; seat++)
            if (inn.TavernGuest(seat) != null) return seat;
        return -1;
    }

    static bool Pair(Building inn, int seat) =>
        inn.TavernGuest(seat) != null && inn.TavernGuest(seat ^ 1) != null;

    internal static float MusicSeconds(Building inn) =>
        Musician(inn) < 0 ? -1 : Clock(inn) / (float)Second;

    internal static float ClinkSeconds(Building inn)
    {
        int t = Clock(inn);
        int contact = t % (8 * Second) - Second;
        return t >= 8 * Second && contact >= 0 && contact < 2 * Second / 5 && (Pair(inn, 0) || Pair(inn, 2))
            ? contact / (float)Second : -1;
    }

    internal static (Action Gesture, int Frame) Pose(Building inn, int seat)
    {
        int t = Clock(inn);
        if (seat == Musician(inn)) return (Action.Play, (t % Second) * Steps / Second);
        int beat = t % (8 * Second);
        if (t >= 8 * Second && beat < 2 * Second && Pair(inn, seat))
            return (Action.Toast, beat * Steps / (2 * Second));
        // Lift the mugs, touch rims, then take a draught. Stagger the
        // unpaired seats so a lone visitor also drinks repeatedly.
        if (t >= 8 * Second && Pair(inn,seat))
        {
            if (beat < 5 * Second) return (Action.Drink, (beat - 2*Second) * Steps / (3*Second));
            return (Action.Talk, (beat - 5*Second) * Steps / (3*Second));
        }
        int local = (t + 71 * seat) % (5 * Second);
        return local < 3 * Second ? (Action.Drink, local * Steps / (3 * Second))
            : (Action.Talk, (local - 3*Second) * Steps / (2 * Second));
    }
}
