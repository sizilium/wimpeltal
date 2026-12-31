// Test sequence from the same one-shots used on the map. No music.
import {writeFileSync} from "node:fs";
import {strict as assert} from "node:assert";
import {rate,siegePCM} from "../../Wimpeltal.Web/wwwroot/siege-sound.js";
const scene=new Float32Array(rate*13);
for(const [i,[at,event]] of [[0,"roll"],[1.1,"roll"],[2.2,"roll"],[4,"winch"],[4.92,"winch"],[5.84,"winch"],
    [6.9,"leather"],[7.6,"release"],[8.08,"whip"],[8.6,"fly"],[9.6,"masonry"],[11.3,"timber"]].entries()) {
    const clip=siegePCM(event,i%3);
    const rms=Math.sqrt(clip.reduce((sum,v)=>sum+v*v,0)/clip.length);
    assert(rms>.013&&rms<.42&&clip[0]===0&&clip.at(-1)===0);
    if(event==="roll") assert(rms<.045,"quiet rolling should sit well below the winch");
    console.log(event,Math.round(20*Math.log10(rms)),"dBFS");
    for(let j=0;j<clip.length;j++) scene[Math.round(at*rate)+j]+=clip[j]*.82;
}
const wav=Buffer.alloc(44+scene.length*2);
wav.write("RIFF"); wav.writeUInt32LE(wav.length-8,4); wav.write("WAVEfmt ",8);
wav.writeUInt32LE(16,16); wav.writeUInt16LE(1,20); wav.writeUInt16LE(1,22);
wav.writeUInt32LE(rate,24); wav.writeUInt32LE(2*rate,28);
wav.writeUInt16LE(2,32); wav.writeUInt16LE(16,34);
wav.write("data",36); wav.writeUInt32LE(wav.length-44,40);
for(let j=0;j<scene.length;j++) wav.writeInt16LE(Math.round(scene[j]*32767),44+j*2);
if(process.argv[2]) writeFileSync(process.argv[2],wav);
