"""Home screen and tab icon of Wimpeltal, from the game's own art: the main castle in
front of the valley of the menu picture. Writes icon-48.png (tab), icon-180.png (iOS
"Add to Home Screen"), icon-192.png, icon-512.png and icon-maskable-512.png (web
manifest; the maskable one keeps the castle inside the safe zone) into wwwroot.
Opaque RGB on purpose: iOS paints transparent pixels black. Test: home_icon.mjs.
usage: py make-home-icon.py [preview.png]   (needs Pillow; run after changing either picture)"""
import sys, pathlib
from PIL import Image, ImageFilter, ImageDraw, ImageEnhance
import numpy
root = str(pathlib.Path(__file__).resolve().parent / "wwwroot"); out = root
scale, cx, cs = 0.865, 700, 640
S = 1024
land = Image.open(root + "/menu-landscape.webp").convert("RGB")
castle = Image.open(root + "/main-castle.webp").convert("RGBA")
# Use the game's alpha crop, excluding faint stray pixels around the plate.
castle = castle.crop(castle.getchannel("A").point(lambda a: 255 if a >= 128 else 0).getbbox())


def less_yellow(image, strength, centre=38, width=16):
    """Take the yellow cast out : yellow and
    yellow-orange lose saturation and turn a little towards neutral stone; the red
    roofs, the greens and the blues stay as they are."""
    rgb = image.convert("RGB")
    h, s, v = [numpy.asarray(c, dtype=numpy.float32) for c in rgb.convert("HSV").split()]
    # PIL hue: 0..255; yellow is about 42, orange 21, the roofs 8..16.
    weight = numpy.clip(1 - numpy.abs(h - centre) / width, 0, 1)
    s = s * (1 - strength * weight)
    h = h - 5 * strength * weight
    out = Image.merge("HSV", [Image.fromarray(numpy.clip(c, 0, 255).astype(numpy.uint8)) for c in (h, s, v)]).convert("RGB")
    if image.mode == "RGBA":
        out.putalpha(image.split()[3])
    return out


# Same limestone palette as the game (WebAssets.Painting and castlePreview).
rgba = numpy.array(castle, dtype=numpy.int32)
r, g, b = rgba[..., 0], rgba[..., 1], rgba[..., 2]
weight = numpy.where((r >= g) & (g > b), numpy.clip(155-r+g, 24, 84), 0)
stone = (r + 2*g + b) // 4
for channel in (r, g, b):
    channel[:] = (channel * (100-weight) + stone * weight) // 100
castle = Image.fromarray(rgba.astype(numpy.uint8))
land = less_yellow(land, 0.7, centre=32, width=22)   # also the orange of the clouds

def icon(castle_scale):
    bg = land.crop((cx, 0, cx + cs, cs)).resize((S, S), Image.LANCZOS)
    bg = bg.filter(ImageFilter.GaussianBlur(5))
    bg = ImageEnhance.Color(bg).enhance(1.08)
    # Darker towards the lower edge and the corners, so the castle stands out.
    shade = Image.new("L", (S, S), 0); d = ImageDraw.Draw(shade)
    for y in range(S):
        d.line([(0, y), (S, y)], fill=int(max(0, (y / S - 0.45)) * 150))
    vignette = Image.radial_gradient("L").resize((S, S))          # 0 centre .. 255 corner
    shade = Image.composite(shade, shade, shade)
    dark = Image.new("RGB", (S, S), (10, 34, 28))
    bg = Image.composite(dark, bg, shade)
    bg = Image.composite(dark, bg, vignette.point(lambda v: int(max(0, v - 150) * 0.9)))
    h = int(S * castle_scale); w = int(68 * h / 109)
    c = castle.resize((w, h), Image.LANCZOS)
    x, y = (S - w) // 2, (S - h) // 2 + int(S * 0.018)
    # Soft ground shadow and a faint dark outline glow.
    canvas = bg.convert("RGBA")
    ground = Image.new("RGBA", (S, S), (0, 0, 0, 0)); g = ImageDraw.Draw(ground)
    g.ellipse([x - w * 0.02, y + h * 0.86, x + w * 1.02, y + h * 1.03], fill=(0, 20, 12, 150))
    canvas.alpha_composite(ground.filter(ImageFilter.GaussianBlur(26)))
    glow = Image.new("RGBA", (S, S), (0, 0, 0, 0)); glow.paste((6, 26, 20, 255), (x, y), c.split()[3])
    glow.putalpha(glow.split()[3].filter(ImageFilter.GaussianBlur(14)).point(lambda v: int(v * 0.55)))
    canvas.alpha_composite(glow)
    canvas.alpha_composite(c, (x, y))
    return canvas.convert("RGB")

full = icon(scale)
for size, name in ((48, "icon-48.png"), (180, "icon-180.png"), (192, "icon-192.png"), (512, "icon-512.png")):
    full.resize((size, size), Image.LANCZOS).save(f"{out}/{name}", optimize=True)
icon(scale * 0.74).resize((512, 512), Image.LANCZOS).save(f"{out}/icon-maskable-512.png", optimize=True)
if len(sys.argv) > 1:
    # Preview: as iOS shows it (rounded mask) at 512 and at 120 px.
    mask = Image.new("L", (S, S), 0); ImageDraw.Draw(mask).rounded_rectangle([0, 0, S, S], radius=int(S * 0.225), fill=255)
    prev = Image.new("RGB", (S + 300, S), (40, 44, 52)); prev.paste(full, (0, 0), mask)
    small = full.resize((120, 120), Image.LANCZOS); prev.paste(small, (S + 90, 200), mask.resize((120, 120)))
    tiny = full.resize((60, 60), Image.LANCZOS); prev.paste(tiny, (S + 120, 420), mask.resize((60, 60)))
    prev.resize(((S + 300) * 5 // 8, S * 5 // 8), Image.LANCZOS).save(sys.argv[1])
