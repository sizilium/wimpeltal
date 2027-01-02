using System;
using System.Collections.Generic;
using System.Linq;

namespace Wimpeltal;

// Rule 75: every island exchanges its knights on its own. The trainees walk home to
// a store and stronger ones come from there, so an island without a store cannot.
internal partial class Player
{
    // The island of the castle keeps the timers it always had. The others by the number of the island.
    readonly SortedDictionary<int, int[]> isleSwaps = [];
    static readonly int[] NoSwaps = new int[3];

    bool AtHome(uint place) => !Game.RulesV75 || !Game.Map.Island || !HasCastle || Game.Map.IsleAt(place) == Game.Map.IsleAt(CastlePosition);

    internal int[] SwapsAt(uint place) => AtHome(place) ? swaps : isleSwaps.GetValueOrDefault(Game.Map.IsleAt(place)) ?? NoSwaps;

    internal bool SwapKnights(uint zone, uint place)
    {
        if (!Game.RulesV75 || zone >= swaps.Length || place >= Game.Map.TileCount) return false;
        if (AtHome(place)) return SwapKnights(zone);
        int isle = Game.Map.IsleAt(place);
        if (isle < 0 || StoreOn(isle) == null) return false;
        if (!isleSwaps.TryGetValue(isle, out var left)) isleSwaps[isle] = left = new int[3];
        if (left[zone] > 0) return false;
        left[zone] = SwapTicks;
        return true;
    }

    // The house the knights of an island come from: a castle before a warehouse before a harbour.
    Building StoreOn(int isle) => Game.Buildings.Where(b => b.Index != 0 && b.Player == Index && b.IsDone && !b.IsBurning &&
            b.BuildingType is Building.Type.Castle or Building.Type.Stock or Building.Type.Harbour && b.Inventory != null && Game.Map.IsleAt(b.Position) == isle)
        .OrderBy(b => b.BuildingType == Building.Type.Castle ? 0 : b.BuildingType == Building.Type.Stock ? 1 : 2).ThenBy(b => b.Index).FirstOrDefault();

    // One store for every island with posts, the home island first.
    internal List<Building> SwapStores()
    {
        var found = new List<Building>();
        if (!Game.RulesV75 || !Game.Map.Island || !HasCastle) return found;
        int home = Game.Map.IsleAt(CastlePosition);
        foreach (int isle in Game.Buildings.Where(b => b.Index != 0 && b.Player == Index && b.IsDone && !b.IsBurning && b.IsMilitary(includeCastle: false))
            .Select(b => Game.Map.IsleAt(b.Position)).Append(home).Where(i => i >= 0).Distinct().OrderBy(i => i == home ? -1 : i))
            if (StoreOn(isle) is { } store) found.Add(store);
        return found;
    }

    void RunIsleSwaps(int delta)
    {
        if (isleSwaps.Count == 0) return;
        foreach (var left in isleSwaps.Values)
            for (int zone = 0; zone < left.Length; zone++) left[zone] = Math.Max(0, left[zone] - delta);
        foreach (int isle in isleSwaps.Where(s => s.Value.All(t => t == 0)).Select(s => s.Key).ToArray()) isleSwaps.Remove(isle);
    }

    // For saves, snapshots and the checksum: number of the island and its three timers.
    internal int[] IsleSwapData() => [.. isleSwaps.SelectMany(s => s.Value.Prepend(s.Key))];
    internal void RestoreIsleSwaps(int[] data)
    {
        isleSwaps.Clear();
        for (int i = 0; i + 3 < data.Length; i += 4)
            if (data[i] >= 0) isleSwaps[data[i]] = [.. data.Skip(i + 1).Take(3).Select(t => Math.Clamp(t, 0, SwapTicks))];
    }
}
