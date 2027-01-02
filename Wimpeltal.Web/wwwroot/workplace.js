import { brassGauge } from "./gauge.js";
import { localText } from "./locales.js";
import { bowyerPortrait } from "./bowyer.js";
import { menuGlyph, constructionPriority, goodIcon, stockRow, jobLabels, knightImage, knightTip, knightPortrait, sprite, types, landmarkName } from "./construction.js";
import { vacantHouse } from "./work-Residence.js";
import { goods } from "./distribution.js";
import { tradePanel } from "./trade.js";
import { bowCosts, bowStock } from "./bow-goods.js";
import { siegeName, siegePicture } from "./siege-ui.js";
import { seaPage } from "./sea-pages.js";

// Preserve Building.Type indices across save versions, including the retired slot.
const buildings = [null,"Fisher","Lumberjack",null,"Stonecutter","StoneMine","CoalMine",
    "IronMine","GoldMine","Forester","Stock","Hut","Farm","Butcher","PigFarm","Mill","Baker",
    "Sawmill","SteelSmelter",null,"WeaponSmith","Tower","Fortress","GoldSmelter","Castle","Residence","TrainingArena",
    "Brewery","Tavern","Merchant","Bowyer","Harbour","Shipyard"];
const beer = 26, foodGroup = 27;
// PopupBox.WagonSiteKind: the yard of a trebuchet, not a Building.Type.
export const wagonSite = 99;
let timer, closeTrade;
export function buildingInfo(type) { return types[buildings[type]]; }
// The two portrait paintings place the brow at different angles. Draw on
// the local icon only, never the shared portrait of an ordinary carrier.
function carrierBand(face, alternate) {
    const c = face.getContext("2d");
    c.save();
    c.setTransform(face.width / 192, 0, 0, face.height / 192, 0, 0);
    c.globalCompositeOperation = "source-atop";
    c.lineJoin = "round";
    const cloth = c.createLinearGradient(48,60,135,19);
    cloth.addColorStop(0,"#b7610f");
    cloth.addColorStop(.45,"#ffbe15");
    cloth.addColorStop(.82,"#ffed7a");
    cloth.addColorStop(1,"#e68d0f");
    c.fillStyle = cloth;
    c.strokeStyle = "#6b320e";
    c.lineWidth = 2;
    const band = new Path2D(alternate
        ? "M71 62Q101 12 146 9L155 19Q116 17 76 74ZM74 57L57 73L68 67L62 86L80 65Z"
        : "M29 61Q69 11 118 9L130 20Q82 19 36 74ZM34 56L16 69L26 68L18 84L42 65Z");
    c.fill(band);
    c.stroke(band);
    c.restore();
}
function node(tag, text, style) {
    const item = document.createElement(tag);
    if (text) item.textContent = text;
    if (style) item.className = style;
    return item;
}

function catchGauge(sheets) {
    const dial = brassGauge();
    dial.className = "catch-gauge";
    dial.tabIndex = 0;
    dial.append(goodIcon(sheets,0));
    return dial;
}

export function prepareWorkplace(menu, host, sheets, t, invoke) {
    clearInterval(timer);
    closeTrade?.();
    closeTrade = undefined;
    if (menu !== "workplace") return;
    const panel = host.querySelector("[data-hub=workplace]") ?? node("section", "", "game-menu workplace");
    panel.dataset.hub = menu;
    panel.setAttribute("role", "dialog");
    panel.setAttribute("aria-labelledby", "workplace-title");
    if (!panel.isConnected) host.append(panel);
    const header = node("header"), title = node("h2");
    title.id = "workplace-title";
    const close = node("button", "×", "hub-close");
    close.dataset.action = "CloseBox";
    close.title = t("Schliessen","Close");
    close.setAttribute("aria-label",close.title);
    header.append(title, close);
    const mineToggle = node("button","","mine-toggle");
    mineToggle.type = "button";
    const hero = node("div", "", "workplace-hero");
    const caption = node("div"), description = node("p");
    const store = node("div","","workplace-store");
    const footer = node("footer");
    const button = node("button");
    footer.append(button);
    panel.replaceChildren(header,hero,store,footer);
    panel.scrollTop = 0;
    const initial = invoke("DistributionValues",menu);
    if (initial[0] === 8) {
        panel.classList.remove("with-stock");
        panel.dataset.page = "8";
        title.textContent = t(...types.Merchant.slice(2));
        const content = node("div","","trade");
        panel.replaceChildren(header,content);
        closeTrade = tradePanel(content,initial[2],sheets,t,invoke);
        return;
    }

    const say = localText;
    const info = node("button","i","bow-info");
    const costs = initial[0] === 9 ? bowCosts(sheets,t) : null;
    let activeProduct = 0;
    if (initial[0] === 9 || initial[0] === 7) {
        info.type = "button";
        info.setAttribute("aria-label",say("Hilfe","Help","Aiuto","Aide","Ayuda","Hulp"));
        if (costs) store.after(costs);
        header.insertBefore(info,close);
    }
    const updatePriority = constructionPriority(say, invoke, menu, refresh);
    const fuel = node("label", "", "wood-fuel");
    const toggle = node("input");
    toggle.type = "checkbox";
    fuel.append(toggle, node("span",say(
        "Bei Kohlemangel 4 Stämme oder Bretter pro Kohle verfeuern",
        "If coal runs out, burn 4 logs or planks per coal",
        "Se manca il carbone, brucia 4 tronchi o assi per unità",
        "Sans charbon, brûler 4 troncs ou planches par unité",
        "Si falta carbón, quemar 4 troncos o tablas por unidad",
        "Bij kolentekort 4 stammen of planken per eenheid verbranden")));
    const ranks = node("div","","arena-ranks");
    const rankLabel = say("Ränge","Ranks","Gradi","Rangs","Rangos","Rangen");
    ranks.setAttribute("role","group");
    ranks.setAttribute("aria-label",rankLabel);
    ranks.append(node("strong",rankLabel));
    const choices = Array.from({length:4}, (_,i) => {
        const choice = node("button");
        choice.append(node("span", String(i+1)));
        choice.type = "button";
        choice.title = knightTip(t,i);
        choice.setAttribute("aria-label",choice.title);
        ranks.append(choice);
        return choice;
    });
    const workerStatus = node("strong","","workplace-bonus");
    const guestList = node("div","","tavern-guests");
    const clock = seconds => Math.floor(seconds / 60) + ":" + String(seconds % 60).padStart(2,"0");
    let last = "", arena = false;
    const nautic = seaPage(store,sheets,t,invoke);
    const project = invoke("SelectedMonument");
    let landmark, gauge;
    function refresh(data = invoke("DistributionValues",menu)) {
        if (!data.length) return;
        const [page, type, portrait, state, ...details] = data;
        const atSea = page === 10 || page === 11;
        const berth = atSea ? nautic(data) : null;
        if (atSea) details.length = 0;
        // Avoid re-creating all icon canvases and resetting scroll or focus
        // every time a stay or an active bonus loses a second.
        const worker = page === 4 || page === 5;
        const bonus = worker ? details.pop() : 0;
        const visiting = worker ? details.pop() : 0;
        const fisher = page === 5 && buildings[type] === "Fisher";
        if (fisher) {
            const count = details.pop();
            gauge ??= catchGauge(sheets);
            if (gauge.dataset.count !== String(count)) {
                gauge.dataset.count = String(count);
                // Even rich lakes averaged just under one catch per five game minutes.
                const angle = [-62,44,57,70,83][Math.min(4,count)];
                gauge.style.setProperty("--gauge-angle",angle + "deg");
                gauge.dataset.tip = say("Fänge in den letzten 5 Spielminuten","Fish caught in the last 5 game minutes",
                    "Pesci pescati negli ultimi 5 minuti di gioco","Poissons pêchés en 5 minutes de jeu",
                    "Peces capturados en los últimos 5 minutos de juego","Vangst in de afgelopen 5 spelminuten") + " · " + count;
                gauge.setAttribute("aria-label",gauge.dataset.tip);
            }
        }
        if (bonus || visiting) {
            workerStatus.textContent = bonus
                ? say("Arbeitsbonus","Work bonus","Bonus lavoro","Bonus de travail","Bono laboral","Werkbonus") + " · " + clock(bonus)
                : say("Wirtshausbesuch","Visiting the tavern","In visita alla taverna","Visite à la taverne","Visita a la taberna","Taveernebezoek");
        }
        const tavern = page === 7;
        const guests = tavern ? details.splice(4) : [];
        const updateTimers = () => guestList.querySelectorAll("small").forEach((timer,i) => {
            timer.textContent = clock(guests[2*i+1]);
        });
        // Keep the cost icons mounted. Only the active recipe changes when
        // production switches, independent of stock or courier updates.
        const bowyer = page === 9;
        let stable = details;
        if (bowyer) {
            const product = details[0];
            if (costs && activeProduct !== product) {
                activeProduct = product;
                for (const [i,row] of Array.from(costs.children).entries()) {
                    const active = product === i + 1;
                    row.classList.toggle("working",active);
                    if (active) row.setAttribute("aria-current","true");
                    else row.removeAttribute("aria-current");
                }
            }
            // Only raw materials belong on the shelf. The recipes show the products.
            stable = [details[8],details[10]];
        }
        const fingerprint = [page,type,portrait,state,berth,visiting,!!bonus,...stable,...guests.filter((_,i)=>i%2===0)].join();
        if (fingerprint === last) {
            if (tavern) updateTimers();
            return;
        }
        last = fingerprint;
        panel.dataset.page = page;
        arena = page === 2;
        const mask = arena ? details.pop() : 0;
        if (arena) {
            const index = details.pop();
            choices.forEach((choice,i) => {
                if (choice.childElementCount === 1) choice.prepend(knightImage(sheets,i+1));
                choice.disabled = index < 0;
                choice.setAttribute("aria-pressed",String(!!(mask & (1 << i))));
                choice.onclick = () => {
                    invoke("SetDistributionValue",menu,index,mask ^ (1 << i));
                    refresh();
                };
            });
            if (!ranks.isConnected) hero.after(ranks);
        } else ranks.remove();
        if (page === 3) {
            const enabled = details.pop(), index = details.pop();
            updatePriority(store,index,enabled);
        } else updatePriority(store,-1);
        const stock = arena ? [] : tavern ? [beer,details[3]] : details;
        if (page === 4) {
            const [index, paused] = stock.splice(2,2);
            if (index > 0) {
                if (!mineToggle.isConnected) header.insertBefore(mineToggle, close);
                mineToggle.classList.toggle("paused", !!paused);
                mineToggle.replaceChildren(menuGlyph(paused ? "play" : "pause"));
                mineToggle.dataset.tip = paused ? say("Förderung fortsetzen","Resume mining","Riprendi l’estrazione",
                    "Reprendre l’extraction","Reanudar la extracción","Winning hervatten") : t("Pause","Pause");
                mineToggle.setAttribute("aria-label",mineToggle.dataset.tip);
                mineToggle.onclick = () => {
                    invoke("SetDistributionValue",menu,index,paused ? 0 : 1);
                    refresh();
                };
            } else mineToggle.remove();
        }
        if (page === 6) {
            const [index, enabled] = stock.splice(0,2);
            toggle.checked = !!enabled;
            toggle.onchange = () => {
                if (!invoke("SetDistributionValue",menu,index,Number(toggle.checked)))
                    toggle.checked = !!enabled;
                refresh();
            };
            if (!fuel.isConnected) store.after(fuel);
        } else fuel.remove();
        const building = buildingInfo(type);
        const face = !portrait ? null : bowyer ? bowyerPortrait() : sprite(sheets,portrait < 0 ? 14 : 15,Math.abs(portrait)-1);
        // PopupBox.CarrierStatus keeps the temporary role separate from its speed bonus.
        const helper = page === 0 && (state === 4 || state === 5);
        const fastCarrier = page === 0 && (state === 3 || state === 5);
        if (face && ((page === 1 && state === 2) || fastCarrier))
            carrierBand(face, portrait < 0);
        const illustration = node("div", "", "workplace-art");
        if (building) {
            const icon = project ? sprite(sheets,22,project.cell) : sprite(sheets,building[0],building[1]);
            if (page === 1 && !state) {
                const width = 186 * 347 / 414;
                const scale = icon.width / 192; // 96 or 144 px on lower graphics levels
                vacantHouse(icon.getContext("2d"), (192-width)/2*scale, 3*scale, width*scale, 186*scale);
            }
            illustration.append(icon);
        } else if (type === wagonSite) illustration.append(siegePicture());
        if (face) illustration.append(face);
        if (face && bonus > 0) {
            const mug = goodIcon(sheets,26);
            mug.className = "beer-bonus";
            illustration.append(mug);
        }
        title.textContent = type === wagonSite ? siegeName() : building ? t(building[2], building[3]) : t("Träger","Carrier");
        if (["Baker","SteelSmelter"].includes(buildings[type])) {
            if (landmark === undefined) {
                const realm = invoke("RivalProfiles");
                // From 2.3.160 only the founded landmark of mission 8 works faster.
                landmark = project?.type === "SteelSmelter" && realm?.mission === 8 ? "SteelSmelter" : realm?.landmark ?? "";
            }
            if (landmark === buildings[type]) title.textContent = landmarkName(landmark);
        }
        if (project) title.textContent = project.name;
        let heading, help = "", action, label;
        switch (page) {
            case 0:
                if (helper) {
                    heading = say("Aushilfe","Helper","Aiutante","Renfort","Ayudante","Hulpkracht");
                    help = say("Nur feste Träger können befördert werden.","Only regular carriers can be promoted.","Solo i portatori fissi possono essere promossi.","Seuls les porteurs permanents peuvent être promus.","Solo se puede ascender a los porteadores fijos.","Alleen vaste dragers kunnen promoveren.");
                    break;
                }
                heading = state === 3
                    ? say("Fortgeschrittener Träger","Advanced carrier","Portatore esperto","Porteur expérimenté","Porteador experto","Ervaren drager")
                    : say("Träger ausbilden","Train carrier","Forma il portatore","Former le porteur","Formar al porteador","Drager opleiden");
                help = [
                    say("Für die Beförderung fehlt ein freies Wohnhaus im Wegenetz.","Promotion requires a free residence on the road network.","Per la promozione manca una casa libera nella rete stradale.","Il manque une maison libre sur le réseau pour la promotion.","Falta una casa libre en la red de caminos para el ascenso.","Voor promotie ontbreekt een vrij huis aan het wegennet."),
                    say("Ein Wohnhaus ist frei. Die Ausbildung belegt dort einen Platz.","Training uses one place in a vacant residence.","La formazione occupa un posto in una casa libera.","La formation occupe une place dans une maison libre.","La formación ocupa una plaza en una casa libre.","De opleiding gebruikt één plek in een vrij huis."),
                    say("Der Ausbildungsplatz ist reserviert.","A training place is reserved.","Posto riservato per la formazione.","Une place est réservée.","Plaza reservada para la formación.","Opleidingsplek gereserveerd."),
                ][state] ?? ""; // No housing advice while orders or road assignment are unavailable.
                if (state === 1) {
                    action = "PromoteCarrier";
                    label = say("Jetzt befördern","Promote now","Promuovi","Promouvoir","Ascender","Bevorderen");
                }
                break;
            case 1:
                heading = [
                    say("Freier Platz","Vacant","Posto libero","Place libre","Plaza libre","Vrije plek"),
                    say("Platz reserviert","Reserved","Riservato","Place réservée","Plaza reservada","Gereserveerd"),
                    say("Platz belegt","Occupied","Occupato","Place occupée","Plaza ocupada","Bezet")
                ][state];
                help = !state
                    ? say("Wähle einen Träger auf einem verbundenen Weg und befördere ihn.","Select a carrier on a connected road to promote them.","Seleziona un portatore su una strada collegata per promuoverlo.","Sélectionnez un porteur sur une route reliée pour le promouvoir.","Selecciona a un porteador en un camino conectado para ascenderlo.","Kies een drager op een verbonden weg om die te bevorderen.")
                    : say("Dieses Haus unterstützt einen Träger.","This home supports one carrier.","Questa casa ospita un portatore.","Cette maison accueille un porteur.","Esta casa aloja a un porteador.","Dit huis biedt plaats aan één drager.");
                break;
            case 2:
                heading = [
                    say("Warten auf zwei Ritter","Waiting for two knights","In attesa di due cavalieri","En attente de deux chevaliers","Esperando a dos caballeros","Wachten op twee ridders"),
                    say("Ritter unterwegs","Knights on the way","Cavalieri in arrivo","Chevaliers en route","Caballeros en camino","Ridders onderweg"),
                    say("Trainingskampf läuft","Practice duel in progress","Duello in corso","Duel en cours","Duelo en curso","Oefenduel bezig")
                ][state];
                help = say("Der Sieger steigt einen Rang auf.", "The winner gains one rank.",
                    "Il vincitore sale di grado.", "Le vainqueur monte d’un rang.",
                    "El ganador sube de rango.", "De winnaar stijgt één rang.");
                if (!state && !mask)
                    heading = say("Training pausiert","Training paused","Allenamento in pausa",
                        "Entraînement en pause","Entrenamiento en pausa","Training gepauzeerd");
                break;
            case 3:
                heading = !face ? say("Wartet auf Baupersonal","Waiting for builders","In attesa di operai","En attente des ouvriers","Esperando constructores","Wacht op bouwers")
                    : state ? say("Im Bau","Under construction","In costruzione","En chantier","En construcción","In aanbouw")
                    : say("Boden wird geebnet","Levelling ground","Spianamento","Nivellement","Nivelando","Egaliseren");
                break;
            case 4:
                heading = say("Fördererfolg","Mining success","Resa","Rendement","Rendimiento","Opbrengst") + " · " + state + "%";
                if (!face) help = say("Wartet auf Bergleute","Waiting for a miner","In attesa del minatore","En attente d’un mineur","Esperando a un minero","Wacht op mijnwerker");
                break;
            case 7: {
                const [seats, enRoute, duration] = details;
                heading = say("Gäste","Guests","Ospiti","Clients","Clientes","Gasten") + " " + state + "/" + seats +
                    " · " + say("Unterwegs","On the way","In arrivo","En route","En camino","Onderweg") + " " + enRoute;
                help = say(
                    "Arbeiter kommen von selbst. Ein Bier beschleunigt ihre Arbeit für {m} Minuten.",
                    "Workers visit on their own. One beer speeds up their work for {m} minutes.",
                    "I lavoratori vengono da soli. Una birra accelera il lavoro per {m} minuti.",
                    "Les ouvriers viennent d’eux-mêmes. Une bière accélère leur travail pendant {m} minutes.",
                    "Los trabajadores vienen solos. Una cerveza acelera su trabajo durante {m} minutos.",
                    "Werklieden komen vanzelf. Eén biertje versnelt hun werk {m} minuten lang."
                ).replace("{m}", duration/60);
                break;
            }
            case 11:
            case 10:
            case 9:
            case 6:
            case 5:
                heading = [
                    say("Wartet auf Personal","Awaiting staff","In attesa di personale","En attente de personnel","Esperando personal","Wacht op personeel"),
                    say("Personal angefordert","Worker requested","Operaio richiesto","Personnel demandé","Personal solicitado","Personeel aangevraagd"),
                    say("Besetzt","Staffed","Con personale","Personnel présent","Con personal","Bemand")
                ][state];
                if (bowyer)
                    help = t("Liefert Bögen und Pfeilbündel an angeschlossene Schützentürme","Supplies bows and arrow bundles to connected archer towers") + ". " +
                        say("Ein Träger transportiert pro Wegstrecke einen Bogen oder ein Bündel. Ein Bündel füllt einen Köcher für sechs Salven.",
                            "A carrier transports one bow or one bundle per trip. One bundle fills a quiver for six volleys.",
                            "Il portatore porta un arco o un fascio per viaggio. Un fascio riempie una faretra per sei salve.",
                            "Le porteur livre un arc ou une botte par trajet. Une botte remplit un carquois pour six salves.",
                            "El porteador lleva un arco o un haz por viaje. Un haz llena un carcaj para seis salvas.",
                            "De drager brengt per rit één boog of bundel. Eén bundel vult een koker voor zes salvo’s.");
                break;
        }
        const focused = caption.contains(document.activeElement) ? document.activeElement.dataset.knight : null;
        caption.replaceChildren(fisher && state === 2 ? gauge : node("h3",heading));
        if (landmark && landmark === buildings[type]) caption.append(node("strong",
            say("Ofenzeit −⅓","Oven time −⅓","Tempo in forno −⅓","Temps au four −⅓","Tiempo en horno −⅓","Oventijd −⅓"),"workplace-bonus"));
        if (bonus || visiting) caption.append(workerStatus);
        if (tavern) {
            guestList.replaceChildren();
            for (let i=0; i<guests.length; i+=2) {
                const face = guests[i], cell = Math.abs(face)-1;
                const guest = node("span");
                const name = t(...jobLabels[cell]);
                guest.dataset.tip = name;
                guest.tabIndex = 0;
                guest.setAttribute("role","img");
                guest.setAttribute("aria-label",name);
                guest.append(sprite(sheets,face < 0 ? 14 : 15,cell),node("small"));
                guestList.append(guest);
            }
            updateTimers();
            caption.append(guestList);
        }
        if (arena) {
            if (details.length === 1)
                caption.firstChild.textContent = say("Wartet auf den zweiten Ritter","Waiting for the second knight","In attesa del secondo cavaliere","En attente du deuxième chevalier","Esperando al segundo caballero","Wacht op de tweede ridder");
            const roster = node("div","","roster arena-roster");
            roster.setAttribute("role","group");
            roster.setAttribute("aria-label",say("Vor Ort","On site","Sul posto","Sur place","En la arena","Ter plaatse"));
            roster.append(...details.map(rank => knightPortrait(sheets,t,rank)));
            caption.append(roster);
        }
        if (page === 0 && (!helper || fastCarrier)) {
            const speed = fastCarrier
                ? say("Gehtempo","Walking speed","Velocità","Vitesse","Velocidad","Loopsnelheid")
                : say("Tempo nach Ausbildung","Speed after training","Velocità dopo il corso","Vitesse après formation","Velocidad tras la formación","Tempo na opleiding");
            caption.append(node("strong",speed + " +60 %","workplace-bonus"));
        }
        if (tavern || bowyer) {
            info.dataset.tip = help;
            info.setAttribute("aria-description",help);
        } else if (help) {
            description.textContent = help;
            caption.append(description);
        }
        if (berth) caption.firstChild.textContent = berth;
        hero.replaceChildren(illustration,caption);
        if (focused != null)
            (caption.querySelector('[data-knight="' + focused + '"]') ?? close).focus({preventScroll:true});
        if (!atSea) store.replaceChildren();
        const onSite = () => node("h3",say("Vorrat vor Ort","On site","Scorte sul posto","Stock sur place","Existencias locales","Ter plaatse"));
        if (bowyer) store.append(onSite(),...bowStock(sheets,t,[[6,stable[0]],[11,stable[1]]]));
        else if (stock.length) {
            const site = page === 3;
            if (!site) store.append(onSite());
            for (let i=0; i<stock.length; i+=site ? 3 : 2) {
                const good = stock[i];
                if (good !== foodGroup && !goods[good]) continue;
                const label = good === foodGroup ? t("Nahrung","Food") : t(...goods[good]);
                store.append(stockRow(sheets,good === foodGroup ? 5 : good,label,stock[i+1],site ? stock[i+2] : null));
            }
        }
        panel.classList.toggle("with-stock", !tavern && (page === 3 || store.childElementCount > 0));
        if (!action && document.activeElement === button) close.focus();
        footer.hidden = !action;
        button.disabled = !action;
        button.textContent = label ?? "";
        button.dataset.action = action ?? "";
    }
    refresh(initial);
    timer = setInterval(refresh,arena ? 250 : 1000);
}
