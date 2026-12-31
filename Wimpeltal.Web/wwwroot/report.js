import { playerName } from "./profile-sync.js";
import { sprite } from "./construction.js";
import { multiplayerName, playerPortrait } from "./avatar.js";
import { playerMark, playerMarkText, playerDash } from "./player-marks.js";
import { fingerSlider } from "./touch-slider.js";

// Metric order matches Game.RecordPlayerHistory. All curves show the share
// of the same realm-wide total, including the last point from live scores.
const metrics = [
    ["Punkte","Score",5,4],
    ["Gebiet","Territory",5,8],
    ["Gebäude","Buildings",16,0],
    ["Militär","Military",15,22]
];

// Per player: colour block, the curves with their live point, then morale,
// strength and the knights of each rank (-1: not known of an opponent).
const armyValues = 7;
const blockSize = count => 4 + metrics.length*(count+1) + armyValues;

function realmName(portrait, name) {
    return multiplayerName(portrait) || portrait===11 && playerName() || name;
}

// Troop strength and morale of every realm, for the comparison in the military menu.
export function armies({names,values,slots,self}) {
    const stride = blockSize(values[2]);
    return names.map((name,i) => {
        const base = 3 + i*stride, end = base + stride;
        const [morale,strength,...ranks] = values.slice(end-armyValues,end);
        return {name:realmName(values[base],name),portrait:values[base],slot:slots[i],self:slots[i] === self,
            color:"rgb(" + values.slice(base+1,base+4).join(",") + ")",morale,strength,ranks};
    });
}

function time(seconds) {
    const pad = n => String(n).padStart(2,"0");
    const hours = Math.floor(seconds/3600);
    return (hours ? hours + ":" : "") + pad(Math.floor(seconds/60)%60) + ":" + pad(seconds%60);
}

// The smallest round scale that holds every curve, with three to six lines.
export function chartScale(low, high) {
    for (const step of [1,2,5,10,20,25]) {
        let from = Math.floor(low/step), to = Math.max(Math.ceil(high/step),from+3);
        const over = Math.max(0,to-Math.floor(100/step));
        from = Math.max(0,from-over);
        to -= over;
        if (to-from <= 6) return {from:from*step,to:to*step,lines:to-from,step};
    }
}

function buildReport(root, sheets, t, names, values, stride) {
    root.innerHTML = `
        <div class="report-metrics"></div>
        <div class="report-plot">
          <div class="report-grid">
            <div class="report-axis"></div>
            <svg viewBox="0 0 1000 100" preserveAspectRatio="none" aria-hidden="true"></svg>
            <div class="report-cursor"></div>
            <div class="report-trace" aria-hidden="true" hidden></div>
            <input type="range" min="0" max="1000" value="1000">
          </div>
          <div class="report-times"><span></span><span class="report-unit"></span><span></span></div>
        </div>
        <div class="report-teams"></div>`;
    const get = selector => root.querySelector(selector);
    const svg = get("svg"), slider = get("input"), trace = get(".report-trace");
    get(".report-unit").textContent = t("Spielzeit","Game time");
    slider.setAttribute("aria-label",t("Spielzeit","Game time"));
    // The curves run left to right in every language.
    slider.dir = "ltr";
    fingerSlider(slider);
    // The tracer follows the finger from the first touch, not only after a drag.
    let touching = false;
    slider.addEventListener("touchstart",event => {
        touching = event.touches.length === 1;
        if (!touching) return;
        const box = slider.getBoundingClientRect();
        slider.value = String(1000*(event.touches[0].clientX-box.left)/box.width);
        inspect();
    },{passive:true});
    for (const end of ["touchend","touchcancel"])
        slider.addEventListener(end,() => { touching = false; inspect(); });
    const buttons = metrics.map(([de,en,sheet,cell],i) => {
        const button = document.createElement("button");
        button.append(sprite(sheets,sheet,cell),t(de,en));
        button.title = i === 2 ? t("Gebäudewert","Building score") :
            i === 3 ? t("Militärwert","Military score") : t(de,en);
        button.onclick = () => { metric = i; draw(); };
        get(".report-metrics").append(button);
        return button;
    });
    let metric = 0, focus = -1, data, times, active, start, duration, selected, scale;
    const teams = names.map((name,i) => {
        const base = 3 + i*stride;
        const color = "rgb(" + values.slice(base+1,base+4).join(",") + ")";
        const path = document.createElementNS(svg.namespaceURI,"path");
        path.setAttribute("stroke",color);
        path.setAttribute("vector-effect","non-scaling-stroke");
        // Lines and markers carry the player's shape and dash, not only the colour.
        const dash = playerDash(color);
        if (dash) path.setAttribute("stroke-dasharray",dash);
        svg.append(path);
        const marker = document.createElement("i");
        marker.style.setProperty("--team",color);
        marker.className = "marked";
        marker.append(playerMark(color));
        get(".report-cursor").append(marker);
        const button = document.createElement("button");
        button.style.setProperty("--team",color);
        const amount = document.createElement("strong");
        const label = document.createElement("span");
        label.textContent = realmName(values[base],name);
        label.className = "report-name";
        const sign = playerMark(color);
        const spoken = document.createElement("span");
        spoken.className = "sr-only";
        spoken.textContent = " (" + playerMarkText(color) + ")";
        label.append(spoken);
        button.append(playerPortrait(sheets, values[base]),sign,label,amount);
        button.onclick = () => { focus = focus === i ? -1 : i; draw(); };
        get(".report-teams").append(button);
        const row = document.createElement("span");
        const value = document.createElement("b");
        row.append(playerMark(color),value);
        return {button,amount,path,marker,row,value};
    });
    function height(share) { return 100*(share-scale.from)/(scale.to-scale.from); }
    function x(i) { return (times[i]-start)/duration; }
    function inspect() {
        const wanted = slider.valueAsNumber / 1000;
        selected = times.length-1;
        while (selected && wanted < (x(selected)+x(selected-1))/2) selected--;
        const stamp = time(times[selected]);
        get(".report-times span:first-child").classList.toggle("selected", selected === 0);
        get(".report-times span:last-child").classList.toggle("selected", selected === times.length-1);
        slider.setAttribute("aria-valuetext",stamp);
        get(".report-cursor").style.left = 100*x(selected) + "%";
        teams.forEach(({amount,marker,value},i) => {
            const share = active[i][selected];
            amount.textContent = value.textContent = share + "%";
            marker.style.bottom = height(share) + "%";
        });
        // Beside the line, on the side with more room, best realm first.
        trace.hidden = !touching && selected === times.length-1;
        if (trace.hidden) return;
        const right = x(selected) > .5;
        trace.style.left = right ? "" : 100*x(selected) + "%";
        trace.style.right = right ? 100-100*x(selected) + "%" : "";
        const head = document.createElement("strong");
        head.textContent = stamp;
        trace.replaceChildren(head,...teams.map((team,i) => ({team,i}))
            .filter(({i}) => focus === -1 || focus === i)
            .sort((a,b) => active[b.i][selected]-active[a.i][selected]).map(({team}) => team.row));
    }
    slider.oninput = inspect;
    slider.onkeydown = event => {
        const step = {ArrowLeft:-1, ArrowDown:-1, ArrowRight:1, ArrowUp:1}[event.key];
        if (!step) return;
        event.preventDefault();
        slider.value = String(Math.round(1000*x(Math.min(times.length-1,Math.max(0,selected+step)))));
        inspect();
    };
    function draw() {
        const [now,step,count] = data;
        const stride = blockSize(count);
        start = now - now%step - (count-1)*step;
        duration = Math.max(1,now-start);
        // At a sample boundary the live point replaces that same timestamp.
        const stored = count - (now%step === 0 ? 1 : 0);
        times = Array.from({length:stored},(_,j) => start+j*step);
        times.push(now);
        get(".report-times span:first-child").textContent = time(start);
        get(".report-times span:last-child").textContent = time(now);
        buttons.forEach((button,i) => button.setAttribute("aria-pressed",String(i === metric)));
        active = teams.map((_,i) => {
            const offset = 3+i*stride+4+metric*(count+1);
            // Interop supplies an Int32Array. Keep SVG command strings out
            // of its numeric map() and include the live sample explicitly.
            return Array.from({length:stored+1},(_,j) => data[offset+(j < stored ? j : count)]);
        });
        const all = active.flat();
        scale = chartScale(Math.min(...all),Math.max(...all));
        get(".report-grid").style.backgroundSize = "25% " + 100/scale.lines + "%";
        get(".report-axis").replaceChildren(...Array.from({length:scale.lines+1},(_,i) => {
            const label = document.createElement("span");
            label.textContent = scale.to-i*scale.step + "%";
            return label;
        }));
        teams.forEach(({path,button,marker},i) => {
            path.setAttribute("d",active[i].map((score,j) =>
                (j ? "L" : "M")+Math.round(x(j)*1000)+" "+(100-height(score)).toFixed(2)).join(""));
            const muted = focus !== -1 && focus !== i;
            path.style.opacity = muted ? .15 : 1;
            marker.hidden = muted;
            button.setAttribute("aria-pressed",String(focus === i));
        });
        inspect();
    }
    return next => {
        if (data && data.length === next.length && data.every((n,i) => n === next[i])) return;
        if (data && next[0] < data[0]) slider.value = "1000";
        data = next;
        draw();
    };
}

// One chart per root: the realm report and the result page draw the same
// data in the same style, each with its own selection.
const reports = new WeakMap();
export function updateReport(root, sheets, t, names, values) {
    if (!root) return;
    const stride = blockSize(values[2]);
    const key = JSON.stringify([document.documentElement.lang,names,names.map((_,i) =>
        values.slice(3+i*stride,7+i*stride))]);
    let state = reports.get(root);
    if (state?.roster !== key) {
        state = {roster: key, report: buildReport(root,sheets,t,names,values,stride)};
        reports.set(root, state);
    }
    state.report(values);
}

export { time as gameClock };
