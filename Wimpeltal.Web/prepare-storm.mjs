// Bake the two looping storm fronts once. In the game only the layers move.
import { execFileSync } from "node:child_process";
import { fileURLToPath } from "node:url";
const W=768,H=384,rgba=Buffer.alloc(W*H*4);
let state=419273;
const grid=Float32Array.from({length:65536},()=>((state=Math.imul(state,1664525)+1013904223)>>>0)/4294967296);
const mix=(a,b,t)=>a+(b-a)*t, clamp=v=>Math.min(1,Math.max(0,v));
const smooth=t=>t*t*(3-2*t);
function noise(x,y,n) {
    x*=n; y*=n;
    const i=Math.floor(x),j=Math.floor(y);
    const u=smooth(x-i),v=smooth(y-j);
    const at=(a,b)=>grid[(a&(n-1))+256*(b&255)];
    return mix(mix(at(i,j),at(i+1,j),u),mix(at(i,j+1),at(i+1,j+1),u),v);
}
function mist(x,y) {
    const s=x+.19*noise(x,y,4)+.025*noise(x,y,16);
    const t=y+.14*noise(x,y,4)+.04*noise(x,y,8);
    let f=0;
    for(let n=4,a=.52;n<=256;n*=2,a*=.51)f+=noise(s,t,n)*a;
    return f;
}
for(let j=0;j<H;j++)for(let i=0;i<W;i++){
    const x=i/W,y=j/H;
    const f=mist(x,y*.82+1.7);
    const edge=mist(x-.006,y*.82+1.68)-f;
    const light=clamp(.75-f+edge*2.3);
    const k=4*(j*W+i);
    rgba[k]=10+65*light;rgba[k+1]=18+70*light;rgba[k+2]=29+74*light;
    rgba[k+3]=Math.round(233*smooth(clamp((f+.29-y*.72-.18)*2.05)));
}
execFileSync("ffmpeg",["-y","-v","error","-f","rawvideo","-pix_fmt","rgba","-s",W+"x"+H,"-i","pipe:0","-frames:v","1","-quality","88",fileURLToPath(new URL("wwwroot/result-storm.webp",import.meta.url))],{input:rgba});

