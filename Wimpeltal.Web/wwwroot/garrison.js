import { garrisonZones, knightImage, sprite, types } from "./construction.js";
import { localText } from "./locales.js";
import { fingerSlider } from "./touch-slider.js";

function node(tag, text = "", style = "") {
    const el = document.createElement(tag);
    el.className = style;
    if (text) el.textContent = text;
    return el;
}

export const zoneColors = ["#60c5b5", "#eb924d", "#e56455"];

// Orders of a shared game show the chosen level until they are confirmed.
let confirmed;
window.addEventListener("wimpeltal-orders", () => confirmed?.());

export function prepareGarrison(panel, t, invoke, sheets) {
    const zones = node("div", "", "post-zones");
    zones.setAttribute("role", "group");
    zones.setAttribute("aria-label", t("Zone wählen", "Select zone"));
    const names = garrisonZones.map(pair => t(...pair));
    let zone = names.length - 1;
    for (let i = zone; i >= 0; --i) {
        const button = node("button", names[i]);
        button.style.setProperty("--flag", zoneColors[i]);
        button.onclick = () => { zone = i; refresh(); };
        zones.append(button);
    }

    const grid = node("div", "", "post-settings");
    const settings = [
        t("Wie viele Ritter sollen die Gebäude bewachen?", "How many knights should guard the buildings?"),
        t("Wie viele bleiben zurück, wenn du angreifst?", "How many stay behind when you attack?")
    ];
    const labels = [t("Wache", "Guard duty"), t("Bleiben beim Angriff zurück", "Stay behind during attacks")];
    const posts = [types.Hut, types.Tower, types.Fortress];
    const controls = settings.map((label, index) => {
        const row = node("label");
        const input = node("input");
        input.type = "range";
        input.min = 0;
        input.max = 4;
        input.step = 1;
        input.setAttribute("aria-label", label);
        fingerSlider(input);
        const ends = node("div", "", "post-ends");
        ends.setAttribute("aria-hidden", "true");
        // One knight on the left, a troop on the right.
        for (const troop of [1, 3]) {
            const end = node("span");
            for (let i = 0; i < troop; i++) end.append(knightImage(sheets, 1));
            ends.append(end);
        }
        const heading = node("div", "", "post-heading");
        heading.append(node("strong", labels[index]));
        for (const [sheet, cell, de, en] of posts) {
            const count = node("span");
            if (sheets) count.append(sprite(sheets, sheet, cell));
            else count.append(t(de, en));
            count.append(node("b"));
            heading.append(count);
        }
        row.append(heading, input, ends);
        grid.append(row);
        input.oninput = () => {
            const value = input.valueAsNumber;
            const other = controls[1 - index].valueAsNumber;
            // The core only accepts a reserve up to the staffing level. Move
            // the other thumb first when the player crosses it.
            if (index === 0 ? value < other : value > other)
                invoke("SetDistributionValue", "knights", 2 * zone + 1 - index, value);
            invoke("SetDistributionValue", "knights", 2 * zone + index, value);
            if (!document.documentElement.classList.contains("multiplayer")) return refresh();
            if (index === 0 ? value < other : value > other) controls[1 - index].value = value;
        };
        return input;
    });
    panel.replaceChildren(zones, grid);
    function refresh() {
        if (panel.hidden) return;
        const data = invoke("DistributionValues", "garrison");
        const values = data.slice(8 * zone, 8 * zone + 8);
        const active = data[24 + zone];
        if (sheets && active !== undefined) {
            const heading = controls[0].parentNode.querySelector(".post-heading");
            let bow = heading.querySelector(".post-bow");
            if (!bow) {
                bow = node("span", "", "post-bow");
                bow.append(sprite(sheets,24,1));
                heading.append(bow);
            }
            bow.classList.toggle("off", !active);
            bow.dataset.tip = localText("Bogenschütze","Archer","Arciere","Archer","Arquero","Boogschutter") + " · " + (active ? "✓" : "–");
            bow.setAttribute("role", "img");
            bow.setAttribute("aria-label",bow.dataset.tip);
        }
        if (values.length !== 8) return;
        [...zones.children].forEach((b, i) => b.setAttribute("aria-pressed", String(names.length - 1 - i === zone)));
        controls.forEach((input, index) => {
            input.value = values[index];
            const counts = input.parentNode.querySelectorAll(".post-heading b");
            const description = posts.map(([, , de, en], i) => {
                const amount = values[2 + 3 * index + i];
                const text = t(de, en) + " " + amount;
                counts[i].textContent = amount;
                counts[i].parentNode.dataset.tip = text;
                return text;
            }).join(" · ");
            input.setAttribute("aria-valuetext", description);
            input.dataset.tip = names[zone] + " · " + settings[index] + " " + description;
        });
    }
    queueMicrotask(refresh);
    confirmed = () => { if (panel.getClientRects().length) refresh(); };
}
