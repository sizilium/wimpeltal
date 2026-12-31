"""Render construction frames and all field stages at actual atlas resolution."""
import sys
import threading
from pathlib import Path
from playwright.sync_api import sync_playwright

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root))
from serve_web import preview, Handler

Handler.log_message = lambda *args: None
with preview(root / "Wimpeltal.Web/wwwroot") as server, sync_playwright() as pw:
    threading.Thread(target=server.serve_forever, daemon=True).start()
    for name in sys.argv[2:] or ["chrome", "firefox"]:
        browser = pw.chromium.launch(channel="chrome") if name == "chrome" else getattr(pw, name).launch()
        page = browser.new_page(viewport={"width": 800, "height": 680})
        page.goto(f"http://127.0.0.1:{server.server_port}/game-config.json")
        # Use the same cut windows and oak doorway as the in-game civic sheet.
        source = (root / "Wimpeltal.Web/wwwroot/wimpeltal.js").read_text(encoding="utf8")
        page.add_script_tag(content=source[source.index("function paintTowerFront("):source.index("function repairWatchHut(")])
        report = page.evaluate("""async () => {
            const {drawScaffold} = await import('/scaffolds.js');
            const {landscapePixels} = await import('/landscape.js');
            document.body.replaceChildren();
            document.body.style.cssText='background:#729440;display:grid;grid-template-columns:repeat(4,1fr);align-items:end;gap:10px';
            const img = new Image(); img.src='/buildings-frontier.webp'; await img.decode();
            const farm = new Image(); farm.src='/buildings-trades.webp'; await farm.decode();
            function canvas(w,h){
                const c=document.createElement('canvas'); c.width=w*4;c.height=h*4;
                document.body.append(c);
                return c.getContext('2d');
            }
            const errors=[];
            for (const [id,w,h,crop] of [[199,44,34,[415,60,396,298]],[200,43,46,[830,819,424,435]]]) {
                const frame = new ImageData(drawScaffold(id,w*4,h*4),w*4,h*4);
                for(const fraction of [0,.4,.7,1]){
                    const c=canvas(w,h);
                    if(fraction<1)c.putImageData(frame,0,0);
                    c.beginPath();c.rect(0,h*4*(1-fraction),w*4,h*4*fraction);c.clip();
                    c.drawImage(img,...crop,0,0,w*4,h*4);
                }
                if(frame.data.some((v,i)=>i%4===3 && v>32 && (i<16*w || i% (w*16)<4 || i%(w*16)>=w*16-4)))
                    errors.push(['frame edge',id]);
            }
            const tower = new Image();
            tower.src='/buildings-civic.webp';
            await tower.decode();
            const facade = document.createElement('canvas');
            facade.width=180; facade.height=417;
            const face=facade.getContext('2d');
            face.drawImage(tower,950,0,180,417,0,0,180,417);
            paintTowerFront(face,[0,0,180,417]);
            const timber = new ImageData(drawScaffold(0xb3,144,264),144,264);
            for(const f of [0,.43,.69,1]){
                const c=canvas(39,84);
                if(f<1)c.putImageData(timber,4,72);
                c.beginPath(); c.rect(0,336*(1-f),156,336*f); c.clip();
                c.drawImage(facade,0,0,156,336);
                c.canvas.className="tower";
            }
            canvas(44,40).drawImage(farm,0,7,398,364,0,0,176,160);
            for(const id of [97,98,99,100,101,102,113,114,115,116,117,118,103]){
                const c=canvas(32,22), rgba=new Uint8ClampedArray(landscapePixels(id,32,22));
                let pixels=0;
                for(let i=0;i<rgba.length;i+=4){
                    [rgba[i],rgba[i+2]]=[rgba[i+2],rgba[i]];
                    if(rgba[i+3]>64){
                        pixels++;
                        if(i<512 || i%512<4 || i%512>=508)errors.push(['cut crop',id]);
                    }
                }
                if(pixels<2200)errors.push(['empty crop',id]);
                c.putImageData(new ImageData(rgba,128,88),0,0);
            }
            return errors;
        }""")
        page.screenshot(path=Path(sys.argv[1]) / f"{name}-field-frames.png", full_page=True)
        first = page.locator(".tower").first.bounding_box()
        last = page.locator(".tower").last.bounding_box()
        page.screenshot(path=Path(sys.argv[1]) / f"{name}-tower-stages.png",
                        clip={**first, "width":last["x"]+last["width"]-first["x"]}, full_page=True)
        assert not report, report[:10]
        # A scaffold stays visible under the rising masonry until completion.
        # Test its entire footprint against the actual painted silhouette.
        page.set_viewport_size({"width": 1380, "height": 352})
        frame = page.evaluate("""async () => {
            const {drawScaffold} = await import('/scaffolds.js');
            const {cropGrid,sheetGrid} = await import('/sheet-grid.js');
            const image = new Image();
            image.src='/buildings-civic.webp';
            await image.decode();
            const sheet = document.createElement('canvas');
            sheet.width=image.width; sheet.height=image.height;
            const ctx=sheet.getContext('2d',{willReadFrequently:true});
            ctx.drawImage(image,0,0);
            const cells=cropGrid(image,...sheetGrid(0),false,(x,y,w,h)=>({
                pixels:ctx.getImageData(x,y,w,h).data,stride:w,offset:0
            }));
            document.body.replaceChildren();
            const timber=new ImageData(drawScaffold(0xaf,320,244,{image,cells}),320,244);
            let outside=0, visible=0;
            for(const fraction of [0,.32,.6,1]){
                const canvas=document.createElement('canvas');
                canvas.width=canvas.height=336;
                document.body.append(canvas);
                const c=canvas.getContext('2d');
                if(fraction<1)c.putImageData(timber,8,92);
                c.beginPath(); c.rect(0,336*(1-fraction),336,336*fraction); c.clip();
                c.drawImage(image,...cells[1],0,0,336,336);
                if(fraction===1){
                    const stone=c.getImageData(8,92,320,244).data;
                    for(let i=3;i<stone.length;i+=4) if(timber.data[i]>64){
                        visible++;
                        if(stone[i]<128)outside++;
                    }
                }
            }
            return {visible,outside,bytes:timber.data.byteLength};
        }""")
        page.screenshot(path=Path(sys.argv[1]) / f"{name}-fortress-stages.png", full_page=True)
        assert frame["visible"] > 0 and frame["outside"] == 0, frame
        print(name, "forest, tower, fortress and 13 field stages passed", frame)
        browser.close()
    server.shutdown()
