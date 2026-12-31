"""Records which methods an iPad needs compiled (Wimpeltal.Web/tablet-*.aotprofile).

Started by Record-Tablet.ps1, which copies the source, builds the copy with a
recorder and plays two games in Chrome with iPad settings:
  record_tablet.py patch <copy of the source>
  record_tablet.py play <package of the copy> <folder for the profiles>
The recording build is never shipped."""
import base64
import gzip
import re
import sys
import time
from pathlib import Path

import harness

IPAD = dict(has_touch=True, viewport=dict(width=1133, height=744), locale="de",
    user_agent="Mozilla/5.0 (iPad; CPU OS 17_0 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148")
WEAK = ("localStorage.setItem('wimpeltal.productionGuideSeen','1');"
    "Object.defineProperty(navigator,'deviceMemory',{value:2});Object.defineProperty(navigator,'hardwareConcurrency',{value:2});")
LATE = harness.ROOT / "Wimpeltal.Test/Fixtures/late-game.save.gz"
STORE = """async()=>{const s=new Uint8Array(await(await fetch('__fixture')).arrayBuffer());
    const {withSaves}=await import('./storage.js');await withSaves('readwrite',t=>{t.put(s,'Late.save')})}"""
PAN = """async step=>{for(let i=0;i<300;i++){if(step)callGame('MultiplayerStep',-1,'4');
    callGame('TouchPan',i<150?7:-7,i<150?3:-3);await new Promise(r=>setTimeout(r,30))}}"""


def patch(copy):
    def edit(name, before, after):
        path = Path(copy) / "Wimpeltal.Web" / name
        text = path.read_text("utf-8-sig").replace("\r\n", "\n")
        assert text.count(before) == 1, (name, before)
        path.write_text(text.replace(before, after), "utf-8")
    quiet = "    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n"
    edit("Program.cs", "    [JSInvokable]\n    public static bool EditingText()", "    static byte[] profile;\n" +
        quiet + "    public static void StopProfile() { }\n" +
        quiet + """    public static void DumpProfile(ref byte buf, int len, string extra)
    {
        if (len > 0) profile = System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref buf, len).ToArray();
    }
    [JSInvokable]
    public static byte[] TakeProfile()
    {
        byte none = 0;
        DumpProfile(ref none, 0, null);
        StopProfile();
        return profile ?? [];
    }

    [JSInvokable]
    public static bool EditingText()""")
    line = "                    loadAllSatelliteResources: true,\n"
    edit("wwwroot/index.html", line, line + '                    aotProfilerOptions: { writeAt: "Wimpeltal.Web.BrowserGame::StopProfile",'
        ' sendTo: "Wimpeltal.Web.BrowserGame::DumpProfile" },\n')
    line = "    <TrimMode>partial</TrimMode>\n"
    edit("Wimpeltal.Web.csproj", line, line + "    <WasmProfilers>aot;</WasmProfilers>\n    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>\n")


def play(browser, url, solo):
    page = browser.new_page(**IPAD)
    page.set_default_timeout(900000)
    guard = harness.Guard(page)
    page.add_init_script(WEAK)
    page.route("**/__fixture", lambda route: route.fulfill(body=gzip.decompress(LATE.read_bytes())))
    page.goto(url + "game-config.json")
    page.evaluate(STORE)
    page.goto(url, wait_until="domcontentloaded")
    call = "window.callGame=(...a)=>DotNet.invokeMethod('Wimpeltal.Web',...a);0"
    if solo:
        page.locator("#front-menu [data-menu=load]").click()
        page.locator('[data-slot="Late"]').click()
        page.locator("#game-hud").wait_for()
        page.evaluate(call)
        page.wait_for_timeout(20000)
        for key in ("stats", "military", "map"):
            page.locator(f"[data-hud={key}]").click()
            page.wait_for_timeout(2500)
            if key != "map":
                page.keyboard.press("Escape")
                page.wait_for_timeout(500)
        page.evaluate(PAN, False)
        page.locator("[data-hud=fast]").click()
        page.wait_for_timeout(240000)
    else:
        rules = int(re.search(r"CurrentRuleset = (\d+);", (harness.ROOT / "Wimpeltal.Core/OnlineMatch.cs").read_text("utf-8-sig"))[1])
        page.locator("[data-menu=new]").click()
        page.locator("#touch-start").wait_for(state="attached")
        page.wait_for_function("performance.getEntriesByName('wimpeltal-world').length > 0")
        page.evaluate(call)
        page.evaluate("""rules=>{const n=3;
            if(!callGame('MultiplayerStartCoop',0,'8667715887436237',n,n,5,Array(2*n).fill(20),Array(n).fill(30),rules))throw Error('No match');
            for(const [i,s] of callGame('MultiplayerDigest').sites.entries())callGame('MultiplayerStep',i,JSON.stringify([1,s]))}""", rules)
        for _ in range(45):
            page.evaluate("callGame('MultiplayerStep',-1,'2000')")
            page.wait_for_timeout(60)
        page.evaluate(PAN, True)
    data = base64.b64decode(page.evaluate("""async()=>{const b=await DotNet.invokeMethodAsync('Wimpeltal.Web','TakeProfile');
        let s='';for(let i=0;i<b.length;i+=30000)s+=String.fromCharCode(...b.subarray(i,i+30000));return btoa(s)}"""))
    assert len(data) > 500_000, len(data)
    guard.check("recording")
    page.close()
    return data


if __name__ == "__main__":
    if sys.argv[1] == "patch":
        patch(sys.argv[2])
    else:
        from playwright.sync_api import sync_playwright
        out = Path(sys.argv[3])
        with harness.package_url(sys.argv[2]) as url, sync_playwright() as pw:
            for name in ("solo", "coop"):
                begin = time.time()
                with harness.browser(pw, "chrome", swiftshader=True) as browser:
                    data = play(browser, url, name == "solo")
                (out / f"tablet-{name}.aotprofile").write_bytes(data)
                print(f"tablet-{name}.aotprofile: {len(data)} bytes, {time.time() - begin:.0f} s", flush=True)
