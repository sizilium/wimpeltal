import { adviceHistory, mergeAdvice } from "./advice-history.js";
import { profileKey } from "./storage.js";
import { campaignSnapshot, mergeCampaign } from "./campaign.js";

// Keep the six original numeric values. An absent preference is different
// from explicitly choosing the first portrait on a connected device.
const key = profileKey("wimpeltal.avatar");
const revisionKey = key + ".sync";
const nameKey = profileKey("wimpeltal.playerName");
// One record per setting keeps edits from different tabs independent. Missing
// values let the caller import legacy preferences without inventing choices.
const settingPrefix = profileKey("wimpeltal.settings") + ".";
const switches = ["music","sfx","fastBuilding","pathwayScrolling","invertScrolling","fullscreen","advisor"];
const settingNames = [...switches,"musicVolume","sfxVolume","messages","graphics","language","lastMission"];
const volatileSettings = new Map();
function validSetting(name, value) {
    if (switches.includes(name)) return typeof value === "boolean";
    if (name === "lastMission") return Number.isInteger(value) && value >= 1 && value <= 9999;
    if (name === "graphics") return ["auto","low","medium","high"].includes(value);
    if (name === "language") return ["system","de","en","it","fr","es","nl","pt","pl","tr","sv", "zh", "hi", "ar"].includes(value);
    return Number.isInteger(value) && value >= 0 && value <= (name === "messages" ? 3 : 100);
}
function setting(name) {
    if (volatileSettings.has(name)) return volatileSettings.get(name);
    try {
        const entry = JSON.parse(localStorage.getItem(settingPrefix + name));
        if (entry && validSetting(name,entry.value) && Number.isSafeInteger(entry.rev) && entry.rev >= 0)
            return entry;
    } catch {}
}
function writeSetting(name, value, rev, dirty, at) {
    const entry = {value,rev,dirty,at};
    try {
        localStorage.setItem(settingPrefix + name,JSON.stringify(entry));
        volatileSettings.delete(name);
    } catch { volatileSettings.set(name,entry); }
}
export function profileSettings() {
    const values = {};
    for (const name of settingNames) {
        const entry = setting(name);
        if (entry) values[name] = entry.value;
    }
    return values;
}
let settingsTimer;
export function chooseSettings(partial) {
    let changed = false;
    for (const name of settingNames) {
        const value = partial?.[name];
        if (!validSetting(name,value)) continue;
        const old = setting(name);
        if (old?.value === value) continue;
        // Date the choice, not the retry after a disconnected session.
        const at = Math.max(Date.now(), Number.isSafeInteger(old?.at) ? old.at + 1 : 0);
        writeSetting(name,value,old?.rev ?? 0,true,at);
        changed = true;
    }
    if (changed) {
        // Persist every slider move locally but coalesce the network requests.
        clearTimeout(settingsTimer);
        settingsTimer = setTimeout(()=>window.dispatchEvent(new Event("wimpeltal-progress")),250);
    }
}
function pendingSettings() {
    const edits = {};
    for (const name of settingNames) {
        const entry = setting(name);
        if (entry?.dirty) edits[name] = {value:entry.value,rev:entry.rev,at:entry.at};
    }
    return edits;
}
function acceptSettings(sent, remote) {
    if (!remote) return;
    let changed = false;
    for (const name of settingNames) {
        const next = remote[name];
        if (!next || !validSetting(name,next.value) || !Number.isSafeInteger(next.rev) || next.rev < 1) continue;
        const current = setting(name);
        if (current && (next.rev < current.rev ||
            (next.rev === current.rev && (!current.dirty || current.value !== next.value)))) continue;
        // A slider moved while this reply was travelling. Keep the choice
        // and its original baseline for the next comparison.
        const edit = sent?.[name];
        if (current?.dirty &&
            (edit?.value !== current.value || edit.rev !== current.rev || edit.at !== current.at)) {
            // A slider can come back to the value we sent. Its newer timestamp
            // still has to reach the service to supersede an intervening edit.
            if (next.rev > current.rev && (!current.at || !next.at))
                writeSetting(name,current.value,next.rev,true,current.at);
            continue;
        }
        writeSetting(name,next.value,next.rev,false,next.at);
        if (current?.value !== next.value) changed = true;
    }
    if (changed) window.dispatchEvent(new Event("wimpeltal-settings-updated"));
}

let localName = null;
function storedName() {
    // Earlier versions could store half an emoji, which stopped the sync.
    try { return localStorage.getItem(nameKey)?.replace(/[\ud800-\udfff]/gu,"") ?? null; } catch { return localName; }
}
export const playerName = () => storedName() ?? "";
function storeName(value) {
    localName = value;
    try { localStorage.setItem(nameKey,value); } catch {}
}
export function cleanPlayerName(raw) {
    // The length limit can cut an emoji in half. The server refuses such text.
    return raw.normalize("NFC").replace(/[\ud800-\udfff]/gu,"")
        .replace(/[\x00-\x1f\x7f-\x9f\u202a-\u202e\u2066-\u2069]/g,"").trim();
}
export function chooseName(raw) {
    const name=cleanPlayerName(raw);
    if (name===playerName()) return;
    storeName(name);
    window.dispatchEvent(new Event("wimpeltal-progress"));
}
// Persisted IDs are positions in this append-only list. Each row has
// three male and three female portraits. The first six predate 2.3.127.
export const portraits = [
    [12,11], [12,14], [15,24], [12,12], [12,13], [14,24],
    [15,1],  [15,4],  [15,8],  [15,7],  [15,10], [14,4],
    [14,17], [14,7],  [15,22], [15,15], [14,9],  [14,23]
];
const valid = n => Number.isInteger(n) && n >= 0 && n < portraits.length;
let choice = null;
function storedChoice() {
    try {
        const value = localStorage.getItem(key);
        return value !== null && valid(Number(value)) ? Number(value) : null;
    } catch { return choice; }
}
choice = storedChoice();
export function avatarIndex() { return choice ?? 0; }
export const femaleAvatar = () => avatarIndex() % 6 > 2;

function setAvatar(index) {
    choice = index;
    try { localStorage.setItem(key, String(index)); } catch { /* session only */ }
}

export function chooseAvatar(index) {
    if (!valid(index)) return;
    setAvatar(index);
    window.dispatchEvent(new Event("wimpeltal-progress"));
}

function stamp() {
    try { return JSON.parse(localStorage.getItem(revisionKey)); } catch { return null; }
}

export function resetAvatarRevision() {
    try { localStorage.removeItem(revisionKey); } catch {}
    for (const name of settingNames) {
        const current = setting(name);
        // Import only missing values on first linking. Settings belonging to
        // another local profile must not look like recent edits on this one.
        if (current) writeSetting(name,current.value,0,true);
    }
}

export async function localProgress() {
    let campaign;
    try { campaign = await campaignSnapshot(); } catch { /* The saves can still sync. */ }
    const last = stamp();
    const avatar = storedChoice();
    return {v:1, ...campaign, avatar, avatarCount:portraits.length, avatarRev:last?.rev ?? 0,
        name:storedName(), nameRev:last?.nameRev ?? 0, settings:pendingSettings(), advice:adviceHistory()};
}

export async function acceptProgress(profile, sent, data) {
    // The 2.3.111 service returns just profile and slots.
    if (data?.v !== 1) return;
    await mergeAdvice(data.advice);
    acceptSettings(sent.settings,data.settings);
    const last = stamp();
    const rev = data.avatarRev;
    if (Number.isSafeInteger(rev) && rev >= 0 && (!last || last.profile !== profile || last.rev <= rev)) {
        const current = storedChoice();
        // An answer to an earlier request must not undo a click made in flight.
        if (current === sent.avatar && valid(data.avatar)) {
            const changed = choice !== data.avatar;
            if (current !== data.avatar) setAvatar(data.avatar);
            choice = data.avatar;
            if (changed) window.dispatchEvent(new Event("wimpeltal-profile-updated"));
        }
        const nameRev = data.nameRev;
        const previous = last?.profile===profile ? last.nameRev ?? 0 : 0;
        const fresh = Number.isSafeInteger(nameRev) && nameRev >= previous;
        if (fresh && storedName()===sent.name && typeof data.name==="string" && data.name!==sent.name) {
            storeName(data.name);
            window.dispatchEvent(new Event("wimpeltal-profile-updated"));
        }
        try { localStorage.setItem(revisionKey,JSON.stringify({profile,rev,nameRev:fresh ? nameRev : previous})); } catch {}
    }
    if (sent.unlocked !== undefined && await mergeCampaign(data))
        window.dispatchEvent(new Event("wimpeltal-profile-updated"));
}

window.addEventListener("storage", event=>{
    if (event.key?.startsWith(settingPrefix)) {
        const name = event.key.slice(settingPrefix.length);
        if (!settingNames.includes(name)) return;
        volatileSettings.delete(name);
        window.dispatchEvent(new Event("wimpeltal-settings-updated"));
        return;
    }
    if (event.key !== key && event.key !== nameKey) return;
    choice = storedChoice();
    window.dispatchEvent(new Event("wimpeltal-profile-updated"));
});
