import { profileKey } from "./storage.js";
// A private slot outside the named saves. Only read the small revision on
// startup, and fetch the full game when the player chooses to continue.
const interval = 60000;

export function recoverySlot(invoke, offer, warn, onCommit, linked) {
    let db, opening, revision, unreadable, session, owner, format;
    let due = Infinity, background = false, blocked = false, halted = false;

    function connect() {
        if (db) return Promise.resolve();
        if (!opening) opening = new Promise((resolve, reject) => {
            const request = indexedDB.open(profileKey("wimpeltal-recovery"), 1);
            request.onupgradeneeded = () => request.result.createObjectStore("game");
            request.onerror = () => reject(request.error);
            request.onblocked = () => reject(new Error("Recovery storage blocked"));
            request.onsuccess = () => {
                const connection = request.result;
                connection.onversionchange = connection.onclose = () => {
                    connection.close();
                    if (connection === db) db = undefined;
                };
                db = connection;
                resolve();
            };
        }).finally(() => { opening = undefined; });
        return opening;
    }

    function newRevision(version = format) {
        return "v" + version + "-" + crypto.getRandomValues(new Uint32Array(4)).join("-");
    }

    function read(claim) {
        return new Promise((resolve, reject) => {
            const tx = db.transaction("game", claim ? "readwrite" : "readonly");
            const store = tx.objectStore("game");
            const head = store.get("revision");
            const data = claim ? store.get("snapshot") : store.count("snapshot");
            // Claim the revision before loading. The old tab can no longer
            // replace or delete the snapshot while this game is starting.
            let claimed;
            if (claim) data.onsuccess = () => {
                if (revision && head.result === revision && data.result instanceof Uint8Array && data.result.length) {
                    claimed = newRevision(revision.slice(1, revision.indexOf("-")));
                    store.put(claimed, "revision");
                }
            };
            tx.onabort = () => reject(tx.error);
            tx.oncomplete = () => resolve({id: claim ? claimed : head.result, data: data.result});
        });
    }

    async function init(currentFormat) {
        format = currentFormat;
        try {
            await connect();
            const {id, data} = await read(false);
            if (id !== undefined || data) {
                const version = typeof id === "string" && /^v([1-9]\d*)-/.exec(id);
                if (!version || +version[1] > format || !data) throw new Error("Invalid recovery slot");
            }
            blocked = !!id && id === unreadable;
            if (revision !== id) owner = undefined;
            revision = id;
            offer(!!revision);
        } catch {
            // Never replace an unreadable slot with the first game of a new tab.
            blocked = true;
        }
    }

    // Keep the connection open so backgrounding can enqueue a transaction
    // immediately. A failed or interrupted transaction preserves the last pair.
    function write(bytes, writer = session, complete) {
        const tx = db.transaction("game", "readwrite");
        const store = tx.objectStore("game");
        const check = store.get("revision");
        const next = bytes ? newRevision() : undefined;
        let conflict = false, changed = false;
        check.onsuccess = () => {
            // Compare inside the transaction, including when quitting. Another
            // tab may have resumed this settlement in the meantime.
            if (check.result !== revision) {
                conflict = true;
                return;
            }
            // A failed first save of a new game must not give that game
            // ownership of a previous session's last usable snapshot.
            if (!bytes && owner !== writer) return;
            changed = true;
            store.put(true, "pending");
            if (bytes) {
                store.put(bytes, "snapshot");
                store.put(next, "revision");
            } else {
                store.delete("snapshot");
                store.delete("revision");
            }
        };
        tx.oncomplete = () => {
            if (conflict) {
                blocked = true;
                if (!session) init(format);
                else warn();
            } else if (changed) {
                revision = next;
                owner = bytes ? writer : undefined;
                if (!bytes) offer(false);
                if (!complete) onCommit?.();
            }
            complete?.(changed && !conflict);
        };
        tx.onabort = () => {
            complete?.(false);
            if (!bytes && !session) init(format);
            warn();
        };
    }

    async function noteAttempt(profile, rev, hash) {
        try {
            await new Promise((resolve,reject)=>{
                const tx = db.transaction("game","readwrite"), store = tx.objectStore("game");
                store.get("attempt").onsuccess = e=>{
                    const old = e.target.result;
                    const hashes = old?.profile === profile && old.rev === rev ? old.hashes : [];
                    store.put({profile,rev,hashes:[...hashes.filter(h=>h!==hash),hash].slice(-16)},"attempt");
                };
                tx.oncomplete = resolve;
                tx.onabort = ()=>reject(tx.error);
            });
        } catch { /* Full storage must not prevent the upload itself. */ }
    }

    // The resume slot has its own IndexedDB transaction and ownership rules.
    // The server's revision is independent of the local tab's claim token.
    async function syncCloud(api, remote) {
        if (!format || blocked || halted) return "pending";
        await connect();
        const snapshot = await new Promise((resolve,reject)=>{
            const tx = db.transaction("game");
            const store = tx.objectStore("game");
            const head = store.get("revision"), last = store.get("cloud"), pending = store.get("pending");
            const attempt = store.get("attempt");
            let data;
            pending.onsuccess = ()=>{
                if (head.result && (pending.result || last.result?.profile !== api.profile))
                    data = store.get("snapshot");
            };
            tx.oncomplete = ()=>resolve({id:head.result, last:last.result, dirty:pending.result, bytes:data?.result, attempt:attempt.result});
            tx.onabort = ()=>reject(tx.error);
        });
        if (snapshot.id !== revision) {
            if (!session) await init(format);
            return "pending";
        }
        // The server may have stored a checkpoint whose reply got lost. It is
        // this device's own older state, never a competing one: continue from
        // it instead of replacing the newer game here with it later.
        const tried = snapshot.attempt;
        if (remote && tried?.profile === api.profile && remote.rev === tried.rev + 1 &&
            tried.hashes.includes(remote.hash ?? null) &&
            (snapshot.last?.profile !== api.profile || snapshot.last.rev < remote.rev)) {
            if (!api.current()) return "pending";
            const known = {profile:api.profile,rev:remote.rev,hash:remote.hash ?? null};
            let adopted = false;
            await new Promise((resolve,reject)=>{
                const tx = db.transaction("game","readwrite"), store = tx.objectStore("game");
                store.get("cloud").onsuccess = e=>{
                    const last = e.target.result;
                    if (last?.profile !== snapshot.last?.profile || last?.rev !== snapshot.last?.rev) return;
                    store.put(known,"cloud");
                    adopted = true;
                };
                tx.oncomplete = resolve;
                tx.onabort = ()=>reject(tx.error);
            });
            if (!adopted) return "pending";
            snapshot.last = known;
        }
        const base = snapshot.last?.profile === api.profile ? snapshot.last : null;
        const bytes = snapshot.bytes;
        const upstream = remote?.hash ?? null;
        const pending = !!snapshot.dirty || (!base && !!snapshot.id);
        if (!pending && (remote?.rev ?? 0) === (base?.rev ?? 0)) return;
        if (pending && snapshot.id && !(bytes instanceof Uint8Array && bytes.length)) return "format";
        const local = pending ? (bytes ? await api.hash(bytes) : null) : base?.hash ?? null;
        // pagehide can write an identical final snapshot after the upload.
        // That alone is not a competing branch when the other device quits.
        const edited = pending && local !== (base?.hash ?? null);
        const diverged = (base?.rev ?? 0) !== (remote?.rev ?? 0);
        let result = remote, incoming, copied = false, uploaded = false;
        // A late upload or a quit on another device cannot overwrite a newer checkpoint.
        if (local !== upstream && edited && !diverged) {
            await noteAttempt(api.profile, remote?.rev ?? 0, local);
            if (!api.current()) return "pending";
            result = await api.upload(bytes, remote?.rev ?? 0);
            uploaded = true;
            if (result.hash !== local) return "format";
        } else if (local !== upstream) {
            if (session || !api.allowed()) return "pending";
            incoming = upstream ? await api.download(remote) : null;
            if (incoming) {
                const header = new TextDecoder().decode(incoming.subarray(0,256));
                const version = /save_format = (\d+)/.exec(header);
                if (!version || Number(version[1]) > format) return "format";
            }
            if (edited && bytes) {
                await api.preserve(bytes,local);
                copied = true;
            }
        }
        if (!api.current()) return "pending";
        let committed = false;
        const next = incoming ? newRevision() : undefined;
        await new Promise((resolve,reject)=>{
            const tx = db.transaction("game","readwrite");
            const store = tx.objectStore("game");
            const head=store.get("revision"), last=store.get("cloud");
            last.onsuccess=()=>{
                if (!api.current() || (!uploaded && head.result !== snapshot.id) ||
                    last.result?.profile !== snapshot.last?.profile || last.result?.rev !== snapshot.last?.rev ||
                    (incoming !== undefined && (session || blocked || !api.allowed()))) return;
                if (incoming) {
                    store.put(incoming,"snapshot");
                    store.put(next,"revision");
                } else if (incoming === null) {
                    store.delete("snapshot");
                    store.delete("revision");
                }
                store.put({profile:api.profile,rev:result?.rev ?? 0,hash:result?.hash ?? null},"cloud");
                store.delete("attempt");
                if (head.result === snapshot.id) store.delete("pending");
                committed = true;
            };
            tx.oncomplete=resolve;
            tx.onabort=()=>reject(tx.error);
        });
        if (!committed) return "pending";
        if (incoming !== undefined && !session) {
            revision = next;
            owner = undefined;
            offer(!!revision);
        }
        return copied ? "conflict" : null;
    }

    function checkpoint(complete) {
        due = performance.now() + (linked?.() ? 30000 : interval);
        // After a failure the engine state may be half updated. The last
        // completed snapshot stays the one the player resumes.
        if (halted) return false;
        try {
            if (!format || blocked) return warn();
            if (!db) {
                const current = session;
                connect().then(() => {
                    if (current === session) checkpoint();
                }).catch(warn);
                return;
            }
            const bytes = invoke("RecoverySnapshot");
            if (!bytes) return;
            if (!(bytes instanceof Uint8Array) || !bytes.length) throw new Error("Invalid snapshot");
            write(bytes, session, complete);
            return true;
        } catch { warn(); }
        return false;
    }

    function hide() {
        if (!session || background || halted) return;
        background = true;
        checkpoint();
    }
    function show() {
        background = false;
        if (!db && !blocked) connect().catch(warn);
    }
    document.addEventListener("visibilitychange", () => document.hidden ? hide() : show());
    window.addEventListener("pagehide", hide);
    window.addEventListener("pageshow", () => { if (session) show(); });
    document.addEventListener("freeze", hide);
    document.addEventListener("resume", show);

    return {
        init, syncCloud,
        async captureForSync() {
            if (!session) return true;
            if (!db) await connect();
            return new Promise(resolve=>{
                if (!checkpoint(resolve)) resolve(false);
            });
        },
        begin() {
            session ??= {};
            background = false;
            due = performance.now() + 10000;
        },
        tick(now) {
            if (session && !background && now >= due) checkpoint();
        },
        // Write a snapshot now, while the engine state is known to be
        // intact, e.g. when only the graphics context was lost.
        flush() {
            return !!session && checkpoint() === true;
        },
        // Never write again in this page. Called once a failure stopped
        // the game; pagehide and visibilitychange keep the last good pair.
        halt() {
            halted = true;
            due = Infinity;
        },
        // The session of the game in progress (an opaque token), so a caller
        // can later end exactly that game's session and no newer one.
        get current() { return session; },
        finish(expected) {
            // Only a confirmed return to the main menu ends this session.
            // A late call for a game that already ended (e.g. a second tap on
            // the result page after the next game began) must not end the
            // new game's session.
            if (expected !== undefined && expected !== session) return;
            const writer = session;
            session = undefined;
            if (!writer || !format) return;
            if (blocked) {
                init(format);
                return;
            }
            if (owner === writer) offer(false);
            const discard = () => write(null, writer);
            const failed = () => {
                warn();
                if (!session) init(format);
            };
            if (!db) connect().then(discard).catch(failed);
            else try { discard(); } catch { failed(); }
        },
        async resume() {
            if (!db) await connect();
            const {id, data} = await read(true);
            if (!id) {
                await init(format);
                return false;
            }
            revision = id;
            // A failed load must not be erased by the next new game.
            blocked = true;
            unreadable = id;
            if (!invoke("ResumeGame", data)) return false;
            blocked = false;
            unreadable = undefined;
            owner = session = {};
            return true;
        }
    };
}
