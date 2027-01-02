import { localText } from "./locales.js";
import { goodIcon, knightImage, sprite, types, explanations, landmarkName } from "./construction.js";
import { playerName, profileSettings } from "./profile-sync.js";
import { backButton } from "./menu-back.js";
import { playerPortrait } from "./avatar.js";
import { browserText as t } from "./language.js";
import { missionRecord, unlockedMissions, missionLabel, opensAt, missionOrder } from "./campaign.js";
import { playerMark, playerMarkText } from "./player-marks.js";
import { badge } from "./bridges.js";
import { fingerSlider, percentSlider } from "./touch-slider.js";
import { revealMenuSection } from "./touch-ui.js";

function node(tag, text) {
    const element = document.createElement(tag);
    if (text) element.textContent = text;
    return element;
}

const goods = {Fish:0,Meat:2,Wheat:3,Bread:5,Food:5,Plank:7,Stone:9,IronOre:10,
    Steel:11,Coal:12,GoldBar:14,Sword:24,Shield:25,Beer:26,TribockHit:9,StoneShipped:9};

export function goalIcon(sheets, key) {
    if (key.startsWith("Monument")) return sprite(sheets,22,Number(key.slice(8))-5);
    if (key in goods) return goodIcon(sheets,goods[key]);
    if (key === "RiverBridge") {
        const icon = node("canvas");
        badge(icon,false,false);
        return icon;
    }
    if (key === "elite") return knightImage(sheets,5);
    if (key === "hammer") return goodIcon(sheets,16);
    if (key === "ShipLaunched") return sprite(sheets,26,2);
    const type = types[{HarbourFounded:"Harbour",Posts:"Hut",RiverGuard:"Hut",Towers:"Tower",
        Captured:"Hut",CastleTaken:"Castle",Castles:"Castle",Strongholds:"Fortress"}[key] ?? key];
    return type ? sprite(sheets,type[0],type[1]) : sprite(sheets,5,8);
}

// Everything new in a mission comes as a letter after five minutes, bridges
// with the main castle (Game.HasMissionLesson), never in the start dialog.
export function missionLessons(number, sheets, guildBakery) {
    const block = node("section");
    block.className = "mission-introduction";
    const entry = (key, title, description) => {
        const row = node("div");
        row.style.cssText = "display:flex;align-items:center;gap:.55rem;margin:.4rem 0;line-height:1.3;font-size:.88rem";
        const image = goalIcon(sheets,key);
        image.style.cssText = "width:3rem;height:3rem;object-fit:contain;flex:none";
        const copy = node("div");
        copy.append(node("strong",title),node("br"),document.createTextNode(description));
        row.append(image,copy);
        block.append(row);
    };
    const building = key => entry(key,t(...types[key].slice(2)),t(...explanations[key]));
    if (number === 3) building("Residence");
    if (number === 5) building("TrainingArena");
    if (number === 6) entry("Bowyer",t(...types.Bowyer.slice(2)),
        localText(
        "Verbinde die Bogenmacherei mit deinen Militärposten. Träger liefern Bögen und Pfeile.",
        "Connect the workshop to your military posts by road. Carriers deliver bows and arrows.",
        "Collega la bottega ai presidi. I portatori consegnano archi e frecce.",
        "Relie l’archerie à tes postes. Les porteurs livrent arcs et flèches.",
        "Conecta el taller con tus puestos. Los porteadores entregan arcos y flechas.",
        "Verbind de werkplaats met je posten. Dragers bezorgen bogen en pijlen."));
    if (number === 6) entry("Tower",localText("Schützenturm","Archer tower","Torre degli arcieri","Tour d’archers","Torre de arqueros","Boogschutterstoren"),localText("Baue einen Schützenturm an. Halte Ritter davor. Nach sechs Salven wird im Turm nachgeladen.",
        "Add an archer tower. Keep knights in front. Archers reload there after six volleys.",
        "Aggiungi una torre. Tieni i cavalieri davanti. Dopo sei salve si ricarica nella torre.",
        "Ajoute une tour. Garde les chevaliers devant. Après six volées, on y recharge.",
        "Añade una torre. Mantén delante a los caballeros. Tras seis salvas se recarga allí.",
        "Bouw een toren aan. Houd ridders ervoor. Na zes salvo’s wordt daar herladen.") + " " +
        localText("Feuerpfeile können den Anbau zerstören. Nach dem Brand kannst du ihn wieder aufbauen.",
            "Fire arrows can destroy the extension. Rebuild it when the fire is out.",
            "Le frecce incendiarie possono distruggere la torre aggiunta. Ricostruiscila dopo l’incendio.",
            "Les flèches enflammées peuvent détruire l’annexe. Reconstruisez-la après l’incendie.",
            "Las flechas incendiarias pueden destruir el anexo. Reconstrúyelo después del incendio.",
            "Brandpijlen kunnen de aanbouw verwoesten. Bouw hem na de brand opnieuw op."));
    if (guildBakery) entry("Baker",landmarkName("Baker"),t(...explanations.Baker));
    if (number === 7) entry("RiverBridge",localText("Brücken","Bridges","Ponti","Ponts","Puentes","Bruggen"),
        localText("Verbinde eine Fahne am Ufer durch einen Weg mit einem Lager. Wähle dieses Ufer und dann das Brückensymbol am anderen Ufer.",
            "Connect a flag on the bank to a storehouse by road. Select that bank, then the bridge symbol on the far bank.",
            "Collega con una strada una bandiera sulla riva a un magazzino. Scegli quella riva e poi il simbolo del ponte sull’altra.",
            "Reliez par une route un drapeau de la rive à un entrepôt. Choisissez cette rive, puis le symbole du pont en face.",
            "Conecta por camino una bandera de la orilla con un almacén. Elige esa orilla y luego el símbolo del puente en la otra.",
            "Verbind een vlag aan de oever via een weg met een magazijn. Kies die oever en dan het brugsymbool aan de overkant."));
    // One principle per mission (Game.Lessons).
    if (number === 8) entry("hammer",localText("Baustellen priorisieren","Prioritize sites","Priorità ai cantieri","Prioriser les chantiers","Priorizar obras","Bouwplaatsen voorrang geven"),
        localText("Tippe auf eine Baustelle und wähle „Priorisieren“. Sie bekommt ihr Material zuerst.",
            "Tap a building site and choose “Prioritize”. It gets its materials first.",
            "Tocca un cantiere e scegli “Priorità”. Riceverà i materiali per primo.",
            "Touche un chantier et choisis « Prioriser ». Il reçoit ses matériaux en premier.",
            "Toca una obra y elige «Priorizar». Recibirá sus materiales primero.",
            "Tik op een bouwplaats en kies ‘Voorrang’. Die krijgt het materiaal als eerste."));
    if (number === 9) entry("CoalMine",localText("Minen pausieren","Pause mines","Fermare le miniere","Mettre les mines en pause","Pausar minas","Mijnen pauzeren"),
        localText("Öffne eine Mine und wähle das Pausezeichen. Sie verbraucht dann keine Nahrung.",
            "Open a mine and choose the pause sign. It then uses no food.",
            "Apri una miniera e scegli il simbolo di pausa. Non consumerà più cibo.",
            "Ouvre une mine et choisis le signe pause. Elle ne consomme alors plus de nourriture.",
            "Abre una mina y elige el signo de pausa. Así no gasta comida.",
            "Open een mijn en kies het pauzeteken. Ze verbruikt dan geen voedsel."));
    if (number === 10) entry("elite",localText("Ritter austauschen","Swap knights","Scambia i cavalieri","Échanger les chevaliers","Intercambiar caballeros","Ridders wisselen"),
        localText("Hole im Menü Militär starke Ritter an die Front. Die schwächeren kehren zur Ausbildung in die Burg zurück.",
            "In the military menu, bring strong knights to the front line. The weaker ones return to the castle to train.",
            "Nel menu Esercito porta al fronte i cavalieri forti. I più deboli tornano al castello ad addestrarsi.",
            "Dans le menu Armée, envoie les chevaliers forts au front. Les plus faibles rentrent s’entraîner au château.",
            "En el menú Ejército lleva al frente a los caballeros fuertes. Los débiles vuelven al castillo a entrenar.",
            "Breng in het menu Leger sterke ridders naar het front. De zwakkere gaan terug naar de burcht om te trainen."));
    if (number === 11) entry("Shield",localText("Rekrutierung","Recruitment","Reclutamento","Recrutement","Reclutamiento","Rekrutering"),
        localText("Bestimme im Menü Militär, wie schnell aus Schwertern und Schilden Ritter werden.",
            "In the military menu, decide how fast swords and shields become knights.",
            "Nel menu Esercito decidi quanto in fretta spade e scudi diventano cavalieri.",
            "Dans le menu Armée, décide à quelle vitesse épées et boucliers deviennent des chevaliers.",
            "En el menú Ejército decide con qué rapidez las espadas y los escudos se convierten en caballeros.",
            "Bepaal in het menu Leger hoe snel zwaarden en schilden ridders worden."));
    if (number === 12) entry("Stock",localText("Waren sperren","Block goods","Bloccare le merci","Bloquer des marchandises","Bloquear mercancías","Goederen blokkeren"),
        localText("Tippe in einem Lager auf eine Ware. Das Lager nimmt sie dann nicht mehr an.",
            "Tap a good in a storehouse. The storehouse then no longer accepts it.",
            "Tocca una merce in un magazzino. Il magazzino non la accetterà più.",
            "Touche une marchandise dans un entrepôt. L’entrepôt ne l’accepte alors plus.",
            "Toca una mercancía en un almacén. El almacén dejará de aceptarla.",
            "Tik in een magazijn op een goed. Het magazijn neemt het dan niet meer aan."));
    return block;
}

// Longer texts wait behind an info button, so that a dialog starts with
// the goals. The circle is painted by the style sheet.
export function infoButton(label, ...texts) {
    const control = button("",label,() => {
        const open = texts[0].hidden;
        for (const text of texts) text.hidden = !open;
        control.setAttribute("aria-expanded",String(open));
        if (open) revealMenuSection(control, texts[texts.length - 1]);
    });
    control.className = "info-dot";
    control.setAttribute("aria-expanded","false");
    for (const text of texts) text.hidden = true;
    return control;
}

// The building menu explains every type. In a mission the landmark's row
// repeats it on request only.
export function landmarkRow(monument, label, sheets) {
    const text = node("p",t(...types[monument.type].slice(2)) + ". " + t(...explanations[monument.type]) + ". " +
        localText("Der erste Bau dieses Typs wird zum Wahrzeichen.",
            "The first building of this type becomes a landmark.",
            "Il primo edificio di questo tipo diventa un monumento.",
            "Le premier bâtiment de ce type devient un monument.",
            "El primer edificio de este tipo se convierte en monumento.",
            "Het eerste gebouw van dit type wordt een monument."));
    text.className = "landmark-text";
    const control = infoButton(label,text);
    control.className = "landmark-info";
    control.append(goalIcon(sheets,monument.key),node("span",label));
    return [control,text];
}

function missionGoals(goals, sheets, monuments = []) {
    const block = node("div");
    block.className = "mission-goals";
    const list = node("ul");
    for (const {key, label, target} of goals.items) {
        const row = node("li");
        row.classList.toggle("landmark", key.startsWith("Monument"));
        const landmark = monuments.find(m => m.key === key);
        const [face,text] = landmark ? landmarkRow(landmark,label,sheets) : [];
        row.append(...(face ? [face] : [goalIcon(sheets,key), node("span",label)]), node("b",target ? String(target) : localText("alle","all","tutti","tous","todos","alle")));
        if (text) row.append(text);
        list.append(row);
    }
    block.append(list);
    return block;
}

// Draw at menu time even when the landscape and building sheets are still loading.
// Land that runs out of the picture on every side, an island in the sea, or several.
function worldChoice(island) {
    const icon=node("canvas");
    icon.width=288;icon.height=144;icon.setAttribute("aria-hidden","true");
    const c=icon.getContext("2d");
    c.scale(4,4);c.lineJoin=c.lineCap="round";
    function paint(d,fill,line,w=.9) {
        const path=new Path2D(d);
        if(fill){c.fillStyle=fill;c.fill(path);}
        if(line){c.lineWidth=w;c.strokeStyle=line;c.stroke(path);}
    }
    const frame=new Path2D();
    frame.roundRect(3,2.5,66,31,4);
    c.save();c.clip(frame);
    const ground=c.createLinearGradient(0,2,0,34);
    for(const [at,color] of island?[[0,"#2a86ad"],[1,"#115a86"]]:[[0,"#7da24a"],[1,"#aebf55"]])ground.addColorStop(at,color);
    c.fillStyle=ground;c.fillRect(0,0,72,36);
    if(island===2) {
        for(const d of ["M6 17q3-2.4 6 0t6 0","M52 21q3-2.4 6 0t6 0","M31 7q3-2.4 6 0t6 0","M26 32q3-2.4 6 0t6 0"])
            paint(d,null,"#bfeef2c0",1.1);
        for(const [x,y,w,h] of [[17,11,9,5],[54,10,10,5],[36,18,6,3.4],[17,27,7,3.2],[52,28.5,10,4]]) {
            const land=`M${x-w} ${y}Q${x-w*.8} ${y-h*1.1} ${x} ${y-h*.8}T${x+w} ${y+h*.1}Q${x+w*.5} ${y+h*1.1} ${x} ${y+h*.8}T${x-w} ${y}Z`;
            paint(land,"#5cc6cf","#5cc6cf",4.4);paint(land,"#ebcf8c","#ebcf8c",2.2);paint(land,"#8fae4c","#6f8f3c",.6);
        }
        // A ship between them.
        paint("M29 26.5h9l-1.8 3h-5.4Z","#8a5426","#4d2b12",.8);
        paint("M33.5 26V17.5M33.5 18.4q5 2.6 0 6.2Z","#fff6df","#4d2b12",.8);
    } else if(island) {
        for(const d of ["M6 9q3-2.4 6 0t6 0","M55 7q3-2.4 6 0t6 0","M5 27q3-2.4 6 0t6 0","M56 28q3-2.4 6 0t6 0","M28 32q3-2.4 6 0t6 0"])
            paint(d,null,"#bfeef2c0",1.1);
        const land="M17 20Q15 12 25 10T41 7T55 14T51 25T34 28T17 20Z";
        paint(land,"#5cc6cf","#5cc6cf",7);paint(land,"#f6fffb","#f6fffb",4.2);
        paint(land,"#ebcf8c","#ebcf8c",2.8);paint("M21 19.5Q20 14 27 12.5T41 9.5T51.5 15T48 22.5T34 25T21 19.5Z","#8fae4c","#6f8f3c");
    } else {
        paint("M-2 14Q9 8 20 13T44 11T74 13V-2H-2Z","#648f42",null);
        paint("M-2 27Q14 20 31 26T74 23V38H-2Z","#c3cb62",null);
    }
    if(island!==2) paint(island?"M29 19l5-8 5 8Z":"M24 20l7-11 7 11Z","#9a8f80","#54483b");
    if(island!==2) paint(island?"M32.1 14l1.9-3 1.9 3-1.9 1.1Z":"M28.5 13l2.5-4 2.5 4-2.5 1.4Z","#fbfdf8",null);
    for(const [x,y] of island===2?[[14,12],[20,12],[51,11],[57,12],[17,28],[49,29],[56,30]]:island?[[26,20],[43,15],[46,20],[41,22]]:[[9,12],[14,22],[47,13],[56,25],[63,12],[44,25],[18,31]])
        paint(`M${x-2.4} ${y}l2.4-6 2.4 6Z`,"#3f7037","#254a2a",.7);
    c.restore();
    c.lineWidth=1.6;c.strokeStyle="#603719";c.stroke(frame);
    c.lineWidth=.7;c.strokeStyle="#ffe5a0";c.stroke(frame);
    // The land goes on beyond the frame.
    if(!island) for(const d of ["M9.5 14.5L5.5 18l4 3.5","M62.5 14.5l4 3.5-4 3.5","M32.5 6.8L36 4.3l3.5 2.5","M32.5 29.2l3.5 2.5 3.5-2.5"]) {
        paint(d,null,"#493219",3.2);paint(d,null,"#fff0ba",1.5);
    }
    return icon;
}

function landscapeChoice(level) {
    const icon=node("canvas");
    icon.width=288;icon.height=144;icon.setAttribute("aria-hidden","true");
    const c=icon.getContext("2d");
    c.scale(4,4);c.lineJoin=c.lineCap="round";
    function paint(d,fill,line="#493219",w=.86) {
        const path=new Path2D(d);
        if(fill){c.fillStyle=fill;c.fill(path);}
        if(line){c.lineWidth=w;c.strokeStyle=line;c.stroke(path);}
        return path;
    }
    const rim="M4 28L14 6 33 3 52 6 59 4 68 29 48 33 30 30 17 33Z";
    const turf=c.createLinearGradient(0,5,0,32);
    for(const [at,color] of [[0,"#578143"],[.42,"#9bb54d"],[.8,"#b7c653"],[1,"#77a442"]])turf.addColorStop(at,color);
    c.translate(0,1.65);paint(rim,"#ac6831","#412619",2);
    c.translate(0,-1.65);
    const edge=paint(rim,turf,"#603719",1.8);
    c.save();c.clip(edge);
    paint("M1 23Q17 16 24 22T49 21T69 19V36H1Z","#60873b80",null);
    paint("M6 12Q20 8 32 10T59 12L58 5H5Z","#3a612f88",null);
    for(let i=0;i<41;i++) {
        c.fillStyle=i%2?"#f6ee958c":"#386a389c";
        c.fillRect(6+(i*23)%61,6+(i*13)%27,1.5,.8);
    }
    const bends=["M39 0C22 11 49 12 36 18S24 25 37 36",
        "M24 0C9 9 32 13 19 19S9 26 17 36","M53 1C43 11 65 15 51 22Q42 27 55 35"];
    for(const path of bends.slice(0,[0,1,3][level])) {
        paint(path,null,"#41552f",6.3); paint(path,null,"#edcf79",5);
        paint(path,null,"#036593",3.9);paint(path,null,"#28c6eb",2.6);
        c.translate(-.52,-.35);paint(path,null,"#bbffff",.72);c.translate(.52,.35);
    }
    c.restore();paint(rim,null,"#ffe5a0",.85);
    for(const [x,y,s] of [[10,24,.87],[16,25,1.14],[60,21,.91],[56,19,.72]]) {
        c.save();c.translate(x,y);c.scale(s,s);
        paint("M0 0v-4",null,"#5a321e",1.9);
        paint("M0-13L-3-7H-2L-4-3L0-2L4-3L2-7H3Z","#227147","#37391e");
        paint("M0-12L-2-7L0-8L-3-4L0-5Z","#b8cf53",null);
        c.restore();
    }
    return icon;
}

function victoryChoice(sheets,all) {
    const icon=node("canvas");icon.width=320;icon.height=144;icon.setAttribute("aria-hidden","true");
    const c=icon.getContext("2d");
    c.scale(4,4);c.imageSmoothingQuality="high";
    function stamp(cell,x,y,size) {
        c.drawImage(sheets[7].image,...sheets[7].cells[cell],x,y,size,size);
    }
    if(all) {
        // Outlying watchtower and guard hut flank the central castle.
        for(const [x,y,w,h] of [[9,11,15,21],[59,17,16,15]]) {
            c.fillStyle="#d79243";c.strokeStyle="#552615";c.lineWidth=1.15;
            c.fillRect(x,y,w,h);c.strokeRect(x,y,w,h);
            c.fillStyle="#f6d59e";c.fillRect(x+2,y+5,w-4,h-5);
            c.fillStyle="#563323";c.fillRect(x+w*.4,y+h-6,w*.24,6);
            c.fillRect(x,y+3,w,2);c.fillRect(x+2,y,w-4,2);
            const roof=new Path2D(`M${x-2} ${y}l${w/2+2} -9 ${w/2+2} 9Z`);
            c.fillStyle="#e45622";c.fill(roof);c.stroke(roof);
        }
    }
    stamp(2,23,1,33);
    stamp(4,all?49:46,16,19);
    return icon;
}

// Only for the one island: its ships.
function shipRule(active,change) {
    const label=({de:"Schiffe erlauben",en:"Allow ships",fr:"Autoriser les navires",it:"Consenti navi",es:"Permitir barcos",
        nl:"Schepen toestaan",pt:"Permitir navios",pl:"Zezwól na statki",tr:"Gemilere izin ver",sv:"Tillåt skepp",zh:"允许使用船只",
        hi:"जहाज़ों की अनुमति दें",ar:"السماح بالسفن"})[document.documentElement.lang] || "Allow ships";
    return ruleToggle("ships","ship-art",label,active,change);
}

function siegeRule(active,change) {
    const label=({de:"Tribock erlauben",en:"Allow trebuchets",fr:"Autoriser les trébuchets",
        it:"Consenti trabucchi",es:"Permitir trabuquetes",nl:"Blijden toestaan",pt:"Permitir trabucos",
        pl:"Zezwól na trebusze",tr:"Mancınıklara izin ver",sv:"Tillåt blidor",zh:"允许使用配重投石机",
        hi:"गुलेल की अनुमति दें",ar:"السماح بالمنجنيق"})[document.documentElement.lang] || "Allow trebuchets";
    return ruleToggle("tribock","siege-art",label,active,change);
}

function ruleToggle(key,art,label,active,change) {
    const toggle=button("",label,()=>{
        const next=toggle.getAttribute("aria-pressed")!=="true";
        if(change(key,next))toggle.setAttribute("aria-pressed",String(next));
    });
    toggle.className="setup-tribock"+(key==="ships"?" setup-ships":"");toggle.removeAttribute("title");toggle.dataset.tip=label;
    toggle.setAttribute("aria-pressed",String(!!active));
    const picture=node("i");picture.className=art;picture.setAttribute("aria-hidden","true");
    toggle.append(picture);
    return toggle;
}

function button(text, label, action) {
    const control = node("button", text);
    control.type = "button";
    control.setAttribute("aria-label", label);
    control.title = label;
    control.onclick = action;
    return control;
}

// Keep the full engine scale for existing games and the rival report.
// A five-point change of skill corresponds to two engine units.
const scale = [1, 2.5];
const minimum = [10, 0];
export const readout = (bar, value) => String(minimum[bar] + Math.round(value * scale[bar]));

// An online edit previews locally, then commits once on release.
export function playerSlider(bar, label, initial, preview, commit) {
    const line = node("label",label);
    const slider = node("input"), amount = node("b");
    if (bar === 1) percentSlider(slider);
    else {
        slider.type = "range";
        slider.min = minimum[bar];
        slider.max = minimum[bar] + 40 * scale[bar];
        fingerSlider(slider);
    }
    slider.setAttribute("aria-label",label);
    const value = () => Math.round((slider.valueAsNumber - minimum[bar]) / scale[bar]);
    function display(raw) {
        amount.textContent = readout(bar,raw);
        slider.setAttribute("aria-valuetext",amount.textContent);
    }
    slider.value = minimum[bar] + initial * scale[bar];
    display(initial);
    slider.oninput = () => {
        const raw = value();
        if (!preview || preview(raw)) display(raw);
    };
    if (commit) {
        slider.onchange = () => commit(value());
        slider.ontouchcancel = () => {
            slider.value = minimum[bar] + initial * scale[bar];
            display(initial);
        };
    }
    line.append(slider,amount);
    return line;
}

const clock = seconds => {
    const pad = n => String(n).padStart(2,"0");
    const hours = Math.floor(seconds/3600);
    return (hours ? hours + ":" : "") + pad(Math.floor(seconds/60)%60) + ":" + pad(seconds%60);
};

// Pennants as on the result page (result.css), count 0 to 3.
function pennantRow(count) {
    const row = node("span");
    row.className = "result-pennants";
    row.setAttribute("role","img");
    row.setAttribute("aria-label",t("{n} von 3 Wimpeln","{n} of 3 pennants").replace("{n}",count));
    for (let i = 0; i < 3; i++) {
        const flag = node("i");
        if (i < count) flag.className = "won";
        row.append(flag);
    }
    return row;
}

// Campaign record of a mission (campaign.js, package M2): missionRecord(n)
// gives {won, best, pennants} or null. Missing data shows nothing.
function record(mission) {
    try {
        const entry = missionRecord?.(mission);
        return entry?.won === true ? entry : null;
    } catch { return null; }
}

// Missions 1 to 5 are open from the start (campaign.js).
const FREE_MISSIONS = 5;
let openedAt = 0, browsedMission = 0;

// A bookmark is never an unlock. Older profiles have only wins and the
// frontier. Until a game is played keep their in-page selection intact.
export function missionToOpen(invoke) {
    const count = invoke("MissionInfo", 1)?.missions ?? 0;
    const open = Math.min(unlockedMissions(), count);
    const last = profileSettings().lastMission;
    if (last && opensAt(last) <= open) return last;
    if (!(open > 0)) return 0;
    // The early picker discards its draft on close. Keep the selection for
    // this page only, without turning a preview into a played mission.
    if (open === openedAt) return browsedMission;
    openedAt = open;
    if (open > FREE_MISSIONS) return open;
    for (let n = open - 1; n >= 1; n--)
        if (record(n)) return n + 1;
    return 1;
}

// A whole sentence stays legible. The faded start of the next one and
// the disclosure mark share a line, including in right-to-left locales.
function appendBriefing(card, info) {
    const full = info.briefing.trim();
    const lead = (typeof Intl.Segmenter === "function"
        ? new Intl.Segmenter(document.documentElement.lang || undefined, { granularity:"sentence" })
            .segment(full)[Symbol.iterator]().next().value?.segment
        : full.match(/^.*?(?:[.!?؟।](?=\s)|[。！？])/u)?.[0])?.trim() || full;
    const rest = full.slice(lead.length).trimStart();
    const rule = node("p",info.goals?.rule);
    rule.className = "mission-briefing mission-rule";
    if (!rest && !rule.textContent) {
        const only = node("p",full);
        only.className = "mission-briefing";
        card.append(only);
        return;
    }
    const control = node("button");
    control.type = "button";
    control.className = "mission-story";
    const text = node("span");
    text.className = "mission-briefing";
    const more = node("span");
    more.className = "story-more";
    more.setAttribute("aria-hidden","true");
    const tail = node("span",rest);
    const dots = node("b","…");
    if (rest) more.append(tail);
    more.append(dots);
    control.append(text, " ", more);
    function show(open) {
        control.setAttribute("aria-expanded",String(open));
        text.textContent = open ? full : lead;
        rule.hidden = !open || !rule.textContent;
        if (open) revealMenuSection(control,rule.hidden ? control : rule);
    }
    control.onclick = () => show(control.getAttribute("aria-expanded") !== "true");
    show(false);
    card.append(control,rule);
}

// Styles of the mission card and list. They live here so that the selection
// stays one module; 44 px targets, nothing that needs hover.
function installStyles() {
    if (document.getElementById("mission-setup-style")) return;
    const style = node("style");
    style.id = "mission-setup-style";
    style.textContent = `
#touch-setup .mission-card { padding:.1rem .15rem .45rem; border-bottom:1px solid #d0c4964a; }
#touch-setup .mission-title { display:flex; gap:.5rem; align-items:center; }
#touch-setup .mission-title strong { flex:1; min-width:0; color:#ffe39b; font-size:1.02rem; overflow-wrap:anywhere; }
#touch-setup .mission-title button { flex:none; width:44px; font-size:1.1rem; }
#touch-setup article strong:has(.info-dot) { display:flex; align-items:center; gap:.35rem; }
#touch-setup article .info-dot { margin-inline-start:auto; }
#touch-setup .mission-title button.menu-back { font-size:1.4rem; padding:0; }
#touch-setup .mission-record { display:flex; flex-wrap:wrap; gap:.25rem .6rem; align-items:center; margin:.3rem 0 0; color:#d2decc; font-size:.85rem; }
#touch-setup .mission-record .result-pennants i { width:.8rem; height:1.1rem; }
#touch-setup .mission-briefing { margin:.35rem 0 0; color:#efe5cc; font-size:.86rem; line-height:1.35; }
#touch-setup .mission-story {
    display:block; width:100%; min-height:44px; padding:.2rem 0; text-align:start; line-height:1.35;
    font-size:.86rem; font-weight:400; overflow-wrap:anywhere; white-space:normal;
    color:#efe5cc; background:transparent; border:0; box-shadow:none;
}
#touch-setup .story-more { display:inline-flex; align-items:center; gap:.15rem; vertical-align:middle; }
#touch-setup .story-more span {
    width:5em; white-space:nowrap; overflow:hidden;
    mask-image:linear-gradient(to right,#000b,transparent);
}
#touch-setup .story-more span:dir(rtl) { mask-image:linear-gradient(to left,#000b,transparent); }
#touch-setup .story-more b {
    display:inline-flex; justify-content:center; align-items:center; gap:.4em;
    min-width:2.6rem; height:1.35rem; background:#ffda8617; border:1px solid #ffd88465;
    color:#ffdc89; border-radius:1rem; font-size:1.05rem; line-height:1;
}
#touch-setup .story-more b::after {
    content:""; width:.32em; height:.32em; border:solid currentColor; border-width:0 2px 2px 0;
    transform:translateY(-.08em) rotate(45deg);
}
#touch-setup .mission-story[aria-expanded=true] .story-more span { display:none; }
#touch-setup .mission-story[aria-expanded=true] b { font-size:0; }
#touch-setup .mission-story[aria-expanded=true] b::after { font-size:1rem; transform:translateY(.08em) rotate(225deg); }
#touch-setup .mission-story:is(:hover,:focus-visible) b { background:#ffda8633; }
#touch-setup article small { grid-column:1/-1; color:#d2decc; font-size:.78rem; line-height:1.3; text-align:start; overflow-wrap:anywhere; }
#touch-setup .choosing-mission { display:grid; grid-template-rows:auto minmax(64px,1fr); }
#touch-setup .mission-list { display:grid; grid-template-columns:repeat(auto-fill,minmax(52px,1fr)); align-content:start;
    overflow-y:auto; overscroll-behavior:contain; gap:.35rem; padding:.35rem .2rem; }
#touch-setup .mission-list button { display:flex; flex-direction:column; align-items:center; justify-content:center;
    min-height:52px; padding:2px; font-size:1rem; font-variant-numeric:tabular-nums; }
#touch-setup .mission-list button[aria-current=true] { background:#58744d; box-shadow:inset 0 0 0 2px #ffe39b; }
#touch-setup .mission-list button.locked { opacity:.55; background:#142d25; }
#touch-setup .mission-list small { font-size:.7rem; line-height:1; }
#touch-setup .mission-list .result-pennants { gap:2px; }
#touch-setup .mission-list .result-pennants i { width:.5rem; height:.7rem; }
`;
    document.head.append(style);
}

// Both menus use the same art, translated names and controls. The lobby
// redraws from the confirmed room revision after an asynchronous change.
export function setupRules(sheets,values,change) {
    function setupChoice(key, selectedValue, title, choices) {
        const row = node("div");
        row.className = "setup-choice setup-" + key;
        row.setAttribute("role","group");
        row.setAttribute("aria-label",title);
        row.append(node("span",title));
        choices.forEach((label,i) => {
            const tile = button("",label,() => {
                if (!change(key,i)) return;
                for (const item of row.querySelectorAll("button"))
                    item.setAttribute("aria-pressed",String(item === tile));
            });
            tile.removeAttribute("title");
            tile.dataset.tip=label;
            tile.append(key==="island"?worldChoice(i):key==="rivers"?landscapeChoice(i):victoryChoice(sheets,i));
            tile.setAttribute("aria-pressed",String(i === selectedValue));
            row.append(tile);
        });
        return row;
    }

    // Online matches with older rules know only the endless world.
    const worlds = values.island == null ? [] : [setupChoice("island", values.island === 3 ? 1 : values.island,
        localText("Welt","World","Mondo","Monde","Mundo","Wereld"), [
        localText("Endloswelt","Endless world","Mondo infinito","Monde sans fin","Mundo infinito","Eindeloze wereld"),
        localText("Inselwelt","Island world","Mondo isola","Monde insulaire","Mundo isla","Eilandwereld"),
        ...values.ruleset == null || values.ruleset >= 73 ? [localText("Inseln","Islands","Isole","Îles","Islas","Eilanden")] : []
    ])];
    const rivers = setupChoice("rivers", values.rivers, localText("Flüsse","Rivers","Fiumi","Rivières","Ríos","Rivieren"), [
        localText("Keine","None","Nessuno","Aucune","Ninguno","Geen"),
        localText("Wenige","Few","Pochi","Peu","Pocos","Weinig"),
        localText("Viele","Many","Molti","Beaucoup","Muchos","Veel")
    ]);
    const goals = setupChoice("victory", values.victory, localText("Ziel","Goal","Obiettivo","But","Objetivo","Doel"), [
        localText("Hauptburg vernichten","Destroy the castle","Distruggi il castello",
            "Détruire le château","Destruir el castillo","Vernietig het kasteel"),
        localText("Alle Militärgebäude vernichten","Destroy all military buildings","Distruggi tutti gli edifici militari",
            "Détruire tous les bâtiments militaires","Destruir todos los edificios militares","Vernietig alle militaire gebouwen")
    ]);
    const rules = node("div");
    rules.className = "setup-rules";
    rules.append(goals);
    if (values.island === 3 || values.island === 1 && (values.ruleset == null || values.ruleset >= 76))
        rules.append(shipRule(values.ruleset == null ? values.ships : values.island === 3,change));
    rules.append(siegeRule(values.tribock,change));
    return [...worlds,rivers,rules];
}

export function characterPicker(id,name,value,options,tribock,change) {
    const label = localText("Charakter","Character","Carattere","Caractère","Carácter","Karakter");
    const line = node("div");
    line.className = "setup-character";
    const caption = node("label",label);
    const pick = node("select");
    pick.id = caption.htmlFor = id;
    pick.add(new Option(localText("Allgemein","General","Generico","Général","General","Algemeen"),"0"));
    for (const option of options)
        if (tribock || option.value !== 20) pick.add(new Option(option.name,String(option.value)));
    pick.value = String(value);
    pick.onchange = () => {
        if (!change(Number(pick.value))) pick.value = String(value);
    };
    line.append(caption,pick);
    const description = options.find(c => c.value === value)?.description;
    if (!description) return [line];
    const text = node("small",description);
    text.className = "character-description";
    line.append(infoButton(name + " · " + label,text));
    return [line,text];
}

// One Core snapshot per selection. Only custom games allow roster changes.
export function installSetup(panel, invoke, sheets) {
    installStyles();
    const roster = node("section");
    panel.querySelector("#touch-start").before(roster);
    const less = panel.querySelector("#setup-less");
    const more = panel.querySelector("#setup-more");
    let start, selected = 0, listOpen = false;
    panel.addEventListener("pointerdown", event => {
        start = event.isPrimary && !event.target.closest("button,input,select")
            ? {id:event.pointerId, x:event.clientX, y:event.clientY} : null;
        if (start) panel.setPointerCapture(start.id);
    });
    panel.addEventListener("pointercancel", () => start = null);
    panel.addEventListener("pointerup", event => {
        if (start?.id !== event.pointerId) return;
        const dx = event.clientX - start.x, dy = event.clientY - start.y;
        start = null;
        if (Math.abs(dx) > Math.max(42, Math.abs(dy)*1.5)) (dx < 0 ? more : less).click();
    });

    // Mission card: subtitle, record, briefing and the list of all missions.
    // The list is one tap away; a second tap shows a mission. Locked ones can
    // be shown too, the start button then says which win is missing.
    function missionCard(selection, info) {
        const card = node("div");
        card.className = "mission-card";
        const title = node("div");
        title.className = "mission-title";
        const flip = () => {
            listOpen = !listOpen;
            render(selection,false);
            roster.querySelector(listOpen ? "[aria-current=true]" : ".mission-list-toggle")?.focus({preventScroll:true});
        };
        const toggle = listOpen ? backButton(flip) : button("▦",t("Alle Missionen","All missions"),flip);
        toggle.setAttribute("aria-expanded",String(listOpen));
        toggle.classList.add("mission-list-toggle");
        title.append(node("strong",info.subtitle || info.name));
        if (listOpen) title.prepend(toggle);
        else title.append(toggle);
        card.append(title);
        const done = record(selection);
        if (done) {
            const line = node("p");
            line.className = "mission-record";
            line.append(node("span",t("Gewonnen","Won")),pennantRow(done.pennants ?? 0));
            if (Number.isFinite(done.best))
                line.append(node("span",t("Bestzeit: {time}","Best time: {time}").replace("{time}",clock(done.best))));
            card.append(line);
        }
        if (!listOpen && info.briefing) {
            appendBriefing(card,info);
            if (info.goals) card.append(missionGoals(info.goals,sheets,info.monuments ?? []));
        }
        return card;
    }

    function missionList(selection, count) {
        const list = node("div");
        list.className = "mission-list";
        const open = unlockedMissions();
        for (const n of missionOrder(count)) {
            const locked = opensAt(n) > open;
            const done = locked ? null : record(n);
            let label = t("Mission {n}","Mission {n}").replace("{n}",missionLabel(n));
            if (locked) label += " · " + t("Gesperrt","Locked");
            else if (done) label += " · " + t("{n} von 3 Wimpeln","{n} of 3 pennants").replace("{n}",done.pennants ?? 0);
            const tile = button(missionLabel(n),label,() => {
                listOpen = false;
                // The engine reports the new selection with the next frame.
                if (n === selection || !invoke("SelectMission",n)) render(selection,false);
                panel.querySelector("#setup-value")?.focus({preventScroll:true});
            });
            tile.dataset.mission = n;
            if (locked) {
                tile.classList.add("locked");
                tile.append(node("small","🔒"));
            } else if (done) tile.append(pennantRow(done.pennants ?? 0));
            if (n === selection) tile.setAttribute("aria-current","true");
            list.append(tile);
        }
        return list;
    }

    function render(selection, reset) {
        if (reset) {
            selected = 0;
            listOpen = false;
        }
        const players = invoke("SetupPlayers");
        const labels = [t("Vorräte","Supplies"),t("KI-Stärke","AI skill")];
        less.title = t("Verringern","Decrease");
        more.title = t("Erhöhen","Increase");
        less.setAttribute("aria-label",less.title);
        more.setAttribute("aria-label",more.title);
        roster.replaceChildren();
        roster.classList.toggle("choosing-mission",selection > 0 && listOpen);
        panel.classList.toggle("custom-setup", selection < 0);
        if (!players.length) return;
        players[0].name = playerName() || t("Du","Human player");
        if (selection > 0) {
            roster.scrollTop = 0;
            const info = invoke("MissionInfo", selection);
            if (info) {
                browsedMission = selection;
                roster.append(missionCard(selection, info));
                if (listOpen) {
                    const list = missionList(selection, info.missions);
                    roster.append(list);
                    const current = list.querySelector("[aria-current=true]");
                    if (current) revealMenuSection(current,current,"instant");
                    return;
                }
            }
            for (const [i,player] of players.entries()) {
                const row = node("article");
                row.style.setProperty("--team",player.color);
                const title = node("strong",player.name);
                // The mark tells the players apart without colour (item 9).
                title.prepend(playerMark(player.color,{label:true})," ");
                row.append(playerPortrait(sheets, player.portrait),title);
                const about = i ? info?.opponents?.[i-1]?.description : "";
                if (about) {
                    const text = node("small",about);
                    title.append(infoButton(player.name + " · " + localText("Info","Info","Info","Infos","Información","Info"),text));
                    row.append(text);
                }
                for (const [bar,label] of labels.entries()) {
                    if (!i && bar === 1) continue;
                    const stat = node("span",label);
                    stat.append(node("b",readout(bar, player.values[bar])));
                    stat.style.setProperty("--value",player.values[bar]*2.5+"%");
                    row.append(stat);
                }
                roster.append(row);
            }
            return;
        }

        selected = Math.min(selected,players.length-1);
        function edit(action, slot = selected) {
            if (!invoke("EditSetup",slot,action,0)) return;
            selected = slot;
            render(selection,false);
            const target = action === "next" ? "#setup-next" : "nav [aria-pressed=true]";
            roster.querySelector(target)?.focus({preventScroll:true});
        }
        const tabs = node("nav");
        players.forEach((player,i) => {
            const tab = button("",player.name + " (" + playerMarkText(player.color) + ")",() => {
                selected = i;
                render(selection,false);
                roster.querySelector("nav [aria-pressed=true]").focus({preventScroll:true});
            });
            tab.style.setProperty("--team",player.color);
            tab.setAttribute("aria-pressed",String(i === selected));
            const mark = playerMark(player.color);
            mark.style.cssText = "display:block;margin:2px auto 0";
            tab.append(playerPortrait(sheets, player.portrait), mark);
            tabs.append(tab);
        });
        if (players.length < 5)
            tabs.append(button("+",t("Gegner hinzufügen","Add opponent"),() => edit("add",players.length)));
        // The world and the realms: two blocks, side by side on a phone held sideways.
        const settings = node("div"), world = node("div"), realm = node("div");
        settings.className = "player-settings";
        world.className = "setup-world";
        realm.className = "setup-realm";
        settings.append(world,realm);
        realm.append(tabs);
        world.append(...setupRules(sheets,players[0],(key,value)=>{
            if (!invoke("EditSetup",0,key,Number(value))) return false;
            if (key === "island") {
                render(selection,false);
                roster.querySelector(".setup-island [aria-pressed=true]")?.focus({preventScroll:true});
            }
            if (key === "tribock" && selected) {
                render(selection,false);
                roster.querySelector(".setup-tribock:not(.setup-ships)")?.focus({preventScroll:true});
            }
            return true;
        }));
        roster.append(settings);
        const active = players[selected];
        const name = node("header");
        name.style.setProperty("--team",active.color);
        const title = node("strong",active.name);
        title.prepend(playerMark(active.color,{label:true})," ");
        name.append(title);
        realm.append(name);
        if (selected) {
            const next = button("↻",t("Gegner wechseln","Change opponent"),() => edit("next"));
            next.id = "setup-next";
            name.append(next,
                button("−",t("Gegner entfernen","Remove opponent"),() => edit("remove")));
            realm.append(...characterPicker("setup-character",active.name,active.character,
                invoke("SetupCharacters"),players[0].tribock,value => {
                    if (!invoke("EditSetup",selected,"character",value)) return false;
                    render(selection,false);
                    roster.querySelector("#setup-character")?.focus({preventScroll:true});
                    return true;
                }));
        }
        for (const i of selected ? [0,1] : [0]) {
            realm.append(playerSlider(i, labels[i], active.values[i],
                value => invoke("EditSetup",selected,String(i),value)));
        }
    }
    return render;
}
