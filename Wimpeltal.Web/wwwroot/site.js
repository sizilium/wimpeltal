import { localText } from "./locales.js";
import { archerPortrait } from "./archery.js";
import { siegeName, depotName, depotPicture } from "./siege-ui.js";
import { prepareArchers } from "./bow-post.js";
import { describeKnight, goodIcon, guardOccupancy, sprite, trainingPortrait } from "./construction.js";
import { mineSign } from "./landscape.js";
import { goods } from "./distribution.js";
import { fingerSlider } from "./touch-slider.js";

let timer;

function node(tag, text, style) {
    const el = document.createElement(tag);
    if (text !== undefined) el.textContent = text;
    if (style) el.className = style;
    return el;
}
function button(name, action) {
    const b = node("button",name);
    b.dataset.action = action;
    b.title = name;
    return b;
}
function local(...names) {
    return localText(...names);
}

export function showDeposits(content, sheets, t, data) {
    // Reuse the eight icon canvases while comparing sites on small tablets.
    let title = content.firstElementChild;
    if (!title || content.dataset.size !== String(sheets.iconSize)) {
        title = node("strong");
        content.replaceChildren(title);
        content.dataset.size = String(sheets.iconSize);
    }
    title.textContent = local("Bodenschätze (geschätzt)","Estimated deposits","Giacimenti stimati","Gisements estimés","Yacimientos estimados","Geschatte delfstoffen");
    const grades = [
        local("Keine","None","Nessuno","Aucun","Ninguno","Geen"),
        local("Spuren","Traces","Tracce","Traces","Rastros","Sporen"),
        local("Wenig","Low","Poco","Peu","Poco","Weinig"),
        local("Mittel","Medium","Medio","Moyen","Medio","Gemiddeld"),
        local("Viel","High","Molto","Abondant","Mucho","Veel"),
        local("Sehr viel","Very high","Moltissimo","Très abondant","Muchísimo","Zeer veel")
    ];
    [[13,"GoldMine"],[10,"IronMine"],[12,"CoalMine"],[9,"StoneMine"]].forEach(([good,mine],i) => {
        let row = content.children[i+1];
        if (!row) {
            row = node("div",undefined,"site-ore");
            const track = node("div");
            track.setAttribute("aria-hidden","true");
            track.append(node("div"));
            const pair = node("b");
            const sign = mineSign(mine);
            sign.className = "mine-sign";
            sign.setAttribute("aria-hidden","true");
            pair.append(sprite(sheets,9,good),sign);
            row.append(pair,node("strong"),node("small"),track,node("span"));
            content.append(row);
        }
        const name = t(...goods[good]);
        row.querySelector("strong").textContent = name;
        row.querySelector("small").textContent = i === 0 ? local("Gold","Gold","Oro","Or","Oro","Goud") :
            i === 1 ? local("Eisen","Iron","Ferro","Fer","Hierro","IJzer") : name;
        row.querySelector(":scope > div > div").style.width = (100 * data[i] / 9) + "%";
        row.querySelector("span").textContent = grades[Math.ceil(data[i]/2)];
    });
}

export function prepareSite(menu, host, sheets, t, invoke) {
    clearInterval(timer);
    if (menu === "local-stocks") {
        prepareGuard(host.querySelector(".stocks"), sheets, t, invoke);
        return;
    }
    if (!["attack","directions","flag"].includes(menu)) return;
    const panel = host.querySelector("[data-hub="+menu+"]") ?? node("section");
    panel.dataset.hub = menu;
    panel.className = "game-menu site-menu";
    panel.setAttribute("role","dialog");
    panel.setAttribute("aria-labelledby","site-title-"+menu);
    if (!panel.isConnected) host.append(panel);
    const read = () => invoke("DistributionValues",menu);
    const header = node("header");
    const title = node("h2");
    title.id = "site-title-"+menu;
    const close = button("×","CloseBox");
    close.className = "hub-close";
    close.title = t("Schliessen","Close");
    close.setAttribute("aria-label",close.title);
    header.append(title,close);
    const content = node("div",undefined,"site-content"), footer = node("footer");
    panel.replaceChildren(header,content,footer);
    panel.scrollTop = 0;
    const data = read();
    if (!data.length) return;

    if (menu === "attack") {
        title.textContent = local("Angriff planen","Plan attack","Pianifica attacco","Planifier une attaque","Planear ataque","Aanval plannen");
        const [kind,selected,limit,editable,r,g,b] = data;
        const siege = kind === 4;
        const [sheet,cell,name] = siege ? [0,0,siegeName()] : [[18,0,t("Wachhütte","Guard hut")],[0,2,t("Wachturm","Watchtower")],
            [0,1,t("Burg","Fortress")],[16,0,t("Hauptburg","Castle")],,[26,0,t("Hafen","Harbour")]][kind];
        const plan = node("div",undefined,"site-plan"), controls = node("div");
        plan.append(siege ? node("span",undefined,"siege-art") : sprite(sheets,sheet,cell,-1),controls);
        const slider = node("input"), output = node("output");
        const label = node("label",local("Ritter entsenden","Knights to send","Cavalieri da inviare","Chevaliers à envoyer","Caballeros a enviar","Ridders sturen"));
        slider.type = "range";
        slider.id = label.htmlFor = "attack-count";
        output.setAttribute("for",slider.id);
        slider.min = limit ? 1 : 0;
        slider.max = limit;
        slider.value = selected;
        slider.disabled = !editable || !limit;
        fingerSlider(slider);
        const support = node("div",undefined,"attack-support");
        support.append(node("strong",local("Unterstützung","Support","Supporto","Soutien","Apoyo","Steun")));
        const archer = local("Bogenschütze","Archer","Arciere","Archer","Arquero","Boogschutter");
        const volleys = local("Salven","Volleys","Raffiche","Salves","Andanadas","Salvo’s");
        let lastSupport;
        const show = () => {
            output.value = slider.value + " / " + limit;
            const snapshot = read();
            if (!snapshot.length) {
                clearInterval(timer);
                return;
            }
            if (siege) {
                const [,count,max] = snapshot;
                slider.min = max ? 1 : 0;
                slider.max = max;
                slider.value = count;
                slider.disabled = !max;
                output.value = count + " / " + max;
                start.disabled = !max;
                controls.querySelector("p").hidden = !!max;
            }
            const key = snapshot.slice(7).join();
            if (lastSupport === key) return;
            lastSupport = key;
            // Earlier games send just rank and volleys. Only the new list identifies each archer.
            const selectable = snapshot[7] === -1;
            const focus = document.activeElement?.dataset?.archer;
            let next = 1;
            for (let i = selectable ? 8 : 7; i < snapshot.length; i += selectable ? 4 : 2) {
                const rank = snapshot[i], ammo = snapshot[i+1], id = selectable ? snapshot[i+2] : 0;
                const label = archer + " " + (rank+1) + "/3";
                // Keep the same buttons and keyboard focus when the selection or quivers change.
                let pair = support.children[next++];
                if (!pair || Number(pair.dataset.archer ?? 0) !== id || +pair.dataset.rank !== rank) {
                    const portrait = archerPortrait(`rgb(${r},${g},${b})`,rank);
                    portrait.setAttribute("role","img");
                    portrait.setAttribute("aria-label",label);
                    const entry = node(selectable ? "button" : "span");
                    entry.dataset.rank = rank;
                    const caption = node("span");
                    caption.title = volleys;
                    entry.append(portrait,caption);
                    if (selectable) {
                        entry.type = "button";
                        entry.dataset.archer = id;
                        entry.disabled = slider.disabled;
                        entry.onclick = () => {
                            invoke("SetDistributionValue",menu,id,entry.getAttribute("aria-pressed") === "true" ? 0 : 1);
                            show();
                        };
                    }
                    if (pair) pair.replaceWith(entry);
                    else support.append(entry);
                    pair = entry;
                }
                pair.lastElementChild.textContent = "➶ " + ammo + "/6";
                if (selectable) {
                    pair.setAttribute("aria-pressed", !!snapshot[i+3]);
                    pair.setAttribute("aria-label", label + " · " + volleys + " " + ammo + "/6");
                }
            }
            while (support.children.length > next) support.lastElementChild.remove();
            support.hidden = next === 1;
            if (focus && !support.contains(document.activeElement))
                (support.querySelector('[data-archer="'+focus+'"]') ?? slider).focus({preventScroll:true});
        };
        slider.oninput = () => {
            if (!invoke("SetDistributionValue",menu,0,slider.valueAsNumber)) slider.value = read()[1] ?? 0;
            show();
        };
        controls.append(node("h3",name),label,output,slider);
        if (siege || !limit) controls.append(node("p",local("Keine Ritter verfügbar","No knights available","Nessun cavaliere disponibile","Aucun chevalier disponible","No hay caballeros disponibles","Geen ridders beschikbaar")));
        content.append(plan,support);
        timer = setInterval(show, 500);
        const start = button(local("Angreifen","Attack","Attacca","Attaquer","Atacar","Aanvallen"),"StartAttack");
        start.disabled = slider.disabled;
        show();
        footer.append(start,button(t("Abbrechen","Cancel"),"CloseBox"));
        return;
    }

    if (menu === "flag") {
        title.textContent = local("Wartende Waren","Waiting goods","Merci in attesa","Marchandises en attente","Mercancías en espera","Wachtende goederen");
        const cargo = node("div",undefined,"site-goods");
        const merge = button(t("Nachbarweg verbinden","Connect nearby road"),"MergePaths");
        content.append(cargo);
        const depot = button(depotName(),"StoneFlag");
        depot.className = "flag-depot";
        depot.prepend(depotPicture());
        footer.append(merge,depot);
        let last;
        function update(values) {
            if (!values.length || last === values.join()) return;
            last = values.join();
            merge.hidden = !values[1];
            depot.hidden = !values[2];
            footer.hidden = !values[0] || !values[1] && !values[2];
            cargo.replaceChildren();
            const totals = new Map();
            for (const good of values.slice(3)) totals.set(good,1+(totals.get(good) ?? 0));
            if (!totals.size) cargo.append(node("span",local("Keine","None","Nessuna","Aucune","Ninguna","Geen")));
            for (const [good,count] of totals) {
                const item = node("span");
                const freight = good === 28 || good === 29;
                const name = good === 28 ? t("Bogen","Bow") : good === 29 ? t("Pfeilbündel","Arrow bundle") : t(...goods[good]);
                item.append(freight ? sprite(sheets,24,good-27) : goodIcon(sheets,good),node("strong",count),node("span",name));
                cargo.append(item);
            }
        }
        update(data);
        timer = setInterval(() => update(read()),750);
        return;
    }

    title.textContent = local("Lagerregeln","Warehouse rules","Regole del magazzino","Règles de stockage","Reglas del almacén","Magazijnregels");
    const modes = [
        local("Aufnehmen","Accept","Accetta","Accepter","Aceptar","Ontvangen"),
        local("Sperren","Stop","Blocca","Bloquer","Bloquear","Stoppen"),
        local("Aussenden","Send out","Invia","Expédier","Enviar","Versturen")
    ];
    const rows = [local("Waren","Goods","Merci","Marchandises","Mercancías","Goederen"),t("Siedler","Settlers")].map((name,index) => {
        const group = node("fieldset");
        group.append(node("legend",name));
        const choices = node("div");
        const buttons = modes.map((caption,i) => {
            const action = (index === 0 ? "ResourceMode" : "SerfMode") + ["In","Stop","Out"][i];
            const b = node("button",caption);
            b.title = name + " · " + caption;
            b.onclick = () => { invoke("ChooseGameMenu",action); update(read()); };
            choices.append(b);
            return b;
        });
        group.append(choices);
        content.append(group);
        return buttons;
    });
    footer.hidden = true;
    let last;
    function update(values) {
        if (!values.length || last === values.join()) return;
        last = values.join();
        rows.forEach((row,i) => row.forEach((b,j) => {
            b.disabled = !values[2];
            b.setAttribute("aria-pressed",values[i] === [0,1,3][j]);
        }));
    }
    update(data);
    timer = setInterval(() => update(read()),750);
}

function prepareGuard(panel, sheets, t, invoke) {
    const read = () => invoke("DistributionValues", "local-stocks");
    const data = read();
    if (!data.length) return; // Warehouse
    const guard = node("section", undefined, "castle-guard");
    const title = local("Burgwache","Castle guard","Guardia del castello","Garde du château","Guardia del castillo","Kasteelwacht");
    const heading = node("div"), present = node("small", undefined, "guard-present");
    heading.append(node("strong", title), present);
    const stepper = node("div", undefined, "guard-stepper");
    stepper.setAttribute("role", "group");
    stepper.setAttribute("aria-label",title);
    const minus = button("−","DecreaseCastleKnights"), plus = button("+","IncreaseCastleKnights");
    minus.setAttribute("aria-label",minus.title = t("Weniger Ritter","Fewer knights"));
    plus.setAttribute("aria-label",plus.title = t("Mehr Ritter","More knights"));
    const target = node("output", undefined, "guard-target");
    stepper.append(node("span",local("Ziel","Target","Obiettivo","Objectif","Objetivo","Doel")),minus,target,plus);
    const list = node("div", undefined, "guard-ranks");
    guard.append(heading,stepper,list);
    const groups = panel.querySelector(".stock-groups");
    const watches = node("div", undefined, "castle-watches");
    groups.before(watches);
    const refreshArchers = prepareArchers(groups, sheets, t, invoke);
    watches.append(guard, panel.querySelector(".bow-post"));
    let last;
    function update(values) {
        refreshArchers();
        if (!values.length || values.join() === last) return;
        last = values.join();
        const [wanted,editable,away,capacity,...ranks] = values;
        const trainees = ranks.splice(5,away);
        present.replaceChildren(guardOccupancy(ranks.reduce((sum,n)=>sum+n,0),capacity));
        target.value = wanted;
        minus.disabled = !editable || wanted <= 0;
        plus.disabled = !editable || wanted >= capacity;
        list.replaceChildren();
        ranks.forEach((n,i) => {
            if (!n) return;
            const item = node("span");
            describeKnight(item,t,i);
            item.append(sprite(sheets,15,20+i),node("strong",n));
            list.append(item);
        });
        for (const rank of trainees) list.append(trainingPortrait(sheets,t,rank));
    }
    stepper.onclick = () => queueMicrotask(() => update(read()));
    update(data);
    timer = setInterval(() => update(read()),750);
}
