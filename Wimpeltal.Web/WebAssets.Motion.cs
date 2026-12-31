using System.Runtime.InteropServices.JavaScript;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets : IBuildingMotion
{
    const uint MotionStart = 40000;
    const uint LiftStart = MotionStart + 1000;
    const uint MillStart = MotionStart + 2000;
    internal const uint LandmarkSails = MillStart + MillSteps;
    const uint FlameStart = MotionStart + 3000;
    const uint CastleStart = MotionStart + 4000;
    const uint PigStart = MotionStart + 5000;
    const uint PennantStart = PigStart + PigSteps;
    internal const int FlagFrames = 16;
    internal const uint RoadFlagStart = PennantStart + FlagFrames * Game.PlayerCapacity;
    const uint GuardStart = RoadFlagStart + FlagFrames * Game.PlayerCapacity;
    internal const uint DepotFlagStart = 48000;
    const uint DepotStackStart = DepotFlagStart + FlagFrames * Game.PlayerCapacity;
    const int PigSteps = 128;
    const int MillSteps = 24;

    uint IBuildingMotion.CastleFrame(uint player) => CastleStart + player;

    static int MotionVariant(int tick, uint site) => ((tick >> 6) + (int)(site % 3)) % 3;
    // Whole cycles over the simulation clock wrap. Each mast gets a stable
    // phase and its own cadence, with no per-frame noise or simulation RNG.
    uint Fold(uint tick, uint site, int mast)
    {
        if (!FineTurns) return (tick >> 3 & 3) * 4;
        uint hash = unchecked(site * 2654435761u + (uint)mast * 2246822519u);
        hash ^= hash >> 16;
        return ((tick * (19 + (hash >> 28)) + hash) >> 6) & (FlagFrames - 1);
    }

    uint IBuildingMotion.PennantFrame(uint player, int tick, uint site, int mast) =>
        PennantStart + player * FlagFrames + Fold((uint)tick, site, mast);
    uint IBuildingMotion.RoadFlagFrame(uint player, uint tick, uint site, bool depot) =>
        (depot ? DepotFlagStart : RoadFlagStart) + player * FlagFrames + Fold(tick, site, 3);
    uint IBuildingMotion.DepotStack(int stones) => DepotStackStart + (uint)Math.Clamp(stones, 0, Tribock.Capacity);

    static uint TeamColor(int player)
    {
        var c = PlayerInfo.PlayerColors[player];
        return (uint)(c.Red << 16 | c.Green << 8 | c.Blue);
    }

    internal async Task AddBuildingArtwork(TextureAtlasManager atlases, Func<Task> pause)
    {
        await AddConstructionPlans(atlases, pause);
        AddWatchPosts(atlases);
        standingFigures.Clear();
        await pause();
        AddLogFrames(atlases);
        await pause();
        await AddWorkshops(atlases, pause);
        for (int frame = 0; frame < PigSteps; frame++)
            atlases.AddSprite(Layer.Objects, PigStart + (uint)frame, Pig(frame));
        for (int player = 0; player < Game.PlayerCapacity; ++player)
        {
            await pause();
            var keep = BuildingArt(0xb2);
            Paint(keep, 0, 0, team: TeamColor(player), area: (0, 0, (int)keep.Width * 2, (int)keep.Height * 2));
            atlases.AddSprite(Layer.Buildings, CastleStart + (uint)player, keep);
        }
        for (uint id = 0; id < FlagFrames * Game.PlayerCapacity; id++)
        {
            atlases.AddSprite(Layer.Objects, PennantStart + id, Pennant(id, 12, 13));
            atlases.AddSprite(Layer.Objects, RoadFlagStart + id, Pennant(id, 16, 20));
            atlases.AddSprite(Layer.Objects, DepotFlagStart + id,
                Pennant(id, RenderFlag.DepotWidth, RenderFlag.DepotHeight, true));
        }
        for (int stones = 0; stones <= Tribock.Capacity; ++stones)
        {
            const int w = RenderFlag.StackWidth, h = RenderFlag.StackHeight;
            var rack = new Art(w, h);
            rack.ApplyPainting(0, 0, w * 4, h * 4, BrowserInterop.DepotPixels(w, h, stones), null, false, false, 4);
            atlases.AddSprite(Layer.Objects, DepotStackStart + (uint)stones, rack);
        }
        for (int variant = 0; variant < 3; variant++)
        {
            for (int id = 127; id <= 180; id++)
            {
                Art frame = id switch
                {
                    >= 127 and <= 134 => Plume(id - 127, variant, false),
                    >= 153 and <= 160 => Plume(id - 153, variant, true),
                    >= 173 and <= 180 => Hull(id - 173, variant),
                    _ => null
                };
                if (frame != null)
                    atlases.AddSprite(Layer.Objects, MotionStart + (uint)(variant * 100 + id), frame);
            }
            for (int frame = 0; frame < 16; frame++)
            {
                uint key = (uint)(variant * 16 + frame);
                atlases.AddSprite(Layer.Objects, LiftStart + key, Lift(frame, variant));
                atlases.AddSprite(Layer.Buildings, FlameStart + key, Flame(frame, variant));
            }
        }
        for (int step = 0; step < MillSteps; step++)
        {
            var mill = BuildingArt(0xbc);
            PaintMill(mill, (double)step / MillSteps);
            atlases.AddSprite(Layer.Buildings, MillStart + (uint)step, mill);
        }
        var sails = new Art(44, 44);
        PaintMill(sails, -1);
        atlases.AddSprite(Layer.Buildings, LandmarkSails, sails);
    }

    uint IBuildingMotion.ObjectFrame(uint source, int tick, uint site)
    {
        int variant = MotionVariant(tick, site);
        if (source == 151) return LiftStart + (uint)(variant * 16 + ((tick >> 2) & 15));
        if (source is >= 161 and <= 172) return PigStart + source - 161;
        if (source is >= 127 and <= 134 or >= 153 and <= 180)
            return MotionStart + (uint)(variant * 100) + source;
        return 10000 + source;
    }

    uint IBuildingMotion.FlameFrame(int index, int counter, uint site) =>
        FlameStart + (uint)((counter / 64 + site) % 3 * 16 + index);

    static void PaintMill(Art mill, double phase)
    {
        const int density = 4;
        int width = (int)mill.Width * density, height = (int)mill.Height * density;
        mill.ApplyPainting(0, 0, width, height, BrowserInterop.MillPixels(width, height, phase),
            null, false, false, density);
    }

    uint IBuildingMotion.MillFrame(int tick, uint site)
    {
        // Sail velocity changes with the gust. Each quarter turn joins the next at the same angle.
        double t = (tick & 63) / 64.0;
        double gust = ((tick >> 6) + site) % 3 - 1.0;
        t += gust * .045 * Math.Sin(Math.Tau * t);
        return MillStart + (uint)(t * MillSteps);
    }

    (int X, int Y) IBuildingMotion.Attachment(Building.Type type, int width, int height, bool second)
    {
        // Trace the openings on the cropped masters rather than locating
        // them in map pixels. This also follows changes of scale or gate offset.
        var (u, v) = type switch
        {
            Building.Type.Baker => (.195, .215),
            Building.Type.Brewery => (.792, .031),
            Building.Type.WeaponSmith => (.70, .04),
            Building.Type.GoldSmelter => (.735, .04),
            Building.Type.SteelSmelter => (.525, .06),
            Building.Type.StoneMine => (.45, .59),
            Building.Type.CoalMine => (.425, .54),
            Building.Type.GoldMine => (.43, .55),
            Building.Type.IronMine => (.625, .57),
            Building.Type.Hut => (.50, .125),
            Building.Type.Tower => (.535, .06),
            Building.Type.Fortress => second ? (.835, .18) : (.135, .31),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        return ((int)Math.Round(width * u), (int)Math.Round(height * v));
    }

    internal static HashSet<Position> PlumeOffsets()
    {
        var atlas = TextureAtlasManager.Instance.GetOrCreate(Layer.Objects);
        var offsets = new HashSet<Position>();
        for (uint variant = 0; variant < 3; variant++)
        for (uint frame = 0; frame < 8; frame++)
        {
            uint start = MotionStart + variant * 100 + frame;
            offsets.Add(atlas.GetOffset(start + 127));
            offsets.Add(atlas.GetOffset(start + 153));
        }
        return offsets;
    }

    static Art Plume(int phase, int variant, bool bakery)
    {
        const int width = 18 * 4, height = 22 * 4;
        var art = new Art(18, 22, -8, -21);
        var pixels = new byte[width * height * 4];
        // The column is always fed at the chimney rim. Turbulence and drift
        // grow with height while the puffs fade into the sky.
        for (int y = 0; y < height; ++y)
        {
            double rise = 21.5 - (y + .5) / 4;
            if (rise < 0) continue;
            double t = rise / 21.5;
            double wave = Math.Tau * (rise / 6.0 - phase / 8.0);
            double center = 8 + t * Math.Sin(wave) + (variant - 1) * .85 * t * t;
            double radius = 1.42 + t * 3.65 + .46 * Math.Cos(wave);
            for (int x = 0; x < width; ++x)
            {
                double d = ((x + .5) / 4 - center) / radius;
                double light = Math.Clamp(.55 - .25 * d + .2 * Math.Sin(wave), 0, 1);
                int at = (y * width + x) * 4;
                pixels[at] = (byte)((bakery ? 149 : 98) + 78 * light);
                pixels[at + 1] = (byte)((bakery ? 166 : 92) + 83 * light);
                pixels[at + 2] = (byte)((bakery ? 183 : 86) + 72 * light);
                pixels[at + 3] = (byte)(157 * Math.Pow(1 - t, .69) * Math.Exp(-1.45 * d * d));
            }
        }
        art.ApplyPainting(0, 0, width, height, pixels, null, false, false, 4);
        return art;
    }

    static Art Lift(int phase, int variant)
    {
        var art = new Art(10,19);
        int y = 2 + (int)Math.Round((4.5 + variant / 2.0) * (1 - Math.Cos(Math.Tau * phase / 16)));
        art.Line(5,0,5,y,Wood);
        art.Rect(1,y,8,6,0x512d20);
        art.Rect(2,y+1,6,4,PaleWood);
        art.Line(1,y+2,8,y+2,0x6c6251);
        art.Dot(3,y+1,Linen);
        return art;
    }

    static Art Flame(int frame, int variant)
    {
        var art = new Art(14,18,-7,-14);
        int phase = frame % 8;
        for (int i = 0; i < 3; i++)
        {
            double t = Math.Tau * phase / 8 + i * 2;
            int x = 4 + 3 * i, tip = x + variant - 1 + (int)Math.Round(1.6 * Math.Sin(t));
            int top = (i == 1 ? 4 : 8) + (int)Math.Round(2 * Math.Cos(t)) + (frame / 8) * 2;
            art.Triangle(0xde4722,(x-4,16),(tip,top),(x+3,16));
            art.Triangle(0xff9821,(x-3,16),(tip,top+2),(x+2,16));
            art.Triangle(0xffea76,(x-2,16),(x,top+5),(x+1,16));
        }
        return art;
    }

    uint IBuildingMotion.PigFrame(int pose) => PigStart + (uint)pose;

    static Art Pig(int frame)
    {
        var pig = new Art(11, 8);
        var data = BrowserInterop.WorkshopPixels("Piglet", 11, 8, frame, PigSteps, 0);
        pig.ApplyPainting(data[0] * 4, data[1] * 4, data[2] * 4, data[3] * 4,
            data[4..], null, false, false, 4);
        return pig;
    }

    internal sealed partial class Art
    {
        internal void Shaving(int x, int y, uint color)
        {
            Dot(x, y, color);
            if (ZoomPixels == null || x < 0 || y < 0 || x >= Width || y >= Height) return;
            for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                    Write(ZoomPixels, (int)Width * 4, x * 4 + i, y * 4 + j, color, 255);
        }
    }

    Art Hull(int progress, int variant)
    {
        var hull = new Art(19,10);
        int height = 6 + 2 * progress;
        Paint(hull, 9, (int)Resource.Type.Boat, area:(0,20-height,38,height));
        // Tool shavings fall from the current gunwale. Never move the skids.
        if (progress < 7)
        {
            hull.Shaving(4 + variant * 4, 10 - height / 2 + variant, PaleWood);
            hull.Shaving(5 + variant * 4, 10 - height / 2 + variant, Wood);
        }
        return hull;
    }

    static Art Pennant(uint id, int width, int height, bool depot = false)
    {
        var art = new Art(width,height);
        var pixels = BrowserInterop.PennantPixels(width, height, (int)TeamColor((int)id / FlagFrames),
            id % FlagFrames / (double)FlagFrames, depot);
        art.ApplyPainting(0, 0, width*4, height*4, pixels, null, false, false, 4);
        return art;
    }
}

internal static partial class BrowserInterop
{
    [JSImport("pennantPixels", Module)]
    internal static partial byte[] PennantPixels(int width, int height, int team, double phase, bool depot);
    [JSImport("depotPixels", Module)]
    internal static partial byte[] DepotPixels(int width, int height, int stones);
    [JSImport("millPixels", Module)]
    internal static partial byte[] MillPixels(int width, int height, double phase);
}
