"""Local test provider boundaries, real WSGI service, navigation and profile sync."""
from pathlib import Path
import sys
import tempfile
import html
from urllib.parse import urlsplit, parse_qs
from unittest.mock import patch
from playwright.sync_api import sync_playwright
import harness
from Hosting import sso

target=Path(sys.argv[1])
out=Path(sys.argv[2])
out.mkdir(exist_ok=True,parents=True)
with tempfile.TemporaryDirectory() as tmp, harness.serve(target,sync_db=Path(tmp)/"db") as url, sync_playwright() as pw, \
     patch.object(sso,"available",return_value=list(sso.PROVIDERS)),patch.object(sso,"exchange",return_value="test-account") as exchange:
    for name in sys.argv[3:] or ["chrome","firefox"]:
        exchange.return_value="test-"+name
        with harness.browser(pw,name) as browser:
            def provider(route):
                q=parse_qs(urlsplit(route.request.url).query)
                if "openid.return_to" in q:
                    assert q["openid.realm"] == [url]
                    callback=q["openid.return_to"][0]
                    assert callback.startswith(url+"save-sync?provider=steam&state=")
                    route.fulfill(content_type="text/html",body=f'<script>location.replace("{callback}&openid.mode=id_res")</script>')
                    return
                callback=q["redirect_uri"][0]
                if urlsplit(route.request.url).hostname == "login.microsoftonline.com":
                    assert callback == url+"save-sync" and q["scope"] == ["openid"]
                else:
                    assert callback.startswith(url+"save-sync?provider=")
                state=q["state"][0]
                if "apple" in callback:
                    route.fulfill(content_type="text/html",body=f'<form method="post" action="{html.escape(callback)}"><input name="state" value="{state}"><input name="code" value="example"></form><script>document.forms[0].submit()</script>')
                else:
                    sep = "&" if "?" in callback else "?"
                    route.fulfill(content_type="text/html",body=f'<script>location.replace("{callback}{sep}code=example&state={state}")</script>')
            def device(lang):
                page=browser.new_page(has_touch=True,viewport=dict(width=390,height=844),locale=lang)
                page.set_default_timeout(120000)
                page.route("https://**/*",provider)
                page.goto(url,wait_until="domcontentloaded")
                page.locator("[data-menu=profile]").tap()
                page.locator("[data-provider=google]").wait_for()
                assert page.locator("[data-sync=create]").is_hidden()
                assert page.locator(".save-sync input").is_hidden()
                return page
            def login(page,key):
                before=page.locator("[data-provider="+key+"]")
                if not before.is_visible():
                    page.locator(".save-sync details summary").tap()
                assert before.evaluate("""b => {
                    const icon = getComputedStyle(b, '::before');
                    return icon.backgroundImage.includes('data:image/svg+xml') &&
                           parseFloat(icon.width) >= 20 && b.scrollWidth <= b.clientWidth + 1;
                }""")
                before.tap()
                page.wait_for_function("k=>document.querySelector('[data-provider='+k+']')?.textContent.includes('✓')",arg=key)
                assert not page.locator(".save-sync details").first.evaluate("d=>d.open")
                status = page.locator(".save-sync [role=status]").text_content()
                assert status == "", (name, key, status)
                assert "#" not in page.url
                assert page.locator("#profile-name").input_value()=="Léa Žürich"
                assert "�" not in page.locator(".game-profile").inner_text()
                print(name,key,"passed",flush=True)
                assert page.locator(".profile-auth [data-provider]").count()==1
                assert before.is_disabled()
                if key=="google":
                    assert before.inner_text()=="Mit Google verknüpft ✓"
                    assert before.evaluate("b=>b.scrollWidth<=b.clientWidth+1")
                assert not page.locator("[data-sync=pair],[data-sync=show],.save-sync code").count()

            for key in sso.PROVIDERS:
                a=device("de-CH")
                if key=="google":
                    a.screenshot(path=out/(name+"-providers.png"))
                a.locator("#profile-name").fill("Léa Žürich")
                a.locator(".avatar-picker button").last.tap()
                login(a,key)
                a.evaluate("document.dispatchEvent(new Event('wimpeltal-sync'))")
                if key=="google":
                    # Leave the closed summary at the lower edge. Do not let
                    # Playwright scroll the new actions into view for us.
                    a.set_viewport_size(dict(width=390,height=540))
                    a.locator(".game-profile").evaluate("p=>p.scrollTop=p.scrollHeight")
                a.locator(".save-sync details summary").first.tap()
                assert a.locator(".profile-auth button:disabled").count()==1
                if key=="google":
                    a.wait_for_function("""() => {
                        const d=document.querySelector('.save-sync details[open]');
                        if (!d) return false;
                        const p=d.closest('.game-menu').getBoundingClientRect(), r=d.getBoundingClientRect();
                        return r.top >= p.top && r.bottom <= p.bottom && scrollY === 0;
                    }""", timeout=3500)
                    a.screenshot(path=out/(name+"-linked.png"))
                    more=a.locator(".save-sync details").first
                    nested=a.locator("details.transfer-profile")
                    nested.locator("summary").tap()
                    field=nested.locator("input")
                    field.fill("1234 5678")
                    a.wait_for_function("""() => {
                        const b=document.querySelector('[data-sync=transfer]');
                        const r=b.getBoundingClientRect(), p=b.closest('.game-menu').getBoundingClientRect();
                        return r.height > 0 && r.bottom <= p.bottom && r.top >= p.top;
                    }""", timeout=3500)
                    field.blur()
                    more.locator(":scope > summary").tap()
                    a.wait_for_function("!document.querySelector('.transfer-profile input').value")
                    assert not nested.evaluate("d=>d.open")
                    more.locator(":scope > summary").tap()
                    a.set_viewport_size(dict(width=390,height=844))
                    a.locator("[data-sync=disconnect]").tap()
                    pending=[]
                    a.route("**/save-sync?providers",lambda r:pending.append(r),times=1)
                    with a.expect_request("**/save-sync?providers"):
                        a.locator("[data-sync=cancel]").tap()
                    a.locator(".save-sync.checking-auth").wait_for()
                    assert not a.locator("[data-sync=pair]").is_visible()
                    pending[0].continue_()
                    a.locator("[data-provider=google]:disabled").wait_for()
                    assert not a.locator("[data-sync=show],[data-sync=pair]").count()
                    a.locator(".save-sync details summary").first.tap()
                    a.locator("[data-sync=disconnect]").tap()
                    with a.expect_navigation(wait_until="domcontentloaded"):
                        a.locator("[data-sync=confirm]").tap()
                    a.locator("[data-menu=profile]").tap()
                    a.locator("[data-provider=google]:enabled").wait_for()
                    assert a.locator("[data-provider]:enabled").count()==len(sso.PROVIDERS)
                    assert a.locator("[data-sync=create]").is_hidden()
                    a.locator(".save-sync summary").tap()
                    assert a.locator("[data-sync=create]").is_visible()
                    assert a.locator("[data-sync=join]").is_hidden()
                    a.locator(".save-sync input").fill("1234")
                    a.evaluate("document.dispatchEvent(new Event('wimpeltal-sync'))")
                    # An incomplete or mistyped code says what is wrong, stays readable and never reaches the server.
                    assert a.locator(".save-sync input").get_attribute("type")=="text"
                    status=a.locator(".save-sync [role=status]")
                    posts=[]
                    a.on("request",lambda r:posts.append(r.url) if r.method=="POST" and r.url.endswith("/save-sync") else None)
                    for wrong,part in (("1234","unvollständig"),("ABCD EFGH JKLM NPQR STUV WXY0","Tippfehler")):
                        a.locator(".save-sync input").fill(wrong)
                        assert status.text_content()=="", status.text_content()
                        a.locator("[data-sync=join]").tap()
                        a.wait_for_function("t=>document.querySelector('.save-sync [role=status]').textContent.includes(t)",arg=part)
                        assert a.locator(".save-sync input").input_value()==wrong
                    assert not posts, posts
                    a.locator(".save-sync input").fill("1234 5678")
                    assert a.locator("[data-sync=join]").is_enabled()
                    a.locator(".save-sync summary").tap()
                    a.wait_for_function("!document.querySelector('.save-sync input').value")
                a.close()
            b=device("fr-FR")
            login(b,"apple")
            assert b.locator(".avatar-picker button").last.get_attribute("aria-pressed")=="true"
            b.locator(".game-profile .hub-close").tap()
            b.locator("#mp-open").tap()
            b.locator("#mp-create").tap()
            b.locator("#mp-share").wait_for()
            invite = b.locator("#mp-share").input_value()
            # A stalled provider lookup must never lock a code-only player out.
            c=device("de-CH")
            c.locator(".save-sync summary").tap()
            c.locator("[data-sync=create]").tap()
            c.locator(".save-sync code").wait_for()
            c.locator(".game-profile .hub-close").tap()
            stalled=[]
            c.route("**/save-sync?providers",lambda route:stalled.append(route),times=1)
            c.locator("[data-menu=profile]").tap()
            c.locator(".save-sync.checking-auth").wait_for()
            assert not c.locator("[data-sync=pair]").is_visible()
            c.locator("[data-sync=pair]").wait_for(timeout=10000)
            stalled[0].abort()
            c.locator(".save-sync details summary").tap()
            c.locator("[data-sync=show]").tap()
            assert len(c.locator(".save-sync code").inner_text().replace(" ",""))==24
            c.locator(".game-profile .hub-close").tap()
            c.locator("#mp-open").tap()
            c.locator("#mp-code").fill(invite)
            c.locator("#mp-join").tap()
            b.locator("#mp-start").wait_for()
            assert "Léa Žürich" in c.locator("#mp-players").text_content()
            c.locator("#mp-leave").tap()
            c.locator("#mp-players").wait_for(state="hidden")
            b.locator("#mp-leave").tap()
            b.locator("#mp-lobby").wait_for(state="hidden")
            b.close()
            c.close()
            print(name,"SSO and code lobby passed",flush=True)
            # Keep the original device's profile open while the other device
            # joins by PIN and links Google. No local sign-in on the first one.
            exchange.return_value="paired-"+name
            first=device("de-CH")
            first.locator(".save-sync summary").tap()
            first.locator("[data-sync=create]").tap()
            pin=first.locator(".save-sync code").inner_text().replace(" ","")
            first.locator(".code-identity").wait_for()
            # A recovery code pasted into the default device-code field must
            # sign in to the same profile without first switching input modes.
            first.locator(".save-sync details summary").first.tap()
            first.locator("[data-sync=show]").tap()
            backup=first.locator(".save-sync code").inner_text()
            assert len(backup.replace(" ",""))==24
            first.locator(".save-sync details summary").first.tap()
            recovered=device("de-CH")
            recovered.locator(".profile-codes summary").tap()
            field=recovered.locator(".profile-codes input")
            assert recovered.locator("[data-sync=restore]").is_visible()
            field.tap()
            recovered.keyboard.insert_text(backup.lower())
            join=recovered.locator("[data-sync=join]")
            assert join.is_enabled()
            join.tap()
            recovered.locator(".code-identity").wait_for()
            recovered.locator(".save-sync details summary").first.tap()
            recovered.locator("[data-sync=show]").tap()
            same_profile=recovered.locator(".save-sync code").inner_text()==backup
            assert same_profile
            recovered.close()
            print(name,"recovery via device-code field passed",flush=True)
            second=device("de-CH")
            second.locator(".save-sync summary").tap()
            second.locator(".save-sync input").fill(pin)
            second.locator("[data-sync=join]").tap()
            second.locator("[data-sync=pair]").wait_for()
            second.locator(".save-sync details summary").tap()
            second.locator("[data-provider=google]").tap()
            second.locator("[data-provider=google]:disabled").wait_for()
            first.bring_to_front()
            first.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
            badge=first.locator("[data-provider=google]:disabled")
            badge.wait_for(timeout=15000)
            assert badge.inner_text()=="Mit Google verknüpft ✓"
            assert not first.locator(".code-identity").count()
            assert not first.locator(".save-sync code,[data-sync=pair],[data-sync=show],[data-provider=discord]").count()
            first.close()
            # Import a second, code-only profile from within the SSO account.
            source=device("de-CH")
            source.locator(".save-sync summary").tap()
            source.locator("[data-sync=create]").tap()
            source_pin=source.locator(".save-sync code").inner_text().replace(" ","")
            second.locator(".save-sync > div > details > summary").tap()
            second.locator(".transfer-profile summary").tap()
            second.locator(".transfer-profile input").fill(source_pin)
            with second.expect_navigation(wait_until="domcontentloaded"):
                second.locator("[data-sync=transfer]").tap()
            second.locator("[data-menu=profile]").tap()
            second.locator("[data-provider=google]:disabled").wait_for()
            second.close()
            source.bring_to_front()
            source.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
            source.locator("[data-sync=reset]").wait_for(timeout=15000)
            with source.expect_navigation(wait_until="domcontentloaded"):
                source.locator("[data-sync=reset]").tap()
            source.locator("[data-menu=profile]").tap()
            source.locator("[data-provider=google]:enabled").wait_for()
            source.close()
            # Opposite entry point. Start in the code profile and use an
            # already-linked Google identity. Cancellation leaves it untouched.
            prior=device("de-CH")
            prior.locator(".save-sync summary").tap()
            prior.locator("[data-sync=create]").tap()
            prior.locator(".save-sync code").wait_for()
            for action in ("decline","transfer"):
                prior.locator(".code-identity").wait_for()
                prior.locator(".save-sync details summary").first.tap()
                prior.locator("[data-provider=google]").tap()
                prior.locator("[data-sync=decline]").wait_for()
                if action=="decline":
                    prior.locator("[data-sync=decline]").tap()
                else:
                    with prior.expect_navigation(wait_until="domcontentloaded"):
                        prior.locator("[data-sync=transfer]").tap()
            prior.locator("[data-menu=profile]").tap()
            prior.locator("[data-provider=google]:disabled").wait_for()
            prior.close()
            print(name,"Google link propagated to code device",flush=True)
