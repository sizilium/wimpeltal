// What a shipyard and a harbour add to the page of every workplace: PopupBox.SeaPage.
import { sea, obstacle } from "./sea-words.js";
import { showShip } from "./ship-ui.js";
import { shipName } from "./sea-records.js";
import { goods } from "./distribution.js";
import { goodIcon, stockRow, menuGlyph, constructionPriority, describeKnight, guardOccupancy, sprite } from "./construction.js";
import { localText } from "./locales.js";

const PLANK = 7, STEEL = 11, BOARDS = 12, BARS = 3;
// Knights and archers cross the sea like goods, by the choice of the military menu.
const KNIGHTS = 33, BOWS = 34;
const ORDER = [KNIGHTS, BOWS, 6, 7, 9, 12, 10, 13, 11, 14, 24, 25, 26, 0, 1, 2, 3, 4, 5];
const SHIP = '<svg viewBox="0 0 32 32" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linejoin="round" stroke-linecap="round"><path d="M4 21h24l-4 7H8zM16 21V4M16 5c5 2 8 6 8 12h-8M13 9c-3 2-5 5-5 8h5"/></svg>';
function el(tag, style, text) {
    const node = document.createElement(tag);
    if (style) node.className = style;
    if (text) node.textContent = text;
    return node;
}

// page(data) fills `store` and answers the heading.
export function seaPage(store, sheets, t, invoke) {
    return data => data[0] === 10 ? yard(store, sheets, t, invoke, data) : harbour(store, sheets, t, invoke, data);
}

function yard(store, sheets, t, invoke, [, , , staff, house, why, ship, work, boards, wood, steel, bars, priority, quay, afloat, working, most, ...fleetIds]) {
    const key = [house, why, ship, work, boards, wood, steel, bars, priority, quay, afloat, working, most, fleetIds].join();
    const head = ship ? work >= 100 && !wood && !bars ? sea("launching") : sea("building")
        : staff < 2 ? null : sea("laid");
    if (store.dataset.sea === key) return head;
    store.dataset.sea = key;
    const body = el("div", "sea-page");
    const order = (text, act, style = "") => {
        const b = el("button", style, text);
        b.type = "button";
        b.onclick = act;
        return b;
    };
    if (!ship) {
        const price = el("div", "ship-price");
        for (const [good, n] of [[PLANK, BOARDS], [STEEL, BARS]]) {
            const part = el("span", "", String(n));
            part.append(goodIcon(sheets, good));
            part.dataset.tip = n + " " + t(...goods[good]);
            price.append(part);
        }
        const begin = order(sea("build"), () => {
            // The yard answers a moment later, online after the round trip.
            if (!invoke("SeaAction", 0, house, 0, 0)) return;
            begin.disabled = true;
            setTimeout(() => { if (begin.isConnected) delete store.dataset.sea; }, 3000);
        }, "primary");
        begin.disabled = house < 0 || !!why;
        body.append(price, begin);
        if (why) body.append(el("p", "ship-why", obstacle(why)));
    } else {
        const bar = el("div", "ship-progress");
        bar.style.setProperty("--done", work + "%");
        bar.setAttribute("role", "progressbar");
        bar.setAttribute("aria-valuenow", work);
        body.append(bar);
        if (wood + boards) body.append(stockRow(sheets, PLANK, t(...goods[PLANK]), boards, wood));
        if (bars + steel) body.append(stockRow(sheets, STEEL, t(...goods[STEEL]), steel, bars));
        if (house >= 0 && work < 100) {
            const label = el("label", "site-priority"), input = el("input");
            input.type = "checkbox";
            input.checked = !!priority;
            input.onchange = () => { if (!invoke("SeaAction", 8, ship, +input.checked, 0)) input.checked = !!priority; };
            label.append(input, el("span", "", localText("Priorisieren", "Prioritize", "Priorità", "Prioriser", "Priorizar", "Voorrang")));
            let sure = false;
            const cancel = order("", () => {
                // The second tap counts, as for every demolition.
                if (sure) return invoke("SeaAction", 6, ship, 0, 0);
                sure = true;
                cancel.classList.add("sure");
                cancel.append(sea("cancel") + "?");
                setTimeout(() => { sure = false; cancel.classList.remove("sure"); cancel.lastChild.nodeType === 3 && cancel.lastChild.remove(); }, 3500);
            }, "ship-cancel");
            cancel.append(menuGlyph("trash"));
            cancel.dataset.tip = sea("cancel");
            cancel.setAttribute("aria-label", sea("cancel"));
            const row = el("div", "ship-site");
            row.append(label, cancel);
            body.append(row);
        }
    }
    if (!quay) body.append(el("p", "ship-why", sea("needQuay")));
    // The ships of the realm: afloat, on the slips, and how many more the harbours take.
    if (afloat + working) {
        const fleet = el("div", "ship-fleet");
        for (let i = 0; i < Math.max(most, afloat + working); i++) {
            const id = fleetIds[i], place = el(id ? "button" : "span", i < afloat ? "afloat" : i < afloat + working ? "working" : "");
            place.innerHTML = SHIP;
            if (id) {
                place.type = "button";
                place.dataset.tip = sea("ship") + " " + shipName(id);
                place.setAttribute("aria-label", place.dataset.tip);
                place.onclick = () => showShip(id);
            }
            fleet.append(place);
        }
        const text = [afloat && `${sea("ship")}: ${afloat}`, working && `${sea("building")}: ${working}`].filter(Boolean).join(" · ");
        fleet.setAttribute("role", "group");
        fleet.setAttribute("aria-label", text);
        body.append(fleet);
    }
    store.replaceChildren(body);
    return head;
}

const label = (t, item) => item === KNIGHTS ? sea("knights") : item === BOWS ? sea("archers") : t(...goods[item]);
const picture = (sheets, item) => item === KNIGHTS ? sprite(sheets, 15, 21) : item === BOWS ? sprite(sheets, 24, 1) : goodIcon(sheets, item);

// Accept with a number, refuse, or send to the other end of the route: the words of the castle.
const modes = () => [localText("Aufnehmen","Accept","Accetta","Accepter","Aceptar","Ontvangen"),
    localText("Sperren","Stop","Blocca","Bloquer","Bloquear","Stoppen"),
    localText("Aussenden","Send out","Invia","Expédier","Enviar","Versturen")];
// More men than ever stand ready: all of them leave.
// A harbour is no barracks.
const most = (item, pile) => item === KNIGHTS ? 6 : item === BOWS ? 3 : pile;
const SEND = 17;
// The watch of the harbour itself.
const WATCH = 35, FULL_WATCH = 6;
const MARKS = ["", '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2.4"><circle cx="8" cy="8" r="5.6"/><path d="M4.2 11.8 11.8 4.2"/></svg>',
    '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round"><path d="M3 13 12.5 3.5M6 3.2h6.8V10"/></svg>'];
let picked = -1, pending = null, chosen = null;
function harbour(store, sheets, t, invoke, [, , , , house, used, space, pile, ...values]) {
    const knights = values.slice(0, 5), rows = values.slice(5);
    const stock = new Map();
    for (let i = 0; i < rows.length; i += 4) stock.set(rows[i], [rows[i + 1], rows[i + 2], rows[i + 3]]);
    // What was set here counts at once. Another harbour shows its own number.
    if (pending?.house === house) {
        // The row is gone when the harbour burns meanwhile.
        if (!stock.has(pending.good) || Date.now() > pending.until || stock.get(pending.good)[1] === pending.value) pending = null;
        else stock.get(pending.good)[1] = pending.value;
    }
    if (chosen?.house === house) {
        const row = stock.get(chosen.good);
        if (Date.now() > chosen.until || row[2] === chosen.mode) chosen = null;
        else { row[2] = chosen.mode; if (chosen.mode) row[1] = 0; }
    }
    const mode = stock.get(picked)?.[2] ?? -1, watch = stock.get(WATCH);
    const head = `${sea("quay")} · ${used}/${space}`;
    const key = [house, picked, mode, document.documentElement.lang, knights].join();
    if (store.dataset.sea !== key) {
        store.dataset.sea = key;
        const body = el("div", "sea-page");
        const bar = el("div", "ship-progress quay-room");
        const grid = el("div", "quay-goods");
        for (const good of ORDER) if (stock.has(good) && (good < KNIGHTS || stock.get(good)[2] >= 0)) {
            const tile = el("button");
            tile.type = "button";
            tile.dataset.good = good;
            tile.disabled = house < 0;
            tile.dataset.tip = label(t, good);
            const number = el("span");
            number.append(el("strong"), el("small"));
            tile.append(picture(sheets, good), number, el("i", "quay-mark"));
            tile.onclick = () => { picked = picked === good ? -1 : good; delete store.dataset.sea; harbour(store, sheets, t, invoke, invoke("DistributionValues", "workplace")); store.querySelector(`[data-good="${good}"]`)?.focus({ preventScroll: true }); };
            tile.setAttribute("aria-pressed", String(picked === good));
            grid.append(tile);
        }
        // Who waits inside and defends the harbour, as in the castle.
        const guard = el("div", watch ? "castle-guard quay-guard" : "quay-knights"), ranks = el("div", "guard-ranks");
        if (watch) {
            const heading = el("div"), stepper = el("div", "guard-stepper");
            heading.append(el("strong", "", sea("watch")), el("small", "guard-present"));
            stepper.setAttribute("role", "group");
            stepper.setAttribute("aria-label", sea("watch"));
            const step = (sign, by, name) => {
                const b = el("button", "", sign);
                b.type = "button";
                b.title = name;
                b.setAttribute("aria-label", name);
                b.onclick = () => {
                    const value = Math.max(0, Math.min(FULL_WATCH, +store.querySelector(".guard-target").textContent + by));
                    if (!invoke("SeaAction", 7, house, WATCH, value)) return;
                    pending = { house, good: WATCH, value, until: Date.now() + 2500 };
                    harbour(store, sheets, t, invoke, invoke("DistributionValues", "workplace"));
                };
                return b;
            };
            stepper.append(el("span", "", localText("Ziel","Target","Obiettivo","Objectif","Objetivo","Doel")),
                step("−", -1, t("Weniger Ritter","Fewer knights")), el("output", "guard-target"), step("+", 1, t("Mehr Ritter","More knights")));
            guard.append(heading, stepper, ranks);
        }
        else guard.append(el("strong", "", sea("knights")), ranks);
        knights.forEach((n, rank) => {
            if (!n) return;
            const item = el("span");
            describeKnight(item, t, rank);
            item.setAttribute("aria-label", n + " " + item.dataset.tip);
            item.append(sprite(sheets, 15, 20 + rank), el("strong", "", String(n)));
            ranks.append(item);
        });
        if (!watch && !ranks.firstChild) ranks.append(el("strong", "", "0"));
        body.append(bar, guard, grid);
        if (mode >= 0 && house >= 0) {
            const good = picked, men = good >= KNIGHTS, row = el("div", men ? "quay-modes men" : "quay-modes");
            row.setAttribute("role", "group");
            row.setAttribute("aria-label", label(t, good));
            modes().forEach((name, i) => {
                // Nobody is turned away at the gate.
                if (men && i === 1) return;
                const b = el("button");
                b.type = "button";
                b.dataset.mode = i;
                b.innerHTML = MARKS[i];
                b.append(el("span", "", name));
                b.setAttribute("aria-pressed", String(mode === i));
                b.onclick = () => {
                    if (mode === i) return;
                    pending = null;
                    if (!(men ? invoke("SeaAction", 7, house, good, i ? SEND : 0) : invoke("SeaAction", 34, house, good, i))) return;
                    chosen = { house, good, mode: i, until: Date.now() + 2500 };
                    harbour(store, sheets, t, invoke, invoke("DistributionValues", "workplace"));
                    store.querySelector(`.quay-modes [data-mode="${i}"]`)?.focus({ preventScroll: true });
                };
                row.append(b);
            });
            body.append(row);
        }
        if (stock.has(picked) && house >= 0 && mode <= 0) {
            const row = el("div", "quay-keep"), count = el("strong");
            const of = picked;
            let later = 0;
            // In steps of two, archers one by one. An odd number of an older match goes to the next even one.
            const set = way => {
                const now = +count.textContent, value = Math.min(most(of, pile), Math.max(0, of === BOWS ? now + way : (way > 0 ? now + 2 : now - 1) & ~1));
                const mine = pending = { house, good: of, value, until: Date.now() + 2500 };
                // Holding counts on. One order at the end is enough.
                clearTimeout(later);
                later = setTimeout(() => { if (!invoke("SeaAction", 7, house, of, value) && pending === mine) pending = null; }, 250);
                harbour(store, sheets, t, invoke, invoke("DistributionValues", "workplace"));
            };
            const step = (sign, by) => {
                const b = el("button", "", sign);
                b.type = "button";
                b.setAttribute("aria-label", sign + " " + label(t, of));
                let wait = 0, ran = false;
                const rest = () => { clearTimeout(wait); wait = 0; };
                const again = () => { if (!b.isConnected || b.disabled) return rest(); ran = true; set(by); wait = setTimeout(again, 110); };
                b.onpointerdown = event => { if (event.button) return; rest(); ran = false; wait = setTimeout(again, 420); };
                b.onpointerup = b.onpointerleave = b.onpointercancel = rest;
                b.oncontextmenu = event => event.preventDefault();
                // A held button that reached its limit gets no click. The keyboard (detail 0) always counts.
                b.onclick = event => { if (!ran || !event.detail) set(by); ran = false; };
                return b;
            };
            const text = el("span");
            text.append(el("b", "", label(t, picked)));
            row.dataset.tip = sea("keep");
            const adjust = el("div", "quay-adjust");
            adjust.append(step("−", -1), count, step("+", 1));
            row.append(text, adjust);
            body.append(row);
        }
        store.replaceChildren(body);
    }
    store.querySelector(".quay-room").style.setProperty("--done", 100 * used / space + "%");
    for (const tile of store.querySelectorAll(".quay-goods button")) {
        const [count, wanted, rule] = stock.get(+tile.dataset.good);
        if (tile.dataset.mode !== String(rule)) { tile.dataset.mode = rule; tile.lastChild.innerHTML = MARKS[rule] ?? ""; }
        tile.classList.toggle("none", !count && !wanted && rule !== 2);
        // "2 / 10": there, and how many shall lie here.
        tile.querySelector("strong").textContent = count;
        tile.querySelector("small").textContent = wanted ? " / " + wanted : "";
        tile.setAttribute("aria-label", tile.dataset.tip + " · " + count + (rule > 0 ? " · " + modes()[rule] : "") + (wanted ? " · " + sea("keep") + " " + wanted : ""));
    }
    if (watch) {
        store.querySelector(".guard-present").replaceChildren(guardOccupancy(Math.min(watch[0], watch[1]), watch[1]));
        const target = store.querySelector(".guard-target");
        target.textContent = watch[1];
        target.previousSibling.disabled = house < 0 || !watch[1];
        target.nextSibling.disabled = house < 0 || watch[1] >= FULL_WATCH;
    }
    const keep = store.querySelector(".quay-adjust strong");
    if (keep) {
        keep.textContent = stock.get(picked)[1];
        keep.previousSibling.disabled = !stock.get(picked)[1];
        keep.nextSibling.disabled = stock.get(picked)[1] >= most(picked, pile);
    }
    return head;
}
