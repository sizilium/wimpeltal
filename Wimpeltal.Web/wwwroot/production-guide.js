import { localText } from "./locales.js";
import { backButton } from "./menu-back.js";
import { types, sprite, goodIcon, breweryOutput, militaryBeerHint } from "./construction.js";
import { goods } from "./distribution.js";
import { bowName } from "./bow-goods.js";
import { archerPortrait } from "./archery.js";
import { browserText as t } from "./language.js";
import { sea } from "./sea-words.js";

const preference = "wimpeltal.productionGuideSeen";
let seen = false;
try { seen = localStorage.getItem(preference) === "1"; } catch {}

function local(...labels) {
    return localText(...labels);
}
export function guideTitle() {
    return local("Produktionsketten","Production chains","Filiere produttive","Chaînes de production","Cadenas de producción","Productieketens");
}

// One network, including shared consumers and suppliers. Buildings carry a
// badge for their output. A branch never duplicates a producer.
const nodes = [
    ["Forester",0,0], ["Lumberjack",1,0,6], ["Sawmill",2,0,7], ["construction",3,0],
    ["stone",4,0], ["Stonecutter",5,0], ["garrison",6,0],
    ["Farm",0,3,3], ["Mill",1,2,4], ["Baker",2,2,5],
    ["PigFarm",1,3,1], ["Butcher",2,3,2], ["Fisher",2,1,0],
    ["Brewery",1,4,26], ["beer",2,4], ["Tavern",3,4],
    ["food",3,2], ["StoneMine",4,1], ["GoldMine",4,2,13],
    ["CoalMine",4,3,12], ["IronMine",4,4,10],
    ["GoldSmelter",5,2,14], ["SteelSmelter",5,4,11],
    ["WeaponSmith",6,4,24,25], ["knights",6,2]
];
const connections = [
    ["Forester","Lumberjack"], ["Lumberjack","Sawmill"], ["Sawmill","construction"],
    ["Stonecutter","stone"], ["StoneMine","stone"], ["stone","construction"],
    ["Farm","Mill"], ["Mill","Baker"], ["Farm","PigFarm"], ["PigFarm","Butcher"],
    ["Farm","Brewery"], ["Brewery","beer"], ["beer","Tavern"], ["beer","garrison"],
    ["Fisher","food"], ["Baker","food"], ["Butcher","food"],
    ["food","StoneMine"], ["food","GoldMine"], ["food","CoalMine"], ["food","IronMine"],
    ["CoalMine","GoldSmelter"], ["GoldMine","GoldSmelter"], ["GoldSmelter","garrison"],
    ["IronMine","SteelSmelter"], ["CoalMine","SteelSmelter"], ["CoalMine","WeaponSmith"],
    ["SteelSmelter","WeaponSmith"], ["WeaponSmith","knights"], ["knights","garrison"],
    ["Lumberjack","Bowyer"], ["SteelSmelter","Bowyer"], ["Bowyer","archers"], ["archers","garrison"]
];

function el(tag, text) {
    const node = document.createElement(tag);
    if (text) node.textContent = text;
    return node;
}

// A row of its own below, only in worlds with ships.
const seaNodes = [["seaGoods",2,5.3], ["Shipyard",3,5.3], ["ship",4,5.3], ["Harbour",5,5.3]];
const seaRoutes = [["Sawmill","seaGoods"], ["SteelSmelter","seaGoods"], ["seaGoods","Shipyard"], ["Shipyard","ship"], ["ship","Harbour"]];

function graph(sheets, viewport, mission, onOverview, ships) {
    const board = el("div"), space = el("div");
    // The setup picker uses negative map sizes for free games. In play the
    // mission comes from the current world, never the campaign bookmark.
    const root = document.documentElement;
    const bows = root.classList.contains("multiplayer")
        ? Number(root.dataset.ruleset ?? 1) >= 15 : !(mission > 0 && mission < 6);
    const width = bows ? 1370 : 1210, height = ships ? 770 : bows ? 640 : 620;
    let portrait = false;
    board.className = "chain-board";
    board.style.setProperty("--chain-width", width+"px");
    board.style.setProperty("--chain-height", height+"px");
    space.append(board);
    viewport.append(space);
    const ns = "http://www.w3.org/2000/svg";
    const lines = document.createElementNS(ns,"svg");
    lines.setAttribute("width",width);
    lines.setAttribute("height",height);
    lines.setAttribute("aria-hidden","true");
    // Finish curves with a straight shaft so the arrowhead always points
    // squarely into the node. The stroke stops inside the solid triangle.
    lines.innerHTML = '<defs><marker id="flow-tip" markerUnits="userSpaceOnUse" viewBox="0 0 10 10" refX="2" refY="5" markerWidth="10" markerHeight="10" orient="auto"><path fill="#f5c475" d="M0 0 L10 5 L0 10 Z"/></marker></defs>';
    board.append(lines);
    const sites = new Map();
    const hubs = {
        construction:[t("Bauen","Construction"),[5,0]],
        stone:[t(...goods[9]),[9,9]],
        beer:[t(...goods[26])],
        food:[t("Nahrung","Food"),[9,0],[9,2],[9,5]],
        knights:[t("Ritter","Knights"),[15,22]],
        archers:[local("Bogenschützen","Archers","Arcieri","Archers","Arqueros","Boogschutters")],
        garrison:[t("Militär","Military"),[18,0],[0,2],[0,1]],
        seaGoods:[t(...goods[7]) + " + " + t(...goods[11])],
        ship:[sea("ship"),[26,2]]
    };
    const visible = [...nodes, ...(bows ? [["Bowyer",7,2,28,29], ["archers",7,0]] : []), ...(ships ? seaNodes : [])];
    for (const [key,col,row,...products] of visible) {
        const x = 85 + col*170, y = 65 + row*120;
        const hub = hubs[key], type = types[key];
        const name = hub ? hub[0] : t(type[2],type[3]);
        const button = el("button"), art = el("span");
        button.dataset.chain = key;
        button.style.left = x+"px";
        button.style.top = y+"px";
        button.setAttribute("aria-pressed","false");
        if (hub) {
            button.className = "chain-hub";
            if (key === "beer") art.append(goodIcon(sheets,26));
            if (key === "seaGoods") art.append(goodIcon(sheets,7),goodIcon(sheets,11));
            if (key === "archers") art.append(archerPortrait());
            for (const [sheet,id] of hub.slice(1)) art.append(sprite(sheets,sheet,id));
        } else art.append(sprite(sheets,type[0],type[1]));
        for (const good of products) {
            const badge = el("i");
            badge.append(key === "Bowyer" ? sprite(sheets,24,good-27) : goodIcon(sheets,good));
            art.append(badge);
        }
        const caption = el("strong");
        // Give long compounds natural breaks on narrow portrait nodes.
        caption.textContent = name.replace(/^(Waffen|Schweine|Gold|Stein|Kohle|Eisen|Stahl|Bogen|[Tt]ransport)(?=schmiede|zucht|schmelze|mine|hütte|macherei|schützen|schiff|schip|skepp)/,"$1\u00ad");
        button.append(art,caption);
        if (products.length) button.append(el("small",key === "Brewery" ? breweryOutput(t) :
            products.map(g=>key === "Bowyer" ? bowName(t,g-27) : t(...goods[g])).join(" + ")));
        if (key === "Tavern") button.append(el("small",local("Arbeitsbonus","Work bonus","Bonus lavoro","Bonus de travail","Bono laboral","Werkbonus")));
        board.append(button);
        sites.set(key,{x,y,button,name});
    }

    const routes = [...connections, ...seaRoutes].filter(([from,to]) => sites.has(from) && sites.has(to));
    const edges = routes.map(([from,to]) => {
        const a = sites.get(from), b = sites.get(to);
        let d;
        // The two goods stand for their works. A line through the whole chart would only confuse.
        if (to === "seaGoods") d = "";
        else if (to === "Bowyer" && from === "Lumberjack") {
            // Logs bypass the sawmill. Keep this line above the construction chain.
            d = `M${a.x} ${a.y-51} Q${a.x} 6 ${a.x+12} 6 H1344 Q1364 6 1364 26 V${b.y-8} Q1364 ${b.y} 1356 ${b.y} H${b.x+79}`;
        } else if (to === "Bowyer") {
            // Leave a break under the beer route so the two supplies never join.
            d = `M${a.x} ${a.y+51} Q${a.x} 608 ${a.x+14} 608 H1187 M1201 608 H${b.x-20} Q${b.x} 608 ${b.x} 588 V${b.y+62}`;
        } else if (from === "beer" && to === "garrison" && bows) {
            d = `M${a.x} ${a.y+51} Q${a.x} 628 ${a.x+24} 628 H1174 Q1194 628 1194 608 V161 Q1194 145 1178 145 H1156 Q1140 145 1140 132 V${b.y+62}`;
        } else if (from === "beer" && to === "garrison") {
            // Run the temporary gold substitute outside the ore and arms paths.
            d = `M${a.x} ${a.y+51} Q${a.x} 607 ${a.x+12} 607 H1174 Q1194 607 1194 587 V${b.y+10} Q1194 ${b.y} 1187 ${b.y} H${b.x+79}`;
        } else if (a.x === b.x) {
            d = `M${a.x} ${a.y-51} V${b.y+62}`;
        } else if (from==="GoldSmelter") {
            d = `M${a.x} ${a.y-51} V${b.y+111} Q${a.x} ${b.y+85} ${a.x+26} ${b.y+85} H${b.x-54} Q${b.x-28} ${b.y+85} ${b.x-28} ${b.y+69} V${b.y+62}`;
        } else if (to==="WeaponSmith" && from==="CoalMine") {
            const x = b.x - 28, y = b.y + Math.sign(a.y-b.y)*62;
            d = `M${a.x+68} ${a.y} H${x-24} Q${x} ${a.y} ${x} ${a.y+Math.sign(y-a.y)*24} V${y}`;
        } else {
            const sign = Math.sign(b.x-a.x), mid = (a.x+b.x)/2 - sign * 3;
            const outgoing = routes.filter(r=>r[0]===from && r[1]!=="Bowyer" && r[1]!=="seaGoods" && !(from==="beer" && r[1]==="garrison"));
            const incoming = routes.filter(r=>r[1]===to && sites.get(r[0]).x!==b.x);
            function port(group, key, axis) {
                group.sort((u,v)=>sites.get(u[axis]).y-sites.get(v[axis]).y);
                return (group.findIndex(r=>r[axis]===key)-(group.length-1)/2)*20;
            }
            const y1 = a.y + (from==="food" ? Math.sign(b.y-a.y)*20 : port(outgoing,to,1));
            const y2 = b.y + (to === "construction" || to === "garrison" ? 0 : port(incoming,from,0));
            const end = b.x - 79 * sign;
            const bend = Math.sign(y2-y1) * Math.min(14, Math.abs(y2-y1)/2);
            d = `M${a.x+68*sign} ${y1}`;
            if (Math.abs(y1-y2) <= 24) {
                d += ` C${mid} ${y1} ${mid} ${y2} ${end-2*sign} ${y2}`;
            } else {
                d += ` Q${mid} ${y1} ${mid} ${y1+bend} V${y2-bend} Q${mid} ${y2} ${end-2*sign} ${y2}`;
            }
            d += ` H${end}`;
        }
        const path = document.createElementNS(ns,"path");
        path.setAttribute("d",d);
        path.setAttribute("marker-end","url(#flow-tip)");
        lines.append(path);
        return {from,to,path};
    });
    let selected;
    function select(key) {
        selected = key === selected ? null : key;
        const related = new Set([selected]);
        // Trace inputs and outputs separately. Following an output back into
        // a sibling branch would incorrectly light the entire network.
        function trace(node, reverse) {
            for (const {from,to} of edges) {
                if ((reverse ? to : from) !== node) continue;
                const next = reverse ? from : to;
                if (!related.has(next)) { related.add(next); trace(next,reverse); }
            }
        }
        trace(selected,true);
        trace(selected,false);
        for (const [id,{button}] of sites) {
            button.setAttribute("aria-pressed", String(selected === id));
            button.classList.toggle("quiet",!!selected && !related.has(id));
        }
        for (const {from,to,path} of edges)
            path.classList.toggle("quiet",!!selected && !(related.has(from) && related.has(to)));
        // The second tap on the sawmill, empty space and the overview
        // button all reveal the same network. Introduce it only once.
        if (!selected && onOverview) {
            onOverview();
            onOverview = null;
        }
    }
    for (const [id,{button,name}] of sites) {
        button.onclick = () => {
            select(id);
            if (selected && zoom < .8) {
                scale(1.05);
                viewport.scrollLeft = button.offsetLeft * zoom - viewport.clientWidth / 2;
                viewport.scrollTop = button.offsetTop * zoom - viewport.clientHeight / 2;
            }
        };
        const inputs = edges.filter(e=>e.to===id).map(e=>sites.get(e.from).name);
        if (id === "garrison" || id === "beer")
            button.title = militaryBeerHint(t);
        else if (id === "Brewery") button.title = "1 "+t(...goods[3])+" → "+breweryOutput(t);
        else if (id === "Bowyer") button.title = t(...goods[6])+" + "+t(...goods[11])+" → "+bowName(t,1)+
            "\n"+t(...goods[6])+" → 3\u00a0"+bowName(t,2);
        else if (inputs.length) button.title = inputs.join(id==="food" ? " / " : " + ")+" → "+name;
    }
    board.onclick = e => { if (!e.target.closest("button")) select(null); };

    let zoom = 1, fit = true;
    function scale(value, centerX = viewport.clientWidth/2, centerY = viewport.clientHeight/2) {
        const w = portrait ? height : width, h = portrait ? width : height;
        const min = Math.min(viewport.clientWidth/w,viewport.clientHeight/h);
        if (min <= 0) return;
        const previous = zoom;
        // Read before resizing. Shrinking a scrollable surface clamps both axes.
        const left = viewport.scrollLeft, top = viewport.scrollTop;
        const offsetX = Math.max(0,(viewport.clientWidth-space.offsetWidth)/2);
        const offsetY = Math.max(0,(viewport.clientHeight-space.offsetHeight)/2);
        zoom = Math.max(min,Math.min(1.65,value));
        fit = zoom === min;
        board.style.transform = "scale("+zoom+")";
        space.style.width = Math.round(w*zoom)+"px";
        space.style.height = Math.round(h*zoom)+"px";
        viewport.scrollLeft = (left+centerX-offsetX)*zoom/previous - centerX;
        viewport.scrollTop = (top+centerY-offsetY)*zoom/previous - centerY;
    }
    const resize = new ResizeObserver(()=>{
        const tall = viewport.clientHeight > viewport.clientWidth;
        if (portrait !== tall) {
            portrait = tall;
            board.classList.toggle("tall",portrait);
            for (const {button,x,y} of sites.values()) {
                button.style.left = (portrait ? y : x)+"px";
                button.style.top = (portrait ? x : y)+"px";
            }
            fit = true;
        }
        scale(fit ? 0 : zoom);
    });
    resize.observe(viewport);
    let drag;
    viewport.onpointerdown = e => {
        if (e.pointerType !== "mouse" || e.button !== 0 || e.target.closest("button")) return;
        drag = {x:e.clientX,y:e.clientY,left:viewport.scrollLeft,top:viewport.scrollTop};
        viewport.setPointerCapture(e.pointerId);
    };
    viewport.onpointermove = e => {
        if (!drag) return;
        const dx = drag.x - e.clientX, dy = drag.y - e.clientY;
        if (Math.hypot(dx,dy) > 4) drag.moved = true;
        viewport.scrollLeft = drag.left + dx;
        viewport.scrollTop = drag.top + dy;
    };
    viewport.onpointerup = () => { if (drag && !drag.moved) select(null); };
    viewport.onlostpointercapture = () => { drag = null; };
    let fingers;
    function pinch([a,b]) {
        const r = viewport.getBoundingClientRect();
        return {
            x:(a.clientX+b.clientX)/2-r.left,
            y:(a.clientY+b.clientY)/2-r.top,
            distance:Math.max(1,Math.hypot(a.clientX-b.clientX,a.clientY-b.clientY))
        };
    }
    viewport.addEventListener("touchstart", e => {
        fingers = e.touches.length===2 ? pinch(e.touches) : null;
    },{passive:true});
    viewport.addEventListener("touchmove", e => {
        if (!fingers || e.touches.length!==2) return;
        e.preventDefault();
        const next = pinch(e.touches);
        scale(zoom*next.distance/fingers.distance,fingers.x,fingers.y);
        viewport.scrollLeft += fingers.x-next.x;
        viewport.scrollTop += fingers.y-next.y;
        fingers = next;
    },{passive:false});
    return {
        select,
        zoom(dir) {
            if (!dir) select(null);
            scale(dir ? zoom * (dir>0 ? 1.55 : 1/1.55) : 0);
        },
        destroy:()=>resize.disconnect()
    };
}

export function showGuide(sheets, startGame, mission = 0, tutorial = false, ships = false) {
    if (startGame && seen) return startGame();
    if (document.getElementById("production-guide")) return;
    const origin = document.activeElement;
    const dialog = el("dialog");
    dialog.id = "production-guide";
    dialog.setAttribute("aria-labelledby", "guide-heading");
    dialog.setAttribute("aria-modal", "true");
    const header = el("header"), title = el("h2", guideTitle());
    title.id = "guide-heading";
    const close = el("button","×");
    close.setAttribute("aria-label",t("Schliessen","Close"));
    const controls = el("nav"), viewport = el("div");
    viewport.className = "chain-viewport";
    const tip = tutorial ? el("p") : null;
    const diagram = graph(sheets, viewport, mission, tip && (() => {
        tip.dataset.lesson = "outlook";
        tip.querySelector("span").textContent = local(
            "Aus Korn wird Brot für die Bergleute. Aus ihrem Erz wird später Stahl für deine Schmiede.",
            "Your grain becomes bread for the miners. Their ore becomes steel for your smiths.",
            "Con il grano fai il pane per i minatori. Dal minerale che estraggono ricaverai acciaio per i tuoi fabbri.",
            "Le blé donne du pain pour les mineurs. Leur minerai donnera de l’acier pour tes forgerons.",
            "Con el trigo haces pan para los mineros. Con el mineral que extraen harás acero para tus herreros.",
            "Van graan bak je brood voor de mijnwerkers. Van hun erts maak je later staal voor je smeden.");
    }), ships);
    const labels = [
        local("Verkleinern","Zoom out","Riduci","Réduire","Alejar","Uitzoomen"),
        local("Übersicht","Overview","Panoramica","Vue d’ensemble","Vista general","Overzicht"),
        local("Vergrössern","Zoom in","Ingrandisci","Agrandir","Acercar","Inzoomen")
    ];
    ["−","⛶","+"].forEach((symbol,i)=>{
        const button = el("button",symbol);
        button.title = labels[i];
        button.setAttribute("aria-label",labels[i]);
        button.onclick = () => diagram.zoom(i-1);
        controls.append(button);
    });
    const footer = el("footer");
    const done = el("button",startGame ? t("Spiel starten","Start game") : t("Schliessen","Close"));
    footer.append(controls,done);
    const first = startGame ? close : backButton(dismiss);
    if (!startGame) header.append(first);
    header.append(title,close);
    dialog.append(header);
    if (tip) {
        tip.append(el("span",local(
            "Die Pfeile zeigen, wer wen beliefert. Fehlen Bretter, prüfe den Weg vom Holzfäller zum Sägewerk.",
            "Arrows show who supplies whom. If you run out of planks, check the road from the woodcutter to the sawmill.",
            "Le frecce indicano chi rifornisce chi. Se mancano assi, controlla la strada dal boscaiolo alla segheria.",
            "Les flèches indiquent qui livre à qui. Si tu manques de planches, vérifie le chemin du bûcheron à la scierie.",
            "Las flechas indican quién abastece a quién. Si faltan tablones, revisa el camino del leñador al aserradero.",
            "De pijlen laten zien wie aan wie levert. Controleer bij een tekort aan planken de weg van de houthakker naar de zagerij.")));
        tip.id = "chain-tip";
        tip.dataset.lesson = "chains";
        tip.setAttribute("aria-live","polite");
        dialog.setAttribute("aria-describedby",tip.id);
        dialog.append(tip);
        diagram.select("Sawmill");
    }
    dialog.append(viewport,footer);
    const setup = startGame && document.querySelector("#touch-setup");
    if (setup) setup.classList.add("behind-guide");
    document.querySelector("#stage").append(dialog);
    // A modal guide must not block the recovery controls or continue into
    // a new game after a fatal error.
    function teardown() {
        window.removeEventListener("wimpeltal-boot-error", teardown);
        if (setup) setup.classList.remove("behind-guide");
        diagram.destroy();
        dialog.close?.();
        dialog.remove();
    }
    window.addEventListener("wimpeltal-boot-error", teardown);
    function dismiss() {
        if (!dialog.isConnected) return;
        seen = true;
        try { localStorage.setItem(preference,"1"); } catch {}
        teardown();
        if (startGame) startGame();
        else origin?.focus({preventScroll:true});
    }
    close.onclick = done.onclick = dismiss;
    dialog.oncancel = event => { event.preventDefault(); dismiss(); };
    dialog.onkeydown = event => {
        if (event.key === "Escape") {
            event.preventDefault();
            dismiss();
        } else if (event.key === "Tab") {
            if (event.shiftKey && event.target === first) { event.preventDefault(); done.focus(); }
            if (!event.shiftKey && event.target === done) { event.preventDefault(); first.focus(); }
        }
    };
    if (dialog.showModal) dialog.showModal();
    else dialog.setAttribute("open","");
    done.focus({preventScroll:true});
}
