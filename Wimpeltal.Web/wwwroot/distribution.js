import { archerGroup, knightOverview, knightRanks, sprite, goodIcon as icon } from "./construction.js";
import { localText } from "./locales.js";
import { percentSlider } from "./touch-slider.js";

export const goods = [
    ["Fisch", "Fish"], ["Schwein", "Pig"], ["Fleisch", "Meat"], ["Korn", "Grain"],
    ["Mehl", "Flour"], ["Brot", "Bread"], ["Holz", "Wood"], ["Bretter", "Planks"],
    null, ["Stein", "Stone"], ["Eisenerz", "Iron ore"], ["Stahl", "Steel"],
    ["Kohle", "Coal"], ["Golderz", "Gold ore"], ["Gold", "Gold"],
    ...Array(9).fill(null), // Historic save IDs 15–23 are no longer goods.
    ["Schwert", "Sword"], ["Schild", "Shield"], ["Bier", "Beer"]
];

// Rows follow the order of the core settings, not the old screen coordinates.
const menus = {
    rations: {
        title: ["Nahrung und Bier", "Food and beer"], reset: "DefaultFoodDistribution",
        rows: [[9, "Steinmine", "Stone mine"], [12, "Kohlemine", "Coal mine"],
            [10, "Eisenmine", "Iron mine"], [13, "Goldmine", "Gold mine"],
            [26, "Wirtshaus", "Tavern"], [26, "Militär", "Military"]]
    },
    transport: {title: ["Transport", "Transport"], reset: "DefaultTransportPriorities"}
};

function element(tag, text, className) {
    const node = document.createElement(tag);
    if (text) node.textContent = text;
    if (className) node.className = className;
    return node;
}

let stockFields = [];
let showArmy, showStoreRules;
export function prepareStocks(host, sheets, t, invoke) {
    let panel = host.querySelector(".stocks");
    if (!panel) {
        panel = element("section", "", "game-menu stocks");
        panel.setAttribute("role", "dialog");
        panel.setAttribute("aria-labelledby", "stock-title");
        host.append(panel);
    }
    panel.dataset.hub = "local-stocks";
    const header = element("header");
    const title = element("h2", t("Vorräte vor Ort", "Stocks here"));
    title.id = "stock-title";
    const close = element("button", "×", "hub-close");
    close.dataset.action = "CloseBox";
    close.setAttribute("aria-label", t("Schliessen", "Close"));
    header.append(title, close);
    const list = element("div", "", "stock-groups");
    stockFields = [];
    const blockable = [];
    const states = [localText("Wird eingelagert","Accepted here","Accettato","Accepté","Se acepta","Wordt opgeslagen"),
        localText("Gesperrt","Blocked","Bloccato","Bloqué","Bloqueado","Geblokkeerd"),
        localText("Gleichmässig verteilen","Distribute evenly","Distribuisci equamente","Répartir équitablement","Repartir por igual","Gelijk verdelen")];
    const actions = [localText("Aufnehmen","Accept","Accetta","Accepter","Aceptar","Ontvangen"),
        localText("Sperren","Stop","Blocca","Bloquer","Bloquear","Stoppen"), states[2]];
    const choices = element("div", "", "stock-options");
    choices.setAttribute("role", "group");
    let selected, canShare;
    function closeChoices() {
        if (!selected) return;
        selected.setAttribute("aria-expanded", "false");
        if (choices.contains(document.activeElement)) selected.focus({preventScroll:true});
        choices.remove();
        selected = null;
    }
    list.onkeydown = event => {
        if (event.key !== "Escape" || !selected) return;
        event.stopPropagation();
        event.preventDefault();
        closeChoices();
    };
    function change(row, id, mode) {
        closeChoices();
        const sharing = mode === 2 || row.classList.contains("shared");
        if (invoke?.("SetDistributionValue", "stores", id, mode) && sharing)
            window.dispatchEvent(new Event("wimpeltal-stock-shared"));
        showStoreRules();
    }
    function picture(id) {
        const frame = element("span", "", "stock-picture");
        frame.append(id >= 28 ? sprite(sheets,24,id-27) : icon(sheets, id));
        return frame;
    }
    function stockRow(row, id, label, amount) {
        row.type = "button";
        row.append(picture(id), element("span", label), amount);
        row.onclick = event => {
            // Keep the one-tap toggle until sharing is available.
            if (!canShare) return change(row, id, row.classList.contains("blocked") ? 0 : 1);
            const open = selected === row;
            closeChoices();
            if (open) return;
            selected = row;
            row.setAttribute("aria-expanded", "true");
            choices.setAttribute("aria-label", label);
            choices.replaceChildren(...actions.map((action, mode) => {
                const option = element("button", "", ["", "blocked", "shared"][mode]);
                option.type = "button";
                option.dataset.storeMode = mode;
                option.append(picture(id), element("span", action));
                option.onclick = () => change(row, id, mode);
                return option;
            }));
            row.after(choices);
            showStoreRules();
            if (!event.detail) choices.querySelector('[aria-pressed="true"]')?.focus({preventScroll:true});
            choices.scrollIntoView({block:"nearest"});
        };
        blockable.push([id, row, label]);
    }
    showStoreRules = () => {
        const [canBlock, mask = 0, distribute, sharedMask = 0] = invoke?.("DistributionValues", "stores") ?? [];
        canShare = distribute;
        if (!canShare) closeChoices();
        if (selected) choices.children[1].hidden = !canBlock;
        for (const [id, row, label] of blockable) {
            const blocked = (mask >>> id & 1) === 1;
            const shared = (sharedMask >>> id & 1) === 1;
            const mode = shared ? 2 : +blocked;
            row.disabled = !canBlock && !canShare;
            row.classList.toggle("blocked", blocked);
            row.classList.toggle("shared", shared);
            row.title = label + " · " + states[mode];
            if (canShare) {
                row.removeAttribute("aria-pressed");
                row.setAttribute("aria-expanded", row === selected);
                if (row === selected) for (const option of choices.children)
                    option.setAttribute("aria-pressed", +option.dataset.storeMode === mode);
            } else {
                row.removeAttribute("aria-expanded");
                row.setAttribute("aria-pressed", blocked);
            }
        }
    };
    for (const [label, ids] of [
        [t("Rohstoffe", "Raw materials"), [6, 7, 9, 12, 10, 13]],
        [t("Nahrung", "Food"), [0, 1, 2, 3, 4, 5]],
        [t("Erzeugnisse", "Products"), [11, 14, 24, 25, 26]]
    ]) {
        const column = element("section");
        column.append(element("h3", label));
        for (const id of ids) {
            const row = element("button");
            const amount = element("strong");
            row.dataset.good = id;
            stockRow(row, id, t(...goods[id]), amount);
            stockFields.push([id, amount]);
            column.append(row);
        }
        list.append(column);
    }
    for (const [id,label] of [[28,t("Bogen","Bow")],[29,t("Pfeilbündel","Arrow bundle")]]) {
        const row = element("button");
        row.hidden = true;
        row.dataset.bowStock = id - 27;
        const amount = element("strong");
        stockRow(row, id, label, amount);
        list.lastElementChild.append(row);
        stockFields.push([id,amount]);
    }
    const policies = element("button", t("Lagerregeln","Warehouse policies"));
    policies.dataset.action = "ShowResourceDirections";
    header.insertBefore(policies,close);
    panel.replaceChildren(header, list);
    showStoreRules();
    let army, archers;
    showArmy = (ranks, warehouse) => {
        if (!ranks.length) return;
        if (!army) {
            title.textContent = warehouse ? t("Lager","Warehouse") : t("Hauptburg", "Castle");
            army = knightOverview(sheets, t, warehouse ? "warehouse" : "castle");
            if (warehouse) header.after(army.section);
            else {
                const overview = element("div", "", "castle-overview");
                archers = archerGroup(true);
                overview.append(army.section, archers.section);
                header.after(overview);
            }
        }
        army.update(ranks);
        if (archers) archers.update(Array.from(ranks.slice(knightRanks.length, knightRanks.length + 6)));
    };
    panel.scrollTop = 0;
}

export function stockCounts(counts, ranks, warehouse) {
    if (!counts.length) return;
    showArmy?.(ranks, warehouse);
    showStoreRules?.();
    for (const [id, node] of stockFields) {
        if (id >= 28) {
            node.parentElement.hidden = id >= counts.length;
            if (node.parentElement.hidden) continue;
        }
        const value = String(counts[id]);
        if (node.textContent !== value) node.textContent = value;
    }
}

export function prepareDistribution(menu, host, sheets, t, invoke) {
    const config = menus[menu];
    if (!config) return;
    let panel = host.querySelector(".distribution");
    if (!panel) {
        panel = element("section", "", "game-menu distribution");
        panel.setAttribute("role", "dialog");
        panel.setAttribute("aria-labelledby", "distribution-title");
        host.append(panel);
    }
    panel.dataset.hub = menu;
    const header = element("header");
    const title = element("h2", t(...config.title));
    title.id = "distribution-title";
    const close = element("button", "×", "hub-close");
    close.dataset.action = "CloseBox";
    close.setAttribute("aria-label", t("Schliessen", "Close"));
    header.append(title, close);
    const hint = config.rows
        ? t("Je höher der Wert, desto höher die Priorität. Änderungen gelten sofort.",
            "Higher values give higher priority. Changes take effect immediately.")
        : t("Oben hat Vorrang. Zeile ziehen oder Pfeile nutzen. Auf Touchscreens kurz halten.",
            "Top rows go first. Drag a row or use the arrows. On touchscreens, hold briefly.");
    const grid = element(config.rows ? "div" : "ol", "", config.rows ? "priority-controls" : "priority-order");
    const footer = element("footer");
    const reset = element("button", t("Zurücksetzen", "Reset"), "reset");
    footer.append(reset);
    const description = element("p", hint);
    description.id = "distribution-hint";
    description.hidden = true;
    const info = element("button", "i", "info-mark");
    info.type = "button";
    info.dataset.tip = hint;
    info.setAttribute("aria-label", localText("Hilfe","Help","Aiuto","Aide","Ayuda","Hulp"));
    info.setAttribute("aria-describedby", description.id);
    header.insertBefore(info, close);
    panel.replaceChildren(header, description, grid, footer);
    grid.setAttribute("aria-describedby", description.id);
    panel.scrollTop = 0;

    // JS interop is synchronous. Wait for the frame that opened this dialog
    // to return before querying the matching popup in the core.
    queueMicrotask(() => {
        if (panel.hidden || panel.dataset.hub !== menu) return;
        const read = () => invoke("DistributionValues", menu);
        const change = (index, value) => invoke("SetDistributionValue", menu, index, value);
        const refresh = config.rows
            ? priorityControls(grid, config.rows, sheets, t, change, read)
            : orderControls(grid, sheets, t, change, read);
        refresh();
        confirmed = () => { if (panel.getClientRects().length && panel.dataset.hub === menu) refresh(true); };
        reset.onclick = () => {
            if (invoke("ChooseGameMenu", config.reset) && !shared()) refresh();
        };
    });
}

// In a shared game an order takes effect only after the relay confirmed it.
// Until then keep showing what the player chose, then read the real values.
const shared = () => document.documentElement.classList.contains("multiplayer");
let confirmed;
window.addEventListener("wimpeltal-orders", () => confirmed?.());

function priorityControls(grid, rows, sheets, t, change, read) {
    const controls = rows.map(([good, de, en], index) => {
        const label = element("label");
        const name = t(de, en);
        const range = percentSlider(element("input"));
        range.setAttribute("aria-label", name);
        const amount = element("strong");
        function update(value) {
            range.value = value;
            amount.textContent = value + "%";
            range.setAttribute("aria-valuetext", amount.textContent);
            range.title = name + " · " + t("Priorität", "Priority") + " " + amount.textContent;
        }
        range.oninput = () => {
            const value = range.valueAsNumber;
            update(change(index, value) ? value : read()[index]);
        };
        label.append(icon(sheets, good), element("span", name), amount, range);
        grid.append(label);
        return update;
    });
    return () => {
        const levels = read();
        // A shared match begun with earlier rules has no beer sliders.
        [...grid.children].forEach((row, i) => { row.hidden = i >= levels.length; });
        levels.forEach((level, i) => controls[i](level));
    };
}

function orderControls(grid, sheets, t, change, read) {
    let order = [];
    let drag = null;
    let frame = 0;
    let suppressClick = false;
    const status = element("div", "", "priority-status");
    status.setAttribute("role", "status");
    grid.after(status);

    function label(pattern, name) {
        return pattern.replace("{good}", name);
    }

    function move(id, rank) {
        if (rank < 1 || rank > order.length || order[rank - 1] === id || !change(id, rank)) return;
        if (shared()) {
            order.splice(order.indexOf(id), 1);
            order.splice(rank - 1, 0, id);
            render();
        } else refresh();
        rows[id].row.scrollIntoView({block: "nearest"});
        status.textContent = label(t("{good}, Platz {rank}", "{good}, rank {rank}"), rows[id].name)
            .replace("{rank}", order.indexOf(id) + 1);
    }

    const transportGoods = [...goods, null, ["Bogen","Bow"], ["Pfeilbündel","Arrow bundle"]];
    const rows = transportGoods.map((names, id) => {
        if (!names) return null;
        const name = t(...names);
        const row = element("li");
        row.dataset.good = id;
        const grip = element("button", "", "priority-grip");
        grip.title = label(t("{good} verschieben", "Reorder {good}"), name);
        grip.setAttribute("aria-label", grip.title);
        grip.setAttribute("aria-keyshortcuts", "ArrowUp ArrowDown Home End");
        grip.append(element("span"));
        row.onpointerdown = event => {
            if (drag || event.pointerType === "touch" || !event.isPrimary || event.button !== 0) return;
            suppressClick = false;
            const capture = event.target.closest("button") || row;
            capture.setPointerCapture(event.pointerId);
            drag = {id, capture, pointer: event.pointerId, x: event.clientX, y: event.clientY};
        };
        row.onpointermove = event => {
            if (drag?.pointer !== event.pointerId) return;
            if (!drag.active && Math.hypot(event.clientX - drag.x, event.clientY - drag.y) < 5) return;
            track(event);
        };
        row.onpointerup = event => {
            if (drag?.pointer !== event.pointerId) return;
            drop(event);
        };
        row.onpointercancel = row.onlostpointercapture = event => {
            if (drag?.pointer === event.pointerId) cancelDrag();
        };
        row.oncontextmenu = event => event.preventDefault();
        grip.onkeydown = event => {
            const current = order.indexOf(id) + 1;
            const rank = {ArrowUp: current - 1, ArrowDown: current + 1, Home: 1, End: order.length}[event.key];
            if (rank === undefined) return;
            event.preventDefault();
            event.stopPropagation();
            move(id, rank);
        };

        function arrow(direction, symbol, title, step) {
            const button = element("button", symbol, "priority-" + direction);
            button.title = label(title, name);
            button.setAttribute("aria-label", button.title);
            button.onclick = event => {
                if (!suppressClick || !event.detail) move(id, order.indexOf(id) + 1 + step);
            };
            return button;
        }
        const up = arrow("up", "↑", t("{good} nach oben verschieben", "Move {good} up"), -1);
        const down = arrow("down", "↓", t("{good} nach unten verschieben", "Move {good} down"), 1);
        const number = element("small");
        number.setAttribute("aria-hidden", "true");
        row.append(grip, number, id >= 28 ? sprite(sheets,24,id-27) : icon(sheets, id), element("span", name), up, down);
        return {row, number, name, up, down};
    });

    // A quick swipe scrolls natively. The grip can still start a drag immediately.
    grid.addEventListener("touchstart", event => {
        if (event.touches.length !== 1) return cancelDrag();
        const row = event.target.closest("li");
        if (!row || drag) return;
        suppressClick = false;
        const finger = event.touches[0];
        drag = {id: Number(row.dataset.good), x: finger.clientX, y: finger.clientY,
            ready: !!event.target.closest(".priority-grip")};
        drag.timer = setTimeout(() => {
            drag.ready = true;
            row.classList.add("priority-dragged");
        }, 230);
    }, {passive: true});
    grid.addEventListener("touchmove", event => {
        if (!drag || drag.capture) return;
        const finger = event.touches[0];
        if (!drag.ready) {
            if (Math.hypot(finger.clientX - drag.x, finger.clientY - drag.y) >= 6) cancelDrag();
            return;
        }
        if (!event.cancelable) return cancelDrag();
        event.preventDefault();
        track(finger);
    }, {passive: false});
    grid.addEventListener("touchend", event => {
        if (!drag || drag.capture) return;
        if (drag.active && event.cancelable) event.preventDefault();
        drop(event.changedTouches[0]);
    }, {passive: false});
    grid.addEventListener("touchcancel", cancelDrag);

    function track(point) {
        if (!drag.active) {
            drag.active = true;
            suppressClick = true;
            rows[drag.id].row.classList.add("priority-dragged");
            frame = requestAnimationFrame(scrollDuringDrag);
        }
        drag.x = point.clientX;
        drag.y = point.clientY;
        updateTarget();
    }

    function drop(point) {
        if (drag.active) track(point);
        const {id, target} = drag;
        cancelDrag();
        if (target) move(id, target);
    }

    grid.onkeydown = event => {
        if (event.key !== "Escape" || !drag) return;
        event.preventDefault();
        event.stopPropagation();
        cancelDrag();
    };

    function clearTarget() {
        if (drag.target)
            rows[order[drag.target - 1]].row.classList.remove("priority-before", "priority-after");
        drag.target = null;
    }

    function cancelDrag() {
        if (!drag) return;
        clearTimeout(drag.timer);
        cancelAnimationFrame(frame);
        clearTarget();
        rows[drag.id].row.classList.remove("priority-dragged");
        const {capture, pointer} = drag;
        drag = null;
        if (capture?.hasPointerCapture(pointer)) capture.releasePointerCapture(pointer);
    }

    function withinList() {
        const box = grid.getBoundingClientRect();
        return drag.x >= box.left && drag.x <= box.right && drag.y >= box.top && drag.y <= box.bottom;
    }

    function updateTarget() {
        clearTarget();
        if (!withinList()) return;
        const target = order.findIndex(id => drag.y <= rows[id].row.getBoundingClientRect().bottom);
        const rank = target < 0 ? order.length : target + 1;
        const current = order.indexOf(drag.id) + 1;
        if (rank === current) return;
        drag.target = rank;
        rows[order[rank - 1]].row.classList.add(rank < current ? "priority-before" : "priority-after");
    }

    function scrollDuringDrag() {
        if (!drag?.active) return;
        if (!grid.getClientRects().length) {
            cancelDrag();
            return;
        }
        if (withinList()) {
            const {top, bottom, height} = grid.getBoundingClientRect();
            const edge = Math.min(48, height / 3);
            const distance = Math.max(0, drag.y - bottom + edge) - Math.max(0, top + edge - drag.y);
            if (distance) {
                grid.scrollTop += Math.round(distance / 3);
                updateTarget();
            }
        }
        frame = requestAnimationFrame(scrollDuringDrag);
    }

    function refresh(keepDrag) {
        if (keepDrag && drag) return;
        cancelDrag();
        const priorities = read();
        if (!priorities.length) return;
        order = priorities.map((_, i) => i).filter(i => rows[i]).sort((a, b) => priorities[b] - priorities[a]);
        render();
    }

    function render() {
        const focus = document.activeElement;
        const focusWasInList = grid.contains(focus);
        const scroll = grid.scrollTop;
        grid.replaceChildren(...order.map((id, rank) => {
            const {row, number, up, down} = rows[id];
            number.textContent = rank + 1;
            up.setAttribute("aria-disabled", String(rank === 0));
            down.setAttribute("aria-disabled", String(rank === order.length - 1));
            return row;
        }));
        grid.scrollTop = scroll;
        if (focusWasInList) focus.focus({preventScroll: true});
    }
    return refresh;
}
