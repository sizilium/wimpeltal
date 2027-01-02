import { copyCode } from "./copy-code.js";
import { revealMenuSection } from "./touch-ui.js";
import { localText } from "./locales.js";
import { text as friendText } from "./friends-ui.js";
import { portraitByIndex, playerPortrait } from "./avatar.js";
import { backButton } from "./menu-back.js";
import { playerSlider, setupRules, characterPicker } from "./touch-setup.js";
import { playerMark } from "./player-marks.js";
import { browserText, mapSizeName } from "./language.js";
import { credential } from "./save-sync.js";

const labels = {
    mode:["Spielmodus","Game mode","Modalità di gioco","Mode de jeu","Modo de juego","Speltype"],
    classic:["Jeder gegen jeden","Free-for-all","Tutti contro tutti","Chacun pour soi","Todos contra todos","Ieder voor zich"],
    coopVsAi:["Koop gegen KI","Co-op vs AI","Co-op contro IA","Coop contre l’IA","Cooperativo contra IA","Samen tegen AI"],
    coop:["Koop","Co-op","Co-op","Coop","Cooperativo","Co-op"],
    ally:["Verbündeter","Ally","Alleato","Allié","Aliado","Bondgenoot"],
    rolph:["König Rolph VII.","The King Rolph VII","Re Rolph VII","Le roi Rolph VII","Rey Rolph VII","Koning Rolph VII"],
    lobbyChanged:["Raum geändert. Bitte erneut prüfen.","Room changed. Please check again.","Stanza modificata. Controlla di nuovo.","Salon modifié. Vérifiez à nouveau.","La sala ha cambiado. Vuelve a comprobarla.","Kamer gewijzigd. Controleer opnieuw."],
    settingsFailed:["Raum prüfen und erneut wählen.", "Check the room and try again.", "Controlla la stanza e riprova.", "Vérifiez le salon et réessayez.", "Comprueba la sala y vuelve a intentarlo.", "Controleer de kamer en probeer opnieuw."],
    recipient:["Empfänger", "Recipient", "Destinatario", "Destinataire", "Destinatario", "Ontvanger"],
    private:["Privat", "Private", "Privato", "Privé", "Privado", "Privé"],
    all:["Alle", "Everyone", "Tutti", "Tout le monde", "Todos", "Iedereen"],
    map:["Kartengrösse", "Map size", "Dimensione mappa", "Taille de carte", "Tamaño del mapa", "Kaartgrootte"],
    ai:["KI", "AI", "IA", "IA", "IA", "AI"],
    humans:["Menschen", "Humans", "Persone", "Humains", "Personas", "Mensen"],
    more:["Partie verwalten","Match options","Opzioni partita","Options de partie","Opciones de partida","Spelopties"],
    save:["Speichern","Save","Salva","Enregistrer","Guardar","Opslaan"],
    savedGames:["Gespeicherte Partien","Saved matches","Partite salvate","Parties enregistrées","Partidas guardadas","Opgeslagen partijen"],
    saveName:["Name des Spielstands","Save name","Nome del salvataggio","Nom de la sauvegarde","Nombre de la partida","Naam van de partij"],
    load:["Laden","Load","Carica","Charger","Cargar","Laden"],
    deleting:["Spielstand löschen?","Delete saved match?","Eliminare il salvataggio?","Supprimer la sauvegarde ?","¿Eliminar la partida guardada?","Opgeslagen partij verwijderen?"],
    remove:["Löschen","Delete","Elimina","Supprimer","Eliminar","Verwijderen"],
    saving:["Speichern ausstehend. Bitte geöffnet lassen.","Save pending. Keep the game open.","Salvataggio in attesa. Lascia il gioco aperto.","Enregistrement en attente. Gardez le jeu ouvert.","Guardado pendiente. Mantén el juego abierto.","Opslaan in behandeling. Houd het spel open."],
    saveFailed:["Nicht gespeichert. Bitte erneut versuchen.","Not saved. Please try again.","Salvataggio fallito. Riprova.","Échec de l’enregistrement. Réessayez.","No se ha guardado. Vuelve a intentarlo.","Niet opgeslagen. Probeer opnieuw."],
    saveFull:["Speicher voll. Lösche einen älteren Spielstand.","Storage full. Delete an older save.","Spazio esaurito. Elimina un salvataggio.","Stockage plein. Supprimez une sauvegarde.","Sin espacio. Elimina una partida antigua.","Opslag vol. Verwijder een oude partij."],
    reserved:["Nur die ursprünglichen Gäste können beitreten.", "Only the original guests can join.", "Solo gli ospiti originali possono entrare.", "Seuls les invités d’origine peuvent rejoindre la partie.", "Solo pueden entrar los invitados originales.", "Alleen de oorspronkelijke gasten kunnen meedoen."],
    badMessage:["Sonderzeichen entfernen und erneut senden.","Remove control characters and send again.","Rimuovi i caratteri di controllo e riprova.","Supprimez les caractères de contrôle et réessayez.","Quita los caracteres de control y reintenta.","Verwijder besturingstekens en probeer opnieuw."],
    title:["Mehrspieler","Multiplayer","Multigiocatore","Multijoueur","Multijugador","Multiplayer"],
    resume:["Partie fortsetzen","Resume match","Riprendi partita","Reprendre la partie","Reanudar partida","Partij hervatten"],
    profile:["Profil öffnen","Open profile","Apri profilo","Ouvrir le profil","Abrir perfil","Profiel openen"],
    auth:["Melde dich im Profil an oder verbinde es per Code.","Sign in from your profile or connect it with a code.","Accedi dal profilo o collegalo con un codice.","Connectez-vous depuis votre profil ou associez-le avec un code.","Inicia sesión desde tu perfil o vincúlalo con un código.","Meld je aan via je profiel of koppel het met een code."],
    create:["Private Partie erstellen","Create private match","Crea partita privata","Créer une partie privée","Crear partida privada","Privépartij maken"],
    code:["Raumcode","Room code","Codice stanza","Code de salon","Código de sala","Kamercode"],
    join:["Beitreten","Join","Entra","Rejoindre","Unirse","Meedoen"],
    invite:["Raumcode zum Einladen", "Room invitation code", "Codice di invito", "Code d’invitation", "Código de invitación", "Uitnodigingscode"],
    copy:["Kopieren","Copy","Copia","Copier","Copiar","Kopiëren"],
    waiting:["Warte auf Gast …","Waiting for guest …","In attesa di un ospite …","En attente d’un invité…","Esperando invitado…","Wachten op gast…"],
    host:["Warte auf Spielstart …","Waiting for host to start …","In attesa dell’avvio …","En attente du lancement…","Esperando el inicio…","Wachten op de start…"],
    start:["Spiel starten","Start game","Inizia partita","Lancer la partie","Iniciar partida","Spel starten"],
    leave:["Partie verlassen","Leave match","Lascia partita","Quitter la partie","Salir de la partida","Partij verlaten"],
    confirm:["Partie für alle beenden?", "End the match for everyone?", "Terminare la partita per tutti?", "Terminer la partie pour tous ?", "¿Terminar la partida para todos?", "Partij voor iedereen beëindigen?"],
    close:["Schliessen","Close","Chiudi","Fermer","Cerrar","Sluiten"],
    me:["Du","You","Tu","Vous","Tú","Jij"],
    guest:["Gegenüber","Opponent","Avversario","Adversaire","Rival","Tegenstander"],
    chat:["Chat","Chat","Chat","Discussion","Chat","Chat"],
    message:["Nachricht","Message","Messaggio","Message","Mensaje","Bericht"],
    place:["Kartenausschnitt","Map view","Vista mappa","Vue de la carte","Vista del mapa","Kaartbeeld"],
    sendPlace:["Kartenausschnitt senden","Send map view","Invia vista mappa","Envoyer la vue de la carte","Enviar vista del mapa","Kaartbeeld versturen"],
    send:["Senden","Send","Invia","Envoyer","Enviar","Versturen"],
    loadingGame:["Spiel wird geladen …","Loading game …","Caricamento partita …","Chargement de la partie…","Cargando partida…","Spel laden…"],
    paused:["Pause · Warte auf Verbindung …","Paused · Waiting for connection …","Pausa · In attesa di connessione …","Pause · En attente de connexion…","Pausa · Esperando conexión…","Pauze · Wachten op verbinding…"],
    held:["Pause","Pause","Pausa","Pause","Pausa","Pauze"],
    othersLoading:["Pause · Die anderen laden noch …","Paused · The others are still loading …","Pausa · Gli altri stanno ancora caricando …","Pause · Les autres chargent encore…","Pausa · Los demás aún están cargando…","Pauze · De anderen laden nog…"],
    reconnecting:["Verbindung wird wiederhergestellt …","Reconnecting …","Riconnessione …","Reconnexion…","Reconectando…","Verbinding herstellen…"],
    offline:["Verbindung prüfen und erneut versuchen.","Check your connection and try again.","Controlla la connessione e riprova.","Vérifiez la connexion et réessayez.","Comprueba la conexión y vuelve a intentarlo.","Controleer je verbinding en probeer opnieuw."],
    invalid:["Raumcode prüfen und erneut versuchen.","Check the room code and try again.","Verifica il codice stanza e riprova.","Vérifiez le code de salon et réessayez.","Comprueba el código de sala y vuelve a intentarlo.","Controleer de kamercode en probeer opnieuw."],
    full:["Raum voll. Erstelle eine neue Partie.","Room full. Create a new match.","Stanza piena. Crea una nuova partita.","Salon complet. Créez une nouvelle partie.","Sala llena. Crea otra partida.","Kamer vol. Maak een nieuwe partij."],
    own:["Jede Person braucht ein eigenes Profil.", "Each player needs a separate profile.", "Ogni persona deve avere il proprio profilo.", "Chaque personne doit avoir son profil.", "Cada persona necesita su propio perfil.", "Iedereen heeft een eigen profiel nodig."],
    expired:["Raum abgelaufen. Erstelle eine neue Partie.","Room expired. Create a new match.","Stanza scaduta. Crea una nuova partita.","Salon expiré. Créez une nouvelle partie.","Sala caducada. Crea otra partida.","Kamer verlopen. Maak een nieuwe partij."],
    version:["Alle müssen das Spiel neu laden.", "All players must reload the game.", "Tutti devono ricaricare il gioco.", "Tout le monde doit recharger le jeu.", "Todos deben recargar el juego.", "Iedereen moet het spel opnieuw laden."],
    capacity:["Speicher des Raums voll. Beginne eine neue Partie.","Room storage is full. Start a new match.","Lo spazio della stanza è esaurito. Inizia una nuova partita.","Le salon n’a plus d’espace. Lancez une nouvelle partie.","No queda espacio en la sala. Crea otra partida.","De opslag van de kamer is vol. Begin een nieuwe partij."],
    busy:["Bitte versuche es später erneut.","Please try again later.","Riprova più tardi.","Réessayez plus tard.","Inténtalo más tarde.","Probeer het later opnieuw."],
    limited:["Bitte kurz warten und erneut versuchen.","Wait a moment and try again.","Attendi un momento e riprova.","Patientez un instant et réessayez.","Espera un momento y vuelve a intentarlo.","Wacht even en probeer opnieuw."],
    desync:["Partie nicht mehr synchron. Lade das Spiel neu.","Match out of sync. Reload the game.","Partita non sincronizzata. Ricarica il gioco.","Partie désynchronisée. Rechargez le jeu.","Partida desincronizada. Recarga el juego.","Partij niet meer synchroon. Herlaad het spel."],
    closed:["Die Partie wurde beendet.","The match has ended.","La partita è terminata.","La partie est terminée.","La partida ha terminado.","De partij is afgelopen."],
    failed:["Aktion fehlgeschlagen. Bitte erneut versuchen.","Action failed. Please try again.","Operazione non riuscita. Riprova.","Échec de l’action. Réessayez.","Error. Inténtalo de nuevo.","Actie mislukt. Probeer opnieuw."]
};

function t(key) {
    return localText(...(labels[key] ?? []));
}

// The menu appears while the world is still loading. A signed-in player sees
// the button at once; a tap in the meantime opens it as soon as it is ready.
let wanted = false;
function multiplayerTitle() {
    return t("classic") + " · " + t("coopVsAi");
}
function queueMultiplayer() {
    wanted = true;
    this.setAttribute("aria-busy","true");
}
export function cancelQueuedMultiplayer() {
    if (!wanted) return;
    wanted = false;
    document.getElementById("mp-open").removeAttribute("aria-busy");
}
export function announceMultiplayer() {
    const button = document.getElementById("mp-open");
    if (!credential() || !window.isSecureContext || !navigator.onLine || button.onclick) return;
    button.querySelector("span").textContent = t("title");
    button.dataset.tip = multiplayerTitle();
    button.hidden = false;
    button.closest("#front-menu").classList.add("mp-ready");
    button.onclick = queueMultiplayer;
}

const pin = '<svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path fill="currentColor" fill-rule="evenodd" d="M12 2a7 7 0 0 0-7 7c0 5 7 13 7 13s7-8 7-13a7 7 0 0 0-7-7Zm0 4.4a2.6 2.6 0 1 1 0 5.2 2.6 2.6 0 0 1 0-5.2Z"/></svg>';
// A shared part of the map travels as a chat message: position, width, height.
const placeText = /^\[map (\d{1,6}) (\d{1,3}) (\d{1,3})\]$/;

export function multiplayerUI({sheets,characters,limitedDevice=()=>false,configure,create,join,start,leave,send,camera,visit,newMessageId,notifyChat,profile,connected,resumeGame,checkResume,friends,invite,saves,save,load,remove,waiting=()=>false,wantWorld=()=>{},supportsSaves=()=>true}) {
    const opener = document.getElementById("mp-open");
    const frontMenu = opener.closest("#front-menu");
    const dock = document.createElement("div");
    dock.id = "mp-dock";
    dock.hidden = true;
    dock.innerHTML = `
        <button type="button" id="mp-chat-toggle" aria-controls="mp-panel" aria-expanded="false">
            <span class="mp-face"></span><bdi></bdi>
            <svg width="23" height="23" viewBox="0 0 24 24" aria-hidden="true" fill="#ffdc93">
                <path d="M2 6Q2 3 5 3H19Q22 3 22 6V15Q22 18 19 18H10L4 22V18Q2 18 2 15Z"/>
                <path stroke="#233e32" stroke-width="2" d="M6 9H18 M6 13H14"/>
            </svg><strong hidden></strong>
        </button>
        <span role="status"></span>
        <button type="button" id="mp-pause-leave" aria-haspopup="dialog" aria-controls="mp-panel" hidden></button>
        <span id="mp-save-pending" role="status" hidden></span>`;
    document.getElementById("game-menus").before(dock);
    const loader = document.createElement("div");
    loader.id = "mp-loading";
    loader.hidden = true;
    loader.innerHTML = `<div><strong></strong><div role="progressbar" aria-valuemin="0" aria-valuemax="100"><i></i></div><output></output></div>`;
    dock.before(loader);
    function progress(share) {
        const bar = loader.querySelector("[role=progressbar]");
        if (loader.hidden !== (share === null)) {
            loader.hidden = share === null;
            const text = t("loadingGame");
            loader.querySelector("strong").textContent = text;
            bar.setAttribute("aria-label",text);
            drawStatus();
        }
        if (share === null) return;
        const percent = String(Math.floor(share*100));
        if (bar.getAttribute("aria-valuenow") === percent) return;
        bar.setAttribute("aria-valuenow",percent);
        bar.firstChild.style.width = percent + "%";
        loader.querySelector("output").textContent = percent + " %";
    }
    const overlay = document.createElement("div");
    overlay.id = "mp-overlay";
    overlay.hidden = true;
    // Only static markup here. Names, invitations and chat always use textContent/value.
    overlay.innerHTML = `
        <section class="game-menu" id="mp-panel" role="dialog" aria-modal="true" aria-labelledby="mp-title" tabindex="-1">
            <header>
                <span id="mp-portrait" class="mp-face" hidden></span><h2 id="mp-title"></h2>
                <button type="button" id="mp-more" aria-controls="mp-actions" hidden>•••</button>
                <button type="button" class="hub-close" id="mp-close">×</button>
            </header>
            <div id="mp-login">
                <p data-mp="auth"></p>
                <button type="button" class="mp-primary" id="mp-profile" data-mp="profile"></button>
            </div>
            <button type="button" class="mp-primary" id="mp-resume" data-mp="resume"></button>
            <div id="mp-setup">
                <div id="mp-contacts"></div>
                <button type="button" id="mp-create" class="mp-primary" data-mp="create"></button>
                <form id="mp-entry">
                    <input id="mp-code" maxlength="12" autocapitalize="characters" autocomplete="off" spellcheck="false" required>
                    <button id="mp-join" data-mp="join"></button>
                </form>
                <section id="mp-saves" hidden>
                    <strong data-mp="savedGames"></strong>
                    <div id="mp-save-list"></div>
                </section>
            </div>
            <div id="mp-delete">
                <p data-mp="deleting"></p>
                <bdi id="mp-delete-name"></bdi>
                <button type="button" id="mp-delete-confirm" data-mp="remove"></button>
            </div>
            <div id="mp-lobby">
                <div id="mp-settings" hidden>
                    <div id="mp-mode" role="group" hidden>
                        <button type="button" id="mp-classic" data-mp="classic"></button>
                        <button type="button" id="mp-coop" data-mp="coopVsAi"></button>
                    </div>
                    <label><span data-mp="humans"></span><select id="mp-humans"></select></label>
                    <label><span data-mp="ai"></span><select id="mp-ai"></select></label>
                    <label><span data-mp="map"></span><select id="mp-map"></select></label>
                    <div id="mp-rules" hidden></div>
                </div>
                <p id="mp-performance" role="status" hidden></p>
                <div id="mp-players"></div>
                <div id="mp-seat">
                    <div id="mp-traits" hidden></div>
                    <div id="mp-values" hidden></div>
                </div>
                <div id="mp-invite">
                    <p data-mp="invite"></p>
                    <div><input id="mp-share" readonly><button id="mp-copy" type="button"></button></div>
                </div>
                <div id="mp-friends"></div>
                <button type="button" id="mp-start" class="mp-primary" data-mp="start"></button>
                <p id="mp-wait" data-mp="host"></p>
            </div>
            <div id="mp-chat">
                <div id="mp-log" role="log" aria-live="polite"></div>
                <select id="mp-recipient" hidden></select>
                <form id="mp-form">
                    <input id="mp-input" dir="auto" maxlength="240" required autocomplete="off" enterkeyhint="send">
                    <button type="button" id="mp-place">${pin}</button>
                    <button id="mp-send" class="mp-primary" data-mp="send"></button>
                </form>
            </div>
            <form id="mp-saving">
                <input id="mp-save-name" maxlength="64" required autocomplete="off" dir="auto">
                <button class="mp-primary" id="mp-save-submit" data-mp="save"></button>
            </form>
            <p id="mp-status" role="status"></p>
            <div id="mp-actions">
                <button type="button" id="mp-save" data-mp="save"></button>
                <button type="button" id="mp-leave" data-mp="leave"></button>
            </div>
            <div id="mp-question">
                <p data-mp="confirm"></p>
                <button type="button" id="mp-confirm" data-mp="leave"></button>
            </div>
        </section>`;
    document.getElementById("stage").append(overlay);
    const get = id => document.getElementById("mp-" + id);
    const panel = get("panel"), toggle = get("chat-toggle"), input = get("input"), log = get("log");
    const back = backButton(() => show(previousView));
    panel.querySelector("header").prepend(back);
    let room = null, view = "", previousView = "", error = "", pending = false, resumable = false;
    let unread = 0, focusBefore, incompatible = false;
    let saving = false, saveError = "", selectedSave, entries = [], saveGeneration = 0, listGeneration = 0;
    const canSave = () => playing() && room.seat === 0 && !!save && supportsSaves();
    const received = new Set();
    let draft;
    const playing = () => room?.phase === "playing";
    const group = () => room?.players.length > 2;
    const opponent = () => room?.players[room.seat === 0 ? 1 : 0];
    const recipient = get("recipient");
    const guestName = game => t(game.coop ? "ally" : "guest");
    const name = seat => room.players[seat]?.name || (seat === room.seat ? t("me") : guestName(room)+" "+(seat+1));
    const ready = () => room && room.players.length === (room.humans ?? 2) && room.players.every(p=>p.online && p.joined !== false);

    function face(element, player) {
        if (element.dataset.avatar === String(player.avatar) && element.firstChild) return;
        element.replaceChildren(portraitByIndex(typeof sheets === "function" ? sheets() : sheets,player.avatar));
        element.dataset.avatar = player.avatar;
    }
    function drawStatus() {
        const pause = playing() && (!loader.hidden ? "loadingGame" : !ready() ? "paused" : room.players.some(p=>p.loading) ? "othersLoading" : waiting() ? "reconnecting" : "");
        const leaveButton = get("pause-leave");
        if (leaveButton.hidden === !!pause) leaveButton.hidden = !pause;
        // The loading panel in the middle already says it.
        const message = !loader.hidden && !saveError ? "" : t(saveError || error || (view === "resume" && incompatible ? "version" : pause || (playing() && room.speed === 0 ? "held" : "")));
        const notice = get("save-pending");
        const noticeText = saving ? t("saving") : "";
        if (notice.textContent !== noticeText) notice.textContent = noticeText;
        if (notice.hidden === saving) notice.hidden = !saving;
        for (const node of [get("status"),dock.querySelector("[role=status]")]) {
            const display = saving && node === get("status") ? t("saving") : message;
            if (node.textContent !== display) node.textContent = display;
        }
    }
    function status(key) {
        if (!key && error === "badMessage" && view === "chat" && input.value) return;
        if (key === "expired" && view === "resume") {
            resumable = false;
            localize();
            open();
        }
        error = key && !Array.isArray(labels[key]) ? "failed" : key;
        drawStatus();
    }
    const locked = () => room?.seat !== 0 || !!room?.reserved || !!room?.reservations?.length;
    // A network round trip must not switch every control to its disabled
    // appearance. In particular WebKit resizes native selects without arrows.
    const controls = "button,select,input[type=range]";
    const supportsInert = "inert" in panel;
    if (!supportsInert) {
        // Older mobile browsers can also activate a select through its label.
        const block = event => {
            if (!pending || !event.target.closest(controls + ",label")) return;
            event.preventDefault();
            event.stopImmediatePropagation();
        };
        for (const type of ["pointerdown","mousedown","click","keydown"])
            panel.addEventListener(type,block,true);
        // The range control also handles raw touches independently of pointer events.
        panel.addEventListener("touchstart",block,{capture:true,passive:false});
    }
    function availability(control, disabled) {
        if (control.disabled !== disabled) control.disabled = disabled;
        if (supportsInert && control.inert !== pending) control.inert = pending;
    }
    function buttons() {
        for (const slider of get("values").querySelectorAll("input")) availability(slider, locked());
        get("save-name").readOnly = saving;
        for (const control of panel.querySelectorAll("select"))
            availability(control, control !== recipient && (locked() || control.options.length === 1));
        for (const button of panel.querySelectorAll("button")) {
            const disabled = (button.id === "mp-start" && !ready()) ||
                (button.id === "mp-classic" && locked()) ||
                (button.id === "mp-coop" && (locked() || (room.ruleset < 14 && room.players.length > 3))) ||
                (locked() && (button.id === "mp-next" || button.closest("#mp-rules") !== null)) ||
                (button.id === "mp-save-submit" && (saving || !get("save-name").value.trim())) ||
                (saving && ["mp-leave","mp-confirm","mp-save"].includes(button.id)) ||
                (button.id === "mp-send" && !input.value.trim());
            availability(button, disabled);
        }
    }
    async function run(action) {
        if (pending) return;
        pending = true;
        // An inert focus target would drop keyboard focus onto the page body.
        // Keep typing in chat possible while an earlier message is in flight.
        if (panel.contains(document.activeElement) && document.activeElement.matches(controls))
            panel.focus({preventScroll:true});
        panel.setAttribute("aria-busy","true");
        buttons();
        status("");
        try { return await action(); }
        catch { if (!error) status("failed"); return false; }
        finally {
            pending = false;
            buttons();
            panel.removeAttribute("aria-busy");
            if (view && !panel.contains(document.activeElement)) panel.focus({preventScroll:true});
        }
    }
    function drawSettings() {
        const warning = get("performance");
        warning.hidden = !(room.coop && room.humans === 4 && limitedDevice());
        if (!warning.hidden && !warning.textContent) warning.textContent = localText(
            "4 gegen 4 kann auf diesem Gerät ruckeln. Probiere 3 gegen 3.",
            "4 vs 4 may run slowly on this device. Try 3 vs 3.",
            "Su questo dispositivo il 4 contro 4 può rallentare. Prova il 3 contro 3.",
            "Le 4 contre 4 peut ralentir sur cet appareil. Essayez le 3 contre 3.",
            "El 4 contra 4 puede ir lento en este dispositivo. Prueba 3 contra 3.",
            "4 tegen 4 kan op dit apparaat haperen. Probeer 3 tegen 3.");
        get("settings").hidden = room.humans == null;
        if (room.humans == null) return;
        const coop = !!room.coop;
        get("mode").hidden = !(room.ruleset >= 11 && room.coop != null);
        get("mode").setAttribute("aria-label",t("mode"));
        get("classic").setAttribute("aria-pressed",String(!coop));
        get("coop").setAttribute("aria-pressed",String(coop));
        for (const [id,mode] of [["classic",false],["coop",true]]) {
            get(id).onclick = () => {
                if (mode === coop || locked()) return;
                // The service derives the matching number of rivals and the
                // nearest legal map size in the same revision as this switch.
                const humans = mode && room.ruleset < 14 ? Math.min(3,room.humans) : room.humans;
                run(() => configure({coop:mode,humans}));
            };
        }
        const coopMinimum = n => n === 3 && room.ruleset >= 32 ? 5 : n + 3;
        for (const [key,value,min,max] of [
            ["humans",room.humans,Math.max(2,room.players.length),coop && room.ruleset < 14 ? 3 : 4],
            ["ai",room.ai,coop ? room.humans : 0,coop ? room.humans : 4-room.humans],
            ["map",room.mapSize,coop ? coopMinimum(room.humans) : 3,room.ruleset >= 59 ? 7 : coop ? Math.max(6,room.humans+3) : 5]
        ]) {
            const select = get(key);
            select.replaceChildren();
            for (let i=min;i<=max;i++) select.add(new Option(key === "map" ? mapSizeName(i) : String(i),String(i)));
            select.value = String(value);
            select.onchange = () => run(async () => {
                const humans = Number(get("humans").value);
                const ai = coop ? humans : Math.min(Number(get("ai").value),4-humans);
                const mapSize = coop && key === "humans" ? coopMinimum(humans) : Number(get("map").value);
                const ok = await configure({humans,ai,mapSize});
                if (!ok && room && !playing()) drawSettings();
            });
        }
        const rules = get("rules");
        rules.hidden = room.ruleset < 59 || room.rivers == null;
        if (!rules.hidden) {
            const revision = room.lobbyRevision;
            rules.replaceChildren(...setupRules(typeof sheets === "function" ? sheets() : sheets,room,(key,value)=>{
                // The ships of the one island are a world of their own for the service.
                let focus = "";
                if (key === "ships") { focus = ".setup-ships"; key = "island"; value = value ? 3 : 1; }
                else if (key === "island" && value === 1 && room.island === 3) return;
                if (locked() || pending || room.lobbyRevision !== revision || room[key] === value) return;
                const selector = focus || (key === "tribock" ? ".setup-tribock:not(.setup-ships)" : ".setup-"+key+" [aria-pressed=true]");
                run(()=>configure({[key]:value})).then(()=>{
                    if (view === "lobby" && document.activeElement === panel)
                        rules.querySelector(selector)?.focus({preventScroll:true});
                });
            }));
        } else rules.replaceChildren();
    }
    let selectedSeat = 0;
    let options = [];
    function portraitName(face) {
        return options.find(o=>o.value===face)?.portraitName;
    }
    function drawTraits(seat,revision) {
        const traits = get("traits");
        const index = seat-room.humans;
        traits.replaceChildren();
        const enabled = room.ruleset >= 59 && room.ai > 0;
        get("seat").classList.toggle("with-rivals",enabled);
        traits.hidden = !enabled || index < 0;
        if (traits.hidden) return;
        function change(key,value) {
            if (locked() || pending || seat !== selectedSeat || room.lobbyRevision !== revision) return false;
            const next = room[key].slice();
            next[index] = value;
            run(()=>configure({[key]:next})).then(ok=>{
                if (view !== "lobby" || seat !== selectedSeat) return;
                if (!ok) drawValues();
                if (document.activeElement === panel)
                    get(key === "faces" ? "next" : "character")?.focus({preventScroll:true});
            });
            return true;
        }
        const face = room.faces[index];
        const [line,...description] = characterPicker("mp-character",portraitName(face),room.characters[index],
            options,room.tribock,value=>change("characters",value));
        const next = document.createElement("button");
        next.id = "mp-next";
        next.type = "button";
        next.textContent = "↻";
        next.dataset.tip = browserText("Gegner wechseln","Change opponent");
        next.setAttribute("aria-label",next.dataset.tip);
        next.onclick = () => {
            let candidate = face;
            do candidate = candidate % 10 + 1;
            while (room.faces.includes(candidate));
            change("faces",candidate);
        };
        line.append(next);
        traits.append(line,...description);
    }
    function drawValues() {
        const values = get("values");
        values.replaceChildren();
        values.hidden = !room.supplies || !room.skills;
        if (values.hidden) return;
        const seat = selectedSeat, revision = room.lobbyRevision;
        drawTraits(seat,revision);
        const cells = get("players").children;
        for (const [i,cell] of Array.from(cells).entries())
            cell.setAttribute("aria-pressed",String(i===seat));
        function row(bar, key, index, id, label) {
            const initial = room[key][index];
            const line = playerSlider(bar,label,initial,null,raw => {
                // An incoming poll can replace the selected seat during a drag.
                if (!line.isConnected || locked() || pending || seat !== selectedSeat ||
                    room.lobbyRevision !== revision || initial === raw) return;
                const next = room[key].slice();
                next[index] = raw;
                const focused = document.activeElement === slider;
                run(() => configure({[key]:next})).then(ok => {
                    if (view !== "lobby") return;
                    if (!ok) drawValues();
                    if (focused && document.activeElement === panel) get(id)?.focus({preventScroll:true});
                });
            });
            const slider = line.querySelector("input");
            slider.id = "mp-"+id;
            values.append(line);
        }
        row(0,"supplies",seat,"supplies",browserText("Vorräte","Supplies"));
        if (seat >= room.humans)
            row(1,"skills",seat-room.humans,"skill",browserText("KI-Stärke","AI skill"));
        buttons();
    }
    // Everybody who belongs to a loaded match is invited by the service. Show
    // that, and offer it again to those who dismissed the invitation.
    function originalGuests() {
        const missing = (room.reservations ?? [])
            .filter((person,i) => person.id && "invited" in person && room.players[i+1]?.joined === false);
        if (!missing.length || !invite) return [];
        const section = document.createElement("section");
        section.className = "friends";
        for (const person of missing) {
            const row = document.createElement("div"), label = document.createElement("bdi");
            const note = document.createElement("small");
            row.className = "friend-row";
            label.textContent = person.name || t("guest");
            note.setAttribute("role","status");
            row.append(label,note);
            section.append(row);
            if (person.invited) {
                note.textContent = friendText("sent");
                continue;
            }
            const control = document.createElement("button");
            control.type = "button";
            control.dataset.friend = "invite";
            control.textContent = friendText("invite");
            control.setAttribute("aria-label",control.textContent + " · " + label.textContent);
            control.onclick = async () => {
                control.disabled = true;
                try {
                    await invite(person.id);
                    person.invited = true;
                    control.remove();
                    note.textContent = friendText("sent");
                } catch (failure) {
                    note.textContent = friendText(failure.message) || friendText("offline");
                    control.disabled = false;
                }
            };
            row.append(control);
        }
        return [section];
    }
    function drawLobby() {
        drawSettings();
        const humans = room.humans ?? 2;
        const reserved = room.reserved || room.reservations?.length;
        const full = room.players.filter(p=>p.joined !== false).length === humans;
        const players = get("players");
        players.replaceChildren();
        players.classList.toggle("mp-teams",!!room.coop);
        players.style.setProperty("--team-size",humans);
        // Portrait numbers are PlayerFace minus one, as in the mission list.
        const rivals = [[3,"Frollin"],[4,"Kallina"],[7,t("rolph")],[6,"Aldaba"]];
        options = room.ruleset >= 59 && room.ai ? characters() : [];
        for (let seat=0;seat<humans+(room.ai ?? 0);seat++) {
            const p = room.players[seat] ?? (seat === 1 && room.reserved);
            const cell = document.createElement(room.supplies ? "button" : "div");
            if (room.supplies) {
                cell.type = "button";
                cell.setAttribute("aria-controls","mp-seat");
                cell.onclick = () => { selectedSeat = seat; drawValues(); };
            }
            if (seat >= humans) {
                const id = room.faces?.[seat-humans];
                const [index,character] = id ? [id-1,portraitName(id)] : rivals[seat-humans];
                const portrait = document.createElement("span"), label = document.createElement("span");
                portrait.className = "mp-face";
                portrait.append(playerPortrait(typeof sheets === "function" ? sheets() : sheets,index));
                label.textContent = t("ai")+" · "+character;
                cell.append(portrait,label);
            } else if (p) {
                const portrait = document.createElement("span"), label = document.createElement("bdi");
                portrait.className = "mp-face";
                face(portrait,p);
                label.textContent = (seat+1)+" · "+(p.name || (seat === room.seat ? t("me") : guestName(room)));
                cell.append(portrait,label);
                cell.classList.toggle("mp-away",!p.online);
            } else cell.textContent = t("waiting");
            if (room.coop) cell.append(playerMark(seat,{label:true}));
            players.append(cell);
        }
        drawValues();
        get("share").value = room.code;
        get("invite").hidden = room.seat !== 0 || full;
        const note = get("invite").querySelector("p");
        note.dataset.mp = reserved ? "reserved" : "invite";
        note.textContent = t(note.dataset.mp);
        const list = get("friends");
        if (get("invite").hidden) list.replaceChildren();
        else if (reserved) list.replaceChildren(...originalGuests());
        else if (!list.firstChild && friends) {
            const section = friends();
            if (section) list.append(section);
        }
        get("start").hidden = room.seat !== 0 || !full;
        get("wait").hidden = room.seat === 0;
    }
    function drawChat() {
        if (!opponent()) return;
        const icon = toggle.querySelector(".mp-face");
        icon.hidden = group();
        if (!group()) face(icon,opponent());
        toggle.querySelector("bdi").textContent = group() ? t("chat") : name(1-room.seat);
        toggle.title = group() ? t("chat") : t("chat") + " · " + name(1-room.seat);
        toggle.setAttribute("aria-label",toggle.title + (unread ? " (" + unread + ")" : ""));
        const badge = toggle.querySelector("strong");
        badge.hidden = !unread;
        badge.textContent = unread > 99 ? "99+" : String(unread);
    }
    function drawRecipients() {
        recipient.hidden = !group();
        const selection = recipient.value;
        recipient.replaceChildren(new Option(t("all"),""));
        recipient.setAttribute("aria-label",t("recipient"));
        room.players.forEach((p,seat)=>{
            if (seat !== room.seat)
                recipient.add(new Option(t("private")+" · "+(seat+1)+" · "+name(seat),String(seat)));
        });
        recipient.value = selection;
        recipient.classList.toggle("mp-private",selection !== "");
    }
    recipient.onchange = () => {
        draft = undefined;
        recipient.classList.toggle("mp-private",recipient.value !== "");
    };
    function messages(notify) {
        let incoming = false;
        if (!room.chat?.length) return;
        const nearBottom = log.scrollHeight - log.scrollTop - log.clientHeight < 32;
        for (const message of room.chat) {
            // The server replays its last 40 messages. IDs are opaque and unique per seat.
            const key = message.seat + ":" + message.id;
            if (received.has(key)) continue;
            received.add(key);
            const own = message.seat === room.seat;
            // Poll can confirm a committed message even when the POST reply
            // never arrived. Never erase a newer draft, even with equal text.
            if (own && message.id === draft?.id) {
                input.value = "";
                draft = undefined;
            }
            if (!own) {
                incoming = true;
                if (view !== "chat") unread++;
            }
            const bubble = document.createElement("p");
            bubble.classList.toggle("mp-own",own);
            bubble.dir = "auto";
            if (group()) {
                const author = document.createElement("small");
                const portrait = document.createElement("span");
                portrait.className = "mp-face";
                face(portrait,room.players[message.seat]);
                const label = document.createElement("bdi");
                label.textContent = (message.seat+1)+" · "+name(message.seat);
                author.append(portrait,label);
                if (message.to != null) {
                    const dest = document.createElement("bdi");
                    dest.textContent = (message.to+1)+" · "+name(message.to);
                    author.append(" → ",dest," · "+t("private"));
                    bubble.classList.add("mp-private");
                }
                bubble.append(author);
            }
            const place = placeText.exec(message.text);
            if (place) {
                const jump = document.createElement("button");
                jump.type = "button";
                jump.className = "mp-jump";
                jump.innerHTML = pin + '<span data-mp="place"></span>';
                jump.lastChild.textContent = t("place");
                jump.onclick = () => { if (visit(...place.slice(1).map(Number))) dismiss(); };
                bubble.append(jump);
            } else bubble.append(message.text);
            log.append(bubble);
            if (received.size > 80) {
                received.delete(received.values().next().value);
                log.firstChild.remove();
            }
            if (view === "chat" && (nearBottom || own)) log.scrollTop = log.scrollHeight;
        }
        // One chime per new batch, even when chat is already open.
        if (incoming && notify) notifyChat?.();
    }
    function drawSaves() {
        const list = get("save-list");
        list.replaceChildren();
        get("saves").hidden = !entries.length;
        const formatter = new Intl.DateTimeFormat(document.documentElement.lang, {
            day:"numeric",month:"numeric",year:"numeric",hour:"2-digit",minute:"2-digit"
        });
        for (const entry of entries) {
            const row = document.createElement("div");
            row.className = "mp-save-row";
            row.innerHTML = `
                <button type="button" class="mp-load">
                    <span class="mp-face"></span>
                    <span><bdi></bdi><small></small></span>
                    <strong></strong>
                </button>
                <button type="button" class="mp-delete">
                    <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true">
                        <path d="M3 6h18M9 6V3h6v3M6 6l1 15h10l1-15M10 9v9M14 9v9"/>
                    </svg>
                </button>`;
            face(row.querySelector(".mp-face"),entry.guest);
            row.querySelector("bdi").textContent = entry.name;
            row.querySelector("small").textContent = (entry.coop ? t("coop")+" · " : "") +
                (entry.guests ?? [entry.guest]).map(g=>g.name || guestName(entry)).join(", ") +
                (entry.ai ? " · "+entry.ai+" "+t("ai") : "") + " · " + formatter.format(entry.time);
            row.querySelector("strong").textContent = t("load");
            row.querySelector(".mp-load").onclick = () => {
                // Saving again replaces this save, so it keeps its name.
                get("save-name").value = entry.name;
                run(() => load(entry.id));
            };
            const del = row.querySelector(".mp-delete");
            del.title = t("remove") + " · " + entry.name;
            del.setAttribute("aria-label",del.title);
            del.onclick = () => {
                previousView = view;
                selectedSave = entry;
                get("delete-name").textContent = entry.name;
                show("delete");
            };
            list.append(row);
        }
    }
    async function refreshSaves() {
        if (!saves || !supportsSaves()) return;
        const token = ++listGeneration;
        try {
            const data = await saves();
            if (listGeneration !== token || view !== "setup") return;
            entries = data;
            drawSaves();
            buttons();
        } catch {
            if (token === listGeneration && view === "setup") status("offline");
        }
    }
    get("delete-confirm").onclick = () => run(async () => {
        const entry = selectedSave;
        if (view !== "delete" || !entry || !entries.includes(entry)) return;
        if (await remove(entry.id) === false) return status("failed");
        if (view !== "delete") return;
        entries = entries.filter(s=>s !== entry);
        selectedSave = null;
        drawSaves();
        show("setup");
    });
    function openSave() {
        if (!canSave() || view === "saving") return;
        wantWorld();
        previousView = view;
        if (!get("save-name").value) get("save-name").value = room.players.slice(1).map((_,i)=>name(i+1)).join(", ").slice(0,64);
        show("saving");
        if (!saving) {
            get("save-name").focus();
            get("save-name").select();
        }
    }
    get("save").onclick = openSave;
    get("save-name").oninput = buttons;
    get("saving").onsubmit = async event => {
        event.preventDefault();
        const title = get("save-name").value.trim();
        if (!canSave() || saving || pending || !title || view !== "saving") return;
        const token = ++saveGeneration;
        saving = true;
        saveError = "";
        buttons();
        drawStatus();
        try {
            if (await save(title) === false) throw Error("failed");
            wantWorld();
            if (token === saveGeneration && view === "saving") hide();
        } catch (e) {
            if (token === saveGeneration) saveError = e.message === "capacity" ? "saveFull" :
                e.message === "offline" ? "offline" : "saveFailed";
        } finally {
            if (token === saveGeneration) {
                saving = false;
                drawStatus();
                buttons();
            }
        }
    };
    function localize() {
        get("pause-leave").textContent = t("leave");
        for (const node of panel.querySelectorAll("[data-mp]")) node.textContent = t(node.dataset.mp);
        copyCode(get("copy"),get("share"),t("copy"));
        get("place").title = t("sendPlace");
        get("place").setAttribute("aria-label",t("sendPlace"));
        for (const [id,key] of [["save-name","saveName"],["code","code"],["share","code"],["input","message"],["close","close"],["more","more"]]) {
            get(id).setAttribute("aria-label",t(key));
            if (get(id).tagName === "INPUT") get(id).placeholder = t(key);
        }
        opener.querySelector("span").textContent = t("title") + (resumable ? " ↻" : "");
        opener.dataset.tip = incompatible ? t("version") : resumable ? t("resume") : multiplayerTitle();
        if (playing()) { drawRecipients(); drawChat(); }
        if (view === "setup") drawSaves();
        if (view === "lobby") drawLobby();
        if (view) drawTitle();
        drawStatus();
    }
    function drawTitle() {
        get("portrait").hidden = view !== "chat" || group();
        if (view === "chat" && opponent()) face(get("portrait"),opponent());
        get("title").textContent = view === "chat" ? (group() ? t("chat") : name(1 - room.seat)) : t(view === "saving" ? "save" : "title");
    }
    function show(next) {
        if (!view) focusBefore = document.activeElement;
        view = next;
        overlay.hidden = false;
        frontMenu.classList.add("behind-multiplayer");
        for (const id of ["login","setup","resume","lobby","chat","question","saving","delete"]) get(id).hidden = view !== id;
        if (incompatible) get("resume").hidden = true;
        get("leave").hidden = view !== "chat" && view !== "lobby" && !(view === "resume" && incompatible);
        get("save").hidden = view !== "chat" || !canSave();
        get("actions").hidden = get("leave").hidden && get("save").hidden;
        back.hidden = !["question","saving","delete"].includes(view) || !previousView;
        toggle.setAttribute("aria-expanded",String(view === "chat"));
        drawTitle();
        drawStatus();
        const contacts = get("contacts");
        contacts.replaceChildren();
        if (view === "setup") {
            get("join").hidden = !get("code").value;
            if (friends) contacts.append(friends("setup"));
        }
        if (view === "lobby") drawLobby();
        get("more").hidden = view !== "chat";
        if (view === "chat") {
            get("actions").hidden = ready();
            get("more").setAttribute("aria-expanded",String(!ready()));
            unread = 0;
            drawChat();
            log.scrollTop = log.scrollHeight;
        }
        buttons();
        panel.focus({preventScroll:true});
        if (view === "chat" && !matchMedia("(pointer:coarse)").matches) input.focus();
    }
    function hide() {
        overlay.hidden = true;
        frontMenu.classList.remove("behind-multiplayer");
        if (error === "badMessage") { error = ""; drawStatus(); }
        toggle.setAttribute("aria-expanded","false");
        view = "";
        if (focusBefore?.isConnected) focusBefore.focus({preventScroll:true});
        focusBefore = null;
    }
    function open() {
        if (room) return show(playing() ? "chat" : "lobby");
        status("");
        show(!connected() ? "login" : resumable ? "resume" : "setup");
        if (view === "setup") refreshSaves();
    }
    function confirmLeave() {
        if (saving) return openSave();
        if (view === "question" || (!room && !incompatible)) return;
        previousView = view;
        show("question");
    }
    function dismiss() {
        if (pending) return;
        if (view === "lobby") return run(leave);
        get("code").value = "";
        get("contacts").replaceChildren();
        clearSaves();
        hide();
    }
    function clearSaves() {
        listGeneration++;
        entries = [];
        selectedSave = null;
        get("delete-name").textContent = "";
        get("save-list").replaceChildren();
        get("saves").hidden = true;
    }
    function close() {
        hide();
        clearSaves();
        saveGeneration++;
        saving = false;
        saveError = "";
        get("save-name").value = "";
        room = null;
        document.documentElement.classList.remove("mp-can-save");
        incompatible = resumable = false;
        dock.hidden = true;
        unread = 0;
        received.clear();
        get("code").value = get("share").value = input.value = "";
        draft = undefined;
        get("contacts").replaceChildren();
        get("players").replaceChildren();
        get("rules").replaceChildren();
        get("traits").replaceChildren();
        options = [];
        get("values").replaceChildren();
        get("friends").replaceChildren();
        get("portrait").replaceChildren();
        get("title").textContent = "";
        recipient.replaceChildren();
        log.replaceChildren();
        toggle.querySelector("bdi").textContent = "";
        toggle.querySelector(".mp-face").replaceChildren();
        toggle.removeAttribute("aria-label");
        toggle.removeAttribute("title");
        status("");
        localize();
    }
    function update(next) {
        if (!room) clearSaves();
        if (!room || next.seat !== room.seat) selectedSeat = next.seat;
        else if (selectedSeat >= room.humans) {
            const aiIndex = selectedSeat - room.humans;
            selectedSeat = aiIndex < next.ai ? next.humans+aiIndex : next.seat;
        } else if (selectedSeat >= next.humans || next.players.length < room.players.length) {
            // A guest leaving compacts the human seats. Avoid silently editing a successor.
            selectedSeat = next.seat;
        }
        // Reopening an existing match delivers history on the first poll.
        const notify = playing() || room?.phase === "waiting";
        const started = !playing() && next.phase === "playing";
        const newest = next.chat?.[next.chat.length - 1];
        const hasChat = newest && !received.has(newest.seat + ":" + newest.id);
        const changed = !room || room.phase !== next.phase || room.players.length !== next.players.length ||
            ["coop","ai","humans","mapSize","seat","lobbyRevision"].some(k=>room[k]!==next[k]) ||
            next.players !== room.players && next.players.some((p,i) => ["avatar","name","online","joined","id"].some(key => p?.[key] !== room.players[i]?.[key]));
        room = next;
        if (!changed && !hasChat) return;
        if (changed) dock.hidden = !playing();
        if (started) {
            document.documentElement.classList.toggle("mp-can-save",canSave());
            get("friends").replaceChildren();
            hide();
        }
        if (playing()) {
            if (changed) drawRecipients();
            const count = unread;
            messages(notify);
            if (changed || count !== unread) drawChat();
            if (changed && view === "chat") drawTitle();
        } else if (next.phase === "waiting") {
            if (view !== "lobby") show("lobby");
            else if (changed) drawLobby();
        }
        drawStatus();
        buttons();
    }

    async function openMultiplayer() {
        const menu = opener.closest("#front-menu");
        if (menu.hasAttribute("aria-busy") || pending || opener.hasAttribute("aria-busy")) return;
        menu.setAttribute("aria-busy","true");
        try {
            const phase = await checkResume?.();
            if (!menu.hidden) {
                open();
                // Reopen a waiting room directly. Playing requires consent to restart the clock.
                if (phase === "waiting" && view === "resume" && !incompatible) await run(() => resumeGame(true));
            }
        } catch (e) {
            if (!menu.hidden) {
                if (e.message === "auth") show("login");
                else { open(); status(e.message === "limited" ? "limited" : "offline"); }
            }
        } finally { menu.removeAttribute("aria-busy"); }
    }
    opener.onclick = openMultiplayer;
    get("profile").onclick = () => { hide(); profile(); };
    get("resume").onclick = () => run(resumeGame);
    get("create").onclick = () => run(create);
    const codeInput = get("code");
    codeInput.enterKeyHint = "go";
    codeInput.oninput = () => {
        if (error === "invalid") status("");
        codeInput.value = codeInput.value.toUpperCase().replace(/[\s-]/g,"");
        get("join").hidden = !codeInput.value;
    };
    get("entry").onsubmit = event => {
        event.preventDefault();
        const code = get("code").value.replace(/[\s-]/g,"").toUpperCase();
        // Numeric device-pairing codes are never room invitations.
        if (!/^[A-HJ-NP-Z2-9]{8}$/.test(code) || /^\d+$/.test(code)) return status("invalid");
        run(() => join(code));
    };
    get("start").onclick = () => { if (ready()) run(start); };
    get("leave").onclick = () => view === "lobby" ? run(leave) : confirmLeave();
    get("pause-leave").onclick = confirmLeave;
    get("confirm").onclick = () => run(leave);
    get("more").onclick = () => {
        const actions = get("actions");
        actions.hidden = !actions.hidden;
        get("more").setAttribute("aria-expanded",String(!actions.hidden));
        if (!actions.hidden) revealMenuSection(actions);
    };
    toggle.onclick = () => view ? dismiss() : show("chat");
    get("close").onclick = dismiss;
    input.oninput = () => {
        draft = undefined;
        if (error === "badMessage") { error = ""; drawStatus(); }
        buttons();
    };
    get("form").onsubmit = async event => {
        event.preventDefault();
        const text = input.value.trim();
        if (!text || pending || !playing()) return;
        // Reuse the server's idempotency key on manual retry, including
        // before the next poll recovers a lost response.
        const message = draft ??= {text,id:newMessageId(),...(group() && recipient.value !== "" ? {to:Number(recipient.value)} : {})};
        if (await run(() => send(message)) !== false && draft === message) {
            draft = undefined;
            input.value = "";
        }
        buttons();
        if (view === "chat") input.focus();
    };
    get("place").onclick = () => {
        const place = camera();
        if (pending || !playing() || place.length !== 3) return;
        // The text being written stays, only this message goes out.
        run(() => send({text:`[map ${place.join(" ")}]`,id:newMessageId(),
            ...(group() && recipient.value !== "" ? {to:Number(recipient.value)} : {})}));
    };
    overlay.onclick = event => { if (event.target === overlay) dismiss(); };
    overlay.onkeydown = event => {
        event.stopPropagation();
        if (event.isComposing) return;
        if (event.key === "Escape") {
            event.preventDefault();
            dismiss();
        } else if (event.key === "Tab") {
            event.preventDefault();
            if (pending) return;
            const targets = [...panel.querySelectorAll("button:enabled,input:enabled,select:enabled")].filter(x => x.getClientRects().length);
            const i = targets.indexOf(document.activeElement);
            targets[(i + (event.shiftKey ? -1 : 1) + targets.length) % targets.length]?.focus();
        }
    };
    overlay.onkeyup = event => event.stopPropagation();
    document.addEventListener("wimpeltal-language",localize);
    localize();
    return {
        open,close,update,status,confirmLeave,openSave,runInvitation:run,
        progress,
        available(value,checking = false) {
            // A tap that is still waiting gets its answer even without a service.
            const show = value || checking || wanted;
            opener.hidden = !show;
            opener.closest("#front-menu").classList.toggle("mp-ready",!!show);
            if (!value && checking) {
                opener.onclick = queueMultiplayer;
                return;
            }
            opener.onclick = openMultiplayer;
            opener.removeAttribute("aria-busy");
            const queued = wanted;
            wanted = false;
            if (queued && !frontMenu.hidden) opener.click();
        },
        resume(value,versionMismatch = false) {
            resumable = value;
            incompatible = value && versionMismatch;
            localize();
            if (view === "resume") open();
        }
    };
}
