import { showDeposits } from "./site.js";
import { hasKeyboardHints } from "./touch-ui.js";

export function renderDeposits(levels) {
    const panel = document.getElementById("founding-deposits");
    panel.hidden = !levels.length;
    if (levels.length) showDeposits(panel, sheets, text, levels);
}

const bar = document.querySelector("#game-hud");
const help = bar.querySelector("#hud-help");
const clock = bar.querySelector("#hud-clock");
const menuClock = document.getElementById("menu-clock");
const surveyHint = document.querySelector("#survey-hint");
const dock = document.querySelector("#mail-dock");
const minimap = document.querySelector("#minimap");
const buttons = Object.fromEntries([...document.querySelectorAll("[data-hud]")].map(b => [b.dataset.hud, b]));
const main = ["build", "secondary", "map", "stats", "military"];
const speeds = ["pause", "play", "fast"];
// The shared speed of an online match: 0 paused, 1 or 4. Null outside of one.
let coopSpeed = null, sendSpeed, holdTimer, heldFast = false;
// Somebody still picks a castle site: nobody stops the clock (Core Interface.ChoosingCastle).
let noPause = false;
export function cancelHeldFast() {
    clearTimeout(holdTimer);
    heldFast = false;
}
export function setCoopSpeed(speed, send) {
    sendSpeed = send;
    if (coopSpeed === speed) return;
    coopSpeed = speed;
    if (speed !== null) {
        buttons.pause.setAttribute("aria-pressed", String(speed === 0));
        buttons.play.setAttribute("aria-pressed", String(speed === 1));
        buttons.fast.setAttribute("aria-pressed", String(speed === 4));
    } else cancelHeldFast();
}
export function coopKey(tabAction, key) {
    if (coopSpeed === null) return false;
    if (tabAction === 1) {
        clearTimeout(holdTimer);
        holdTimer = setTimeout(() => {
            if (coopSpeed === 1) {
                heldFast = true;
                sendSpeed(4);
            }
        }, 240);
    } else if (tabAction) {
        clearTimeout(holdTimer);
        if (heldFast) sendSpeed(1);
        heldFast = false;
    }
    if (key === " " || key?.toLowerCase() === "p") {
        if (!coopSpeed || !noPause) sendSpeed(coopSpeed ? 0 : 1);
        return true;
    }
    if (key !== "9" && key !== "0") return false;
    sendSpeed(key === "9" ? 4 : 1);
    return true;
}
import { sprite, types, glyphs, menuGlyph } from "./construction.js";
import { browserText as text } from "./language.js";
import { colorEmblem } from "./portraits.js";
const pictures = {
    house:[5,0], road:[5,1], pick:[5,2], map:[5,3], stats:[5,4],
    flag:[5,8], messages:[7,0], return:[7,1], destroy:[7,6]
};
const variants = {
    BuildInactive:["house","Bauen","Build"], BuildSmall:["house","Kleinbau","Small building"],
    BuildLarge:["house","Bauen","Build"], BuildMine:["pick","Mine","Mine"],
    BuildCastle:["home","Hauptburg","Castle"], BuildFlag:["flag","Fahne","Flag"],
    BuildRoad:["road","Wegbau","Road"], BuildRoadStarred:["road","Abbrechen","Cancel road"],
    Destroy:["destroy","Abriss","Demolish"], DestroyBuilding:["destroy","Abriss","Demolish"],
    DestroySite:["destroy","Abriss","Demolish"],
    DestroyRoad:["destroy","Weg entfernen","Remove road"], DestroyInactive:["destroy","Abriss","Demolish"]
};
let sheets;
// The shield and the crystals carry the realm colour. Paint once per team,
// including when the image finishes loading while the game is paused.
let realm = -1;
function orderEmblem(button, file) {
    const image = new Image();
    function paint() {
        if (!image.naturalWidth || button.dataset.look === String(realm)) return;
        let canvas = button.querySelector("canvas");
        if (!canvas) {
            canvas = document.createElement("canvas");
            canvas.width = canvas.height = 168;
            canvas.setAttribute("aria-hidden", "true");
            button.prepend(canvas);
        }
        const ctx = canvas.getContext("2d");
        ctx.clearRect(0,0,168,168);
        ctx.drawImage(image,12,12,144,144);
        if (realm >= 0) colorEmblem(ctx,realm);
        button.dataset.look = realm;
    }
    image.onload = paint;
    return () => {
        if (!image.src) image.src = file;
        else paint();
    };
}
const emblems = {
    geologist:orderEmblem(buttons.survey, "hud-survey.webp"),
    military:orderEmblem(buttons.military, "hud-military.webp")
};
// `name` is the accessible name: what the control does, without input hints.
// `desktop` adds keys or mouse gestures to the tooltip only where the device
// has a keyboard or a fine pointer (A9); `shortcut` feeds aria-keyshortcuts.
function label(key, icon, caption, name, enabled = true, desktop, shortcut) {
    const b = buttons[key];
    if (b.dataset.icon !== icon || (icon === "home" && b.firstElementChild?.width !== (sheets.iconSize ?? 192))) {
        b.dataset.icon = icon;
        b.replaceChildren();
        if (glyphs[icon]) {
            b.append(menuGlyph(icon));
        } else if (icon === "home") {
            b.append(sprite(sheets,types.Castle[0],types.Castle[1]));
        } else if (pictures[icon]) {
            const [sheet, index] = pictures[icon];
            const source = sheets[sheet];
            if (source?.cells[index]) {
                const art = document.createElement("canvas");
                const saved = source.icons?.[index];
                art.width = art.height = saved?.width ?? 144;
                art.setAttribute("aria-hidden","true");
                const context = art.getContext("2d");
                if (saved) context.putImageData(saved,0,0);
                else context.drawImage(source.image, ...source.cells[index], 0, 0, 144, 144);
                b.append(art);
            }
        }
        b.append(document.createElement("span"));
    }
    emblems[icon]?.();
    const span = b.lastElementChild;
    if (span.textContent !== caption) span.textContent = caption;
    b.disabled = !enabled;
    const keyboard = hasKeyboardHints();
    b.dataset.hint = keyboard && desktop ? desktop : name;
    b.setAttribute("aria-label",name);
    if (keyboard && shortcut) b.setAttribute("aria-keyshortcuts",shortcut);
    else b.removeAttribute("aria-keyshortcuts");
}

function closeExtras() {
    help.hidden = true;
}

function explain(b, message = b.dataset.hint) {
    if (!message || dock.contains(b) || b === buttons.home) return;
    help.textContent = message;
    help.hidden = false;
    const bounds = bar.getBoundingClientRect(), target = b.getBoundingClientRect();
    const x = target.left - bounds.left + (target.width - help.offsetWidth) / 2;
    help.style.left = Math.max(0, Math.min(bounds.width - help.offsetWidth - 3, x)) + "px";
}

function positionHome() {
    const home = buttons.home;
    if (home.hidden || bar.hidden || !home.offsetParent) return;
    const stage = home.offsetParent.getBoundingClientRect();
    const panel = bar.getBoundingClientRect(), map = buttons.map.getBoundingClientRect();
    const size = home.offsetWidth, gap = 8;
    let x = panel.right + gap, y = map.top + (map.height - size) / 2;
    const safeRight = parseFloat(getComputedStyle(document.body).getPropertyValue("--right")) || 0;
    const overview = minimap.hidden ? null : minimap.getBoundingClientRect();
    if (x + size + gap > stage.right - safeRight ||
        (overview && y + size > overview.top && x + size + gap > overview.left)) {
        // On narrow phones use the strip above the toolbar. Leave space
        // for an open minimap on the right without shrinking its tap area.
        x = Math.min(map.right - size, overview ? overview.left - gap - size : stage.right);
        y = panel.top - gap - size;
    }
    // On a narrow phone the buttons for ships and trebuchets stand in the same strip.
    const fleet = document.querySelector("#fleet:not([hidden])")?.getBoundingClientRect();
    if (fleet && x < fleet.right + gap && x + size > fleet.left && y < fleet.bottom && y + size > fleet.top) x = fleet.right + gap;
    home.style.left = (x - stage.left) + "px";
    home.style.top = (y - stage.top) + "px";
}

let surveyTimer;
export function targeting() {
    return buttons.survey.getAttribute("aria-pressed") === "true";
}
export function setSurvey(on, feedback = "") {
    clearTimeout(surveyTimer);
    buttons.survey.setAttribute("aria-pressed", String(on));
    bar.classList.toggle("surveying",on);
    document.querySelector("#game").classList.toggle("surveying", on);
    surveyHint.hidden = !on && !feedback;
    surveyHint.textContent = feedback || (matchMedia("(pointer:coarse)").matches
        ? text("Ziel antippen · Geologe erneut zum Abbrechen", "Tap a site · Tap the geologist again to cancel")
        : text("Auf Land oder Gebirge klicken · Esc zum Abbrechen", "Click land or mountains · Esc to cancel"));
    if (feedback) surveyTimer = setTimeout(() => setSurvey(on), 2200);
}
export function dispatchSurvey(result) {
    // A world tap always consumes the selection, even before a network reply.
    setSurvey(false);
    if (result) reportSurvey(result);
}
export function reportSurvey(result) {
    const message = {
        sent: text("Geologe entsandt", "Geologist dispatched"),
        nearby: text("Geologe zur nächsten freien Stelle entsandt", "Geologist sent to the nearest clear spot"),
        paused: text("Auftrag vorgemerkt · Spiel pausiert", "Order queued · Game paused"),
        cancelled: text("Bodensuche abgebrochen", "Survey cancelled"),
        limit: text("Alle Geologen sind unterwegs", "All geologists are out"),
        outside: text("Startpunkt im eigenen Gebiet wählen", "Choose a starting point in your territory"),
        blocked: text("Bodenproben sind nur auf freiem Land möglich", "Surveys require open ground"),
        pending: text("Dieses Ziel wird bereits untersucht", "Already surveying this site"),
        unavailable: text("Kein Geologe frei · Versuche es später erneut", "No geologist available · Try again later"),
        unreachable: text("Kein Landweg zum Ziel", "No land route to this site")
    };
    // A late confirmation must leave a newly selected survey tool active.
    setSurvey(targeting(), message[result]);
}
export function installHud(canvas, worldSheets, invoke, resumeAudio) {
    sheets = worldSheets;
    const stage = bar.parentElement;
    const layout = new ResizeObserver(entries => {
        if (!bar.hidden && entries.some(e => e.target === bar)) {
            // Dragging the minimap across buildings toggles Demolish. Size
            // the landscape map for the full bar, keeping its hit area still.
            const extra = buttons.secondary.hidden && !buttons.build.hidden
                ? buttons.build.getBoundingClientRect().width + parseFloat(getComputedStyle(buttons.build.parentElement).columnGap)
                : 0;
            stage.style.setProperty("--hud-width", Math.round(bar.getBoundingClientRect().width + extra) + "px");
        }
        // Mail, return and menu scale with the stage. Reserve their actual
        // bounds, including safe-area offsets, even on desktop-mode tablets.
        if (!dock.hidden && entries.some(e => e.target === dock || e.target === stage)) {
            const controls = dock.getBoundingClientRect();
            stage.style.setProperty("--mail-height", Math.ceil(controls.height) + "px");
            stage.style.setProperty("--mail-width", Math.ceil(controls.width) + "px");
        }
        positionHome();
    });
    for (const element of [bar, minimap, stage, dock]) layout.observe(element);
    for (const button of Object.values(buttons)) {
        button.addEventListener("pointerenter", event => {
            button.classList.toggle("mouse-over", event.pointerType === "mouse");
            if (event.pointerType === "mouse") explain(button);
        });
        button.addEventListener("pointerleave", () => {
            button.classList.remove("mouse-over");
            help.hidden = true;
        });
        button.addEventListener("focus", () => explain(button));
        button.addEventListener("blur", () => { help.hidden = true; });
    }
    function act(action) {
        closeExtras();
        canvas.focus({preventScroll:true});
        resumeAudio();
        if (action === "survey") return setSurvey(!targeting());
        setSurvey(false);
        if (coopSpeed !== null && speeds.includes(action)) {
            sendSpeed({pause:0,play:1,fast:4}[action]);
            return;
        }
        invoke("HudAction", action);
    }
    const mail = buttons.messages;
    // Handle a touch directly. Safari may delay the compatibility click
    // after a hover change or a rapid second tap.
    const survey = buttons.survey;
    for (const control of [survey, buttons.merge, buttons.map, buttons.sites]) installTouch(control);
    function installTouch(control) {
        let touch, moved;
        control.addEventListener("pointerdown", e => {
            if (e.pointerType === "mouse") delete control.dataset.lastTouch;
            moved = false;
            touch = e.isPrimary && e.pointerType === "touch" ? e : null;
        });
        control.addEventListener("pointermove", e => {
            if (touch?.pointerId === e.pointerId && Math.hypot(e.clientX - touch.clientX, e.clientY - touch.clientY) > 10)
                moved = true;
        });
        control.addEventListener("pointercancel", () => { touch = null; });
        control.addEventListener("pointerup", e => {
            if (touch?.pointerId !== e.pointerId) return;
            const down = touch;
            touch = null;
            control.dataset.lastTouch = performance.now();
            if (!moved && Math.hypot(e.clientX - down.clientX, e.clientY - down.clientY) <= 10)
                act(control.dataset.hud);
        });
    }
    let press, suppressTap = false;
    mail.addEventListener("pointerdown", event => {
        suppressTap = false;
        press = event.isPrimary && event.pointerType !== "mouse" && event.button === 0
            ? {id:event.pointerId, x:event.clientX, y:event.clientY, time:event.timeStamp} : null;
    });
    mail.addEventListener("pointermove", event => {
        if (press?.id === event.pointerId && Math.hypot(event.clientX - press.x, event.clientY - press.y) > 10) {
            press = null;
            suppressTap = true;
        }
    });
    mail.addEventListener("pointercancel", () => { press = null; });
    mail.addEventListener("pointerup", event => {
        if (press?.id === event.pointerId && event.timeStamp - press.time >= 520) {
            suppressTap = true;
            invoke("HudAction", "discard");
        }
        press = null;
    });
    // contextmenu can fire on button-down, before a second mouse button
    // interrupts the gesture. Only discard on a completed secondary click.
    mail.addEventListener("auxclick", event => {
        event.preventDefault();
        if (event.button === 2 && !press && (!event.pointerType || event.pointerType === "mouse"))
            invoke("HudAction", "discard");
    });
    mail.addEventListener("keydown", event => {
        if (event.key === "Delete" && !event.repeat) {
            event.preventDefault();
            invoke("HudAction", "discard");
        }
    });
    for (const group of [bar, dock, buttons.home]) {
        group.addEventListener("click", event => {
            const button = event.target.closest("button");
            if (!button || button.disabled) return;
            if ((event.detail || event.pointerType === "touch") && performance.now() - Number(button.dataset.lastTouch) < 700) return;
            if (button === mail && event.detail && suppressTap) {
                suppressTap = false;
                return;
            }
            const action = button.dataset.hud;
            act(action);
        });
        group.addEventListener("contextmenu", event => event.preventDefault());
        group.addEventListener("keydown", event => {
            if (event.key === "Escape") {
                event.preventDefault();
                closeExtras();
                canvas.focus();
            }
        });
    }
    document.addEventListener("pointerdown", event => {
        if (!bar.contains(event.target)) closeExtras();
    });
    window.addEventListener("blur",closeExtras);
}

// watching: the own castle fell and the person only watches (Core Game.TakesOrders).
// Build, demolish and the sites switch are gone then, not merely disabled; map,
// statistics, the game menu, speed and mail stay.
export function renderHud(actions, playback, seconds, sites, castle, messages, canReturn, canToggleSites, awayFromHome, fastFactor, team, reading = false, watching = false, canMerge = false, founding = false) {
    noPause = founding;
    const castleSheet = sheets?.[types.Castle[0]];
    if (castleSheet && team >= 0 && castleSheet.team !== team) {
        castleSheet.team = team;
        for (const b of [buttons.home,buttons.build])
            if (b.dataset.icon === "home") delete b.dataset.icon;
    }
    if (team >= 0) realm = team;
    bar.hidden = !actions.length;
    dock.hidden = bar.hidden && !reading;
    dock.classList.toggle("reading", reading);
    if (!dock.hidden) renderMail(messages, canReturn, reading);
    const showHome = awayFromHome && !bar.hidden && castle;
    const appearing = buttons.home.hidden && showHome;
    buttons.home.hidden = !showHome;
    bar.dataset.castle = String(castle);
    // The realm stopped taking orders: Core closes road building, the build
    // sites and order popups (Interface.CloseOrdersOfAWatcher); the page ends
    // what it arms itself, so nothing stays armed on screen.
    const startsWatching = watching && bar.dataset.watching !== "true";
    bar.dataset.watching = String(watching);
    if (startsWatching) closeExtras();
    const surveyVisible = !bar.hidden && castle && canToggleSites && !watching;
    bar.parentElement.classList.toggle("tracing-road", actions[0] === "BuildRoadStarred");
    buttons.survey.hidden = !surveyVisible;
    if (!surveyVisible && (targeting() || !surveyHint.hidden)) setSurvey(false);
    if (bar.hidden) { closeExtras(); return; }
    const menuTitle = text("Spielmenü","Game menu");
    label("game","game",menuTitle,menuTitle);
    buttons.game.title = menuTitle;
    label("survey","geologist",text("Geologe","Geologist"),text("Geologen entsenden","Send geologist"));
    for (const [i,key] of main.entries()) {
        const code = actions[i];
        if (key === "secondary") {
            const hide = code.endsWith("Inactive");
            if (hide && !buttons[key].hidden) closeExtras();
            buttons[key].hidden = hide;
        }
        buttons[key].dataset.actionCode = code;
        const [icon,de,en] = variants[code] || [key, ...({
            map:["Karte","Map"],military:["Militär","Military"],stats:["Siedlung","Settlement"],
            build:["Bauen","Build"],secondary:["Abriss","Demolish"]
        })[key]];
        const caption = text(de,en);
        const hint = ({
            BuildCastle:text("Hauptburg errichten","Build your castle"),
            BuildRoadStarred:text("Wegbau abbrechen","Cancel road building"),
            BuildLarge:text("Baumenü öffnen","Open construction menu"),
            BuildSmall:text("Kleine Gebäude bauen","Build small buildings")
        })[code] || caption;
        if (key === "map") label(key,icon,caption,text("Minimap umschalten","Toggle minimap"),!code.endsWith("Inactive"),
            text("Minimap umschalten · M", "Toggle minimap · M"),"M");
        else if (key === "stats") label(key,icon,caption,caption,!code.endsWith("Inactive"),caption+" · 4","4");
        else if (key === "military") label(key,icon,caption,caption,!code.endsWith("Inactive"),caption+" · 5","5");
        else label(key,icon,caption,hint,!code.endsWith("Inactive"),hint+" · "+(i+1),String(i+1));
    }
    buttons.build.hidden = watching;
    buttons.merge.hidden = !canMerge || watching || !(navigator.maxTouchPoints || matchMedia("(any-pointer:coarse)").matches);
    if (!buttons.merge.hidden) label("merge","merge","",text("Nachbarweg verbinden","Connect nearby road"));
    buttons.sites.hidden = watching;
    label("sites","sites",castle ? text("Bauplätze","Sites") : text("Burgplätze","Sites"),
        text("Bauplätze umschalten","Toggle sites"),canToggleSites,
        text("Bauplätze umschalten · B. Rechtsklick für weitere Aktionen, rechts ziehen zum Verschieben.",
            "Toggle sites · B. Right-click for alternate actions, right-drag to pan."),"B");
    buttons.sites.setAttribute("aria-pressed",String(sites));
    const elapsed = [Math.floor(seconds/3600),Math.floor(seconds/60)%60,seconds%60].map(n=>String(n).padStart(2,"0")).join(":");
    if (clock.textContent !== elapsed) {
        clock.dateTime = "PT" + seconds + "S";
        clock.textContent = elapsed;
        menuClock.textContent = elapsed;
        menuClock.dateTime = clock.dateTime;
    }
    menuClock.setAttribute("aria-label", text("Spielzeit", "Game time") + " " + elapsed);
    clock.setAttribute("aria-label", text("Spielzeit", "Game time") + " " + elapsed);
    label("pause","pause",text("Pause","Pause"),text("Pause","Pause"),!founding,text("Pause · P · Leertaste","Pause · P · Space"),"P Space");
    label("play","play",text("Spielen","Play"),text("Normales Tempo","Normal speed"),true,text("Normales Tempo · 0","Normal speed · 0"),"0");
    if (coopSpeed !== null) {
        fastFactor = 4;
        playback = coopSpeed === 4 ? 2 : coopSpeed;
    }
    buttons.fast.hidden = fastFactor <= 1;
    buttons.fast.dataset.factor = String(fastFactor);
    if (fastFactor > 1)
        label("fast","fast","",fastFactor === 4 ? text("Vierfaches Tempo","Fourfold speed") : text("Achtfaches Tempo","Eightfold speed"),true,
            fastFactor === 4
            ? text("Vierfaches Tempo · 9 oder Tab halten","Fourfold speed · 9 or hold Tab")
            : text("Achtfaches Tempo · 9 oder Tab halten","Eightfold speed · 9 or hold Tab"),"9 Tab");
    speeds.forEach((key,i) => buttons[key].setAttribute("aria-pressed",String(playback === i)));
    if (showHome) {
        const hint = text("Zurück zur Hauptburg", "Return to your castle");
        label("home", "home", "", hint);
        buttons.home.title = hint;
        if (appearing) positionHome();
    }
}

function renderMail(messages, canReturn, reading) {
    buttons.messages.hidden = !messages && !reading;
    const mail = buttons.messages;
    const arrived = messages > Number(mail.dataset.count || 0);
    // The name says what is there; how to open or discard depends on the
    // input device and goes into the tooltip only (A9).
    const name = messages ? text("Post","Mail") + " · " + messages : text("Keine neue Post","No new mail");
    const how = hasKeyboardHints()
        ? text("Öffnen · Klick | Älteste löschen · Rechtsklick", "Click to open | Discard oldest · Right-click")
        : text("Tippen zum Öffnen · Halten zum Löschen", "Tap to open · Hold to discard");
    label("messages","messages",text("Post","Mail"),name,messages > 0,messages ? messages + " · " + how + " · Tab" : name, messages ? "Tab" : null);
    mail.title = messages ? (hasKeyboardHints() ? mail.dataset.hint : messages + " · " + how) : name;
    buttons.return.title = text("Zum letzten Ort zurück","Return to previous location");
    mail.dataset.count = messages;
    mail.dataset.badge = messages > 99 ? "99+" : messages;
    if (arrived && !matchMedia("(prefers-reduced-motion: reduce)").matches) {
        mail.querySelector("canvas")?.animate([
            {transform:"none"}, {transform:"translateY(-12%) rotate(-10deg)"},
            {transform:"rotate(8deg)"}, {transform:"none"}
        ], {duration:510,iterations:2});
    }
    buttons.return.hidden = !canReturn;
    label("return","return",text("Zurück","Back"),text("Zum letzten Ort zurück","Return to previous location"));
}
