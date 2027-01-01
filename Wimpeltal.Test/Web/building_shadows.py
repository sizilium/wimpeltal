"""Check the castle shadow strip in Mission 1 using an isolated browser profile.

Run with Python and Playwright, passing the release URL and screenshot directory.
"""

import argparse
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


# Read the real instance buffer only while sampling the centred castle. A
# six-vertex draw elsewhere (terrain, UI, trees) must not satisfy this check.
PROBE = """
localStorage.setItem("wimpeltal.productionGuideSeen", "1");
localStorage.setItem("wimpeltal.graphics", "high");
const gl2 = WebGL2RenderingContext.prototype;
const draw = gl2.drawArraysInstanced;
gl2.drawArraysInstanced = function(mode, first, vertices, instances) {
    const probe = window.castleProbe;
    if (probe && !probe.result && this.canvas.id === "game" &&
        mode === this.TRIANGLE_STRIP && instances && this.getParameter(this.DEPTH_FUNC) === this.LESS) {
        // BrowserLayer.DrawItem consists of four vec4 attributes. The resident
        // VAO can reference a different buffer from the current upload target.
        const buffer = this.getVertexAttrib(0, this.VERTEX_ATTRIB_ARRAY_BUFFER_BINDING);
        const previous = this.getParameter(this.COPY_READ_BUFFER_BINDING);
        const data = new Float32Array(instances * 16);
        this.bindBuffer(this.COPY_READ_BUFFER, buffer);
        try { this.getBufferSubData(this.COPY_READ_BUFFER, 0, data); }
        finally { this.bindBuffer(this.COPY_READ_BUFFER, previous); }
        for (let i = 0; i < data.length; i += 16) {
            const width = Math.abs(data[i+8]), height = data[i+9];
            if (width !== 68 || height !== 109) continue;
            const scale = data[i+2] / width;
            // Wheel steps can get lost on a busy machine: accept the last zoom levels.
            if (scale < probe.scale - .01 || scale > probe.scale * 1.25) continue;
            if (Math.abs(data[i] + 26*scale - 480) > 12 ||
                Math.abs(data[i+1] + height*scale - 320) > 36) continue;
            probe.result = {vertices, scale, width, height, front: data[i+12], depth: data[i+15]};
            break;
        }
    }
    return draw.call(this, mode, first, vertices, instances);
};
"""


def capture(page, output, name):
    q = page.locator
    canvas = q("#game")
    q("#front-menu").wait_for(timeout=65000)
    print(name, q("#version").inner_text(), flush=True)
    assert page.evaluate("localStorage.getItem('wimpeltal.graphics')") == "high"
    q("#front-menu [data-menu=missions]").click()
    q("#setup-less:disabled").wait_for()
    q("#touch-start").click()
    q("#game-hud").wait_for(timeout=60000)
    page.wait_for_function("DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',480,290) === 'BuildCastle'")
    canvas.click(position={"x": 480, "y": 290})
    q("#founding-deposits").wait_for()
    q("[data-hud=build]").click()
    q("#game-hud[data-castle=true]").wait_for()
    if q("[data-hud=sites]").get_attribute("aria-pressed") == "true":
        q("[data-hud=sites]").click()
    q("[data-hud=fast]").click()
    page.wait_for_timeout(4200)
    q("[data-hud=pause]").click()
    q("[data-hud=pause][aria-pressed=true]").wait_for()

    def sample(label, scale):
        page.mouse.move(3, 300)
        assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','HudAction','home')")
        page.wait_for_function("DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',480,320) === 'Castle'")
        page.evaluate("scale => { window.castleProbe = {scale}; }", scale)
        page.wait_for_function("window.castleProbe.result")
        result = page.evaluate("window.castleProbe.result")
        print(name, label, result, flush=True)
        page.screenshot(path=output / f"{name}-{label}.png")
        return result

    normal = sample("normal", 1)
    canvas.hover(position={"x": 480, "y": 320})
    for _ in range(12):
        page.mouse.wheel(0, -110)
        page.wait_for_timeout(90)
    zoom = sample("max", 2.5)
    # Move the selection ring clear of the gate for the close-up.
    canvas.click(position={"x": 200, "y": 380})
    page.mouse.move(3, 300)
    page.wait_for_timeout(330)
    page.screenshot(path=output / f"{name}-castle.png", clip={"x": 300, "y": 0, "width": 430, "height": 430})
    assert normal["vertices"] == zoom["vertices"] == 6, (normal, zoom)
    assert normal["depth"] == zoom["depth"] == 13, (normal, zoom)
    assert 102 <= normal["front"] == zoom["front"] <= 109, (normal, zoom)
    assert canvas.evaluate("c => c.getContext('webgl2').getError() === 0")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("url")
    parser.add_argument("output", type=Path)
    parser.add_argument("browsers", nargs="*", default=["chrome", "firefox"])
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    names = harness.browsers(args.browsers, supported=("chrome", "firefox", "webkit"),
                             reason="the shadow probe reads WebGL2 buffers; not verified in WebKit")
    with harness.package_url(args.url) as url, sync_playwright() as pw:
        for name in names:
          with harness.browser(pw, name) as browser:
            page = browser.new_page(viewport={"width": 960, "height": 640}, device_scale_factor=2, locale="de-CH")
            page.set_default_timeout(16000)
            watch = harness.Guard(page)
            page.add_init_script(PROBE)
            try:
                page.goto(harness.diagnose(url), wait_until="domcontentloaded")
                capture(page, args.output, name)
                watch.check(name)
            except Exception:
                page.screenshot(path=args.output / f"{name}-failure.png")
                print(watch.problems(), flush=True)
                raise


if __name__ == "__main__":
    main()
