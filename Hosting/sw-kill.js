// Emergency replacement for sw.js on the host: at the next visit of a device
// it takes the place of the offline worker, deletes the offline snapshots and
// answers no request at all. Saved games, settings and the browser's own
// runtime cache are not touched.
// The normal way to switch offline play off is "offline": false in
// game-config.json; use this file only if the game page itself cannot load,
// and set "offline": false as well: the page then removes this worker too and
// stores no new snapshot.
// It deliberately does not unregister itself: the page would register it
// again at every start and store the whole game again each time.
self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", event => event.waitUntil((async () => {
    for (const name of await caches.keys())
        if (name.startsWith("wimpeltal-offline-")) await caches.delete(name);
})()));
