// Chronicle of the current game (review 2.3.76, feature 7): a short timeline
// of notable events with game time. The page records them while the game
// runs. BrowserChronicle.cs restores the timeline and map from saved games.
import { browserText } from "./language.js";
import { localText } from "./locales.js";
import { sprite } from "./construction.js";
import { buildingInfo } from "./workplace.js";
import { multiplayerName, playerPortrait } from "./avatar.js";
import { playerMark } from "./player-marks.js";
import { gameClock } from "./report.js";
import { showReplay } from "./victory.js";

export const mapPin = '<svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 21s-6.5-6.1-6.5-11a6.5 6.5 0 0 1 13 0c0 4.9-6.5 11-6.5 11Z"/><circle cx="12" cy="10" r="2.3"/></svg>';
const castleType = 24;

export function teamResult(won) {
    return won ? browserText("Ihr Team gewinnt.", "Your team wins.") : browserText("Das KI-Team gewinnt.", "The AI team wins.");
}

export function realmStatus(player, victory) {
    if (player.winner) return browserText("Sieger","Winner");
    if (victory === 1) return localText("Besiegt","Defeated","Sconfitto","Vaincu","Derrotado","Verslagen");
    return browserText("Burg gefallen","Castle fallen");
}

export function allPostsLost() {
    return localText("Sie haben alle Militärgebäude verloren.","You lost all your military buildings.",
        "Hai perso tutti gli edifici militari.","Vous avez perdu tous vos bâtiments militaires.",
        "Has perdido todos tus edificios militares.","Je hebt al je militaire gebouwen verloren.");
}

import { siegeName } from "./siege-ui.js";
function line(entry, victory) {
    const name = multiplayerName(entry.portrait) || entry.name;
    const building = buildingInfo(entry.type);
    const label = building ? browserText(building[2], building[3]) : "";
    switch (entry.kind) {
        case "castle": return browserText("Burg gegründet", "Castle founded");
        case "siege": return browserText("{building} fertig", "{building} finished").replace("{building}", siegeName());
        case "first": return browserText("{building} fertig", "{building} finished").replace("{building}", label);
        case "won": return browserText("Gebäude von {name} erobert", "Building captured from {name}").replace("{name}", () => name);
        case "lost": return browserText("Gebäude an {name} verloren", "Building lost to {name}").replace("{name}", () => name);
        case "land": return browserText("Land an {name} verloren", "Land lost to {name}").replace("{name}", () => name);
        case "out":
            if (!entry.you) return browserText("{name} ist ausgeschieden", "{name} is out").replace("{name}", () => name);
            return victory === 1 ? allPostsLost() : browserText("Ihre Burg ist gefallen", "Your castle has fallen");
        case "winner": return entry.coopWinner ? teamResult(entry.teamWon) : entry.you ? browserText("Sie gewinnen.", "You win.")
            : browserText("{name} gewinnt.", "{name} wins.").replace("{name}", () => name);
        default: return "";
    }
}

function picture(sheets, entry) {
    if(entry.kind==="siege"){
        const image=document.createElement("img");
        image.src="art/tribock.webp";image.alt="";image.width=image.height=32;
        return image;
    }
    if (entry.kind === "castle" || entry.kind === "first") {
        const building = buildingInfo(entry.kind === "castle" ? castleType : entry.type);
        if (building) return sprite(sheets, building[0], building[1]);
    }
    if (entry.portrait >= 0) return playerPortrait(sheets, entry.portrait);
    return sprite(sheets, 7, 4);
}

// Fills list with the chronicle. With jump, entries that have a place get a
// button that closes the menu and moves the map there.
export function renderChronicle(host, sheets, invoker, { jump = false, replay: withReplay = jump }) {
    const data = invoker("Chronicle");
    const list = document.createElement("ol");
    list.className = "chronicle";
    host.replaceChildren(list);
    const entries = data ? data.entries.slice().reverse() : [];
    const replay = withReplay && invoker("RealmReplay");
    host.classList.toggle("chronicle-view", !!replay?.frames?.length);
    const events = new Map();
    let active, seek;
    if (replay?.frames?.length) {
        const map = document.createElement("div");
        map.className = "chronicle-map";
        host.insertBefore(map, list);
        seek = showReplay(map, replay, gameClock, (seconds, chosen) => {
            const entry = chosen ?? entries.find(e => e.t <= seconds);
            const next = events.get(entry);
            if (next !== active) {
                active?.removeAttribute("aria-current");
                active = next;
                active?.setAttribute("aria-current","true");
                if (active && !chosen) {
                    const box = active.getBoundingClientRect(), view = list.getBoundingClientRect();
                    if (box.top < view.top || box.bottom > view.bottom)
                        list.scrollTop += box.top - view.top - (view.height - box.height)/2;
                }
            }
            return entry;
        });
    }
    if (!entries.length) {
        const empty = document.createElement("li");
        empty.className = "chronicle-empty";
        empty.textContent = browserText("Noch keine Ereignisse.", "Nothing recorded yet.");
        list.append(empty);
        return;
    }
    for (const entry of entries) {
        const item = document.createElement("li");
        item.dataset.kind = entry.kind;
        if (entry.color && entry.kind !== "first" && entry.kind !== "castle" && entry.kind !== "siege") item.style.setProperty("--team", entry.color);
        const when = document.createElement("time");
        when.textContent = gameClock(entry.t);
        when.dateTime = "PT" + entry.t + "S";
        const text = document.createElement("span");
        text.textContent = line(entry, data.victory);
        const content = seek ? document.createElement("button") : item;
        if (seek) {
            content.type = "button";
            content.className = "chronicle-event";
            content.onclick = () => seek(entry);
            events.set(entry, content);
            item.append(content);
        }
        content.append(when, picture(sheets, entry));
        if (entry.color && entry.kind !== "first" && entry.kind !== "castle" && entry.kind !== "siege") content.append(playerMark(entry.color, {label: true}));
        content.append(text);
        if (jump && entry.place) {
            const go = document.createElement("button");
            go.type = "button";
            go.className = "chronicle-go";
            go.title = browserText("Auf der Karte zeigen", "Show on the map");
            go.setAttribute("aria-label", go.title + ": " + text.textContent);
            go.innerHTML = mapPin;
            go.onclick = () => {
                if (invoker("ChronicleJump", entry.index)) document.querySelector("#game")?.focus({preventScroll: true});
            };
            item.append(go);
        }
        list.append(item);
    }
    if (seek) {
        active = events.get(entries[0]);
        active.setAttribute("aria-current","true");
    }
}
