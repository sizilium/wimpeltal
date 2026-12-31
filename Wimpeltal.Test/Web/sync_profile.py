"""Old local campaign, two isolated devices, offline wins and legacy service."""
import tempfile
from pathlib import Path
import harness
from playwright.sync_api import sync_playwright

def run(browser):
    def device():
        page = browser.new_page()
        page.goto(url+"storage.js")
        page.evaluate("""async()=>{
            window.c = await import('./campaign.js');
            window.p = await import('./profile-sync.js');
            window.s = await import('./save-sync.js');
            await c.restoreCampaign({});
            s.initSync(()=>{},()=>true,new Set());
        }""")
        return page
    a,b = device(),device()
    # Older versions have only "unlocked", no per-mission record.
    a.evaluate("""async()=>{
        localStorage.setItem('wimpeltal.avatar','5');
        const db=await new Promise(r=>{const req=indexedDB.open("wimpeltal.campaign"); req.onsuccess=()=>r(req.result)});
        const tx=db.transaction("progress","readwrite");
        tx.objectStore("progress").put(8,"unlocked");
        await new Promise(r=>tx.oncomplete=r);
        db.close();
        await s.connect();
    }""")
    b.evaluate("pin=>s.connect(pin)",a.evaluate("()=>s.pair()"))
    assert b.evaluate("[p.avatarIndex(),c.unlockedMissions(),c.missionRecords().size]")==[5,8,0]
    b.context.set_offline(True)
    b.evaluate("""async()=>{await c.recordWin(3,31,150,[50,100,200]);await s.syncNow()}""")
    a.evaluate("""async()=>{
        p.chooseAvatar(0);
        p.chooseSettings({lastMission:4,advisor:false});
        await c.recordWin(8,31,90,[60,100,120]);
        await c.recordWin(3,31,100,[50,100,200]);
        await s.syncNow();
    }""")
    b.context.set_offline(False)
    b.evaluate("()=>s.syncNow()")
    assert b.evaluate("p.profileSettings().lastMission")==4
    assert b.evaluate("p.profileSettings().advisor") is False
    assert b.evaluate("[p.avatarIndex(),c.unlockedMissions(),c.missionRecord(3).best,c.missionRecord(8).pennants]")==[0,9,100,2]
    b.evaluate("""async()=>{p.chooseAvatar(2);p.chooseSettings({advisor:true});await c.recordWin(5,31); await s.syncNow()}""")
    a.evaluate("()=>s.syncNow()")
    assert a.evaluate("p.profileSettings().advisor") is True
    assert a.evaluate("[p.avatarIndex(),c.unlockedMissions(),c.missionRecord(5)]")==[2,9,{"won":True,"pennants":0}]
    # Both change the same fields while offline. Neither upload order nor
    # reconnecting later decides which field wins. Keep the best of both wins.
    for page in (a,b):
        page.context.set_offline(True)
    choose = """window.changeAt=([at,fields])=>{
        const now=Date.now;
        try { Date.now=()=>at; p.chooseSettings(fields); } finally { Date.now=now; }
    }"""
    t = a.evaluate("Date.now()-10000")
    a.evaluate(choose,[t,{"graphics":"high","musicVolume":60}])
    b.evaluate(choose,[t+100,{"graphics":"low","musicVolume":0,"music":False}])
    a.evaluate(choose,[t+200,{"graphics":"medium"}])
    a.evaluate("()=>c.recordWin(2,32,70,[30,50,60])")
    b.evaluate("()=>c.recordWin(2,32,100,[100,200,300])")
    for page in (a,b):
        page.context.set_offline(False)
        page.evaluate("()=>s.syncNow()")
    a.evaluate("()=>s.syncNow()")
    for page in (a,b):
        assert page.evaluate("""()=>{
            const {graphics,musicVolume,music}=p.profileSettings();
            return [graphics,musicVolume,music,c.missionRecord(2)]
        }""")==["medium",0,False,{"won":True,"best":70,"pennants":3}]
        assert page.evaluate("async()=>Object.keys((await p.localProgress()).settings)")==[]
    # A slider moves away and back before the reply arrives. The intermediate
    # value from the other device must not win just because it arrives last.
    b.context.set_offline(True)
    b.evaluate(choose,[t+400,{"sfxVolume":50}])
    a.evaluate("""async at=>{
        const request=window.fetch;
        changeAt([at,{sfxVolume:80}]);
        window.fetch=async (...args)=>{
            const response=await request(...args);
            window.fetch=request;
            changeAt([at+200,{sfxVolume:10}]);
            changeAt([at+300,{sfxVolume:80}]);
            return response;
        };
        try { await s.syncNow(); } finally { window.fetch=request; }
        await s.syncNow();
    }""",t+300)
    b.context.set_offline(False)
    b.evaluate("()=>s.syncNow()")
    assert b.evaluate("p.profileSettings().sfxVolume")==80
    # Both devices start with the same count. Confirmation of the third
    # display must not depend on a manual save, reload or sync on device B.
    show = "key=>s.offerAdvice(key,()=>true)"
    def confirmed(page, key, visible=True):
        # offerAdvice resolves on display. Wait for the receipt before
        # asserting how many completed displays another device can read.
        def reply(response):
            if not response.url.endswith("/save-sync") or response.request.method != "POST":
                return False
            data = response.request.post_data_json
            return data.get("op") == "advisor" and data.get("key") == key and data.get("shown") is visible
        with page.expect_response(reply, timeout=5000) as result:
            assert page.evaluate("([key,visible])=>s.offerAdvice(key,()=>visible)",[key,visible]) is visible
        assert result.value.ok
    confirmed(a,"farm",False)
    confirmed(a,"farm")
    confirmed(b,"farm")
    confirmed(a,"farm")
    assert b.evaluate(show,"farm") is False
    assert b.evaluate("async()=>(await p.localProgress()).advice.farm.length")==3
    for device_page in (a,b):
        device_page.context.set_offline(True)
        assert device_page.evaluate(show,"geologist")
    for device_page in (a,b):
        device_page.context.set_offline(False)
        device_page.evaluate("()=>s.syncNow()")
    assert a.evaluate(show,"geologist")
    assert b.evaluate(show,"geologist") is False
    assert a.evaluate(show,"attack")
    # A 2.3.111 service ignores the new request field and returns no progress.
    a.route("**/save-sync",lambda route:route.fulfill(json={"profile":"old","slots":[]}))
    assert a.evaluate("async()=>{await s.syncNow();return [s.syncStatus(),p.avatarIndex(),c.unlockedMissions()]}")==["partial",2,9]
    a.close()
    b.close()

with tempfile.TemporaryDirectory() as tmp, harness.serve(harness.ROOT/"Wimpeltal.Web/wwwroot",sync_db=Path(tmp)/"sync.db") as url, sync_playwright() as p:
    for name in ("chrome","firefox","webkit"):
        with harness.browser(p,name) as browser:
            run(browser)
            print(name,"legacy progress, avatar, offline wins and older service passed",flush=True)

