"""Exercise the published HUD without waiting for an AI attack or consuming game mail."""


def check_mail(page, touch=False, cdp=None):
    assert page.locator("#game-hud .hud-main").evaluate(
        "bar => getComputedStyle(bar).borderLeftWidth === '0px'"
    ), "Unexpected divider to the left of Build"
    mail = page.locator("#mail-dock [data-hud=messages]")
    # Keep the real button and handlers. Intercept only mail actions at the
    # engine boundary so that a trailing click after discard is also detected.
    spy = mail.evaluate_handle("""button => {
        const original = window.DotNet, calls = [];
        window.DotNet = {...original, invokeMethod(...args) {
            if (args[1] === "HudAction" && ["messages","discard"].includes(args[2])) {
                calls.push(args[2]);
                return;
            }
            return original.invokeMethod(...args);
        }};
        // The real inbox is empty. A HUD tick disabling this synthetic letter
        // blurs the button synchronously, before a MutationObserver can undo it.
        // Defer those two writes on this one button until the spy is removed.
        const pending = {hidden: button.hidden, disabled: button.disabled};
        for (const key of Object.keys(pending)) {
            button[key] = false;
            Object.defineProperty(button, key, {
                configurable: true, get: () => false, set: value => { pending[key] = value; }
            });
        }
        return {calls, restore() {
            window.DotNet = original;
            for (const [key, value] of Object.entries(pending)) {
                delete button[key];
                button[key] = value;
            }
        }};
    }""")
    try:
        def actions():
            return spy.evaluate("spy => spy.calls.splice(0)")

        if not touch:
            mail.hover()
            for first, second in (("left", "right"), ("right", "left")):
                page.mouse.down(button=first)
                page.mouse.down(button=second)
                page.mouse.up(button=first)
                page.mouse.up(button=second)
                assert actions() == [], "Overlapping mouse clicks must leave mail untouched"
            mail.click(button="right")
            assert actions() == ["discard"]
            mail.press("Delete")
            assert actions() == ["discard"]
            mail.click()
        else:
            for move in (False, True):
                if cdp:
                    box = mail.bounding_box()
                    point = {"x": box["x"] + box["width"]/2, "y": box["y"] + box["height"]/2}
                    def contact(kind, points):
                        cdp.send("Input.dispatchTouchEvent", {"type": kind, "touchPoints": points})
                    contact("touchStart", [point])
                    if move:
                        contact("touchMove", [{**point, "x": point["x"] + 17}])
                    page.wait_for_timeout(620)
                    contact("touchEnd", [])
                else:
                    # Playwright Firefox has taps but no native long-press API.
                    mail.evaluate("""async (b,move) => {
                        const fire = (type,x) => b.dispatchEvent(new PointerEvent(type, {
                            pointerId:5, pointerType:"touch", isPrimary:true, button:0, clientX:x,
                            bubbles:true, cancelable:true
                        }));
                        fire("pointerdown",0);
                        if (move) fire("pointermove",17);
                        await new Promise(done=>setTimeout(done,620));
                        fire("pointerup",move ? 17 : 0);
                        b.dispatchEvent(new MouseEvent("click",{detail:1,bubbles:true}));
                    }""", move)
                page.wait_for_timeout(120)
                assert actions() == ([] if move else ["discard"]), "Drag, hold or follow-up click"
            mail.tap()
        assert actions() == ["messages"], "Normal input must still open mail"
    finally:
        spy.evaluate("spy => spy.restore()")
        spy.dispose()

    # Real Web Animations timing, using synthetic letters to test duration and cancellation.
    page.evaluate("""async () => {
        const {showLetter,markLetter} = await import("./wimpeltal.js");
        const letter=document.querySelector("#letter");
        showLetter("Test","UnderAttack");
        markLetter(480,320,48);
        const marker=document.querySelector(".letter-marker");
        if (marker.hidden || getComputedStyle(marker).pointerEvents !== "none") throw Error("Missing or blocking location marker");
        const pulse=marker.getAnimations({subtree:true}).find(a => a.animationName === "letter-pulse");
        if (pulse?.effect.getTiming().iterations !== 2) throw Error("The marker must pulse exactly twice");
        pulse.finish();
        const start=marker.getBoundingClientRect().x;
        markLetter(500,320,78);
        if (marker.getBoundingClientRect().x === start) throw Error("Stationary location marker");
        if (!marker.isConnected || getComputedStyle(marker,"::before").opacity !== "0")
            throw Error("Moving the view must leave the marker visible without restarting the pulse");
        const top = letter.getBoundingClientRect().top;
        for (const y of [-100, 10000, 320]) {
            markLetter(480,y,48);
            if (letter.getBoundingClientRect().top !== top) throw Error("Reading a letter must survive map scrolling without jumping");
        }
        const first=letter.getAnimations()[0];
        showLetter("Lesedauer ".repeat(20),"UnderAttack");
        if(marker.isConnected) throw Error("Stale location marker");
        markLetter(480,10000,48);
        const upper = letter.getBoundingClientRect().top;
        markLetter(480,0,48);
        if (letter.getBoundingClientRect().top !== upper) throw Error("Letter moved from the top");
        showLetter("Lesedauer ".repeat(20),"UnderAttack");
        markLetter(480,0,48);
        if (letter.getBoundingClientRect().top <= upper) throw Error("New letter did not choose its own edge");
        const second=letter.getAnimations()[0];
        if (first.playState !== "idle" || first.effect.getTiming().delay >= second.effect.getTiming().delay)
            throw Error("A replacement must cancel the previous timeout and allow longer reading");
        letter.querySelector("button").focus();
        if(second.playState !== "paused") throw Error("Focus must suspend dismissal");
        document.getElementById("game").focus();
        if(second.playState !== "running") throw Error("Lost focus must resume dismissal");
        const reason = "Notprogramm aktiv. Bretter oder Steine fehlen.";
        const advice = "Holzfäller, Sägewerk und Steinmetz bauen und verbinden. Nur sie bekommen Baustoffe. " +
            "Liefere Stämme ans Sägewerk. Sobald es fertig ist und der Nachschub eine Spielminute lang reicht, laufen die anderen Baustellen wieder an.";
        showLetter(reason + String.fromCharCode(10) + advice, "EmergencyActive");
        if(letter.querySelector("strong")?.textContent !== reason || letter.scrollWidth>letter.clientWidth+1)
            throw Error("Missing emergency heading or clipped advice");
        letter.scrollTop = letter.scrollHeight;
        const button=letter.querySelector("button").getBoundingClientRect(), card=letter.getBoundingClientRect();
        if(button.top<card.top-1 || button.bottom>card.bottom+1 || button.width<44 || button.height<44)
            throw Error("Emergency dismissal must stay accessible while reading");
        showLetter("Notprogramm beendet.", "EmergencyNeutral");
        if(letter.classList.contains("emergency") || letter.scrollTop) throw Error("Stale emergency layout");
        showLetter("","");
    }""")

def check_mail_position(page):
    page.evaluate("""async () => {
        const {renderHud,showLetter} = await import("./wimpeltal.js");
        const mail = document.querySelector("[data-hud=messages]");
        const draw = (count,reading,back) => renderHud(reading ? [] :
            ["BuildCastle","DestroyInactive","Map","Stats","Settings"],1,0,false,false,
            count,back,false,false,1,-1,reading);
        draw(100,false,false);
        const rect = mail.getBoundingClientRect();
        if (!rect.width) throw Error("Missing inbox");
        for (const n of [99,10,9,1,0]) {
            showLetter("Test "+n,"UnderAttack");
            draw(n,true,true);
            document.querySelector("#letter").classList.add("above-event");
            const r = mail.getBoundingClientRect();
            if (r.x !== rect.x || r.y !== rect.y || r.width !== rect.width ||
                r.height !== rect.height || mail.disabled !== (n===0) ||
                !mail.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)))
                throw Error("Inbox moved or covered at "+n+" "+JSON.stringify([rect,r,
                    document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)?.outerHTML.slice(0,120)]));
        }
        showLetter("","");
        draw(0,false,true);
        if (!mail.hidden) throw Error("Empty inbox");
        renderHud([],1,0,false,false,0,false,false,false,1,-1,false);
    }""")
