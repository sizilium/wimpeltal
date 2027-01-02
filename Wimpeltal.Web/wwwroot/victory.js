import { drawMapSite, territoryOpacity } from "./map-site.js";
import { landPicture } from "./minimap.js";
import { menuGlyph } from "./construction.js";
import { browserText } from "./language.js";
import { localText } from "./locales.js";

// The victory page has its own sounds: one fanfare, and a bang for every shell
// for as long as the page is open. level(kind) gives the wanted loudness and is
// 0 when that channel is off. The fanfare belongs to the effects as well: the
// music is off by default, and a victory without a fanfare sounds broken.
const SLOT = 2.4, slots = 4;
export function victorySound(audio, level, begin, end) {
    let shells, brass, stopped = false, last = -1;
    const live = new Set();
    const load = url => fetch(url).then(r => { if (!r.ok) throw r.status; return r.arrayBuffer(); })
        .then(bytes => new Promise((done, fail) => audio.decodeAudioData(bytes, done, fail)));
    function start(buffer, gain, x, offset, length) {
        const source = audio.createBufferSource(), volume = audio.createGain();
        source.buffer = buffer;
        volume.gain.value = gain;
        source.connect(volume);
        let out = volume;
        if (audio.createStereoPanner) {
            out = audio.createStereoPanner();
            out.pan.value = x;
            volume.connect(out);
        }
        out.connect(audio.destination);
        const entry = {source, volume};
        live.add(entry);
        source.onended = () => { live.delete(entry); out.disconnect(); };
        source.start(0, offset, length);
        return entry;
    }
    const silent = () => stopped || audio.state !== "running" || !level("fanfare");
    if (level("shells")) load("fireworks.mp3").then(buffer => { shells = buffer; }).catch(() => {});
    if (level("fanfare")) load("fanfare.mp3").then(buffer => {
        if (silent()) return;
        begin();
        brass = start(buffer, level("fanfare"), 0, 0, buffer.duration);
        const done = brass.source.onended;
        brass.source.onended = () => { done(); if (!stopped) end(); };
    }).catch(() => {
        if (silent()) return;
        const volume = audio.createGain();
        volume.gain.value = level("fanfare");
        volume.connect(audio.destination);
        begin();
        fanfare(audio, volume);
        brass = {source: {stop() {}}, volume};
        live.add(brass);
        setTimeout(() => { live.delete(brass); volume.disconnect(); if (!stopped) end(); }, 5200);
    });
    return {
        burst(x) {
            const gain = level("shells");
            if (!shells || !gain || stopped || audio.state !== "running" || live.size >= 7) return;
            let slot = Math.floor(Math.random() * (slots - 1));
            if (slot >= last && last >= 0) slot++;
            last = slot;
            // The fanfare stays on top while it plays.
            start(shells, gain * (live.has(brass) ? .5 : 1) * (.7 + Math.random() * .3),
                (x - .5) * 1.1, slot * SLOT, SLOT).source.playbackRate.value = .88 + Math.random() * .26;
        },
        stop() {
            stopped = true;
            for (const {source, volume} of live) {
                volume.gain.setTargetAtTime(0, audio.currentTime, .05);
                source.stop(audio.currentTime + .4);
            }
            end();
        }
    };
}

// A short original brass cadence with two kettledrums. Stands in when the
// recorded fanfare cannot be loaded.
export function fanfare(audio, output) {
    const start = audio.currentTime + .035;
    const brass = audio.createPeriodicWave(new Float32Array(7),
        new Float32Array([0,1,.57,.36,.18,.12,.06]));
    function note(beat, midi, length, gain, drum=false) {
        const t = start + beat * .225, duration = length * .225;
        const voice = audio.createOscillator(), env = audio.createGain();
        const hz = 440 * 2 ** ((midi-69)/12);
        if (!drum) voice.setPeriodicWave(brass);
        voice.frequency.setValueAtTime(hz * (drum ? 2.1 : .986),t);
        voice.frequency.exponentialRampToValueAtTime(hz,t+.055);
        env.gain.setValueAtTime(0,t);
        env.gain.linearRampToValueAtTime(gain,t+(drum ? .008 : .032));
        env.gain.exponentialRampToValueAtTime(gain*(drum ? .025 : .72),t+duration*.86);
        env.gain.exponentialRampToValueAtTime(.0001,t+duration+.12);
        voice.connect(env).connect(output);
        voice.start(t);
        voice.stop(t+duration+.13);
    }
    for (const [beat,pitch,len] of [[0,62,1.4],[1.5,62,.5],[2,69,2],[4,66,1],[5,69,1],
        [6,74,2.6],[9,73,1],[10,71,1],[11,69,1],[12,76,1.6],[14,73,2],[16,74,4]]) {
        note(beat,pitch,len,.17);
    }
    for (const [beat,root,third] of [[0,50,57],[4,50,57],[6,54,62],[10,55,62],[12,45,61],[16,50,66]]) {
        const len = beat===4 ? 2 : 3.9;
        note(beat,root,len,.121);
        note(beat,third,len,.09);
        note(beat,root-12,2,.28,true);
    }
    for (const beat of [1,1.5,5.5,9,13.5,14,14.5,15,15.5]) note(beat,45,1,.13,true);
}

// Sparks are evaluated from launch time so dropped frames cannot slow the show.
// The show runs until the page closes: a composed opening, then loose shells.
export function celebrate(dialog, team, play, weak) {
    const reduced = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const layer = document.createElement("canvas");
    layer.className = "victory-sky";
    layer.setAttribute("aria-hidden","true");
    const c = layer.getContext("2d");
    let bursts = [[.1,.19,.3],[.81,.83,.24],[1.63,.12,.68],[2.25,.89,.61],
        [3.06,.3,.15],[3.28,.7,.15],[3.6,.5,.12]];
    let start = performance.now(), previous = start, count = 0, opening = true;
    const sound = play?.();
    let last = -100;
    function frame(now) {
        if (!dialog.isConnected || !dialog.getClientRects().length || dialog.dataset.result !== "victory") {
            layer.remove();
            sound?.stop();
            return;
        }
        requestAnimationFrame(frame);
        // A page in the background pauses the show instead of catching up.
        if (now - previous > 1000) start += now - previous;
        previous = now;
        const t = (now-start)/1000;
        for (const burst of bursts)
            if (burst[3] === undefined && t >= burst[0]) {
                burst[3] = count++;
                if (!document.hidden) sound?.burst(burst[1]);
            }
        bursts = bursts.filter(burst => t - burst[0] < 1.45);
        if (bursts.every(burst => burst[3] !== undefined)) {
            const at = t + (opening ? .9 : .45 + Math.random() * 1.25);
            opening = false;
            const x = .08 + Math.random() * .84, y = .12 + Math.random() * .5;
            bursts.push([at, x, y]);
            if (Math.random() < .3) bursts.push([at + .12 + Math.random() * .2, x < .5 ? x + .4 : x - .4, .12 + Math.random() * .4]);
        }
        if (reduced || !c || now-last < (weak ? 50 : 1000/30) - .1) return;
        last=now;
        if (!layer.isConnected) dialog.before(layer);
        const scale = Math.min(1,1080/layer.clientWidth,760/layer.clientHeight);
        const w=Math.round(layer.clientWidth*scale), h=Math.round(layer.clientHeight*scale);
        if (w!==layer.width || h!==layer.height) { layer.width=w; layer.height=h; }
        c.clearRect(0,0,w,h);
        const radius=Math.min(w*.21,h*.23);
        c.lineCap="round";
        for (const [at,x,y,i] of bursts) {
            const age=t-at;
            if (age<0 || age>1.45) continue;
            const ox=x*w, oy=y*h;
            c.globalAlpha=(1-age/1.45)**1.4;
            const spread=1-Math.exp(-2.55*age);
            for (let j=0;j<42;j++) {
                const theta=j*2.4+i, r=radius*(.46+.54*((j*17)%41)/41);
                const dx=r*Math.cos(theta), dy=r*Math.sin(theta);
                c.strokeStyle=["#ffe8a7",team,"#ffa044","#fff9d9"][j%4];
                c.lineWidth=(j%3===0 ? 2.7 : 1.65)*Math.max(.55,scale);
                c.beginPath();
                for (const a of [Math.max(0,age-.083),age]) {
                    const f=a===age ? spread : 1-Math.exp(-2.55*a);
                    c.lineTo(ox+dx*f,oy+dy*f+radius*.36*a*a);
                }
                c.stroke();
            }
        }
    }
    requestAnimationFrame(frame);
}

export function replayTitle() {
    return localText("Gebiet im Zeitraffer", "Territory time lapse", "Territorio nel tempo",
        "Évolution du territoire", "Evolución del territorio", "Gebiedsverloop");
}

// Decode only the displayed sample. The live chronicle starts on the latest
// picture and lets an event select the first sample that includes its effects.
export function showReplay(host, replay, clock, sync) {
    if (!replay?.frames?.length) return;
    const {width:w,height:h,frames,columns,rows}=replay;
    const canvas=document.createElement("canvas"), range=document.createElement("input");
    const time=document.createElement("output"), row=document.createElement("div");
    row.className="realm-replay";
    const title=replayTitle();
    canvas.setAttribute("aria-label",title);
    // One unit is about one pixel of the page. The picture has more, like the minimap.
    const aspect=replay.aspect||w/h, high=h*3, wide=aspect*high, sharp=devicePixelRatio>1.5 ? 4 : 3;
    const tw=wide/columns, th=high/rows;
    canvas.width=Math.round(wide*sharp); canvas.height=high*sharp;
    host.classList.toggle("wide",aspect>2);
    const c=canvas.getContext("2d");
    c.scale(sharp,sharp);
    range.type="range"; range.min=0; range.max=frames.length-1;
    range.setAttribute("aria-label",title);
    const play=document.createElement("button");
    play.type="button";
    row.append(canvas,play,range,time);
    if (frames.length===1) play.disabled=range.disabled=true;
    host.append(row);
    const colors=[], teams=[];
    for (const p of replay.players) {
        colors[1+p.slot]=p.color;
        c.fillStyle=p.color;
        teams[1+p.slot]=[1,3,5].map(i=>parseInt(c.fillStyle.slice(i,i+2),16));
    }
    const land=Uint8Array.from(atob(replay.land),v=>v.charCodeAt(0)), ground=landPicture(columns,rows,land);
    const realm=document.createElement("canvas");
    realm.width=w; realm.height=h;
    const realms=realm.getContext("2d"), tint=realms.createImageData(w,h);
    // Every sample stands for one tile of the staggered map.
    const spots=Array.from({length:w*h},(_,i)=>{
        const row=Math.floor(Math.floor(i/w)*rows/h);
        return [(Math.floor(i%w*columns/w)-(row&1)*.5)*tw,row*th];
    });
    // The roads of today. A picture of the past shows those that were there already.
    const roads=[], known=new Uint8Array(w*h);
    for (let i=0;i<columns*rows;i++) {
        const path=land[4*i+2]&7, col=i%columns, row=Math.floor(i/columns);
        if (!path) continue;
        const x=Math.round(col*w/columns)%w, y=Math.round(row*h/rows)%h;
        roads.push([(col-(row&1)*.5)*tw,row*th,path,y*w+x]);
        for (const [dx,dy] of [[0,0],[1,0],[-1,0],[0,1],[0,-1]]) known[(y+dy+h)%h*w+(x+dx+w)%w]=1;
    }
    const types=[10,11,21,22,24];
    let timer;
    function draw(n,entry) {
        const current=frames[n], cells=atob(current.data);
        const ownerAt = i => {
            const v=cells.charCodeAt(i), code=v&31;
            return code>=27 ? 1+(v>>5) : code%9;
        };
        const sites=[], used=i=>{const code=cells.charCodeAt(i)&31; return code>=9;};
        for (let i=0;i<cells.length;i++) {
            const code=cells.charCodeAt(i)&31, owner=ownerAt(i), team=teams[owner];
            tint.data.set(team ? [...team,255*territoryOpacity(ownerAt,owner,i%w,Math.floor(i/w),w,h)] : [0,0,0,0],4*i);
            if (code>=18) sites.push({i,code,color:colors[owner] ?? "#efddbc"});
        }
        realms.putImageData(tint,0,0);
        c.imageSmoothingQuality="high";
        c.drawImage(ground,-tw,-th/2,ground.width*tw/2,ground.height*th);
        c.drawImage(realm,-wide/w/2,-high/h/2,wide,high);
        // The samples lie on the corners of the picture: close the last half at its right and lower edge.
        c.drawImage(realm,0,0,1,h,wide-wide/w/2,-high/h/2,wide/w,high);
        c.drawImage(realm,0,0,w,1,-wide/w/2,high-high/h/2,wide,high/h);
        c.beginPath();
        for (const [x,y,path,i] of roads) {
            const col=i%w, near=used(i) || used(col ? i-1 : i) || used(col<w-1 ? i+1 : i) || used(i>=w ? i-w : i) || used(i+w<cells.length ? i+w : i);
            if (!near) continue;
            if (path&1) { c.moveTo(x,y); c.lineTo(x+tw,y); }
            if (path&2) { c.moveTo(x,y); c.lineTo(x+tw/2,y+th); }
            if (path&4) { c.moveTo(x,y); c.lineTo(x-tw/2,y+th); }
        }
        // And roads that are gone by now.
        for (let i=0;i<cells.length;i++) if (!known[i] && used(i)) {
            const col=i%w;
            for (const n of [col<w-1 ? i+1 : -1,col ? i+w-1 : -1,i+w,col<w-1 ? i+w+1 : -1])
                if (n>=0 && n<cells.length && !known[n] && used(n)) { c.moveTo(...spots[i]); c.lineTo(...spots[n]); }
        }
        c.lineCap="round";
        c.strokeStyle="#392817"; c.lineWidth=1.7; c.stroke();
        c.strokeStyle="#f3c47c"; c.lineWidth=.85; c.stroke();
        for (const {i,code,color} of sites.sort((a,b)=>a.code-b.code)) {
            const [x,y]=spots[i];
            drawMapSite(c,x,y,types[code-27] ?? 1,color,code<27 ? 1.5 : code===31 ? 4.6 : 3,.8);
        }
        const mark=sync?.(current.seconds,entry);
        if (mark?.cell>=0) {
            c.beginPath();
            c.arc(...spots[mark.cell],9,0,Math.PI*2);
            c.strokeStyle="#11281d"; c.lineWidth=3.5; c.stroke();
            c.strokeStyle="#ffe27a"; c.lineWidth=1.8; c.stroke();
        }
        range.value=n;
        time.textContent=clock(entry?.t ?? current.seconds);
        range.setAttribute("aria-valuetext",time.textContent);
    }
    function control(playing) {
        play.replaceChildren(menuGlyph(playing ? "pause" : "play"));
        play.setAttribute("aria-label",playing ? browserText("Pause","Pause") : browserText("Spielen","Play"));
    }
    function pause() {
        clearTimeout(timer);
        timer=undefined;
        control(false);
    }
    function step(n) {
        if (!row.getClientRects().length) return pause();
        if (document.hidden) { timer=setTimeout(()=>step(n),500); return; }
        draw(n);
        if (n===frames.length-1) return pause();
        control(true);
        timer=setTimeout(()=>step(n+1),Math.min(950,12000/frames.length));
    }
    play.onclick=()=>(clearTimeout(opening),timer) ? pause() : step(+range.value===frames.length-1 ? 0 : +range.value);
    range.onpointerdown=()=>{clearTimeout(opening);pause();};
    range.oninput=()=>{pause();draw(+range.value);};
    control(false);
    draw(frames.length-1);
    const fold = host.closest("details");
    // On the result page opening the chronicle plays the match from the start.
    let opening;
    const begin = () => {
        clearTimeout(opening);
        if (frames.length > 1 && !matchMedia("(prefers-reduced-motion: reduce)").matches)
            opening = setTimeout(() => { if (fold.open && !timer) step(0); }, 250);
    };
    fold?.addEventListener("toggle", () => {
        if (fold.open) begin();
        else { clearTimeout(opening); pause(); }
    });
    if (fold?.open) begin();
    return entry => {
        clearTimeout(opening);
        pause();
        const n=frames.findIndex(f=>f.seconds>=entry.t);
        draw(n<0 ? frames.length-1 : n,entry);
    };
}
