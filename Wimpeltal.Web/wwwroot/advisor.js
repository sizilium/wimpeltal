import { showShip } from "./ship-ui.js";
import { adviceAvailable, rememberOnce, settingsReminderDue } from "./advice-history.js";
import { offerAdvice } from "./save-sync.js";
import { labels } from "./advisor-labels.js";
import { profileSettings, chooseSettings } from "./profile-sync.js";
import { profileKey } from "./storage.js";

const firstDelay = 75000, interval = 6000;
let serial, founded, waiting, environment, panel, loading, timer;
let next, previous, storyAt, suspended, configured, listening = false, bridgeAfter, bridgePending = false, lastSpoken = 0;
let probeAt, sites, urgentUntil, battleCheck, bonusAt = 0;
let mission, goalsAt = Infinity;
let siegeStage = 0, siegeAt = 0, yardAt = 0;
const intro = 1, depot = 2, yard = 4;
// A red sign on the way of a trebuchet, explained while it is still in view.
// The flag comes first: waiting a moment is often enough.
const blockers = [["11","tribockGoods"],["0","tribockTrees"]];
let blocked = null, blockedUntil = 0, blockedAt = 0;
window.addEventListener("wimpeltal-siege-blocked", e => {
    blocked = blockers.find(([kind,key]) => e.detail.includes(kind) && adviceAvailable(key))?.[1] ?? null;
    blockedUntil = Date.now() + 40000;
    blockedAt = 0;
});
const isBonus = key => key === "cursorTip" || key === "stockTip" || key === "balanceTip";
const heard = new Map();
const repetitions = new Map();
const minute = 60000;
// A new workshop needs its own road. Keep reminders about that same
// flag quiet, while allowing a different connection after the normal gap.
const lineKey = h => h.key === "expand" && h.resource >= 0
    ? h.resourceType === "Stonecutter" ? "expandStone" : "expandResource" : h.key;
const topic = h => h.key === "road" ? "road@" + h.position : h.key;
// Count the actual sentence, even if a different plot or carrier wins the
// next search. Only a worsening shortage justifies a second reminder.
function reminder(h, now) {
    const last = repetitions.get(h.key);
    if (!last) return true;
    if (last.count >= 3 || h.key === "garrison") return false;
    const worse = h.priority >= 85 && h.priority > last.priority;
    if (last.count === 2 && !worse) return false;
    return now >= last.time + (h.priority >= 85 ? 10 : 18) * minute;
}
function acted() {
    // Leave room to finish the current action before the next step (often its road).
    next = Math.min(next, Math.max(lastSpoken + 45000, Date.now() + 18000));
}
const storyKey = profileKey("wimpeltal.jost.story");
function readStory() {
    try { return Math.min(5, Math.max(0, Number(localStorage.getItem(storyKey)) || 0)); }
    catch { return 0; }
}
let story, introduced = false, triedWelcome = false, tutorial;
export { introduced, rememberWelcome };
const welcomeKey = profileKey("wimpeltal.jost.welcome");
try { introduced = localStorage.getItem(welcomeKey) === "1"; } catch {}
if (introduced) rememberOnce("welcome");
introduced ||= !adviceAvailable("welcome");
window.addEventListener("wimpeltal-jost-welcome", () => { introduced = true; });
// The player has discovered the option, even if it is switched off again.
window.addEventListener("wimpeltal-stock-shared", () => {
    if (panel?.active("balanceTip")) panel.close();
    if (!adviceAvailable("balanceTip")) return;
    rememberOnce("balanceTip");
    window.dispatchEvent(new Event("wimpeltal-progress"));
});
function rememberWelcome() {
    introduced = true;
    if (adviceAvailable("welcome")) {
        rememberOnce("welcome");
        window.dispatchEvent(new Event("wimpeltal-progress"));
    }
    try { localStorage.setItem(welcomeKey,"1"); } catch {}
}
const touches = new Set();
// A mouse drag on a touch-enabled browser can arrive without pointer
// events. Share the mouse entry when the browser sends both event types.
function pointerKey(e) { return e.pointerType === "mouse" ? "mouse" : e.pointerId ?? "mouse"; }
function pointerDown(e) { touches.add(pointerKey(e)); }
function pointerUp(e) {
    if (e.type !== "mouseup" || !e.buttons) touches.delete(pointerKey(e));
}
function releaseAll() { touches.clear(); }

const language = () => document.documentElement.lang;
export function advisorSupported() { return Object.hasOwn(labels, language()); }
export function advisorLabel() { return labels[language()]?.[0]; }
export function advisorEnabled() {
    // A missing preference includes existing profiles that simply reached
    // mission nine. Keep any explicit choice, including a synced opt-out.
    return profileSettings().advisor ?? true;
}
// The tutorial already has its own live goals. Share preferences and sound
// without starting the campaign's map probes or gesture listeners.
export function tutorialAdvisor(listener) {
    tutorial = listener;
    updateTutorial();
}
function updateTutorial() {
    tutorial?.(advisorSupported() && advisorEnabled() ? language() : "", environment?.sound);
}
export function setAdvisorEnabled(value) {
    chooseSettings({advisor:value});
    configure();
}

export function installAdvisor(stage, invoke, placeMarker, sound, resourceIcon) {
    environment = {stage, offerAdvice, adviceAvailable, invoke, placeMarker, sound, resourceIcon, rememberWelcome, acted, showShip};
    document.addEventListener("visibilitychange", configure);
    window.addEventListener("wimpeltal-settings-updated", configure);
    new MutationObserver(configure).observe(document.documentElement, {attributes:true, attributeFilter:["lang"]});
    configure();
}

// This callback runs inside the .NET frame. Never call back into it synchronously.
export function advisorState(id, level, hasCastle, blocked, siege = 0) {
    mission = level;
    if (serial !== id || siege !== siegeStage || blocked) siegeAt = yardAt = 0;
    siegeStage = siege;
    if (serial !== id || !hasCastle && founded) {
        serial = id;
        configured = false;
        heard.clear();
        repetitions.clear();
        lastSpoken = bonusAt = 0;
        bridgePending = false;
        triedWelcome = false;
        panel?.close(false);
    }
    founded = hasCastle;
    waiting = blocked;
    queueMicrotask(configure);
}

export function advisorPoint(x,y,end) { panel?.point(x,y,end); }
export function advisorBuildMenu(grid, key) { panel?.buildMenu(grid, key); }
export function bridgeQuestion() { bridgePending = true; }

// Only the objectives in the live report count, not the briefing at setup.
export function missionGoalsSeen(invoke) {
    goalsAt = Infinity;
    invoke("MissionReminder", true);
    if (panel?.active("missionGoals")) {
        panel.close();
        acted();
    }
}

function configure() {
    updateTutorial();
    const enable = environment && founded && !tutorial && advisorSupported() && advisorEnabled();
    if (environment && (!!enable !== listening || enable && !configured)) {
        listening = !!enable;
        const listen = listening ? "addEventListener" : "removeEventListener";
        window[listen]("pointerdown",pointerDown,true);
        window[listen]("pointerup",pointerUp,true);
        window[listen]("pointercancel",pointerUp,true);
        window[listen]("mousedown",pointerDown,true);
        window[listen]("mouseup",pointerUp,true);
        window[listen]("blur",releaseAll);
        if (!listening) releaseAll();
        environment.invoke("AdvisorListening", listening);
    }
    if (!enable || !configured) {
        siegeAt = 0;
        panel?.close();
        clearInterval(timer);
        timer = null;
        suspended = previous = null;
        configured = enable;
        if (!enable) { bridgePending = false; return; }
        battleCheck = 0;
        bridgeAfter = Date.now() + 35000;
        next = Date.now() + firstDelay;
        goalsAt = mission >= 1 && mission <= 5 ? Date.now() + 5 * minute : Infinity;
        probeAt = Date.now() + 40000;
        sites = urgentUntil = 0;
        storyAt = Date.now() + 6 * 60000;
        story = readStory();
        for (let i = 1; i <= story; ++i) rememberOnce("story" + i);
    }
    if (waiting || document.hidden) {
        siegeAt = 0;
        suspended ??= Date.now();
        if (document.hidden || !panel?.active()) {
            clearInterval(timer);
            timer = null;
        }
    } else {
        if (suspended != null) {
            const pause = Date.now() - suspended;
            next += pause;
            goalsAt += pause;
            probeAt += pause;
            bridgeAfter += pause;
            storyAt += pause;
            if (bonusAt > suspended) bonusAt += pause;
            suspended = null;
        }
        timer ??= setInterval(check, 350);
    }
}

function occupied() {
    return touches.size || document.querySelector("#game-hud[hidden], #game-menus:not([hidden]), #letter:not([hidden]), dialog[open]");
}

function waitForBattle(now) {
    if (!environment.invoke("AdvisorUnderAttack")) return false;
    previous = null;
    battleCheck = now + interval;
    return true;
}

function check() {
    const now = Date.now();
    // A site may finish before the next ordinary speech slot. Check it first,
    // then let the one-time introduction use its own visible-time clock.
    if (siegeStage && configured && !waiting && !document.hidden && !occupied()) {
        const free = !loading && !panel?.active() && now >= battleCheck;
        if (now >= blockedUntil) blocked = null;
        if (blocked && free && now >= blockedAt) {
            blockedAt = now + 2000;
            present({key:blocked, story:true});
            return;
        }
        if (free && (siegeStage & yard) && now >= yardAt && adviceAvailable("tribockTrapped")) {
            yardAt = now + 2000;
            const warning = environment.invoke("SiegeAdvice", yard, 0);
            if (warning?.length === 0) yardAt = now; // Continue a large search on the next check.
            if (warning?.[0] === "tribockTrapped") {
                present({key:warning[0],position:+warning[1],subject:+warning[2],caption:warning[3],
                    priority:100,zone:-1,end:-1});
                return;
            }
        }
        const ready = siegeStage & (intro | depot);
        const lesson = ready && adviceAvailable("tribockTip");
        const supply = ready === depot && adviceAvailable("depotTip");
        if (lesson || supply) {
            const stamp = performance.now(), elapsed = siegeAt ? Math.floor(stamp - siegeAt) : 0;
            siegeAt = stamp;
            const tip = environment.invoke("SiegeAdvice", lesson ? intro : depot, elapsed);
            if (tip && free && (lesson || now >= next) && tip[0] === (lesson ? "tribockTip" : "depotTip")) {
                present({key:tip[0],position:+tip[1],subject:+tip[2],priority:80,zone:-1,end:-1});
                return;
            }
        } else siegeAt = 0;
    } else siegeAt = 0;
    if (panel?.active()) {
        panel.update(now);
        return;
    }
    if (waiting) {
        clearInterval(timer);
        timer = null;
        return;
    }
    const answer = bridgePending && now >= bridgeAfter && now - lastSpoken >= 45000;
    if (loading || !answer && now < next && now < probeAt || occupied()) return;
    if (now < battleCheck) return;
    if (answer) {
        if (waitForBattle(now)) return;
        bridgePending = false;
        const result = environment.invoke("BridgeAdvice");
        if (result && now >= (heard.get("bridge") ?? 0)) {
            const [key, pos] = result.split(",");
            const hint = {key,position:+pos,zone:-1,subject:0,end:-1};
            if (adviceAvailable(key) && reminder(hint,now)) {
                present(hint);
                return;
            }
        }
        if (now < next) return;
    }
    // configure() tracks language, settings, visibility and game changes.
    if (!configured) return;
    // A changed construction order can be urgent while the ordinary cooldown
    // is still running. Confirm it twice, and keep the normal cadence otherwise.
    const early = now < next;
    if (early && now < probeAt) return;
    probeAt = now + 8000;
    const stamp = environment.invoke("AdvisorSites");
    if (early && !(now < urgentUntil) && stamp === sites) return;
    if (!answer && waitForBattle(now)) return;
    sites = stamp;
    if (!early) next = now + interval;
    const candidates = environment.invoke("AdvisorHints")?.map(row => {
        const [key, pos, priority, zone, subject, end, resource, resourceType] = row.split(",");
        return {key, position:+pos, priority:+priority, zone:+zone, subject:+subject, end:+end, resource:+resource, resourceType};
    }) ?? [];
    // Filter before choosing a winner. An exhausted high-priority warning
    // must not hide a useful later suggestion. Quiet road markers come last.
    const eligible = h => (!isBonus(h.key) || now >= bonusAt) && adviceAvailable(lineKey(h)) && now >= (heard.get(topic(h)) ?? 0) &&
        (!early || h.key.startsWith("cancel") || lastSpoken && h.priority >= 95);
    const best = candidates.find(h => eligible(h) && reminder(h,now)) ??
        candidates.find(h => h.key === "road" && eligible(h));
    // A normal slot after the opening, with emergencies taking precedence.
    if (!early && now >= goalsAt && (best?.priority ?? 0) < 95 && adviceAvailable("missionGoals")) {
        const caption = environment.invoke("MissionReminder", false);
        if (caption) {
            previous = null;
            present({key:"missionGoals", story:true, caption});
            return;
        }
        goalsAt = Infinity;
    }
    if (early && !best) { previous = null; return; }
    // A passing delivery or a briefly disconnected road must not trigger a warning.
    if (best && (best.key !== previous?.key || best.zone !== previous.zone || best.resource !== previous.resource || best.end !== previous.end || best.subject !== previous.subject ||
        !best.subject && best.position !== previous.position)) {
        previous = best;
        if (early) urgentUntil = now + 16000;
        return;
    }
    previous = null;
    // Use an ordinary speech slot after five tips. Leave the first tip
    // of a new game and urgent warnings to the settlement itself.
    if (!early && lastSpoken && (best?.priority ?? 0) < 80 && settingsReminderDue()) {
        present({key:"tipSettings", story:true});
        return;
    }
    while (story < 5 && !adviceAvailable("story" + (story + 1))) story++;
    const anecdote = !early && !best && introduced && story < 5 && now >= storyAt && !candidates.some(h => h.priority >= 80);
    if (!best && !anecdote) {
        next = now + 24000;
        return;
    }
    if (best && isBonus(best.key)) present({key:best.key, story:true});
    else present(anecdote ? {key:"story" + (story + 1), story:true} : best);
}

function present(hint) {
    hint.lineKey = lineKey(hint);
    const anecdote = hint.story;
    const session = serial, lang = language();
    loading = Promise.all([import("./advisor-panel.js"), panel?.lang === lang ? null :
        fetch("./advisor-" + lang + ".json").then(r => r.json())]).then(async ([{createAdvisor}, lines]) => {
        const ready = () => configured && language() === lang && serial === session && suspended == null && !occupied() &&
            !environment.invoke("AdvisorUnderAttack");
        if (!ready()) return;
        if (lines) panel = createAdvisor(environment, lang, lines);
        // Introduce Jost once, before the first actual voice line. Re-evaluate the
        // world afterwards, as the player may have solved the original problem.
        if (!introduced && !triedWelcome && !hint.caption && environment.sound()) {
            triedWelcome = true;
            if (hint.key.startsWith("bridge")) bridgePending = true;
            else previous = hint;
            next = Date.now();
            await offerAdvice("welcome", () => ready() && !!environment.sound() && panel.show({key:"welcome",story:true}));
            return;
        }
        hint.markerOnly = hint.key === "road" && !reminder(hint, Date.now());
        const show = () => {
            // The player may have moved, opened a menu or changed games
            // during the profile check. Only a visible tip spends a receipt.
            if (!ready()) return false;
            if (hint.key === "missionGoals") {
                if (!environment.invoke("MissionReminder", false) || !panel.show(hint)) return false;
                environment.invoke("MissionReminder", true);
                goalsAt = Infinity;
                return true;
            }
            if (hint.key === "balanceTip" && !environment.invoke("AdvisorHints")?.some(row => row.startsWith("balanceTip,"))) return false;
            if (!anecdote && !environment.invoke("PointAdvice",hint.key,hint.position,hint.zone,hint.subject,hint.end)) return false;
            if (hint.subject && hint.key.startsWith("sea")) showShip(hint.subject, true);
            return panel.show(hint);
        };
        if (!(hint.markerOnly ? show() : await offerAdvice(lineKey(hint), show))) return;
        lastSpoken = Date.now();
        if (hint.key === blocked) blocked = null;
        if (!anecdote && !hint.markerOnly) {
            const count = (repetitions.get(hint.key)?.count ?? 0) + 1;
            repetitions.set(hint.key, {count, time:lastSpoken, priority:hint.priority});
        }
        urgentUntil = 0;
        probeAt = lastSpoken + 45000;
        if (hint.key.startsWith("cancel")) {
            for (const key of ["cancelHouse","cancelExtra","earlyResidence","earlyHouses","earlyArena"])
                heard.set(key,lastSpoken + 10 * 60000);
        }
        if (hint.key.startsWith("bridge")) heard.set("bridge",lastSpoken + 180000);
        // Real time, including in fast-forward. Never read a list of simultaneous warnings.
        next = Date.now() + (anecdote ? 150000 : 110000);
        if (isBonus(hint.key)) {
            bonusAt = lastSpoken + 10 * minute;
            storyAt = Math.max(storyAt, next);
        } else if (["tipSettings","missionGoals","tribockGoods","tribockTrees"].includes(hint.key)) {
            storyAt = Math.max(storyAt, next);
        } else if (anecdote) {
            storyAt = Date.now() + 15 * 60000;
            story++;
            try { localStorage.setItem(storyKey, String(story)); } catch {}
        } else if (hint.key === "road") {
            heard.set(topic(hint),hint.markerOnly ? Infinity : lastSpoken + 18 * minute);
        }
    }).catch(() => { next = Date.now() + 120000; }).finally(() => { loading = null; });
}
