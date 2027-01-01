using System;
using System.Collections.Generic;

namespace Wimpeltal;

// Shapes a mission world by its list of features. The relief is changed right
// after it was rolled, so that lakes, shores, forests, rocks and ore follow by
// the ordinary rules and every edge looks grown. Only plain arithmetic and
// square roots, which are exact on every device.
internal partial class ClassicMapGenerator
{
    internal MissionWorld World { get; set; }
    Random worldStream;
    Noise edges, patches;
    List<uint>[] courses;
    int[] river; // steps to the nearest river, up to RiverReach
    const int RiverReach = 12, Tile = 32;

    void PrepareWorld(Random seed)
    {
        // Independent of the rolls for terrain, objects and players.
        worldStream = seed ^ new Random(0x6d69, 0x7373, 0x696f);
        if ((worldStream.State[1] | worldStream.State[2]) == 0) worldStream.State[2] = 1;
        for (int i = 0; i < 3; i++) worldStream.Next();
        edges = new Noise(worldStream);
        patches = new Noise(worldStream);
        courses = World.TraceRivers(map);

        river = new int[tiles.Length];
        Array.Fill(river, RiverReach);
        var open = new Queue<uint>();
        foreach (var course in courses)
            foreach (uint p in course)
                if (river[p] != 0) { river[p] = 0; open.Enqueue(p); }
        while (open.TryDequeue(out uint p))
            for (int d = 0; d < 6 && river[p] < RiverReach - 1; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (river[next] <= river[p] + 1) continue;
                river[next] = river[p] + 1;
                open.Enqueue(next);
            }
    }

    double Roll() => worldStream.Next() / 65536.0;
    static double Smooth(double t) => t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t);

    void Sculpt()
    {
        var raw = new double[tiles.Length];
        var ground = new double[tiles.Length];
        for (int i = 0; i < raw.Length; i++)
        {
            raw[i] = (int)tiles[i].Height - 125;
            ground[i] = World.Base + World.Relief * raw[i];
        }
        foreach (var feature in World.Features)
            if (feature.Kind is FeatureKind.Ground or FeatureKind.Ridge)
                foreach (uint p in map.Geometry)
                {
                    double share = Share(feature, p);
                    // A mountain never sinks into a hollow of the seed, nor does a lake rise with a hill.
                    double rolled = feature.Level > 150 ? Math.Max(raw[p], -30) : feature.Level < 0 ? Math.Min(raw[p], 30) : raw[p];
                    if (share > 0) ground[p] += (feature.Level + feature.Rough * rolled - ground[p]) * share;
                }

        // A wide floor for every river and a level place for every castle.
        foreach (uint p in map.Geometry)
            if (river[p] < World.Valley)
            {
                double share = Smooth((World.Valley - river[p]) / (World.Valley - 2.5));
                ground[p] += (Math.Min(ground[p], 36 + 4 * river[p]) - ground[p]) * share;
            }
        foreach (var start in World.Starts)
        {
            double level = Math.Clamp(ground[World.Tile(map, start)], 48, 92);
            foreach (uint p in map.Geometry)
            {
                var (dx, dy) = World.Offset(map, p, start);
                double distance = Math.Sqrt(dx * dx + dy * dy) / Tile;
                if (distance < World.Home)
                    ground[p] += (level + .12 * raw[p] - ground[p]) * Smooth((World.Home - distance) / (.45 * World.Home));
            }
        }
        for (int i = 0; i < raw.Length; i++)
            tiles[i].Height = (uint)Math.Clamp((int)ground[i], 0, 250);
    }

    // How much of a feature a place belongs to, from 0 to 1, with a ragged edge.
    double Share(Feature feature, uint p)
    {
        double width = map.Columns * 32 / 100.0, height = map.Rows * 20 / 100.0;
        double distance, dx, dy, band;
        if (feature.Path == null)
        {
            (dx, dy) = World.Offset(map, p, feature.At);
            double rx = feature.RadiusX * width, ry = feature.RadiusY * height;
            if (Math.Abs(dx) > 1.4 * rx || Math.Abs(dy) > 1.4 * ry) return 0;
            distance = Math.Sqrt(dx * dx / (rx * rx) + dy * dy / (ry * ry));
            band = Math.Min(rx, ry);
        }
        else
        {
            band = feature.RadiusX * width;
            (dx, dy) = World.Offset(map, p, feature.Path[0]);
            double best = double.MaxValue;
            for (int i = 1; i < feature.Path.Length; i++)
            {
                // Measured from the middle of each stretch, which may lie beyond the seam.
                var (a, b) = (feature.Path[i - 1], feature.Path[i]);
                double halfX = (b.X - a.X) * width / 2, halfY = (b.Y - a.Y) * height / 2;
                var (x, y) = World.Offset(map, p, new((a.X + b.X) / 2, (a.Y + b.Y) / 2));
                double length = halfX * halfX + halfY * halfY;
                double along = length == 0 ? 0 : Math.Clamp((x * halfX + y * halfY) / length, -1, 1);
                double ox = x - along * halfX, oy = y - along * halfY;
                best = Math.Min(best, ox * ox + oy * oy);
            }
            distance = Math.Sqrt(best) / band;
            if (distance > 1.4) return 0;
        }
        // Two scales of ragged edge, measured along the picture from the middle of the feature.
        double wide = Math.Clamp(1.1 * band, 160, 420), x0 = dx + 64 * wide, y0 = dy + 64 * wide;
        double rough = edges.At(x0 / wide, y0 / wide) - .5 + .5 * (edges.At(x0 * 2.7 / wide, y0 * 2.7 / wide) - .5);
        double soft = Math.Min(1, Math.Max(feature.Soft, 48 / band));
        // A ragged edge would eat up a small pond.
        double ragged = feature.Level < 0 ? .8 * Math.Min(1, band / 320) : .8;
        return Smooth((1.04 - distance - ragged * rough) / soft);
    }

    // The bays of a mission island lie where its list says, never at a castle.
    void ShapeCoast(uint p, double reach, ref double inside, ref double cuts)
    {
        foreach (var start in World.Starts)
        {
            var (dx, dy) = World.Offset(map, p, start);
            cuts *= .25 + .75 * Smooth((Math.Sqrt(dx * dx + dy * dy) / Tile - 11) / 9);
        }
        foreach (var feature in World.Features)
            if (feature.Kind == FeatureKind.Bay) inside -= 2.5 * reach * Share(feature, p);
    }

    // The narrow end of a bay would show calm water right behind the surf
    // (Map.FindSea). It becomes land, and the bay ends where it is wide.
    void CloseNooks()
    {
        const int narrow = 2;
        var bank = Steps(p => !sea[p]);
        var wide = new bool[tiles.Length];
        var open = new Queue<uint>([0u]);
        wide[0] = true;
        while (open.TryDequeue(out uint p))
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (wide[next] || bank[next] <= narrow) continue;
                wide[next] = true;
                open.Enqueue(next);
            }
        var shore = Steps(p => wide[p]);
        for (int p = 0; p < sea.Length; p++) sea[p] &= shore[p] <= narrow;
    }

    int[] Steps(Func<uint, bool> from)
    {
        var steps = new int[tiles.Length];
        Array.Fill(steps, int.MaxValue);
        var open = new Queue<uint>();
        foreach (uint p in map.Geometry)
            if (from(p)) { steps[p] = 0; open.Enqueue(p); }
        while (open.TryDequeue(out uint p))
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (steps[next] != int.MaxValue) continue;
                steps[next] = steps[p] + 1;
                open.Enqueue(next);
            }
        return steps;
    }

    // Every hollow below the water level becomes one lake with a natural shore.
    // The codes are those of CreateWaterBodies, which builds dams between lakes.
    void FloodHollows()
    {
        // The strand between the sea and the first lake stays dry.
        var strand = map.Island ? Steps(p => sea[p]) : null;

        var wet = new bool[tiles.Length];
        foreach (uint p in map.Geometry)
        {
            wet[p] = tiles[p].Height <= waterLevel && !(strand?[p] < Strand);
            for (int d = 0; d < 6 && wet[p]; d++) wet[p] = tiles[map.Move(p, (Direction)d)].Height <= waterLevel;
        }
        foreach (uint p in map.Geometry)
        {
            if (!wet[p]) continue;
            var lake = new List<uint> { p };
            wet[p] = false;
            for (int i = 0; i < lake.Count; i++)
                for (int d = 0; d < 6; d++)
                {
                    uint next = map.Move(lake[i], (Direction)d);
                    if (!wet[next]) continue;
                    wet[next] = false;
                    lake.Add(next);
                }
            if (lake.Count < 4) continue; // no puddles
            foreach (uint q in lake)
            {
                tiles[q].Height = 253;
                for (int d = 0; d < 6; d++)
                {
                    uint shore = map.Move(q, (Direction)d);
                    if (tiles[shore].Height != 253) tiles[shore].Height = 252;
                }
            }
        }
        foreach (uint p in map.Geometry)
        {
            var tile = tiles[p];
            if (tile.Height <= waterLevel) tile.Height = waterLevel + 1;
            else if (tile.Height == 252) tile.Height = waterLevel;
            else if (tile.Height == 253)
            {
                tile.Height = waterLevel - 1;
                tile.Mineral = Map.Minerals.None;
                tile.ResourceAmount = RandomInt() & 7; // fish
            }
        }
    }

    void PaintDeserts()
    {
        foreach (var feature in World.Features)
        {
            if (feature.Kind != FeatureKind.Desert) continue;
            foreach (uint p in map.Geometry)
            {
                // Green ground stays along the rivers, lakes and around every castle.
                if (river[p] < 5 || Share(feature, p) < .5 || NearStart(p, 9) || NearWater(p)) continue;
                if (CheckDesertDownTriangle(p)) tiles[p].TypeUp = Map.Terrain.Desert2;
                if (CheckDesertUpTriangle(p)) tiles[p].TypeDown = Map.Terrain.Desert2;
            }
        }

        bool NearWater(uint p)
        {
            for (uint i = 0; i < 37; i++)
                if (tiles[map.PositionAddSpirally(p, i)].TypeUp <= Map.Terrain.Water3) return true;
            return false;
        }

        bool NearStart(uint p, double steps)
        {
            foreach (var start in World.Starts)
            {
                var (dx, dy) = World.Offset(map, p, start);
                if (dx * dx + dy * dy < steps * steps * Tile * Tile) return true;
            }
            return false;
        }
    }

    // Rivers, forests, rocks and ore, after the ordinary objects found their places.
    void Furnish()
    {
        foreach (var course in courses)
        {
            var bed = new HashSet<uint>(course);
            foreach (uint p in course)
                for (int d = 0; d < 6; d++) bed.Add(map.Move(p, (Direction)d));
            foreach (uint p in bed)
            {
                tiles[p].Object = Map.Object.None;
                if (tiles[p].Mineral == Map.Minerals.None) continue;
                tiles[p].Mineral = Map.Minerals.None;
                tiles[p].ResourceAmount = 0;
            }
            // Where the course crosses a lake or the sea the water stays as deep as it is.
            var channel = course.FindAll(p => !IsInWater(p));
            if (channel.Count > 0) CarveRiver(channel, worldStream);
        }

        foreach (uint p in map.Geometry)
            if (IsTree(p) && Roll() >= World.Trees) tiles[p].Object = Map.Object.None;
        foreach (var feature in World.Features)
            switch (feature.Kind)
            {
                case FeatureKind.Bare:
                    foreach (uint p in map.Geometry)
                        if (IsTree(p) && Roll() < feature.Level * Share(feature, p)) tiles[p].Object = Map.Object.None;
                    break;
                case FeatureKind.Forest:
                    foreach (uint p in map.Geometry)
                    {
                        double share = Share(feature, p);
                        if (share <= 0 || !TreeSite(p)) continue;
                        var (dx, dy) = World.Offset(map, p, feature.At);
                        // Thick groves with glades in between, never an even spread.
                        double grove = patches.At((dx + 32000) / 190, (dy + 32000) / 190);
                        if (Roll() >= feature.Level * share * Smooth(2.6 * grove - .55)) continue;
                        bool pine = Roll() < feature.Rough;
                        tiles[p].Object = (Map.Object)((int)(pine ? Map.Object.Pine0 : Map.Object.Tree0) + (worldStream.Next() & 7));
                    }
                    break;
                case FeatureKind.Rocks:
                    Scatter(World.Tile(map, feature.At), (int)feature.Level, (int)(feature.RadiusX * map.Columns / 100));
                    break;
                case FeatureKind.Ore:
                    Vein(World.Tile(map, feature.At), (Map.Minerals)(int)feature.Level, 12);
                    break;
            }
        foreach (var start in World.Starts) Settle(World.Tile(map, start));
    }

    bool IsTree(uint p) => GetObject(p) is >= Map.Object.Tree0 and <= Map.Object.Pine7;

    bool TreeSite(uint p) => GetObject(p) == Map.Object.None &&
        HexagonTypesInRange(p, Map.Terrain.Grass1, Map.Terrain.Grass2);

    int Scatter(uint centre, int count, int radius)
    {
        radius = Math.Max(2, radius);
        int placed = 0;
        for (int attempt = 0; attempt < 40 * count && placed < count; attempt++)
        {
            uint p = Around(centre, 0, radius);
            if (IsTree(p)) tiles[p].Object = Map.Object.None;
            if (!RockSite(p)) continue;
            tiles[p].Object = (Map.Object)((int)Map.Object.LargeRock + worldStream.Next() % 5);
            placed++;
        }
        return placed;
    }

    uint Around(uint centre, int from, int to)
    {
        while (true)
        {
            uint p = map.PositionAdd(centre, worldStream.Next() % (2 * to + 1) - to, worldStream.Next() % (2 * to + 1) - to);
            int distance = map.Distance(centre, p);
            if (distance >= from && distance <= to) return p;
        }
    }

    // A seam around the nearest free mine site, richest in the middle.
    // Coal is plentiful and gives way to the rarer ores.
    bool Vein(uint near, Map.Minerals mineral, int reach, int room = 12)
    {
        uint best = 0;
        int nearest = reach + 1;
        foreach (uint p in map.Geometry)
        {
            int distance = map.Distance(near, p);
            if (distance >= nearest || !HexagonTypesInRange(p, Map.Terrain.Tundra0, Map.Terrain.Snow0)) continue;
            int free = 0;
            for (uint i = 0; i < 19; i++)
                if (Free(tiles[map.PositionAddSpirally(p, i)].Mineral)) free++;
            if (free >= room) (best, nearest) = (p, distance);
        }
        if (nearest > reach) return false;
        for (uint i = 0; i < 19; i++)
        {
            var tile = tiles[map.PositionAddSpirally(best, i)];
            if (!Free(tile.Mineral) || tile.TypeUp < Map.Terrain.Grass0 || tile.TypeDown < Map.Terrain.Grass0) continue;
            tile.Mineral = mineral;
            tile.ResourceAmount = i == 0 ? 16 : i < 7 ? 12 : 8;
        }
        return true;

        bool Free(Map.Minerals there) => there == Map.Minerals.None || there == Map.Minerals.Coal && mineral != Map.Minerals.Coal;
    }

    internal const int OreReach = 22;

    // The same fair beginning for everybody: open ground, wood, rocks and all ores.
    void Settle(uint home)
    {
        int grove = 0, trees = 0, rocks = 0;
        var ore = new int[8];
        foreach (uint p in map.Geometry)
        {
            int distance = map.Distance(home, p);
            if (distance > OreReach) continue;
            if (distance <= 3 && (IsTree(p) || Map.IsRock(GetObject(p))) || distance <= 6 && IsTree(p) && Roll() < .6)
                tiles[p].Object = Map.Object.None;
            if (distance <= 6 && IsTree(p)) grove++;
            if (distance <= 10 && IsTree(p)) trees++;
            if (distance <= 9 && Map.IsRock(GetObject(p))) rocks++;
            if (distance < OreReach && tiles[p].Mineral != Map.Minerals.None) ore[(int)tiles[p].Mineral] += tiles[p].ResourceAmount;
        }

        // The first lumberjack works at a grove right by the castle.
        for (int attempt = 0; attempt < 80 && grove < 10; attempt++)
        {
            uint centre = Around(home, 6, 6);
            if (!TreeSite(centre)) continue;
            for (uint i = 0; i < 19; i++)
            {
                uint p = map.PositionAddSpirally(centre, i);
                if (map.Distance(home, p) < 5 || !TreeSite(p) || Roll() > .75) continue;
                tiles[p].Object = (Map.Object)((int)Map.Object.Tree0 + (worldStream.Next() & 15));
                trees++;
                if (map.Distance(home, p) <= 6) grove++;
            }
        }
        for (int attempt = 0; attempt < 900 && trees < 34; attempt++)
        {
            uint p = Around(home, 5, 10);
            if (!TreeSite(p) || patches.At(map.PositionColumn(p) / 5.0, map.PositionRow(p) / 5.0) < .45) continue;
            tiles[p].Object = (Map.Object)((int)Map.Object.Tree0 + (worldStream.Next() & 15));
            trees++;
        }
        for (int attempt = 0; attempt < 60 && rocks < 9; attempt++)
        {
            uint quarry = Around(home, 6, 8);
            if (RockSite(quarry)) rocks += Scatter(quarry, 9 - rocks, 2);
        }
        Supply(Map.Minerals.Iron, 160);
        Supply(Map.Minerals.Gold, 100);
        Supply(Map.Minerals.Stone, 60);
        Supply(Map.Minerals.Coal, 240);
        Enrich(IsInWater, 20, 60, 7);

        void Supply(Map.Minerals mineral, int least)
        {
            for (int have = ore[(int)mineral]; have < least && (Vein(home, mineral, OreReach - 2) || Vein(home, mineral, OreReach - 2, 5)); have += 150) { }
            Enrich(p => tiles[p].Mineral == mineral, OreReach - 1, least, 28);
        }

        // Spreads what is still missing over the seams or waters that are there.
        void Enrich(Func<uint, bool> counts, int reach, int least, int most)
        {
            var places = new List<uint>();
            int have = 0;
            foreach (uint p in map.Geometry)
            {
                if (map.Distance(home, p) > reach || !counts(p)) continue;
                places.Add(p);
                have += tiles[p].ResourceAmount;
            }
            for (int level = 1; level <= most && have < least; level++)
                foreach (uint p in places)
                    if (tiles[p].ResourceAmount < level && have < least) { tiles[p].ResourceAmount++; have++; }
        }
    }
}
