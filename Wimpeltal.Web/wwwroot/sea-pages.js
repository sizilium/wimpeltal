// What a shipyard and a harbour add to the page of every workplace: PopupBox.SeaPage.
import { sea, obstacle } from "./sea-words.js";
import { showShip } from "./ship-ui.js";
import { shipName } from "./sea-records.js";
import { goods } from "./distribution.js";
import { goodIcon, stockRow, menuGlyph, constructionPriority } from "./construction.js";
import { localText } from "./locales.js";

const PLANK = 7, STEEL = 11, BOARDS = 12, BARS = 3;
const ORDER = [6, 7, 9, 12, 10, 13, 11, 14, 24, 25, 26, 0, 1, 2, 3, 4, 5];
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

let picked = -1, pending = null;
function harbour(store, sheets, t, invoke, [, , , , house, used, space, pile, ...rows]) {
    const stock = new Map();
    for (let i = 0; i < rows.length; i += 3) stock.set(rows[i], [rows[i + 1], rows[i + 2]]);
    // What was set here counts at once. Another harbour shows its own number.
    if (pending?.house === house) {
        if (Date.now() > pending.until || stock.get(pending.good)[1] === pending.value) pending = null;
        else stock.get(pending.good)[1] = pending.value;
    }
    const head = `${sea("quay")} · ${used}/${space}`;
    const key = [house, picked, document.documentElement.lang].join();
    if (store.dataset.sea !== key) {
        store.dataset.sea = key;
        const body = el("div", "sea-page");
        const bar = el("div", "ship-progress quay-room");
        const grid = el("div", "quay-goods");
        for (const good of ORDER) if (stock.has(good)) {
            const tile = el("button");
            tile.type = "button";
            tile.dataset.good = good;
            tile.disabled = house < 0;
            tile.dataset.tip = t(...goods[good]);
            const number = el("span");
            number.append(el("strong"), el("small"));
            tile.append(goodIcon(sheets, good), number);
            tile.onclick = () => { picked = picked === good ? -1 : good; delete store.dataset.sea; harbour(store, sheets, t, invoke, invoke("DistributionValues", "workplace")); store.querySelector(`[data-good="${good}"]`)?.focus({ preventScroll: true }); };
            tile.setAttribute("aria-pressed", String(picked === good));
            grid.append(tile);
        }
        body.append(bar, grid);
        if (stock.has(picked) && house >= 0) {
            const row = el("div", "quay-keep"), count = el("strong");
            const of = picked;
            let later = 0;
            // In steps of two. An odd number of an older match goes to the next even one.
            const set = way => {
                const now = +count.textContent, value = Math.min(pile, Math.max(0, (way > 0 ? now + 2 : now - 1) & ~1));
                const mine = pending = { house, good: of, value, until: Date.now() + 2500 };
                // Holding counts on. One order at the end is enough.
                clearTimeout(later);
                later = setTimeout(() => { if (!invoke("SeaAction", 7, house, of, value) && pending === mine) pending = null; }, 250);
                harbour(store, sheets, t, invoke, invoke("DistributionValues", "workplace"));
            };
            const step = (sign, by) => {
                const b = el("button", "", sign);
                b.type = "button";
                b.setAttribute("aria-label", sign + " " + t(...goods[of]));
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
            text.append(el("b", "", t(...goods[picked])), " ", sea("keep"));
            const adjust = el("div", "quay-adjust");
            adjust.append(step("−", -1), count, step("+", 1));
            row.append(text, adjust);
            body.append(row);
        } else if (house >= 0) body.append(el("p", "quay-hint", sea("pickGood")));
        store.replaceChildren(body);
    }
    store.querySelector(".quay-room").style.setProperty("--done", 100 * used / space + "%");
    for (const tile of store.querySelectorAll(".quay-goods button")) {
        const [count, wanted] = stock.get(+tile.dataset.good);
        tile.classList.toggle("none", !count && !wanted);
        // "2 / 10": there, and how many shall lie here.
        tile.querySelector("strong").textContent = count;
        tile.querySelector("small").textContent = wanted ? " / " + wanted : "";
        tile.setAttribute("aria-label", tile.dataset.tip + " · " + count + (wanted ? " · " + sea("keep") + " " + wanted : ""));
    }
    const keep = store.querySelector(".quay-adjust strong");
    if (keep) {
        keep.textContent = stock.get(picked)[1];
        keep.previousSibling.disabled = !stock.get(picked)[1];
        keep.nextSibling.disabled = stock.get(picked)[1] >= pile;
    }
    return head;
}
