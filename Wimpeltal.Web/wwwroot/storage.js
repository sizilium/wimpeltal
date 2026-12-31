// Profiles from before the rename stay readable on the same origin.
// Never create, modify or delete the earlier database.
const previous = "siedler";
// Bind a running engine to one local profile. A different sign-in in
// another tab must never publish this engine's data to the next player.
const current = "wimpeltal";
const scopeKey = "wimpeltal.localProfile";
function readScope() {
    try { return localStorage.getItem(scopeKey) || ""; } catch { return ""; }
}
const scope = readScope();
export const profileKey = name => scope ? name + "." + scope : name;
export const currentProfile = () => readScope() === scope;
export function leaveProfile(nextCode) {
    if (!currentProfile()) throw Error("changed");
    const next = crypto.getRandomValues(new Uint32Array(4)).join("-");
    if (nextCode) localStorage.setItem("wimpeltal.playerCode." + next,nextCode);
    localStorage.setItem(scopeKey,next);
    localStorage.removeItem(profileKey("wimpeltal.playerCode"));
}

export function readPreference(key) {
    return localStorage.getItem(current + "." + key) ?? localStorage.getItem(previous + "." + key);
}

export async function withSaves(mode, action, name = profileKey(current)) {
    const database = await new Promise((resolve, reject) => {
        const request = indexedDB.open(name, 1);
        request.onupgradeneeded = () => {
            if (name === previous) {
                request.transaction.abort();
                resolve(null);
            } else request.result.createObjectStore("saves");
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
    if (!database) return;
    try {
        await new Promise((resolve, reject) => {
            const transaction = database.transaction("saves", mode);
            transaction.oncomplete = () => resolve();
            transaction.onabort = () => reject(transaction.error ?? new Error("IndexedDB transaction aborted"));
            action(transaction.objectStore("saves"));
        });
    } finally { database.close(); }
}

// A save the player deleted whose older copy lives on in the read-only
// earlier database. The mark is the array key ["deleted", "<name>.save"] in
// the current store, written in the same transaction as the deletion, so the
// copy cannot come back at the next start. Save keys are always strings:
// everything that lists saves ignores the mark.
export const deletedMark = key => ["deleted", key];

export async function readSaves(encode, legacySlots = new Set()) {
    const result = Object.create(null);
    const deleted = new Set();
    function collect(store) {
        const legacy = store.transaction.db.name === previous;
        const request = store.openCursor();
        request.onsuccess = () => {
            const cursor = request.result;
            if (!cursor) return;
            const key = cursor.key;
            if (!legacy && Array.isArray(key) && key.length === 2 && key[0] === "deleted" && typeof key[1] === "string")
                deleted.add(key[1]);
            if (typeof cursor.key === "string" && !(cursor.key in result) && !(legacy && deleted.has(key))) {
                if (store.transaction.db.name === previous) legacySlots.add(cursor.key);
                // Keep unreadable keys reserved. In particular, never pass an
                // untrusted scalar to the typed array length constructor.
                const value = cursor.value;
                const bytes = value instanceof Uint8Array ? value :
                    value instanceof ArrayBuffer || Array.isArray(value) ? new Uint8Array(value) : new Uint8Array();
                result[cursor.key] = encode(bytes);
            }
            cursor.continue();
        };
    }
    await withSaves("readonly", collect);
    if (!scope && (!indexedDB.databases || (await indexedDB.databases()).some(db => db.name === previous)))
        await withSaves("readonly", collect, previous);
    return result;
}

// An old database is a read-only source. First writes of migrated saves
// must create a new key, even if another tab has since imported that slot.
export async function commitSave(name, bytes, expected, legacySlots, stamp=Date.now()) {
    let changed = false;
    try {
        await withSaves("readwrite", store => {
            if (!expected?.length || legacySlots.has(name)) {
                store.add(bytes, name).onsuccess = () => store.put(stamp,["save-time",name]);
                return;
            }
            // Keep comparison and write in one transaction. A deleted slot
            // must not be silently recreated by a stale tab either.
            const request = store.get(name);
            request.onsuccess = () => {
                const value = request.result;
                const original = value instanceof ArrayBuffer ? new Uint8Array(value) : value;
                if (!(original instanceof Uint8Array || Array.isArray(original)) || original.length !== expected.length) {
                    changed = true;
                    return;
                }
                for (let i = 0; i < expected.length; ++i)
                    if (original[i] !== expected[i]) {
                        changed = true;
                        return;
                    }
                store.put(bytes, name).onsuccess = () => store.put(stamp,["save-time",name]);
            };
        });
    } catch (error) {
        if (error.name === "ConstraintError") return false;
        throw error;
    }
    if (changed) return false;
    legacySlots.delete(name);
    return true;
}

// Ask the browser once to keep this site's storage (saves, missions, resume
// slot) under storage pressure. Only after the player saved a game, never at
// page load. Firefox may show its own permission prompt; Chromium decides
// silently. A refusal changes nothing and is not asked again for 30 days.
let persistenceAsked = false;
export async function requestPersistence() {
    if (persistenceAsked || !navigator.storage?.persist) return;
    persistenceAsked = true;
    const key = current + ".persistAsked";
    try {
        if (Date.now() - Number(localStorage.getItem(key)) < 2592000000) return;
        if (await navigator.storage.persisted?.()) return;
        localStorage.setItem(key, String(Date.now()));
        await navigator.storage.persist();
    } catch {}
}
