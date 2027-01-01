using System;
using System.Collections.Generic;

namespace Wimpeltal;

// Working memory of the wagon's route search, kept between searches so that a
// large world needs no new tables. Nothing in here is part of a game: what was
// learned about the ground is forgotten before the world can change.
sealed class WagonGroundCache
{
    [ThreadStatic] static WagonGroundCache shared;
    internal static WagonGroundCache For(Map map)
    {
        var cache = shared ??= new();
        if (cache.cost.Length < map.TileCount)
        {
            cache.cost = new int[map.TileCount];
            cache.from = new uint[map.TileCount];
            cache.reached = new int[map.TileCount];
            cache.known = new int[map.TileCount];
            cache.ground = new byte[map.TileCount];
            cache.surveyed = [];
        }
        return cache;
    }

    int[] cost = [], reached = [], known = [], surveyed = [];
    ushort[] steps = [];
    uint[] from = [];
    byte[] ground = [];
    int search, world, holds;
    // Each tile is queued once per cost, so cost and tile together are unique
    // and give the order of the former pairs.
    readonly PriorityQueue<(uint Tile, int Cost), ulong> open = new();

    internal const int Blocked = 1, Flag = 2, Open = 3, BesideWalls = 4;

    // Several searches in an unchanged world share what they learn.
    internal Hold Keep()
    {
        if (holds++ > 0) return new(this);
        // Only worlds with wagons need these.
        if (surveyed.Length < cost.Length)
        {
            surveyed = new int[cost.Length];
            steps = new ushort[6 * cost.Length];
        }
        if (++world <= 0)
        {
            Array.Clear(known);
            Array.Clear(surveyed);
            world = 1;
        }
        return new(this);
    }
    internal readonly struct Hold(WagonGroundCache cache) : IDisposable
    {
        public void Dispose() => cache.holds--;
    }

    static void Next(ref int run, int[] marks)
    {
        if (++run > 0) return;
        Array.Clear(marks);
        run = 1;
    }

    internal PriorityQueue<(uint Tile, int Cost), ulong> Start(uint tile)
    {
        open.Clear();
        Begin(tile);
        return open;
    }
    internal void Begin(uint tile)
    {
        Next(ref search, reached);
        Reach(tile, tile, 0);
    }

    internal bool Reached(uint tile, out int ticks)
    {
        ticks = cost[tile];
        return reached[tile] == search;
    }
    internal int Cost(uint tile) => cost[tile];
    internal uint Before(uint tile) => from[tile];
    internal void Reach(uint tile, uint before, int ticks)
    {
        reached[tile] = search;
        from[tile] = before;
        cost[tile] = ticks;
    }

    // Duration of a step, 0 where no wagon ever passes.
    internal int Ticks(Game game, uint tile, Direction d)
    {
        int first = 6 * (int)tile;
        if (surveyed[tile] != world)
        {
            surveyed[tile] = world;
            for (var at = Direction.Right; at <= Direction.Up; ++at)
                steps[first + (int)at] = (ushort)game.SurveyWagonStep(tile, game.Map.Move(tile, at), at, this);
        }
        return steps[first + (int)d];
    }

    // What does not depend on the wagon or on the side it comes from.
    internal int Ground(Game game, uint tile)
    {
        if (known[tile] == world) return ground[tile];
        known[tile] = world;
        return ground[tile] = (byte)game.SurveyWagonGround(tile);
    }
}

public partial class Game
{
    internal int SurveyWagonGround(uint tile)
    {
        var thing = Map.GetObject(tile);
        int kind = Map.MapSpaceFromObject[(int)thing] == Map.Space.Open ? WagonGroundCache.Open :
            RulesV71 && thing == Map.Object.Flag ? WagonGroundCache.Flag : WagonGroundCache.Blocked;
        if (kind == WagonGroundCache.Blocked || thing is Map.Object.Stone or Map.Object.Sandstone3 ||
            !RulesV63 && thing is Map.Object.Stub or Map.Object.FelledPine4 or Map.Object.FelledTree4 ||
            !Map.TypesWithin(tile, Map.Terrain.Grass0, Map.Terrain.Desert2) || Map.BridgeDecks.ContainsKey(tile))
            return WagonGroundCache.Blocked;
        for (uint i = 1; i <= 18; ++i)
            if (Map.GetObject(Map.PositionAddSpirally(tile, i)) is >= Map.Object.SmallBuilding and <= Map.Object.Castle)
                return kind | WagonGroundCache.BesideWalls;
        return kind;
    }

    // The same answer as WagonStep, for the many steps of a search.
    internal bool WagonStep(uint from, uint to, Direction d, Tribock t, bool ignoreWagons, WagonGroundCache cache) =>
        cache.Ticks(this, from, d) != 0 && (ignoreWagons || WagonFree(to, t, cache));

    // What may change from wagon to wagon.
    internal bool WagonFree(uint to, Tribock t, WagonGroundCache cache) => !OccupiedByTribock(to, t) &&
        ((cache.Ground(this, to) & 3) != WagonGroundCache.Flag || t.To == to || EmptyFlag(to));

    internal int SurveyWagonStep(uint from, uint to, Direction d, WagonGroundCache cache)
    {
        int ground = cache.Ground(this, to);
        if (ground == WagonGroundCache.Blocked || Math.Abs((int)Map.GetHeight(to) - (int)Map.GetHeight(from)) > 3 ||
            (ground & WagonGroundCache.BesideWalls) != 0 && WagonWall(to, from) != Global.INVALID_MAPPOS ||
            Map.BridgeEdges.ContainsKey((from, d)) || Map.RoadSegmentInWater(from, d)) return 0;
        return Tribock.StepTicks(Map, from, to, d);
    }
}
