// Small buttons left of the toolbar that leaf through the own ships and trebuchets, one tap after the
// other. Each is there only while there is something to leaf through. BrowserFleet.cs knows who is who.
import { sea } from "./sea-words.js";
import { chosen } from "./sea-records.js";
import { seaIcon, showShip, shipTap } from "./ship-ui.js";
import { siegeName, siegePicture, showWagon, wagonChosen, siegeTap } from "./siege-ui.js";

const kinds = {
    s: { picture: () => seaIcon("sail"), caption: () => sea("ship"), now: () => chosen.ship, show: id => { siegeTap(null); showShip(id); } },
    t: { picture: siegePicture, caption: siegeName, now: wagonChosen, show: id => { shipTap(null); showWagon(id); } },
};
export function installFleet(stage, send) {
    const bar = stage.querySelector("#game-hud"), box = document.createElement("div");
    box.id = "fleet";
    box.hidden = true;
    box.setAttribute("role", "group");
    stage.append(box);
    for (const [key, kind] of Object.entries(kinds)) {
        const b = kind.button = document.createElement("button");
        b.type = "button";
        b.dataset.fleet = key;
        b.append(kind.picture(), document.createElement("small"));
        b.onclick = event => {
            event.stopPropagation();
            refresh();
            if (!kind.ids.length) return;
            // After the one that is chosen on the map, otherwise after the last one seen here.
            const next = kind.ids[(kind.ids.indexOf(kind.now() || kind.last) + 1) % kind.ids.length];
            kind.last = next;
            kind.show(next);
            place();
        };
        box.append(b);
    }
    function refresh() {
        const list = bar.hidden ? "" : send("Fleet") || "";
        for (const [key, kind] of Object.entries(kinds)) {
            kind.ids = list.split(",").filter(id => id[0] === key).map(id => +id.slice(1));
            const n = kind.ids.length, b = kind.button;
            b.hidden = !n;
            b.lastChild.textContent = n > 1 ? n : "";
            b.title = kind.caption();
            b.setAttribute("aria-label", b.title + (n > 1 ? " · " + n : ""));
        }
        box.hidden = !list;
        place();
    }
    // Beside the bar. Where it reaches the edge of the screen: above it, and above the orders of a ship.
    function place() {
        if (box.hidden) return;
        const area = stage.getBoundingClientRect(), panel = bar.getBoundingClientRect(), gap = 8;
        const safe = parseFloat(getComputedStyle(document.body).getPropertyValue("--left")) || 0;
        box.classList.remove("row");
        const beside = panel.left - area.left - safe - gap >= box.offsetWidth + gap;
        box.classList.toggle("row", !beside);
        const x = beside ? panel.left - gap - box.offsetWidth : Math.max(panel.left, area.left + safe + 4);
        let bottom = beside ? panel.bottom : panel.top - gap;
        for (const dock of stage.querySelectorAll(".siege-orders:not([hidden])")) {
            const d = dock.getBoundingClientRect();
            if (d.width && d.left < x + box.offsetWidth + 4 && d.right > x && d.bottom > bottom - box.offsetHeight) bottom = Math.min(bottom, d.top - gap);
        }
        box.style.left = x - area.left + "px";
        box.style.bottom = area.bottom - bottom + "px";
    }
    setInterval(() => { if (!document.hidden) refresh(); }, 700);
    window.addEventListener("resize", () => requestAnimationFrame(place));
}
