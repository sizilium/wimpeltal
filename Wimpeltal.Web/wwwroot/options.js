import { localText } from "./locales.js";
import { playerName, chooseName, chooseSettings } from "./profile-sync.js";
import { installBack } from "./menu-back.js";
import { avatarPicker } from "./avatar.js";
import { syncPanel } from "./sync-panel.js";
import { languagePicker } from "./language-picker.js";
import { languageChoice, chooseLanguage, withLanguage } from "./language.js";

import { isIPad, iphoneSafari, installed, syncScreenControl } from "./screen-mode.js";
import { phoneGuide, consumeTip } from "./iphone-guide.js";
import { percentSlider } from "./touch-slider.js";
import { advisorEnabled, advisorLabel, advisorSupported, setAdvisorEnabled } from "./advisor.js";

let listeners;

export function syncGraphicsIndicator(budget) {
    const meter = document.getElementById("auto-quality");
    if (!meter) return;
    const automatic = budget.preference === "auto";
    meter.hidden = !automatic;
    if (automatic) {
        const graphics = document.getElementById("game-graphics");
        meter.dataset.level = budget.quality;
        meter.setAttribute("aria-label", graphics.options[budget.quality + 1].label);
    }
}

export function prepareOptions(menu, host, t, invoke, fullscreen, setup, budget, applyQuality, profileSheets, signInNotice, profileFriends) {
    listeners?.abort();
    if (menu !== "options") return;
    listeners = new AbortController();
    const signal = listeners.signal;
    const panel = host.querySelector("[data-hub=options]") ?? document.createElement("section");
    panel.className = "game-menu game-options";
    panel.dataset.hub = "options";
    panel.setAttribute("role", "dialog");
    panel.setAttribute("aria-labelledby", "option-title");
    if (!panel.isConnected) host.append(panel);
    let syncScreen;
    const read = () => invoke("DistributionValues", "options");
    const set = (index, value) => invoke("SetDistributionValue", "options", index, value);
    const action = key => invoke("ChooseGameMenu", key);

    function render() {
        const text = localText;
        const values = read();
        if (!values.length) return;
        function el(tag, title) {
            const node = document.createElement(tag);
            if (title) node.textContent = title;
            return node;
        }
        const header = el("header");
        const title = el("h2", t("Einstellungen","Settings"));
        title.id = "option-title";
        const close = el("button", "×");
        close.className = "hub-close";
        close.setAttribute("aria-label", t("Schliessen","Close"));
        close.dataset.action = "CloseBox";
        header.append(title, close);
        if (profileSheets) {
            panel.classList.add("game-profile");
            title.textContent = t("Profil","Profile");
            const cloud = syncPanel(el, text, signal, signInNotice);
            const field=el("label",text("Spielername","Player name","Nome giocatore","Nom du joueur","Nombre de jugador","Spelersnaam"));
            const name=el("input");
            name.id="profile-name";
            name.maxLength=24;
            name.autocomplete="nickname";
            name.placeholder=t("Du","Human player");
            name.value=playerName();
            name.onchange=()=>{chooseName(name.value); name.value=playerName();};
            name.onkeydown=e=>{ if(e.key==="Enter") name.blur(); };
            field.append(name);
            const friends = el("div");
            friends.id = "profile-friends";
            if (profileFriends) friends.append(profileFriends());
            panel.replaceChildren(header,field,avatarPicker(profileSheets),friends,cloud);
            signal.addEventListener("abort",()=>{ if (document.activeElement===name) chooseName(name.value); },{once:true});
            window.addEventListener("wimpeltal-profile-updated",()=>{
                if (document.activeElement!==name) name.value=playerName();
                panel.querySelector(".avatar-picker")?.replaceWith(avatarPicker(profileSheets));
            },{signal});
            return;
        }
        const basic = el("div"), extra = el("details");
        extra.append(el("summary",text("Steuerung","Controls","Comandi","Commandes","Controles","Bediening")));
        function field(group, title, input) {
            const row = el("label");
            row.append(el("span", title), input);
            group.append(row);
        }
        function toggle(group, label, index, key) {
            const box = el("input");
            box.type = "checkbox";
            box.checked = !!values[index];
            box.onchange = () => {
                action(key);
                box.checked = !!read()[index];
                chooseSettings({[["music","sfx",null,null,"fastBuilding",null,"pathwayScrolling","invertScrolling"][index]]:box.checked});
            };
            field(group, label, box);
            if (index === 5 || index === 7) box.parentNode.className = "mouse-only";
            return box;
        }
        function audioRow(label, key, toggleIndex, levelIndex, id) {
            const row = el("div"), level = el("input"), output = el("output");
            row.className = "audio-channel";
            toggle(row, label, toggleIndex, key);
            percentSlider(level);
            level.id = id;
            level.setAttribute("aria-label", label + " · " + text("Lautstärke","Volume","Volume","Volume","Volumen","Volume"));
            level.value = values[levelIndex];
            output.htmlFor.add(id);
            output.value = values[levelIndex] + " %";
            level.oninput = () => {
                set(levelIndex, level.valueAsNumber);
                chooseSettings({[levelIndex===8 ? "musicVolume" : "sfxVolume"]:level.valueAsNumber});
                output.value = level.value + " %";
            };
            row.append(level, output);
            basic.append(row);
        }
        audioRow(text("Musik","Music","Musica","Musique","Música","Muziek"),"OptionsMusic",0,8,"game-music-volume");
        audioRow(text("Soundeffekte","Sound effects","Effetti sonori","Effets sonores","Efectos de sonido","Geluidseffecten"),"OptionsSfx",1,2,"game-volume");
        const graphics = el("select");
        graphics.id = "game-graphics";
        for (const [value, label] of Object.entries({
            auto: text("Automatisch","Automatic","Automatica","Automatique","Automático","Automatisch"),
            low: text("Sparsam","Eco","Risparmio","Économie","Ahorro","Zuinig"),
            medium: text("Ausgewogen","Balanced","Bilanciata","Équilibrée","Equilibrado","Gebalanceerd"),
            high: text("Hoch","High","Alta","Élevée","Alta","Hoog")
        })) graphics.add(new Option(label, value));
        graphics.value = budget.preference;
        graphics.onchange = () => {
            budget.choose(graphics.value);
            chooseSettings({graphics:budget.preference});
            try { localStorage.setItem("wimpeltal.graphics", budget.preference); } catch {}
            applyQuality();
        };
        field(basic, text("Grafikqualität","Graphics quality","Qualità grafica","Qualité graphique","Calidad gráfica","Beeldkwaliteit"), graphics);
        const meter = el("i");
        meter.id = "auto-quality";
        meter.setAttribute("role", "img");
        meter.append(el("i"), el("i"), el("i"));
        graphics.before(meter);
        if (iphoneSafari) {
            basic.append(phoneGuide(el, text, panel.querySelector(".iphone-guide")?.open ?? consumeTip()));
        } else {
            const screen = el("input");
            screen.type = "checkbox";
            field(basic, "", screen);
            syncScreen = () => syncScreenControl(screen, t("Vollbild","Fullscreen"),
                text("Fenster ausfüllen","Fill window","Riempi finestra","Remplir la fenêtre","Llenar ventana","Venster vullen"));
            syncScreen();
            screen.onchange = () => {
                fullscreen(screen.checked);
                syncScreen();
            };
        }
        if (isIPad && !installed) {
            const hint = el("small", text(
                "Vollbild ohne Safari-Leisten über Teilen → Zum Home-Bildschirm → Als Web-App öffnen.",
                "For fullscreen without Safari bars, choose Share → Add to Home Screen → Open as Web App.",
                "Per giocare senza barre di Safari, scegli Condividi → Aggiungi alla schermata Home → Apri come app web.",
                "Pour jouer sans les barres de Safari, sélectionnez Partager → Sur l’écran d’accueil → Ouvrir comme app web.",
                "Para jugar sin las barras de Safari, elige Compartir → Añadir a pantalla de inicio → Abrir como app web.",
                "Speel zonder Safari-balken via Deel → Zet op beginscherm → Open als webapp."));
            // Only the install hint carries .ipad-install (tests look for exactly one).
            hint.className = "option-note ipad-install";
            basic.append(hint);
        }
        const languageRow = el("div");
        languageRow.className = "language-row";
        const languageTitle = text("Sprache","Language","Lingua","Langue","Idioma","Taal");
        languageRow.append(el("span",languageTitle), languagePicker(languageTitle,
            text("Automatisch","Automatic","Automatica","Automatique","Automático","Automatisch"),
            languageChoice(), code => withLanguage(code, () => {
                chooseSettings({language:code});
                action("Language:" + chooseLanguage(code));
            })));
        basic.append(languageRow);
        const messages = el("select");
        messages.id = "game-messages";
        const choices = text(["Nur wichtige","Standard","Alle"],["Important only","Standard","All"],
            ["Solo importanti","Standard","Tutti"],["Importants uniquement","Standard","Tous"],
            ["Solo importantes","Estándar","Todos"],["Alleen belangrijke","Standaard","Alle"]);
        // Preserve the existing option bits. The former "Most" level
        // differs from "All" only by the new warehouse notification.
        choices.forEach((label,index) => messages.add(new Option(label,[0,1,3][index])));
        messages.value = String(values[3] === 2 ? 3 : values[3]);
        messages.onchange = () => {
            set(3,Number(messages.value));
            chooseSettings({messages:Number(messages.value)});
        };
        field(basic,text("Nachrichten","Messages","Messaggi","Messages","Mensajes","Berichten"),messages);
        const presentation = el("div");
        presentation.className = "presentation-options";
        const intro = el("input");
        intro.id = "intro-enabled";
        intro.type = "checkbox";
        intro.checked = true;
        // Keep the data and startup choice on this device, including before sign-in.
        try { intro.checked = localStorage.getItem("wimpeltal.intro") !== "off"; } catch {}
        intro.onchange = () => {
            try { localStorage.setItem("wimpeltal.intro", intro.checked ? "on" : "off"); } catch {}
        };
        field(presentation, t("Introfilm","Intro video"), intro);
        if (advisorSupported()) {
            const advisor = el("input");
            advisor.id = "advisor-enabled";
            advisor.type = "checkbox";
            advisor.checked = advisorEnabled();
            advisor.onchange = () => setAdvisorEnabled(advisor.checked);
            field(presentation, advisorLabel(), advisor);
            const portrait = el("img");
            portrait.alt = "";
            portrait.src = "advisor.webp";
            advisor.before(portrait);
        }
        basic.append(presentation);
        toggle(extra,text("Zweiter Klick zum Bauen","Second click to build","Secondo clic per costruire","Deuxième clic pour construire","Segundo clic para construir","Tweede klik om te bouwen"),4,"OptionsFastBuilding");
        toggle(extra,text("Kamera folgt dem Wegbau","Camera follows road building","Segui la costruzione delle strade","Suivre la construction des routes","Seguir la construcción de caminos","Wegenbouw volgen"),6,"OptionsPathwayScrolling");
        toggle(extra,text("Ziehrichtung umkehren","Reverse drag direction","Inverti trascinamento","Inverser le déplacement","Invertir arrastre","Sleeprichting omkeren"),7,"OptionsInvertScrolling");
        // The profile shares this panel. Only restore the controls themselves.
        extra.open = !!panel.querySelector(":scope > details[open]");
        panel.replaceChildren(header,basic,extra);
        if (!setup) installBack(panel,menu,invoke);
        syncGraphicsIndicator(budget);
    }
    render();
    panel.scrollTop = 0;
    panel.querySelector(".iphone-guide[open]")?.scrollIntoView({block:"nearest"});
    document.addEventListener("wimpeltal-language", () => {
        render();
        panel.querySelector("#game-language")?.focus();
    }, {signal});
    if (!profileSheets) window.addEventListener("wimpeltal-settings-updated",render,{signal});
    document.addEventListener("wimpeltal-screen", () => syncScreen?.(), {signal});
}
