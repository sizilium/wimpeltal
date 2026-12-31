// Wimpeltal offline worker.
//
// A page that came from the host is left alone completely: none of its
// requests is answered or even forwarded by this worker. Only the request for
// the page itself goes through here, network first. If that fails, the page
// is answered from the complete snapshot of one game version that the page
// side stored (offline.js), and from then on this start takes all its files
// from the same snapshot, so that one start never mixes two versions.
// The worker stores no game file itself and knows no version, so an older
// worker stays harmless after an update or after a rollback of the package.
// To remove it everywhere: set "offline": false in game-config.json (the page
// then unregisters it and deletes the snapshots). If the page itself cannot
// load, also replace this file on the host by Hosting/sw-kill.js.
const PREFIX = "wimpeltal-offline-", DONE = "offline-complete", SESSION = "offline-session";

// Per page: the name of the snapshot its start came from, or false for a page
// from the host. Two tabs, or the game embedded in another page, do not share
// their kind of start.
const pages = new Map();
// The same for the page of the latest start, kept as a note in that snapshot:
// the browser may stop an idle worker at any time, and the next instance has
// an empty list. undefined = not read yet.
let last;
let writing = Promise.resolve();

// Snapshots are stored without query strings (?v=, ?art=, ?lang=).
function address(request) {
    const plain = new URL(request.url);
    plain.search = "";
    plain.hash = "";
    if (request.mode === "navigate" && plain.pathname.endsWith("/")) plain.pathname += "index.html";
    return plain.href;
}

const snapshots = async () => (await caches.keys()).filter(name => name.startsWith(PREFIX)).reverse();

// Only a snapshot that carries its completion mark is used: a half stored
// version would start and then miss a file.
async function newest() {
    for (const name of await snapshots())
        if (await (await caches.open(name)).match(self.registration.scope + DONE)) return name;
    return null;
}

// Always the snapshot the start began with, never a newer one stored meanwhile.
async function stored(name, request) {
    if (!name || !await caches.has(name)) return null;
    return await (await caches.open(name)).match(address(request), { ignoreVary: true }) ?? null;
}

function remember(id, name) {
    if (pages.size > 40) pages.clear();
    pages.set(id, name);
    if (last === name) return writing;
    last = name;
    const note = self.registration.scope + SESSION;
    // One after the other: a late write must not undo a later one.
    writing = writing.then(async () => {
        for (const other of await snapshots()) {
            const cache = await caches.open(other);
            if (other === name) await cache.put(note, new Response("1"));
            else await cache.delete(note);
        }
    }).catch(() => {});
    return writing;
}

async function recall() {
    if (last === undefined) {
        await writing;
        let found = false;
        for (const name of await snapshots()) {
            const cache = await caches.open(name);
            if (await cache.match(self.registration.scope + DONE) && await cache.match(self.registration.scope + SESSION)) {
                found = name;
                break;
            }
        }
        if (last === undefined) last = found;
    }
    return last;
}

// Keeping the note must never be able to fail the page it belongs to.
function keep(event, id, name) {
    try {
        event.waitUntil(remember(id, name));
    } catch {}
}

self.addEventListener("install", () => self.skipWaiting());

self.addEventListener("fetch", event => {
    const request = event.request;
    if (request.method !== "GET" || !request.url.startsWith(self.registration.scope)) return;
    // Media elements ask for byte ranges; leave those to the browser. The page
    // marks the requests that fill a snapshot: they must reach the host.
    if (request.headers.has("range") || request.destination === "audio" || request.destination === "video" ||
        request.headers.has("x-offline-store")) return;
    if (new URL(request.url).pathname.endsWith("/save-sync")) return;
    if (request.mode === "navigate") {
        const id = event.resultingClientId || "";
        event.respondWith(fetch(request).then(response => {
            keep(event, id, false);
            return response;
        }, async error => {
            const name = await newest().catch(() => null);
            const hit = await stored(name, request).catch(() => null);
            if (!hit) throw error;
            keep(event, id, name);
            // The graphics preference may have changed since the last online
            // start. Only an offline navigation may constrain the renderer.
            if (address(request) === self.registration.scope + "index.html") {
                const mark = await (await caches.open(name)).match(self.registration.scope + DONE);
                const stored = mark ? await mark.json() : {};
                // The page chooses Lite when the tablet runtime is not in the snapshot.
                if (mark && (stored.compact || !stored.tablet)) {
                    const headers = new Headers(hit.headers);
                    headers.delete("Content-Length");
                    headers.delete("Content-Encoding");
                    return new Response((await hit.text()).replace("<html ", stored.compact ? "<html data-offline-compact " : "<html ")
                        .replace(stored.tablet ? "" : /<meta name="tablet-runtime"[^>]*>/, ""), {headers});
                }
            }
            return hit;
        }));
        return;
    }
    const known = pages.get(event.clientId || "");
    if (known === false || known === undefined && last === false) return;
    event.respondWith((async () => {
        const name = known ?? await recall().catch(() => false);
        const hit = name ? await stored(name, request).catch(() => null) : null;
        return hit ?? fetch(request);
    })());
});
