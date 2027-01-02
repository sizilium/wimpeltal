import { credential, syncNow } from "./save-sync.js";
import { onlineSaves } from "./online-saves.js";
import { installFriends } from "./friends.js";
import { multiplayerUI } from "./multiplayer-ui.js";
import { setMultiplayerPlayers } from "./avatar.js";
import { setCoopSpeed, cancelHeldFast } from "./hud.js";

const id = () => crypto.getRandomValues(new Uint32Array(4)).join("-");
const errors = {self:"own", active:"busy", forbidden:"auth", notready:"paused"};

export function installMultiplayer({sheets,limitedDevice,invoke,version,enter,exit,profile,notifyChat}) {
    const build = version.match(/\d+\.\d+\.\d+/)?.[0];
    let room, previous, owner, timer, failures = 0, pending, playing = false, blocked = false;
    // Checksums waiting for the next poll, oldest first.
    const digests = [];
    // The service accepts 45 batches in ten seconds. A dragged slider orders
    // continuously; collect those for a moment instead of being locked out.
    const spacing = 250;
    let sent = -Infinity;
    const pause = () => Math.max(0,sent+spacing-performance.now());
    // Commands whose panels show the confirmed values, see distribution.js.
    const panelOrders = [16,18,22,23,25,32];
    let tick = 0, last = 0, queue = Promise.resolve(), scheduled = false;
    // A long replay (loading a saved match, returning after a while) hides the
    // map and uses the whole frame for the simulation.
    let loading = null;
    // The state of the match at one tick, so that nobody has to recalculate it
    // from the start. Any player's device can provide it, the service takes it
    // once two devices reported the same checksum. "tried" is the last attempt.
    const worlds = {tried:0,mark:0,busy:false,wanted:false};
    const worldReply = 25000;
    const events = [], outbox = [];
    const front = document.getElementById("front-menu");
    const contacts = installFriends({sheets,call:request,navigate,notifyChat});
    const slots = onlineSaves({request,current:()=>({room,owner}),run,credential,id});
    const ui = multiplayerUI({
        limitedDevice,
        characters:()=>invoke("SetupCharacters"),
        saves:slots.saves,save:slots.save,load:slots.load,remove:slots.remove,
        supportsSaves:()=>services?.multiSaves===1,
        friends:(mode=true)=>contacts.view(mode),invite:contacts.invite,
        sheets,profile,connected:()=>!!credential(),checkResume,
        configure:settings=>run("configure",settings),
        create:()=>run("host"),join:code=>run("join",{code}),
        start:()=>run("start",room?.restored > 1500 ? {loading:true} : {}),leave,wantWorld,waiting:()=>blocked,
        camera:()=>invoke("CameraView"),visit:(...place)=>invoke("ShowCameraView",...place),
        notifyChat,newMessageId:id,send:message=>run("chat",message),resumeGame:(waitingOnly=false)=>run("poll",{waitingOnly},true)
    });
    let retryDiscovery, discovering = false, asked = false, services, account = credential();
    function availability() {
        if (account !== credential()) {
            account = credential();
            if (room || previous || !document.getElementById("mp-overlay").hidden) reset();
        }
        if (credential() && !services && !discovering) discover();
        const online = !!credential() && services?.multiplayer === 1;
        ui.available(online,!asked && discovering);
        contacts.connect(online && services.friends === 1, services?.directChat === 1);
    }
    document.addEventListener("wimpeltal-sync",availability);
    window.addEventListener("storage",availability);
    async function navigate(key,action,args,after) {
        const close = document.querySelector(".game-profile .hub-close");
        if (key !== credential() || room) throw Error("conflict");
        const fromProfile = close?.getClientRects().length;
        if (fromProfile) {
            close.click();
            for (let i=0;front.hidden && i<30;i++)
                await new Promise(resolve=>requestAnimationFrame(resolve));
            if (front.hidden || key !== credential()) throw Error("auth");
            ui.open();
        } else if (!document.querySelector("#mp-setup")?.getClientRects().length) throw Error("conflict");
        front.setAttribute("aria-busy","true");
        try {
            return await ui.runInvitation(async () => {
                // A second device may still own a seat. A profile invitation is
                // never consent to restart the simulation or reuse a guest seat.
                if (fromProfile) {
                    let phase;
                    try { phase = await checkResume(); }
                    catch (e) { ui.status(e.message === "limited" ? "limited" : "offline"); return; }
                    if (key !== credential() || front.hidden) return;
                    if (phase === "playing") { ui.open(); return; }
                }
                if (!await run(action,args)) return;
                if (after && room?.phase==="waiting" && room.seat===0) {
                    try { return await after(); }
                    catch (e) { ui.status(e.message==="limited" ? "limited" : "failed"); }
                }
            });
        } finally { front.removeAttribute("aria-busy"); }
    }
    async function discover() {
        clearTimeout(retryDiscovery);
        if (!build || !window.isSecureContext || !credential() || !navigator.onLine || discovering) return;
        discovering = true;
        const controller = new AbortController();
        const timeout = setTimeout(()=>controller.abort(),6000);
        try {
            const res = await fetch("./save-sync?providers",{signal:controller.signal,mode:"same-origin",credentials:"omit",redirect:"error",cache:"no-store"});
            if (res.ok) services = await res.json();
            availability();
            if (res.status >= 500) retryDiscovery = setTimeout(discover,30000);
        } catch { if (navigator.onLine) retryDiscovery = setTimeout(discover,30000); }
        finally {
            discovering = false;
            asked = true;
            clearTimeout(timeout);
            if (services?.multiplayer !== 1) ui.available(false);
        }
    }
    availability();
    window.addEventListener("online",discover);

    async function request(key,action,args,op="multi") {
        if (!key || key !== credential()) throw Error("auth");
        // A delta belongs only to the exact playing snapshot sent with this
        // request. Lobby, resume and older services still return a full room.
        const base = op==="multi" && action==="poll" && room?.phase==="playing" &&
            room.room===args?.room && key===owner ? room : null;
        if (base) args = {...args,roster:base.roster ?? ""};
        const controller = new AbortController();
        const timeout = setTimeout(()=>controller.abort(),action==="world" ? worldReply : 6000);
        try {
            const response = await fetch("./save-sync",{
                method:"POST", mode:"same-origin",credentials:"omit",cache:"no-store",redirect:"error",
                headers:{"Content-Type":"application/json",Authorization:"Bearer "+key},
                body:JSON.stringify({op,action,version:build,...(op==="multi" ? {multiSeats:4,playerSettings:1,maxRuleset:75} : {}),...args}),signal:controller.signal
            });
            if (key !== credential() || response.status === 401) throw Error("auth");
            if (response.status === 429) throw Error("limited");
            const data = await response.json();
            if (key !== credential()) throw Error("auth");
            if (!response.ok) throw Error(errors[data.error] || data.error || "offline");
            if (base && data.delta===true) {
                if (base!==room || !base.roster) throw Error("offline");
                delete data.delta;
                return {...base,...data};
            }
            return data;
        } finally { clearTimeout(timeout); }
    }
    async function fetchWorld(key,data) {
        if (playing || data.phase !== "playing" || !(data.world > 0) || (data.replayUntil ?? data.tick) <= 1500) return;
        try {
            const world = await request(key,"world",{room:data.room});
            world.bytes = Uint8Array.from(atob(world.data),c=>c.charCodeAt(0));
            delete world.data;
            return world;
        } catch { /* The complete replay needs no stored world. */ }
    }
    // Decide at a checkpoint, before the simulation moves on.
    function offerWorld(at,hash) {
        if (worlds.busy || services?.worlds !== 1 || room.phase !== "playing") return;
        const period = limitedDevice() ? 15000 : 9000;
        const due = loading ? at === worlds.mark && room.seat === 0 :
            room.tick-at <= 250 && at-Math.max(room.world ?? 0,worlds.tried) >= (worlds.wanted ? 500 : period+500*room.seat);
        if (!due) return;
        worlds.tried = at;
        worlds.wanted = false;
        const bytes = invoke("MultiplayerWorld");
        if (bytes) sendWorld(owner,room.room,at,hash,bytes);
    }
    // A save loads quickly when it comes with a fresh state of the match.
    function wantWorld() {
        if (playing && !loading && tick-Math.max(room.world ?? 0,worlds.tried) > 1000) worlds.wanted = true;
    }
    async function sendWorld(key,match,at,hash,bytes) {
        worlds.busy = true;
        try {
            // The other device may still be busy with its own replay.
            for (let i=0;i<80 && room?.room===match && room.phase==="playing";i++) {
                await new Promise(resolve=>setTimeout(resolve,i ? 5000 : 1500));
                if (room?.room !== match) return;
                try {
                    const state = await request(key,"world",{room:match,tick:at,hash});
                    if (state.world >= at) return;
                    if (!state.ready) continue;
                    let text = "";
                    for (let p=0;p<bytes.length;p+=32768) text += String.fromCharCode(...bytes.subarray(p,p+32768));
                    await request(key,"world",{room:match,tick:at,hash,data:btoa(text)});
                    return;
                } catch (e) { if (["invalid","missing","auth","version"].includes(e.message)) return; }
            }
        } finally { worlds.busy = false; }
    }
    async function checkResume() {
        const key = credential();
        previous = null;
        ui.resume(false);
        if (!key) return;
        try {
            const match = await request(key,"poll",{peek:true});
            if (key === credential() && match.phase !== "closed") {
                previous = match.room;
                ui.resume(true,match.version !== build);
                return match.phase;
            }
        } catch (e) {
            if (e.message !== "missing") throw e;
        }
    }
    // Keep chat and leaving reachable while the map still shows an old tick.
    let speedRequest, slowTime = 0, tickCost = 0;
    function cancelFast() {
        if (!room?.coop || (speedRequest?.speed ?? room.speed) !== 4) return false;
        speedRequest = {speed:1};
        return true;
    }
    function readLetter() {
        if (!playing || room?.phase !== "playing") return;
        cancelHeldFast();
        if (cancelFast()) poll();
    }
    function changeSpeed(speed) {
        if (!playing || room?.phase !== "playing" || speed === 4 && (blocked || !room.coop)) return;
        speedRequest = {speed};
        poll();
    }
    const guard = event => {
        if (!blocked || event.target.closest?.("#direct-overlay,#direct-alert,#direct-open,#mp-overlay,#mp-dock,[data-hud=game],#game-menus .hub-close,[data-action=ShowSave],[data-action=ShowQuit],[data-action=CloseBox]")) return;
        if (event.type==="keydown" && event.key==="Escape") return;
        event.preventDefault();
        event.stopImmediatePropagation();
    };
    for (const type of ["pointerdown","touchstart","mousedown","click","keydown"])
        document.addEventListener(type,guard,{capture:true,passive:false});
    function leave() {
        if (!blocked || room?.phase !== "playing") return run("leave");
        // A stalled poll must not keep the player on the map. Only notify
        // this room, once, and never apply the reply to a later session.
        request(owner || credential(),"leave",{room:room.room}).catch(()=>{});
        reset();
        return true;
    }
    function reset(reason) {
        speedRequest = undefined;
        slowTime = tickCost = 0;
        loading = null;
        ui.progress(null);
        setCoopSpeed(null);
        blocked = false;
        clearTimeout(timer);
        room = previous = owner = pending = undefined;
        worlds.tried = worlds.mark = 0;
        worlds.wanted = false;
        digests.length = events.length = outbox.length = tick = failures = last = 0;
        ui.close();
        ui.resume(false);
        setMultiplayerPlayers([]);
        if (playing) {
            playing = false;
            document.documentElement.classList.remove("multiplayer","host","coop");
            delete document.documentElement.dataset.ruleset;
            invoke("MultiplayerStop");
            exit();
        }
        if (reason) { ui.open(); ui.status(reason); }
    }
    // The shared clock stands still until everybody is here and has loaded.
    const absent = () => room.players.some(p=>!p.online || p.loading);
    const pauseReason = () => room.players.some(p=>!p.online) ? "paused" : "othersLoading";
    function accept(next,world) {
        next.chat ??= room?.chat ?? [];
        if (next.phase === "closed") {
            if (next.desync || !playing) return reset(next.desync ? "desync" : "closed");
            // The other player may have dismissed their result while we were
            // still receiving the winning move. Finish our own timeline first.
            setCoopSpeed(null);
            loading = null;
            ui.progress(null);
            room = next;
            blocked = true;
            events.push(...next.events);
            ui.close();
            return;
        }
        room = next;
        if (next.phase === "playing") {
            setCoopSpeed(next.speed ?? 1, changeSpeed);
            setMultiplayerPlayers(next.players);
            if (!playing) {
                const params = [next.seat,next.seed,next.humans ?? 2,next.ai ?? 0,next.mapSize ?? 3];
                if (world) invoke("MultiplayerStageWorld",world.bytes,world.tick,world.hash);
                // A resume can go straight from the menu into a running world.
                // Always take the complete setup from the server, including for replays.
                const started = next.ruleset >= 59
                    ? invoke("MultiplayerStartRules",...params,next.supplies,next.skills,next.ruleset,
                        next.coop,next.rivers,next.victory,next.tribock,next.characters,next.faces,next.island ?? 0)
                    : next.supplies && next.skills
                    ? invoke(next.coop ? "MultiplayerStartCoop" : "MultiplayerStartPlayers",...params,next.supplies,next.skills,next.ruleset ?? 1)
                    : !next.coop && invoke("MultiplayerStartConfigured",...params);
                if (!started) return reset("failed");
                const replayUntil = next.replayUntil ?? next.tick;
                if (replayUntil > 0) invoke("MultiplayerReplayUntil", replayUntil);
                const at = world ? invoke("MultiplayerTick") : 0;
                if (at > 0) {
                    // Everything up to this tick is part of the world.
                    tick = at;
                    // Keep the orders given after it: the clock must not pass them
                    // while they are fetched a second time.
                    if (next.seq > world.seq) next.events = next.events.slice(next.events.length-(next.seq-world.seq));
                    else {
                        next.seq = world.seq;
                        next.events = [];
                    }
                    next.tick = Math.max(next.tick,at);
                }
                worlds.mark = Math.floor((next.restored ?? 0)/500)*500;
                if (at > 0 || replayUntil > 1500) loading = {from:at,until:Math.max(at,replayUntil),first:true};
                playing = true;
                document.documentElement.classList.add("multiplayer");
                document.documentElement.classList.toggle("coop",!!next.coop);
                document.documentElement.dataset.ruleset = next.ruleset ?? 1;
                document.documentElement.classList.toggle("host",next.seat===0 && services?.multiSaves===1);
                enter();
            }
            // Polling every 320 ms normally adds 64 ticks at 4x. Request
            // normal speed well before the 250-tick reconnect threshold.
            if (next.speed !== 4) slowTime = 0;
            else if (next.tick - tick >= 145) cancelFast();
            if (!loading && next.tick - tick > 6000) loading = {from:tick,until:next.tick};
            if (loading) {
                loading.until = Math.max(loading.until,next.tick);
                showProgress();
            }
            blocked = !!loading || next.tick - tick > 250 || absent();
            events.push(...next.events);
        }
        ui.update(next);
        ui.status(playing && absent() ? pauseReason() :
            next.tick - tick > 250 && !loading ? "reconnecting" : "");
    }
    function schedule(delay) {
        clearTimeout(timer);
        if (room && (room.phase !== "closed" || room.events.length >= 112) && !document.hidden) timer = setTimeout(poll,delay);
    }
    function poll() {
        if (!room || scheduled || document.hidden || (room.phase==="closed" && room.events.length < 112)) return;
        scheduled = true;
        run("poll").finally(()=>scheduled=false);
    }
    document.addEventListener("visibilitychange",()=>{
        if (document.hidden) clearTimeout(timer);
        else {
            if (playing) blocked = true;
            poll();
        }
    });
    window.addEventListener("offline",()=>{
        if (playing) { cancelFast(); blocked = true; ui.status("reconnecting"); }
    });
    window.addEventListener("online",poll);
    // One request at a time. Keep the exact same batch ID until acknowledged,
    // including when the server committed but its response was lost.
    function run(action,args={},resume=false) {
        const key = owner || credential(), expected = room?.room;
        // Bind actions to the lobby the host saw before waiting for an in-flight poll.
        if (room?.phase === "waiting") {
            if (action === "start" || action === "configure") args.lobbyRevision = room.lobbyRevision;
            if (action === "leave") args.waitingOnly = true;
        }
        queue = queue.then(async()=>{
            if (expected !== room?.room || (!room && action==="poll" && !resume)) return false;
            clearTimeout(timer);
            try {
                if (action==="leave" && room?.phase==="closed") { reset(); return true; }
                if (action==="leave" && !room) args.room = previous;
                else if (!room && !resume) {
                    // Profile sync can also include large solo saves. Never hold up joining for those.
                    await Promise.race([syncNow(),new Promise(resolve=>setTimeout(resolve,1500))]);
                }
                if (room) {
                    args.room = room.room;
                    args.seq = room.seq;
                    const latest = room.chat[room.chat.length-1];
                    if (latest) args.lastChat = latest.seat+":"+latest.id;
                }
                const requestSpeed = action==="poll" && playing ? speedRequest : undefined;
                if (requestSpeed) args.speed = requestSpeed.speed;
                if (action==="poll" && playing) {
                    if (!pending && outbox.length && !pause()) {
                        pending = {commands:outbox.splice(0,16),batchId:id()};
                        sent = performance.now();
                    }
                    Object.assign(args,pending);
                    if (digests.length) args.digest = digests[0];
                }
                if (action==="poll" && playing) args.loading = !!loading;
                if (resume) {
                    args.room = previous;
                    if (!args.waitingOnly) args.loading = true;
                }
                const data = await request(key,action,args);
                if (key !== credential() || expected !== room?.room) return false;
                if (action==="leave") { reset(); return true; }
                const world = await fetchWorld(key,data);
                if (key !== credential() || expected !== room?.room) return false;
                if (action==="poll") {
                    if (requestSpeed === speedRequest) speedRequest = undefined;
                    pending = undefined;
                    if (args.digest && args.digest === digests[0]) digests.shift();
                }
                failures = 0;
                owner = key;
                accept(data,world);
                schedule(speedRequest || data.events.length >= 112 ? 0 : outbox.length ? pause() : playing ? 320 : 1000);
                return true;
            } catch (e) {
                if (key !== credential() || expected !== room?.room) return false;
                const reason = e.message;
                if (reason === "stale" || (reason === "busy" && args.waitingOnly && action === "leave")) {
                    ui.status("lobbyChanged");
                    schedule(100);
                    return false;
                }
                if (reason === "busy" && args.waitingOnly) {
                    ui.open(); // host started during peek, ask before resuming
                    return false;
                }
                if (action==="leave") {
                    if (reason==="missing" || reason==="auth") reset();
                    else reset("offline");
                }
                else if (action==="configure" && room) {
                    ui.status(reason==="limited" ? reason : "settingsFailed");
                    schedule(250);
                }
                else if (action==="chat" && reason==="invalid") {
                    ui.status("badMessage");
                    schedule(1000);
                }
                else if (room && ["missing","auth","version","invalid","capacity"].includes(reason))
                    reset(reason==="missing" ? "expired" : reason);
                else {
                    const retry = room && action==="poll";
                    if (retry && playing) { cancelFast(); blocked = true; }
                    ui.status(reason==="missing" ? (resume?"expired":"invalid") :
                        retry ? "reconnecting" : /^[a-z]+$/.test(reason) ? reason : "offline");
                    schedule(retry ? Math.min(5000,500*2**failures++) : 1000);
                }
                return false;
            }
        });
        return queue;
    }
    // Later game minutes simulate more settlers and take longer. Weight the
    // bar accordingly, so that it moves evenly instead of stalling at the end.
    function showProgress() {
        const at = t => t**1.7;
        ui.progress(Math.min(1,(at(tick)-at(loading.from))/Math.max(1,at(loading.until)-at(loading.from))));
    }
    // Smooth the 50 Hz clock between replies, never predicting an unconfirmed
    // tick. Reconnect replays the ordered log in bounded slices.
    function pump(now) {
        if (!playing) return;
        if (now-last < 20) return;
        const elapsed = Math.floor((now-last)/20);
        last = now - (now-last)%20;
        // Draining consumes the engine queue, including reserved survey actions.
        // Keep them there if the connection went offline between input and frame.
        if (!blocked && room.phase !== "closed") {
            const orders = invoke("MultiplayerDrain");
            if (orders.length) {
                outbox.push(...orders);
                if (!failures) { if (pause()) schedule(pause()); else poll(); }
            }
        }
        const gap = room.tick-tick;
        if (room.coop && room.speed === 4 && speedRequest?.speed !== 1 && !failures) {
            // A string of >120 ms frames also indicates overload even when
            // polling just caught up. A single slow frame is harmless.
            slowTime = elapsed > 6 ? slowTime + Math.min(elapsed,15) : Math.max(0,slowTime-elapsed);
            if (slowTime >= 45 || elapsed >= 32) {
                cancelFast();
                poll();
            }
        }
        if (!gap && !events.length && !loading) {
            if (room.phase==="closed" && room.events.length < 112 && blocked && !slots.saving) {
                blocked = false;
                if (invoke("MultiplayerDigest").winner < 0) reset("closed");
            }
            return;
        }
        if (!loading) return advance(elapsed);
        const stop = performance.now() + 80;
        while (loading && playing && room.tick > tick && performance.now() < stop) advance(elapsed);
        if (!loading || !playing) return;
        if (tick >= loading.until || (loading.until === room.tick && room.tick - tick <= 250)) {
            const first = loading.first;
            loading = null;
            tickCost = 0;
            last = performance.now();
            if (first) invoke("MultiplayerLoaded");
            blocked = absent();
            ui.progress(null);
            ui.status(blocked ? pauseReason() : "");
            poll();
        } else showProgress();
    }
    function advance(elapsed) {
        const gap = room.tick-tick;
        const every = loading ? 5000 : 500;
        let checkpoint = tick - tick%every + every;
        // The saved tick is the same for everyone who loads this game.
        if (loading && worlds.mark > tick) checkpoint = Math.min(checkpoint,worlds.mark);
        const speed = room.speed === 4 ? 4 : 1;
        // Spread live catch-up over frames instead of holding the UI thread
        // for an entire backlog. Historical replays still use large slices.
        const live = !loading && room.coop && (gap <= 250 || speed === 4);
        const limit = loading ? Math.max(20, Math.min(500, Math.floor(40 / (tickCost || .4)))) :
            live ? Math.max(6, Math.min(48, Math.floor(45 / (tickCost || 1)))) : 200;
        const catchUp = loading ? gap : Math.ceil((gap-18*speed)/(live ? 4 : 1));
        const end = Math.min(room.tick,checkpoint,tick+Math.min(limit,Math.max(elapsed*speed,catchUp)));
        let count = 0;
        while (count < events.length && events[count][0] <= end) count++;
        const before = performance.now();
        const batch = count ? events.splice(0,count) : null;
        if (batch) {
            batch.push([end,-1,""]);
            if (!invoke("MultiplayerAdvance",JSON.stringify(batch))) return reset("desync");
        } else if (!invoke("MultiplayerAdvanceTo",end)) return reset("desync");
        if ((live || loading) && end-tick >= 4) {
            const sample = (performance.now()-before)/(end-tick);
            tickCost = tickCost ? .75*tickCost + .25*sample : sample;
        }
        tick = end;
        if (end === checkpoint) {
            const hash = invoke("MultiplayerChecksum");
            digests.push({tick,hash});
            if (digests.length > 8) digests.shift();
            offerWorld(tick,hash);
        }
        if (!batch || loading) return;
        // A shipment can fail after queuing (for instance if stock was used).
        // Confirm that exact order even when unrelated inputs are still queued.
        if (room.coop) for (const [,seat,raw] of batch) {
            if (seat !== room.seat) continue;
            const order = JSON.parse(raw);
            if ([26,27,28].includes(order[0])) window.dispatchEvent(new CustomEvent("wimpeltal-shipment",{detail:order}));
        }
        const own = ([,seat,order]) => seat === room.seat && panelOrders.includes(JSON.parse(order)[0]);
        if (batch.some(own) && !outbox.length && !pending && !events.some(own))
            window.dispatchEvent(new Event("wimpeltal-orders"));
    }
    return {pump,readLetter,save:ui.openSave,profileFriends:()=>contacts.view(false),get active(){return playing;},get loading(){return !!loading;},quit:ui.confirmLeave,finish:()=>run("leave")};
}
