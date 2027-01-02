// The map owns all positions, paths and commands. Only a pending selection lives in the HUD.
import { sea } from "./sea-words.js";
import { paintMachine, phase } from "./siege-machine.js";
const captions = {
 de:"Tribock|An einer Fahne|Bewegen|Aufstellen|Angreifen|Anhalten|Schutzritter|Nachladen|Abbauen|Entfernen|Angreifen|Reparieren|Steinlager|Zurückrufen|Schliessen|Bestätigen|Zwei Ritter zum Spannen|Ziel nicht erreichbar|Gemeinsame Salve|Ein Tribock je Hauptburg und Lager|Bäume fällen|Fällaufträge stoppen|Ein Tribock je fertiger Burg|Weg versperrt|Automatisch bewachen",
 en:"Trebuchet|At a flag|Move|Deploy|Aim|Stop|Guards|Reload|Pack up|Remove|Attack|Repair|Stone depot|Recall|Close|Confirm|Two knights to wind|Target unreachable|Fire together|One trebuchet per main castle and per warehouse|Fell trees|Stop felling trees|One trebuchet per completed fortress|Way blocked|Guard automatically",
 fr:"Trébuchet|À un drapeau|Déplacer|Déployer|Viser|Arrêter|Gardes|Recharger|Replier|Retirer|Attaquer|Réparer|Dépôt de pierres|Rappeler|Fermer|Confirmer|Deux chevaliers pour armer|Cible inaccessible|Tir groupé|Un trébuchet par château principal et par entrepôt|Abattre des arbres|Arrêter la coupe|Un trébuchet par forteresse achevée|Chemin bloqué|Garde automatique",
 it:"Trabucco|A una bandiera|Sposta|Schiera|Mira|Ferma|Guardie|Ricarica|Ripiega|Rimuovi|Attacca|Ripara|Deposito di pietre|Richiama|Chiudi|Conferma|Due cavalieri per caricare|Bersaglio irraggiungibile|Salva congiunta|Un trabucco per castello principale e per magazzino|Abbatti alberi|Interrompi il taglio|Un trabucco per ogni fortezza completata|Strada bloccata|Guardia automatica",
 es:"Trabuquete|Junto a una bandera|Mover|Desplegar|Apuntar|Parar|Guardias|Recargar|Recoger|Quitar|Atacar|Reparar|Depósito de piedra|Retirar|Cerrar|Confirmar|Dos caballeros para tensar|Objetivo inalcanzable|Disparo conjunto|Un trabuquete por castillo principal y por almacén|Talar árboles|Detener la tala|Un trabuquete por cada fortaleza terminada|Camino bloqueado|Guardia automática",
 nl:"Blijde|Bij een vlag|Verplaatsen|Opstellen|Richten|Stoppen|Wachters|Herladen|Inklappen|Verwijderen|Aanvallen|Herstellen|Steenopslag|Terugroepen|Sluiten|Bevestigen|Twee ridders om te spannen|Doel onbereikbaar|Samen vuren|Eén blijde per hoofdburcht en per pakhuis|Bomen vellen|Stop met kappen|Eén blijde per voltooide vesting|Weg versperd|Automatisch bewaken",
 pt:"Trabuco|Numa bandeira|Mover|Montar|Mirar|Parar|Guardas|Recarregar|Desmontar|Remover|Atacar|Reparar|Depósito de pedra|Chamar de volta|Fechar|Confirmar|Dois cavaleiros para armar|Alvo inacessível|Disparo conjunto|Um trabuco por castelo principal e por armazém|Derrubar árvores|Parar o corte|Um trabuco por fortaleza concluída|Caminho bloqueado|Guarda automática",
 pl:"Trebusz|Przy fladze|Przesuń|Rozstaw|Celuj|Zatrzymaj|Straż|Przeładuj|Złóż|Usuń|Atakuj|Napraw|Skład kamieni|Odwołaj|Zamknij|Potwierdź|Dwóch rycerzy do naciągu|Cel poza zasięgiem|Wspólna salwa|Jeden trebusz na zamek główny i na każdy magazyn|Ścinaj drzewa|Przerwij wycinkę|Jeden trebusz na każdą ukończoną twierdzę|Droga zablokowana|Automatyczna straż",
 tr:"Mancınık|Bir bayrağın yanına|Taşı|Kur|Nişan al|Dur|Muhafızlar|Doldur|Topla|Kaldır|Saldır|Onar|Taş deposu|Geri çağır|Kapat|Onayla|Germek için iki şövalye|Hedefe ulaşılamıyor|Birlikte ateş et|Ana kale ve her depo için bir mancınık|Ağaç kes|Kesimi durdur|Tamamlanan her hisar için bir mancınık|Yol kapalı|Otomatik koruma",
 sv:"Blida|Vid en flagga|Flytta|Ställ upp|Sikta|Stanna|Vakter|Ladda om|Fäll ihop|Ta bort|Anfall|Reparera|Stenlager|Kalla tillbaka|Stäng|Bekräfta|Två riddare för att spänna|Målet kan inte nås|Gemensam salva|En blida per huvudborg och förråd|Fäll träd|Avbryt avverkningen|En blida per färdig fästning|Vägen är spärrad|Bevaka automatiskt",
 zh:"配重投石机|需在旗帜旁|移动|架设|瞄准|停止|护卫|装填|收起|移除|攻击|修复|石料仓|召回|关闭|确认|需要两名骑士上弦|无法到达目标|齐射|每座主堡和每座仓库各可建一台投石机|砍树|停止砍树|每建成一座要塞，可建造一台配重投石机|道路受阻|自动护卫",
 hi:"गुलेल|झंडे के पास|चलाएँ|तैनात करें|निशाना लगाएँ|रोकें|रक्षक|फिर भरें|समेटें|हटाएँ|हमला|मरम्मत|पत्थर भंडार|वापस बुलाएँ|बंद करें|पुष्टि करें|खींचने के लिए दो योद्धा चाहिए|लक्ष्य पहुँच से बाहर है|एक साथ हमला|मुख्य किले और हर गोदाम के लिए एक गुलेल|पेड़ काटें|कटाई रोकें|हर तैयार दुर्ग पर एक गुलेल|रास्ता बंद है|अपने आप पहरा",
 ar:"منجنيق|عند راية|تحريك|نصب|تصويب|توقف|الحرس|تلقيم|طي|إزالة|هجوم|إصلاح|مخزن حجارة|استدعاء|إغلاق|تأكيد|يلزم فارسان للشد|الهدف بعيد المنال|إطلاق جماعي|منجنيق واحد للقلعة الرئيسية وآخر لكل مخزن|قطع الأشجار|إيقاف قطع الأشجار|منجنيق واحد لكل حصن مكتمل|الطريق مسدود|حراسة تلقائية"
};
// What can stand in the way, in the order of Tribock.BarrierKind.
const obstacles = {
 de:"Bäume|Felsen|Gebäude|Fahne|Berg|Wasser|Steilhang|Brücke|Pflanzen|Strasse|Tribock|Waren an der Fahne",
 en:"trees|rocks|building|flag|mountain|water|steep slope|bridge|plants|road|trebuchet|goods at the flag",
 fr:"arbres|rochers|bâtiment|drapeau|montagne|eau|pente raide|pont|plantes|route|trébuchet|marchandises au drapeau",
 it:"alberi|rocce|edificio|bandiera|montagna|acqua|pendio ripido|ponte|piante|strada|trabucco|merci alla bandiera",
 es:"árboles|rocas|edificio|bandera|montaña|agua|pendiente pronunciada|puente|plantas|camino|trabuquete|mercancías en la bandera",
 nl:"bomen|rotsen|gebouw|vlag|berg|water|steile helling|brug|planten|weg|blijde|goederen bij de vlag",
 pt:"árvores|rochas|edifício|bandeira|montanha|água|encosta íngreme|ponte|plantas|estrada|trabuco|mercadorias na bandeira",
 pl:"drzewa|skały|budynek|flaga|góra|woda|stromy stok|most|rośliny|droga|trebusz|towary przy fladze",
 tr:"ağaçlar|kayalar|bina|bayrak|dağ|su|dik yamaç|köprü|bitkiler|yol|mancınık|bayraktaki mallar",
 sv:"träd|klippor|byggnad|flagga|berg|vatten|brant sluttning|bro|växter|väg|blida|varor vid flaggan",
 zh:"树木|岩石|建筑|旗帜|山地|水域|陡坡|桥梁|植物|道路|投石机|旗帜旁的货物",
 hi:"पेड़|चट्टानें|इमारत|झंडा|पहाड़|पानी|खड़ी ढलान|पुल|पौधे|सड़क|गुलेल|झंडे पर सामान",
 ar:"أشجار|صخور|مبنى|راية|جبل|ماء|منحدر حاد|جسر|نباتات|طريق|منجنيق|بضائع عند الراية"
};
const obstacleName = n => (obstacles[document.documentElement.lang] || obstacles.en).split("|")[n];
const flagArt='<path fill="#c08a4a" d="M8 3h3v26H8z"/><path fill="#4fd0dc" d="M11 4l16 5-16 7z"/>';
const obstacleArt = [
    '<path fill="#8a4f28" d="M14 21h4v9h-4z"/><path fill="#6cc04c" d="M16 2l9 11h-4l7 10H4l7-10H7z"/>',
    '<path fill="#9fb0ba" d="M3 27l4-14 9-7 9 7 4 14z"/><path fill="#e6eff2" d="M7 13l9-7 2 9-7 4z"/>',
    '<path fill="#e3c08a" d="M7 15h18v13H7z"/><path fill="#d9533a" d="M2 16L16 4l14 12z"/><path fill="#5d3318" d="M13 20h6v8h-6z"/>',
    flagArt,
    '<path fill="#8b97a0" d="M1 28L13 6l6 11 3-4 9 15z"/><path fill="#fff" d="M13 6l6 11-6-3-5 2z"/>',
    '<path fill="none" stroke="#6fd3f2" stroke-width="4" stroke-linecap="round" d="M4 11q4-5 8 0t8 0 8 0M4 21q4-5 8 0t8 0 8 0"/>',
    '<path fill="#b08d58" d="M3 28L27 5v23z"/><path fill="none" stroke="#fff0c2" stroke-width="3" d="M3 22L20 5"/>',
    '<path fill="none" stroke="#d99a55" stroke-width="4" d="M3 14q13-9 26 0M3 25q13-9 26 0M9 12v9M16 10v9M23 12v9"/>',
    '<path fill="#8bc653" d="M14 29V16Q5 17 4 6q9 1 11 8 1-9 12-11-1 12-9 13v13z"/>',
    '<path fill="#d8b06c" d="M12 3h8l8 26H4z"/><path stroke="#7a5427" stroke-width="2.5" stroke-dasharray="4 3" d="M16 4v25"/>',
    '<path fill="none" stroke="#d99a55" stroke-width="3.5" d="M4 22h24M9 21L25 4M11 21l6-11 4 11"/><g fill="#8a4f28" stroke="#ffe0a0" stroke-width="2"><circle cx="9" cy="25" r="4"/><circle cx="23" cy="25" r="4"/></g>',
    flagArt+'<path fill="#e0a860" stroke="#5d3318" stroke-width="1.5" d="M14 18h14v11H14z"/><path stroke="#5d3318" stroke-width="1.5" d="M14 23h14M21 18v11"/>'
];
const label = n => (captions[document.documentElement.lang] || captions.en).split("|")[n];
export const siegeName=()=>label(0), siegePicture=()=>art(0), depotName=()=>label(12), depotPicture=()=>art(1), repairPicture=()=>art(3);
function el(tag, cls) {
    const node=document.createElement(tag);
    if (cls) node.className=cls;
    return node;
}
function art(n) { return el("i","siege-art siege-art-"+n); }
// A folded version of the very same engine, with its arm lowered for travel.
function packedCart() {
    const canvas=el("canvas","packed-cart");
    canvas.width=canvas.height=144;
    const c=canvas.getContext("2d");
    c.save();
    c.translate(66,117);c.scale(3.8,3.8);
    paintMachine(c,{state:phase.idle,progress:0,bearing:-.24,aim:-.24,team:0,
        ranks:[],stones:0,icon:true});
    c.restore();
    const arrow=new Path2D("M18 55 Q48 0 99 39 L109 23 L121 68 L76 63 L89 51 Q57 25 18 55 Z");
    const fill=c.createLinearGradient(0,19,0,67);
    fill.addColorStop(0,"#fff8c3");fill.addColorStop(1,"#efa125");
    c.lineJoin="round";c.strokeStyle="#392219";c.lineWidth=9;c.stroke(arrow);
    c.fillStyle=fill;c.fill(arrow);
    c.lineWidth=2;c.strokeStyle="#ffdf86";c.stroke(arrow);
    return canvas;
}
// The same four directions mark the command and the pending destination.
export function moveIcon() {
    const icon=el("canvas","siege-move");
    icon.width=icon.height=144;
    icon.setAttribute("aria-hidden","true");
    const c=icon.getContext("2d");
    c.translate(72,72);
    const arrow=new Path2D("M0 -67 L26 -36 L11 -36 L11 -9 L-11 -9 L-11 -36 L-26 -36 Z");
    const gold=c.createLinearGradient(-20,-50,17,-21);
    gold.addColorStop(0,"#fff8c4");gold.addColorStop(.55,"#ffca4e");gold.addColorStop(1,"#d47a12");
    c.lineJoin="round";
    for(let i=0;i<4;i++) {
        c.lineWidth=8;c.strokeStyle="#341b10";c.stroke(arrow);
        c.fillStyle=gold;c.fill(arrow);
        c.lineWidth=2;c.strokeStyle="#ffe9a4";c.stroke(arrow);
        c.fillStyle="#fff6bc";c.fill(new Path2D("M0 -62 L-18 -40 L-7 -40 L-7 -19 L-2 -19 Z"));
        c.rotate(Math.PI/2);
    }
    for(const [r,color] of [[19,"#351c0e"],[15,"#ffcc61"],[11,"#18372e"],[7,"#61e3d9"]]) {
        c.fillStyle=color;
        c.beginPath();c.arc(0,0,r,0,Math.PI*2);c.fill();
    }
    return icon;
}
function salvo() {
    const volley=el("span","siege-volley");
    volley.append(art(2),art(2));
    return volley;
}
function button(n,icon,act) {
    const b=el("button");
    b.type="button";
    b.dataset.tip=label(n);
    b.setAttribute("aria-label",b.dataset.tip);
    b.append(icon);
    b.onclick = e => { e.stopPropagation(); act(); };
    return b;
}
export function stoneFlagButton() {
    const b=el("button");
    b.dataset.build="StoneFlag";
    b.dataset.action="Build:StoneFlag";
    b.className="guard";
    b.dataset.tip=label(12);
    const title=el("span");
    title.textContent=label(12);
    b.append(art(1),title);
    return b;
}
export function siegeBuild(grid,choices,invoke) {
    const token=[...choices].find(x=>x.startsWith("siege:"));
    if (!token) return;
    const id=token.slice(6);
    const disabled=id==="locked" || id==="full";
    const fortress=choices.has("fortressSiege");
    const fort=grid.querySelector('[data-build="Fortress"]');
    if(fortress && fort) {
        const badge=el("i","fortress-bonus");
        badge.setAttribute("aria-hidden","true");
        badge.append(art(0));
        fort.append(badge);
        fort.dataset.tip += " · " + label(22);
        fort.setAttribute("aria-label",fort.dataset.tip);
    }
    const price=fortress?22:19;
    const b=button(id==="full"?price:disabled?1:0,art(0),()=> {
        if(!disabled) invoke("SiegeAction",0,+id,0);
    });
    b.dataset.build="Tribock";
    b.dataset.cost="6,0,2";
    b.className="guard";
    if(disabled) b.setAttribute("aria-disabled","true");
    b.dataset.tip=label(0)+" · "+(id==="locked"?label(1)+" · ":"")+label(price);
    b.setAttribute("aria-label",b.dataset.tip);
    const title=el("span");
    title.textContent=label(0);
    b.append(title);
    if (choices.has("StoneFlag")) {
        const pair=el("div","siege-pair");
        pair.append(b,stoneFlagButton());
        grid.append(pair);
    } else grid.append(b);
}
let hoverFrame=0,hoverPoint=null;
export function previewSiegeRoute(point) {
    if(mode!==1 || choice!==null || !selected)return;
    hoverPoint=point;
    if(hoverFrame)return;
    hoverFrame=requestAnimationFrame(()=>{
        hoverFrame=0;
        if(mode!==1 || choice!==null || !selected)return;
        if(hoverPoint)send("SiegeTap",...hoverPoint(),15,selected.id);
        else clearAim();
    });
}

let dock,markers,place,send,good,knight,demolish,selected,mode=0,choice=null,timer,last="",blockedWay=false;
const clearAim=()=>send("SiegeTap",0,0,-1,0);
function close(reset=true) {
    if(!dock)return;
    if(reset && mode)clearAim();
    if(reset && (selected?.kind==="own"))send("SelectSiege",0);
    cancelAnimationFrame(hoverFrame);hoverFrame=0;
    selected=null; mode=0; choice=null; last=""; blockedWay=false;
    clearInterval(timer);
    dock.hidden=true;
    dock.replaceChildren();
}
// The game has already selected the engine. Avoid calling back into .NET during HUD rendering.
export function openSiegeLetter(data) {
    if(!dock)return;
    if(data)open(data,true);
    else close(false);
}
function open(data,fromLetter=false) {
    if(!data)return;
    close(!fromLetter);
    const [kind,id]=data.split(",");
    selected={kind,id:+id};
    if(kind==="own" && !fromLetter)send("SelectSiege",selected.id);
    dock.hidden=false;
    draw(data);
    timer=setInterval(refresh,300);
}
// The next one from the buttons beside the toolbar.
export const wagonChosen=()=>selected?.kind==="own"?selected.id:0;
export function showWagon(id) {
    if(!send("ShowWagon",id))return;
    open(send("SiegeInfo","own",id));
}
function refresh() {
    if(!selected || document.hidden)return;
    const data=send("SiegeInfo",selected.kind,selected.id);
    if(!data)return close();
    if(data!==last) draw(data);
    if(!blockedWay || mode!==1 || choice!==null)return;
    const tile=send("SiegeTap",0,0,18,selected.id);
    if(tile){blockedWay=false;choice=+tile;draw(last);}
}
export function orderSelectedSiege(point) {
    if(selected?.kind!=="own")return false;
    const info=send("SiegeInfo","own",selected.id).split(",");
    const action=+info[2]===phase.ready && +info[10] ? (mode===16?16:3) :
        (+info[2]===phase.idle || +info[2]===phase.drive) && !+info[7] && !+info[14] && +info[4] ? 1 : 0;
    if(!action || mode && mode!==action)return false;
    const tile=send("SiegeTap",...point,action,selected.id);
    if(tile?.[0]==="!"){mode=action;missed(action,tile);}
    else if(tile && action===1) {
        if(!send("SiegeAction",action,selected.id,+tile))failure();
        else { mode=0;choice=null;clearAim();refresh(); }
    } else if(tile)shoot(action,tile);
    else missed(action);
    return true;
}
export function siegeTap(p,invoke) {
    if(!dock)return false;
    if(!p){const used=!!selected; close();return used;}
    // Routes, shots and tree orders accept map targets.
    if(mode && mode!==1 && mode!==3 && mode!==16 && mode!==17){close();return true;}
    const data=invoke("SiegeTap",...p,mode,selected?.id??0);
    if(mode) {
        if(mode===17) {
            if(data)command(17,+data);
            else choose(0);
            return true;
        }
        if((mode===3 || mode===16) && data) { shoot(mode,data); return true; }
        if(!data || data[0]==="!") { missed(mode,data); return true; }
        choice=+data;
        draw(last);
        return true;
    }
    const repeat=selected && data?.startsWith(selected.kind+","+selected.id+",");
    close();
    if(!data || repeat && data.startsWith("repair,"))return false;
    if(data!=="attack" && data!=="site")open(data);
    return true;
}
// A place out of reach only drops that choice. The order stays open for the next tap.
function missed(action,blocked="") {
    if(mode){choice=null;draw(last);}
    else if(action!==1)clearAim();
    blockedWay=!!blocked;
    failure(action,blocked);
    const kinds=(blocked||"").slice(1).split(",").filter(Boolean);
    if(kinds.length)window.dispatchEvent(new CustomEvent("wimpeltal-siege-blocked",{detail:kinds}));
}
let noteTimer;
// Only a missed target needs words. Other refusals just flash.
function failure(action=mode||1,blocked="") {
    clearTimeout(noteTimer);
    dock.querySelector(".siege-note")?.remove();
    const note=el("span","siege-note");
    note.setAttribute("role","status");
    dock.append(note);
    const names=(blocked||"").slice(1).split(",").filter(Boolean).map(obstacleName).join(", ");
    note.textContent=action===1?label(23)+(names && ": "+names):[3,16].includes(action)?label(17):"";
    noteTimer=setTimeout(()=>note.remove(),action===1?6500:2200);
    dock.animate([{outline:"2px solid #ff7944"},{outline:"2px solid transparent"}],460);
}
// A field on land, or "s" and the number of a ship.
const shoot=(action,to)=>to[0]==="s"?command(19,+to.slice(1)):command(action,+to);
function command(action,value=0,id=selected.id) {
    if(!send("SiegeAction",action,id,value)){failure(action);return;}
    if(action===5 || action===6 || action===17 || action===20)refresh();
    // The engine stays selected after every order, so the next one is a tap away.
    else if(selected.kind==="own") {
        mode=0; choice=null; clearAim();
        refresh();
        // Online the order is only queued, the data stays the same for a moment.
        if(selected)draw(last);
    }
    else close();
}
function choose(action,value=null) {
    if(mode)clearAim();
    mode=action; choice=value; blockedWay=false;
    if(action===3 || action===16 || action===17)send("SiegeTap",-1,-1,action,selected.id);
    draw(last);
}
function draw(data) {
    const [kind,...raw]=data.split(",");
    const [id,a,b,c,d,blockedVolley,fighting,load,deploy,fire,stop,volley,trees,cutting,lurks,auto]=raw.map(Number);
    if(kind==="own" && mode && (mode===1 ? a!==1||fighting||!c||cutting : mode===17 ? !trees||fighting : mode===3 ? !fire : mode===16 ? !volley : a!==0||fighting)){mode=0;choice=null;clearAim();}
    const key=[kind,id,a,b,c,d,fighting,load,deploy,fire,stop,volley,mode,choice,blockedVolley,trees,cutting,lurks,auto].join(",");
    last=data;
    if(key===dock.dataset.key && dock.children.length)return;
    dock.dataset.key=key;
    const held=dock.contains(document.activeElement)?[...dock.querySelectorAll("button")].indexOf(document.activeElement):-1;
    const tip=held<0?"":document.activeElement.dataset.tip+document.activeElement.textContent;
    const sameTip=b=>b.dataset.tip+b.textContent===tip;
    if(held>=0)queueMicrotask(()=>{
        const all=[...dock.querySelectorAll("button:enabled")];
        (all.find(sameTip)||all[Math.min(held,all.length-1)])?.focus({preventScroll:true});
    });
    dock.classList.toggle("siege-repair",kind==="repair");
    dock.setAttribute("aria-label",label(kind==="repair"?11:kind==="depot"?12:0));
    dock.replaceChildren();
    if(mode)dock.setAttribute("aria-label",label(mode===17?20:mode===16?18:mode===3?10:mode===1?2:15));
    function add(n,img,action,disabled=false,cls="") {
        const bt=button(n,img,action);
        bt.disabled=disabled;bt.className=cls;
        dock.append(bt);
        return bt;
    }
    function goods(type,amount,total=amount) {
        if(!total)return;
        const row=el("div","siege-stock");
        for(let i=0;i<total;i++) {
            const item=good(type);
            if(i>=amount)item.classList.add("absent");
            row.append(item);
        }
        dock.append(row);
    }
    function adjust(n,value,limit,fn,minimum=0) {
        add(n,"−",()=>fn(value-1),value<=minimum);
        const count=el("strong");
        count.append(knight(),String(value));
        dock.append(count);
        add(n,"+",()=>fn(value+1),value>=limit);
    }
    if(kind==="own") {
        const crew=el("div","siege-crew");
        const operating=a===phase.raise || a===phase.wind || a===phase.throw || a===phase.ready && stop;
        adjust(6,d,6,n=>command(5,n),operating?2:a===phase.drive?1:0);
        dock.querySelector("strong").lastChild.textContent=c===d?String(c):c+"/"+d;
        if(auto<2)
            add(24,el("i","siege-watch"),()=>command(20,auto?0:1),false,auto?"watch yes":"watch")
                .setAttribute("aria-pressed",String(!!auto));
        crew.append(...dock.children);
        if(fighting) {
            const warning=el("span","siege-attack");
            warning.dataset.tip=raw.slice(16).join(",");
            warning.setAttribute("role","img");
            warning.setAttribute("aria-label",warning.dataset.tip);
            crew.append(warning);
        }
        dock.append(crew);
    }
    function treeTool() {
        const active=mode===17;
        const toggle=add(20,el("i","siege-cut"),()=>choose(active?0:17),!!fighting,active?"yes":"");
        toggle.setAttribute("aria-pressed",String(active));
    }
    if(mode===17) {
        // Each tree tap already placed its order. Toggle only the selection tool.
        treeTool();
        if(cutting===1)add(21,el("i","siege-cut"),()=>command(18),false,"stop-cut");
        return;
    }
    if(mode) {
        dock.append(mode===16?salvo():mode===3?art(2):mode===1?moveIcon():demolish());
        if(mode!==3 && mode!==16)add(15,"✓",()=>command(mode,choice),choice===null,mode===12?"danger":"yes");
        add(14,"×",()=>choose(0));
        return;
    }
    if(kind==="depot"){
        dock.append(art(1));goods(9,a,6);
        add(9,demolish(),()=>choose(12,0),false,"danger");
    }
    if(kind==="repair"){
        goods(7,b); goods(9,c);
        const action=add(d<0?11:5,d<0?art(3):Object.assign(el("span"),{textContent:"■"}),()=>command(d<0?10:13,id,a),false,d<0?"yes":"");
        action.append(label(d<0?11:5));
    }
    if(kind==="own"){
        const parked=a===phase.idle || a===phase.ready && !stop;
        if(parked){
            if(a===phase.idle && (c || fighting || cutting))add(2,moveIcon(),()=>choose(1),!!fighting || !!cutting);
            if(deploy || a===phase.idle && fighting)add(3,art(0),()=>command(2),!deploy);
            if(a===phase.ready)add(8,packedCart(),()=>command(7),!!fighting || !!cutting);
            if(trees)treeTool();
            if(fire || a===phase.ready && fighting)add(10,art(2),()=>choose(3),!fire,"fire");
            if(volley || blockedVolley)add(18,salvo(),()=>choose(16),!volley,"fire");
            if(load===1)add(7,art(1),()=>command(6));
        } else if(stop)add(5,"■",()=>command(4));
        if(cutting===1)add(21,el("i","siege-cut"),()=>command(18),false,"stop-cut");
        if(lurks){
            const wait=el("span","ship-ask");
            wait.textContent=sea("lurks");
            dock.append(wait);
        }
        goods(9,b,6);
    }
    // Outside tap and Escape close the dock. Only a pending order needs a cancel button.
}
export function siegePins(text,reset) {
    if(!markers)return;
    if(reset)close(false);
    const keep=new Set();
    for(const entry of text.split(";")){
        if(!entry)continue;
        const [kind,id,x,y]=entry.split(",");
        const key=kind+id;
        keep.add(key);
        let pin=markers.get(key);
        if(!pin){
            if(kind==="r"){
                pin=button(12,art(1),()=>send("SiegeAction",11,+id,0));
                pin.className="siege-road-depot";
                dock.parentElement.append(pin);
                markers.set(key,pin);
                continue;
            }
            pin=el("i");
            pin.className="siege-pin pin-"+(kind==="z"?"a":kind==="y"?"v":kind);
            if(kind==="l")pin.append(good(9));
            if(kind[0]==="o") {
                pin.className="siege-pin pin-o";
                pin.innerHTML='<svg viewBox="0 0 32 32">'+obstacleArt[+kind.slice(1)]+"</svg>";
            }
            dock.parentElement.append(pin);
            markers.set(key,pin);
        }
        if(kind!=="r")place(pin,+x,+y,"-50%");
    }
    for(const [key,pin] of markers)if(!keep.has(key)){pin.remove();markers.delete(key);}
}
export function installSiege(stage,invoke,placeMarker,item,guard,remove) {
    dock=el("div","siege-orders");
    dock.hidden=true;dock.setAttribute("role","group");
    stage.append(dock);
    // The crew and the actions can wrap separately. Reserve the actual
    // height for mail only when it changes, never in the simulation loop.
    const letter=stage.querySelector("#letter");
    if(letter)new ResizeObserver(()=>{
        letter.style.setProperty("--orders-height",dock.offsetHeight+"px");
    }).observe(dock);
    markers=new Map();place=placeMarker;send=invoke;good=item;knight=guard;demolish=remove;
    window.addEventListener("keydown",e=>{
        if(e.key==="Escape" && selected){e.stopImmediatePropagation();e.preventDefault();mode?choose(0):close();}
    },true);
}
