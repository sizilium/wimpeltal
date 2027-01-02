using System;
using System.Collections.Generic;
using System.Linq;
using Wimpeltal.Serialize;

namespace Wimpeltal;

// A piece of land that nobody can leave on foot. Read from the terrain, so a
// loaded game finds the same islands under the same numbers.
internal sealed record Isle(int Id, uint[] Tiles);

internal partial class Map
{
    Isle[] isles;
    int[] isleOf;

    internal IReadOnlyList<Isle> Isles => isles ??= FindIsles();
    // Smaller than any island: a bare rock that nobody settles.
    internal const int ReefTiles = 60;
    const int Reef = -2;
    internal bool IsReef(uint position) => Geometry.Archipelago && IsleAt(position) == Reef;
    // Below 0 on the water and on reefs.
    internal int IsleAt(uint position)
    {
        isles ??= FindIsles();
        return isleOf[position];
    }

    Isle[] FindIsles()
    {
        var found = new List<Isle>();
        isleOf = Enumerable.Repeat(-1, (int)TileCount).ToArray();
        if (!Island) return [];
        for (uint start = 0; start < TileCount; start++)
        {
            if (isleOf[start] != -1 || IsSea(start)) continue;
            var land = new List<uint> { start };
            isleOf[start] = found.Count;
            for (int i = 0; i < land.Count; i++)
                for (int d = 0; d < 6; d++)
                {
                    uint next = Move(land[i], (Direction)d);
                    if (isleOf[next] != -1 || IsSea(next)) continue;
                    isleOf[next] = found.Count;
                    land.Add(next);
                }
            if (land.Count < ReefTiles)
            {
                foreach (uint p in land) isleOf[p] = Reef;
                continue;
            }
            found.Add(new Isle(found.Count, [.. land]));
        }
        return [.. found];
    }

    // Shallow ground at the open sea where men can wade ashore.
    internal bool IsBeach(uint position)
    {
        if (!Island || IsInWater(position) || GetHeight(position) > 2) return false;
        bool sea = false, land = false;
        for (int d = 0; d < 6; d++)
        {
            uint next = Move(position, (Direction)d);
            if (IsSea(next)) sea = true;
            else if (IsInWater(next)) continue;
            else if (GetHeight(next) > 3) return false;
            else if (MapSpaceFromObject[(int)GetObject(next)] < Space.Impassable) land = true;
        }
        return sea && land;
    }

    // Water on all sides for a ship of three fields.
    internal bool IsOpenSea(uint position)
    {
        for (uint i = 0; i < 19; i++)
            if (!IsSea(PositionAddSpirally(position, i))) return false;
        return true;
    }
}

public partial class Game
{
    // Where each realm of a world of islands begins, by seat.
    internal uint[] HomeSites { get; private set; } = [];

    void ReadHomeSites(SaveReaderText reader)
    {
        if (Map.Geometry.Archipelago)
            HomeSites = reader.Value("map.homes").ReadString().Split(',').Select(uint.Parse).ToArray();
    }

    // The place for a castle next to the one that the map intends.
    internal uint HomeSite(Player player)
    {
        if (player.Index >= HomeSites.Length) return Global.INVALID_MAPPOS;
        uint home = HomeSites[player.Index];
        for (uint i = 0; i < 217; i++)
        {
            uint p = Map.PositionAddSpirally(home, i);
            if (CanBuildCastle(p, player)) return p;
        }
        return Global.INVALID_MAPPOS;
    }

    // Enough for the first guard hut, harbour, yard and ship, however small the start.
    static void StockForTheSea(Inventory castle)
    {
        foreach (var (good, least) in new[] { (Resource.Type.Plank, 30u), (Resource.Type.Stone, 12u), (Resource.Type.Steel, 3u) })
            castle.SetCountOf(good, Math.Max(castle.GetCountOf(good), least));
    }

    // A large plot at most this many steps from water that carries a ship.
    internal const int QuayLength = 5;
    internal bool IsHarbourSite(uint position) => HarbourWater(position) != Global.INVALID_MAPPOS;

    internal uint HarbourWater(uint position)
    {
        if (!Map.Island || Map.IsInWater(position) || !CanBuildLarge(position)) return Global.INVALID_MAPPOS;
        for (uint i = 7; i < 91; i++)
        {
            uint water = Map.PositionAddSpirally(position, i);
            if (Map.IsSea(water) && Map.IsOpenSea(water)) return water;
        }
        return Global.INVALID_MAPPOS;
    }
}
