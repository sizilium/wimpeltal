import { iphoneSafari } from "./screen-mode.js";

const key = "wimpeltal.iphoneTipSeen";
let tip;

function shareIcon() {
    const icon = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    icon.setAttribute("viewBox", "0 0 24 24");
    icon.setAttribute("width", "20");
    icon.setAttribute("height", "20");
    icon.setAttribute("aria-hidden", "true");
    const path = document.createElementNS(icon.namespaceURI, "path");
    path.setAttribute("d", "M8 9H4v13h16V9h-4M12 15V2m-5 5 5-5 5 5");
    path.setAttribute("stroke", "currentColor");
    path.setAttribute("stroke-width", "1.8");
    path.setAttribute("fill", "none");
    icon.append(path);
    return icon;
}

export function installPhoneTip(menu) {
    if (!iphoneSafari) return;
    try { if (localStorage.getItem(key)) return; } catch {}
    tip = document.createElement("small");
    tip.className = "iphone-tip";
    tip.textContent = "ⓘ";
    menu.querySelector("[data-menu=options]").append(tip);
}

export function consumeTip() {
    if (!tip) return false;
    tip.remove();
    tip = null;
    try { localStorage.setItem(key, "1"); } catch {}
    return true;
}

export function phoneGuide(el, text, open) {
    const guide = el("details");
    guide.className = "iphone-guide";
    guide.open = open;
    const summary = el("summary", text("Im Vollbild spielen","Play without Safari bars","Gioca senza le barre di Safari","Jouer sans les barres de Safari","Jugar sin las barras de Safari","Spelen zonder Safari-balken"));
    const steps = el("ol");
    steps.append(
        el("li", text("In Safari auf „Teilen“ tippen, ggf. über …","In Safari, tap Share (under … if needed).","In Safari, tocca Condividi, se necessario dal menu …","Dans Safari, touchez Partager, dans … si nécessaire.","En Safari, toca Compartir, en … si es necesario.","Tik in Safari op Deel, zo nodig via …")),
        el("li", text("„Zu Home-Bildschirm hinzufügen“ wählen, „Als Web-App öffnen“ aktivieren und bestätigen.",
            "Choose Add to Home Screen, turn on Open as Web App and tap Add.",
            "Scegli Aggiungi alla schermata Home, attiva Apri come app web e conferma.",
            "Choisissez Sur l’écran d’accueil, activez Ouvrir comme app web et confirmez.",
            "Elige Añadir a pantalla de inicio, activa Abrir como app web y confirma.",
            "Kies Zet op beginscherm, schakel Open als webapp in en bevestig.")),
        el("li", text("Wimpeltal über das neue Symbol starten. Für bestehende Partien unter Profil den Code eingeben.","Launch Wimpeltal from the new icon. Enter your code in Profile.","Avvia Wimpeltal dalla nuova icona e inserisci il codice in Profilo.","Ouvrez Wimpeltal avec la nouvelle icône et entrez votre code dans Profil.","Abre Wimpeltal desde el nuevo icono e introduce el código en Perfil.","Start Wimpeltal via het nieuwe pictogram en voer je code in bij Profiel."))
    );
    steps.firstElementChild.append(" ", shareIcon());
    const done = el("button", text("Verstanden","Got it","Capito","Compris","Entendido","Begrepen"));
    done.type = "button";
    done.onclick = () => {
        guide.open = false;
        summary.focus();
    };
    guide.append(summary, steps, done);
    return guide;
}
