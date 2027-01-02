import { profileKey } from "./storage.js";
// Version-independent database. The save database remains readable by older
// releases and can be migrated or restored without resetting the campaign.
//
// Store "progress" (no schema version: older builds open the database
// without one and must keep working):
// - "unlocked": the highest open mission, as in every release since the
//   campaign exists. Missions 1 to 5 are always open, a win in the highest
//   open mission opens the next one (WEB.md).
// - "mission:<n>" (n counted from 1): {won: true, best, pennants} for a
//   mission the player has won. best is the shortest game time of a win in
//   seconds and missing for wins recovered from older saves; pennants is
//   0 to 3 (the mission's time limits met by the best win). Older builds
//   ignore these keys.
// An old database holds only "unlocked". It keeps that value exactly and
// never turns it into wins: an open mission is not a won mission.
const first = 5;
// Older releases stopped at 31. Only a recorded win opens the new finale.
const afterFinale = (frontier, wins) => frontier === 31 && wins.has(31) ? 32 : frontier;
// Side missions: their number and the one with which they open. They stand right before it.
// Numbers are an identity for saves, records and links and never change. What the player
// reads is the place in the order (the same as in FirstVoyage.cs).
const extras = new Map([[1202, 13], [1301, 14]]);
export const opensAt = n => extras.get(n) ?? n;
export function missionOrder(linear = 32) {
    const order = [];
    for (let n = 1; n <= linear; n++) {
        for (const [extra, before] of extras) if (before === n) order.push(extra);
        order.push(n);
    }
    return order;
}
const places = new Map(missionOrder().map((n, i) => [n, i + 1]));
export const missionLabel = n => String(places.get(n) ?? n);
// The missions that a new frontier opens, side missions first.
export const openedWith = n => missionOrder().filter(mission => opensAt(mission) === n);
export const missionAfter = n => missionOrder()[places.get(n)] ?? 0;
let unlocked = first;
const records = new Map();
export function unlockedMissions() { return unlocked; }

// Wins known to this page, keyed by mission number (from 1).
export function missionRecord(mission) { return records.get(mission) ?? null; }
export function missionRecords() { return new Map(records); }
export function campaignCompleted(total) { return total > 0 && records.get(total)?.won === true; }

// Limits are the game seconds of a mission for three, two and one pennants
// (GameInfo.GetMissionPennantSeconds). Each limit the time meets is one
// pennant; a slower win earns none. Without a time there is no pennant.
export function pennantsFor(seconds, limits) {
    if (!Number.isFinite(seconds) || seconds < 0) return 0;
    const met = (Array.isArray(limits) ? limits : []).filter(limit =>
        Number.isFinite(limit) && limit > 0 && seconds <= limit).length;
    return Math.min(3, met);
}

function open() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open(profileKey("wimpeltal.campaign"));
        request.onupgradeneeded = () => request.result.createObjectStore("progress");
        let blocked = false;
        request.onblocked = () => {
            blocked = true;
            reject(new Error("Campaign database blocked"));
        };
        request.onerror = () => reject(request.error);
        request.onsuccess = () => blocked ? request.result.close() : resolve(request.result);
    });
}

function cleaned(record) {
    if (!record || typeof record !== "object" || record.won !== true) return null;
    const result = {won: true, pennants: Number.isInteger(record.pennants) ? Math.min(3, Math.max(0, record.pennants)) : 0};
    if (Number.isSafeInteger(record.best) && record.best >= 0) result.best = record.best;
    return result;
}

// One read-write transaction reads the frontier and every record, then
// applies change(store, frontier, records). Two tabs or a repeated dialog
// therefore merge instead of overwriting each other.
async function transact(change) {
    const db = await open();
    try {
        return await new Promise((resolve, reject) => {
            const tx = db.transaction("progress", "readwrite");
            const store = tx.objectStore("progress");
            const seen = new Map();
            let old, next, result, aborted = false;
            const get = store.get("unlocked");
            get.onsuccess = () => {
                old = get.result;
                if (old !== undefined && (!Number.isSafeInteger(old) || old < 1)) {
                    aborted = true;
                    tx.abort();
                }
            };
            const cursor = store.openCursor();
            cursor.onsuccess = () => {
                if (aborted) return;
                const entry = cursor.result;
                if (entry) {
                    const match = typeof entry.key === "string" && /^mission:([1-9]\d{0,3})$/.exec(entry.key);
                    const record = match && cleaned(entry.value);
                    if (record) seen.set(Number(match[1]), record);
                    entry.continue();
                    return;
                }
                next = afterFinale(Math.max(old || first, first), seen);
                result = change(store, next, seen) ?? {};
                if (Number.isSafeInteger(result.unlocked) && result.unlocked > next) next = result.unlocked;
                if (next !== old) store.put(next, "unlocked");
            };
            tx.oncomplete = () => {
                unlocked = Math.max(unlocked, next);
                records.clear();
                for (const [mission, record] of seen) records.set(mission, record);
                resolve(result);
            };
            tx.onabort = () => reject(tx.error || new Error("Campaign storage unavailable"));
        });
    } finally { db.close(); }
}

function put(store, seen, mission, record) {
    const old = seen.get(mission);
    const merged = old ? {...old} : {won: true, pennants: 0};
    merged.pennants = Math.max(merged.pennants, record.pennants ?? 0);
    if (Number.isSafeInteger(record.best) && (merged.best === undefined || record.best < merged.best))
        merged.best = record.best;
    seen.set(mission, merged);
    if (!old || old.pennants !== merged.pennants || old.best !== merged.best)
        store.put(merged, "mission:" + mission);
    return {old, merged};
}

// The old frontier is independent of victory records. Never fill the gaps
// by guessing wins, even if a newer client has opened later missions.
export async function campaignSnapshot() {
    return transact((store, frontier, seen) => ({
        unlocked:frontier, wins:Object.fromEntries(seen)
    }));
}

export async function mergeCampaign(data) {
    if (!Number.isInteger(data.unlocked) || data.unlocked < first || data.unlocked > 9999) return false;
    const result = await transact((store, frontier, seen) => {
        let changed = data.unlocked > frontier;
        for (const [key, raw] of Object.entries(data.wins ?? {})) {
            const record = cleaned(raw);
            if (!record || !/^[1-9]\d{0,3}$/.test(key) || opensAt(Number(key)) > data.unlocked) continue;
            const {old, merged} = put(store, seen, Number(key), record);
            if (!old || old.best !== merged.best || old.pennants !== merged.pennants) changed = true;
        }
        return {unlocked:afterFinale(data.unlocked, seen), changed};
    });
    return result.changed;
}

export async function restoreCampaign(slots) {
    // Older builds had no progress record. Recover consecutive verified
    // wins from completed text saves, never from an unfinished mission.
    const wins = new Set();
    const decoder = new TextDecoder();
    for (const [name, bytes] of Object.entries(slots)) {
        if (!/\.save$/i.test(name) || !bytes.length) continue;
        const header = decoder.decode(bytes.subarray(0, 512)).split(/\r?\n\[/)[0];
        if (!/^\[game 0\]/.test(header) || !/^  game_type = 0\r?$/m.test(header) ||
            !/^  winning_player = 0\r?$/m.test(header) || !/^  winner_by_castles = 1\r?$/m.test(header) ||
            !/\[save_end 0\]\s+complete = 1\s*$/.test(decoder.decode(bytes.subarray(-80)))) continue;
        const level = /^  mission_level = (\d+)\r?$/m.exec(header);
        if (level) wins.add(Number(level[1]) + 1);
    }
    const result = await transact((store, frontier, seen) => {
        let next = frontier;
        // Older victories may be spread across several imports. Start at
        // the committed frontier, even after deleting saves.
        while (next < 32 && wins.has(next)) ++next;
        // A finished save proves the win of an open mission. It has no
        // usable time, so it adds the win without best time or pennants.
        let recovered = false;
        for (const mission of wins)
            if (opensAt(mission) <= next && !seen.has(mission)) {
                put(store, seen, mission, {});
                recovered = true;
            }
        return {unlocked: next, recovered: recovered || next > frontier};
    });
    if (result.recovered) {
        window.dispatchEvent(new Event("wimpeltal-progress"));
        window.dispatchEvent(new Event("wimpeltal-profile-updated"));
    }
    return unlocked;
}

// Records a win of an open mission (counted from 1) out of total missions.
// Returns what changed, for the result page. Calling it twice for the same
// win changes nothing the second time.
export async function recordWin(mission, total, seconds, limits) {
    if (!Number.isInteger(mission) || mission < 1 || !Number.isInteger(total) || opensAt(mission) > total)
        return {unlocked, record: null};
    const result = await transact((store, frontier, seen) => {
        // A locked mission cannot have been started from the selection.
        if (opensAt(mission) > frontier) return {record: null, locked: true};
        const time = Number.isSafeInteger(seconds) && seconds >= 0 ? seconds : undefined;
        const {old, merged} = put(store, seen, mission, {best: time, pennants: pennantsFor(time, limits)});
        const opens = mission === frontier && mission < total ? mission + 1 : frontier;
        return {
            unlocked: opens,
            opened: opens > frontier ? opens : 0,
            record: merged,
            first: !old,
            newBest: time !== undefined && old !== undefined && (old.best === undefined || time < old.best),
            previousBest: old?.best,
            completed: mission === total
        };
    });
    if (result.record) window.dispatchEvent(new Event("wimpeltal-progress"));
    return result;
}

// Older call site: unlock only, as before (returns the highest open mission).
export async function recordVictory(mission, total) {
    if (!Number.isInteger(mission) || mission !== unlocked || mission >= total) return unlocked;
    await recordWin(mission, total);
    return unlocked;
}
