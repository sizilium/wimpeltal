import {execFileSync} from "node:child_process";
import {existsSync, writeFileSync} from "node:fs";
import {join} from "node:path";
import {sheetNames, sheetGrid, cropGrid, removePaper} from "./wwwroot/sheet-grid.js";

// Read the exact alpha planes shipped by the encoder, including compact
// variants. PAM carries its own dimensions and needs no additional library.
const [, , root, ffmpeg, destination] = process.argv;
const layouts = {};

// Keep the original save IDs, but store only 16 full cells. The nine retired
// tools survive solely as hand attachments at their 4x walking resolution.
function packGoods(path, pam, header, width, height, cells) {
    if (!root.endsWith(".stage")) throw Error("Expected a staging directory");
    const size = Math.floor(width / 5);
    const stride = size * 4;
    const rows = 4 * size + 44;
    const output = Buffer.alloc(stride * rows * 4);
    const handTools = [];
    const blit = (data, offset, sourceWidth, x, y, w, h) => {
        for (let row = 0; row < h; row++) {
            const start = offset + row * sourceWidth * 4;
            data.copy(output, ((y+row)*stride+x)*4, start, start + w*4);
        }
    };
    for (let i = 0; i < 25; i++) {
        if (!cells[i]) throw Error("Missing goods artwork " + i);
        const [x,y,w,h] = cells[i];
        if (i >= 15 && i <= 23) {
            const icon = execFileSync(ffmpeg, ["-nostdin","-loglevel","error","-i",path,
                "-vf",`format=rgba,crop=${w}:${h}:${x}:${y},scale=48:40:flags=lanczos`,
                "-frames:v","1","-pix_fmt","rgba","-f","rawvideo","pipe:1"], {windowsHide:true});
            if (icon.length !== 48*40*4) throw Error("Missing hand artwork " + i);
            const left = 2 + (i-15)*54;
            blit(icon,0,48,left,rows-42,48,40);
            handTools.push([left,rows-42,48,40]);
            cells[i] = null;
            continue;
        }
        const slot = i === 24 ? 15 : i;
        const sx = i % 5 * size, sy = Math.floor(i/5)*size;
        const dx = slot % 4 * size, dy = Math.floor(slot/4)*size;
        blit(pam,header+(sy*width+sx)*4,width,dx,dy,size,size);
        cells[i] = [x+dx-sx,y+dy-sy,w,h];
    }
    execFileSync(ffmpeg, ["-nostdin","-loglevel","error","-y","-f","rawvideo",
        "-pix_fmt","rgba","-s",stride+"x"+rows,"-i","pipe:0","-frames:v","1",
        "-c:v","libwebp","-lossless","1",path], {input:output, windowsHide:true});
    return {width:stride, height:rows, cells, handTools};
}
for (const [slot, name] of sheetNames.entries()) {
    // Building paint and roof repair are performed in the browser.
    if (!name || slot < 3) continue;
    const [columns, rows] = sheetGrid(slot);
    for (const prefix of ["", "compact/"]) {
        const key = prefix + name;
        const path = join(root, key);
        if (prefix && !existsSync(path)) continue;
        const pam = execFileSync(ffmpeg, ["-nostdin","-loglevel","error","-i",path,
            "-pix_fmt","rgba","-frames:v","1","-c:v","pam","-f","image2pipe","pipe:1"],
            {maxBuffer: 32 * 1024 * 1024, windowsHide: true});
        const header = pam.indexOf("ENDHDR\n") + 7;
        const fields = pam.subarray(0,header).toString("ascii").match(/WIDTH (\d+)\nHEIGHT (\d+)\nDEPTH 4\nMAXVAL 255/);
        if (!fields || header <= 6) throw Error("Invalid RGBA header for " + key);
        const width = Number(fields[1]), height = Number(fields[2]);
        if (pam.length !== header + width * height * 4) throw Error("Truncated sheet " + key);
        if (slot === 9 && !prefix) {
            // The build directory is a disposable copy. Never overwrite source art.
            if (!root.endsWith(".stage")) throw Error("Expected a staging directory");
            const pixels = new Uint8ClampedArray(pam.buffer, pam.byteOffset + header, width*height*4);
            removePaper(pixels, width, height);
            execFileSync(ffmpeg, ["-nostdin","-loglevel","error","-y","-f","rawvideo",
                "-pix_fmt","rgba","-s",width+"x"+height,"-i","pipe:0","-frames:v","1",
                "-c:v","libwebp","-lossless","1",path], {input:pixels, windowsHide:true});
            // Remove the background before resampling so the edges remain transparent.
            if (existsSync(join(root, "compact"))) {
                execFileSync(ffmpeg, ["-nostdin","-loglevel","error","-y","-i",path,
                    "-vf","scale=625:625:flags=lanczos","-frames:v","1","-c:v","libwebp",
                    "-lossless","1",join(root,"compact",name)], {windowsHide:true});
            }
        }
        const cells = cropGrid({width,height}, columns, rows, !!prefix, (x,y) => ({
            pixels: pam, stride: width, offset: header + (y*width+x)*4
        }));
        layouts[key] = slot === 9 ? packGoods(path,pam,header,width,height,cells) : {width, height, cells};
    }
}
writeFileSync(destination, JSON.stringify(layouts));
