import { backButton } from "./menu-back.js";
import { missionGoalsSeen } from "./advisor.js";
import { missionLabel } from "./campaign.js";
import { browserText } from "./language.js";
import { localText } from "./locales.js";
import { multiplayerName, playerPortrait, largePortrait } from "./avatar.js";
import { playerMark } from "./player-marks.js";
import { realmStatus, renderChronicle } from "./chronicle.js";
import { readout, goalIcon, landmarkRow } from "./touch-setup.js";

function panel(host, hub, title) {
    let section = host.querySelector(`[data-hub=${hub}]`);
    if (!section) {
        section = document.createElement("section");
        section.className = "game-menu endgame-panel";
        section.dataset.hub = hub;
        section.setAttribute("role", "dialog");
        section.hidden = true;
        host.append(section);
    }
    const header = document.createElement("header");
    const heading = document.createElement("h2");
    heading.id = hub + "-title";
    heading.textContent = title;
    section.setAttribute("aria-labelledby", heading.id);
    const back = backButton(null);
    back.classList.add("endgame-back");
    const close = document.createElement("button");
    close.className = "hub-close";
    close.dataset.action = "CloseBox";
    close.textContent = "×";
    close.setAttribute("aria-label", browserText("Schliessen", "Close"));
    header.append(back, heading, close);
    const body = document.createElement("div");
    body.className = "endgame-body";
    section.replaceChildren(header, body);
    return {section, body, back};
}

export function installChronicle(host, sheets, invoker) {
    const menu = host.querySelector("[data-hub=statistics]");
    const tile = menu.querySelector("[data-endgame=chronicle]");
    tile.onclick = () => {
        const opened = panel(host, "chronicle", tile.textContent.trim());
        renderChronicle(opened.body, sheets, invoker, { jump: true });
        menu.hidden = true;
        opened.section.hidden = false;
        opened.back.onclick = () => {
            opened.section.hidden = true;
            menu.hidden = false;
            tile.focus({preventScroll: true});
        };
        opened.back.focus({preventScroll: true});
    };
}

// The report owns the chart, the live race and the opponent detail.
// Update cells in place so the game clock never steals focus or scroll position.
function el(tag, text, style) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (style) node.className = style;
    return node;
}

function meter(label, color) {
    const host = el("div",null,"realm-meter");
    host.style.setProperty("--team",color);
    const amount = el("b"), track = el("div"), fill = el("i");
    track.append(fill);
    host.append(amount,track);
    host.setAttribute("role","meter");
    host.setAttribute("aria-label",label);
    host.update = (value, max, percent=false, scale=null) => {
        const min = scale == null ? 0 : Number(readout(scale,0));
        const text = scale != null ? readout(scale,value)
            : percent ? value + "%" : value >= max ? "✓" : value + "/" + max;
        if (amount.textContent === text) return;
        amount.textContent = text;
        fill.style.width = Math.min(100,100*value/max)+"%";
        host.setAttribute("aria-valuemin",min);
        host.setAttribute("aria-valuemax",scale == null ? max : readout(scale,max));
        host.setAttribute("aria-valuenow",scale == null ? Math.min(max,value) : text);
        host.classList.toggle("achieved",scale == null && !percent && value>=max);
    };
    return host;
}

// A single read failure is reported by the engine. Keep the chart usable.
export function readProfiles(invoke) {
    try { return invoke("RivalProfiles"); }
    catch (error) {
        if (!error?.wimpeltalReported) throw error;
        return null;
    }
}

export function renderRival(detail, sheets, r, victory) {
    const portrait = largePortrait(sheets,r.portrait);
    const title = el("h3",multiplayerName(r.portrait) || r.name);
    title.prepend(playerMark(r.color,{label:true}));
    const bio = el("div");
    bio.append(title);
    if (r.ally) bio.append(el("p",localText("Verbündeter","Ally","Alleato","Allié","Aliado","Bondgenoot")));
    if (r.description && !r.human) bio.append(el("p",r.description));
    if (r.eliminated || r.winner) bio.append(el("b",realmStatus(r,victory)));
    const bars = el("div",null,"realm-facts");
    for (const [name,value,share,scale] of [
        [browserText("Gebiet","Territory"),r.land,true],
        [browserText("Gebäude","Buildings"),r.buildings,true],
        [browserText("Militär","Military"),r.military,true],
        ...(!r.human ? [[browserText("KI-Stärke","AI skill"),r.skill,false,1],
            [browserText("Vorräte","Supplies"),r.supplies,false,0]] : [])]) {
        const bar = meter(name,r.color);
        bar.update(value,share ? 100 : 40,share,scale);
        bars.append(el("span",name),bar);
    }
    detail.replaceChildren(portrait,bio,bars);
}

let disposeReport;
export function prepareReport(menu, host, sheets, invoke) {
    disposeReport?.();
    disposeReport = null;
    if (menu !== "report") return;
    const panel = host.querySelector('[data-hub="report"]');
    const chart = panel.querySelector(".report-chart");
    const header = panel.querySelector("header"), back = header.querySelector(".menu-back");
    const originalTitle = header.querySelector("h2");
    const data = readProfiles(invoke);
    if (!data || !back) return;
    const nav = el("nav",null,"realm-tabs"), race = el("div",null,"realm-race");
    const detail = el("div",null,"realm-profile");
    const showGoals = el("button",browserText("Missionsziele","Objectives"));
    const showPlot = el("button",browserText("Verlauf","History"));
    nav.append(showGoals,showPlot);
    chart.before(nav,race,detail);
    const rows = [], seats = [data.self,...data.rivals.filter(r=>r.goals)];
    let inGoals = !!data.goals;
    function tab(goals, scrollTop = 0) {
        inGoals = goals;
        detail.hidden = true;
        chart.hidden = goals;
        race.hidden = !goals;
        nav.hidden = !data.goals;
        showGoals.setAttribute("aria-pressed", String(goals));
        showPlot.setAttribute("aria-pressed", String(!goals));
        panel.scrollTop = scrollTop;
    }
    showGoals.onclick = () => tab(true);
    showPlot.onclick = () => tab(false);
    tab(inGoals);

    function profile(rival, source) {
        const scrollTop = panel.scrollTop;
        const r = readProfiles(invoke)?.rivals.find(x => x.slot === rival.slot) ?? rival;
        nav.hidden = chart.hidden = race.hidden = true;
        detail.hidden = false;
        const go = backButton(()=> {
            go.replaceWith(back);
            originalTitle.hidden = false;
            tab(inGoals, scrollTop);
            source.focus({preventScroll:true});
        });
        renderRival(detail,sheets,r,data.victory);
        originalTitle.hidden = true;
        back.replaceWith(go);
        panel.scrollTop=0;
        go.focus({preventScroll:true});
    }

    if (data.goals) {
        const story = el("details");
        story.append(el("summary",data.subtitle || data.title),el("p",data.briefing));
        story.append(el("small",data.goals.rule));
        const monuments = invoke("MissionInfo",data.mission)?.monuments ?? [];
        const table = el("div",null,"realm-table");
        table.style.setProperty("--seats",seats.length);
        table.append(el("span",browserText("Mission {n}","Mission {n}").replace("{n}",missionLabel(data.mission))));
        for (const seat of seats) {
            const face = el(seat===data.self ? "div" : "button",null,"realm-face");
            face.title = seat.name;
            face.setAttribute("aria-label",seat.name);
            face.append(playerPortrait(sheets,seat.portrait),playerMark(seat.color,{label:true}));
            if (seat !== data.self) face.onclick=()=>profile(seat,face);
            table.append(face);
        }
        for (const [i,goal] of data.goals.items.entries()) {
            const title = el("div",null,"realm-objective");
            const landmark = monuments.find(m => m.key === goal.key);
            title.append(...(landmark ? landmarkRow(landmark,goal.label,sheets) : [goalIcon(sheets,goal.key), el("span",goal.label)]));
            table.append(title);
            for (const seat of seats) {
                const bar = meter(seat.name + " · " + goal.label,seat.color);
                rows.push({bar,seat,i});
                table.append(bar);
            }
        }
        race.append(story,table);
        if (data.mission >= 1 && data.mission <= 5) missionGoalsSeen(invoke);
    }
    function update(next) {
        if (!next?.goals) return;
        for (const {bar,seat,i} of rows) {
            const player = seat === data.self ? next : next.rivals.find(r=>r.slot===seat.slot);
            const goal = player?.goals?.items[i];
            if (goal) bar.update(goal.current,goal.target);
            bar.classList.toggle("eliminated",!!player?.eliminated);
        }
    }
    function inspect(event) {
        const team = event.target.closest(".report-teams button");
        if (!team) return;
        const rival = data.rivals.find(r => r.slot === Array.from(team.parentElement.children).indexOf(team));
        if (!rival) return;
        event.stopPropagation();
        profile(rival,team);
    }
    update(data);
    chart.addEventListener("click",inspect,true);
    const timer = data.goals && setInterval(()=>{
        if (!document.hidden && !panel.hidden && !race.hidden) update(readProfiles(invoke));
    },1200);
    disposeReport = () => {
        clearInterval(timer);
        chart.removeEventListener("click",inspect,true);
        chart.hidden = originalTitle.hidden = false;
        nav.remove(); race.remove(); detail.remove();
    };
}
