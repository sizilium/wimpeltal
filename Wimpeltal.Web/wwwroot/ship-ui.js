// Orders for a chosen ship, in the same dock as the trebuchet's. BrowserShipOrders.cs
// owns places, ways and commands.
import { sea, seaCount } from "./sea-words.js";
import { chosen, shipName } from "./sea-records.js";
import { landIcon } from "./ship-landing.js";
import { moveIcon, repairPicture } from "./siege-ui.js";

const PHASE = { anchored: 2, sailing: 3, docked: 4 }, HOLD = 12, SETTLERS = 32, KNIGHTS = 33, BOWS = 34, BOW = 28;
// The cells of art/ship-ui.webp, painted like the orders of the trebuchet.
const icons = ["sail", "helm", "load", "auto", "harbour", "coast", "found", "equip", "anchor", "lost"];
export function seaIcon(name) {
    const icon = document.createElement("i"), n = icons.indexOf(name);
    icon.className = "sea-icon";
    icon.innerHTML = `<svg style="background-position:${25 * (n % 5)}% ${n > 4 ? 100 : 0}%"></svg>`;
    return icon;
}
function el(tag, style, text) {
    const node = document.createElement(tag);
    if (style) node.className = style;
    if (text) node.textContent = text;
    return node;
}

let dock, pins, place, send, good, person, knight, name;
let selected = 0, mode = 0, choice = "", underWay = false, last = "", timer, hoverFrame = 0, hoverPoint, held = {}, noteTimer;
// Under way by a tap on the map or by hand at the wheel: both belong to MOVE.
const MOVE = 1, ROUTE = 2, LOAD = 3, FOUND = 4, LAND = 6;
const { PI, atan2, hypot, cos, sin, round } = Math, TILT = .625;
// The order at the helm: sails 0 to 3 and a heading in 128 points.
let aim = 0, sails = 0, sent = "", sentAt = 0, wheel = null, holding = false;

function close(reset = true) {
    if (!dock || !selected) return;
    if (mode === MOVE) leaveHelm();
    if (reset) { send("ShipTap", 0, 0, -1, 0); send("SelectShip", 0); }
    cancelAnimationFrame(hoverFrame);
    hoverFrame = selected = mode = chosen.ship = 0;
    wheel = null;
    holding = false;
    choice = last = "";
    held = {};
    clearInterval(timer);
    dock.hidden = true;
    dock.replaceChildren();
    delete dock.dataset.key;
}
function open(data) {
    close();
    selected = chosen.ship = parseInt(data);
    send("SelectShip", selected);
    dock.hidden = false;
    draw(data);
    timer = setInterval(refresh, 300);
}
function refresh() {
    if (!selected || document.hidden) return;
    const data = send("ShipInfo", selected);
    if (data) draw(data); else close();
}
function choose(next) {
    if (mode === MOVE) leaveHelm();
    send("ShipTap", 0, 0, -1, selected);
    mode = next;
    choice = "";
    underWay = false;
    if (mode === ROUTE) {
        // The first look also answers when there is only one other harbour.
        const only = send("ShipTap", -1, -1, ROUTE, selected);
        if (only) return steer(only);
    }
    if (mode === FOUND && !send("ShipTap", -1, -1, FOUND, selected)) {
        mode = 0;
        draw(last);
        return refuse(sea("noCoast"));
    }
    if (mode === LAND && !send("ShipTap", -1, -1, LAND, selected)) {
        mode = 0;
        draw(last);
        return refuse(sea("noRaid"));
    }
    draw(last);
}
function steer(route, stay = false) {
    const [home, partner] = route.split(",").map(Number);
    if (!send("SeaAction", 3, selected, home, partner)) return refuse();
    if (stay) send("ShipTap", 0, 0, -2, selected); else choose(0);
    refresh();
}
function order(action, value = 0, extra = 0) {
    if (!send("SeaAction", action, selected, value, extra)) return refuse();
    choose(0);
    refresh();
}
// Off to the beach. A tap on the map decides; the button for the next target can be pressed again and again.
function landAt(to, done = false) {
    if (!send("SeaAction", 13, selected, +to.slice(1), 0)) return refuse(sea("noBeach"));
    if (done) choose(0); else send("ShipTap", 0, 0, -2, selected);
    refresh();
}
// Off at once. The same for the next harbour.
function sail(to, done = false) {
    if (!send("SeaAction", to[0] === "h" ? 9 : 1, selected, +to.replace("h", ""), 0)) return refuse(sea("noWay"));
    // The mate takes over the wheel.
    clearTimeout(later);
    sails = 0;
    sent = "";
    if (done || mode && mode !== MOVE) choose(0); else send("ShipTap", 0, 0, -2, selected);
    refresh();
}
function refuse(text = "") {
    clearTimeout(noteTimer);
    dock.querySelector(".siege-note")?.remove();
    if (text) {
        const note = el("span", "siege-note", text);
        note.setAttribute("role", "status");
        // Above the dock: the buttons keep their places.
        dock.append(note);
        noteTimer = setTimeout(() => note.remove(), 3500);
    }
    dock.animate([{ outline: "2px solid #ff7944" }, { outline: "2px solid transparent" }], 460);
}

// From the page of the yard to one of its ships.
export function showShip(id, stay = false) {
    if (!send(stay ? "PickShip" : "ShowShip", id)) return;
    const data = send("ShipInfo", id);
    if (data) open(data);
}
// A tap on the map. True when a ship has used it.
export function shipTap(p, invoke) {
    if (!dock) return false;
    if (!p) { const used = !!selected; close(); return used; }
    // A tap that just missed the wheel is not a goal.
    if (selected && mode === MOVE && (holding || Date.now() - letGo < 700)) return true;
    if (selected && mode && mode !== LOAD) {
        const answer = invoke("ShipTap", ...p, mode, selected);
        // Beside a goal: back to the buttons of the ship. They need no button for that.
        if (!answer) { const why = mode === MOVE ? "noWay" : mode === LAND ? "noBeach" : ""; choose(0); refuse(why && sea(why)); }
        else if (mode === ROUTE) steer(answer);
        else if (mode === MOVE) sail(answer, true);
        else if (mode === LAND) landAt(answer, true);
        else { choice = answer; draw(last); }
        return true;
    }
    const data = invoke("ShipTap", ...p, 0, 0), same = selected && parseInt(data) === selected;
    const was = selected;
    close();
    if (data && !same) open(data);
    return !!(data || was);
}
// The other button of the mouse sends a chosen ship off at once.
export function orderShip(point) {
    if (!selected) return false;
    const to = send("ShipTap", ...point, MOVE, selected);
    if (to) sail(to); else refuse(sea("noWay"));
    return true;
}
export function previewVoyage(point) {
    if (!selected || mode !== MOVE) return;
    hoverPoint = point;
    hoverFrame ||= requestAnimationFrame(() => {
        hoverFrame = 0;
        if (selected && mode === MOVE) send("ShipTap", ...(hoverPoint?.() ?? [0, 0]), hoverPoint ? 15 : -2, selected);
    });
}

function draw(data) {
    last = data;
    const [head, ...rows] = data.split(";");
    const [id, phase, canStop, auto, docked, home, partner, settlers, wanted, harbours, knights, guards, ashore, canFound, equip, landing, atHelm, set, heading, damage, mending, mendAt, beaching, party, recall, raid, bows, bowsWanted, bowsNear, taken, waits, gives, stage, done] = head.split(",").map(Number);
    const goods = rows.map(row => row.split(",").map(Number));
    if (mode === LOAD && !gives && (!docked || auto) || mode === FOUND && !canFound || mode === LAND && !raid) mode = 0;
    // At the quay the other orders are wanted again.
    if (mode === MOVE && phase === PHASE.sailing) underWay = true;
    else if (mode === MOVE && docked && underWay) { leaveHelm(); mode = 0; underWay = false; }
    // With the keel on the sand the targets have served their turn.
    if (mode === LAND && beaching !== 2) underWay = true;
    else if (mode === LAND && underWay) { mode = 0; underWay = false; send("ShipTap", 0, 0, -1, selected); }
    // Nobody and nothing to load.
    const empty = !goods.length && !(knights + guards + ashore + bows + bowsWanted + bowsNear);
    // The sliders stay as they are while somebody moves them.
    const lacks = equip === 2 && docked && !canFound ? missing(goods, [[SETTLERS, wanted - settlers], [KNIGHTS, guards - knights]]) : [];
    const key = mode === MOVE ? ["move", id, harbours > 1 || harbours && !docked, document.documentElement.lang].join() : JSON.stringify([stage, gives, taken, waits, lacks, empty, bows, beaching, party, recall, raid, damage, mending, mendAt, id, phase, canStop, auto, docked, home, partner, mode, choice, document.documentElement.lang, settlers, knights, canFound, equip, landing, mode === LOAD ? goods.map(g => g[0]) : goods.map(g => [g[0], g[1]])]);
    if (mode === LOAD && key === dock.dataset.key) return level(goods, wanted, [[KNIGHTS, knights, guards, ashore], [BOWS, bows, bowsWanted, bowsNear]]);
    if (key === dock.dataset.key) return mode === MOVE ? turnDial(heading) : advance(id, stage, done);
    dock.dataset.key = key;
    const focus = dock.contains(document.activeElement) ? document.activeElement.dataset.order : null;
    dock.setAttribute("aria-label", sea("ship") + " " + shipName(id));
    dock.classList.toggle("loading", mode === LOAD);
    dock.classList.toggle("steering", mode === MOVE);
    dock.classList.toggle("asking", [ROUTE, FOUND, LAND].includes(mode));
    dock.replaceChildren();
    const button = (order, icon, act, style = "", disabled = false) => {
        const b = el("button", style);
        b.type = "button";
        b.dataset.order = order;
        b.dataset.tip = sea(order);
        b.setAttribute("aria-label", b.dataset.tip);
        b.disabled = disabled;
        b.append(icon);
        b.onclick = event => { event.stopPropagation(); act(); };
        dock.append(b);
        return b;
    };
    const nextHarbour = () => button("nextHarbour", seaIcon("harbour"), () => {
        const to = send("ShipTap", -2, -2, mode, selected);
        if (!to) refuse(sea("noWay")); else if (mode === ROUTE) steer(to, true); else sail(to);
    });
    if (mode === MOVE) {
        const side = el("div", "helm-side");
        side.append(el("strong", "ship-name", shipName(id)));
        // The lines themselves lead back, like Escape.
        for (const part of side.children) part.onclick = event => { event.stopPropagation(); choose(0); };
        dock.append(side, dial());
        if (harbours > 1 || harbours && !docked) side.append(nextHarbour());
        side.append(button("stop", "■", () => { if (atHelm) command(0, aim); send("SeaAction", 2, selected, 0, 0); }));
        aim = heading;
        sails = atHelm ? set : 0;
        turnDial(heading);
    } else if (mode === ROUTE || mode === FOUND || mode === LAND) {
        dock.append(mode === LAND ? landIcon() : seaIcon(mode === FOUND ? "found" : "auto"));
        const ask = el("span", "ship-ask", shipName(id));
        // The picture says what is asked. The words are for the screen reader only.
        ask.setAttribute("aria-label", sea(mode === LAND ? "raid" : mode === FOUND ? "site" : "choose"));
        ask.setAttribute("role", "note");
        dock.append(ask);
        // One far shore after the other, for small screens.
        if (mode === FOUND) button("next", seaIcon("coast"), () => {
            choice = send("ShipTap", -2, -2, FOUND, selected);
            draw(last);
        });
        else if (mode === LAND) button("nextRaid", seaIcon("coast"), () => {
            const to = send("ShipTap", -2, -2, LAND, selected);
            if (to) landAt(to); else refuse(sea("noBeach"));
        });
        else if (harbours > 1 || harbours && !docked) nextHarbour();
        // Only founding asks again: it uses up settlers and goods. The button waits in its place for a coast.
        if (mode === FOUND) button("confirm", "✓", () => order(10, +choice.slice(1)), "", !choice);
        // The line itself leads back as well, like a tap beside a goal and Escape.
        for (const part of [...dock.children].slice(0, 2)) part.onclick = event => { event.stopPropagation(); choose(0); };
    } else if (mode === LOAD) {
        const list = el("div", "ship-loading"), top = el("div", "ship-room");
        top.append(el("strong", "ship-name", shipName(id)), el("span", "ship-left"));
        if (!gives) {
            list.append(slider(SETTLERS, person(), sea("settlers"), 8));
            list.append(slider(KNIGHTS, knight(), sea("knights"), HOLD));
        }
        if (!gives && (bows || bowsWanted || bowsNear)) list.append(slider(BOWS, good(BOW), sea("archers"), HOLD));
        for (const [type] of goods) list.append(slider(type, good(type), name(type), HOLD));
        if (empty) list.append(el("span", "", sea("noGoods")));
        dock.append(top, list);
        // Everything for a new harbour at once. What is still missing then stands beside the hold.
        if (!gives && !canFound) button("equip", seaIcon("equip"), () => { order(11); choose(0); }, equip > 1 ? "yes" : "", !equip).setAttribute("aria-pressed", String(equip > 1));
        button("back", "×", () => choose(0));
        level(goods, wanted, [[KNIGHTS, knights, guards, ashore], [BOWS, bows, bowsWanted, bowsNear]]);
    } else {
        const hold = el("div", "ship-hold"), loaded = [];
        for (const [type, aboard] of goods) for (let i = 0; i < aboard; i++) loaded.push(type);
        const rim = el("strong", "ship-name", shipName(id));
        for (let i = 0; i < knights; i++) loaded.push(KNIGHTS);
        for (let i = 0; i < bows; i++) loaded.push(BOW);
        // The places of those ashore are kept.
        for (let i = 0; i < party; i++) loaded.push(-1);
        for (let i = 0; i < HOLD; i++) {
            const away = loaded[i] === -1, item = loaded[i] === undefined ? el("i", "ship-free") : away || loaded[i] === KNIGHTS ? knight() : good(loaded[i]);
            if (away) item.classList.add("ashore");
            hold.append(item);
        }
        // Settlers live between decks: each has a place of his own beside the twelve.
        const berths = Math.max(settlers, docked ? wanted : 0);
        for (let i = 0; i < berths; i++) hold.append(i < settlers ? person() : el("i", "ship-free"));
        if (berths) hold.style.gridTemplateColumns = `repeat(${Math.min(8, Math.ceil((HOLD + berths) / 2))},22px)`;
        hold.setAttribute("role", "img");
        hold.setAttribute("aria-label", loaded.length + "/" + HOLD + (settlers ? ", " + sea("settlers") + " " + settlers : ""));
        hold.dataset.tip = loaded.length + "/" + HOLD;
        const box = el("div", "ship-box");
        box.append(rim, hold);
        // One line: what the ship is about, and what it still waits for.
        const routed = auto && !landing && !party;
        if (damage && !(taken && !mending)) {
            const state = mending === 1 ? "mending" : mending ? "mendWait" : damage > 1 ? "wrecked" : "damaged";
            box.append(el("span", "ship-hurt" + (damage > 1 ? " bad" : ""), sea(state)));
        } else if (taken) box.append(el("span", "ship-hurt", sea("quayTaken")));
        else if (lacks.length) {
            const line = el("span", "ship-hurt ship-lacks", sea("missing"));
            for (const [type, n] of lacks) line.append(item(type), String(n));
            box.append(line);
        } else if (routed && waits > 0) {
            const line = el("span", "ship-hurt ship-lacks ship-calm", sea("waitFor"));
            for (let w = waits; w > 0; w = Math.floor(w / 64)) line.append(good(w % 64 - 1));
            box.append(line);
        }
        dock.append(box);
        // Loading belongs to the hold. A line sets it apart from the orders, as with the Tribok.
        if (!landing) {
            button("load", seaIcon("load"), () => choose(LOAD), "", !gives && (!docked || !!auto));
            dock.append(el("i", "ship-line"));
        }
        // While the goods for a new harbour go ashore there is nothing to order.
        if (landing) dock.append(el("span", "ship-ask", sea("founding")));
        if (party) dock.append(el("span", "ship-ask", sea(recall ? "recalled" : "ashore")));
        // The orders keep their sequence. What does not fit now is faint. Gold means: switched on.
        if (!landing) {
            button("move", moveIcon(), () => choose(MOVE));
            button("auto", seaIcon("auto"), () => auto ? order(4) : choose(ROUTE), auto ? "yes" : "", !auto && harbours < 2).setAttribute("aria-pressed", String(!!auto));
            if (canFound) button("found", seaIcon("found"), () => choose(FOUND));
        }
        // And what only matters at times.
        if (damage && mendAt && !mending && !taken) button("mend", repairPicture(), () => order(9, mendAt));
        // An attack under way shows here how far it is. A press still gives it another goal.
        if (stage && !landing) {
            const b = button("land", el("i", "raid-film"), () => choose(LAND), "raiding");
            b.disabled = !raid;
            b.dataset.stage = stage;
            b.dataset.tip = sea(stage === 4 ? "recalled" : stage === 3 ? "ashore" : "land");
            b.setAttribute("aria-label", b.dataset.tip + " " + sea("amount").replace("%1", stage).replace("%2", 4));
            b.insertAdjacentHTML("beforeend", RING);
        } else if (raid && !landing) button("land", landIcon(), () => choose(LAND));
        if (party && !recall) button("recall", landIcon(true), () => order(14));
        if (canStop) button("stop", "■", () => order(2));
    }
    if (focus) dock.querySelector(`[data-order="${focus}"]`)?.focus({ preventScroll: true });
    advance(id, stage, done);
}
// Four arcs round the picture of the attack: the voyage, over the plank, the fight, the way back.
const RING = '<svg class="raid-ring" viewBox="-50 -50 100 100" aria-hidden="true">' + [0, 1, 2, 3].map(i => {
    const at = a => `${(45 * sin(a)).toFixed(1)} ${(-45 * cos(a)).toFixed(1)}`, a = i * PI / 2 + .12, b = (i + 1) * PI / 2 - .12;
    return `<path d="M${at(a)}A45 45 0 0 1 ${at(b)}"/><path class="full" pathLength="100" d="M${at(a)}A45 45 0 0 1 ${at(b)}"/>`;
}).join("") + "</svg>";
// The length of the voyage is what was left of it when it was first seen.
let voyage = { id: 0, far: 0 };
function advance(id, stage, done) {
    if (stage !== 1) voyage = { id: 0, far: 0 };
    else if (voyage.id !== id || done > voyage.far) voyage = { id, far: done };
    dock.querySelectorAll(".raid-ring .full").forEach((arc, i) => {
        const now = i + 1 === stage, part = i + 1 < stage ? 100 : !now ? 0 : stage === 1 ? 100 * (1 - done / Math.max(1, voyage.far)) : stage === 3 ? 100 : done;
        arc.style.strokeDasharray = `${Math.max(now ? 8 : 0, part)} 200`;
        arc.classList.toggle("now", now);
    });
}
// A picture for a good or for people.
const item = type => type === SETTLERS ? person() : type === KNIGHTS ? knight() : good(type === BOWS ? BOW : type);
// What is planned and not aboard yet: [good, number].
const missing = (goods, people) => [...goods.map(g => [g[0], g[2] - g[1]]), ...people].filter(([, n]) => n > 0);
// ---- The helm ----
// A round dial on the chart: its direction is the heading on the screen, its distance the sails.
function dial() {
    wheel = el("div", "helm-dial");
    wheel.tabIndex = 0;
    wheel.setAttribute("role", "application");
    wheel.setAttribute("aria-label", sea("helm"));
    wheel.dataset.tip = sea("helmHint");
    wheel.innerHTML = '<svg viewBox="-60 -60 120 120" aria-hidden="true"><circle class="rim" r="57"/><circle class="full" r="50"/><circle class="half" r="37.5"/><circle class="slow" r="23.5"/><circle class="hub" r="9"/>' +
        '<g class="rose">' + Array.from({ length: 16 }, (_, i) => `<path d="M0-${i % 4 ? 53 : 55}v${i % 4 ? 4 : 8}" transform="rotate(${22.5 * i})"/>`).join("") + "</g>" +
        '<g class="bow"><path d="M33 0C27-9 12-10-17-8L-20 0-17 8C12 10 27 9 33 0Z"/><path class="mast" d="M4-9V9M-10-7V7"/></g><g class="order"><path d="M0 0L1 0"/><circle r="8"/></g></svg>';
    const steerTo = event => {
        const box = wheel.getBoundingClientRect(), x = (event.clientX - box.left) / box.width * 120 - 60, y = (event.clientY - box.top) / box.height * 120 - 60, far = hypot(x, y);
        // The heading keeps its value in the hub, where the direction means nothing.
        const to = far < 9 ? aim : round(atan2(y / TILT, x) * 64 / PI) & 127;
        command(far < 9 ? 0 : far < 23.5 ? 1 : far < 37.5 ? 2 : 3, to);
    };
    wheel.onpointerdown = event => { event.preventDefault(); event.stopPropagation(); wheel.setPointerCapture(event.pointerId); holding = true; wheel.focus({ preventScroll: true }); steerTo(event); };
    wheel.onpointermove = event => { if (holding) { event.stopPropagation(); steerTo(event); } };
    wheel.onpointerup = wheel.onpointercancel = event => { if (!holding) return; event.stopPropagation(); holding = false; letGo = Date.now(); command(0, aim); };
    return wheel;
}
let later = 0, letGo = 0;
function command(set, to) {
    sails = set;
    aim = to;
    turnDial();
    clearTimeout(later);
    const order = sails + "," + (sails ? aim : 0), now = performance.now();
    if (order === sent && now - sentAt < 1500) return;
    // A moving finger sends at most eight orders in a second, letting go at once.
    const wait = sails && sent[0] === String(sails) ? 125 - (now - sentAt) : 0;
    if (wait > 0) { later = setTimeout(() => command(sails, aim), wait); return; }
    sent = order;
    sentAt = now;
    if (!send("SeaAction", 12, selected, sails, aim) && sails) refuse();
}
function turnDial(heading) {
    if (!wheel) return;
    const turn = (points, node) => { const a = points * PI / 64; node.setAttribute("transform", `rotate(${atan2(sin(a) * TILT, cos(a)) * 180 / PI})`); };
    if (heading !== undefined) turn(heading, wheel.querySelector(".bow"));
    const order = wheel.querySelector(".order"), far = [0, 17, 31, 44][sails];
    order.style.display = sails ? "" : "none";
    turn(aim, order);
    order.firstChild.setAttribute("d", `M0 0H${far}`);
    order.lastChild.setAttribute("cx", far);
    wheel.dataset.sails = sails;
}
function leaveHelm() {
    clearTimeout(later);
    if (sails && selected) send("SeaAction", 12, selected, 0, aim);
    sails = 0; sent = ""; wheel = null; holding = false;
}
// Arrows: left and right turn the wheel, up and down set and take in the sails.
function helmKey(event) {
    const turn = { ArrowLeft: -3, ArrowRight: 3 }[event.key], more = { ArrowUp: 1, ArrowDown: -1 }[event.key];
    if (event.key === " ") command(0, aim);
    else if (turn) command(sails || 1, aim + turn & 127);
    else if (more) command(Math.max(0, Math.min(3, sails + more)), aim);
    else return false;
    return true;
}

function slider(type, picture, label, most) {
    const row = el("label", "ship-slider"), input = el("input"), count = el("strong");
    input.type = "range";
    input.min = 0;
    input.max = most;
    input.dataset.good = type;
    input.setAttribute("aria-label", label);
    row.dataset.tip = label;
    row.append(picture, el("span", "", label), input, count);
    input.oninput = () => { held[type] = Date.now(); tally(input); };
    input.onchange = () => {
        held[type] = Date.now();
        if (!send("SeaAction", 5, selected, type, +input.value)) { delete held[type]; refuse(); }
        refresh();
    };
    return row;
}
// "3 of 12" beside a slider, and above the list the places that are left.
function tally(input) {
    if (input) input.parentElement.lastChild.textContent = seaCount("amount", input.value, input.dataset.all);
    let left = HOLD;
    for (const other of dock.querySelectorAll(".ship-slider input")) if (+other.dataset.good !== SETTLERS) left -= +other.value;
    const text = dock.querySelector(".ship-left");
    if (text) text.textContent = seaCount("free", Math.max(0, left));
}
// Every slider ends where the hold is full or the quay has no more.
function level(goods, wanted, men) {
    const planned = goods.reduce((n, g) => n + g[2], 0) + men.reduce((n, [, aboard, asked]) => n + Math.max(aboard, asked), 0);
    for (const input of dock.querySelectorAll("input")) {
        const type = +input.dataset.good, g = (type > SETTLERS ? men : goods).find(g => g[0] === type);
        if (Date.now() - (held[type] ?? 0) < 1500 || type !== SETTLERS && !g) continue;
        if (g) input.max = Math.max(g[2], Math.min(HOLD - planned + g[2], g[1] + g[3]));
        input.value = g ? g[2] : wanted;
        input.dataset.all = g ? Math.max(g[2], g[1] + g[3]) : 8;
        input.disabled = +input.max === 0;
        tally(input);
    }
}

export function shipPins(text, reset) {
    if (!pins) return;
    if (reset) close(false);
    const keep = new Set();
    for (const entry of text.split(";")) {
        if (!entry) continue;
        const [kind, id, x, y, faint, tint] = entry.split(","), key = kind + id;
        keep.add(key);
        let pin = pins.get(key);
        if (!pin) {
            pin = el("i", kind === "h" ? "siege-pin pin-harbour" : kind === "f" ? "siege-pin pin-harbour pin-found" : kind === "e" || kind === "a" ? "siege-pin pin-harbour pin-raid" + (kind === "a" ? " picked" : "") : kind === "l" ? "siege-pin pin-coast" : "siege-pin pin-" + kind);
            if (kind === "h") pin.append(seaIcon("anchor"));
            if (tint) pin.style.borderColor = tint;
            if (kind === "e" || kind === "a") pin.append(knight());
            if (kind === "f") pin.append(seaIcon("found"));
            dock.parentElement.append(pin);
            pins.set(key, pin);
        }
        pin.classList.toggle("faint", !!faint);
        place(pin, +x, +y, "-50%");
    }
    for (const [key, pin] of pins) if (!keep.has(key)) { pin.remove(); pins.delete(key); }
}
export function installShips(stage, invoke, placeMarker, goodPicture, personPicture, knightPicture, goodName) {
    dock = el("div", "siege-orders ship-orders");
    dock.hidden = true;
    dock.setAttribute("role", "group");
    stage.append(dock);
    const letter = stage.querySelector("#letter");
    if (letter) new ResizeObserver(() => { if (selected) letter.style.setProperty("--orders-height", dock.offsetHeight + "px"); }).observe(dock);
    pins = new Map();
    place = placeMarker; send = invoke; good = goodPicture; person = personPicture; knight = knightPicture; name = goodName;
    window.addEventListener("keydown", event => {
        if (selected && mode === MOVE && (sails || document.activeElement === wheel) && !event.ctrlKey && !event.altKey && !event.metaKey && !event.target.closest?.("input,textarea,button") && helmKey(event)) {
            event.stopImmediatePropagation();
            event.preventDefault();
            return;
        }
        if (event.key !== "Escape" || !selected) return;
        event.stopImmediatePropagation();
        event.preventDefault();
        mode ? choose(0) : close();
    }, true);
}
