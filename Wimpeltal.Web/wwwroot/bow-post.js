import { localText } from "./locales.js";
import { bowItem, bowStock } from "./bow-goods.js";
import { goods } from "./distribution.js";
import { constructionPriority, guardOccupancy, sprite, stockRow } from "./construction.js";
import { archerPortrait } from "./archery.js";

// Shared by the castle stores and the three smaller military posts.
export function prepareArchers(before, sheets, t, invoke) {
    const labels = {
        rebuilding: localText("Wartet auf Wiederaufbau","Waiting for the tower to be rebuilt","In attesa della ricostruzione","En attente de reconstruction",
            "Espera la reconstrucción","Wacht op herbouw"),
        arrows: localText("Wartet auf Pfeile","Waiting for arrows","In attesa di frecce","En attente de flèches","Esperando flechas","Wacht op pijlen"),
        fire: localText("Der Schützenturm brennt. Nach dem Brand kannst du ihn wieder aufbauen.","Archer tower on fire. Rebuild when the fire is out.",
            "La torre degli arcieri brucia. Ricostruiscila dopo l’incendio.","La tour d’archers brûle. Reconstruisez-la après l’incendie.",
            "La torre de arqueros arde. Reconstrúyela después del incendio.","De boogschutterstoren staat in brand. Bouw hem na de brand opnieuw op."),
        build: localText("Schützenturm anbauen","Add archer tower","Aggiungi torre degli arcieri","Ajouter une tour d’archers","Añadir torre de arqueros","Boogschutterstoren aanbouwen"),
        tower: localText("Schützenturm","Archer tower","Torre degli arcieri","Tour d’archers","Torre de arqueros","Boogschutterstoren"),
        recall: localText("Zurückrufen","Recall archers","Richiama arcieri","Rappeler les archers","Retirar arqueros","Schutters terugroepen"),
        archers: localText("Bogenschützen","Archers","Arcieri","Archers","Arqueros","Boogschutters"),
        archer: localText("Bogenschütze","Archer","Arciere","Archer","Arquero","Boogschutter"),
        ammo: localText("Salven","Volleys","Raffiche","Salves","Andanadas","Salvo’s"),
        reload: localText("Nachladen","Reloading","Ricarica","Rechargement","Recargando","Herladen"),
        departing: localText("Vor dem Ausrücken","Awaiting departure","In attesa di partire","En attente du départ","En espera de salir","Wacht op vertrek"),
        hint: localText("Schützen helfen Rittern und Patrouillen. Ritter schützen sie im Feld. Nachladen im Turm.","Archers support nearby knights and patrols. Knights protect them in the field. Reload at the tower.","Gli arcieri aiutano cavalieri e pattuglie vicini. I cavalieri li proteggono sul campo. Ricarica nella torre.","Les archers aident les chevaliers et patrouilles à portée. Les chevaliers les protègent sur le terrain. Recharge à la tour.","Los arqueros ayudan a caballeros y patrullas cercanos. Los caballeros los protegen en el campo. Recarga en la torre.","Schutters helpen ridders en patrouilles binnen bereik. Ridders beschermen hen in het veld. Herladen in de toren."),
    };
    const castle = !!before.closest(".stocks");
    const rosterTitle = castle
        ? localText("Turmwache","Tower guard","Guardia della torre","Garde de la tour","Guardia de la torre","Torenwacht")
        : labels.archers;
    const panel = document.createElement("section");
    panel.className = "bow-post";
    panel.hidden = true;
    panel.innerHTML = `<strong></strong><button type="button" data-bow="0"></button>
        <button type="button" class="bow-info">i</button>
        <div class="bow-roster"></div>
        <div class="bow-reserve"></div>
        <button type="button" data-bow="2"></button>
        <button type="button" data-bow="3"></button>
        <small class="bow-hint"></small><small role="alert" hidden></small>`;
    before.before(panel);
    const heading = panel.querySelector("strong");
    const roster = panel.querySelector(".bow-roster");
    const reserve = panel.querySelector(".bow-reserve");
    const updatePriority = constructionPriority(localText,invoke,"archer-priority",refresh);
    const buttons = [...panel.querySelectorAll("[data-bow]")];
    const [build, recall, cancel] = buttons;
    const error = panel.querySelector("[role=alert]");
    const hint = panel.querySelector(".bow-hint");
    const info = panel.querySelector(".bow-info");
    info.setAttribute("aria-label",localText("Hilfe","Help","Aiuto","Aide","Ayuda","Hulp"));
    info.dataset.tip = labels.hint;
    info.setAttribute("aria-description",labels.hint);
    function caption(button, title, costs) {
        button.append(document.createTextNode(title));
        for (const [id,count] of costs) button.append(bowItem(sheets,t,id,count));
    }
    recall.textContent = labels.recall;
    cancel.textContent = localText("Bau abbrechen","Cancel construction","Annulla costruzione","Annuler la construction","Cancelar construcción","Bouw annuleren");
    let previous, previousUnits, previousStock, previousCosts, post, blockedUntil = 0;
    buttons.forEach(button => {
        const order = Number(button.dataset.bow);
        button.onclick = () => {
            if (button.hidden || button.disabled || performance.now() < blockedUntil) return;
            const ok = invoke("SetDistributionValue","archers",post,order);
            if (ok) blockedUntil = performance.now() + 500;
            error.hidden = ok || order === 0;
            error.textContent = error.hidden ? "" : localText("Aktion fehlgeschlagen. Bitte erneut versuchen.","Action failed. Please try again.",
                "Operazione non riuscita. Riprova.","Échec de l’action. Réessayez.","Error. Inténtalo de nuevo.","Actie mislukt. Probeer opnieuw.");
            refresh();
        };
    });
    function refresh() {
        const data = invoke("DistributionValues","archers");
        panel.hidden = !data.length;
        if (previous === data.join()) return;
        previous = data.join();
        if (!data.length) return;
        const [id,editable,percent,capacity,,r,g,b,bundles,burning,bows,,,planks,stones,...assigned] = data;
        const costs = [planks,stones].join();
        if (costs !== previousCosts) {
            previousCosts = costs;
            build.replaceChildren();
            caption(build, labels.build, [[7,planks],[9,stones]]);
        }
        post = id;
        error.hidden = true;
        const building = percent >= 0 && percent < 100;
        const [needWood,needStone,,,crew,priority] = building ? assigned.splice(0,6) : [];
        updatePriority(reserve,editable && priority >= 0 ? id : -1,priority);
        const unitSize = 5;
        // The roster follows the same rule as the knights. A march order
        // alone (3) leaves the archer at home until the first step.
        const units = [];
        let canRecall = false;
        for (let i=0; i<assigned.length; i+=unitSize) {
            const location = assigned[i+3];
            if (location === 1 || location === 3) canRecall = true;
            if (location === 0 || location === 3) units.push(...assigned.slice(i,i+unitSize));
        }
        const count = units.length / unitSize;
        const ready = capacity > 0;
        heading.hidden = !building && !ready && !count;
        if (ready) heading.replaceChildren(rosterTitle + (castle ? " " : " · "),guardOccupancy(count,capacity));
        else if (building) heading.textContent = labels.tower;
        else heading.textContent = !count ? "" : castle ? rosterTitle : labels.archers + " · " + count;
        info.hidden = !!burning;
        hint.hidden = !burning;
        hint.textContent = burning ? labels.fire + " " + burning + " s" : "";
        hint.classList.toggle("fire", !!burning);
        build.hidden = percent >= 0 || !!burning;
        recall.hidden = !canRecall;
        cancel.hidden = editable !== 2;  // 2: under construction and may be cancelled
        reserve.hidden = !ready && !building;
        const stockKey = building ? [planks,stones,needWood,needStone,crew].join() : [bows,bundles].join();
        if (building && previousStock !== stockKey) {
            previousStock = stockKey;
            reserve.replaceChildren();
            if (crew === 2) {
                const worker = document.createElement("span");
                worker.className = "bow-item bow-builder";
                worker.setAttribute("role","img");
                worker.title = t("Bauarbeiter","Builder");
                worker.setAttribute("aria-label",worker.title);
                worker.append(sprite(sheets,15,3));
                reserve.append(worker);
            }
            const store = document.createElement("div");
            store.className = "workplace-store";
            for (const [good,total,missing] of [[7,planks,needWood],[9,stones,needStone]])
                store.append(stockRow(sheets,good,t(...goods[good]),total - missing,missing));
            reserve.append(store);
        }
        if (ready && previousStock !== stockKey) {
            previousStock = stockKey;
            if (castle) {
                reserve.replaceChildren(bowItem(sheets,t,1,bows),bowItem(sheets,t,2,bundles));
            } else {
                const store = document.createElement("div");
                store.className = "workplace-store";
                store.append(...bowStock(sheets,t,[[1,bows],[2,bundles]]));
                reserve.replaceChildren(store);
            }
        }
        buttons.forEach(b => b.disabled = !editable);
        const key = [ready,r,g,b,...units].join();
        if (key === previousUnits) return;
        previousUnits = key;
        roster.hidden = !count;
        // Keep the paintings in place while ammunition and reload times tick.
        while (roster.children.length > count) roster.lastElementChild.remove();
        for (let i=0; i<units.length; i+=unitSize) {
            const [rank,ammo,reload,away] = units.slice(i,i+unitSize);
            const seat = i / unitSize;
            let unit = roster.children[seat];
            const appearance = [r,g,b,rank].join();
            if (!unit || unit.dataset.appearance !== appearance) {
                const card = document.createElement("div");
                card.dataset.appearance = appearance;
                card.tabIndex = 0;
                card.setAttribute("role","img");
                card.append(archerPortrait(`rgb(${r},${g},${b})`,rank),
                    document.createElement("b"),document.createElement("small"));
                if (unit) unit.replaceWith(card);
                else roster.append(card);
                unit = card;
            }
            const [,amount,status] = unit.children;
            amount.textContent = "➶ " + ammo + "/6";
            amount.classList.toggle("empty", !ammo);
            const detail = !ready && !away ? labels.rebuilding : reload ? labels.reload + " " + reload + " s" :
                away === 3 ? labels.departing : !ammo ? labels.arrows : "";
            // Same countdown dial as the garrison beer. Keep all captions
            // and the precise time in the tooltip and accessible name.
            status.hidden = !ready || (!reload && away !== 3);
            status.classList.toggle("reload-clock",!!reload);
            if (reload) status.style.setProperty("--reload-left",Math.min(1,reload/30)+"turn");
            status.textContent = !reload && away === 3 ? "↗" : "";
            // As with the knights, equipment shows the rank. The tooltip names it.
            unit.dataset.tip = labels.archer + " · " + t("Stufe","Level") + " " + (rank+1) + "/3 · " +
                labels.ammo + " " + ammo + "/6" + (detail ? " · " + detail : "");
            unit.setAttribute("aria-label",unit.dataset.tip);
        }
    }
    return refresh;
}
