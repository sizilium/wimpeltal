"""Check the shipped advisor captions, MP3s and on-demand playback in the real panel."""
import sys
import xml.etree.ElementTree as ET
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

locales = Path(__file__).resolve().parents[2] / "Wimpeltal.Core" / "Localization"
keys = ("tribockTip", "depotTip")
with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw, harness.browser(pw,"chrome") as browser:
    page = browser.new_page()
    files = []
    page.on("request", lambda req: files.append(req.url[len(url):]) if req.url.endswith(".mp3") else None)
    page.goto(url+"game-config.json")
    page.evaluate("""async () => {
        const {createAdvisor}=await import("./advisor-panel.js");
        const audio = new AudioContext(), volumeNode=audio.createGain();
        volumeNode.gain.value=0;
        volumeNode.connect(audio.destination);
        window.card = async lang => {
            const lines=await (await fetch("./advisor-"+lang+".json")).json();
            const stage=document.createElement("div");
            document.body.replaceChildren(stage);
            window.panel=createAdvisor({stage,sound:()=>({audio,volumeNode,hushMusic:()=>{}}),
                invoke:()=>false},lang,lines);
        };
    }""")
    for lang in "de en fr it es nl pt pl ar hi zh".split():
        name = "Strings.resx" if lang=="en" else f"Strings.{lang}.resx"
        resources = ET.parse(locales/name)
        page.evaluate("lang=>card(lang)",lang)
        assert not files, files
        for key in keys:
            phrase = resources.find(f".//data[@name='Advisor_{key}']/value").text
            assert page.evaluate("key=>panel.show({key})",key)
            page.locator("#advisor.speaking").wait_for(timeout=6000)
            assert page.locator("#advisor [role=status]").text_content() == phrase
            assert files == [f"audio/advisor/{lang}/{key}.mp3"], files
            files.clear()
            page.evaluate("panel.close()")
        print(lang, "ok")

