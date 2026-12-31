"""Source-only pose checks and a contact sheet, independent of the service.

py -E -X utf8 Wimpeltal.Test/Web/caravan_art.py <shots> chrome firefox
The canvas replays the WebGL instance rectangles for inspection. The real
depth buffer, incoming orders and camera are covered by the game tests.
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness


CHECK = """async reduced => {
    const {createCaravans} = await import('./caravans.js');
    const {sheetNames, sheetGrid, cropGrid, removePaper} = await import('./sheet-grid.js');
    const sheets = [];
    for (const index of [9,10,11,19,21]) {
        const source = new Image();
        source.src = './' + sheetNames[index];
        await source.decode();
        const image = document.createElement('canvas');
        image.width = source.width;
        image.height = source.height;
        const c = image.getContext('2d', {willReadFrequently:true});
        c.drawImage(source,0,0);
        const rgba = c.getImageData(0,0,image.width,image.height);
        if (index === 9) {
            removePaper(rgba.data,image.width,image.height);
            c.putImageData(rgba,0,0);
        }
        const cells = cropGrid(image,...sheetGrid(index),false,(x,y) => ({
            pixels:rgba.data, stride:image.width, offset:(y*image.width+x)*4
        }));
        sheets[index] = {image,cells};
    }
    const art = document.createElement('canvas'), sheet = document.querySelector('canvas');
    sheet.width=1344;
    sheet.height=1130;
    const paper=sheet.getContext('2d');
    let density, uploads=0, buffer, runs=0;
    function upload(id,w,h,d,pixels) {
        if (++uploads!==1 || w>2048 || h>2048 || d!==(reduced?2:4)) throw Error('atlas budget');
        art.width=w;
        art.height=h;
        density=d;
        // Overrun in one direction can put an ear under another animal.
        for (const [top,rows,size] of [[0,7,26],[182,7,20],[322,4,20]]) {
            for (let i=0;i<rows;i++) for(let f=0;f<15;f++) {
                const sx=f*size*d, sy=(top+i*size)*d, edge=size*d-1;
                let occupied=0;
                for(let y=0;y<=edge;y++) for(let x=0;x<=edge;x++) {
                    if(pixels[4*((sy+y)*w+sx+x)+3]<96) continue;
                    occupied++;
                    if(x===0 || y===0 || x===edge || y===edge)
                        throw Error('Clipped cell '+[top,i,f,x,y]);
                }
                if(!occupied) throw Error('Empty cell '+[top,i,f]);
            }
        }
        art.getContext('2d').putImageData(new ImageData(pixels,w,h),0,0);
    }
    function draw(id,count,height,data) {
        if(!data.every(Number.isFinite) || data.length!==count*16) throw Error('instance layout');
        buffer=data.slice();
    }
    const run=createCaravans(upload,draw,sheets);
    if(!reduced) {
        run.prepare(false);
        await new Promise(resolve=>requestAnimationFrame(resolve));
    }
    const order = [7,10,3,9,24,26];
    function pair(x,y,angle,qty,stride,idle,zoom) {
        const dx=zoom*8.4*Math.cos(angle*Math.PI/6), dy=zoom*6.1*Math.sin(angle*Math.PI/6);
        const packet=new Float32Array([x+dx,y+dy,.05+dy/1e6,angle,x-dx,y-dy,.05-dy/1e6,
            angle,0x11c6d2,stride,idle,qty,...order]);
        run(zoom,sheet.height,reduced,new Uint8Array(packet.buffer));
    }
    for(let a=0;a<12;a++) for(let qty=0;qty<=6;qty++) for(let frame=0;frame<15;frame++) {
        const args=[120,120,a,qty,frame/34.8,frame<12?0:frame-11,2];
        pair(...args);
        const before=buffer;
        pair(...args);
        if(!before.every((v,k)=>v===buffer[k])) throw Error('pose changed during pause');
        let boxes=0;
        for(let i=0;i<buffer.length;i+=16) if(buffer[i+5]===423 && buffer[i+4]<270) {
            if(buffer[i+4]!==order[boxes++]*10) throw Error('wrong item');
        }
        if(boxes!==qty) throw Error('wrong count');
        runs++;
    }
    // Draw a neutral background for comparing silhouettes and raised feet.
    const scratch=document.createElement('canvas');
    function show(...args) {
        pair(...args);
        const rows=[];
        for(let i=0;i<buffer.length;i+=16) rows.push(buffer.subarray(i,i+16));
        for(const [x,y,w,h,u,v,turn,kind,sw,sh,, ,r,g,b,alpha] of rows.sort((a,b)=>a[10]-b[10])) {
            const width=Math.abs(sw)*density, height=sh*density;
            const left=(sw<0?u+sw:u)*density, top=v*density;
            paper.save();
            paper.globalAlpha=alpha;
            if(kind===-201) {
                paper.translate(x+w/2,y+h/2);
                paper.rotate(turn-7);
                paper.translate(-x-w/2,-y-h/2);
            }
            paper.translate(x+(sw<0?w:0),y);
            paper.scale(Math.sign(sw),1);
            if (r===1 && g===1 && b===1) paper.drawImage(art,left,top,width,height,0,0,w,h);
            else {
                scratch.width=width; scratch.height=height;
                const c=scratch.getContext('2d',{willReadFrequently:true});
                c.drawImage(art,-left,-top);
                const pixels=c.getImageData(0,0,width,height);
                for(let i=0;i<pixels.data.length;i+=4) {
                    pixels.data[i]*=r; pixels.data[i+1]*=g; pixels.data[i+2]*=b;
                }
                c.putImageData(pixels,0,0);
                paper.drawImage(scratch,0,0,w,h);
            }
            paper.restore();
        }
    }
    for(let i=0;i<12;i++) show((i%4)*336+162,Math.floor(i/4)*244+187,i,6,i*.268,0,7);
    for(let k=0;k<7;k++) show(k*192+102,867,0,k,k*.077,0,6);
    // Shot by an archer: he falls, the animal and its load fade, he stays on the
    // ground with the arrow for 30 seconds and fades then.
    [1,9,18,30,80,800].forEach((age,k) => show(k*222+130,1070,k%2?6:0,6,.4,-age,6));
    const visible=age => { pair(120,120,0,6,.4,-age,2); let n=0; for(let i=0;i<buffer.length;i+=16) n+=buffer[i+15]>.01; return n; };
    if(visible(1594)) throw Error('still there at the end');
    // Shadow, body, tunic and the 19 pieces of the arrow.
    for(const age of [95,800,1500]) if(visible(age)!==22) throw Error('not lying there '+[age,visible(age)]);
    return runs;
}"""


def route_asset(route):
    name = route.request.url.split("/")[-1]
    if not name:
        route.fulfill(body='<!doctype html><canvas style="background:#789648"></canvas>', content_type='text/html')
    else:
        route.fulfill(path=harness.ROOT / "Wimpeltal.Web" / "wwwroot" / name)


if __name__ == "__main__":
    shots = Path(sys.argv[1])
    shots.mkdir(exist_ok=True, parents=True)
    with sync_playwright() as pw:
        for name in harness.browsers(sys.argv[2:]):
            with harness.browser(pw, name) as app:
                for reduced in (False, True):
                    page = app.new_page(viewport={"width": 1380, "height": 1170})
                    page.route("http://caravans.test/**", route_asset)
                    page.goto("http://caravans.test/")
                    runs = page.evaluate(CHECK, reduced)
                    label = name + ("-2x" if reduced else "-4x")
                    page.locator("canvas").screenshot(path=shots / f"{label}.png")
                    page.close()
                    print(label, runs, "poses")
