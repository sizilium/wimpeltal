import { profileKey, currentProfile } from "./storage.js";

// The profile owns the history, not a save, language, mission or avatar.
// Three distinct receipts are enough. Union is safe for retries, delayed
// responses and two devices that both played offline before reconnecting.
const storageKey = profileKey("wimpeltal.jost.history");
const history = Object.create(null);
const limit = key => /^(welcome|tipSettings|cursorTip|stockTip|balanceTip|tribockTip|depotTip|story[1-5])$/.test(key) ? 1 : 3;
function merge(data) {
    let changed = false;
    if (!data || typeof data !== "object") return false;
    for (const [key, receipts] of Object.entries(data)) {
        if (!/^[a-z][A-Za-z0-9]{0,39}$/.test(key) || !Array.isArray(receipts)) continue;
        for (const id of receipts.slice(0,3)) {
            if (typeof id !== "string" || !/^[a-f0-9]{24}$/.test(id)) continue;
            const seen = history[key] ??= [];
            if (seen.length < limit(key) && !seen.includes(id)) {
                seen.push(id);
                changed = true;
            }
        }
    }
    return changed;
}
function refresh() {
    try { merge(JSON.parse(localStorage.getItem(storageKey))); } catch {}
}
refresh();
window.addEventListener("storage", e => {
    if (e.key !== storageKey) return;
    refresh();
    if (history.welcome) window.dispatchEvent(new Event("wimpeltal-jost-welcome"));
});

export function adviceHistory() {
    refresh();
    return history;
}
export const adviceAvailable = key => (history[key]?.length ?? 0) < limit(key);
// Count profile receipts across games, excluding stories and the individual
// spoken steps of a guided menu visit. Quiet road markers have no receipt.
export function settingsReminderDue() {
    if (!adviceAvailable("tipSettings")) return false;
    let count = 0;
    for (const [key, receipts] of Object.entries(history)) {
        if (limit(key) === 1 || /^(military|guard|swapFront|swapBorder|swapInland|watch|reserve|stagger)$/.test(key)) continue;
        count += receipts.length;
        if (count >= 5) return true;
    }
    return false;
}

function exclusive(action) {
    return navigator.locks ? navigator.locks.request(storageKey, action) : action();
}
export const mergeAdvice = data => data && exclusive(() => store(data));
function store(data) {
    refresh();
    if (!merge(data)) return;
    try { localStorage.setItem(storageKey, JSON.stringify(history)); } catch {}
    if (data.welcome) window.dispatchEvent(new Event("wimpeltal-jost-welcome"));
}
export function rememberOnce(key) {
    if (adviceAvailable(key)) store({[key]:["000000000000000000000000"]});
}

// Serialize tabs sharing a device. For linked devices the server also holds
// a slot briefly. A cancelled suggestion expires without using up a receipt.
export async function showAdvice(key, show, reserve) {
    refresh();
    if (!currentProfile() || !adviceAvailable(key)) return false;
    const id = Array.from(crypto.getRandomValues(new Uint8Array(12)), b => b.toString(16).padStart(2,"0")).join("");
    const reservation = await reserve(key, id, history[key] ?? []);
    return exclusive(() => {
        refresh();
        if (reservation?.seen) store({[key]: reservation.seen});
        if (reservation?.allowed === false) return false;
        const shown = !document.hidden && currentProfile() && adviceAvailable(key) && !!show();
        if (shown) store({[key]:[id]});
        reservation?.finish?.(shown);
        return shown;
    });
}
