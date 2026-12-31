using Asset = Wimpeltal.Data.Data.Resource;
using Wimpeltal.Data;
using Wimpeltal.Render;

namespace Wimpeltal.Web;

internal sealed partial class WebAssets : IFishSplashSource
{
    const uint MenuSurface = 0x26372d;
    const uint MenuInset = 0x1b2b25;

    public override Sprite CreateFishJumpFrame(Sprite fish, int frame)
    {
        const int size = RenderFishJump.FrameSize;
        // Rotate the original painted fish before sampling at atlas density.
        var pixels = BrowserInterop.FishFrame(size * 4, RenderFishJump.Pitch(frame) + Math.PI / 5);
        if (pixels.Length == 0)
            return RenderFishJump.CreateFrame(fish, frame, (fish.Width - 1) / 2.0, (fish.Height - 1) / 2.0, Math.PI / 5, .54);
        var result = new Art(size, size);
        result.ApplyPainting(0, 0, size * 4, size * 4, pixels, null, false, false, 4);
        return result;
    }

    public Sprite CreateFishSplashFrame(int frame)
    {
        const int width = RenderFishJump.SplashWidth, height = RenderFishJump.SplashHeight;
        const int density = 4;
        double age = (double)frame / RenderFishJump.SplashFrameCount;
        const double sprayScale = .75;
        var pixels = new byte[width * height * density * density * 4];
        for (int y = 0; y < height * density; y++)
        for (int x = 0; x < width * density; x++)
        {
            double dx = ((x + .5) / density - width / 2.0) / sprayScale;
            double dy = ((y + .5) / density - RenderFishJump.SplashWaterline) / sprayScale;
            double distance = Math.Sqrt(dx * dx + dy * dy * 6);
            double Ring(double radius) => Math.Clamp(1 - Math.Abs(distance - radius) / 1.15, 0, 1);
            double ripple = Math.Max(Ring(2.5 + 11 * age), .48 * Ring(1 + 8 * age));
            double light = ripple * (1 - age) * (dy >= 0 ? .91 : .67);

            // Droplets launch from the impact point and fall back through the waterline.
            for (int drop = 0; drop < 5; drop++)
            {
                double flight = (age + .05) / (.45 + .07 * (drop % 3));
                if (flight >= 1) continue;
                double outward = dx - (drop - 2) * (1.25 + 4.3 * flight);
                double vertical = dy + 4 * (4.2 + .8 * (drop % 3)) * flight * (1 - flight);
                double radius = (drop is 1 or 3 ? .78 : 1.02) * (1 - .46 * flight);
                light = Math.Max(light, Math.Clamp((radius - Math.Sqrt(outward * outward + .56 * vertical * vertical)) * 2.4, 0, 1));
            }
            int offset = (y * width * density + x) * 4;
            pixels[offset] = 250;
            pixels[offset + 1] = (byte)(195 + 49 * light);
            pixels[offset + 2] = (byte)(106 + 124 * light);
            pixels[offset + 3] = (byte)(244 * light);
        }
        var result = new Art(width, height);
        result.ApplyPainting(0, 0, width * density, height * density, pixels, null, false, false, density);
        return result;
    }

    Art GameObject(int id)
    {
        if (FlagPickupPose.OnShoulder((Resource.Type)id))
            return Goods(id, FlagPickupPose.GroundWidth, FlagPickupPose.GroundHeight, -FlagPickupPose.GroundWidth / 2, -11);
        if (id <= (int)Resource.Type.MaxValueWithoutFoodGroup || Resource.Goods.IsBowCargo((Resource.Type)id))
            return Goods(id, 14, 12, -7, -7);
        if (id is >= 127 and <= 134 or >= 153 and <= 160)
        {
            int phase = id < 135 ? id - 127 : id - 153;
            var smoke = new Art(18, 22, -8, -21);
            for (int i = 0; i < 3; i++)
            {
                int age = (phase + i * 3) % 8;
                int cx = 7 + age / 2, cy = 19 - age * 2;
                int radius = 1 + age / 3;
                smoke.Ellipse(cx, cy, radius + 1, radius, 0x998c79);
                smoke.Ellipse(cx, cy - 1, radius, radius, 0xddd5bb);
            }
            return smoke;
        }
        if (id is 151 or 152)
        {
            var lift = new Art(10, 19, -5, -1);
            lift.Line(5, 0, 5, 16, Wood);
            if (id == 151)
            {
                lift.Rect(1, 12, 8, 6, 0x543725);
                lift.Rect(2, 13, 6, 4, PaleWood);
                lift.Line(1, 15, 8, 15, 0x776451);
            }
            return lift;
        }
        if (id is >= 161 and <= 172)
        {
            return Pig(id - 161);
        }
        if (id is >= 173 and <= 180)
        {
            var hull = new Art(19, 10);
            int height = 6 + (id - 173) * 2;
            Paint(hull, 9, (int)Resource.Type.Boat, area: (0, 20 - height, 38, height));
            return hull;
        }
        if (id is >= 181 and <= 196)
        {
            var banner = new Art(12, 13);
            ReadOnlySpan<uint> colors = [0x4cafa1, 0xe0b545, 0xd67832, 0xb73b32];
            Paint(banner, 10, 1 + (id - 181) % 4 / 2, team: colors[(id - 181) / 4],
                area: (0, 0, 20 + (id % 2) * 3, 26));
            return banner;
        }
        if (id is >= 197 and <= 200)
        {
            var flash = new Art(14, 14, -7, -7);
            Symbol(flash, "spark", 7, 7, 6 - (id - 197), Brass);
            flash.Ellipse(7, 7, 2, 2, Linen);
            return flash;
        }
        if (id is >= 135 and < 151)
        {
            var flame = new Art(14, 18, -7, -14);
            int lean = id % 4 - 1;
            flame.Triangle(0x992f38, (0, 16), (6 + lean, 1), (14, 16));
            flame.Triangle(0xf68e3c, (2, 16), (6 + lean, 4), (12, 16));
            flame.Triangle(0xffdb69, (4, 16), (8, 10), (11, 16));
            return flame;
        }

        if (id is >= 31 and <= 51)
            return BuildMarker(id);
        var art = new Art(16, 16, -8, -13);
        Symbol(art, id % 5 == 0 ? "spark" : "dot", 8, 8, 5, Brass);
        return art;
    }

    Art Goods(int id, int w, int h, int x = 0, int y = 0)
    {
        var art = new Art(w, h, x, y);
        if (FlagPickupPose.OnShoulder((Resource.Type)id) || id == (int)Resource.Type.GoldBar || id == (int)Resource.Type.Shield && w == 14)
            return ProjectedGood((Resource.Type)id, -1, 0, w, h, x, y);
        if (id is (int)Resource.Type.Bow or (int)Resource.Type.ArrowBundle)
        {
            Paint(art, 24, id - (int)Resource.Type.Bow + 1, area: (0, 0, 2 * w, 2 * h));
            return art;
        }
        if (id == (int)Resource.Type.Beer)
        {
            int size = Math.Min(w, h) - 2;
            Paint(art, 21, 2, area: (w - size, h - size, 2 * size, 2 * size));
            return art;
        }
        if ((uint)id < 26)
        {
            int sheet = id == (int)Resource.Type.Shield ? 10 : 9;
            int cell = id == (int)Resource.Type.Shield ? 8 : id;
            int inset = (Resource.Type)id is Resource.Type.Fish or Resource.Type.Boat or Resource.Type.Bread ? 5 : 2;
            if (Paint(art, sheet, cell, area: (2, inset, 2 * (w - 2), 2 * (h - inset))))
                return art;
        }
        int cx = w / 2, cy = h / 2, radius = Math.Min(w, h) / 2 - 2;
        uint[] colors = [0x83c3be, 0xce907f, 0xb35645, 0xe7be68, 0xd9cdac, 0xd39851, 0x996447,
            0xe0b279, 0x52969b, 0xb5b5aa, 0x9d634a, 0x9fb9bb, 0x536368, 0xcca54b, 0xf2cb5e];
        if (id == 0)
        {
            art.Ellipse(cx + 1, cy, radius, Math.Max(2, radius - 1), Ink);
            art.Ellipse(cx + 1, cy, radius - 1, Math.Max(1, radius - 2), colors[0]);
            art.Triangle(colors[0], (0, cy - 3), (0, cy + 4), (cx, cy));
            art.Dot(cx + radius, cy - 1, Linen);
        }
        else if (id == 6 || id == 7 || id == 11 || id == 14)
        {
            uint color = colors[id];
            art.Line(cx - radius, cy + 2, cx + radius, cy - 2, Ink, 6);
            art.Line(cx - radius, cy + 2, cx + radius, cy - 2, color, 4);
            art.Line(cx - radius, cy + 1, cx + radius, cy - 3, Shade(color, 28));
        }
        else if (id >= colors.Length)
        {
            string[] tools = ["pick", "hammer", "line", "blade", "blade", "hammer", "saw", "pick", "line", "blade", "shield"];
            Symbol(art, tools[(id - colors.Length) % tools.Length], cx, cy, radius, Brass);
        }
        else
        {
            uint color = colors[id];
            art.Ellipse(cx, cy, radius, Math.Max(2, radius - 1), Ink);
            art.Ellipse(cx, cy, radius - 1, Math.Max(1, radius - 2), color);
            art.Line(cx - 1, cy - 2, cx + 1, cy - 2, Shade(color, 32));
        }
        return art;
    }

    Art InterfaceSprite(Asset resource, int id) => resource switch
    {
        Asset.Icon => Icon(id),
        Asset.PanelButton => Panel(id),
        Asset.FrameTop => SetupFrame(id),
        Asset.FramePopup => PopupFrame(id),
        Asset.FrameBottom => PanelFrame(id),
        Asset.FrameSplit => Plate(16, 16, MenuSurface),
        Asset.ArtBox => Illustration(112, 120, id),
        Asset.ArtFlag => Illustration(32, 40, id),
        Asset.ArtLandscape or Asset.CreditsBg or Asset.Logo => Illustration(320, 160, id),
        Asset.Font or Asset.FontShadow => LegacyGlyph(id, resource == Asset.FontShadow),
        Asset.Indicator => Plate(8, 8, Night),
        _ => Plate(16, 16, Night)
    };

    static Art SetupFrame(int id)
    {
        var art = id <= 1 ? Plate(16, 200, MenuSurface) : Plate(320, 8, MenuSurface);
        if (id <= 1)
        {
            int x = id == 0 ? 4 : 11;
            art.Line(x, 4, x, 195, 0xb89462);
            foreach (int y in new[] { 4, 195 })
            {
                art.Line(x, y, id == 0 ? 15 : 0, y, 0xb89462);
                art.Ellipse(x, y, 2, 2, 0x805531);
                art.Ellipse(x, y, 1, 1, Brass);
            }
        }
        else
            art.Line(0, 4, 319, 4, 0xb89462);
        return art;
    }

    static Art PopupFrame(int id)
    {
        bool horizontal = id <= 1;
        var art = new Art(horizontal ? 144 : 8, id == 0 ? 9 : id == 1 ? 7 : 144);
        art.Rect(0, 0, (int)art.Width, (int)art.Height, MenuSurface);
        const uint trim = 0xb89462;
        if (horizontal)
        {
            int y = id == 0 ? 2 : 4;
            art.Line(2, y, 141, y, trim);
            foreach (int x in new[] { 2, 141 })
            {
                art.Line(x, y, x, id == 0 ? 8 : 0, trim);
                art.Dot(x, y, Linen);
                art.Dot(x == 2 ? 3 : 140, 3, Brass);
            }
        }
        else
            art.Line(id == 2 ? 2 : 5, 0, id == 2 ? 2 : 5, 143, trim);
        return art;
    }

    Art PanelFrame(int id) => id switch
    {
        6 => Plate(40, 40, MenuSurface),
        0 or 1 => Plate(8, 40, MenuSurface),
        2 or 3 => Chip(8, 12, "letter", id == 2 ? Brass : 0x758680),
        4 or 5 => Chip(8, 10, "return", Brass),
        >= 7 and <= 16 => Plate(32, 4, MenuSurface),
        _ => Plate(16, 40, MenuSurface)
    };

    Art Panel(int id)
    {
        int starredButton = id >= 17 ? (id - 17) % 8 : -1;
        int baseId = starredButton switch
        {
            0 => 3, 1 => 4, 2 => 10, 3 => 12, 4 => 14, 5 => 16, 6 => 2, 7 => 8,
            _ => id
        };
        string symbol = baseId switch
        {
            1 => "flag", 2 or 23 => "pick", 3 or 4 or 17 or 18 => "home", 5 => "castle",
            6 or 7 or 15 => "cross", 8 or 24 => "road", 9 or 10 or 19 => "map",
            11 or 12 or 20 => "chart", 13 or 14 or 21 => "gear",
            16 or 22 => "pick", _ => "hammer"
        };
        uint tint = baseId is 0 or 7 or 9 or 11 or 13 ? 0x758680u : Brass;
        var button = Chip(32, 32, symbol, tint);
        if (starredButton >= 0)
            button.ApplyPainting(0, 0, 128, 128, BrowserInterop.ControlPixels(32, 32, "star", 0, (id - 17) / 8),
                null, true, false, 4);
        return button;
    }

    Art Icon(int id)
    {
        if (id >= CustomSprites.AlternatePortraitBase + 9 && id <= CustomSprites.AlternatePortraitBase + 33)
            return ProfessionPortrait(id - (int)CustomSprites.AlternatePortraitBase, 14);
        if (id is >= 0x09 and <= 0x21)
            return ProfessionPortrait(id);
        // Both the inventory and the flag inspection use the contiguous 0x22 resource series.
        if (id is >= 0x22 and <= 0x3b)
            return Goods(id - 0x22, 16, 16);
        if (id is >= 78 and <= 87)
            return LegacyGlyph(id - 78 + 29, false);
        // Some GUI controls specify their quad size directly. Providing a
        // 16x16 fallback for those would sample neighbouring atlas cells.
        if (id == 236)
        {
            var track = Plate(64, 8, MenuSurface);
            track.Rect(6, 1, 52, 6, 0x957444);
            track.Rect(7, 2, 50, 4, MenuInset);
            return track;
        }
        if (id is >= 230 and <= 235 or 298 or 299)
        {
            string[] items = ["food", "planks", "coal", "shield", "hammer", "flag", "blade", "castle"];
            int slot = id >= 298 ? id - 292 : id - 230;
            var button = Chip(32, 32, items[slot], Brass);
            if (slot < 3)
                Paint(button, 9, slot == 0 ? 5 : slot == 1 ? 7 : 12, area: (6, 6, 52, 52), keepExisting: true);
            return button;
        }
        if (id is >= 241 and <= 250)
        {
            var count = new Art(16, 8);
            Symbol(count, "plus", 3, 4, 3, Brass);
            if (id == 250)
                Symbol(count, "plus", 11, 4, 3, Brass);
            else
                count.Blit(LegacyGlyph(id - 240 + 29, false), 16, 0);
            return count;
        }
        if (id is >= 213 and <= 215)
        {
            if (id != 215) return LegacyGlyph(id == 213 ? 30 : 20, false); // 1K+
            var more = new Art(8, 8);
            Symbol(more, "plus", 3, 4, 3, Brass);
            return more;
        }
        if (id is 296 or 297)
        {
            var modes = Plate(40, 48, MenuInset);
            modes.Blit(id == 296 ? Goods((int)Resource.Type.Plank, 16, 16) : ProfessionPortrait(9), 2, 32);
            Symbol(modes, "down", 27, 8, 5, Brass);
            Symbol(modes, "minus", 27, 24, 5, Linen);
            Symbol(modes, "up", 27, 40, 5, Brass);
            return modes;
        }
        if (id is >= 216 and <= 219 or >= 226 and <= 229)
        {
            int distance = id % 10 - 6;
            var icon = Chip(32, 32, "castle", Brass);
            int edge = 6 + distance * 6;
            icon.Rect(4, 28, 24, 2, MenuInset);
            icon.Rect(edge - 2, 28, 5, 2, distance == 0 ? 0xe38164u : Brass);
            return icon;
        }
        if (id is 251 or 252)
            return Plate(80, 8, 0x405344);
        if (id is >= 253 and <= 255)
            return Plate(8, 64, 0x405344);
        if (id == CustomSprites.BeerIconIndex) return Goods((int)Resource.Type.Beer, 16, 16);
        if (id == CustomSprites.ArenaAwayIconIndex)
            return Chip(16, 16, "flag", 0x93b1a1);
        if (id is >= 290 and <= 294)
            return Paper(40, 8, id - 290);
        if (id is 129 or 131 or >= 310 and <= 317)
            return Paper(16, 16, id % 3);
        if (id is >= 138 and <= 163)
            return Goods(id - 138, 16, 16);
        if (id is >= 0xa4 and <= 0xbb or 0xd4)
            return ProductionLink(id);
        if (id is >= 0xbc and <= 0xd3)
            return StockGauge(id);
        if (id is >= 268 and <= 281 or >= 600 and <= 605)
            return Portrait(id);
        if (id == 282)
            return Plate(24, 64, Night);
        if (id is 259 or 287)
            return Chip(24, 16, id == 259 ? "check" : "cross", Brass);
        if (id == 308)
            return Chip(8, 16, "return", Brass);
        if (id == 265)
            return Chip(40, 32, "map", Brass);
        if (id is >= 260 and <= 267)
        {
            string[] icons = ["castle", "book", "globe", "flag", "shield", "map", "play", "gear"];
            return Chip(32, 32, icons[id - 260], Brass);
        }
        return id switch
        {
            0 => Chip(16, 16, "map", Brass),
            1 => Chip(16, 16, "flag", Brass),
            2 => Chip(16, 16, "globe", Brass),
            3 or 4 => Chip(16, 16, "road", id == 3 ? Brass : 0x758680),
            5 or 6 or 305 or 306 => Chip(16, 16, "castle", id == 6 ? 0x758680 : Brass),
            7 or 8 => Chip(16, 16, "grid", id == 7 ? Brass : 0x758680),
            91 or 92 => Chip(16, 16, id == 91 ? "plus" : "minus", Brass),
            222 => Chip(16, 16, "blade", Brass),
            224 => Chip(16, 16, "book", Brass),
            295 => Chip(16, 16, "return", Brass),
            300 => Chip(32, 32, "shield", Brass),
            301 => Chip(32, 32, "return", Brass),
            302 => Chip(32, 32, "blade", Brass),
            303 or 304 => ProfessionPortrait(id == 303 ? 33 : 29),
            60 => Chip(16, 16, "cross", 0xe38f6b),
            220 => Chip(16, 16, "minus", 0x92a99b),
            221 => Chip(16, 16, "plus", 0x9ccc9e),
            288 => Chip(16, 16, "check", 0x9ccc9e),
            61 => Chip(16, 16, "return", Brass),
            237 or 238 => Chip(16, 16, "up", Brass),
            239 or 240 => Chip(16, 16, "down", Brass),
            93 => Chip(16, 16, "book", Linen),
            _ => Chip(16, 16, (id % 6) switch
            {
                0 => "home", 1 => "book", 2 => "flag", 3 => "chart", 4 => "saw", _ => "shield"
            }, id % 2 == 0 ? Brass : 0x9ac7b8)
        };
    }

    Art ProfessionPortrait(int id, int sheet = 15)
    {
        var art = new Art(16, 16);
        Paint(art, sheet, id - 9, area: (1, 1, 30, 30));
        return art;
    }

    static Art ProductionLink(int id)
    {
        bool vertical = id is 0xb0 or 0xb1 or 0xb2 or 0xb3 or 0xb4 or 0xb5 or 0xb6 or 0xd4;
        var link = new Art(16, vertical ? 8 : 16);
        const uint line = 0xd0ac6c;
        if (vertical)
        {
            link.Line(8, 0, 8, 7, line);
            if (id is 0xb1 or 0xb6)
                link.Triangle(line, (5, 3), (11, 3), (8, 7));
        }
        else
        {
            bool left = id == 0xae;
            int y = id is 0xaa or 0xac or 0xae or 0xa5 or 0xa7 or 0xbb ? 4 : 8;
            link.Line(0, y, 15, y, line);
            int tip = left ? 1 : 14;
            int tail = left ? 5 : 10;
            link.Triangle(line, (tip, y), (tail, y - 3), (tail, y + 3));
        }
        return link;
    }

    static Art StockGauge(int id)
    {
        var art = new Art(16, 16);
        int level = id >= 0xc8 ? id - 0xc8 : id - 0xbc;
        bool inactive = level == 11;
        uint fill = id >= 0xc8 ? 0x86c9afu : 0xf0bd6eu;
        art.Rect(0, 4, 16, 8, 0x14241d);
        art.Rect(1, 5, 14, 6, 0x53634e);
        art.Rect(2, 6, 12, 4, 0x29392f);
        int width = (12 * level + 5) / 10;
        if (!inactive && width > 0)
        {
            art.Rect(2, 6, width, 4, fill);
            art.Rect(2, 9, width, 1, Shade(fill, -34));
        }
        else if (inactive)
            art.Line(6, 8, 9, 8, 0x839184);
        return art;
    }

    Art Portrait(int id)
    {

        int cell = id switch
        {
            >= 268 and <= 280 => id - 268,
            >= 600 and <= 602 => 11,
            >= 603 and <= 605 => 12,
            _ => 15
        };
        int teamIndex = id switch
        {
            279 or 603 => 0,
            280 or 600 => 1,
            601 or 604 => 2,
            602 or 605 => 3,
            _ => -1
        };
        var tint = teamIndex >= 0 ? PlayerInfo.PlayerColors[teamIndex] : null;
        uint? team = tint == null ? null : (uint)(tint.Red << 16 | tint.Green << 8 | tint.Blue);
        var art = Control(32, 64, "portrait", (int?)team ?? -1);
        Paint(art, 12, cell, team: team, area: (4, 28, 56, 59), keepExisting: true);
        return art;
    }

    static Art Illustration(int w, int h, int id)
    {
        var art = new Art(w, h);
        art.Rect(0, 0, w, h, 0xa9c4ae);
        art.Ellipse(w * 3 / 4, h / 4, w / 12, h / 12, Linen);
        art.Triangle(0x577d70, (0, h), (w / 4, h / 4), (w, h));
        art.Triangle(0x3b6658, (w / 4, h), (w * 2 / 3, h / 3), (w, h));
        Symbol(art, id % 2 == 0 ? "castle" : "flag", w / 2, h * 2 / 3, Math.Min(w, h) / 7, Brass);
        return art;
    }

    static Art Paper(int w, int h, int variation)
    {
        var art = new Art(w, h);
        art.Rect(0, 0, w, h, Shade(0x25392e, variation % 3 - 1));
        return art;
    }

    static Art Plate(int w, int h, uint color)
    {
        var art = new Art(w, h);
        for (int y = 0; y < h; y++)
            art.Line(0, y, w - 1, y, Shade(color, 16 - 26 * y / Math.Max(1, h - 1)));
        art.Line(0, 0, w - 1, 0, Shade(color, 22));
        art.Line(0, h - 1, w - 1, h - 1, Shade(color, -10));
        return art;
    }

    static Art Control(int w, int h, string icon, int color)
    {
        var art = new Art(w, h);
        art.ApplyPainting(0, 0, w * 4, h * 4, BrowserInterop.ControlPixels(w, h, icon, color, 0),
            null, false, false, 4);
        return art;
    }

    Art Chip(int w, int h, string icon, uint color)
    {
        var art = Control(w, h, icon, (int)color);
        (int sheet, int cell) = icon switch
        {
            "home" or "hammer" => (5, 0), "road" => (5, 1), "pick" => (5, 2), "map" => (5, 3),
            "chart" => (5, 4), "gear" => (5, 5), "play" => (5, 6), "book" => (5, 7), "flag" => (5, 8),
            "letter" => (7, 0), "return" => (7, 1), "castle" => (7, 2), "globe" => (7, 3),
            "shield" or "blade" => (7, 4), "saw" => (7, 5),
            _ => (-1, -1)
        };
        int side = Math.Min(w, h) - (w >= 16 ? 6 : 2);
        if (side >= 6 && cell >= 0)
            Paint(art, sheet, cell, area: (w - side, h - side, side * 2, side * 2),
                keepExisting: true, muted: color == 0x758680);
        return art;
    }

    static void Symbol(Art art, string icon, int x, int y, int s, uint color)
    {
        int half = Math.Max(1, s / 2);
        void Line(int a, int b, int c, int d, int width = 1) => art.Line(x + a, y + b, x + c, y + d, color, width);
        void Box(int a, int b, int w, int h) => art.Rect(x + a, y + b, w, h, color);
        void Tri((int X,int Y) a, (int X,int Y) b, (int X,int Y) c) =>
            art.Triangle(color, (x + a.X, y + a.Y), (x + b.X, y + b.Y), (x + c.X, y + c.Y));
        switch (icon)
        {
            case "play": Tri((-half, -s), (-half, s), (s, 0)); break;
            case "grid":
                for (int i = -half; i <= half; i += half)
                {
                    Line(-s, i, s, i);
                    Line(i, -s, i, s);
                }
                break;
            case "up": Tri((-s, half), (s, half), (0, -half)); break;
            case "down": Tri((-s, -half), (s, -half), (0, half)); break;
            case "cross": Line(-half, -half, half, half, 2); Line(half, -half, -half, half, 2); break;
            case "minus": Line(-half, 0, half, 0, 2); break;
            case "plus": Line(-half, 0, half, 0, 2); Line(0, -half, 0, half, 2); break;
            case "flag": Line(-half, -s, -half, s, 2); Tri((-half, -s), (s, -half), (-half, 0)); break;
            case "home": Tri((-s, 0), (0, -s), (s, 0)); Box(-half, 1, 2 * half + 1, s - 1); break;
            case "castle":
                Box(-s, -half, 2 * s + 1, s + half); Box(-s, -s, half, half + 1);
                Box(-half / 2, -s, half, half + 1); Box(s - half + 1, -s, half, half + 1);
                art.Rect(x - 1, y + 1, 3, s, Night);
                break;
            case "shield":
                Box(-s, -half, 2 * s, half + 1); Tri((-s, 0), (s, 0), (0, s)); break;
            case "gear":
                art.Ellipse(x, y, half + 1, half + 1, color);
                Line(-s, 0, s, 0, 2); Line(0, -s, 0, s, 2);
                Line(-half - 1, -half - 1, half + 1, half + 1, 2); Line(half + 1, -half - 1, -half - 1, half + 1, 2);
                art.Ellipse(x, y, Math.Max(1, half / 2), Math.Max(1, half / 2), Night);
                break;
            case "book":
            case "map":
            case "letter":
                Box(-s, -half, 2 * s, s);
                art.Line(x, y - half + 1, x, y + half - 1, Night);
                art.Line(x - s + 1, y + 1, x - 1, y - 1, Night);
                art.Line(x + 1, y - 1, x + s - 1, y + 1, Night);
                break;
            case "chart":
                Box(-s, 0, half, s); Box(-half / 2, -half, half, s + half);
                Box(half, -s, half, 2 * s); break;
            case "globe":
                art.Ellipse(x, y, s, s, color);
                art.Line(x - s + 1, y, x + s - 1, y, Night);
                art.Line(x, y - s + 1, x, y + s - 1, Night);
                break;
            case "check": Line(-s, 0, -half, half, 2); Line(-half, half, s, -s, 2); break;
            case "return": Line(-half, 0, s, 0, 2); Tri((-s, 0), (0, -half), (0, half)); break;
            case "hammer":
            case "pick": Line(-half, half + 1, half, -half, 2); Line(0, -s, s, 0, 3); break;
            case "blade":
            case "saw": Line(-s, s, s, -s, 2); Line(-half, s, -s, half); break;
            case "road": Line(-s, s, -half, 0, 3); Line(-half, 0, half, 0, 3); Line(half, 0, s, -s, 3); break;
            case "spark": Line(-s, 0, s, 0); Line(0, -s, 0, s); break;
            default: art.Ellipse(x, y, half, half, color); break;
        }
    }

    byte[] menuFont, menuFontShadow;

    Art LegacyGlyph(int id, bool shadow)
    {
        var sheet = shadow ? (menuFontShadow ??= BrowserInterop.SmallFont(true))
            : (menuFont ??= BrowserInterop.SmallFont(false));
        var art = new Art(8, 8);
        const int size = 32, rowBytes = size * 4;
        int menuGlyphCount = sheet.Length / (size * rowBytes);
        var pixels = new byte[size * rowBytes];
        for (int y = 0; y < size; y++)
            sheet.AsSpan((y * menuGlyphCount + id) * rowBytes, rowBytes)
                .CopyTo(pixels.AsSpan(y * rowBytes, rowBytes));
        art.ApplyPainting(0, 0, size, size, pixels, null, false, false, 4);
        return art;
    }
}
