"""Read and discard real mail at several speeds, plus a shared co-op clock.

python -X utf8 Wimpeltal.Test/Web/mail_speed.py <package> <folder with festival.save>
"""
from pathlib import Path
import sys
import tempfile

from playwright.sync_api import expect, sync_playwright
import harness
from multi_four import player, exchange


def speed(page, state):
    expect(page.locator(f"[data-hud={state}]")).to_have_attribute("aria-pressed", "true", timeout=15000)


def solo(browser, url, folder):
    data = (folder/"festival.save").read_bytes().replace(
        b"[player 0]", b"[player 0]\n  messages = 10,65,0,12,265,0,12,265,0,12,265,0,12,265,0", 1)
    page=browser.new_page(has_touch=True, locale="de-CH")
    q=page.locator
    guard=harness.Guard(page)
    page.route("**/__fixture", lambda r:r.fulfill(body=data))
    page.goto(url+"game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.settings.messages",JSON.stringify({value:3,rev:1}));
        const bytes=new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves}=await import("./storage.js");
        await withSaves("readwrite",store=>store.put(bytes,"Festival.save"));
    }""")
    page.goto(url+"?lang=de",wait_until="domcontentloaded")
    q("[data-menu=load]").tap(timeout=90000)
    q('[data-slot="Festival"]').tap(timeout=90000)
    q("#letter.mission-lesson button").tap(timeout=90000)
    mail=q("[data-hud=messages]")
    letter=q("#letter")
    def close():
        letter.locator("button:last-child").tap()
        letter.wait_for(state="hidden")
    q("[data-hud=pause]").tap()
    mail.tap()
    letter.wait_for()
    close()
    speed(page,"pause")
    q("[data-hud=fast]").tap()
    speed(page,"fast")
    count=int(mail.get_attribute("data-count"))
    mail.click(button="right")
    expect(mail).to_have_attribute("data-count",str(count-1))
    speed(page,"fast")
    mail.tap()
    letter.wait_for()
    close()
    speed(page,"play")
    q("#game").focus()
    page.keyboard.down("Tab")
    speed(page,"fast")
    mail.tap()
    letter.wait_for()
    close()
    speed(page,"play")
    page.wait_for_timeout(450)
    speed(page,"play")
    page.keyboard.up("Tab")
    assert not letter.is_visible()
    q("[data-hud=fast]").tap()
    speed(page,"fast")
    q("#game").press("Tab")
    letter.wait_for()
    close()
    speed(page,"play")
    guard.check("solo")
    print("single player: paused, discard, tap, held Tab and Tab shortcut OK",flush=True)
    page.close()


def coop(browser,url):
    errors=[]
    host,guest=[player(browser,url,i,errors) for i in range(2)]
    exchange(host,"host",host.locator("#mp-create").tap)
    exchange(host,"configure",host.locator("#mp-coop").tap)
    guest.locator("#mp-code").fill(host.locator("#mp-share").input_value())
    exchange(guest,"join",guest.locator("#mp-join").tap)
    expect(host.locator("#mp-players bdi")).to_have_count(2,timeout=10000)
    exchange(host,"start",host.locator("#mp-start").tap)
    def both(state):
        for p in (host,guest):
            speed(p,state)
    def show():
        guest.evaluate("""async()=>{const m=await import('./wimpeltal.js');m.showLetter('Gold','FoundGold')}""")
    both("play")
    host.locator("[data-hud=fast]").tap()
    both("fast")
    show()
    both("play")
    host.locator("[data-hud=pause]").tap()
    both("pause")
    show()
    guest.wait_for_timeout(950)
    both("pause")
    assert not errors,errors
    print("co-op: letter on guest resets host too, pause stays paused",flush=True)


if __name__=="__main__":
    with sync_playwright() as pw,tempfile.TemporaryDirectory() as tmp:
        with harness.serve(Path(sys.argv[1]),sync_db=Path(tmp)/"db") as url,harness.browser(pw,"chrome") as browser:
            solo(browser,url,Path(sys.argv[2]))
            coop(browser,url)
