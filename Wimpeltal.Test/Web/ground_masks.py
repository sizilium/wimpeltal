"""Terrain faces keep their triangular masks at every atlas density.

Each land or water face is a rectangle cut to a triangle by a mask in the tile
atlas. 2.3.79 addressed that mask in logical atlas pixels although the atlas
holds two texels per pixel on all but weak devices: every sample hit an opaque
place, the full rectangles were drawn, and mountains, desert and lakes turned
into a mosaic of squares (reported from an iPhone 16 Pro; a desktop showed the
same). The gate did not notice, because no test looked at the ground of a map
with more than meadow.

2.3.80 went back to the mask addressing of 2.3.78 (interpolated atlas coordinate
times the real texture size), which is right at both atlas densities.

The thin black lines 2.3.79 was after have another cause. On flat ground the
rectangle of the lower face begins exactly where the mask of the upper face
ends. Where a pixel centre lies exactly on that edge (single rows at
fractional zoom levels), the rasteriser moves the corners onto its own fine
grid and may not draw the lower face there at all, while the upper face reads
.004 of a texel past its last row: a black line one display pixel high and a
face wide (measured by colouring the dropped fragments). Since 2.3.80 every
ground face reaches a sixteenth of a pixel past its top and left edge and reads
its first row or column there (reach, maskBox, groundMask in wimpeltal.js). The
second part of this test pinches the map in small steps at one place and looks
for stripes of exactly black canvas between bright ground; the first build of
2.3.80 without the reach showed them on the desktop in three of 32 views
(Chrome on an NVIDIA card through Direct3D 11). The search only hits where an edge lies exactly on a pixel
centre, which depends on window size, start zoom and graphics card: after a
change to one of them, check with a package without the reach that it still
turns red. It does not see dots or lines on dark ground.

Weak devices (2.3.81, reported from an iPad): when the atlas holds one texel per
pixel, the masks are reduced from their double density by averaging four fine
texels, so every face edge is partly transparent. Two partly covering faces
left the black canvas showing through: fine dashed lines along every triangle
edge of sand, rock and snow, and single open points at corners of the meadow.
Since 2.3.81 a ground face owns a mask texel from a quarter coverage on
(groundOwns in wimpeltal.js). The profile asserts that the atlas really is at
one texel per pixel (density reported with each atlas upload), else it would
prove nothing. The check sees any ground point that the faces do not
fully cover, on any ground colour: it draws every view twice, once on a black
and once on a white canvas (the clear colour is switched through a wrapper of
WebGL's clear), and counts points that become lighter by the same amount in
all three colours. A covered point does not change; 2.3.80 showed 5,000 to
12,000 such points per view in the weak tablet profile and none in the others.

The test loads the checked-in save of an older game (mountains, desert, lakes),
visits fixed map tiles in a desktop and a phone layout and reads the canvas
itself. It counts picture points on exactly vertical colour edges that stay in
one column for ten rows: a correct map has almost none (diagonal face edges,
soft shores), the mosaic has them everywhere (measured per 10,000 points:
correct 0 to 4, mosaic up to 71).

py ground_masks.py <url|package folder> <format-1 save> <screenshot folder> [chrome|firefox|webkit ...]
"""
import base64
from io import BytesIO
from pathlib import Path
import os
import sys
import numpy as np
from PIL import Image
from playwright.sync_api import sync_playwright
import harness

SAFARI = ("Mozilla/5.0 (iPhone; CPU iPhone OS 26_0 like Mac OS X) AppleWebKit/605.1.15 "
          "Version/26.0 Mobile/15E148 Safari/604.1")
IPAD = ("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) "
        "Version/26.0 Safari/605.1.15")
PROFILES = {
    "desktop": dict(viewport={"width": 1280, "height": 800}, device_scale_factor=1),
    "phone": dict(viewport={"width": 402, "height": 874}, device_scale_factor=3, has_touch=True, user_agent=SAFARI),
    # An iPad as Safari reports it (desktop user agent, touch), on a device the budget counts as weak:
    # the atlas then holds one texel per pixel.
    "tablet-weak": dict(viewport={"width": 1180, "height": 820}, device_scale_factor=2, has_touch=True, user_agent=IPAD),
}
WEAK = ("Object.defineProperty(Navigator.prototype,'deviceMemory',{get:()=>2});"
        "Object.defineProperty(Navigator.prototype,'hardwareConcurrency',{get:()=>2});"
        "Object.defineProperty(Navigator.prototype,'maxTouchPoints',{get:()=>5});"
        # Record the atlas uploads (the game reports them to its diagnostics, which only ?diagnose loads).
        "window.__atlases=[];window.wimpeltalDiagnostics=new Proxy({},{get:(_,k)=>k==='atlas'?"
        "((w,h,d)=>window.__atlases.push([w,h,d])):()=>{}});")
# The canvas is cleared in the colour of window.__clear when set; the game's own colour is black.
CLEAR = """(() => { const p = WebGL2RenderingContext.prototype, clear = p.clear, colour = p.clearColor;
    p.clear = function (mask) { if (window.__clear) colour.apply(this, window.__clear); return clear.call(this, mask); }; })();"""
# Places of the save with mountains, desert and lakes in view.
TILES = [(38, 32), (8, 8), (20, 12), (12, 40), (56, 56), (36, 60)]
LIMIT = 12      # straight edge points per 10,000; correct 0 to 4, mosaic 15 to 71 where terrain is in view
TERRAIN = 8     # per cent of water, rock or sand a view needs to count as evidence
# Thin black lines: place, pinch steps of 2.1 per cent and two map positions per step.
# 2.3.80a drew lines in four of these views on the desktop and in two on the phone.
SWEEP, STEPS, PINCH = (8, 8), 16, 1.021
SHIFT = (9, 7)  # a second map position per step with another sub-pixel phase; moved back afterwards
GROUND = 30     # per cent of bright ground a view needs, else it proves nothing
RENDERER = """() => { const gl = document.createElement("canvas").getContext("webgl2");
    const info = gl && gl.getExtension("WEBGL_debug_renderer_info");
    return info ? gl.getParameter(info.UNMASKED_RENDERER_WEBGL) : "unknown"; }"""

CANVAS = """() => new Promise(done => {
    const canvas = document.querySelector("canvas");
    let best = "", frames = 0;
    // The drawing buffer is only readable in the frame that painted it.
    const step = () => {
        const url = canvas.toDataURL("image/png");
        if (url.length > best.length) best = url;
        if (++frames < 40) requestAnimationFrame(step); else done(best);
    };
    // A paused game rests between frames (still-picture.js). Wake it, so that it
    // paints first in the next frame and this reading follows.
    document.dispatchEvent(new Event("visibilitychange"));
    requestAnimationFrame(step);
})"""


def measure(png):
    """Straight vertical edge points per 10,000 and the share of water, rock and sand in per cent."""
    rgb = np.asarray(Image.open(BytesIO(png)).convert("RGB"), dtype=int)
    edge = np.abs(rgb[:, 1:] - rgb[:, :-1]).sum(axis=2) > 45
    lone = edge[:, 1:-1] & ~edge[:, :-2] & ~edge[:, 2:]
    runs = np.cumsum(lone, axis=0)
    straight = ((runs[10:] - runs[:-10]) == 10).sum()
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    water = (b > g + 15) & (b > r + 40)
    rock = (abs(r - g) < 14) & (abs(g - b) < 22) & (r > 70)
    sand = (r > 170) & (r > g + 25) & (g > b + 40)
    return 1e4 * straight / lone.size, 100 * (water | rock | sand).mean()


def lines(png, most=6, run=10):
    """Points of level black stripes at most `most` pixels thick between bright ground, `run` or more in
    a row, and the share of bright ground in per cent."""
    light = np.asarray(Image.open(BytesIO(png)).convert("RGB"), dtype=int).sum(axis=2)
    total = 0
    # A gap shows the cleared canvas, exactly black. The darkest painted line,
    # the base of a border stone, sums to 27 and must not count.
    dark, bright = light < 7, light > 150
    height = dark.shape[0]
    for thick in range(1, most + 1):
        body = np.ones((height - thick - 1, dark.shape[1]), bool)
        for k in range(thick):
            body &= dark[1 + k:height - thick + k]
        stripe = body & bright[:height - thick - 1] & bright[thick + 1:]
        count = np.cumsum(np.pad(stripe, ((0, 0), (1, 0))), axis=1)
        total += int(((count[:, run:] - count[:, :-run]) == run).sum()) * thick
    return total, 100 * float(bright.mean())


def picture(page):
    return base64.b64decode(page.evaluate(CANVAS).split(",", 1)[1])


def cleared(page, colour):
    # Let the game paint a few frames in the new clear colour before reading,
    # so no frame from before the switch is taken.
    page.evaluate("c => { window.__clear = c; }", colour)
    page.wait_for_timeout(250)


def uncovered(page):
    """Ground points the faces do not fully cover: the view on a black and on a white canvas."""
    cleared(page, [0, 0, 0, 1])
    black = picture(page)
    cleared(page, [1, 1, 1, 1])
    white = picture(page)
    cleared(page, [0, 0, 0, 1])
    a, b = (np.asarray(Image.open(BytesIO(png)).convert("RGB"), dtype=int) for png in (black, white))
    rise = b - a
    # The game is paused; a moving sprite does not lighten all three colours alike.
    points = (rise.min(axis=2) >= 12) & (rise.max(axis=2) - rise.min(axis=2) <= 8)
    return int(points.sum()), black, b, points


def show(out, label, white, points):
    marked = white.copy()
    marked[points] = (255, 0, 255)
    Image.fromarray(marked.astype(np.uint8)).save(out / f"{label}-open.png")


def sweep(page, name, profile, out):
    """A pixel centre on the boundary between two mask texels must not fall between two ground faces."""
    q = page.locator
    q("[data-hud=map]").click()
    q("#minimap").wait_for()
    assert page.evaluate("([x,y])=>DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',x,y)", list(SWEEP))
    page.wait_for_timeout(350)
    q("[data-hud=map]").click()
    page.wait_for_timeout(500)
    pan = "([x,y])=>DotNet.invokeMethod('Wimpeltal.Web','TouchPan',x,y)"
    found, before = [], None
    for step in range(STEPS):
        if step:
            page.evaluate("f=>DotNet.invokeMethod('Wimpeltal.Web','TouchZoom',201,437,201,437,f)", PINCH)
            page.wait_for_timeout(250)
        for shift in range(2):
            if shift:
                assert page.evaluate(pan, list(SHIFT))
                page.wait_for_timeout(150)
            if profile == "tablet-weak":
                # The black pass already supplies the image for the line test.
                open_points, png, white, marks = uncovered(page)
                if open_points:
                    found.append((step, shift, "open", open_points))
                    show(out, f"{name}-{profile}-{step}-{shift}", white, marks)
            else:
                png = picture(page)
            points, ground = lines(png)
            assert ground >= GROUND, f"{name} {profile}: step {step} shows {ground:.0f} % bright ground, the view proves nothing"
            if not shift:
                # A pinch that the game refused would repeat one view sixteen times.
                assert png != before, f"{name} {profile}: zoom step {step} changed nothing"
                before = png
            if points:
                found.append((step, shift, points))
                (out / f"{name}-{profile}-line-{step}-{shift}.png").write_bytes(png)
        assert page.evaluate(pan, [-SHIFT[0], -SHIFT[1]])
        page.wait_for_timeout(150)
    print(name, profile, "thin black lines or open ground", found or "none", "| graphics:", page.evaluate(RENDERER), flush=True)
    assert not found, f"{name} {profile}: thin black lines or open points in the ground (zoom step, position, points) {found}"


def play(browser, name, profile, url, data, out):
    options = dict(PROFILES[profile])
    if profile == "phone" and name == "chrome":
        options["is_mobile"] = True
    context = browser.new_context(locale="de-CH", **options)
    context.add_init_script(CLEAR)
    if profile == "tablet-weak":
        # Automatic level on a weak device, like the reporting iPad.
        context.add_init_script(WEAK)
    else:
        # The phone runs the middle level like the reporting iPhone; the level must not depend on this PC.
        context.add_init_script("try{localStorage.setItem('wimpeltal.graphics','%s')}catch{}"
                                % ("medium" if profile == "phone" else "high"))
    page = context.new_page()
    guard = harness.Guard(page)
    q = page.locator
    # Seed this profile on the game's origin before starting the engine.
    page.goto(url + "game-config.json")
    page.evaluate("""async encoded => {
        const {withSaves} = await import("./storage.js");
        const bytes = Uint8Array.from(atob(encoded), c => c.charCodeAt(0));
        await withSaves("readwrite", store => store.put(bytes, "Ground.save"));
    }""", base64.b64encode(data).decode())
    page.goto(url, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=180000)
    q("[data-menu=load]").click()
    q('[data-hub=load] button[data-slot="Ground"]').click()
    q("[data-hud=pause]").click()
    if profile == "tablet-weak":
        atlases = page.evaluate("window.__atlases")
        assert atlases and all(a[2] == 1 for a in atlases), \
            f"{name} {profile}: an atlas has more than one texel per pixel {atlases}; the profile no longer tests the reduced masks"
    scores, evidence, open_views = [], 0, []
    for index, (x, y) in enumerate(TILES):
        q("[data-hud=map]").click()
        q("#minimap").wait_for()
        assert page.evaluate("([x,y])=>DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',x,y)", [x, y])
        page.wait_for_timeout(350)
        q("[data-hud=map]").click()
        page.wait_for_timeout(700)
        open_points, png, white, marks = uncovered(page)
        if open_points:
            open_views.append((index, open_points))
            show(out, f"{name}-{profile}-{index}", white, marks)
        straight, terrain = measure(png)
        evidence += terrain >= TERRAIN
        scores.append(round(float(straight), 1))
        if index == 0 or straight >= LIMIT:
            (out / f"{name}-{profile}-{index}.png").write_bytes(png)
    print(name, profile, q("#version").text_content(), "straight edges", scores, "views with terrain", evidence,
          "open ground (view, points)", open_views or "none", flush=True)
    assert evidence >= 3, f"only {evidence} views show water, rock or sand; the save or the places no longer fit"
    assert max(scores) < LIMIT, f"{name} {profile}: terrain faces are drawn as rectangles {scores}"
    assert not open_views, f"{name} {profile}: ground the faces do not cover, canvas shows through (view, points) {open_views}"
    sweep(page, name, profile, out)
    guard.check(f"{name} {profile}")
    context.close()


if __name__ == "__main__":
    if len(sys.argv) < 4:
        harness.fail_usage("ground_masks.py <url|package folder> <format-1 save> <screenshot folder> [chrome|firefox|webkit ...]")
    package, fixture, folder = sys.argv[1:4]
    out = Path(folder)
    out.mkdir(parents=True, exist_ok=True)
    data = Path(fixture).read_bytes()
    with harness.package_url(package) as url, sync_playwright() as p:
        for name in sys.argv[4:] or ("chrome",):
            with harness.browser(p, name) as browser:
                # One profile per row lets the gate run them side by side.
                for profile in [p for p in os.environ.get("WIMPELTAL_GROUND_PROFILE", "").split(",") if p] or PROFILES:
                    play(browser, name, profile, url, data, out)
    print("ground masks passed")
