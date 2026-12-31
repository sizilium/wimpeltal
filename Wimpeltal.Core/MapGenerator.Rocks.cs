namespace Wimpeltal;

internal partial class ClassicMapGenerator
{
    protected bool RichStone { get; set; }

    // Independent of the rolls for terrain, objects, rivers and players.
    static Random StoneRandom(Random seed)
    {
        var stream = seed ^ new Random(0x726f, 0x636b, 0x6c67);
        // Two zero feedback words would repeat one value forever.
        if ((stream.State[1] | stream.State[2]) == 0) stream.State[2] = 1;
        for (int i = 0; i < 3; i++) stream.Next();
        return stream;
    }

    // Rule 61: half of the biggest rocks hold a ninth stone, small groups add one
    // rock to every eight, and stone seams hold about 15 % more. Nothing else moves.
    void EnrichStone(Random stream)
    {
        int rocks = 0;
        foreach (uint p in map.Geometry)
        {
            var tile = tiles[p];
            if (tile.Mineral == Map.Minerals.Stone && tile.ResourceAmount > 0)
                tile.ResourceAmount += (3 * tile.ResourceAmount + stream.Next() % 20) / 20;
            if (!Map.IsRock(tile.Object)) continue;
            rocks++;
            if (tile.Object == Map.Object.Stone0 && (stream.Next() & 1) == 0) tile.Object = Map.Object.LargeRock;
        }

        int missing = (rocks + 4) / 8;
        for (int attempt = 0; attempt < 400 && missing > 0; attempt++)
        {
            uint centre = ((uint)stream.Next() << 16 | stream.Next()) % map.Geometry.TileCount;
            // Prefer a new outcrop, away from the existing ones.
            if (!RockSite(centre) || attempt < 200 && RockNear(centre)) continue;
            for (int i = 4 + stream.Next() % 5; i > 0 && missing > 0; i--)
            {
                uint p = map.PositionAddSpirally(centre, (uint)stream.Next() % 19);
                int roll = stream.Next() % 9;
                if (!RockSite(p)) continue;
                tiles[p].Object = (Map.Object)((int)Map.Object.LargeRock + roll);
                missing--;
            }
        }

        bool RockNear(uint centre)
        {
            for (uint i = 0; i < 61; i++)
                if (Map.IsRock(GetObject(map.PositionAddSpirally(centre, i)))) return true;
            return false;
        }

        // Open meadow only. As after CleanUp, a walk around the rock stays free.
        bool RockSite(uint p)
        {
            var nw = tiles[map.MoveUpLeft(p)];
            if (tiles[p].Object != Map.Object.None || tiles[p].Mineral != Map.Minerals.None ||
                !Meadow(tiles[p].TypeUp) || !Meadow(tiles[p].TypeDown) || !Meadow(nw.TypeUp) || !Meadow(nw.TypeDown) ||
                !Meadow(tiles[map.MoveLeft(p)].TypeDown) || !Meadow(tiles[map.MoveUp(p)].TypeUp)) return false;
            for (int d = 0; d < 6; d++)
            {
                uint next = map.Move(p, (Direction)d);
                if (IsInWater(next) || Map.MapSpaceFromObject[(int)tiles[next].Object] >= Map.Space.Impassable) return false;
            }
            return true;
        }

        static bool Meadow(Map.Terrain t) => t is Map.Terrain.Grass1 or Map.Terrain.Grass2;
    }
}
