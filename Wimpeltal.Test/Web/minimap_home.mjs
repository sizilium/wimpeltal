// A tap on the castle in the mini-map goes home, even when the finger trembles.
//   node minimap_home.mjs
import assert from "node:assert/strict";

const listeners = {};
let captured = false;
const element = extra => ({hidden:true, style:{}, classList:{toggle(){}, add(){}}, setAttribute(){}, focus(){},
    addEventListener(){}, querySelectorAll:()=>[], ...extra});
const canvas = element({
    clientWidth:0, addEventListener:(name,run) => listeners[name] = run,
    getBoundingClientRect:() => ({left:100,top:200,width:160,height:160}),
    setPointerCapture:() => captured = true, hasPointerCapture:() => captured,
});
const panel = element({querySelectorAll:() => [canvas,element()]});
globalThis.document = {getElementById:id => id === "minimap" ? panel : element(), querySelector:() => element(), addEventListener(){}};
globalThis.ResizeObserver = class { observe(){} };
const {installOverview, mapOverview} = await import("../../Wimpeltal.Web/wwwroot/minimap.js");

const size = 256, calls = [];
installOverview(x => x, (name,x,y) => { assert.equal(name,"VisitMapTile"); calls.push([x,y]); });
const cells = new Uint8Array(4*size*size);
cells[4*(size/2*size+size/2)+3] = 24;  // the own castle is the centre
mapOverview(size,size,cells);
const send = (type,x,y) => listeners[type]({type,clientX:180+x,clientY:280+y,isPrimary:true,button:0,pointerId:1,preventDefault(){}});
const press = (x,y) => { captured = false; calls.length = 0; send("pointerdown",x,y); };

press(4,2);
assert.deepEqual(calls.at(-1),[128,128]);
for (const [x,y] of [[4,3],[3,3],[5,3]]) send("pointermove",x,y);
assert.deepEqual(calls.at(-1),[128,128],"a trembling finger must stay at home");
send("pointermove",14,3);
assert.deepEqual(calls.at(-1),[151,133],"a real drag follows the pointer");
send("pointermove",5,3);
assert.deepEqual(calls.at(-1),[137,133],"and stays continuous on its way back");
press(40,0);
send("pointermove",41,0);
assert.deepEqual(calls.at(-1),[194,128],"away from the castle every pixel counts");
console.log("minimap home: passed");
