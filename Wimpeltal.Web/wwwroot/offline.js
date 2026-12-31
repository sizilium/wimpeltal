// Offline play: after a start with network the page stores one complete
// snapshot of this game version; sw.js answers from it when the page itself
// cannot be fetched. A page that came from the host gets nothing from it.
export const PREFIX = "wimpeltal-offline-", DONE = "offline-complete";
const PROBE = "offline-probe", PAUSE = "wimpeltal.offlinePause", FAILS = "wimpeltal.offlineFails";
const WEEK = 7 * 24 * 3600 * 1000;

const defaults = () => ({
    fetch: (url, options) => fetch(url, options),
    caches: globalThis.caches,
    workers: navigator.serviceWorker,
    pause: ms => new Promise(resolve => setTimeout(resolve, ms)),
    hidden: () => document.hidden,
});

async function json(env, url) {
    const response = await env.fetch(url, { cache: "no-store" });
    if (response.status === 404) return null;
    if (!response.ok) throw new Error("HTTP " + response.status + " " + url);
    return response.json();
}

async function drop(env, keep) {
    for (const name of await env.caches.keys())
        if (name.startsWith(PREFIX) && name !== keep) await env.caches.delete(name);
}

// The worker of the game folder itself, not one of a page above it.
async function worker(env, base) {
    const registration = await env.workers.getRegistration(base);
    return registration?.scope === base ? registration : null;
}

// Switch offline play off on this device: worker and snapshots go, nothing else.
export async function remove(base, env = defaults()) {
    await (await worker(env, base))?.unregister();
    await drop(env, null);
}

// lite: this device always starts on the lite runtime and never needs the
// full one. Returns "off" (switched off by the host), "none" (package without
// a file list), "stale" (page and host differ: the next start takes the new
// version), "unavailable" (workers or storage are blocked), "full" (no room
// on the device) or "ready". Throws when a file cannot be fetched or stored
// (error.storage is set for the latter); the next start continues where this
// one stopped.
export async function prepare(base, version, lite, env = defaults(), compact = false, tablet = false) {
    const config = await json(env, base + "game-config.json");
    if (config?.offline === false) {
        await remove(base, env);
        return "off";
    }
    // A missing list is no order to delete anything: during a deploy the host
    // may answer 404 for a moment.
    const list = await json(env, base + "offline.json");
    if (!list) return "none";
    const info = await json(env, base + "build.json");
    if (!info?.contentSha256 || info.version !== version || list.version !== version) return "stale";
    // The browser looks for a newer worker file at every start by itself.
    // A browser or a test that blocks workers answers with nothing: then no
    // snapshot is stored either, it could never be used.
    if (!await worker(env, base) &&
        !await env.workers.register(base + "sw.js", { scope: base, updateViaCache: "none" })) return "unavailable";
    const name = PREFIX + info.contentSha256.slice(0, 16);
    const cache = await env.caches.open(name);
    const mark = await cache.match(base + DONE);
    // A browser whose storage silently keeps nothing would fetch the whole
    // game again at every start: try it with one small entry first.
    if (!mark) {
        await cache.put(base + PROBE, new Response("1"));
        const kept = await cache.match(base + PROBE);
        await cache.delete(base + PROBE);
        if (!kept) {
            await env.caches.delete(name);
            return "unavailable";
        }
    }
    // A snapshot stored on the lite runtime is completed once the device
    // starts on the full one.
    const previous = mark && await mark.json();
    if (!previous || !lite && !previous.runtime || tablet && !previous.tablet || !compact && previous.compact) {
        // Never downgrade an existing snapshot. Only omit originals that have
        // a matching compact sheet. The loading mill uses the original URL.
        const runtime = !lite || !!previous?.runtime;
        const pad = tablet || !!previous?.tablet;
        const small = compact && (!previous || !!previous.compact);
        const common = new Set(list.common);
        const files = [...list.common.filter(name => !small || name === "windmill.webp" ||
            !common.has("compact/" + name)), ...list.lite, ...(pad ? list.tablet ?? [] : []), ...(runtime ? list.runtime : [])];
        const added = [];
        // Giving up: a snapshot that was already complete on the lite runtime
        // stays usable, only what this pass added goes.
        const undo = async () => {
            if (!mark) return env.caches.delete(name);
            for (const url of added) await cache.delete(url);
        };
        for (const file of files) {
            const url = base + file;
            if (await cache.match(url)) continue;
            while (env.hidden()) await env.pause(2000);
            // Ask the host each time, past the worker and past any copy the
            // browser kept: a file of an older version must not end up in
            // this snapshot.
            const response = await env.fetch(url, { cache: "no-cache", headers: { "X-Offline-Store": "1" } });
            if (!response.ok || response.redirected) throw new Error("HTTP " + response.status + " " + file);
            try {
                await cache.put(url, response);
            } catch (error) {
                if (error?.name === "QuotaExceededError" || error?.code === 22) {
                    // No room: give the space back and do not try again at every start.
                    await undo();
                    return "full";
                }
                throw Object.assign(new Error("store " + (error?.name ?? error) + " " + file), { storage: true });
            }
            added.push(url);
            await env.pause(30);
        }
        // A deploy in the meantime would mix two versions: start over next time.
        const after = await json(env, base + "build.json");
        if (after?.contentSha256 !== info.contentSha256) {
            await undo();
            return "stale";
        }
        await cache.put(base + DONE, new Response(JSON.stringify({ version, files: files.length, runtime, tablet: pad, compact: small }),
            { headers: { "Content-Type": "application/json" } }));
    }
    await drop(env, name);
    return "ready";
}

// Called once the menu is shown. The state is readable as <html data-offline>
// and in the start log. Never inside another page: a visitor of a site that
// embeds the game does not get tens of megabytes stored for a look at it.
export function startOffline(compact = false) {
    const root = document.documentElement;
    const set = state => {
        root.dataset.offline = state;
        window.wimpeltalDiagnostics?.trace("offline " + state);
    };
    if (window.top !== window || !("serviceWorker" in navigator) || !globalThis.caches || !window.isSecureContext) return;
    const version = document.querySelector("script[data-version]")?.getAttribute("data-version");
    if (!version || version === "dev") return;
    const base = new URL("./", document.baseURI).href;
    // Not on a connection the visitor asked to spare, and not for a week
    // after the device had no room or could not store three times in a row.
    if (navigator.connection?.saveData) return set("spared");
    try { if (Date.now() - Number(localStorage.getItem(PAUSE)) < WEEK) return set("paused"); } catch {}
    const rest = () => { try { localStorage.setItem(PAUSE, String(Date.now())); localStorage.removeItem(FAILS); } catch {} };
    // A manual runtime override must not narrow the offline package.
    const lite = root.dataset.lite === "true" &&
        !new URLSearchParams(location.search).has("lite");
    setTimeout(() => {
        set("preparing");
        prepare(base, version, lite, defaults(), compact, root.dataset.tablet === "true").then(state => {
            if (state === "full") rest();
            else try { localStorage.removeItem(FAILS); } catch {}
            set(state);
        }, error => {
            // A file that cannot be fetched is tried again at the next start
            // (no network, a deploy). A device that cannot store is given a rest.
            if (error?.storage) try {
                const fails = (Number(localStorage.getItem(FAILS)) || 0) + 1;
                if (fails >= 3) rest();
                else localStorage.setItem(FAILS, String(fails));
            } catch {}
            set("failed");
            window.wimpeltalDiagnostics?.trace("offline " + String(error?.message ?? error).slice(0, 80));
        });
    }, 4000);
}
