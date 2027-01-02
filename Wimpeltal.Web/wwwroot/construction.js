import { bowFace } from "./bow-portraits.js";
import { mineSign } from "./landscape.js";
import { drawPennant } from "./pennant.js";
import { drawMill } from "./mill.js";
import { colorPortrait } from "./portraits.js";
import { drawForesterPortrait } from "./forester.js";
import { goods } from "./distribution.js";
import { localText } from "./locales.js";
import { advisorBuildMenu } from "./advisor.js";

// Saved multiplayer matches keep the original brew yield and consumption interval.
function legacyBeer() {
    const root = document.documentElement;
    return root.classList.contains("multiplayer") && Number(root.dataset.ruleset ?? 1) < 5;
}
export function breweryOutput(t) {
    return (legacyBeer() ? "1 " : "2 ") + t(...goods[26]);
}
export function militaryBeerInterval() {
    // Loaded matches may take over newer rules, so ask the running game.
    try { return DotNet.invokeMethod("Wimpeltal.Web","BeerInterval") || 900; }
    catch { return legacyBeer() ? 180 : 900; }
}
export function militaryBeerHint(t) {
    return t("Jeder Posten verbraucht alle {m} Minuten ein Bier.",
        "Each post consumes one beer every {m} minutes.")
        .replace("{m}",militaryBeerInterval()/60);
}
// Compact zone order shared by the post tooltip and the two garrison sliders.
export const garrisonZones = [["Landesinneres","Interior"], ["Grenznähe","Near border"], ["Front","Front line"]];
// Atlas coordinates and labels are presentation data. Only the Core authorises a build.
export const types = {
    Hut: [18,0,"Wachhütte","Guard hut"], Tower: [0,2,"Wachturm","Watchtower"],
    Fortress: [0,1,"Burg","Fortress"], TrainingArena: [0,3,"Trainingsarena","Training arena"],
    Castle: [16,0,"Hauptburg","Castle"], Flag: [10,1,"Fahne","Flag"],
    Stonecutter: [1,3,"Steinmetz","Stonecutter"], Lumberjack: [1,1,"Holzfäller","Woodcutter"],
    Forester: [1,8,"Försterei","Forester"], Fisher: [1,0,"Fischerei","Fishery"],
    Mill: [17,0,"Mühle","Mill"], Residence: [0,6,"Wohnhaus","Residence"],
    Stock: [0,5,"Lager","Warehouse"],
    Farm: [2,0,"Bauernhof","Farm"], PigFarm: [2,1,"Schweinezucht","Pig farm"],
    Butcher: [2,7,"Metzgerei","Butcher"], Baker: [2,2,"Bäckerei","Bakery"],
    Brewery: [21,0,"Brauerei","Brewery"], Tavern: [21,1,"Wirtshaus","Tavern"],
    Merchant: [23,0,"Händler","Merchant"],
    Bowyer: [24,0,"Bogenmacherei","Bowyer’s workshop"],
    Sawmill: [2,4,"Sägewerk","Sawmill"], SteelSmelter: [2,5,"Stahlhütte","Steel mill"],
    WeaponSmith: [2,3,"Waffenschmiede","Weaponsmith"],
    GoldSmelter: [2,8,"Goldschmelze","Gold smelter"], StoneMine: [1,7,"Steinmine","Stone mine"],
    CoalMine: [1,4,"Kohlemine","Coal mine"], IronMine: [1,6,"Eisenmine","Iron mine"],
    GoldMine: [1,5,"Goldmine","Gold mine"],
    Harbour: [26,0,"Hafen","Harbour"], Shipyard: [26,1,"Werft","Shipyard"]
};

// Keep compact buildings independent of the temporary world canvases.
// Store pixels, not one Safari canvas backing store per menu item.
export function buildingIcons(plate, cells, size) {
    const scratch = document.createElement("canvas");
    try {
        scratch.width = scratch.height = size;
        const ctx = scratch.getContext("2d", {willReadFrequently:true});
        if (!ctx) throw new DOMException("Preview canvas unavailable", "InvalidStateError");
        ctx.imageSmoothingQuality = "high";
        return cells.map(box => {
            if (!box) return null;
            const [x,y,w,h] = box;
            const factor = size * (186/192) / Math.max(w,h);
            const dw = w*factor, dh = h*factor;
            ctx.clearRect(0,0,size,size);
            ctx.drawImage(plate,x,y,w,h,(size-dw)/2,(size-dh)/2,dw,dh);
            const icon = ctx.getImageData(0,0,size,size);
            // A silent copy failure also invalidates the world atlas source.
            // Revert both together, including the original cottage bounds.
            if (!icon.data.some((v,i) => i%4 === 3 && v > 128))
                throw new DOMException("Empty building plate", "InvalidStateError");
            return icon;
        });
    } finally {
        scratch.width = scratch.height = 0;
    }
}

// Match the 68 × 109 world painting and RenderBuilding's three finials.
// Keep space above the roof for the cloth and use the actual player's colour.
function castlePreview(ctx, image, crop, size, colour) {
    const scale = size / 126;
    ctx.setTransform(scale,0,0,scale,29*scale,15*scale);
    ctx.drawImage(image,...crop,0,0,68,109);
    // Neutral limestone and coloured hangings, as in WebAssets.Painting.
    try {
        const pixels = ctx.getImageData(0,0,size,size), data = pixels.data;
        for (let i=0; i<data.length; i+=4) {
            if (!data[i+3]) continue;
            const r=data[i], g=data[i+1], b=data[i+2];
            const x=((i/4%size+.5)/scale-29)/68;
            const y=((Math.floor(i/4/size)+.5)/scale-15)/109;
            if (y >= .55 && (b>r*1.22 && b>g+7 ||
                y>=.685 && y<=.86 && (x>=.215 && x<=.286 || x>=.512 && x<=.582) &&
                r-g>54 && r>g*2.1 && r>b*1.8)) {
                const light=(r+3*g+b)/1275;
                for (let j=0;j<3;j++) {
                    const v=(colour>>(16-j*8))&255;
                    data[i+j]=light<.45 ? v*(.32+1.51*light) : v+(255-v)*(light-.45)*1.15;
                }
            } else if (r>=g && g>b) {
                const weight=Math.max(24,Math.min(84,155-r+g))/100;
                const stone=(r+2*g+b)/4;
                for (let j=0;j<3;j++) data[i+j]+=(stone-data[i+j])*weight;
            }
        }
        ctx.putImageData(pixels,0,0);
    } catch {
        // Safari can refuse pixel reads. The original painting remains visible.
    }
    for (const [x,y,phase] of [[36,1,.17],[10,27,.35],[42,30,.72]]) {
        ctx.save();
        ctx.translate(Math.round(x*68/62)-1,Math.round(y*109/88)-13);
        drawPennant(ctx,13,colour,phase);
        ctx.restore();
    }
    ctx.resetTransform();
}

// Resource IDs beyond the original goods sheet use separate paintings.
export function goodIcon(sheets, good) {
    if (good === 25) return sprite(sheets,10,8);
    if (good === 26) return sprite(sheets,21,2);
    return sprite(sheets,9,good);
}

export function sprite(sheets, sheet, cell, team = sheets[sheet].team) {
    const icon = document.createElement("canvas");
    const {image, cells} = sheets[sheet];
    const crop = cells[cell];
    const saved = sheets[sheet].icons?.[cell];
    // Harbour, yard and ship are full of detail: twice as many points, sharp on every display.
    const size = saved?.width ?? (sheet === 26 ? 288 : sheets.iconSize ?? 192);
    icon.width = icon.height = size;
    icon.setAttribute("aria-hidden","true");
    if (crop) {
        const scale = 186 / Math.max(crop[2],crop[3]);
        const w = crop[2]*scale, h = crop[3]*scale;
        const c = icon.getContext("2d");
        if (sheet === types.Castle[0] && cell === types.Castle[1]) {
            c.imageSmoothingQuality = "high";
            castlePreview(c,image,crop,size,team >= 0 ? team : 0x1aa9ca);
            return icon;
        }
        if (sheet === 17) {
            const pixels = drawMill(sheets[sheet], icon.width, icon.height, 0);
            c.putImageData(new ImageData(pixels, icon.width, icon.height), 0, 0);
            return icon;
        }
        c.imageSmoothingQuality = "high";
        c.scale(size / 192, size / 192);
        if (saved) c.putImageData(saved,0,0);
        else if ((sheet === 14 || sheet === 15) && cell === 7)
            drawForesterPortrait(c,sheets,sheet,(192-w)/2,(192-h)/2,w,h);
        else c.drawImage(image,...crop,(192-w)/2,(192-h)/2,w,h);
        if ((sheet === 14 || sheet === 15) && team >= 0)
            colorPortrait(c, sheet, cell, team);
        // These layers are animated and separately placed in the world.
        if (sheet === 2 && cell === 1) {
            const pig = sheets[9];
            for (const [x, y] of [[63,84],[103,102],[42,106]])
                c.drawImage(pig.image, ...pig.cells[1], x, y, 34, 22);
        }
    }
    icon.getContext("2d").resetTransform();
    return icon;
}

function element(tag, text, style) {
    const el = document.createElement(tag);
    if (style) el.className = style;
    if (text) el.textContent = text;
    return el;
}

// The one picture of stored goods in every house menu: workplace stores,
// construction sites, the bow maker and the archer annexes.
// On a site, materials still in transit stay dim until they arrive.
export function stockRow(sheets, good, label, units, missing = null, picture = goodIcon) {
    const row = element("div");
    const count = units + (missing ?? 0);
    const strip = element("div",count ? "" : "—","stock-units");
    let tip = label + " · " + units;
    if (missing !== null) {
        const presentLabel = localText("Vor Ort","On site","Sul posto","Sur place","En obra","Ter plaatse");
        const missingLabel = localText("Fehlt noch","Still needed","Mancante","Manquant","Falta","Nog nodig");
        tip = `${label} · ${presentLabel} ${units} · ${missingLabel} ${missing}`;
    }
    strip.setAttribute("role","img");
    strip.setAttribute("aria-label",tip);
    strip.dataset.tip = tip;
    for (let n = 0; n < count; n++) {
        const icon = picture(sheets,good);
        if (n < units) strip.append(icon);
        else {
            const slot = element("span","","stock-missing");
            slot.append(icon);
            strip.append(slot);
        }
    }
    row.append(element("span",label),strip);
    return row;
}

// "2 planks, 1 stone" as numbers and pictures behind a building's description.
import { siegeBuild, stoneFlagButton } from "./siege-ui.js";
import { sea, obstacle, plotReason } from "./sea-words.js";
import { seaIcon } from "./ship-ui.js";
let costSheets;
function buildCost(cost, t) {
    const line = element("span","","build-cost"), names = [];
    for (const [i,good] of [7,9,11].entries()) if (cost[i] > 0) {
        names.push(cost[i] + " " + t(...goods[good]));
        const part = element("span",String(cost[i]));
        part.append(goodIcon(costSheets,good));
        line.append(part);
    }
    line.setAttribute("role","img");
    line.setAttribute("aria-label",names.join(" · "));
    return line;
}

export function constructionPriority(say, invoke, menu, refresh) {
    const label = element("label", "", "site-priority");
    const input = element("input");
    input.type = "checkbox";
    label.append(input, element("span",say("Priorisieren","Prioritize","Priorità","Prioriser","Priorizar","Voorrang")));
    return function updatePriority(after, index, enabled) {
        if (index < 0) return label.remove();
        input.checked = !!enabled;
        input.onchange = () => {
            if (!invoke("SetDistributionValue",menu,index,Number(input.checked))) input.checked = !!enabled;
            refresh();
        };
        if (!label.isConnected) after.after(label);
    };
}

export function landmarkName(key) {
    return key === "Baker"
        ? localText("Zunftbäckerei","Guild bakery","Forno della gilda","Four de la guilde","Panadería gremial","Gildebakkerij")
        : localText("Königshütte","Royal steelworks","Acciaieria reale","Aciérie royale","Acería real","Koninklijke staaloven");
}

export function prepareConstruction(menus, sheets, t, invoke) {
    let panel = menus.querySelector("[data-hub=construction]");
    if (!panel) {
        panel = element("section","","game-menu construction");
        panel.dataset.hub = "construction";
        panel.setAttribute("role","dialog");
        panel.setAttribute("aria-labelledby","build-title");
        menus.append(panel);
    }
    // The switch is initiated during rendering. Query the simulation once that call returns.
    queueMicrotask(() => {
        if (panel.hidden) return;
        const available = new Set(invoke("ConstructionChoices").split(","));
        const projects = new Map(), costs = new Map();
        let advice;
        costSheets = sheets;
        for (const item of available) if (item.startsWith("cost:")) {
            const [,key,wood,stone] = item.split(":");
            costs.set(key, [wood,stone]);
        } else if (item.startsWith("advice:")) {
            advice = item.slice(7);
        } else if (item.startsWith("project:")) {
            const [,key,cell,wood,stone,caption] = item.split(":");
            projects.set(key, {cell:Number(cell), wood, stone, name:decodeURIComponent(caption)});
        }
        const large = available.has("large"), mine = available.has("mine");
        const header = element("header");
        const title = element("h2",mine ? t("Bergbau","Mining") : large ? t("Grosser Bauplatz","Large site") : t("Kleiner Bauplatz","Small site"));
        title.id = "build-title";
        const close = element("button","×","hub-close");
        close.dataset.action = "CloseBox";
        close.setAttribute("aria-label",t("Schliessen","Close"));
        header.append(title,close);
        const tabs = element("nav","","build-tabs");
        const grid = element("div","","build-grid");
        grid.classList.toggle("mines", mine);
        if (advice && available.has(advice)) advisorBuildMenu(grid, advice);
        const info = element("p","","build-info");
        const groups = mine ? [[t("Minen","Mines"),"StoneMine CoalMine IronMine GoldMine Flag"]] : [
            [t("Grundbau","Basics"),"Hut Stonecutter Lumberjack Forester Fisher Mill Residence Merchant Flag"],
            ...(large ? [[t("Produktion","Production"),"Stock Farm PigFarm Butcher Baker Brewery Tavern Sawmill SteelSmelter WeaponSmith GoldSmelter"]] : []),
            [t("Militär","Military"),"Hut Tower TrainingArena Fortress Bowyer"],
            // Only where a harbour or a yard can stand, not inland.
            ...(available.has("seafaring") && (available.has("Harbour") || available.has("Shipyard")) ? [[t("Nautik","Seafaring"),"Harbour Shipyard"]] : [])
        ];
        function open(active) {
            grid.replaceChildren();
            grid.classList.toggle("nautic", active.dataset.choices.startsWith("Harbour"));
            grid.classList.toggle("military", active.dataset.choices.includes("TrainingArena"));
            const nautic = active.dataset.choices.startsWith("Harbour");
            grid.scrollTop = 0;
            for (const tab of tabs.children) tab.setAttribute("aria-pressed",String(tab === active));
            const notices = new Set();
            for (const key of groups[Array.from(tabs.children).indexOf(active)][1].split(" ")) {
                const enabled = available.has(key);
                if (available.has("locked:" + key) || (key === "Flag" || key === "Merchant") && !enabled) continue;
                const [sheet, cell, de, en] = types[key];
                const name = available.has("landmark:" + key) ? landmarkName(key) : t(de,en);
                const button = element("button");
                button.dataset.build = key;
                const military = ["Hut","Tower","Fortress","TrainingArena"].includes(key);
                if (military) button.className = "guard";
                if (enabled && key === grid.dataset.advice) button.classList.add("lesson-target", "jost-target");
                if (enabled) button.dataset.action = "Build:" + key;
                else {
                    button.setAttribute("aria-disabled","true");
                    const reason = nautic ? large ? plotReason(+[...available].find(c => c.startsWith("sea:" + key + ":"))?.split(":")[2]) : t("Grosser Bauplatz erforderlich","Needs a large site")
                        : !large && ["Tower","Fortress","TrainingArena"].includes(key)
                        ? t("Grosser Bauplatz erforderlich","Needs a large site")
                        : military && available.has("blocked") && key !== "TrainingArena"
                        ? t("Anderes Militärgebäude im Umkreis von zwei Feldern","Another military building is within two tiles")
                        : t("Hier nicht möglich","Unavailable here");
                    button.dataset.tip = name + " · " + reason;
                    button.setAttribute("aria-label",button.dataset.tip);
                    notices.add(reason);
                }
                const project = projects.get(key);
                const cost = project ? [project.wood,project.stone] : costs.get(key);
                if (cost) button.dataset.cost = cost.join(",");
                const icon = project ? sprite(sheets,22,project.cell) : sprite(sheets,sheet,cell);
                if (key === "Bowyer" && enabled) {
                    button.dataset.tip = name + " · " + t(...explanations.Bowyer);
                    button.setAttribute("aria-label",button.dataset.tip);
                }
                if (project) {
                    button.classList.add("project-build");
                    button.dataset.tip = project.name + " · " + name;
                    button.setAttribute("aria-label",button.dataset.tip);
                }
                if (key === "Fortress" && available.has("fortressSiege"))
                    button.dataset.tip ||= name;
                const sign = mine && mineSign(key);
                if (sign) {
                    const preview = element("div","","mine-preview");
                    sign.setAttribute("aria-hidden","true");
                    sign.className = "mine-sign";
                    preview.append(icon, sign);
                    button.append(preview);
                    if (enabled && available.has("survey:" + key)) {
                        button.classList.add("survey-match");
                        button.dataset.tip = name + " · " + t("Passend zum Fundschild","Matches the survey sign");
                        button.setAttribute("aria-label",button.dataset.tip);
                    }
                } else button.append(icon);
                button.append(element("span",project?.name ?? name));
                grid.append(button);
                if (mine && key === "Flag" && available.has("StoneFlag")) grid.append(stoneFlagButton());
            }
            if(grid.classList.contains("military"))siegeBuild(grid,available,invoke);
            // Each harbour carries one more ship, shown like the fortress's wagon.
            const quay = nautic && grid.querySelector('[data-build="Harbour"]');
            if (quay) {
                const bonus = element("i","","fortress-bonus ship-bonus");
                bonus.setAttribute("aria-hidden","true");
                bonus.append(element("i","","ship-art"));
                quay.append(bonus);
                quay.dataset.tip = (quay.dataset.tip || quay.textContent) + " · +1 " + sea("ship");
                quay.setAttribute("aria-label",quay.dataset.tip);
            }
            // A ship is laid down in the yard itself. Here it only shows what the yard is for.
            if (nautic) {
                const yard = [...available].find(c => c.startsWith("ship:")).slice(5), why = yard[0] === "!" ? obstacle(+yard[1]) : "";
                const button = element("button");
                button.type = "button";
                button.dataset.build = "Ship";
                button.dataset.cost = "12,0,3";
                button.dataset.tip = sea("ship") + " · " + (why || sea("about"));
                button.setAttribute("aria-label",button.dataset.tip);
                button.setAttribute("aria-disabled","true");
                button.append(sprite(sheets,26,2), element("span",sea("ship")));
                grid.append(button);
            }
            // At sea the grey buttons say enough; the reason is in their hint.
            info.textContent = nautic ? "" : [...notices].join(" · ");
            info.setAttribute("aria-live","polite");
            if (grid.dataset.advice) grid.querySelector(".jost-target")?.scrollIntoView({block:"nearest",inline:"nearest"});
        }
        let advisedTab;
        for (const [label, choices] of groups) {
            const tab = element("button",label);
            tab.dataset.choices = choices;
            // A guard hut is also in Basics. Prefer its Military page.
            if (grid.dataset.advice && choices.split(" ").includes(grid.dataset.advice)) advisedTab = tab;
            if (choices.split(" ").some(key => projects.has(key))) tab.classList.add("project-tab");
            if (choices.startsWith("Harbour")) {
                tab.classList.add("sea-tab");
                tab.prepend(seaIcon("anchor"));
            }
            tab.onclick = () => open(tab);
            tabs.append(tab);
        }
        tabs.hidden = mine;
        panel.replaceChildren(header,tabs,grid,info);
        // Touch has no hover: say once how to reach the descriptions (A6).
        if (document.documentElement.classList.contains("touch-ui"))
            panel.append(element("p",t("Gebäude gedrückt halten: Beschreibung","Press and hold a building to see what it does"),"build-touch-note"));
        // A plot by the sea carries the anchor on the map: that is what it is opened for.
        const initial = advisedTab ?? tabs.querySelector(".sea-tab") ?? (!large ? tabs.firstChild : available.has("frontier") ? [...tabs.children].find(tab => tab.dataset.choices.includes("TrainingArena")) : tabs.querySelector(".project-tab") ?? tabs.children[1]);
        open(initial);
        panel.scrollTop = 0;
        (mine ? grid.querySelector(".survey-match") ?? grid.firstChild : initial).focus({preventScroll:true});
    });
}

export const explanations = {
    Hut:["Sichert die Grenze mit einer kleinen Besatzung","Secures the border with a small garrison"],
    Tower:["Verteidigt das Gebiet und entsendet Patrouillen","Defends territory and sends patrols"],
    Fortress:["Stärkster Grenzposten mit grosser Besatzung","Stronghold for a large garrison"],
    TrainingArena:["Trainiert zwei Ritter aus verschiedenen Garnisonen","Trains two knights from different garrisons"],
    Flag:["Verknüpft Wege und dient als Warenübergabe","Connects roads and transfers goods"],
    Stonecutter:["Gewinnt Bausteine aus nahen Felsen","Cuts building stone from nearby rocks"],
    Lumberjack:["Fällt Bäume in der Umgebung","Fells nearby trees"],
    Forester:["Pflanzt junge Bäume auf freien Flächen","Plants saplings in open spaces"],
    Fisher:["Fängt Fische an nahen Ufern","Catches fish along nearby shores"],
    Mill:["Mahlt Korn zu Mehl","Grinds grain into flour"],
    Residence:["Ermöglicht einen fortgeschrittenen Träger","Supports one advanced carrier"],
    Stock:["Lagert Waren und verfügbare Arbeitskräfte","Stores goods and houses workers"],
    Farm:["Sät und erntet Korn auf freien Flächen","Sows and harvests grain on open ground"],
    PigFarm:["Füttert Schweine mit Korn","Feeds grain to pigs"],
    Butcher:["Verarbeitet Schweine zu Fleisch","Turns pigs into meat"],
    Baker:["Backt Brot aus Mehl","Bakes bread from flour"],
    Brewery:["Braut Bier für Wirtshaus und Garnisonen","Brews beer for the tavern and garrisons"],
    Tavern:["Nach einem Bier arbeiten die Gäste schneller","Guests work faster after a beer"],
    Merchant:["Schickt bis zu sechs Waren an Verbündete","Sends up to six goods to allies"],
    Harbour:["Lagert 48 Waren und belädt Schiffe","Stores 48 goods and loads ships"],
    Shipyard:["Baut Schiffe aus Brettern und Stahl","Builds ships from planks and steel"],
    Bowyer:["Liefert Bögen und Pfeilbündel an angeschlossene Schützentürme","Supplies bows and arrow bundles to connected archer towers"],
    Sawmill:["Sägt Baumstämme zu Brettern","Saws logs into planks"],
    SteelSmelter:["Verhüttet Eisenerz mit Kohle zu Stahl","Smelts iron ore with coal to make steel"],
    GoldSmelter:["Verhüttet Golderz mit Kohle zu Gold","Smelts gold ore with coal to make gold bars"],
    WeaponSmith:["Versorgt die Ritter mit Ausrüstung","Produces equipment for knights"],
    StoneMine:["Gewinnt Stein im Gebirge","Extracts stone in the mountains"],
    CoalMine:["Fördert Kohle für Hütten und Schmieden","Mines coal for smelters and smithies"],
    GoldMine:["Fördert Golderz für die Goldschmelze","Mines ore for the gold smelter"],
    IronMine:["Fördert Eisenerz für die Stahlhütte","Mines ore for the steel mill"]
};

const labels = {
    BuildCastle:["Hauptburg errichten","Build castle"], BuildMine:["Minen anzeigen","Choose mine"],
    BuildSmall:["Kleiner Bauplatz","Small building site"], BuildLarge:["Grosser Bauplatz","Large building site"],
    BuildFlag:["Fahne setzen","Place flag"], BuildRoad:["Weg bauen","Build road"],
    BuildInactive:["Hier ist kein Bau möglich","Cannot build here"], Destroy:["Abreissen","Demolish"],
    DestroyRoad:["Weg entfernen","Remove road"],
    Map:["Karte","Map"], Stats:["Siedlung","Settlement"], Sett:["Siedlung","Settlement"],
    Pause:["Pause","Pause"], Play:["Normales Tempo","Normal speed"], Fast:["Vorspulen ×8 · Tab","Fast forward ×8 · Tab"],
    Messages:["Nachrichten","Messages"], Return:["Zurück","Return"],
    ShowOptions:["Einstellungen","Settings"], CloseBox:["Schliessen · Esc","Close · Esc"],
    Supplies:["Vorräte","Supplies"], Skill:["KI-Stärke","AI skill"],
    AddPlayer:["Gegner hinzufügen","Add opponent"],
    RemovePlayer:["Gegner entfernen","Remove opponent"],
    Start:["Spiel starten","Start game"], GameType:["Spielmodus wechseln","Change game mode"],
    Increase:["Erhöhen","Increase"], Decrease:["Verringern","Decrease"], MapSize:["Kartengrösse","Map size"],
    OptionsMusic:["Musik umschalten","Toggle music"], OptionsSfx:["Klangeffekte umschalten","Toggle sound effects"],
    OptionsFullscreen:["Vollbild · F11","Fullscreen · F11"], OptionsVolumeMinus:["Leiser","Volume down"],
    OptionsVolumePlus:["Lauter","Volume up"], OptionsLanguageNext:["Nächste Sprache","Next language"],
    OptionsLanguagePrevious:["Vorherige Sprache","Previous language"], ShowExtendedOptions:["Weitere Einstellungen","More settings"],
    ShowScrollOptions:["Kamerasteuerung","Camera controls"], ShowSettlerMenu:["Siedlung","Settlement"],
    ShowStatMenu:["Siedlung","Settlement"], ShowSave:["Spiel speichern · F5","Save game · F5"],
    ShowQuit:["Spiel beenden","Quit game"], Save:["Speichern","Save"], NewName:["Neuer Name","New name"],
    PromoteCarrier:["Träger befördern","Promote carrier"], SendGeologist:["Geologen schicken","Send geologist"],
    SendPatrol:["Patrouille entsenden","Send patrol"], TrainKnights:["Ritter ausbilden","Train knights"],
    ShowCastleResources:["Warenbestand","Stock"],
    ShowResourceDirections:["Lagerregeln","Warehouse policies"], Next:["Weiter","Next"],
    BuildingStatsFlip:["Weitere Gebäude","More buildings"], CloseMessage:["Nachricht schliessen","Close message"],
    Demolish:["Abreissen","Demolish"], StartAttack:["Angriff starten","Launch attack"],
    MergePaths:["Nachbarweg verbinden","Connect nearby road"], IncreaseCastleKnights:["Mehr Ritter","More knights"],
    DecreaseCastleKnights:["Weniger Ritter","Fewer knights"],
    ShowFoodDistribution:["Essen auf Minen verteilen","Allocate food to mines"],
    ShowTransportPriorities:["Transportreihenfolge ändern","Set transport priorities"],
    new:["Eigene Karte und Mitspieler wählen","Choose map and players"],
    missions:["Vorgegebene Szenarien spielen","Play a scenario"], load:["Lokalen Spielstand öffnen","Open a local save"],
    tutorial:["Grundlagen lernen","Learn the basics"], options:["Ton, Sprache und Anzeige","Audio, language and display"]
};

// Programmatic focus enables Enter immediately without covering the next menu item.
let silentFocus;
export function focusWithoutHint(target) {
    silentFocus = target;
    try { target.focus({preventScroll:true}); }
    finally { silentFocus = null; }
}

export function installHints(canvas, stage, point, invoke, t) {
    const tip = element("div","","game-hint");
    tip.id = "game-hint";
    tip.setAttribute("role","tooltip");
    tip.hidden = true;
    document.body.append(tip);
    let timer, owner;
    function hide() {
        clearTimeout(timer);
        tip.hidden = true;
        if (tip.parentElement?.classList.contains("build-info")) {
            const info = tip.parentElement;
            document.body.append(tip);
            info.textContent = info.dataset.notices;
            tip.classList.remove("inline-hint");
        }
        if (owner?.getAttribute("aria-describedby") === tip.id) owner.removeAttribute("aria-describedby");
        owner = null;
    }
    function show(target, x, y, capturedKey = "") {
        // The portrait zoom is the preview. Its accessible name stays off the artwork.
        if (!target.isConnected || target.closest("[hidden], .avatar-picker, #front-menu > [data-menu=profile]")) return;
        const world = target === canvas;
        const key = world ? capturedKey || invoke("TooltipKey",...point({clientX:x,clientY:y})).replace(/Starred$/,"")
            : target.dataset.action || target.dataset.menu || "";
        const knight = key.startsWith("knight:") ? knightTip(t, Number(key.slice(7))) : "";
        const bar = /^(Supplies|Skill):(\d+)$/.exec(key);
        const [,post,zone] = key.startsWith("post:") ? key.split(":") : [];
        const postHint = post && garrisonZones[zone]
            ? t(...types[post].slice(2)) + " · " + t("Besetzt","Garrisoned") + " ⚑ " + t(...garrisonZones[zone]) : "";
        const pair = key.startsWith("job:") ? jobLabels[Number(key.slice(4))]
            : key.startsWith("good:") ? goods[Number(key.slice(5))]
            : explanations[target.dataset.build] || labels[key] || types[key]?.slice(2);
        const text = bar ? t(...labels[bar[1]]) + " · " + bar[2] + "/40" : knight || target.dataset.tip || target.dataset.hint || postHint || (pair && t(...pair)) || (world ? "" :
            target.getAttribute("aria-label") || target.title || target.textContent.trim());
        if (!text || target.title || target.closest("#game-hud")) return;
        if (!world) {
            const box = target.getBoundingClientRect();
            x = box.left + box.width / 2;
            y = box.bottom;
        }
        tip.textContent = text;
        if (target.dataset.cost) tip.append(" ",buildCost(target.dataset.cost.split(","),t));
        tip.hidden = false;
        const info = target.closest(".construction")?.querySelector(".build-info");
        if (info) {
            info.dataset.notices = info.textContent;
            tip.classList.add("inline-hint");
            tip.style.removeProperty("left");
            tip.style.removeProperty("top");
            info.replaceChildren(tip);
        } else {
            (document.fullscreenElement || document.body).append(tip);
            tip.style.left = Math.max(6,Math.min(x+14,innerWidth-tip.offsetWidth-8))+"px";
            const above = (world ? y : target.getBoundingClientRect().top) - tip.offsetHeight - 10;
            const top = y + tip.offsetHeight + 26 > innerHeight ||
                (target.closest(".roster,.bow-roster,.ship-orders") && above >= 6) ? above : y + 14;
            tip.style.top = Math.max(6, top) + "px";
        }
        if (!world && !target.hasAttribute("aria-describedby")) {
            target.setAttribute("aria-describedby",tip.id);
            owner = target;
        }
        return true;
    }
    // A tap exposes the same rank on touch without intercepting a scroll.
    // The same tap shows the hint of a plain text with a hint (gold, posts),
    // which has no hover on touch (A6).
    document.addEventListener("click", event => {
        const item = event.target.closest("[data-knight], .army-gold[data-tip], .post-heading [data-tip], .tavern-guests [data-tip], .bow-info[data-tip], .catch-gauge[data-tip], .bow-roster [data-tip], .info-mark[data-tip]");
        if (!item) return;
        hide();
        if (show(item)) timer = setTimeout(hide, item.matches(".bow-info,.info-mark") ? 10000 : 2600);
    });
    // Building buttons act on a tap, so on touch a long press shows their
    // description in the menu's info line instead (A6). The click that ends
    // the press is swallowed, so holding never builds. The text stays until
    // the next touch: Safari reports every tremble of the finger as a move.
    // The round orders of a ship, which have no words on them, do the same.
    const HELD = ".construction [data-build],.ship-orders button[data-order]";
    let press = 0, held = null, swallow = false;
    const cancelPress = () => { clearTimeout(press); press = 0; };
    document.addEventListener("pointerdown", event => {
        cancelPress();
        held = null;
        swallow = false;
        const button = event.pointerType !== "mouse" && event.target.closest(HELD);
        if (!button) return;
        const startX = event.clientX, startY = event.clientY;
        const moved = e => { if (Math.hypot(e.clientX - startX, e.clientY - startY) > 16) cancelPress(); };
        document.addEventListener("pointermove", moved, {passive:true});
        const done = () => {
            for (const type of ["pointerup","pointercancel"]) document.removeEventListener(type, done);
            document.removeEventListener("pointermove", moved);
        };
        for (const type of ["pointerup","pointercancel"]) document.addEventListener(type, done);
        press = setTimeout(() => {
            press = 0;
            hide();
            if (show(button)) { held = button; swallow = true; }
        }, 480);
    }, {passive:true});
    for (const type of ["pointerup", "pointercancel", "scroll"]) document.addEventListener(type, cancelPress, {capture:true, passive:true});
    window.addEventListener("click", event => {
        if (!swallow || !event.target.closest?.(".construction,.ship-orders")) return;
        swallow = false;
        event.preventDefault();
        event.stopImmediatePropagation();
    }, true);
    document.addEventListener("contextmenu", event => {
        if (event.target.closest?.(HELD) && matchMedia("(pointer: coarse)").matches) event.preventDefault();
    });
    document.addEventListener("pointermove", e => {
        if (held && e.pointerType !== "mouse") return;
        hide();
        if (e.buttons || e.pointerType === "touch") return;
        const target = e.target === canvas ? canvas : e.target.closest("button,input,[data-tip]");
        if (target === canvas) {
            timer = setTimeout(() => {
                const hit = invoke("TooltipKey",...point(e));
                if (hit.startsWith("knight:")) show(canvas,e.clientX,e.clientY,hit);
                else timer = setTimeout(()=>show(canvas,e.clientX,e.clientY),270);
            },80);
        } else if (target) timer = setTimeout(()=>show(target,e.clientX,e.clientY),350);
    },{passive:true});
    document.addEventListener("focusin",e=>{
        // Lifting the finger after a long press focuses the held button.
        if (held?.contains(e.target)) return;
        hide();
        if (e.target === silentFocus || !e.target.matches("button:focus-visible,input:focus-visible,[data-knight]:focus-visible,.catch-gauge:focus-visible,.bow-roster [data-tip]:focus-visible,.tavern-guests [data-tip]:focus-visible")) return;
        const box = e.target.getBoundingClientRect();
        timer = setTimeout(()=>show(e.target,box.left+box.width/2,box.bottom),500);
    });
    for (const event of ["pointerdown","keydown","wheel","scroll","focusout","fullscreenchange"])
        document.addEventListener(event,e => { if (!(held && ["focusout","scroll"].includes(e.type))) hide(); },true);
    window.addEventListener("blur",hide);
    // Lifting a finger also sends pointerleave on the document. Leave
    // the timed hint up so the player can read it after lifting.
    document.documentElement.addEventListener("pointerleave",e => {
        if (e.pointerType !== "touch") hide();
    });
    return (x,y,hit) => {
        hide();
        if (!show(canvas,x,y,hit)) return false;
        timer = setTimeout(hide, 2600);
        return true;
    };
}

export const knightRanks = [
    ["Auszubildender","Trainee"], ["Knappe","Squire"], ["Ritter","Knight"],
    ["Veteran","Veteran"], ["Elite","Elite"]
];

export function guardOccupancy(present, capacity) {
    const count = element("bdi",present + " / " + capacity,"guard-occupancy");
    count.dir = "ltr";
    return count;
}

export function knightTip(t, index) {
    return knightRanks[index] ? t(...knightRanks[index]) + " · " + t("Stufe","Level") + " " + (index + 1) + "/5" : "";
}

export function knightImage(sheets, rank) {
    return sprite(sheets, rank < 0 ? 14 : 15, 19 + Math.abs(rank));
}

export function knightPortrait(sheets, t, rank) {
    const item = document.createElement("span");
    const level = Math.abs(rank);
    item.append(knightImage(sheets,rank));
    item.setAttribute("role","img");
    describeKnight(item, t, level-1);
    return item;
}

export function trainingPortrait(sheets, t, rank) {
    const item = knightPortrait(sheets,t,rank);
    item.classList.add("arena-away");
    const badge = sprite(sheets,0,3);
    badge.setAttribute("aria-hidden","true");
    item.append(badge);
    item.setAttribute("aria-label",item.dataset.tip + " · " + t("Trainingsarena","Training arena"));
    return item;
}

export function describeKnight(node, t, index) {
    node.tabIndex = 0;
    node.dataset.knight = String(index);
    node.dataset.tip = knightTip(t, index);
    node.setAttribute("aria-label",node.dataset.tip);
}

const civilianJobs = [
    ["Träger","Carrier"],["Seefahrer","Sailor"],["Planierer","Digger"],["Bauarbeiter","Builder"],null,
    ["Holzfäller","Woodcutter"],["Säger","Sawyer"],["Steinmetz","Mason"],["Förster","Forester"],
    ["Bergmann","Miner"],["Schmelzer","Smelter"],["Fischer","Fisher"],["Schweinezüchter","Pig farmer"],
    ["Metzger","Butcher"],["Bauer","Farmer"],["Müller","Miller"],["Bäcker","Baker"],
    null,null,["Waffenschmied","Weaponsmith"],
    ["Geologe","Geologist"],null
];
export const jobLabels = [...civilianJobs, ...knightRanks].filter((_,index) => index !== 4 && index !== 21);

function populationGroup(sheets, t, title, knights, showTotal = true) {
    const section = element("section","",knights ? "castle-army" : "civilian-jobs");
    const heading = element("h3",title);
    const total = showTotal ? element("strong") : null;
    if (total) heading.append(total);
    section.append(heading);
    const grid = knights ? section : element("div","","workforce");
    if (!knights) section.append(grid);
    const rows = [];
    (knights ? knightRanks : civilianJobs).forEach((job,i) => {
        if (!job) return;
        const row = element("div");
        const cell = knights ? 20 + i : i < 4 ? i : i - 1;
        const sheet = knights && i % 2 ? 14 : 15;
        const portrait = sprite(sheets,sheet,cell);
        const count = element("strong");
        row.dataset.tip = t(...job);
        row.append(portrait,element("span",row.dataset.tip),count);
        if (knights) describeKnight(row,t,i);
        grid.append(row);
        rows.push({i,cell,sheet,portrait,count,row});
    });
    function update(counts, offset = 0, alternates) {
        let sum = 0;
        for (const entry of rows) {
            const index = offset + entry.i;
            const value = counts[index];
            sum += value;
            if (entry.count.textContent !== String(value)) {
                entry.count.textContent = value;
                entry.row.classList.toggle("empty", value === 0);
            }
            // Only the settler statistics provide a representative per profession.
            if (alternates === undefined) continue;
            const sheet = (alternates & (1 << index)) ? 14 : 15;
            if (entry.sheet !== sheet) {
                const replacement = sprite(sheets,sheet,entry.cell);
                entry.portrait.replaceWith(replacement);
                entry.portrait = replacement;
                entry.sheet = sheet;
            }
        }
        if (total && total.textContent !== String(sum)) total.textContent = sum;
    }
    return {section,update};
}

export function archerReserveTitle() {
    return localText("Bogenschützen in Reserve","Archers in reserve","Arcieri di riserva","Archers en réserve","Arqueros en reserva","Boogschutters in reserve");
}

// The castle lists only unassigned archers. Settlers lists the whole realm.
export function archerGroup(reserve = false) {
    const section = element("section","","realm-archers");
    section.hidden = true;
    const name = localText("Bogenschützen","Archers","Arcieri","Archers","Arqueros","Boogschutters");
    const total = reserve ? null : element("strong"), heading = element("h3",reserve ? archerReserveTitle() : name);
    if (total) heading.append(total);
    section.append(heading);
    let last;
    function update(values) {
        const key = values.join();
        if (key === last) return;
        const [first,second,third,...color] = values;
        section.hidden = first < 0;
        if (section.hidden) return;
        if (last === undefined) for (let rank=0; rank<3; rank++) {
            const row = element("div");
            row.dataset.tip = name + " · " + (rank+1) + "/3";
            row.append(bowFace(0,"rgb(" + color.join(",") + ")",rank),element("span","★".repeat(rank+1)),element("strong"));
            section.append(row);
        }
        last = key;
        const ranks = [first,second,third];
        section.querySelectorAll("div > strong").forEach((node,rank) => {
            node.textContent = ranks[rank];
            node.parentElement.classList.toggle("empty",!ranks[rank]);
        });
        if (total) total.textContent = first + second + third;
    }
    return {section,update};
}

export function knightOverview(sheets, t, place = "realm") {
    return populationGroup(sheets, t, place === "realm" ? t("Ritter im Reich","Knights in the realm")
        : t("Ritter vor Ort","Knights here"), true, place !== "castle");
}

let workforce;
export function prepareWorkforce(menu, menus, sheets, t) {
    let panel = menus.querySelector("[data-hub="+menu+"]");
    if (!panel) {
        panel = element("section","","game-menu");
        panel.dataset.hub = menu;
        panel.setAttribute("role","dialog");
        menus.append(panel);
    }
    const header = element("header");
    const title = t("Siedler","Settlers");
    panel.setAttribute("aria-label",title);
    const close = element("button","×","hub-close");
    close.dataset.action = "CloseBox";
    close.setAttribute("aria-label",t("Schliessen","Close"));
    header.append(element("h2",title),close);
    const army = knightOverview(sheets,t);
    const civilians = populationGroup(sheets,t,t("Zivilisten","Civilians"),false);
    const footer = element("footer");
    const total=element("strong");
    const archers = archerGroup();
    workforce = {army,archers,civilians,total};
    footer.append(element("small",t("Gesamt","Total")),total);
    panel.replaceChildren(header,army.section,archers.section,civilians.section,footer);
    panel.scrollTop = 0;
}

export function workforceCounts(counts) {
    if (!counts.length) return;
    // Core profession IDs include retired jobs. Behind the knights follow the
    // archers of three ranks and the player's colour. The final two entries
    // hold the overall population and a portrait bit mask.
    const alternates = counts[counts.length - 1];
    workforce.army.update(counts,civilianJobs.length,alternates);
    workforce.archers.update(Array.from(counts.slice(-8,-2)));
    workforce.civilians.update(counts,0,alternates);
    const total = String(counts[counts.length - 2]);
    if (workforce.total.textContent !== total) workforce.total.textContent = total;
}

export const glyphs = {
    merge: "M2 19h3l7-6 7 6h3M12 13V3l8 3-8 3",
    game: "M3 4h18v3H3zM3 10.5h18v3H3zM3 17h18v3H3z",
    sites: "M12 3 2 8l10 5 10-5-10-5ZM2 12l10 5 10-5M2 16l10 5 10-5",
    trash: "M9 3h6l1 2h4v2H4V5h4zM6 9h12l-1 12H7zM9 11v8h1.5v-8zM13.5 11v8H15v-8z",
    pause: "M5 4h5v16H5zM14 4h5v16h-5z",
    play: "M6 3v18l15-9z",
    fast: "M2 4v16l10-8zM12 4v16l10-8z"
};

export function menuGlyph(icon) {
    const svg = document.createElementNS("http://www.w3.org/2000/svg","svg");
    svg.setAttribute("viewBox","0 0 24 24");
    svg.setAttribute("aria-hidden","true");
    const path = document.createElementNS(svg.namespaceURI,"path");
    path.setAttribute("d", glyphs[icon]);
    svg.append(path);
    return svg;
}
