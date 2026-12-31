import { labels as advisorLabels } from "./advisor-labels.js";
import { introduced, rememberWelcome, tutorialAdvisor } from "./advisor.js";
import { sprite, types } from "./construction.js";
import { showGuide } from "./production-guide.js";
import { mapTutorial } from "./minimap.js";

import { browserText as t } from "./language.js";
// Keep the original goals when continuing an older saved tutorial.
const chapters = [
    ["Die erste Siedlung","First settlement","Hut Tower Fortress",1,"Wachhütte · Wachturm · Burg","Guard hut · Watchtower · Fortress"],
    ["Holz und Stein","Wood and stone","Lumberjack Sawmill Stonecutter",5,"Bretter · Steine","Planks · Stone"],
    ["Brot und Nahrung","Food supply","Fisher Farm Mill Baker PigFarm Butcher",5,"Fisch · Fleisch · Brot","Fish · Meat · Bread"],
    ["Vom Erz zum Barren","From ore to metal","Fisher CoalMine IronMine SteelSmelter GoldMine GoldSmelter",5,"Stahl · Gold","Steel · Gold"],
    ["Die Waffenschmiede","The weaponsmith","WeaponSmith",5,"Schwerter · Schilde","Swords · Shields"],
    ["Die Grenze sichern","Secure the border","Hut Tower Fortress",0,"Feindliches Gebiet","Enemy territory"]
];
const jobs = {
    Hut:["Wachhütte","Guard hut","Am Rand deines Gebiets erweitert sie die Grenze, sobald ein Ritter einzieht.","Near the border, a knight moves in and expands your territory.",18,0],
    Tower:["Wachturm","Watchtower","Halte mindestens drei Felder Abstand zu anderen Militärgebäuden.","Leave at least three tiles between military buildings.",0,2],
    Fortress:["Burg","Fortress","Die Burg braucht viel Platz. Suche am Rand des neu gewonnenen Gebiets.","Look for open space near the edge of your new territory.",0,1],
    Lumberjack:["Holzfäller","Woodcutter","Baue nah an einem Wald. Der Holzfäller liefert Stämme.","Build near a forest to harvest logs.",1,1],
    Sawmill:["Sägewerk","Sawmill","Hier entstehen Bretter. Kurze Wege zum Holzfäller sparen Zeit.","Keep the route from the woodcutter short to get planks faster.",2,4],
    Stonecutter:["Steinmetz","Stonecutter","Suche grosse Felsen mit freiem Zugang rechts unten.","Find large boulders with space below and to their right.",1,3],
    Fisher:["Fischerei","Fishery","Wähle einen Platz am Wasser. Fisch versorgt auch Bergleute.","Build by the water. Fish also feeds miners.",1,0],
    Farm:["Bauernhof","Farm","Lass Platz für Felder. Korn versorgt Mühle und Schweinezucht.","Leave room for fields. Grain feeds the mill and pig farm.",2,0],
    Mill:["Mühle","Mill","Die Mühle mahlt Korn vom Bauernhof zu Mehl.","The mill turns grain from the farm into flour.",17,0],
    Baker:["Bäckerei","Bakery","Verbinde die Bäckerei mit der Mühle, damit Mehl ankommt.","Connect the bakery to the mill to receive flour.",2,2],
    PigFarm:["Schweinezucht","Pig farm","Die Schweine brauchen Korn vom Bauernhof.","Pigs need grain from the farm.",2,1],
    Butcher:["Metzgerei","Butcher","Aus den Schweinen wird hier Fleisch.","Here pigs are processed into meat.",2,7],
    CoalMine:["Kohlemine","Coal mine","Wähle Geologe und dann eine Stelle im Gebirge.","Select Geologist, then a spot in the mountains.",1,4],
    IronMine:["Eisenmine","Iron mine","Suche ein Schild mit Eisenerz im Gebirge.","Look for an iron deposit sign in the mountains.",1,6],
    GoldMine:["Goldmine","Gold mine","Suche ein Goldschild und verbinde die Mine mit der Nahrungslieferung.","Find a gold deposit and connect the mine to your food supply.",1,5],
    SteelSmelter:["Stahlhütte","Steel mill","Eisenerz und Kohle ergeben Stahl.","Iron ore and coal make steel.",2,5],
    GoldSmelter:["Goldschmelze","Gold smelter","Hier wird Golderz mit Kohle zu Barren geschmolzen.","Gold ore and coal produce gold bars.",2,8],
    WeaponSmith:["Waffenschmiede","Weaponsmith","Die Hauptburg liefert Stahl und Kohle. Produziere fünf Schwerter und fünf Schilde.","The castle supplies steel and coal. Produce five swords and five shields.",2,3]
};
const guide = document.createElement("aside");
let sheets, current, minimized = false, last = "";
let active = false, finishPending = false, showFarewell = false, chains;
let language = "", sound, speech;
let lesson, highlightedAction, highlightedJob;
const coarsePointer = matchMedia("(pointer:coarse)");
const heard = new Set();
const retries = new Map();
const lessons = {Castle:"castle", Lumberjack:"lumberjack", Sawmill:"sawmill", Stonecutter:"stonecutter", Hut:"hut"};

function portrait() {
    const image = node("img", "", "tutorial-jost");
    image.alt = "";
    image.src = "advisor.webp";
    return image;
}
function stopSpeech() {
    if (!speech) return;
    speech.request.abort();
    speech.clip?.stop();
    speech = null;
    guide.classList.remove("speaking");
    chains?.classList.remove("speaking");
}
function configureJost(lang, output) {
    sound = output;
    if (language === lang) return;
    stopSpeech();
    language = lang;
    retries.clear();
    last = "";
    guide.querySelector("img")?.remove();
    chains?.querySelector("img")?.remove();
    const name = ({ar:"يوست",zh:"约斯特",hi:"योस्ट"})[lang] ?? "Jost";
    guide.querySelector("strong").textContent = lang ? name : "";
    if (lang) {
        guide.querySelector("button").prepend(portrait());
        if (chains) chains.prepend(portrait());
    }
}

// Only the latest live goal may follow the current sentence. Never queue
// intermediate steps or fetch all the remaining clips in advance.
function narrate(key, blocked) {
    if (document.hidden || !sound) return;
    if (speech) {
        if (!sound()) stopSpeech();
        else if (!speech.clip && key && speech.key !== "welcome" && speech.key !== key) stopSpeech();
        else return;
    }
    if (!key || blocked || heard.has(key)) return;
    const output = sound();
    if (!output) return;
    if (!introduced && !heard.has("welcome") && retries.get("welcome") !== Infinity) key = "welcome";
    if (retries.has(key) && performance.now() < retries.get(key)) return;
    const line = speech = {key, request:new AbortController()};
    speak(line, output);
}
async function speak(line, {audio, volumeNode, hushMusic}) {
    const {key, request} = line;
    const path = key === "welcome" ? key : "tutorial/" + key;
    const timeout = setTimeout(() => request.abort(), 9000);
    try {
        const response = await fetch("./audio/advisor/" + language + "/" + path + ".mp3", {signal:request.signal});
        if (!response.ok) return;
        const buffer = await audio.decodeAudioData(await response.arrayBuffer());
        if (speech !== line || request.signal.aborted || !sound() || document.hidden) return;
        const clip = audio.createBufferSource();
        clip.buffer = buffer;
        clip.connect(volumeNode);
        clip.onended = () => {
            if (speech !== line) return;
            if (key === "welcome") rememberWelcome();
            guide.classList.remove("speaking");
            chains?.classList.remove("speaking");
            speech = null;
        };
        clip.start();
        hushMusic(clip);
        heard.add(key);
        line.clip = clip;
        guide.classList.add("speaking");
        chains?.classList.add("speaking");
    } catch { /* The same step remains playable with the written prompt. */ }
    finally {
        clearTimeout(timeout);
        if (speech === line && !line.clip) {
            speech = null;
            // Retry a transient failure once, only while this lesson still applies.
            if (!document.hidden) retries.set(key, retries.has(key) ? Infinity : performance.now() + 1500);
        }
    }
}
function node(tag, text, cls) {
    const el = document.createElement(tag);
    if (text) el.textContent = text;
    if (cls) el.className = cls;
    return el;
}
// The place for the guard hut that leads to the rocks. At the screen edge the
// arrow points the way.
let mark, pointing = false;
const spot = node("div", "", "advisor-arrow");
export function tutorialPoint(x, y) {
    if (x === -10000 || !pointing || guide.hidden) spot.hidden = true;
    else mark?.(spot, x, y, "-100%");
}
export function installTutorial(stage, canvas, art, placeMarker) {
    sheets = art;
    mark = placeMarker;
    spot.id = "tutorial-arrow";
    spot.hidden = true;
    spot.setAttribute("aria-hidden", "true");
    spot.style.pointerEvents = "none";
    stage.append(spot);
    guide.id = "tutorial-guide";
    guide.hidden = true;
    guide.innerHTML = '<button aria-expanded="true" aria-controls="guide-body"><span></span><strong></strong><b aria-hidden="true"></b></button><section id="guide-body"><div aria-live="polite"><h3></h3><p></p></div><footer></footer></section>';
    guide.querySelector("button").onclick = () => {
        minimized = !minimized;
        setCollapsed();
        canvas.focus({preventScroll:true});
    };
    stage.append(guide);
}
function setCollapsed() {
    guide.querySelector("button").setAttribute("aria-expanded",String(!minimized));
    guide.querySelector("button b").textContent = minimized ? "+" : "−";
    guide.querySelector("section").hidden = minimized;
}
function pointAt(target, job, u, v) {
    let panel, button = null;
    const menus = document.getElementById("game-menus");
    if (menus.hidden && target) {
        button = document.querySelector('[data-hud="'+target+'"]:enabled:not([hidden])');
    } else if (!menus.hidden && job) {
        panel = menus.querySelector('[data-hub="construction"]:not([hidden])');
        if (panel) button = panel.querySelector('[data-build="'+job+'"][data-action]') ||
            panel.querySelector('[data-choices~="'+job+'"]:not([aria-pressed="true"])');
    }
    // Only building and road actions refer to the selected tile.
    if (button && (panel || target === "build")) mapTutorial(u, v);
    else mapTutorial(-1, -1);
    if (current === button) return;
    current?.classList.remove("lesson-target");
    current = button;
    current?.classList.add("lesson-target");
    if (current && panel) current.scrollIntoView({block:"nearest",inline:"nearest"});
}
export function renderTutorial(level, buildings, counts, action, road, sites, paused, done, popup, militaryAllowed, fastFactor, u, v, stone) {
    const canFastForward = fastFactor > 1;
    if (!level) {
        if (!active) return;
        active = false;
        mapTutorial(-1, -1);
        tutorialAdvisor(null);
        configureJost("");
        chains = null;
        heard.clear();
        showFarewell = false;
        guide.hidden = spot.hidden = true;
        document.getElementById("founding-deposits").classList.remove("guided");
        current?.classList.remove("lesson-target");
        current = null;
        minimized = false;
        finishPending = false;
        last = "";
        return;
    }
    if (!active) {
        active = true;
        tutorialAdvisor(configureJost);
    }
    if (chains && !chains.isConnected) chains = null;
    const introduction = level === 7;
    // Show the example once on completion, after any open building dialog.
    // A resumed settlement that already finished stays on the map.
    if (!done) finishPending = introduction;
    if (introduction && done && finishPending && !popup && !document.getElementById("production-guide")) {
        finishPending = false;
        showFarewell = true;
        showGuide(sheets, null, 0, true);
        chains = document.getElementById("chain-tip");
        if (language && chains) chains.prepend(portrait());
    }
    const hidden = popup || !!chains;
    if (guide.hidden !== hidden) guide.hidden = hidden;
    const touch = coarsePointer.matches;
    const signature = [level,...buildings,...counts,action,road,sites,paused,done,chains?.dataset.lesson,militaryAllowed,
        stone,fastFactor,touch,sheets.iconSize,sheets[types.Castle[0]]?.team,document.documentElement.lang].join("|");
    if (last === signature) {
        // A tab can be replaced while the construction order stays unchanged.
        if (highlightedAction || highlightedJob) pointAt(highlightedAction, highlightedJob, u, v);
        if (language && (speech || lesson && !heard.has(lesson))) narrate(lesson, !chains && (popup || paused));
        return;
    }
    last = signature;
    const [de,en,plan,goal,info,message] = chapters[introduction ? 0 : level-1];
    const labels = introduction ? [] : t(info,message).split(" · ");
    const state = {};
    for (const entry of buildings) {
        const [type, value] = entry.split(":");
        state[type] = Number(value);
    }
    const tasks = introduction ? Object.keys(state) : plan.split(" ");
    const linked = tasks.filter(k=>state[k] >= 2).length;
    const goalStep = tasks.find(k=>!(state[k] >= 2));
    // Without rocks in reach a guard hut comes first: 1 = build one, 2 = one is on its way.
    const noStone = goalStep === "Stonecutter" ? stone : 0;
    const next = noStone ? "Hut" : goalStep;
    pointing = noStone === 1 && state.Hut !== 1;
    if (!pointing) spot.hidden = true;
    if (language) {
        const closing = chains?.dataset.lesson ?? (showFarewell ? "farewell" : null);
        lesson = done ? closing : !state.Castle ? "castle" :
            state[next] === 1 ? "road" : noStone === 2 ? null : lessons[next];
        narrate(lesson, !chains && (popup || paused));
    }
    const job = jobs[next];
    let heading, hint, target, icon = types.Castle.slice(0,2);
    if (done) {
        heading = introduction ? t("Das Netz steht","Network connected") : t("Kapitel geschafft!","Chapter complete!");
        hint = t("Du kannst weiterspielen oder über das Spielmenü zurückkehren.","Keep playing or return via the game menu.");
        if (introduction && language) hint = advisorLabels[language][1];
        if (canFastForward) hint += " " + t("Mit 8× geht es schneller.","Use 8× to speed up.").replace("8×", fastFactor + "×");
    } else if (!state.Castle) {
        if (action === "BuildCastle") {
            heading = t("Hauptburg errichten","Build your castle");
            hint = t("Vergleiche Burgplätze bei Wald und Felsen. Die Balken schätzen Gold, Eisen, Kohle und Stein im Umkreis. Wähle unten die Hauptburg.",
                "Compare castle sites near trees and rocks. Bars estimate nearby gold, iron, coal and stone. Choose Castle below.");
            target = "build";
        } else {
            heading = t("Wähle einen Burgplatz","Choose a castle site");
            hint = t("Wähle ein Burgsymbol auf freier Fläche bei Wald und Felsen. Dann siehst du die Bodenschätze im Umkreis.",
                "Select a castle symbol on open land near trees and rocks to see nearby deposits.");
            if (!sites) target = "sites";
        }
    } else if (road) {
        heading = t("Den Weg abschliessen","Finish the road");
        hint = (touch ? t("Tippe auf eine Fahne oder einen eigenen Weg. Am Anschluss entsteht automatisch eine Fahne.","Tap a flag or one of your roads. A new junction gets a flag automatically.") : t("Klicke auf eine Fahne oder einen eigenen Weg. Am Anschluss entsteht automatisch eine Fahne. Esc bricht ab.","Click a flag or one of your roads. A new junction gets a flag automatically. Esc cancels."));
        icon = [10,1];
    } else if (job) {
        heading = t(job[0], job[1]);
        icon = job.slice(4);
        const mine = next.endsWith("Mine");
        const large = !mine && !["Hut","Fisher","Stonecutter","Lumberjack","Mill"].includes(next);
        if (state[next] === 1) {
            const selected = action === "BuildRoad:" + next;
            hint = selected ? t("Starte den Wegbau. Verbinde die Baustelle mit der Burgfahne oder einem Weg zur Burg.","Start a road. Connect the site to the castle flag or a road to the castle.") :
                t("Wähle die Fahne vor der Baustelle. Ein Weg zur Hauptburg bringt Bauarbeiter und Material.","Select the flag at the site. A road to the castle brings builders and materials.");
            if (selected) target = "build";
        } else if (noStone === 2) {
            heading = t("Dein Gebiet wächst","Your territory is growing");
            hint = t("Sobald ein Ritter in die Wachhütte einzieht, gewinnst du Land in Richtung der Felsen.","Once a knight moves into the guard hut, you gain land towards the rocks.");
            if (canFastForward) target = "fast";
        } else if (!militaryAllowed && ["Hut","Tower","Fortress"].includes(next)) {
            hint = (touch ? t("Lass mindestens drei Felder Abstand zum nächsten Militärgebäude.","Leave at least three tiles between military buildings.") : t("Zu nah an einem anderen Militärgebäude. Wähle einen Platz mit mindestens drei Feldern Abstand. Mit B siehst du die Bauplätze.","Another military building is too close. Leave at least three tiles between them. Press B to show sites."));
            if (!sites) target = "sites";
        } else if (mine ? action === "BuildMine" : action === "BuildLarge" || (!large && action === "BuildSmall")) {
            target = "build";
            hint = t(job[2],job[3]) + " " + t("Öffne das Baumenü und folge der Markierung.","Open the build menu and follow the highlight.");
        } else {
            if (!sites) target = "sites";
            hint = t(job[2],job[3]) + " " + (!sites ? (touch ? t("Tippe auf Bauplätze.","Tap Sites.") : t("Zeige mit B die Bauplätze.","Press B to show sites.")) :
                mine ? t("Wähle einen Minenplatz.","Choose a mine site.") :
                large ? t("Wähle ein grosses Haussymbol.","Select a large house symbol.") :
                t("Wähle ein Haussymbol.","Select a house symbol."));
        }
        if (noStone === 1 && state[next] !== 1) {
            heading = t("Zuerst zum Stein","Reach the rocks first");
            hint = t("Auf deinem Land gibt es keinen Stein. Baue zuerst eine Wachhütte in Richtung der Felsen. Der Pfeil zeigt den Platz.","There is no stone on your land. First build a guard hut towards the rocks. The arrow shows the spot.");
        }
    } else {
        heading = t("Das Netz steht","Network connected");
        hint = level === 6
            ? t("Besetze die Grenzposten mit Rittern. Klicke auf ein erreichbares feindliches Militärgebäude, um den Angriff zu planen.","Staff border posts with knights. Click an enemy military building in range to plan an attack.")
            : t("Träger liefern die Waren. Prüfe bei Stillstand die Wege und Vorräte.","Carriers deliver goods. Check roads and supplies if production stalls.");
        if (level !== 6 && canFastForward) hint += " " + t("Mit 8× geht es schneller.","Use 8× to speed up.").replace("8×", fastFactor + "×");
        target = level === 6 ? "map" : canFastForward ? "fast" : null;
        icon = [5,4];
    }
    if (paused && !done) {
        target = "play";
        heading = t("Spiel pausiert","Game paused");
        hint = (touch ? t("Tippe auf Spielen, um fortzufahren.","Tap Play to resume.") : t("Mit P oder Spielen läuft die Zeit wieder weiter.","Press P or Play to resume."));
    }
    document.getElementById("founding-deposits").classList.toggle("guided", target === "build" && !state.Castle);
    highlightedAction = done ? null : target;
    highlightedJob = !done && !paused && (noStone === 1 ? state[next] !== 1 : !state[next]) && state.Castle ? next : null;
    pointAt(highlightedAction, highlightedJob, u, v);
    if (done && guide.dataset.job !== "done") minimized = false;
    setCollapsed();
    guide.dataset.chapter = level;
    guide.dataset.job = done ? "done" : next || "";
    const progress = introduction ? (done ? tasks.length : Math.min(linked + 1, tasks.length)) + "/" + tasks.length : level + "/6";
    guide.querySelector("button span").textContent = progress + " · " + t(de,en);
    const title = guide.querySelector("h3");
    if (sheets[icon[0]]) title.replaceChildren(sprite(sheets,...icon),heading);
    else title.textContent = heading;
    guide.querySelector("p").textContent = hint;
    guide.querySelector("footer").replaceChildren(...labels.map((label,i)=>{
        const count = counts[i] ?? 0;
        const complete = done || (goal ? count >= goal : count === 0);
        return node("span",label+" "+(goal ? Math.min(count,goal)+"/"+goal : count), complete ? "met" : "");
    }));
}
