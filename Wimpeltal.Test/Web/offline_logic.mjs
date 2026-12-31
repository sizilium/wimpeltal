// Run with node Wimpeltal.Test/Web/offline_logic.mjs
// Offline play has two halves: sw.js (the worker) and offline.js (the page side
// that stores one complete snapshot per game version). This test runs both
// against a stand-in for the browser's Cache Storage and network. The rules it
// holds: a page that came from the host gets nothing from a snapshot and none
// of its files passes through the worker, a start from the snapshot takes all
// its files from it, a half stored snapshot is never used, a deploy during
// storing discards the snapshot, and switching offline play off removes worker
// and snapshots only.
import { readFileSync } from "node:fs";
import { fileURLToPath, pathToFileURL } from "node:url";
import { dirname, join } from "node:path";
import vm from "node:vm";

const root = join(dirname(fileURLToPath(import.meta.url)), "..", "..");
const www = join(root, "Wimpeltal.Web", "wwwroot");
let checks = 0;
const problems = [];
const check = (ok, message) => { checks++; if (!ok) problems.push(message); };
const BASE = "https://game.example/play/";

// --- stand-ins ---------------------------------------------------------------
function storage(options = {}) {
    const all = new Map();
    const cache = () => {
        const items = new Map();
        return {
            items,
            match: async key => items.has(String(key)) ? new Response(items.get(String(key))) : undefined,
            put: async (key, response) => {
                if (options.full?.(String(key))) throw Object.assign(new Error("no room"), { name: "QuotaExceededError" });
                if (!options.forgetful) items.set(String(key), await response.text());
            },
            delete: async key => items.delete(String(key)),
        };
    };
    return {
        all,
        keys: async () => [...all.keys()],
        has: async name => all.has(name),
        open: async name => { if (!all.has(name)) all.set(name, cache()); return all.get(name); },
        delete: async name => all.delete(name),
    };
}
function request(url, extra = {}) {
    return { url, method: "GET", mode: "cors", destination: "", ...extra, headers: new Headers(extra.headers ?? {}) };
}

// --- sw.js ---------------------------------------------------------------------
function worker(path, caches, network) {
    const listeners = {};
    const state = { skipped: false, unregistered: false, network, forwarded: 0 };
    const self = {
        registration: { scope: BASE, unregister: async () => { state.unregistered = true; } },
        skipWaiting: () => { state.skipped = true; },
        addEventListener: (type, handler) => { listeners[type] = handler; },
    };
    vm.runInNewContext(readFileSync(path, "utf8"),
        { self, caches, fetch: (...args) => { state.forwarded++; return state.network(...args); }, URL, Response, Headers, console });
    // Returns undefined when the worker leaves the request to the browser.
    // tab: the page the request belongs to; a request for a page names the page it will become.
    const ask = (req, tab = "tab1") => {
        let answer;
        const waits = [];
        const page = req.mode === "navigate";
        listeners.fetch?.({ request: req, clientId: page ? "" : tab, resultingClientId: page ? tab : "",
            respondWith: promise => { answer = promise; },
            waitUntil: p => { if (state.strict) throw new DOMException("too late", "InvalidStateError"); waits.push(p); } });
        return answer?.then(async response => { await Promise.all(waits); return response; });
    };
    const text = async (req, tab) => (await ask(req, tab)).text();
    const fails = (req, tab) => ask(req, tab).then(() => false, error => error instanceof TypeError);
    const run = async type => { let wait; listeners[type]?.({ waitUntil: p => { wait = p; } }); await wait; };
    return { ask, text, fails, run, state, listeners };
}
const SW = join(www, "sw.js");
const DONE = BASE + "offline-complete";
const down = async () => { throw new TypeError("Failed to fetch"); };
const up = async () => new Response("live");
const navigate = { mode: "navigate" };
async function snapshotOf(caches, name, page = "page", complete = true) {
    const snap = await caches.open(name);
    for (const [path, body] of [["index.html", page], ["wimpeltal.js", "code"], ["main-castle.webp", "art"],
        ["game-config.json", "config"], ["_framework/blazor.boot.json", "boot"]])
        snap.items.set(BASE + path, body);
    if (complete) snap.items.set(DONE, "{}");
    return snap;
}

{   // a page from the host: the worker forwards the page and nothing else
    const caches = storage();
    await snapshotOf(caches, "wimpeltal-offline-aaaa");
    const sw = worker(SW, caches, up);
    check(sw.ask(request(BASE + "crash-report.php", { method: "POST" })) === undefined, "sw: POST must be left to the browser");
    check(sw.ask(request("https://other.example/x.js")) === undefined, "sw: requests outside the game folder must be left alone");
    check(sw.ask(request(BASE.replace("/play/", "/") + "x.js")) === undefined, "sw: requests above the game folder must be left alone");
    check(sw.ask(request(BASE + "audio/talwind.mp3", { headers: { Range: "bytes=0-" } })) === undefined, "sw: range requests must be left to the browser");
    check(sw.ask(request(BASE + "audio/talwind.mp3", { destination: "audio" })) === undefined, "sw: media requests must be left to the browser");
    check(sw.ask(request(BASE + "index.html", { headers: { "X-Offline-Store": "1" } })) === undefined,
        "sw: the requests that fill a snapshot must go to the host, never to the snapshot");
    check(await sw.text(request(BASE + "index.html", navigate)) === "live", "sw: online the page must come from the network");
    const before = sw.state.forwarded;
    check(sw.ask(request(BASE + "wimpeltal.js?v=0123")) === undefined && sw.ask(request(BASE + "_framework/blazor.boot.json")) === undefined,
        "sw: the files of a page from the host must not pass through the worker");
    // the connection drops in the middle of that start: still nothing from the snapshot
    sw.state.network = down;
    check(sw.ask(request(BASE + "main-castle.webp?art=AB12")) === undefined && sw.state.forwarded === before,
        "sw: a page from the host must get nothing from the snapshot, even when the network fails");
    await sw.run("install");
    check(sw.state.skipped, "sw: a new worker must take over without waiting");
    check(!/clients\.claim/.test(readFileSync(SW, "utf8")), "sw: must not claim pages of a running first visit");
}
{   // Only the stored page needs the compact hint, even after a settings change.
    const caches = storage();
    const snap = await snapshotOf(caches, "wimpeltal-offline-aaaa", '<html lang="de">');
    snap.items.set(DONE, JSON.stringify({compact:true}));
    const sw = worker(SW, caches, down);
    check((await sw.text(request(BASE, navigate))).includes("data-offline-compact"), "sw: compact start");
}
{   // The stored page offers the tablet runtime only when the snapshot has it.
    for (const tablet of [true, false]) {
        const caches = storage();
        const snap = await snapshotOf(caches, "wimpeltal-offline-aaaa", '<html lang="de"><meta name="tablet-runtime" content="_framework/tablet/">');
        snap.items.set(DONE, JSON.stringify({ tablet }));
        const page = await worker(SW, caches, down).text(request(BASE, navigate));
        check(page.includes("tablet-runtime") === tablet && !page.includes("data-offline-compact"), "sw: tablet start " + tablet);
    }
}
{   // without network: the page and then the whole start come from the snapshot
    const caches = storage();
    await snapshotOf(caches, "wimpeltal-offline-aaaa");
    const sw = worker(SW, caches, down);
    check(await sw.text(request(BASE + "index.html?lang=en", navigate)) === "page", "sw: offline index.html?lang= must come from the snapshot");
    check(await sw.text(request(BASE, navigate)) === "page", "sw: offline the folder address must open index.html");
    check(await sw.text(request(BASE + "wimpeltal.js?v=0123")) === "code", "sw: offline a script with ?v= must come from the snapshot");
    check(await sw.text(request(BASE + "main-castle.webp?art=AB12")) === "art", "sw: offline art with ?art= must come from the snapshot");
    check(await sw.text(request(BASE + "_framework/blazor.boot.json")) === "boot", "sw: offline the boot description must come from the snapshot");
    check(await sw.fails(request(BASE + "missing.webp")), "sw: a file outside the snapshot must fail like without a worker");
    // the network comes back in the middle of that start: the start stays on its snapshot
    sw.state.network = up;
    check(await sw.text(request(BASE + "wimpeltal.js?v=0123")) === "code", "sw: a start from the snapshot must not mix in files of the host");
    check(await sw.text(request(BASE + "missing.webp")) === "live", "sw: what the snapshot lacks must be asked from the host");
    // the browser restarted the worker in between: the next instance knows the kind of start
    const later = worker(SW, caches, down);
    check(await later.text(request(BASE + "game-config.json")) === "config", "sw: after a restart of the worker the running offline start must go on");
    // the next start with network ends it
    later.state.network = up;
    check(await later.text(request(BASE + "index.html", navigate)) === "live", "sw: with network the page must come from the host again");
    check(later.ask(request(BASE + "wimpeltal.js?v=0123")) === undefined, "sw: after a page from the host its files must be left alone");
    const fresh = worker(SW, caches, down);
    check(await fresh.fails(request(BASE + "game-config.json")), "sw: after a restart of the worker a start from the host must stay without snapshot");
}
{   // two pages at once: each keeps its own kind of start
    const caches = storage();
    await snapshotOf(caches, "wimpeltal-offline-aaaa");
    const sw = worker(SW, caches, down);
    check(await sw.text(request(BASE + "index.html", navigate), "tab1") === "page", "sw (two pages): the first page must come from the snapshot");
    sw.state.network = up;
    check(await sw.text(request(BASE + "index.html", navigate), "tab2") === "live", "sw (two pages): the second page must come from the host");
    check(sw.ask(request(BASE + "wimpeltal.js?v=0123"), "tab2") === undefined, "sw (two pages): the page from the host must be left alone");
    check(await sw.text(request(BASE + "wimpeltal.js?v=0123"), "tab1") === "code", "sw (two pages): the page from the snapshot must stay on its snapshot");
    // a newer snapshot is completed meanwhile: the running start stays on the one it began with
    await snapshotOf(caches, "wimpeltal-offline-bbbb", "newer page");
    (await caches.open("wimpeltal-offline-bbbb")).items.set(BASE + "wimpeltal.js", "newer code");
    check(await sw.text(request(BASE + "wimpeltal.js?v=0123"), "tab1") === "code", "sw: a running start must not switch to a snapshot stored meanwhile");
    // ... and when its snapshot is deleted, it asks the host instead of opening an empty one
    caches.all.delete("wimpeltal-offline-aaaa");
    check(await sw.text(request(BASE + "wimpeltal.js?v=0123"), "tab1") === "live" && !caches.all.has("wimpeltal-offline-aaaa"),
        "sw: a start whose snapshot was deleted must ask the host and must not create an empty snapshot");
}
{   // keeping the note must never fail the page: a browser that refuses waitUntil at that point
    const caches = storage();
    await snapshotOf(caches, "wimpeltal-offline-aaaa");
    const sw = worker(SW, caches, up);
    sw.state.strict = true;
    check(await sw.text(request(BASE + "index.html", navigate)) === "live", "sw: a refused waitUntil must not fail a page from the host");
    sw.state.network = down;
    check(await sw.text(request(BASE + "index.html", navigate)) === "page", "sw: a refused waitUntil must not fail a page from the snapshot");
}
{   // the note in the snapshot always tells the kind of the latest start
    const caches = storage();
    const snap = await snapshotOf(caches, "wimpeltal-offline-aaaa");
    const sw = worker(SW, caches, down);
    await sw.text(request(BASE + "index.html", navigate), "tab1");
    check(snap.items.has(BASE + "offline-session"), "sw: a start from the snapshot must leave its note");
    sw.state.network = up;
    await sw.text(request(BASE + "index.html", navigate), "tab2");
    check(!snap.items.has(BASE + "offline-session"), "sw: after a page from the host no note of an offline start may remain");
    sw.state.network = down;
    await sw.text(request(BASE + "index.html", navigate), "tab3");
    check(snap.items.has(BASE + "offline-session"), "sw: the next start from the snapshot must leave its note again");
}
{   // a half stored snapshot is unusable; the complete one before it is used
    const caches = storage();
    await snapshotOf(caches, "wimpeltal-offline-old", "old page");
    await snapshotOf(caches, "wimpeltal-offline-new", "new page", false);
    const other = await caches.open("dotnet-resources-/play/");
    other.items.set(BASE + "index.html", "foreign");
    other.items.set(DONE, "{}");
    const sw = worker(SW, caches, down);
    check(await sw.text(request(BASE + "index.html", navigate)) === "old page", "sw: a snapshot without completion mark must not be used");
    caches.all.delete("wimpeltal-offline-old");
    check(await sw.fails(request(BASE + "index.html", navigate)), "sw: only a half stored snapshot: the request must fail");
}
{   // sw-kill.js
    const caches = storage();
    await caches.open("wimpeltal-offline-aaaa");
    await caches.open("dotnet-resources-/play/");
    const sw = worker(join(root, "Hosting", "sw-kill.js"), caches, down);
    await sw.run("install");
    await sw.run("activate");
    check(sw.state.skipped, "sw-kill: must take over at once");
    check(!sw.state.unregistered, "sw-kill: must stay registered (the page would register and store again at every start)");
    check(!caches.all.has("wimpeltal-offline-aaaa") && caches.all.has("dotnet-resources-/play/"),
        "sw-kill: must delete the offline snapshots and nothing else");
    check(sw.ask(request(BASE + "index.html", navigate)) === undefined, "sw-kill: must not answer requests");
}

// --- offline.js ----------------------------------------------------------------
const { prepare, remove } = await import(pathToFileURL(join(www, "offline.js")).href);
const LIST = { version: "9.9.9", common: ["index.html", "wimpeltal.js", "compact/goods.webp"],
    runtime: ["_framework/dotnet.native.abc.wasm"], lite: ["lite/_framework/dotnet.native.def.wasm"],
    tablet: ["_framework/tablet/dotnet.native.ghi.wasm"] };
function host(overrides = {}, store = {}) {
    const site = {
        files: { "game-config.json": { language: "system" }, "offline.json": LIST,
            "build.json": { version: "9.9.9", contentSha256: "1111222233334444aaaa" } },
        asked: [], registered: [], unregistered: 0, registration: false, blocked: false, fail: null, onFile: null,
    };
    Object.assign(site.files, overrides);
    const env = {
        caches: storage(store),
        pause: async () => {},
        hidden: () => false,
        workers: {
            register: async (url, options) => {
                site.registered.push([url, options]);
                if (site.blocked) return undefined;
                site.registration = true;
                return {};
            },
            getRegistration: async () => site.registration ? { scope: site.scope ?? BASE, unregister: async () => { site.unregistered++; } } : undefined,
        },
        fetch: async (url, options) => {
            const path = url.slice(BASE.length);
            site.asked.push([path, options?.cache, options?.headers?.["X-Offline-Store"]]);
            if (path in site.files) {
                if (site.files[path] === null) return new Response("", { status: 404 });
                return new Response(JSON.stringify(site.files[path]));
            }
            if (site.fail === path) return new Response("", { status: 503 });
            site.onFile?.(path);
            return new Response("body of " + path);
        },
    };
    return { site, env };
}
const names = env => [...env.caches.all.keys()];
const stores = site => site.asked.filter(([p]) => !p.endsWith(".json"));
const SNAP = "wimpeltal-offline-1111222233334444";
const markOf = env => JSON.parse(env.caches.all.get(SNAP)?.items.get(DONE) ?? "null");

{   // full runtime: everything, then the mark, then older snapshots go
    const { site, env } = host();
    await env.caches.open("wimpeltal-offline-older");
    await env.caches.open("dotnet-resources-/play/");
    const state = await prepare(BASE, "9.9.9", false, env);
    const snap = env.caches.all.get(SNAP);
    check(state === "ready", `prepare: expected ready, got ${state}`);
    check(snap && [...LIST.common, ...LIST.runtime, ...LIST.lite].every(f => snap.items.get(BASE + f) === "body of " + f),
        "prepare: every listed file must be stored under its address without query");
    check(markOf(env)?.runtime === true, "prepare: the completion mark must say that the full runtime is stored");
    check(names(env).sort().join() === ["dotnet-resources-/play/", SNAP].sort().join(),
        "prepare: older snapshots must go, other caches must stay: " + names(env));
    check(site.registered.length === 1 && site.registered[0][0] === BASE + "sw.js" && site.registered[0][1]?.scope === BASE,
        "prepare: the worker must be registered for the game folder");
    check(site.asked.filter(([p]) => p.endsWith(".json")).every(([, mode]) => mode === "no-store"),
        "prepare: config, list and build data must bypass the browser cache");
    check(stores(site).length === 5 && stores(site).every(([, mode, direct]) => mode === "no-cache" && direct === "1"),
        "prepare: files must be asked from the host itself (no-cache, marked for the worker) before they are stored");
    // second start: nothing is fetched again, the worker is not registered twice
    site.asked.length = 0;
    check(await prepare(BASE, "9.9.9", false, env) === "ready" && !stores(site).length,
        "prepare: a complete snapshot must not be fetched again");
    check(site.registered.length === 1, "prepare: an existing worker must not be registered again (fails without network)");
}
{   // workers blocked (as in every other browser test): nothing is stored
    const { site, env } = host();
    site.blocked = true;
    const state = await prepare(BASE, "9.9.9", false, env);
    check(state === "unavailable" && !names(env).length && !stores(site).length,
        `prepare: with workers blocked nothing may be stored (${state}, ${names(env)})`);
}
{   // a storage that silently keeps nothing must not be reported as ready
    const { site, env } = host({}, { forgetful: true });
    const state = await prepare(BASE, "9.9.9", false, env);
    check(state === "unavailable" && !stores(site).length && !names(env).length,
        `prepare: a storage that keeps nothing must not fetch the game (${state}, ${stores(site).length} files)`);
}
{   // only a tablet stores the tablet runtime, also when an older snapshot lacks it
    const { env } = host();
    const has = () => env.caches.all.get(SNAP)?.items.has(BASE + LIST.tablet[0]);
    check(await prepare(BASE, "9.9.9", true, env) === "ready" && !has(), "prepare (lite): the tablet runtime must stay out");
    check(await prepare(BASE, "9.9.9", true, env, false, true) === "ready" && has(), "prepare (tablet): its runtime must be added");
}
{   // a device that is lite for good stores no full runtime; a later full start completes the snapshot
    const { site, env } = host();
    check(await prepare(BASE, "9.9.9", true, env) === "ready", "prepare (lite): expected ready");
    const snap = env.caches.all.get(SNAP);
    check(snap?.items.has(BASE + LIST.lite[0]) && !snap.items.has(BASE + LIST.runtime[0]),
        "prepare: a device on the lite runtime must not store the full runtime");
    check(markOf(env)?.runtime === false, "prepare: the mark of a lite snapshot must say that the full runtime is missing");
    site.asked.length = 0;
    check(await prepare(BASE, "9.9.9", false, env) === "ready" && snap.items.has(BASE + LIST.runtime[0]) && markOf(env)?.runtime === true,
        "prepare: a start on the full runtime must complete a lite snapshot");
    check(stores(site).length === 1, "prepare: completing a snapshot must fetch only the missing files");
}
{
    const common = [...LIST.common, "goods.webp", "windmill.webp", "compact/windmill.webp"];
    const {site, env} = host({"offline.json": {...LIST, common}});
    await prepare(BASE, "9.9.9", false, env, true);
    const snap = env.caches.all.get(SNAP);
    check(markOf(env).compact && !snap.items.has(BASE + "goods.webp") && snap.items.has(BASE + "windmill.webp"),
        "prepare: compact art plus loading mill");
    site.asked.length = 0;
    await prepare(BASE, "9.9.9", true, env, false);
    check(!markOf(env).compact && markOf(env).runtime && snap.items.has(BASE + "goods.webp") && stores(site).length === 1,
        "prepare: add only missing HD and preserve full runtime");
}
{   // a file fails: no mark; the next start continues where it stopped
    const { site, env } = host();
    site.fail = "compact/goods.webp";
    const failed = await prepare(BASE, "9.9.9", false, env).then(() => false, () => true);
    const snap = env.caches.all.get(SNAP);
    check(failed && snap && !snap.items.has(DONE), "prepare: a failed file must leave the snapshot without mark");
    site.fail = null;
    site.asked.length = 0;
    check(await prepare(BASE, "9.9.9", false, env) === "ready" && !site.asked.some(([p]) => p === "index.html"),
        "prepare: the next start must keep the files already stored");
}
{   // no room on the device: the partial snapshot goes, the older complete one stays
    const { env } = host({}, { full: key => key.endsWith("compact/goods.webp") });
    const old = await env.caches.open("wimpeltal-offline-older");
    old.items.set(DONE, "{}");
    const state = await prepare(BASE, "9.9.9", false, env);
    check(state === "full" && names(env).join() === "wimpeltal-offline-older",
        `prepare: without room the partial snapshot must go and the older one stay (${state}, ${names(env)})`);
}
{   // completing a lite snapshot fails (no room, or a deploy): the complete lite snapshot stays usable
    for (const trouble of ["full", "stale"]) {
        const store = {};
        const { site, env } = host({}, store);
        check(await prepare(BASE, "9.9.9", true, env) === "ready", "prepare (lite, then trouble): expected ready");
        if (trouble === "full") store.full = key => key === BASE + LIST.runtime[0];
        else site.onFile = () => { site.files["build.json"] = { version: "9.9.9", contentSha256: "9999888877776666bbbb" }; };
        const state = await prepare(BASE, "9.9.9", false, env);
        const snap = env.caches.all.get(SNAP);
        check(state === trouble && snap?.items.has(DONE) && snap.items.has(BASE + LIST.lite[0]) && !snap.items.has(BASE + LIST.runtime[0]),
            `prepare: ${trouble} while completing must keep the lite snapshot and drop what the pass added (${state})`);
    }
}
{   // the device refuses to store for another reason: reported as a storage error, nothing marked
    const { env } = host({}, { full: () => false });
    const cache = await env.caches.open(SNAP);
    const put = cache.put;
    cache.put = async (key, response) => {
        if (String(key).endsWith("wimpeltal.js")) throw new DOMException("disk", "UnknownError");
        return put(key, response);
    };
    const error = await prepare(BASE, "9.9.9", false, env).then(() => null, e => e);
    check(error?.storage === true && !cache.items.has(DONE), "prepare: a refused write must be reported as a storage error and leave no mark");
}
{   // a worker of a page above the game folder is not ours
    const { site, env } = host();
    site.registration = true;
    site.scope = "https://game.example/";
    check(await prepare(BASE, "9.9.9", false, env) === "ready" && site.registered.length === 1,
        "prepare: a worker of a page above the game folder must not count as the game's worker");
    await remove(BASE, env);
    check(site.unregistered === 0, "remove: a worker of a page above the game folder must not be unregistered");
}
{   // a deploy while storing: the snapshot is discarded
    const { site, env } = host();
    site.onFile = path => { if (path === "wimpeltal.js") site.files["build.json"] = { version: "9.9.9", contentSha256: "9999888877776666bbbb" }; };
    const state = await prepare(BASE, "9.9.9", false, env);
    check(state === "stale" && !env.caches.all.has(SNAP), `prepare: a deploy while storing must discard the snapshot (${state})`);
}
{   // page older than the host: nothing is stored, an existing snapshot stays
    const { site, env } = host();
    const old = await env.caches.open("wimpeltal-offline-older");
    old.items.set(DONE, "{}");
    const state = await prepare(BASE, "9.9.8", false, env);
    check(state === "stale" && names(env).join() === "wimpeltal-offline-older" && !site.registered.length,
        `prepare: a page of another version must store nothing (${state}, ${names(env)})`);
}
{   // switched off by the host: worker and snapshots go, nothing else
    const { site, env } = host({ "game-config.json": { offline: false } });
    site.registration = true;
    site.scope = BASE;
    await env.caches.open(SNAP);
    await env.caches.open("dotnet-resources-/play/");
    const state = await prepare(BASE, "9.9.9", false, env);
    check(state === "off" && site.unregistered === 1 && !site.registered.length, `prepare (offline:false): the worker must be unregistered (${state})`);
    check(names(env).join() === "dotnet-resources-/play/", `prepare (offline:false): only the snapshots may be deleted: ${names(env)}`);
}
{   // the list is missing for a moment (deploy): nothing is deleted
    const { site, env } = host({ "offline.json": null });
    site.registration = true;
    await env.caches.open(SNAP);
    const state = await prepare(BASE, "9.9.9", false, env);
    check(state === "none" && site.unregistered === 0 && names(env).join() === SNAP,
        `prepare: a missing file list must not delete anything (${state}, ${names(env)})`);
}
{   // remove() on a device without worker
    const { site, env } = host();
    site.registration = false;
    await env.caches.open(SNAP);
    await remove(BASE, env);
    check(!names(env).length, "remove: snapshots must go even without a registered worker");
}

// --- wiring ----------------------------------------------------------------------
const game = readFileSync(join(www, "wimpeltal.js"), "utf8");
check(/import \{[^}]*startOffline[^}]*\} from "\.\/offline\.js"/.test(game) && /startOffline\(/.test(game.replace(/import[^\n]+/g, "")),
    "wimpeltal.js: startOffline must be imported and called");
const page = readFileSync(join(www, "offline.js"), "utf8");
check(/window\.top !== window/.test(page), "offline.js: must stay inactive inside another page");
check(!page.includes("safeBoot") && page.includes('has("lite")'), "offline.js: only an explicit runtime override changes offline eligibility");
const publish = readFileSync(join(root, "Publish-Web.ps1"), "utf8");
check(/offline\.json/.test(publish), "Publish-Web.ps1: must write offline.json");
check(/-eq '_framework\/blazor\.webassembly\.js'\) \{ 'common' \}/.test(publish),
    "Publish-Web.ps1: blazor.webassembly.js must be in the common list (a lite start loads it)");
check(/'sw\.js'/.test(/\$requiredAssets = ([^\n]+(?:\n\s+'[^\n]+)*)/.exec(publish)?.[1] ?? ""), "Publish-Web.ps1: $requiredAssets lacks sw.js");
check(/-in 'storage\.js'[^\n]*'sw\.js'/.test(publish), "Publish-Web.ps1: the bundling step must keep sw.js");

if (problems.length) { console.error(problems.join("\n")); process.exit(1); }
console.log(`offline_logic: ${checks} checks passed`);
