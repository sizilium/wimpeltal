import { localText } from "./locales.js";
import { archerPortrait } from "./archery.js";
import { prepareArchers } from "./bow-post.js";
import { prepareGarrison, zoneColors } from "./garrison.js";
import { archerReserveTitle, garrisonZones, goodIcon, guardOccupancy, knightImage, knightPortrait, trainingPortrait, militaryBeerInterval, sprite } from "./construction.js";
import { postArt } from "./sheet-grid.js";
import { armies } from "./report.js";
import { readProfiles, renderRival } from "./rivals.js";
import { backButton } from "./menu-back.js";
import { playerPortrait } from "./avatar.js";
import { playerMark, playerMarkText } from "./player-marks.js";
import { fingerSlider } from "./touch-slider.js";
import { brassGauge } from "./gauge.js";
import { buildingInfo } from "./workplace.js";

let refreshTimer;
// Orders of the menu use the indices behind the six guard settings.
const recruiting = 6, swapping = 7, bowReserve = 8;

// The goods sheet shows a stack of three. Isolate the upper ingot so
// each delivered unit is represented by exactly one bar in the garrison.
function goldBar(sheets) {
    const { image, cells } = sheets[9];
    const bar = document.createElement("canvas");
    bar.width = sheets.iconSize ?? 192;
    bar.height = bar.width * .75;
    bar.setAttribute("aria-hidden","true");
    const ctx = bar.getContext("2d");
    ctx.scale(bar.width / 300, bar.height / 225);
    ctx.translate(-80,-63);
    ctx.beginPath();
    ctx.moveTo(86,239);
    ctx.lineTo(112,161);
    ctx.lineTo(255,71);
    ctx.lineTo(344,87);
    ctx.lineTo(376,162);
    ctx.lineTo(219,278);
    ctx.lineTo(91,248);
    ctx.closePath();
    ctx.clip();
    ctx.imageSmoothingQuality = "high";
    // The mask is measured against the tight silhouette of the gold stack.
    ctx.drawImage(image,...cells[14],20,74,415,319);
    return bar;
}

// Morale can exceed 100 by a wide margin. Keep the same scale for every
// realm and leave room for further gains at the high end of the dial.
function showMorale(dial, label, value) {
    const angle = 180 * Math.atan(value / 75) / Math.PI * 2 - 90;
    dial.style.setProperty("--gauge-angle", angle + "deg");
    dial.setAttribute("aria-label", label + " " + value + "%");
}

function drawArmies(table, sheets, realms, morale, inspect) {
    const most = Math.max(1,...realms.map(r => r.strength));
    const sum = (tag,text,style) => {
        const cell = document.createElement(tag);
        if (style) cell.className = style;
        if (text !== undefined) cell.textContent = text;
        return cell;
    };
    table.tBodies[0].replaceChildren(...realms.map(r => {
        const row = document.createElement("tr");
        row.style.setProperty("--team",r.color);
        const who = sum("th"), name = sum("span",r.name);
        who.scope = "row";
        const spoken = sum("span"," (" + playerMarkText(r.color) + ")","sr-only");
        const face = sum(r.self ? "div" : "button",undefined,"army-face");
        if (!r.self) {
            face.type = "button";
            face.dataset.realm = r.slot;
            face.onclick = () => inspect(r.slot,face);
        }
        face.append(playerPortrait(sheets,r.portrait),playerMark(r.color),name,spoken);
        who.append(face);
        const strength = sum("td"), bar = sum("i");
        bar.style.width = 100*r.strength/most + "%";
        strength.append(sum("b",r.strength),bar);
        const spirit = sum("td"), dial = brassGauge(true);
        showMorale(dial, morale, r.morale);
        spirit.append(dial);
        row.append(who,strength,spirit);
        return row;
    }));
}

function occupiedLabel() {
    return localText("Belegte Plätze","Places filled","Posti occupati","Places occupées","Plazas ocupadas","Bezette plaatsen");
}

export function prepareKnights(menu, host, t, invoke, sheets, drum) {
    clearInterval(refreshTimer);
    if (menu !== "knights" && menu !== "defenders") return;
    const label = localText;
    if (menu === "defenders") {
        const panel = host.querySelector("[data-hub=defenders]") ?? document.createElement("section");
        panel.dataset.hub = menu;
        panel.className = "game-menu defenders";
        panel.setAttribute("role", "dialog");
        panel.setAttribute("aria-labelledby", "post-title");
        panel.innerHTML = `<header><h2 id="post-title"></h2>
            <button class="hub-close" data-action="CloseBox" aria-label="${t("Schliessen","Close")}">×</button></header>
            <div class="post-detail"><div></div><section>
                <h3 id="roster-title"></h3><div class="roster" role="group" aria-labelledby="roster-title"></div>
                <div class="post-supply" role="group">
                    <div class="post-gold" role="img"></div>
                    <div class="post-beer" hidden role="img"><div></div>
                        <span class="beer-clock" aria-hidden="true"></span></div>
                    <div class="post-free" aria-hidden="true"></div>
                </div>
            </section></div>
            <footer><button data-action="SendPatrol" hidden>${t("Patrouille entsenden","Send patrol")}</button></footer>`;
        host.append(panel);
        const refreshArchers = prepareArchers(panel.querySelector("footer"), sheets, t, invoke);
        let last;
        function refreshPost() {
            const data = invoke("DistributionValues", menu);
            if (!data.length) return;
            const [kind, gold, away, patrol, beer, seconds, capacity, knightCapacity, ...ranks] = data;
            refreshArchers();
            const drinks = panel.querySelector(".post-beer");
            if (beer) {
                const remaining = Math.floor(seconds / 60) + ":" + String(seconds % 60).padStart(2, "0");
                const next = label("Nächster Verbrauch","Next drink","Prossimo consumo","Prochaine consommation","Próximo consumo","Volgend verbruik");
                drinks.setAttribute("aria-label",t("Bier","Beer") + " " + beer + " · " + next + " " + remaining);
                drinks.style.setProperty("--beer-left", Math.min(1,seconds / militaryBeerInterval()) + "turn");
            }
            // A ticking clock must not discard a focused knight portrait.
            const snapshot = [kind,gold,away,patrol,beer,capacity,knightCapacity,...ranks].join();
            if (snapshot === last) return;
            last = snapshot;
            const [sheet, cell] = postArt[kind];
            const name = [t("Wachhütte","Guard hut"),t("Wachturm","Watchtower"),t("Burg","Fortress")][kind];
            panel.querySelector("h2").textContent = name;
            panel.querySelector(".post-detail > div").replaceChildren(sprite(sheets,sheet,cell));
            const trainees = ranks.splice(ranks.length - away);
            panel.querySelector("#roster-title").replaceChildren(
                label("Besatzung","Garrison","Guarnigione","Garnison","Guarnición","Bezetting") + " · ",
                guardOccupancy(ranks.length,knightCapacity));
            panel.querySelector(".roster").replaceChildren(...ranks.map(rank => knightPortrait(sheets,t,rank)),
                ...trainees.map(rank => trainingPortrait(sheets,t,rank)));
            const bars = panel.querySelector(".post-gold");
            bars.setAttribute("aria-label", t("Gold","Gold") + " " + gold);
            while (bars.childElementCount > gold) bars.lastElementChild.remove();
            while (bars.childElementCount < gold) bars.append(goldBar(sheets));
            drinks.hidden = !beer;
            const mugs = drinks.firstElementChild;
            while (mugs.childElementCount > beer) mugs.lastElementChild.remove();
            while (mugs.childElementCount < beer) mugs.append(goodIcon(sheets,26));
            // Gold and beer share one shelf. Gold can arrive while a beer
            // is still in use, so keep every real item visible even then.
            const shelf = panel.querySelector(".post-supply");
            const empty = panel.querySelector(".post-free");
            const used = Math.min(capacity, gold + beer);
            shelf.hidden = !(capacity || gold || beer);
            shelf.style.setProperty("--places", Math.max(1, capacity, gold, beer));
            shelf.setAttribute("aria-label", occupiedLabel() + " " + used + " / " + capacity);
            while (empty.childElementCount > capacity - used) empty.lastElementChild.remove();
            while (empty.childElementCount < capacity - used) {
                const slot = document.createElement("span");
                slot.className = "stock-missing";
                slot.append(goldBar(sheets),goodIcon(sheets,26));
                empty.append(slot);
            }
            panel.querySelector("footer button").hidden = !patrol;
            panel.querySelector("footer").hidden = !patrol;
        }
        refreshPost();
        refreshTimer = setInterval(refreshPost, 500);
        return;
    }
    let panel = host.querySelector("[data-hub=knights]");
    if (!panel) {
        panel = document.createElement("section");
        panel.className = "game-menu knights";
        panel.dataset.hub = "knights";
        panel.setAttribute("role", "dialog");
        panel.setAttribute("aria-labelledby", "knights-title");
        host.append(panel);
    }
    const morale = label("Moral","Morale","Morale","Moral","Moral","Moreel");
    const gold = label("Gold in Wachhütten, Türmen und Burgen stärkt die Ritter.","Gold in guard huts, towers and fortresses boosts morale.","L’oro nei presidi, nelle torri e nelle fortezze migliora il morale.","L’or dans les postes de garde, tours et forteresses renforce le moral.","El oro en puestos, torres y fortalezas aumenta la moral.","Goud in wachthuizen, torens en forten verbetert het moreel.");
    const rotation = label(
        "Schwächere Ritter kehren heim, stärkere rücken nach.",
        "Weaker knights go home, stronger ones take over.",
        "I più deboli rientrano, i più forti li sostituiscono.",
        "Les plus faibles rentrent, les plus forts les remplacent.",
        "Los más débiles vuelven y los más fuertes los relevan.",
        "Zwakkere ridders gaan terug, sterkere nemen het over.");
    const attack = label("Angriff","Attack","Attacco","Attaque","Ataque","Aanval");
    const beer = label("Bier in Wachhütten, Türmen und Burgen stärkt die Ritter.","Beer in guard huts, towers and fortresses boosts morale.","La birra nei presidi, nelle torri e nelle fortezze migliora il morale.","La bière dans les postes de garde, tours et forteresses renforce le moral.","La cerveza en puestos, torres y fortalezas aumenta la moral.","Bier in wachthuizen, torens en forten verbetert het moreel.");
    const room = occupiedLabel();
    const swap = label("Ritter austauschen","Swap knights","Scambia i cavalieri","Échanger les chevaliers","Intercambiar caballeros","Ridders wisselen");
    const swapArchers = label("Alle Schützen ablösen","Relieve all archers","Dai il cambio a tutti gli arcieri","Relever tous les archers","Relevar a todos los arqueros","Alle boogschutters aflossen");
    const bowRotation = label(
        "Die Reserve der Hauptburg löst die Schützen an allen Posten ab. Heimkehrer behalten ihren Rang.",
        "Castle reserves relieve the archers at every post. Returning archers keep their rank.",
        "Le riserve del castello danno il cambio agli arcieri in ogni presidio. Chi rientra conserva il grado.",
        "Les réservistes du château relèvent les archers de tous les postes. Les archers de retour gardent leur grade.",
        "La reserva del castillo releva a los arqueros de todos los puestos. Quienes vuelven conservan su rango.",
        "De kasteelreserve lost de boogschutters op alle posten af. Wie terugkeert behoudt zijn rang.");
    const pace = label("Automatisch rekrutieren","Recruit automatically","Recluta automaticamente","Recruter automatiquement","Reclutar automáticamente","Automatisch rekruteren");
    const reserve = archerReserveTitle();
    const training = label("Bogenschütze in Ausbildung","Archer in training","Arciere in addestramento","Archer en formation","Arquero en formación","Boogschutter in opleiding");
    const paces = [label("Aus","Off","No","Non","No","Uit"),
        label("Wenig","A little","Poco","Un peu","Poco","Weinig"),
        label("Viel","A lot","Molto","Beaucoup","Mucho","Veel")];
    let page = "recruit";
    const pages = [
        ["recruit",label("Rekrutierung","Recruitment","Reclutamento","Recrutement","Reclutamiento","Rekrutering")],
        ["guard",label("Bewachung","Guards","Guardia","Garde","Guardia","Bewaking")],
        ["troops",label("Truppen","Troops","Truppe","Troupes","Tropas","Troepen")]];
    panel.innerHTML = `
        <header><h2 id="knights-title">${t("Militär","Military")}</h2>
          <button class="hub-close" data-action="CloseBox" aria-label="${t("Schliessen","Close")}">×</button></header>
        <nav class="menu-tabs">${pages.map(([key,name]) => `<button data-page="${key}">${name}</button>`).join("")}</nav>
        <section data-sheet="guard">
          <div class="garrison"></div>
          <h3 class="swap-heading"><span id="swap-title">${swap}</span>
            <button type="button" class="info-mark" aria-describedby="swap-help">i</button></h3>
          <span id="swap-help" hidden>${rotation}</span>
          <div class="swap-isles" role="group" aria-labelledby="swap-title" hidden></div>
          <div class="knight-swap" role="group" aria-labelledby="swap-title"></div>
          <div class="archer-swap" hidden>
            <button type="button" class="watch-swap" aria-describedby="archer-swap-help"><span>${swapArchers}</span></button>
            <button type="button" class="info-mark" aria-describedby="archer-swap-help">i</button>
            <span id="archer-swap-help" hidden>${bowRotation}</span>
          </div>
        </section>
        <section data-sheet="troops">
          <div class="army-ranks" role="group" aria-label="${t("Ritter","Knights")}"></div>
          <div class="army-stats">
            <div class="army-size"><span>${t("Ritter","Knights")}<b></b></span></div>
            <div class="army-morale"><span>${morale}</span></div>
            <div class="army-gold" data-tip="${gold}"><span>${t("Gold","Gold")}<b></b></span></div>
            <div class="army-gold army-beer" data-tip="${beer}"><span>${t("Bier","Beer")}<b></b></span></div>
            <div class="army-room" role="group" aria-label="${room}">
              <i aria-hidden="true"><i></i><i></i></i><b></b></div>
          </div>
          <table class="army-compare" hidden>
            <thead><tr><th scope="col"><span class="sr-only">${label("Reich","Realm","Regno","Royaume","Reino","Rijk")}</span></th>
              <th scope="col">${label("Truppenstärke","Troop strength","Forza delle truppe","Force des troupes","Fuerza de las tropas","Troepensterkte")}</th>
              <th scope="col">${morale}</th></tr></thead><tbody></tbody>
          </table>
          <h3>${attack}</h3>
          <div class="army-orders" role="group" aria-label="${attack}">
            <button data-action="SetCombatModeStrong">${label("Stärkste zuerst","Strongest first","Prima i più forti","Plus forts en premier","Más fuertes primero","Sterksten eerst")}</button>
            <button data-action="SetCombatModeMiddle">${label("Mittlere zuerst","Mid ranks first","Prima i gradi medi","Rangs moyens d’abord","Rangos medios primero","Middenrangen eerst")}</button>
            <button data-action="SetCombatModeWeak">${label("Schwächste zuerst","Weakest first","Prima i più deboli","Plus faibles en premier","Más débiles primero","Zwaksten eerst")}</button>
          </div>
        </section>
        <section data-sheet="recruit">
         <div class="knight-recruitment">
          <div class="recruit-kit">
            <div class="kit-sword"><b></b></div><span aria-hidden="true">+</span>
            <div class="kit-shield"><b></b></div><span class="arrow" aria-hidden="true">→</span>
            <div class="kit-knight"><b></b></div>
          </div>
          <div class="army-orders recruit-now">
            <button data-recruit="3">${label("Rekrutieren","Recruit","Recluta","Recruter","Reclutar","Rekruteren")}</button>
            <button data-recruit="4">${label("Alle rekrutieren","Recruit all","Recluta tutti","Recruter tous","Reclutar a todos","Alles rekruteren")}</button>
          </div>
          <div class="post-settings"><label><strong>${pace}</strong>
            <input class="recruit-pace" type="range" min="0" max="2" step="1" aria-label="${pace}">
            <span class="recruit-steps" aria-hidden="true">${paces.map(name => `<span>${name}</span>`).join("")}</span></label></div>
         </div>
         <div class="bow-recruitment" hidden>
          <div class="recruit-kit">
            <div class="kit-bow"><b></b></div><span aria-hidden="true">+</span>
            <div class="kit-arrows"><b></b></div><span class="arrow" aria-hidden="true">→</span>
            <div class="kit-archer"><b></b><i hidden role="img" aria-label="${training}" data-tip="${training}"></i></div>
          </div>
          <div class="post-settings"><label>
            <span class="post-heading"><strong>${reserve}</strong><output for="bow-reserve" dir="ltr"></output></span>
            <input id="bow-reserve" type="range" min="0" step="1" aria-label="${reserve}">
          </label></div>
         </div>
        </section>`;
    const get = query => panel.querySelector(query);
    const info = get(".swap-heading .info-mark");
    info.setAttribute("aria-label", label("Hilfe","Help","Aiuto","Aide","Ayuda","Hulp"));
    info.dataset.tip = rotation;
    const bowSwap = get(".archer-swap"), bowOrder = bowSwap.querySelector(".watch-swap");
    const bowInfo = bowSwap.querySelector(".info-mark");
    bowInfo.setAttribute("aria-label",info.getAttribute("aria-label"));
    bowInfo.dataset.tip = bowRotation;
    const moraleDial = brassGauge(true);
    get(".army-morale").append(moraleDial);
    const art = (selector, sheet, cell) => get(selector).prepend(sprite(sheets,sheet,cell));
    art(".army-size", 15, 22);
    art(".army-gold", 9, 14);
    get(".army-beer").prepend(goodIcon(sheets,26));
    prepareGarrison(get(".garrison"), t, invoke, sheets);
    art("[data-action=SetCombatModeStrong]", 14, 24);
    art("[data-action=SetCombatModeMiddle]", 15, 22);
    art("[data-action=SetCombatModeWeak]", 15, 20);
    get(".kit-sword").prepend(goodIcon(sheets,24));
    get(".kit-shield").prepend(goodIcon(sheets,25));
    get(".kit-knight").prepend(knightImage(sheets,1));
    const order = (index, value) => invoke("SetDistributionValue","knights",index,value);
    const bowGroup = get(".bow-recruitment"), bowSlider = get("#bow-reserve");
    const goal = bowGroup.querySelector("output");
    fingerSlider(bowSlider);
    function showGoal() {
        goal.value = bowSlider.value + " / " + bowSlider.max;
        bowSlider.setAttribute("aria-valuetext",goal.value);
    }
    bowSlider.oninput = () => {
        if (!order(bowReserve,bowSlider.valueAsNumber)) {
            last = undefined;
            refresh();
        } else showGoal();
    };
    function showArchers(values) {
        // The team colour is still needed for guard relief after the last workshop is lost.
        bowGroup.hidden = !values[26];
        if (bowGroup.hidden) return;
        const [target,limit,ready,training,bows,bundles,r,g,b] = values.slice(17);
        if (!get(".kit-archer canvas")) {
            art(".kit-bow",24,1);
            art(".kit-arrows",24,2);
            get(".kit-archer").prepend(archerPortrait(`rgb(${r},${g},${b})`));
            get(".kit-bow").dataset.tip = t("Bogen","Bow");
            get(".kit-arrows").dataset.tip = t("Pfeilbündel","Arrow bundle");
            get(".kit-archer").dataset.tip = reserve;
        }
        get(".kit-bow b").textContent = bows;
        get(".kit-arrows b").textContent = bundles;
        get(".kit-archer b").textContent = ready;
        get(".kit-archer i").hidden = !training;
        bowSlider.disabled = !limit;
        bowSlider.max = limit;
        if (bowSlider.valueAsNumber !== target) bowSlider.value = target;
        showGoal();
    }
    function swapPair(left, right) {
        const pair = document.createElement("span");
        const arrows = document.createElement("i");
        arrows.textContent = "⇄";
        pair.setAttribute("aria-hidden","true");
        pair.append(left,arrows,right);
        return pair;
    }
    // Every island with a store exchanges its own knights. The picture is the house they come from.
    let isle = -1, isles = "";
    function showIsles() {
        const data = invoke("DistributionValues","swap-isles") ?? [], row = get(".swap-isles");
        const stores = [];
        for (let i = 0; i < data.length; i += 4) stores.push(data.slice(i,i+4));
        row.hidden = !stores.length || get(".swap-heading").hidden;
        if (!stores.length) { isle = -1; isles = ""; return undefined; }
        // The island on the screen comes first, otherwise the one of the castle.
        if (!stores.some(s => s[0] === isle)) isle = (stores.find(s => s[3]) ?? stores[0])[0];
        const key = stores.map(s => s[0] + "/" + s[1]) + "|" + isle;
        if (key !== isles) {
            isles = key;
            const focused = row.contains(document.activeElement);
            row.replaceChildren(...stores.map(([place,type],i) => {
                const b = document.createElement("button"), info = buildingInfo(type), number = document.createElement("b");
                b.type = "button";
                number.textContent = i + 1;
                b.append(sprite(sheets,info[0],info[1]),number);
                b.setAttribute("aria-pressed",String(place === isle));
                b.setAttribute("aria-label",swap + " · " + (i + 1));
                b.onclick = () => { isle = place; invoke("SetDistributionValue","swap-isles",3,place); last = undefined; refresh(); };
                return b;
            }));
            if (focused) row.querySelector("[aria-pressed=true]").focus({preventScroll:true});
        }
        return stores.find(s => s[0] === isle)[2];
    }
    // One button per zone for knights, one for archers at all posts.
    const swaps = garrisonZones.map((zone,i) => {
        const button = document.createElement("button"), name = document.createElement("span");
        button.className = "watch-swap";
        name.textContent = t(...zone);
        button.style.setProperty("--flag",zoneColors[i]);
        button.setAttribute("aria-label",swap + " · " + name.textContent);
        button.append(swapPair(knightImage(sheets,1),knightImage(sheets,5)),name);
        button.dataset.zone = i;
        button.onclick = () => {
            if (isle < 0 ? !order(swapping,i) : !invoke("SetDistributionValue","swap-isles",i,isle)) return;
            drum?.(true);
            last = undefined;
            refresh();
        };
        return button;
    });
    get(".knight-swap").append(...swaps.toReversed());
    bowOrder.onclick = () => { if (order(swapping,3)) drum?.(true); };
    const ranks = [1,2,3,4,5].map(rank => {
        const tile = document.createElement("div"), count = document.createElement("b");
        tile.append(knightPortrait(sheets,t,rank),count);
        get(".army-ranks").append(tile);
        return count;
    });
    const tabs = [...panel.querySelectorAll("[data-page]")];
    function turn(key) {
        page = key;
        for (const tab of tabs) tab.setAttribute("aria-pressed", String(tab.dataset.page === key));
        for (const sheet of panel.querySelectorAll("[data-sheet]")) {
            sheet.toggleAttribute("inert", sheet.dataset.sheet !== key);
            if (sheet.dataset.sheet === key) sheet.scrollTop = 0;
        }
    }
    for (const tab of tabs) tab.onclick = () => turn(tab.dataset.page);
    turn(page);
    // A shared game confirms an order about a second later. Until then the
    // thumb stays where the player put it.
    const slider = get(".recruit-pace");
    let chosen, chosenUntil = 0;
    fingerSlider(slider);
    slider.oninput = () => {
        chosen = slider.valueAsNumber;
        chosenUntil = performance.now() + 5000;
        order(recruiting,chosen);
        showPace(chosen);
    };
    function showPace(level) {
        if (slider.valueAsNumber !== level) slider.value = level;
        slider.setAttribute("aria-valuetext",paces[level]);
        [...get(".recruit-steps").children].forEach((step,i) => step.classList.toggle("on",i === level));
    }
    for (const button of panel.querySelectorAll("[data-recruit]"))
        button.onclick = () => order(recruiting,Number(button.dataset.recruit));
    const troops = get('[data-sheet="troops"]');
    function inspect(slot, source) {
        const profiles = readProfiles(invoke);
        const rival = profiles?.rivals.find(r => r.slot === slot);
        if (!rival) return;
        const scrollTop = troops.scrollTop;
        const detail = document.createElement("section");
        detail.className = "realm-profile";
        renderRival(detail,sheets,rival,profiles.victory);
        const back = backButton(() => {
            detail.remove();
            back.remove();
            troops.inert = false;
            get(".menu-tabs").hidden = false;
            troops.scrollTop = scrollTop;
            source.focus({preventScroll:true});
        });
        troops.inert = true;
        get(".menu-tabs").hidden = true;
        get("header").prepend(back);
        panel.append(detail);
        back.focus({preventScroll:true});
    }
    let last, compared, round = 0;
    function compare() {
        if (get(".menu-tabs").hidden) return;
        const data = invoke("RealmReportValues");
        const realms = data ? armies(data) : [];
        const next = JSON.stringify(realms);
        if (next === compared) return;
        compared = next;
        const table = get(".army-compare");
        table.hidden = realms.length < 2;
        const focused = table.contains(document.activeElement) && document.activeElement.dataset.realm;
        drawArmies(table,sheets,realms,morale,inspect);
        if (focused) table.querySelector('[data-realm="'+focused+'"]')?.focus({preventScroll:true});
    }
    function refresh() {
        if (round++ % 4 === 0) compare();
        const values = invoke("DistributionValues", menu);
        if (!values.length) return;
        const level = values[11];
        if (level === chosen || performance.now() > chosenUntil) {
            chosen = undefined;
            if (level >= 0) showPace(level);
        }
        const busy = showIsles(), state = values.join() + "/" + busy;
        if (state === last) return;
        last = state;
        const [knights, attackOrder, swapped, spirit, bars, mugs, filled, places, swords, shields, sets, , ...counts] = values;
        get(".army-size b").textContent = knights;
        showMorale(moraleDial, morale, spirit);
        get(".army-gold b").textContent = bars;
        get(".army-beer b").textContent = mugs;
        get(".army-room b").textContent = filled + " / " + places;
        const [coins, casks] = get(".army-room > i").children;
        coins.style.width = (places ? 100 * Math.max(0,filled-mugs) / places : 0) + "%";
        casks.style.width = (places ? 100 * Math.min(mugs,filled) / places : 0) + "%";
        ranks.forEach((count,i) => {
            count.textContent = counts[i] ?? 0;
            count.parentNode.classList.toggle("none",!counts[i]);
        });
        get(".kit-sword b").textContent = swords;
        get(".kit-shield b").textContent = shields;
        get(".kit-knight b").textContent = counts[0] ?? 0;
        for (const button of panel.querySelectorAll("[data-recruit]")) button.disabled = !sets;
        // Early missions and matches from before this rule do without them.
        showArchers(values);
        const knightGroup = get(".knight-recruitment");
        knightGroup.hidden = level < 0;
        const recruitTab = get("[data-page=recruit]");
        recruitTab.hidden = knightGroup.hidden && bowGroup.hidden;
        if (recruitTab.hidden && page === "recruit") turn("guard");
        for (const part of [get(".swap-heading"),get(".knight-swap")]) part.hidden = swapped < 0;
        get(".swap-isles").hidden = swapped < 0 || busy === undefined;
        swaps.forEach((button,i) => {
            button.disabled = swapped > 0 && busy === undefined ? !!(swapped & 1 << i) : !!(busy & 1 << i);
            button.classList.toggle("busy",button.disabled);
        });
        bowSwap.hidden = swapped < 0 || !(swapped & 8);
        if (!bowSwap.hidden) {
            if (!bowOrder.querySelector("canvas")) {
                const team = "rgb(" + values.slice(23,26).join(",") + ")";
                bowOrder.prepend(swapPair(archerPortrait(team),archerPortrait(team,2)));
            }
            bowOrder.disabled = !!(swapped & (16 | 32));
            bowOrder.classList.toggle("busy",!!(swapped & 16));
        }
        // Rooms through rule 41 have only the two original orders.
        const middle = get("[data-action=SetCombatModeMiddle]");
        middle.hidden = attackOrder >= 4;
        middle.parentElement.classList.toggle("three-orders", !middle.hidden);
        middle.setAttribute("aria-pressed", attackOrder === 2);
        get("[data-action=SetCombatModeStrong]").setAttribute("aria-pressed", (attackOrder & 3) === 1);
        get("[data-action=SetCombatModeWeak]").setAttribute("aria-pressed", (attackOrder & 3) === 0);
    }
    panel.onclick = () => queueMicrotask(refresh);
    panel.scrollTop = 0;
    refresh();
    refreshTimer = setInterval(refresh, 750);
}
