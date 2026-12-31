using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets : ILoggingMotion
{
    const uint LogFrameStart = 49000;
    const int CutsPerTree = 6;

    internal const uint Birch = LogFrameStart + 32, Sandstone = Birch + 8, LargeSandstone = Sandstone + 8;
    // A tile keeps its species from sapling to stump and across save/load.
    internal static bool BirchAt(uint tile) => (unchecked(tile * 2654435761u) >> 16) % 3 == 0;

    static bool SandstoneAt(uint tile) => (unchecked(tile * 2246822519u) >> 30) == 0;

    uint ILoggingMotion.LandscapeFrame(uint source, uint tile) => source switch
    {
        < 8 when BirchAt(tile) => Birch,
        96 when BirchAt(tile) => Birch + 1,
        >= 90 and <= 93 when BirchAt(tile) => Birch + 2 + source - 90,
        63 when SandstoneAt(tile) => LargeSandstone,
        >= 64 and <= 71 when SandstoneAt(tile) => Sandstone + source - 64,
        _ => source
    };

    void AddLogFrames(TextureAtlasManager atlas)
    {
        var tree = new Art(26, 36, -13, -33);
        Paint(tree, 20, 0, area: (4, 0, 44, 66));
        atlas.AddSprite(Layer.Objects, Birch, tree);
        var young = new Art(14, 17, -7, -14);
        Paint(young, 20, 0, area: (4, 0, 20, 28));
        atlas.AddSprite(Layer.Objects, Birch + 1, young);
        for (int i = 0; i < 4; i++)
            atlas.AddSprite(Layer.Objects, Birch + 2 + (uint)i, Landscape(620 + i, 42, 40, -8, -34));
        for (int i = 0; i < 8; i++)
        {
            var (w, h) = RockSize(64 + i);
            atlas.AddSprite(Layer.Objects, Sandstone + (uint)i, Landscape(630 + i, w, h, -w / 2, 4 - h));
        }
        atlas.AddSprite(Layer.Objects, LargeSandstone, LargeRock(true));
        atlas.AddSprite(Layer.Objects, LogFrameStart + 18, Landscape(618, 42, 40, -8, -34));
        // Six successive cuts per species, pine, broadleaf, then birch.
        for (int i = 0; i < 3 * CutsPerTree; ++i)
            atlas.AddSprite(Layer.Objects, LogFrameStart + (uint)i, Landscape(600 + i, 42, 40, -8, -34));
    }

    uint ILoggingMotion.LogFrame(uint source, Serf worker, uint tile)
    {
        if (source is 88 or 93)
            return OutdoorWorkPose.LiftingLog(worker) ? LogFrameStart + 18 : source;
        if (OutdoorWorkPose.At(worker.SerfState, worker.Animation, worker.AnimationDuration, worker.Counter) is not { } pose)
            return source;
        int cuts = pose.CompletedCuts(worker.Index);
        bool birch = source != 86 && BirchAt(tile);
        int offset = source == 86 ? 0 : birch ? 2 * CutsPerTree : CutsPerTree;
        return cuts == 0 ? (birch ? Birch + 3 : source) : LogFrameStart + (uint)(offset + cuts - 1);
    }

    Art MapObject(int id, uint team)
    {
        if (id is >= 128 and < 144)
        {
            int phase = id % 4;
            int fold = phase switch { 0 => 0, 1 => 1, 2 => 0, _ => -1 };
            int tip = id % 4 < 2 ? 15 : 14;
            var flag = new Art(16, 18, -3, -15);
            flag.Ellipse(3, 16, 2, 1, 0x72654a);
            flag.Rect(2, 1, 3, 15, 0x493826);
            flag.Line(3, 2, 3, 15, 0xd0a16a);
            flag.Triangle(0x473d35, (4, 2), (10, 3 + fold), (4, 12));
            flag.Triangle(0x473d35, (10, 3 + fold), (tip + 1, 4 + fold), (4, 12));
            flag.Triangle(team, (4, 3), (10, 4 + fold), (4, 11));
            flag.Triangle(Shade(team, -34), (10, 4 + fold), (tip, 5 + fold), (4, 11));
            flag.Triangle(Shade(team, 50), (4, 3), (10, 4 + fold), (5, 5));
            flag.Line(3, 3, 3, 4, Linen);
            flag.Dot(3, 10, Linen);
            flag.Dot(3, 1, Brass);
            int clothWidth = phase switch { 0 => 19, 1 => 23, 2 => 25, _ => 21 };
            Paint(flag, 10, phase < 2 ? 1 : 2, team: team, area: (4, 0, clothWidth, 34));
            return flag;
        }
        if (id >= 144)
            return BuildingArt(id);

        if (id < 24 || id is 95 or 96)
            return Tree(id);
        if (id is 75 or 89 or 94)
            return Landscape(id, 8, 6, -4, -4);
        if (id is >= 85 and <= 94)
            return Landscape(id, 42, 40, -8, -34);
        if (id is >= 97 and <= 103 or >= 113 and <= 118)
            return Landscape(id, 32, 22, -16, -16);
        if (id is >= 104 and <= 112)
            return Landscape(id, 8, 9, -4, -7);
        if (id is 82 or 83 or 84)
            return Landscape(id, 17, 22, -8, -18);
        if (id is 74 or 78 or 79)
            return Landscape(id, 19, 15, -9, -11);
        return Boulder(id);
    }

    Art Tree(int id)
    {
        bool sapling = id is 95 or 96;
        bool conifer = id is >= 8 and < 16 or 95;
        bool palm = id is >= 16 and < 20;
        bool mangrove = id is >= 20 and < 24;
        // The renderer changes the atlas offset without resizing a tree.
        int w = sapling ? 14 : 26;
        int h = sapling ? 17 : 36;
        var tree = new Art(w, h, -w / 2, 3 - h);
        uint green = palm ? 0x85bc32u : conifer ? 0x0f8870u : mangrove ? 0x0f9d83u : 0x55a83au;
        int foot = w / 2;
        int crownX = foot;
        tree.Line(foot, h - 3, crownX, h / 4, Ink, 4);
        tree.Line(foot, h - 3, crownX, h / 4, 0xbf7044, 2);
        tree.Line(foot - 1, h - 4, crownX - 1, h / 3, 0xf0ab65);

        if (palm)
        {
            foreach (int side in new[] { -1, 1 })
            {
                tree.Triangle(0x123e35, (crownX, 4), (crownX + 10 * side, 5), (crownX + 12 * side, 15));
                tree.Triangle(green, (crownX, 6), (crownX + 9 * side, 6), (crownX + 10 * side, 12));
                tree.Line(crownX, 9, crownX + 8 * side, 16, 0x4d9239, 3);
                tree.Line(crownX, 5, crownX + 4 * side, 2, 0xc2db50, 2);
                tree.Line(crownX + 4 * side, 7, crownX + 9 * side, 8, 0xafd643);
            }
            tree.Ellipse(crownX, 10, 2, 2, 0xc68443);
            tree.Dot(crownX - 1, 9, Brass);
        }
        else if (conifer)
        {
            for (int tier = 2; tier >= 0; tier--)
            {
                int y = 1 + tier * (h / 6);
                int span = w / 2 - 3 + tier;
                int b = y + h / 2;
                tree.Triangle(0x123e35, (crownX, y), (crownX - span, b), (crownX + span, b));
                tree.Triangle(0x09674f, (crownX, y + 2), (crownX - span + 2, b - 1), (crownX + span - 1, b - 1));
                tree.Triangle(green, (crownX, y + 2), (crownX - span + 2, b - 2), (crownX + 3, b - 4));
                tree.Triangle(0x45bd88, (crownX - 1, y + 4), (crownX - span + 3, b - 3), (crownX - 1, b - 5));
                tree.Line(crownX - 2, b - 6, crownX + 3, b - 5, 0x2d9f7a);
                if (!sapling)
                    tree.Dot(crownX - span / 2, b - 6, 0x9ada7c);
            }
        }
        else
        {
            if (mangrove)
            {
                tree.Line(foot, h - 10, foot - 6, h - 3, Ink, 2);
                tree.Line(foot, h - 10, foot + 6, h - 4, Ink, 2);
            }
            for (int crown = 0; crown < 3; crown++)
            {
                int cx = crownX + (crown - 1) * (w / 7), cy = h / 3 + (crown == 1 ? -2 : 3);
                int rx = w / 4 + 1, ry = h / 4;
                uint light = mangrove ? 0x43c8a1u : 0x94cc4bu;
                tree.Ellipse(cx, cy, rx, ry, 0x184933);
                tree.Ellipse(cx, cy, rx - 1, ry - 1, mangrove ? 0x147d69u : 0x337c39u);
                tree.Ellipse(cx - 1, cy - 1, rx - 2, Math.Max(1, ry - 2), green);
                tree.Ellipse(cx - 2, cy - 2, Math.Max(1, rx - 3), Math.Max(1, ry / 2), light);
                tree.Line(cx - 2, cy - 3, cx + 1, cy - 4, mangrove ? 0x93e7adu : 0xc7df65u);
                if (!sapling && (id / 8 + crown) % 3 == 0)
                    tree.Dot(cx + 2, cy + 2, 0xf69a60);
            }
        }
        int cell = id switch
        {
            < 8 => 0, < 16 => 1, < 20 => 2, < 24 => 3, 95 => 4, _ => 5
        };
        // Wind is applied to this fixed silhouette in the fragment shader.
        Paint(tree, 6, cell);
        return tree;
    }

    // Stone0..Stone7 occupy atlas slots 64..71. The base stays four pixels
    // below the tile centre so the cutter's pick lands on the same rock face.
    static (int Width, int Height) RockSize(int id) => (32 - (id - 64) * 3, 24 - (id - 64) * 2);

    // Map.Object.LargeRock, slot 63. Stone0 stands unchanged at its foot, so the
    // first cut only takes away the crag behind it.
    static Art LargeRock(bool sandstone) => Landscape(sandstone ? 639 : 638, 36, 27, -19, 4 - 27);

    Art Boulder(int id)
    {
        if (id == 63) return LargeRock(false);
        if (id is < 64 or > 71)
            return new Art(1, 1);
        var (w, h) = RockSize(id);
        var rock = new Art(w, h, -w / 2, 4 - h);
        if (Paint(rock, 6, 6, area: (0, 0, w * 2, h * 2)))
            return rock;

        rock.Triangle(Ink, (0, h - 1), (w / 2, 0), (w - 1, h - 1));
        rock.Triangle(0x527b93, (2, h - 2), (w / 2, 2), (w - 3, h - 2));
        rock.Triangle(0xb9d2d1, (2, h - 2), (w / 2, 2), (w / 2, h / 2));
        return rock;
    }

    static Art Landscape(int id, int width, int height, int x, int y)
    {
        var art = new Art(width, height, x, y);
        var pixels = BrowserInterop.LandscapePixels(id, width, height);
        art.ApplyPainting(0, 0, width * 4, height * 4, pixels, null, false, false, 4);
        return art;
    }

    static Art BuildingArt(int id)
    {
        if (id is 0x90 or 0x91)
            return ConstructionMarker(id == 0x91);
        if (id == CustomSprites.ArenaIndex || id == CustomSprites.ArenaFrameIndex)
            return Arena(id == CustomSprites.ArenaFrameIndex);
        if (id == CustomSprites.ResidenceIndex || id == CustomSprites.ResidenceOccupiedIndex)
            return Residence(id == CustomSprites.ResidenceOccupiedIndex);

        bool castle = id == 0xb2;
        bool fortress = id == 0x98;
        bool frame = id is >= 0xaf and <= 0xbb && !castle || id == 0xc1;
        bool mine = id is >= 0xa3 and <= 0xa6;
        bool mill = id is >= 0xbc and <= 0xbf;
        bool stock = id == 0xc0;
        // Footprints stay on their map tile. Upper floors can extend above
        // the entrance while the neighbouring flag remains clear below it.
        var (w, h) = id switch
        {
            (int)CustomSprites.BreweryIndex => (62, 55), (int)CustomSprites.TavernIndex => (54, 49),
            (int)CustomSprites.MerchantIndex => (44, 40), (int)CustomSprites.MerchantFrameIndex => (40, 31),
            (int)CustomSprites.BowyerIndex => (44, 42),
            0xb2 => (68, 109), 0x98 => (84, 84), 0x9e => (39, 84), 0xab => (37, 40),
            0x9a => (62, 55), 0x9b => (64, 49), 0x9c => (49, 46), 0x9d => (49, 52),
            0xa0 => (70, 34), 0xa1 or 0x9f => (49, 54), 0xa2 => (49, 39),
            0xa3 or 0xa9 => (46, 40), 0xa4 or 0xa5 or 0xa6 => (46, 47),
            0xa7 => (44, 42), 0xa8 or (int)CustomSprites.LumberjackFrameIndex => (44, 34),
            0xaa or (int)CustomSprites.ForesterFrameIndex => (43, 46), 0xae => (50, 43),
            0xc0 => (61, 54), >= 0xbc and <= 0xbf => (48, 60),
            // Match the scaffold to the walls inside the eaves. A shared
            // frame uses the smaller footprint in its group (RenderBuilding).
            0xaf => (80, 61),                     // fortress
            0xb1 or 0xc1 => (60, 39),             // farm, pig pen, warehouse
            0xb3 => (36, 66),                     // tower
            0xb5 => (66, 32),                     // long sawmill
            0xb9 => (44, 31),                     // mines
            0xba => (36, 26),                     // huts, residence, boatyard
            0xbb => (42, 39),                     // mill
            _ => frame ? (47, 39) : (36 + id % 6, 28 + id % 8)
        };
        // The painted gate is 40 % across the castle. Its threshold stays
        // on the entrance path. RoadCurve routes traffic around the side wall.
        var art = new Art(w, h, castle ? -26 : -w / 2, (castle ? 2 : 7) - h);
        if (id is (int)CustomSprites.LumberjackFrameIndex or (int)CustomSprites.ForesterFrameIndex
            or (int)CustomSprites.MerchantFrameIndex or (int)CustomSprites.MerchantIndex or (int)CustomSprites.BowyerIndex) return art;
        if (mill) return art; // Painted together with its rotor in PaintMill.
        if (frame)
            return BuildingScaffold(art, w, h, id);

        uint roof = id switch
        {
            0xa7 or 0xae or 0xc0 => 0x168d99,
            0xaa or 0x9a or 0x9b => 0x559c48,
            0xa0 or 0xa8 or 0xa9 => 0xe0903f,
            0xa1 or 0x9f or 0x9d or 0x99 => 0x556a9d,
            _ => 0xd76c56
        };
        if (mine)
        {
            uint ore = id switch { 0xa3 => 0xc9dbd1, 0xa4 => 0x4d6482, 0xa5 => 0xd57954, _ => 0xf1b942 };
            art.Ellipse(w / 2, h - 9, w / 2 - 2, 8, 0x586e86);
            art.Ellipse(w / 2 - 2, h - 10, w / 2 - 4, 7, 0x7f9b9c);
            art.Ellipse(w / 2, h - 12, 10, 10, Ink);
            art.Ellipse(w / 2, h - 11, 8, 9, PaleWood);
            art.Ellipse(w / 2, h - 9, 5, 8, Night);
            art.Line(w / 2 - 6, h - 16, w / 2 - 5, h - 19, Linen);
            art.Line(6, h - 2, w / 2 - 2, h - 10, Brass);
            art.Line(w - 6, h - 2, w / 2 + 2, h - 10, Brass);
            art.Line(11, h - 5, w - 11, h - 5, Wood, 2);
            art.Rect(2, h - 9, 8, 6, Ink);
            art.Ellipse(6, h - 8, 3, 2, ore);
            art.Dot(5, h - 9, Shade(ore, 36));
            return art;
        }

        if (castle || fortress)
        {
            Tower(3, h / 3, w / 3, h - 6, 0xc2a695);
            Tower(w / 3, 4, w / 3, h - 9, 0xf1cd9b);
            Tower(w * 2 / 3 - 1, h / 4, w / 3 - 1, h - 4, 0xbba599);
            art.Line(w / 2, 0, w / 2, 9, Ink);
            art.Triangle(roof, (w / 2, 0), (w / 2 + 10, 2), (w / 2, 6));
            art.Line(w / 2, 1, w / 2 + 8, 2, Brass);
            art.Line(10, h - 11, w - 11, h - 11, 0xd3ab93, 5);
            art.Line(10, h - 13, w - 11, h - 13, Linen);
            art.Line(10, h - 9, w - 11, h - 9, 0xb58172);
            art.Ellipse(w / 2, h - 7, 6, 8, Ink);
            art.Rect(w / 2 - 4, h - 8, 8, 6, Wood);
            art.Line(w / 2, h - 12, w / 2, h - 3, PaleWood);
        }
        else if (id == 0x9e)
        {
            Tower(8, 8, w - 16, h - 4, 0xdbb38c);
            art.Line(w / 2, 0, w / 2, 14, Ink);
            art.Triangle(roof, (w / 2, 0), (w / 2 + 12, 3), (w / 2, 8));
        }
        else
        {
            int eaves = stock ? h / 3 : h / 2;
            art.Rect(4, eaves, w - 8, h - eaves - 4, Ink);
            art.Rect(6, eaves, w - 15, h - eaves - 6, 0xf8dca4);
            art.Rect(w - 9, eaves, 4, h - eaves - 6, 0xc17c52);
            art.Line(7, h - 6, w - 8, h - 6, 0xb37047, 2);
            art.Line(7, eaves + 2, w - 8, eaves + 2, 0xe69d65);
            art.Line(6, eaves + 3, 6, h - 8, 0xaa5f46);
            art.Line(w - 12, eaves + 1, w - 13, h - 8, 0xaa5f46);
            art.Triangle(Ink, (1, eaves + 2), (w / 2 - 4, 2), (w - 2, eaves - 1));
            art.Triangle(roof, (3, eaves), (w / 2 - 4, 4), (w - 4, eaves - 2));
            art.Triangle(Shade(roof, 31), (3, eaves), (w / 2 - 4, 4), (w / 2 + 2, eaves - 2));
            art.Line(5, eaves - 1, w / 2 - 4, 5, Shade(roof, 42));
            for (int y = 8; y < eaves; y += 3)
            {
                int span = (w / 2 - 8) * (y - 4) / Math.Max(1, eaves - 4);
                int cx = w / 2 - 4;
                art.Line(cx - span + 1, y + 1, cx + span + (y - 4) / 3, y - 1, Shade(roof, -21));
            }
            art.Rect(w / 2 - 3, h - 13, 7, 9, Wood);
            art.Line(w / 2 + 2, h - 11, w / 2 + 2, h - 6, PaleWood);
            art.Rect(8, h - 14, 5, 5, Ink);
            art.Rect(9, h - 13, 2, 2, 0xeab361);
            if (id is 0x99 or 0x9d or 0x9f or 0xa1 or 0xa2)
            {
                art.Rect(w - 13, 2, 6, eaves - 4, Ink);
                art.Rect(w - 12, 3, 3, eaves - 4, 0xb59a7d);
            }
            BuildingTradeSign(art, id, w, h);
        }
        return art;

        void Tower(int x, int y, int width, int end, uint stone)
        {
            art.Rect(x, y + 3, width, end - y, Ink);
            art.Rect(x + 1, y + 4, width - 2, end - y - 2, stone);
            art.Rect(x + width - 5, y + 4, 4, end - y - 2, Shade(stone, -37));
            art.Line(x + 2, y + 7, x + 2, end - 2, Shade(stone, 25));
            for (int b = x; b < x + width - 2; b += 5)
            {
                art.Rect(b, y, 3, 6, stone);
                art.Line(b, y, b + 2, y, Shade(stone, 28));
            }
            for (int course = y + 9; course < end - 12; course += 7)
            {
                int seam = x + 4 + ((course - y) / 7 % 2) * 4;
                art.Line(x + 3, course, x + width - 3, course, Shade(stone, -17));
                art.Line(seam, course, seam, course + 4, Shade(stone, -17));
            }
            art.Ellipse(x + width / 2, y + 13, 2, 4, Night);
            art.Line(x + width / 2, y + 12, x + width / 2, y + 15, 0xd2a166);
            art.Rect(x + width / 2 - 3, end - 10, 6, 12, Wood);
            art.Line(x + 2, end - 13, x + width - 2, end - 13, Shade(stone, -17));
        }
    }

    static Art ConstructionMarker(bool cornerstone) =>
        Landscape(cornerstone ? 145 : 144, 15, 12, -7, -9);

    static Art BuildingScaffold(Art art, int w, int h, int id)
    {
        bool tower = id is 0xaf or 0xb3;
        bool mine = id == 0xb9;
        const int inset = 3;
        int rail = tower ? 4 : mine ? 9 : h / 4;
        int back = h - 14, front = h - 5;
        int left = inset + 1, right = w - inset - 2;
        art.Triangle(0xc29361, (1, h - 10), (w / 2, h - 20), (w - 1, h - 9));
        art.Triangle(0xeaad72, (1, h - 10), (w / 2, h - 2), (w - 1, h - 9));
        Beam(left, back, left + 5, rail - 2);
        Beam(left + 5, rail - 2, right + 2, rail - 1);
        Beam(right + 2, rail - 1, right + 2, back);
        if (tower)
        {
            art.Rect(left, back - 2, right - left, 6, 0x817662);
            for (int x = left + 2; x < right - 2; x += 5)
                art.Rect(x, back - 3, 4, 2, 0xc2b398);
            Beam(left, rail + 6, right, rail + 6);
        }
        else if (mine)
        {
            art.Ellipse(w / 2, back + 3, 6, 5, 0x46443a);
            Beam(w / 2 - 6, back + 5, w / 2 - 3, rail + 4);
            Beam(w / 2 - 3, rail + 4, w / 2 + 5, rail + 4);
        }
        Beam(left, front, left, rail + 1);
        Beam(right, front, right, rail + 1);
        Beam(left, rail + 1, right, rail + 1);
        Beam(left, rail + 3, w / 2 - 2, front - 1);
        Beam(w / 2 + 1, front, right, rail + 3);
        art.Line(left - 1, front - 2, left + 1, front - 2, 0xd8bc85);
        art.Line(right - 1, rail + 2, right + 1, rail + 2, 0xd8bc85);
        return art;

        void Beam(int x1, int y1, int x2, int y2)
        {
            art.Line(x1, y1, x2, y2, 0x54402d, 3);
            art.Line(x1 - 1, y1 - 1, x2 - 1, y2 - 1, 0xc89558);
        }
    }

    static void BuildingTradeSign(Art art, int id, int w, int h)
    {
        int x = w - 12, y = h - 9;
        switch (id)
        {
            case 0xa7:
                art.Ellipse(x - 1, y, 5, 2, 0x9dc5c2);
                art.Triangle(0x9dc5c2, (x + 3, y), (x + 7, y - 3), (x + 7, y + 3));
                art.Dot(x - 3, y, Ink);
                break;
            case 0xae:
                art.Triangle(0x9d7041, (4, y), (w - 4, y - 1), (w / 2, h - 1));
                art.Line(6, y, w - 7, y, Linen, 2);
                break;
            case 0xa8:
            case 0xa0:
                for (int log = 0; log < 3; ++log)
                {
                    int ly = y + log * 2;
                    art.Line(4, ly, 14, ly, Wood, 3);
                    art.Ellipse(5, ly, 2, 1, Linen);
                }
                break;
            case 0xaa:
                art.Line(x, y + 4, x, y - 6, Wood, 2);
                art.Ellipse(x, y - 4, 4, 3, 0x7ea44c);
                break;
            case 0xa9:
                art.Triangle(0xc0c4ba, (3, y + 3), (6, y - 4), (10, y + 2));
                art.Triangle(0x797d73, (8, y + 4), (13, y - 2), (15, y + 4));
                break;
            case 0xc0:
                for (int crate = 0; crate < 3; ++crate)
                {
                    int cx = 5 + crate * 8;
                    art.Rect(cx, y - 3, 7, 8, Wood);
                    art.Rect(cx + 1, y - 2, 5, 6, PaleWood);
                    art.Line(cx + 1, y - 1, cx + 5, y + 3, Wood);
                }
                break;
            case 0x9a:
                for (int grain = 0; grain < 4; ++grain)
                    art.Line(x + grain * 2, y + 3, x + grain * 2 - 2, y - 4, Brass, 2);
                break;
            case 0x9b:
                art.Ellipse(x, y + 1, 6, 3, 0xd0878d);
                art.Ellipse(x + 5, y + 1, 2, 2, 0xf0a5a2);
                art.Dot(x + 5, y, Ink);
                break;
            case 0x9c:
                art.Line(x - 3, y + 2, x + 2, y - 5, Wood, 2);
                art.Rect(x, y - 5, 6, 4, 0xc3c4bb);
                break;
            case 0xa2:
                art.Ellipse(x, y, 5, 3, Brass);
                art.Line(x - 2, y - 1, x, y + 1, Wood);
                break;
            case 0xa1:
            case 0x9f:
                art.Ellipse(x, y, 5, 5, Night);
                art.Ellipse(x, y + 1, 3, 3, id == 0x9f ? 0xf8b650u : 0xea7950u);
                break;
            case 0x99:
            case 0x9d:
                art.Line(x - 4, y + 3, x + 3, y - 4, Brass, 2);
                art.Line(x, y - 4, x + 5, y - 1, 0xc0c8bd, 2);
                break;
        }
    }

    static Art Residence(bool occupied)
    {
        var home = new Art(38, 46, -20, -39);
        home.Rect(5, 13, 25, 16, Ink);
        home.Rect(6, 14, 21, 14, 0xf9db9e);
        home.Rect(23, 14, 6, 14, 0xca8458);
        home.Line(7, 26, 28, 26, 0xe5a36d);
        home.Line(8, 16, 8, 25, 0xffedba);
        home.Line(22, 17, 24, 24, 0xaf704d);
        home.Triangle(Ink, (1, 16), (13, 2), (33, 15));
        home.Triangle(0x337e94, (3, 15), (13, 4), (31, 14));
        home.Triangle(0x376d88, (13, 4), (19, 15), (31, 14));
        home.Triangle(0x579eb1, (3, 15), (13, 4), (18, 14));
        home.Line(6, 13, 14, 6, 0x84b8bf);
        home.Line(8, 12, 25, 11, 0x397287);
        home.Line(12, 9, 19, 8, 0x397287);
        home.Rect(18, 19, 6, 10, Wood);
        home.Line(19, 20, 19, 27, 0xa9664f);
        home.Rect(9, 18, 6, 6, Ink);
        home.Rect(10, 19, 4, 4, occupied ? 0xf8c966u : 0x67777au);
        if (occupied)
        {
            home.Rect(8, 23, 8, 3, Wood);
            home.Ellipse(12, 23, 3, 1, 0x68a348);
            home.Dot(10, 22, 0xff8f76);
            home.Dot(13, 22, 0xfac95c);
        }
        return home;
    }

    static Art Arena(bool scaffold)
    {
        const int center = 37;
        var arena = new Art(70, 49, -23, -35);
        arena.Ellipse(center, 30, 31, 14, Ink);
        arena.Ellipse(center, 28, 29, 13, scaffold ? 0xa17455u : 0xd19573u);
        arena.Ellipse(center, 28, 26, 11, 0xe4a56f);
        arena.Ellipse(center, 27, 24, 9, 0xe9b36e);
        arena.Ellipse(center - 2, 27, 20, 7, 0xf5c98b);
        arena.Line(23, 29, 31, 29, 0xe5a86c);
        arena.Line(45, 31, 49, 31, 0xe8ac71);
        arena.Dot(38, 26, 0xfbe1a6);
        for (int x = 13; x < 62; x += 8)
        {
            int baseY = 24 - (20 - Math.Min(20, Math.Abs(center - x))) / 4;
            arena.Line(x, baseY - 8, x, baseY + 3, Ink, 4);
            arena.Line(x - 1, baseY - 8, x - 1, baseY + 3, PaleWood);
            arena.Dot(x - 1, baseY - 8, Linen);
            if (!scaffold)
                arena.Line(x - 3, baseY - 6, x + 3, baseY - 6, Brass, 2);
        }
        if (scaffold)
        {
            arena.Line(12, 23, 24, 12, Wood, 2);
            arena.Line(49, 12, 61, 23, Wood, 2);
            arena.Line(24, 13, 49, 13, PaleWood, 2);
        }
        else
        {
            arena.Line(11, 21, 22, 15, 0xb55359, 3);
            arena.Line(22, 15, 50, 15, 0xb55359, 3);
            arena.Line(50, 15, 62, 21, 0xb55359, 3);
            arena.Line(22, 14, 50, 14, 0xe4876b);
            arena.Triangle(0xd85d63, (33, 6), (41, 6), (37, 16));
            arena.Triangle(0xf58b76, (33, 6), (37, 6), (37, 15));
            arena.Line(33, 6, 41, 6, Brass, 2);
        }
        arena.Line(27, 42, 46, 42, 0xa16157, 3);
        arena.Line(31, 43, 43, 43, 0xe49c72, 2);
        return arena;
    }

    static Art MapShadow(int id)
    {
        if (id == 63) return Shadow(42, 13, -20, 4 - 13);
        if (id is >= 64 and <= 71)
        {
            var (w, h) = RockSize(id);
            int depth = h / 3 + 2;
            return Shadow(w, depth, 1 - w / 2, 4 - depth);
        }
        if (id is 72 or 73 or 76 or 77 or 80 or 81)
            return new Art(1, 1);
        if (id == CustomSprites.ArenaIndex || id == CustomSprites.ArenaFrameIndex)
            return Shadow(64, 10, -21, 1);
        if (id == CustomSprites.ResidenceIndex || id == CustomSprites.ResidenceOccupiedIndex)
            return Shadow(31, 6, -13, -1);
        if (id is 0x90 or 0x91)
            return Shadow(12, 4, -5, -1);
        if (id < 128)
            return Shadow(id < 24 ? 17 : 13, 5, -5, -3);
        if (id < 144)
            return Shadow(16, 4, -2, -2);
        if (id is (int)CustomSprites.BreweryIndex or (int)CustomSprites.TavernIndex)
            return Shadow(id == CustomSprites.BreweryIndex ? 58 : 66, 8, id == CustomSprites.BreweryIndex ? -27 : -31, -1);
        int width = id switch { 0xb2 => 64, 0x98 => 76, 0x9a or 0x9b or 0xc0 => 58, 0xa0 => 68, 0x9e or 0xab => 34, _ => 40 };
        return Shadow(width, 7, -width / 2 + 2, id == 0xb2 ? -5 : -1);
    }

    static Art Shadow(int width, int height, int x, int y) =>
        Landscape(-1, width, height, x, y);


}



internal static partial class BrowserInterop
{
    [System.Runtime.InteropServices.JavaScript.JSImport("landscapePixels", Module)]
    internal static partial byte[] LandscapePixels(int id, int width, int height);
}
