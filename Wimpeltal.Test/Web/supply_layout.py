"""Verify the six settlement actions after removal of the supply overview.

    py -X utf8 supply_layout.py [screenshot folder]
"""
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness


# Keep the real DOM, CSS and labels. Do not boot WASM or read a saved game.
root = harness.ROOT / "Wimpeltal.Web" / "wwwroot"
markup = (root / "index.html").read_text(encoding="utf-8").split("<script>")[0] + "</body></html>"
out = Path(sys.argv[1]) if len(sys.argv) > 1 else None
if out:
    out.mkdir(parents=True, exist_ok=True)

SETUP = """async () => {
    const {localize} = await import("./language.js");
    const {guideTitle} = await import("./production-guide.js");
    document.querySelector("#setup").hidden = document.querySelector("#front-menu").hidden = true;
    document.documentElement.classList.add("window-fit", "touch-ui");
    const panel = document.querySelector("[data-hub=statistics]");
    document.querySelector("#game-menus").hidden = panel.hidden = false;
    window.checkHub = lang => {
        localize(lang);
        panel.querySelector(".guide-link span").textContent = guideTitle();
        if (document.querySelector("[data-hub=food],[data-action=ShowFoodProductionCycle]"))
            throw Error("Obsolete supply menu");
        const rows = [...panel.querySelectorAll(".hub-cards")];
        if (rows.length !== 2 || rows.some(row => row.children.length !== 3)) throw Error("Unexpected card count");
        for (const button of panel.querySelectorAll(".hub-cards button")) {
            const text = button.querySelector("span");
            if (!text.textContent.trim() || text.scrollWidth > text.clientWidth + 1 ||
                text.scrollHeight > text.clientHeight + 1) throw Error(lang + " " + text.textContent);
        }
    };
}"""

with harness.package_url(str(root)) as url, sync_playwright() as pw:
    for name in ("chrome", "firefox"):
        with harness.browser(pw, name) as browser:
            page = browser.new_page(has_touch=True)
            page.route("**/preview.html", lambda r: r.fulfill(content_type="text/html", body=markup))
            page.goto(url.rstrip("/") + "/preview.html")
            page.evaluate(SETUP)
            panel = page.locator("[data-hub=statistics]:visible")
            for lang in ("fr", "it", "es", "nl", "pt", "sv", "pl", "tr", "en", "de"):
                for w, h in ((320, 568), (568, 320), (390, 844), (1280, 790)):
                    page.set_viewport_size(dict(width=w, height=h))
                    page.evaluate("lang=>checkHub(lang)", lang)
                    if out and lang == "de":
                        panel.screenshot(path=out / f"{name}-settlement-{w}.png")
            print(name, "6 cards, 10 languages, 4 layouts passed", flush=True)
