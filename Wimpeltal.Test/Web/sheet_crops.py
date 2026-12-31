"""Cross-check the released sheet layouts against browser alpha scans.

    py -X utf8 sheet_crops.py [package folder] [chrome|firefox|webkit ...]
The package folder defaults to publish/web (served read-only).
"""
from playwright.sync_api import sync_playwright
import sys
from pathlib import Path
import harness
args = sys.argv[1:]
package = Path(args.pop(0)) if args and args[0] not in harness.BROWSERS else harness.ROOT / 'publish/web'
names = harness.browsers(args, default=('chrome', 'webkit'), supported=harness.BROWSERS)
with harness.package_url(str(package)) as url, sync_playwright() as pw:
    for name in names:
      with harness.browser(pw, name, swiftshader=False) as browser:
        page=browser.new_page()
        watch=harness.Guard(page)
        page.route('**/blazor.webassembly.js', lambda r:r.fulfill(content_type='application/javascript',body='window.Blazor={start:()=>new Promise(()=>{})}'))
        page.goto(url)
        report=page.evaluate("""async () => {
         const entries=Object.entries(JSON.parse(document.getElementById("art-crops").textContent));
         const misses=[]; let total=0;
         for (const [name,{width,height,cells,handTools}] of entries){
           const img=new Image();img.src=name;await img.decode();
           const sheet=document.createElement('canvas');sheet.width=width;sheet.height=height;
           const c=sheet.getContext('2d',{willReadFrequently:true});c.drawImage(img,0,0);
           if(name.endsWith('goods.webp')){
             if(!handTools || handTools.length!==9 || cells.slice(15,24).some(Boolean))
               throw Error('Tool portraits still packed');
             for(const [x,y,w,h] of handTools){
               const pixels=c.getImageData(x,y,w,h).data;
               if(w!==48 || h!==40 || !pixels.some((v,i)=>i%4===3 && v>128))
                 throw Error('Missing hand tool');
               total++;
             }
           }
           const n=handTools?4:cells.length===12?4: Math.sqrt(cells.length);
           const w=Math.floor(width/n),h=handTools?w:Math.floor(height/(cells.length/n));
           for(let i=0;i<cells.length;i++){
             if(handTools && i>=15 && i<=23) continue;
             const slot=handTools && i===24?15:i;
             const x0=slot%n*w,y0=Math.floor(slot/n)*h,margin=n===1?0:name.startsWith('compact/')&&w<=125?2:4;
             let l=w,t=h,r=-1,b=-1;
             const p=c.getImageData(x0,y0,w,h).data;
             for(let y=margin;y<h-margin;y++)for(let x=margin;x<w-margin;x++){
               if(p[(y*w+x)*4+3]<128)continue;
               l=Math.min(l,x);r=Math.max(r,x);t=Math.min(t,y);b=Math.max(b,y);
             }
             const crop=r>=0?[x0+l,y0+t,r-l+1,b-t+1]:null;
             if(JSON.stringify(crop)!==JSON.stringify(cells[i]))misses.push([name,i,crop,cells[i]]);
             total++;
           }
           sheet.width=sheet.height=0;
         }
         return [entries.length,total,misses.length,misses.slice(0,4)]
        }""")
        watch.check(name)
        assert report[0:3] == [26, 302, 0], report
        print(name, report[:2], 'sheets and crops verified', flush=True)
