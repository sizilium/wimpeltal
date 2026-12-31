import { showAdvice } from "./advice-history.js";
import { restoreCampaign } from "./campaign.js";
import { localProgress, acceptProgress, resetAvatarRevision } from "./profile-sync.js";
import { withSaves, deletedMark, profileKey, currentProfile, leaveProfile } from "./storage.js";

const key = profileKey("wimpeltal.playerCode"), retryKey = "wimpeltal.playerCode.retry";
const valid = /^[A-HJ-NP-Z2-9]{24}$/;
const pin = /^\d{8}$/;
// Why a typed code cannot be right yet: "length", "letters" or "" for a complete one.
export function codeProblem(value, recoveryOnly = false) {
    const code = value.toUpperCase().replace(/[\s-]/g,"");
    if (valid.test(code) || (!recoveryOnly && pin.test(code))) return "";
    return code.length===24 ? "letters" : "length";
}
export const credential = () => {
    try { return currentProfile() && localStorage.getItem(key) || ""; } catch { return ""; }
};
export function remaining() {
    try { return Math.max(0, Math.ceil((Number(localStorage.getItem(retryKey))-Date.now())/1000)); }
    catch { return 0; }
}
let legacySlots, recovery;
// The game keeps a separate in-memory file system in each open tab.
const external = new Set();
async function reflectOtherTabs() {
    if (!canPull()) return;
    for (const name of external) {
        external.delete(name);
        let slot;
        await withSaves("readonly",store=>{ store.get(name).onsuccess=e=>slot=e.target.result; });
        if (!canPull() || apply(name,bytesOf(slot),undefined) === false) {
            external.add(name);
            break;
        }
    }
}
let status = "idle", running, queued = false, apply, canPull, lastList, dirty = true;
export const syncStatus = () => status;
function notify(value) {
    status = value;
    document.dispatchEvent(new Event("wimpeltal-sync"));
}
async function request(code, op, args = {}) {
    if (!window.isSecureContext) throw Error("secure");
    const headers = {"Content-Type":"application/json"};
    if (code) headers.Authorization = "Bearer "+code;
    const controller = new AbortController();
    const timeout = setTimeout(()=>controller.abort(), op==="advisor" ? 3200 : op==="providers" ? 5000 : 45000);
    try {
        const res = await fetch("./save-sync", {method:"POST", body:JSON.stringify({op,...args}),
            headers, cache:"no-store", mode:"same-origin", redirect:"error", credentials:"omit",
            signal:controller.signal, referrerPolicy:"same-origin"});
        const data = await res.json();
        if (data.retry) localStorage.setItem(retryKey,String(Date.now()+data.retry*1000));
        if (op==="transfer" && res.status===409) throw Error(data.error==="seats" ? "seats" : "different");
        // One refused save (e.g. a name too long for the server) must not
        // look like a lost connection and hold up all the others.
        if (op==="put" && res.status===400) throw Error("format");
        if (!res.ok) throw Error(({401:"invalid",409:"changed",422:"format",429:"limited",507:"quota"})[res.status] || "offline");
        return data;
    } finally { clearTimeout(timeout); }
}

// A small check, only for a tip about to be shown. Offline and older
// services keep the local limit and merge receipts at the next profile sync.
async function reserveAdvice(key, id, seen) {
    const code = credential();
    if (!code || navigator.onLine === false) return;
    try {
        const result = await request(code,"advisor",{key,id,seen});
        if (credential() !== code) return {allowed:false};
        // A large save may be syncing. Confirm immediately, independently
        // of that queue. Lost replies are repaired by normal profile sync.
        return {allowed: result.allowed, seen: result.seen, finish: shown => {
            request(code,"advisor",{key,id,shown}).catch(() => {});
        }};
    } catch { return {allowed:credential() === code}; }
}
export const offerAdvice = (key, show) => showAdvice(key, show, reserveAdvice);

export async function connect(value) {
    if (credential()) return;
    let code = value?.toUpperCase().replace(/[\s-]/g,"");
    if (value === undefined) code = (await request("", "create")).code;
    else if (pin.test(code)) code = (await request("", "join", {pin:code})).code;
    else {
        if (!valid.test(code)) throw Error(codeProblem(code));
        await request(code, "login");
    }
    if (!currentProfile() || !valid.test(code) || credential()) throw Error("changed");
    await remember(code);
}

async function remember(code) {
    resetAvatarRevision();
    localStorage.setItem(key,code);
    localStorage.removeItem(retryKey);
    await syncCurrentGame();
}
export async function pair() { return (await request(credential(),"pair")).pin; }
function reloadProfile() {
    // Consume the flag in this tab only, including a tab signed out elsewhere.
    try { sessionStorage.setItem("wimpeltal.signedOut:" + location.pathname, "1"); } catch {}
    location.reload();
}
export async function disconnect() {
    const owner = credential();
    await syncCurrentGame();
    check(owner);
    // Keep unsent saves accessible until the server confirms the last sync.
    if (!["done","conflict"].includes(status)) throw Error("unsent");
    leaveProfile();
    reloadProfile();
}

function encode(bytes) {
    const parts = [];
    for (let i=0;i<bytes.length;i+=24576) parts.push(btoa(String.fromCharCode(...bytes.subarray(i,i+24576))));
    return parts.join("");
}
function decode(text) {
    const raw = atob(text), bytes = new Uint8Array(raw.length);
    for (let i=0;i<raw.length;i++) bytes[i]=raw.charCodeAt(i);
    return bytes;
}
async function hash(bytes) {
    const sum = await crypto.subtle.digest("SHA-256", bytes);
    return Array.from(new Uint8Array(sum), x=>x.toString(16).padStart(2,"0")).join("");
}
function bytesOf(value) {
    if (value === undefined) return null;
    if (value instanceof Uint8Array) return value;
    if (value instanceof ArrayBuffer || Array.isArray(value)) return new Uint8Array(value);
    throw Error("format");
}
function check(code) {
    if (credential() !== code) throw Error("changed");
}
const marker = name => ["sync",name];
const removed = name => ["sync-delete",name];
const attempted = name => ["sync-try",name];

// The server may have committed an upload whose reply never arrived, or the
// player saved or deleted the slot again while it was on its way. Note what
// is being sent, so the next list recognises this device's own revision
// instead of treating it as an edit from another device.
async function noteAttempt(profile, name, rev, hash) {
    try {
        await withSaves("readwrite",store=>{
            store.get(attempted(name)).onsuccess=e=>{
                const old=e.target.result;
                const hashes=old?.profile===profile && old.rev===rev ? old.hashes : [];
                store.put({profile,rev,hashes:[...hashes.filter(h=>h!==hash),hash].slice(-16)},attempted(name));
            };
        });
    } catch { /* Full storage must not prevent the upload itself. */ }
}
const ownRevision = (attempt,profile,remote) => !!remote && attempt?.profile===profile &&
    remote.rev===attempt.rev+1 && attempt.hashes.includes(remote.hash ?? null);

async function reconcile(code, profile, name, remote) {
    let slot, base, deletion, attempt, time;
    if (legacySlots?.has(name)) {
        let old;
        await withSaves("readonly", store=>{ store.get(name).onsuccess=e=>old=e.target.result; }, "siedler");
        if (old !== undefined) {
            check(code);
            await withSaves("readwrite", store=>{
                const mark=store.get(deletedMark(name)), current=store.get(name);
                current.onsuccess=()=>{ if (!mark.result && current.result===undefined) store.add(old,name); };
            });
        }
        legacySlots.delete(name);
    }
    await withSaves("readonly", store=>{
        store.get(name).onsuccess = e=>slot=e.target.result;
        store.get(marker(name)).onsuccess = e=>base=e.target.result;
        store.get(removed(name)).onsuccess = e=>deletion=e.target.result;
        store.get(attempted(name)).onsuccess = e=>attempt=e.target.result;
        store.get(["save-time",name]).onsuccess = e=>time=e.target.result;
    });
    if (base?.profile !== profile) base = null;
    if (ownRevision(attempt,profile,remote) && (base?.rev ?? 0) < remote.rev) {
        check(code);
        const known = {profile,rev:remote.rev,hash:remote.hash ?? null};
        await withSaves("readwrite",store=>{
            store.get(marker(name)).onsuccess=e=>{
                const old=e.target.result;
                if (credential()===code && (old?.profile!==profile || old.rev<known.rev)) store.put(known,marker(name));
            };
        });
        base = known;
    }
    const bytes = bytesOf(slot);
    if (bytes && (!bytes.length || bytes.length > 32 * 1024**2)) throw Error("format");
    const local = bytes ? await hash(bytes) : null;
    const upstream = remote?.hash ?? null;
    if (local === upstream && (base?.rev ?? 0) === (remote?.rev ?? 0) && !deletion) return;
    let result = remote, incoming, copy;
    const edited = bytes ? local !== base?.hash : !!(deletion && base?.hash);
    const diverged = (remote?.rev ?? 0) !== (base?.rev ?? 0);
    check(code);
    // An offline edit can be newer than a revision uploaded earlier on another
    // device. Compare actual save times, never upload order or duration played.
    if (!time && bytes) {
        try { time = JSON.parse(localStorage.getItem(profileKey("wimpeltal.saveTimes")))?.[name]; } catch {}
    }
    const dated = edited && diverged && bytes && upstream && Number.isSafeInteger(time) && time > 0 &&
        Number.isSafeInteger(remote.time) && remote.time > 0 && time !== remote.time;
    if (local !== upstream && edited && (dated ? time > remote.time : !diverged || remote?.hash === base?.hash)) {
        await noteAttempt(profile,name,remote?.rev ?? 0,local);
        check(code);
        result = await request(code, bytes?"put":"delete", {name,rev:remote?.rev ?? 0,time,
            data:bytes ? encode(bytes) : undefined});
        if (result.hash !== local) throw Error("format");
    } else if (local !== upstream) {
        if (!canPull()) return "pending";
        if (upstream) {
            const response = await request(code,"get",{name,rev:remote.rev});
            incoming = decode(response.data);
            if (await hash(incoming) !== upstream) throw Error("format");
        } else incoming = null;
        if (edited && bytes && !dated) {
            // Deterministic conflict name. Never overwrite another slot to make room.
            copy = name.slice(0,-5).slice(0,48).replace(/[\uD800-\uDBFF]$/,"")+" ("+local.slice(0,10)+").save";
        }
    }
    check(code);
    if (!result) return;
    let updated = false;
    const commit = async () => {
        if (incoming !== undefined && !canPull()) return "pending";
        await withSaves("readwrite", store=>{
            // Compare again inside the write transaction. A save in another tab always wins.
            const current = store.get(name), meta = store.get(marker(name)), gone = store.get(removed(name));
            gone.onsuccess = ()=>{
                const now = bytesOf(current.result);
                if (credential() !== code || (incoming !== undefined && !canPull()) || now?.length !== bytes?.length ||
                    now?.some((v,i)=>v!==bytes[i]) || gone.result !== deletion ||
                    (meta.result?.profile === profile ? meta.result.rev : 0) !== (base?.rev ?? 0)) return;
                if (copy) {
                    const proposed = copy;
                    let suffix = 1;
                    const preserve = () => {
                        store.get(copy).onsuccess = e=>{
                            if (e.target.result === undefined) store.add(bytes,copy);
                            else {
                                const other = bytesOf(e.target.result);
                                if (bytes.length === other.length && bytes.every((v,i)=>v===other[i])) return;
                                copy = proposed.slice(0,-5)+"-"+(++suffix)+".save";
                                preserve();
                            }
                        };
                    };
                    preserve();
                }
                if (incoming !== undefined) store.delete(["save-time",name]);
                if (incoming) store.put(incoming,name);
                if (incoming === null) { store.delete(name); store.put(Date.now(),deletedMark(name)); }
                store.put({profile,rev:result.rev,hash:result.hash},marker(name));
                store.delete(removed(name));
                store.delete(attempted(name));
                updated = true;
            };
        });
        if (!updated) return "pending";
        if (copy && apply(copy,bytes,Date.now()) === false) external.add(copy);
        if (incoming !== undefined && apply(name,incoming,result.time) === false) external.add(name);
        // A pre-profile server may have only the final save as evidence of a win.
        if (incoming) {
            try { await restoreCampaign({[name]:incoming}); }
            catch { return "partial"; }
        }
        return copy ? "conflict" : null;
    };
    if (incoming !== undefined && navigator.locks)
        return navigator.locks.request("wimpeltal-save:"+name.slice(0,-5),{ifAvailable:true}, lock=>lock?commit():"pending");
    return commit();
}

async function syncResume(code, profile, remote) {
    if (!recovery) return;
    const name = "@resume";
    return recovery.syncCloud({
        profile, hash, allowed:canPull, current:()=>credential()===code,
        upload(bytes,rev) {
            check(code);
            return request(code,bytes?"put":"delete",{name,rev,data:bytes?encode(bytes):undefined});
        },
        async download(slot) {
            check(code);
            const response = await request(code,"get",{name,rev:slot.rev});
            const data=decode(response.data);
            if (await hash(data)!==slot.hash) throw Error("format");
            return data;
        },
        async preserve(bytes,digest) {
            check(code);
            const file="Resume ("+digest.slice(0,16)+").save";
            await withSaves("readwrite",store=>{
                store.get(file).onsuccess=e=>{
                    if (!apiActive()) { store.transaction.abort(); return; }
                    const old=bytesOf(e.target.result);
                    if (!old) store.add(bytes,file);
                    else if (bytes.length!==old.length || bytes.some((v,i)=>v!==old[i])) store.transaction.abort();
                };
            });
            function apiActive() { return canPull() && credential()===code; }
            apply(file,bytes,Date.now());
        }
    },remote);
}

async function exchange(code) {
    check(code);
    await reflectOtherTabs();
    const sent = await localProgress();
    check(code);
    const {profile,slots,progress} = await request(code,"list",{progress:sent});
    check(code);
    if (!profile || !Array.isArray(slots)) throw Error("offline");
    let partial = progress?.v !== 1 || sent.unlocked === undefined;
    try { await acceptProgress(profile,sent,progress); }
    catch { partial = true; }
    check(code);
    let resume;
    try { resume = await syncResume(code,profile,slots.find(slot=>slot.name==="@resume")); }
    catch (error) {
        // A full recovery slot must not prevent named deletions from freeing space.
        if (!["quota","format","changed"].includes(error.message)) throw error;
        resume = error.message;
    }
    const list = JSON.stringify([profile,slots]);
    // A successful retry after a network failure must clear the offline status.
    if (status === "offline" || status === "limited") dirty = true;
    if (!partial && !resume && !dirty && lastList === list && !external.size) return status;
    dirty = false;
    lastList = null;
    const names = new Map(slots.map(slot=>[slot.name,slot]));
    names.delete("@resume");
    await withSaves("readonly", store=>{
        store.getAllKeys().onsuccess = e=>{
            for (const k of e.target.result) if (typeof k === "string" && k.endsWith(".save") && !names.has(k)) names.set(k,null);
        };
    });
    for (const k of legacySlots ?? []) if (!names.has(k)) names.set(k,null);
    let result = resume || "done";
    for (const [name,remote] of names) {
        try {
            const change = await reconcile(code,profile,name,remote);
            if (change === "conflict") { queued = true; result = change; }
            else if (change && result === "done") result = change;
        } catch (e) {
            if (!["format","quota"].includes(e.message)) throw e;
            result = e.message;
        }
    }
    if (external.size) result="pending";
    if (partial && result === "done") result="partial";
    if (result === "done") lastList = list;
    return result;
}
function problem(e) {
    return ["invalid","limited","secure","format","quota","changed"].includes(e.message) ? e.message : "offline";
}
export async function syncCurrentGame() {
    const code = credential();
    const captured = await recovery?.captureForSync();
    check(code);
    await syncNow();
    if (captured === false) notify("pending");
}

// Confirm the exact saved bytes, not an unrelated successful profile request.
export async function syncSaved(name, bytes) {
    const code = credential();
    if (!code) return false;
    try {
        const [digest] = await Promise.all([hash(bytes),syncNow()]);
        if (!["done","pending","partial","conflict"].includes(status)) return false;
        let known;
        await withSaves("readonly",store=>{store.get(marker(name)).onsuccess=e=>known=e.target.result;});
        return credential()===code && known?.hash===digest;
    } catch { return false; }
}

export function syncNow(force=true) {
    if (force) dirty = true;
    if (!credential() || !apply) return;
    if (running) { queued = true; return running; }
    running = (async()=>{
        let conflict = false;
        do {
            queued = false;
            const code = credential();
            if (!code) break;
            try {
                const result = await exchange(code);
                check(code);
                conflict ||= result === "conflict";
                notify(conflict && result==="done" ? "conflict" : result);
            } catch(e) {
                if (code===credential()) notify(problem(e));
            }
        } while (queued);
    })().finally(()=>running=null);
    return running;
}

export function initSync(update,allowed,legacy,resume) {
    recovery=resume;
    legacySlots=legacy;
    apply=update;
    canPull=allowed;
    window.addEventListener("wimpeltal-progress",()=>syncNow(false));
    window.addEventListener("online",()=>syncNow());
    window.addEventListener("storage",e=>{
        if (!currentProfile()) {
            if (canPull()) reloadProfile();
            else notify("changed");
            return;
        }
        if (e.key === key) { notify("idle"); syncNow(); }
        if (e.key === profileKey("wimpeltal.saveTimes") && credential()) {
            try {
                const before = JSON.parse(e.oldValue || "{}"), after = JSON.parse(e.newValue || "{}");
                for (const name of [...Object.keys(before), ...Object.keys(after)])
                    if (name.endsWith(".save") && before[name] !== after[name]) external.add(name);
                syncNow();
            } catch {}
        }
    });
    document.addEventListener("visibilitychange",()=>{ if (!document.hidden) syncNow(); });
    setInterval(()=>{ if (!document.hidden && credential() && (allowed() || ["offline","limited","changed"].includes(status))) syncNow(false); },60000);
    syncNow();
}


// Only the tab that started the login has the second, private half of the
// challenge. The provider never receives it or the Wimpeltal credential.
const signInKey = profileKey("wimpeltal.signIn");
export const providers = async () => {
    const controller=new AbortController();
    const timeout=setTimeout(()=>controller.abort(),5000);
    try {
        const response=await fetch("./save-sync?providers",{cache:"no-store",credentials:"omit",redirect:"error",mode:"same-origin",signal:controller.signal});
        if (!response.ok) return {};
        const config=await response.json();
        return credential() ? request(credential(),"providers") : config;
    } finally { clearTimeout(timeout); }
};
export async function startSignIn(provider, owner) {
    check(owner);
    const result = await request(owner,"authorize",{provider});
    check(owner);
    if (!result.proof || !result.state || !result.url?.startsWith("https://")) throw Error("invalid");
    sessionStorage.setItem(signInKey,JSON.stringify({provider,state:result.state,proof:result.proof,link:!!owner}));
    location.assign(result.url);
}

export async function transferProfile(owner,proof) {
    check(owner);
    await syncCurrentGame();
    check(owner);
    if (!["done","conflict"].includes(status)) throw Error("partial");
    const reply=await request(owner,"transfer",proof);
    check(owner);
    if (!reply.transferred) throw Error("different");
    if (proof.ticket) {
        if (!valid.test(reply.code)) throw Error("invalid");
        // The source database has already been merged server-side. Start a
        // fresh scope to avoid uploading the same conflict copies again.
        leaveProfile(reply.code);
    }
    location.reload();
}

export async function finishSignIn() {
    if (!location.hash.startsWith("#wimpeltal-sso=")) return;
    const params = new URLSearchParams(location.hash.slice(1));
    history.replaceState(null,"",location.pathname+location.search);
    try {
        const flow = JSON.parse(sessionStorage.getItem(signInKey));
        const owner = credential();
        if (!flow || flow.link !== !!owner || flow.state !== params.get("state") ||
            flow.provider !== params.get("wimpeltal-sso")) throw Error("invalid");
        sessionStorage.removeItem(signInKey);
        if (!params.get("code")) return "cancelled";
        const reply = await request(owner,"authenticate",{...flow,transfer:!!owner,authorization:params.get("code")});
        check(owner);
        if (!currentProfile()) throw Error("changed");
        if (owner && reply.transfer) return {ticket:reply.transfer,provider:flow.provider,owner};
        if (!owner) {
            if (!valid.test(reply.code)) throw Error("invalid");
            await remember(reply.code);
        } else await syncNow();
        return "success";
    } catch (error) {
        return error.message==="changed" ? "taken" : "error";
    }
}
