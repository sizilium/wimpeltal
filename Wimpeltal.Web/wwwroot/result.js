// Result page at the end of a game (review 2.3.76, features 1-3 and 5):
// what happened, the numbers of every realm, the mission record and the
// next step in one tap. The dialog itself is created in wimpeltal.js; this
// module fills it. Only "Main menu" (QuitConfirm) and "Keep watching"
// (CloseBox) go through the engine's menu actions; the other choices call
// ResultChoice, which starts the game directly.
import { browserText } from "./language.js";
import { multiplayerName } from "./avatar.js";
import { playerMark } from "./player-marks.js";
import { updateReport, gameClock } from "./report.js";
import { recordWin, missionRecord, unlockedMissions, missionLabel, opensAt, tribockLesson } from "./campaign.js";
import { allPostsLost, realmStatus, renderChronicle, teamResult } from "./chronicle.js";
import { celebrate } from "./victory.js";

const text = (de, en, n) => browserText(de, en).replace("{n}", n);

function button(caption, onclick, action) {
    const b = document.createElement("button");
    b.type = "button";
    b.textContent = caption;
    if (action) b.dataset.action = action;
    else b.onclick = onclick;
    return b;
}

function paragraph(className, content) {
    const p = document.createElement("p");
    p.className = className;
    p.textContent = content;
    return p;
}

function pennants(count) {
    const row = document.createElement("span");
    row.className = "result-pennants";
    row.setAttribute("role", "img");
    row.setAttribute("aria-label", text("{n} von 3 Wimpeln", "{n} of 3 pennants", count));
    for (let i = 0; i < 3; i++) {
        const flag = document.createElement("i");
        if (i < count) flag.className = "won";
        row.append(flag);
    }
    return row;
}

function facts(info) {
    const table = document.createElement("table");
    table.className = "result-facts";
    const head = table.createTHead().insertRow();
    for (const [de, en] of [["Reich", "Realm"], ["Gebiet", "Territory"], ["Gebäude", "Buildings"], ["Ritter", "Knights"]]) {
        const cell = document.createElement("th");
        cell.scope = "col";
        cell.textContent = browserText(de, en);
        head.append(cell);
    }
    const body = table.createTBody();
    for (const player of info.players) {
        const row = body.insertRow();
        row.style.setProperty("--team", player.color);
        if (player.you) row.className = "you";
        const realm = document.createElement("th");
        realm.scope = "row";
        const name = document.createElement("span");
        name.textContent = multiplayerName(player.portrait) || player.name;
        realm.append(playerMark(player.color, {label: true}), name);
        if (player.winner || player.eliminated) {
            const state = document.createElement("small");
            state.textContent = realmStatus(player, info.victory);
            realm.append(state);
        }
        row.append(realm);
        for (const value of [player.land, player.buildings, player.knights]) row.insertCell().textContent = value;
    }
    return table;
}

function fold(title, open, fill) {
    const details = document.createElement("details");
    details.className = "result-fold";
    const summary = document.createElement("summary");
    summary.textContent = title;
    details.append(summary);
    let filled = false;
    const ensure = () => {
        if (filled || !details.open) return;
        filled = true;
        fill(details);
    };
    details.addEventListener("toggle", ensure);
    details.open = open;
    ensure();
    return details;
}

// ctx: {invoker, sheets, campaignLength, restart(choice), quit}
export function fillResult(dialog, heading, picture, ctx) {
    const {invoker, sheets} = ctx;
    const info = invoker("ResultInfo");
    dialog.classList.add("result-page");
    const footer = document.createElement("footer");
    if (!info) {
        // Without data the page still offers the way out, as before.
        footer.append(button(browserText("Hauptmenü", "Main menu"), null, "QuitConfirm"));
        dialog.replaceChildren(picture, heading, footer);
        return;
    }
    dialog.dataset.result = info.kind;
    const parts = [picture, heading];
    const mission = info.mission;
    if (info.coop) {
        if (info.kind === "watch") {
            heading.textContent = browserText("Ihre Burg ist gefallen", "Your castle has fallen");
            parts.push(paragraph("result-lead", browserText("Ihr Team kann noch gewinnen.", "Your team can still win.")));
        } else {
            heading.textContent = teamResult(info.kind === "victory");
        }
        dialog.setAttribute("aria-label", heading.textContent);
    } else if (info.kind === "watch") {
        parts.push(paragraph("result-lead", info.victory === 1 ? allPostsLost() : browserText(
            "Ihre Burg ist gefallen. Die anderen Reiche kämpfen weiter.",
            "Your castle has fallen. The other realms fight on.")));
        parts.push(paragraph("result-sub", browserText(
            "Sie können weiter zusehen, bis ein Reich gewinnt.",
            "You can keep watching until one realm wins.")));
    } else if (info.kind === "defeat" && info.winnerName) {
        parts.push(paragraph("result-lead", browserText("{name} hat gewonnen.", "{name} has won.").replace("{name}", () => multiplayerName(info.players.find(p=>p.winner)?.portrait) || info.winnerName)));
    } else if (info.kind === "victory") {
        parts.push(paragraph("result-lead", mission
            ? text("Mission {n} gewonnen nach {time} Spielzeit.", "Mission {n} won after {time} of game time.", missionLabel(mission)).replace("{time}", gameClock(info.seconds))
            : browserText("Sie haben alle anderen Reiche besiegt nach {time} Spielzeit.", "You defeated every other realm after {time} of game time.").replace("{time}", gameClock(info.seconds))));
        if (info.epilogue) parts.push(paragraph("result-epilogue", info.epilogue));
    }

    // Mission record: pennants and best time. The unlock note keeps its own
    // status line, the only one in this dialog.
    let record, note, complete;
    if (mission && info.kind === "victory") {
        record = document.createElement("div");
        record.className = "result-record";
        note = document.createElement("p");
        note.setAttribute("role", "status");
        note.className = "result-unlock";
        parts.push(record, note);
    }
    if (info.kind !== "victory" || info.coop)
        parts.push(paragraph("result-sub result-time", browserText("Spielzeit", "Game time") + " · " + gameClock(info.seconds)));
    if (info.kind !== "watch") parts.push(facts(info));

    const chart = fold(browserText("Verlauf aller Reiche", "Course of all realms"), false, details => {
        const root = document.createElement("div");
        root.className = "report-chart";
        details.append(root);
        const data = invoker("RealmReportValues");
        if (data) updateReport(root, sheets, browserText, data.names, Int32Array.from(data.values));
        const [now, step, count] = data?.values ?? [0, 0, 0];
        const start = Math.max(0, now - now % step - (count - 1) * step);
        if (start > 0) details.append(paragraph("result-sub", browserText(
            "Die Kurven zeigen die Spielzeit von {from} bis {to}; ältere Punkte sind zusammengefasst.",
            "The curves show game time from {from} to {to}; older points are merged.")
            .replace("{from}", gameClock(start)).replace("{to}", gameClock(now))));
    });
    const chronicle = fold(browserText("Chronik", "Chronicle"), false, details => {
        const host = document.createElement("div");
        details.append(host);
        renderChronicle(host, sheets, invoker, { replay: info.hasReplay });
    });
    parts.push(chart, chronicle);

    const choices = [];
    if (info.kind === "watch")
        choices.push(button(browserText("Weiter zusehen", "Keep watching"), null, "CloseBox"));
    let next;
    if (mission && info.kind === "victory" && (mission < info.missions || mission === tribockLesson)) {
        next = button(browserText("Nächste Mission", "Next mission"), () => ctx.restart("next"));
        next.hidden = true;
        choices.push(next);
    }
    if (info.keepPlaying) choices.push(button(browserText("Weiterspielen", "Keep playing"), () => ctx.restart("continue")));
    if (info.again) choices.push(button(browserText("Nochmals", "Again"), () => ctx.restart("again")));
    choices.push(button(browserText("Hauptmenü", "Main menu"), null, "QuitConfirm"));
    footer.append(...choices);
    if (choices.length > 2) footer.classList.add("result-many");
    parts.push(footer);
    dialog.replaceChildren(...parts);

    if (info.kind === "victory" && dialog.dataset.celebrated !== String(info.session)) {
        dialog.dataset.celebrated = info.session;
        celebrate(dialog, info.players.find(p => p.you)?.color ?? "#93ffdb", ctx.playVictory, ctx.weak);
    }
    if (!record) return;
    const save = async () => {
        dialog.setAttribute("aria-busy", "true");
        note.replaceChildren();
        let limit;
        try {
            // A database that never answers (older Safari: open neither succeeds nor fails)
            // must not keep the page locked: after the limit the note offers another try.
            const done = await Promise.race([
                recordWin(mission, ctx.campaignLength || info.missions, info.seconds, info.pennantSeconds),
                new Promise((_, reject) => { limit = setTimeout(() => reject(new Error("Campaign storage timed out")), 6000); })]);
            if (done.opened) note.textContent = text("Mission {n} freigeschaltet", "Mission {n} unlocked", mission === 12 ? "12b, 13" : done.opened);
            else note.remove();
            showRecord(record, done.record ?? missionRecord(mission), done, info);
            if (next) next.hidden = (mission === tribockLesson ? opensAt(mission) : mission + 1) > (done.unlocked ?? unlockedMissions());
            if (done.completed && !complete) {
                complete = document.createElement("div");
                complete.className = "result-complete";
                const title = document.createElement("strong");
                title.textContent = browserText("Feldzug abgeschlossen", "Campaign complete");
                // Only the last mission is known to be won: earlier wins may be
                // missing (a campaign from 2.3.76 keeps only its unlock frontier).
                complete.append(title, paragraph("", browserText(
                    "Die letzte Mission ist gewonnen. Wimpeltal dankt Ihnen.",
                    "The last mission is won. Wimpeltal thanks you.")));
                record.after(complete);
            }
        } catch {
            if (!note.isConnected) record.after(note);
            note.textContent = browserText("Fortschritt nicht gespeichert", "Progress not saved");
            const retry = button(browserText("Erneut versuchen", "Try again"), save);
            note.append(" ", retry);
        } finally {
            clearTimeout(limit);
            dialog.removeAttribute("aria-busy");
        }
    };
    void save();
}

function showRecord(host, record, done, info) {
    host.replaceChildren();
    if (!record) return;
    const won = record.pennants ?? 0;
    host.append(pennants(won));
    const lines = document.createElement("span");
    const best = record.best;
    lines.textContent = best == null ? "" : done.newBest && done.previousBest != null
        ? browserText("Neue Bestzeit: {time} (vorher {old})", "New best time: {time} (before {old})")
            .replace("{time}", gameClock(best)).replace("{old}", gameClock(done.previousBest))
        : browserText("Bestzeit: {time}", "Best time: {time}").replace("{time}", gameClock(best));
    host.append(lines);
    const limits = info.pennantSeconds ?? [];
    if (limits.length && won < 3) {
        const hint = document.createElement("small");
        hint.textContent = browserText("Nächster Wimpel unter {time}", "Next pennant under {time}")
            .replace("{time}", gameClock(limits[limits.length - 1 - won]));
        host.append(hint);
    }
}
