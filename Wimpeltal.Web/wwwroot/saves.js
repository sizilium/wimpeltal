import { localText } from "./locales.js";
import { missionLabel } from "./campaign.js";
import { syncNow, credential } from "./save-sync.js";
import { withSaves, deletedMark, profileKey } from "./storage.js";

// Save list, deletion and save failures (A3, A4).
// - The list shows the newest save first with date and time in the
//   visitor's locale and, where the save tells it, mission or free game and
//   the played time. Dates are kept next to the saves in localStorage
//   (`wimpeltal.saveTimes`), never inside the save bytes: the save format
//   stays unchanged. Saves without a recorded date stay listed, undated.
// - Deleting asks exactly once. It never touches the resume slot (another
//   database), saves of the earlier "siedler" database (read-only), the
//   slots this tab plays, or a slot another tab plays (Web Lock).

const local = localText;
const timesKey = profileKey("wimpeltal.saveTimes");
const lockPrefix = "wimpeltal-save:";
const quickPattern = /^quicksave-(\d\d)-(\d\d)-(\d\d)-(\d\d)-(\d\d)-(\d\d)(?:-\d+)?$/;
const quickLabel = () => local("Schnellspeicherung","Quick save","Salvataggio rapido","Sauvegarde rapide","Guardado rápido","Snel opgeslagen");

// ---- Failure causes -------------------------------------------------------

let failureKind = null;

// Called with the error of an IndexedDB commit. The C# side only learns
// that the save failed; the cause stays here.
export function noteSaveError(error) {
    const name = String(error?.name ?? ""), text = name + " " + String(error?.message ?? error ?? "");
    failureKind = name === "QuotaExceededError" || /quota|NS_ERROR_FILE_NO_DEVICE_SPACE|disk is full|storage (?:is )?full/i.test(text) ? "full"
        : /^(?:SecurityError|InvalidStateError|NotAllowedError)$/.test(name) ||
          /indexedDB is (?:not defined|undefined|null)|private (?:mode|browsing)|access (?:is )?denied|not allowed/i.test(text) ? "blocked"
        : "other";
}
export function clearSaveError() { failureKind = null; }
export function saveErrorKind() { return failureKind; }

export function saveFailure(t, protectedSlot) {
    if (protectedSlot)
        return local("Spielstand geändert oder geschützt. Bitte unter einem neuen Namen speichern.",
            "Save changed or protected. Please save under a new name.",
            "Salvataggio modificato o protetto. Salva con un altro nome.",
            "Sauvegarde modifiée ou protégée. Enregistrez sous un autre nom.",
            "Partida modificada o protegida. Guárdala con otro nombre.",
            "Opgeslagen spel gewijzigd of beveiligd. Sla het op onder een andere naam.");
    if (failureKind === "full")
        return local("Der Speicher des Browsers ist voll. Lösche alte Spielstände (Spielmenü › Speichern) und speichere erneut. Die Partie läuft weiter.",
            "Browser storage is full. Delete old saves (Game menu › Save) and save again. Your game is still running.",
            "La memoria del browser è piena. Elimina i vecchi salvataggi (Menu di gioco › Salva) e salva di nuovo. La partita continua.",
            "Le stockage du navigateur est plein. Supprimez d’anciennes sauvegardes (Menu du jeu › Sauvegarder) et réessayez. La partie continue.",
            "El almacenamiento del navegador está lleno. Borra partidas antiguas (Menú del juego › Guardar) y vuelve a guardar. La partida sigue.",
            "De browseropslag is vol. Verwijder oude spellen (Spelmenu › Opslaan) en sla opnieuw op. Je spel loopt door.");
    if (failureKind === "blocked")
        return local("Der Browser erlaubt hier kein Speichern (privates Fenster oder gesperrte Websitedaten). Die Partie läuft weiter.",
            "This browser does not allow saving here (private window or blocked site data). Your game is still running.",
            "Il browser non consente di salvare qui (finestra privata o dati del sito bloccati). La partita continua.",
            "Le navigateur n’autorise pas l’enregistrement ici (fenêtre privée ou données du site bloquées). La partie continue.",
            "El navegador no permite guardar aquí (ventana privada o datos del sitio bloqueados). La partida sigue.",
            "De browser staat hier geen opslag toe (privévenster of geblokkeerde sitegegevens). Je spel loopt door.");
    return local("Der Browser konnte den Spielstand nicht dauerhaft speichern. Die Partie läuft weiter, versuche es erneut.",
        "The browser could not save your game permanently. Your game is still running; please try again.",
        "Il browser non ha potuto salvare la partita. La partita continua, riprova.",
        "Le navigateur n’a pas pu enregistrer la partie. La partie continue, réessayez.",
        "El navegador no pudo guardar la partida. La partida sigue; inténtalo de nuevo.",
        "De browser kon het spel niet opslaan. Je spel loopt door; probeer het opnieuw.");
}

// ---- Dates ---------------------------------------------------------------

function readTimes() {
    try {
        const value = JSON.parse(localStorage.getItem(timesKey) ?? "{}");
        return value && typeof value === "object" && !Array.isArray(value) ? value : {};
    } catch { return {}; }
}
function writeTimes(change) {
    try {
        const times = readTimes();
        change(times);
        localStorage.setItem(timesKey, JSON.stringify(times));
    } catch { /* A missing date never blocks a save. */ }
}

// Called after IndexedDB committed a slot ("Name.save"), for every kind of
// save: named, save and leave, F5.
export function noteSaved(file, sync, stamp=Date.now()) {
    failureKind = null;
    writeTimes(times => { times[file] = stamp; });
    if (sync) {
        engine = sync;
        // The engine records its quick save slot once the commit returns.
        setTimeout(refreshLocks, 250);
    }
}

export function syncTime(name, stamp) {
    writeTimes(times => { if (stamp) times[name]=stamp; else delete times[name]; });
}

function savedAt(name, times) {
    const stamp = Number(times[name + ".save"]);
    if (Number.isFinite(stamp) && stamp > 0) return stamp;
    const quick = quickPattern.exec(name);
    if (!quick) return undefined;
    const [, d, m, y, h, min, s] = quick.map(Number);
    const date = new Date(2000 + y, m - 1, d, h, min, s).getTime();
    return Number.isFinite(date) ? date : undefined;
}

function dateFormat() {
    const page = document.documentElement.lang;
    const visitor = (navigator.languages ?? [navigator.language]).find(tag => tag?.split("-")[0].toLowerCase() === page);
    try { return new Intl.DateTimeFormat(visitor ?? page, {dateStyle:"medium", timeStyle:"short"}); }
    catch { return new Intl.DateTimeFormat(undefined, {dateStyle:"medium", timeStyle:"short"}); }
}

function playedTime(seconds) {
    const h = Math.floor(seconds / 3600), m = Math.floor(seconds / 60) % 60, s = seconds % 60;
    return (h ? h + ":" + String(m).padStart(2, "0") : String(m)) + ":" + String(s).padStart(2, "0");
}

// Device conflict files keep their stable key, including when two copies
// have the same display name. Show the player how the copy originated.
function slotLabel(name) {
    const copy = /^(.*) \(([a-f0-9]{10})\)$/.exec(name);
    const base = copy ? copy[1] : name;
    if (/^Resume \([a-f0-9]{16}\)$/.test(base))
        return local("Sicherung beim Geräteabgleich","Device sync backup","Backup di sincronizzazione","Copie de synchronisation","Copia de sincronización","Back-up bij synchronisatie");
    if (copy) return (quickPattern.test(base) ? quickLabel() : base) + " · " +
        local("Sicherung","Backup","Copia","Copie","Copia","Kopie");
    return quickPattern.test(name) ? quickLabel() : name;
}

function describe(entry) {
    const parts = [];
    if (entry.time !== undefined) parts.push(dateFormat().format(entry.time));
    if (entry.type === 0 && entry.mission >= 0)
        parts.push(local("Mission","Mission","Missione","Mission","Misión","Missie") + " " + missionLabel(entry.mission + 1));
    else if (entry.type === 1) parts.push(local("Einführung","Tutorial","Tutorial","Tutoriel","Tutorial","Uitleg"));
    else if (entry.type >= 2) parts.push(local("Freies Spiel","Free game","Partita libera","Partie libre","Partida libre","Vrij spel"));
    if (entry.seconds >= 0) parts.push(local("Spielzeit","Game time","Tempo di gioco","Temps de jeu","Tiempo de juego","Speeltijd") + " " + playedTime(entry.seconds));
    return parts.join(" · ");
}

function entries(sync) {
    const names = Array.from(sync("SaveNames") ?? []);
    let details = [];
    try { details = Array.from(sync("SaveDetails") ?? []); } catch { details = []; }
    const known = details.length === 4 * names.length;
    const times = readTimes();
    const list = names.map((name, i) => ({
        name, quick: quickPattern.test(name), time: savedAt(name, times),
        type: known ? details[4*i] : -1, mission: known ? details[4*i+1] : -1, seconds: known ? details[4*i+3] : -1
    }));
    // Newest first. Undated saves follow in name order.
    return list.sort((a, b) => (b.time ?? -Infinity) - (a.time ?? -Infinity) ||
        a.name.localeCompare(b.name, undefined, {numeric:true}));
}

// ---- Slots in use (Web Locks) ----------------------------------------------

let engine;
const held = new Map();
let lockTimer;

// Hold a shared lock for every slot this tab plays, so other tabs do not
// offer to delete it. Released when the game ends or switches slot.
function refreshLocks() {
    clearTimeout(lockTimer);
    if (!engine || !navigator.locks) return;
    let names = [];
    try { names = Array.from(engine("CurrentSaveNames") ?? []); } catch { names = []; }
    for (const [name, release] of held)
        if (!names.includes(name)) { release(); held.delete(name); }
    for (const name of names) {
        if (held.has(name)) continue;
        let release;
        const playing = new Promise(resolve => { release = resolve; });
        held.set(name, release);
        navigator.locks.request(lockPrefix + name, {mode:"shared"}, () => playing)
            .catch(() => { if (held.get(name) === release) held.delete(name); });
    }
    if (held.size) lockTimer = setTimeout(refreshLocks, 3000);
}

// Resolves to "deleted", "busy" (played here or in another tab), "legacy"
// (only in the earlier database, read-only) or "failed".
async function deleteSave(name, sync) {
    let allowed = false;
    try { allowed = sync("CanDeleteSave", name); } catch { return "failed"; }
    if (!allowed) return "busy";
    const remove = async () => {
        const key = name + ".save";
        // An older copy under the same name in the earlier, read-only
        // database would come back at the next start (readSaves fills gaps
        // from it). Never touch that database: remember the deletion instead.
        let legacy = false;
        await withSaves("readonly", store => {
            const request = store.count(key);
            request.onsuccess = () => { legacy = request.result > 0; };
        }, "siedler");
        const expected = credential() ? sync("SaveSnapshot", name) : null;
        let found = false, stale = false;
        // Check, delete and mark in one transaction, like commitSave: if the
        // mark cannot be written, nothing is deleted.
        await withSaves("readwrite", store => {
            const request = store.get(key);
            request.onsuccess = () => {
                if (request.result === undefined) return;
                if (expected) {
                    const other = request.result instanceof ArrayBuffer ? new Uint8Array(request.result) : request.result;
                    if (other.length !== expected.length || expected.some((v,i)=>other[i]!==v)) {
                        stale = true;
                        return;
                    }
                }
                found = true;
                store.delete(key);
                store.delete(["save-time",key]);
                if (credential()) store.put(Date.now(), ["sync-delete",key]);
                if (legacy) store.put(Date.now(), deletedMark(key));
            };
        });
        if (stale) { syncNow(); return "busy"; }
        if (!found && legacy) return "legacy";
        try { sync("ForgetSave", name); } catch {}
        writeTimes(times => { delete times[key]; });
        syncNow();
        return "deleted";
    };
    try {
        if (!navigator.locks) return await remove();
        return await navigator.locks.request(lockPrefix + name, {mode:"exclusive", ifAvailable:true},
            lock => lock ? remove() : "busy");
    } catch (error) {
        console.warn("Delete save", error);
        return "failed";
    }
}

function deleteMessage(result) {
    return result === "busy" ? local("Dieser Spielstand wird gerade gespielt (hier oder in einem anderen Tab) und kann nicht gelöscht werden.",
            "This save is being played (here or in another tab) and cannot be deleted.",
            "Questo salvataggio è in uso (qui o in un’altra scheda) e non può essere eliminato.",
            "Cette sauvegarde est en cours de jeu (ici ou dans un autre onglet) et ne peut pas être supprimée.",
            "Esta partida se está jugando (aquí o en otra pestaña) y no se puede borrar.",
            "Dit spel wordt gespeeld (hier of in een ander tabblad) en kan niet worden verwijderd.")
        : result === "legacy" ? local("Dieser Spielstand stammt aus einer älteren Version und kann hier nicht gelöscht werden.",
            "This save comes from an older version and cannot be deleted here.",
            "Questo salvataggio proviene da una versione precedente e non può essere eliminato qui.",
            "Cette sauvegarde provient d’une ancienne version et ne peut pas être supprimée ici.",
            "Esta partida procede de una versión anterior y no se puede borrar aquí.",
            "Dit spel komt uit een oudere versie en kan hier niet worden verwijderd.")
        : local("Löschen fehlgeschlagen. Der Spielstand bleibt erhalten.",
            "Could not delete. The save is kept.",
            "Eliminazione non riuscita. Il salvataggio resta.",
            "Échec de la suppression. La sauvegarde est conservée.",
            "No se pudo borrar. La partida se conserva.",
            "Verwijderen mislukt. Het spel blijft bewaard.");
}

// Names that exist only in the earlier, read-only database get no delete
// button. Any read error keeps the buttons: deleting then explains itself.
async function currentKeys() {
    let keys;
    await withSaves("readonly", store => {
        const request = store.getAllKeys();
        request.onsuccess = () => { keys = new Set(request.result); };
    });
    return keys;
}

const trash = `<svg viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path d="M9 3h6l1 2h4v2H4V5h4zM6 9h12l-1 12H7z" fill="currentColor"/><path d="M10 11v8M14 11v8" stroke="#2a1a12" stroke-width="1.6"/></svg>`;

// ---- Dialog -------------------------------------------------------------------

function buildList(list, sync, {saving, pick, ask}) {
    list.replaceChildren();
    const items = entries(sync);
    // The slots of the game in this tab cannot be deleted; say so instead.
    let playing = [];
    try { playing = Array.from(sync("CurrentSaveNames") ?? []); } catch { playing = []; }
    for (const entry of items) {
        const row = document.createElement("div");
        row.className = "slot-row";
        row.dataset.name = entry.name;
        // The cleanup list in the leave dialog only deletes: plain text there.
        const main = document.createElement(pick ? "button" : "div");
        main.className = "slot-main";
        if (pick) main.dataset.slot = entry.name;
        const icon = document.createElement("i");
        icon.className = "glyph save";
        icon.setAttribute("aria-hidden", "true");
        const label = document.createElement("span");
        const title = document.createElement("b");
        title.textContent = slotLabel(entry.name);
        const meta = document.createElement("small");
        meta.textContent = describe(entry);
        label.append(title);
        if (meta.textContent) label.append(meta);
        main.append(icon, label);
        if (pick) {
            const action = document.createElement("strong");
            action.textContent = saving ? local("Speichern","Save","Salva","Enregistrer","Guardar","Opslaan")
                : local("Laden","Load","Carica","Charger","Cargar","Laden");
            main.append(action);
            main.onclick = () => pick(entry);
        }
        if (playing.includes(entry.name)) {
            const note = document.createElement("em");
            note.className = "slot-current";
            note.textContent = local("Aktuelle Partie","Current game","Partita in corso","Partie en cours","Partida actual","Huidig spel");
            label.append(note);
            row.classList.add("playing");
            row.append(main);
            list.append(row);
            continue;
        }
        const remove = document.createElement("button");
        remove.type = "button";
        remove.className = "slot-delete";
        remove.dataset.delete = entry.name;
        remove.innerHTML = trash;
        const what = title.textContent + (title.textContent !== entry.name && meta.textContent ? " (" + meta.textContent + ")" : "");
        remove.title = local("Spielstand löschen","Delete save","Elimina salvataggio","Supprimer la sauvegarde","Borrar partida","Spel verwijderen") + ": " + what;
        remove.setAttribute("aria-label", remove.title);
        remove.onclick = () => ask(entry, remove);
        row.append(main, remove);
        list.append(row);
    }
    if (!items.length)
        list.textContent = local("Noch keine Spielstände","No saved games yet","Nessun salvataggio","Aucune sauvegarde","No hay partidas guardadas","Geen opgeslagen spellen");
    currentKeys().then(keys => {
        if (!keys) return;
        for (const remove of list.querySelectorAll("[data-delete]"))
            if (!keys.has(remove.dataset.delete + ".save")) remove.remove();
    }).catch(() => {});
    return items;
}

// One confirmation, the same for touch, mouse and keyboard.
function confirmDelete(panel, sync, entry, opener, {busy, done, warn}) {
    const box = panel.querySelector(".slot-confirm");
    const question = box.querySelector("p");
    const name = "“" + slotLabel(entry.name) + "”" + (slotLabel(entry.name) !== entry.name && describe(entry) ? " (" + describe(entry) + ")" : "");
    question.textContent = local("Spielstand endgültig löschen?","Delete this save permanently?","Eliminare definitivamente il salvataggio?","Supprimer définitivement cette sauvegarde ?","¿Borrar la partida definitivamente?","Dit spel definitief verwijderen?") + " " + name;
    if (credential()) question.textContent += " " + local("Auch auf den verbundenen Geräten.","Also on linked devices.","Anche sui dispositivi collegati.","Aussi sur les appareils liés.","También en los dispositivos vinculados.","Ook op gekoppelde apparaten.");
    box.hidden = false;
    busy(true);
    const cancel = box.querySelector(".slot-keep"), confirm = box.querySelector(".slot-drop");
    const close = () => {
        box.hidden = true;
        busy(false);
        if (opener.isConnected) opener.focus({preventScroll:true});
    };
    cancel.onclick = close;
    box.onkeydown = event => {
        if (event.key !== "Escape") return;
        event.preventDefault();
        event.stopPropagation();
        close();
    };
    confirm.onclick = async () => {
        if (panel.hasAttribute("aria-busy")) return;
        panel.setAttribute("aria-busy","true");
        let result;
        try { result = await deleteSave(entry.name, sync); }
        finally { panel.removeAttribute("aria-busy"); }
        box.hidden = true;
        busy(false);
        if (result === "deleted") done(entry);
        else {
            warn(deleteMessage(result));
            if (opener.isConnected) opener.focus({preventScroll:true});
        }
    };
    box.scrollIntoView?.({block:"nearest"});
    cancel.focus({preventScroll:true});
}

const confirmMarkup = () => `
    <aside class="slot-confirm" hidden>
      <p role="alert"></p>
      <button class="slot-keep" type="button">${local("Abbrechen","Cancel","Annulla","Annuler","Cancelar","Annuleren")}</button>
      <button class="slot-drop" type="button">${local("Löschen","Delete","Elimina","Supprimer","Borrar","Verwijderen")}</button>
    </aside>`;

function focusRow(list, index, fallback) {
    const rows = list.querySelectorAll(".slot-row");
    const row = rows[Math.min(index, rows.length - 1)];
    (row?.querySelector("button") ?? fallback)?.focus({preventScroll:true});
}

export function prepareSaves(menu, host, t, sync, invoke, loaded, failure) {
    if (menu !== "load" && menu !== "save") return;
    engine = sync;
    refreshLocks();
    const saving = menu === "save";
    const panel = host.querySelector(".save-slots:not(.slot-cleanup)") ?? document.createElement("section");
    panel.className = "game-menu save-slots";
    panel.removeAttribute("aria-busy");
    panel.dataset.hub = menu;
    panel.setAttribute("role","dialog");
    panel.setAttribute("aria-labelledby","slot-title");
    const title = saving ? local("Spiel speichern","Save game","Salva partita","Sauvegarder la partie","Guardar partida","Spel opslaan") : t("Spiel laden","Load game");
    const info = local("In diesem Browser","In this browser","In questo browser","Dans ce navigateur","En este navegador","In deze browser");
    panel.innerHTML = `
        <header><h2 id="slot-title">${title}</h2>
            <button class="hub-close" data-action="CloseBox" aria-label="${t("Schliessen","Close")}">×</button></header>
        <form>
          <label for="slot-name">${local("Name des Spielstands","Save name","Nome salvataggio","Nom de la sauvegarde","Nombre de la partida","Naam van het spel")}</label>
          <div><input id="slot-name" maxlength="128" autocomplete="off" required>
            <button id="slot-write">${t("Speichern","Save")}</button></div>
        </form>
        <p role="alert" hidden></p>
        <aside class="slot-replace" hidden>
          <p></p>
          <button id="slot-cancel" type="button">${t("Abbrechen","Cancel")}</button>
          <button id="slot-overwrite" type="button">${local("Überschreiben","Overwrite","Sovrascrivi","Écraser","Sobrescribir","Overschrijven")}</button>
        </aside>${confirmMarkup()}
        ${credential() ? "" : `<h3>${info}</h3>`}<div class="slot-list"></div>`;
    if (!panel.isConnected) host.append(panel);
    const get = selector => panel.querySelector(selector);
    const form = get("form"), input = get("input"), question = get(".slot-replace"), warning = get(":scope > [role=alert]");
    const list = get(".slot-list");
    let names = [];
    if (!saving) form.remove();
    function warn(message) {
        warning.textContent = message;
        warning.hidden = false;
    }
    function reset() {
        question.hidden = true;
        warning.hidden = true;
        form.inert = list.inert = false;
    }
    const busy = on => {
        form.inert = list.inert = on;
        if (on) warning.hidden = true;
    };
    let selectedName;
    async function pick(entry) {
        reset();
        if (saving) {
            selectedName = entry.name;
            input.value = entry.quick ? entry.name : slotLabel(entry.name);
            if (Array.from(sync("CurrentSaveNames") ?? []).includes(entry.name))
                return void write(entry.name, true);
            form.requestSubmit();
            return;
        }
        // A player can tap a row before the refresh started on opening has returned.
        if (refresh && navigator.onLine) {
            if (list.hasAttribute("aria-busy")) return;
            list.setAttribute("aria-busy","true");
            busy(true);
            // The slot may be the last item in a large account. A fixed delay
            // could open its older copy while the new one is still downloading.
            let offline;
            const disconnected = new Promise(resolve=>offline=()=>resolve());
            window.addEventListener("offline",offline,{once:true});
            try { await Promise.race([refresh,disconnected]); }
            finally {
                window.removeEventListener("offline",offline);
                list.removeAttribute("aria-busy");
                busy(false);
            }
            if (!panel.isConnected || panel.refreshSlots !== fill) return;
            if (panel.hidden || !names.includes(entry.name)) return;
        }
        try {
            if (sync("LoadNamedGame", entry.name)) {
                loaded();
                refreshLocks();
                return;
            }
        } catch (error) { console.error(error); }
        warn(local("Spielstand nicht lesbar. Prüfe, ob es eine neuere Spielversion gibt.",
            "Cannot read this save. Check for a newer game version.",
            "Salvataggio illeggibile. Verifica se il gioco ha aggiornamenti.",
            "Sauvegarde illisible. Vérifiez si une mise à jour du jeu existe.",
            "No se puede leer la partida. Comprueba si hay una versión más reciente.",
            "Onleesbaar spelbestand. Controleer of er een nieuwere spelversie is."));
    }
    function ask(entry, opener) {
        reset();
        confirmDelete(panel, sync, entry, opener, {busy, warn, done: () => {
            const index = [...list.querySelectorAll(".slot-row")].findIndex(row => row.dataset.name === entry.name);
            fill();
            focusRow(list, Math.max(0, index), saving ? input : get(".hub-close"));
            warn(local("Spielstand gelöscht.","Save deleted.","Salvataggio eliminato.","Sauvegarde supprimée.","Partida borrada.","Spel verwijderd."));
        }});
    }
    function fill() {
        names = buildList(list, sync, {saving, pick, ask}).map(entry => entry.name);
    }
    fill();
    panel.refreshSlots = fill;
    const refresh = !saving && credential() && navigator.onLine && syncNow(false);
    async function write(name, replace) {
        if (panel.hasAttribute("aria-busy")) return;
        reset();
        panel.setAttribute("aria-busy","true");
        try {
            if (await invoke("SaveNamedGame", name, replace)) {
                sync("ChooseGameMenu","CloseBox");
                return;
            }
        } catch (error) { console.error(error); }
        finally { panel.removeAttribute("aria-busy"); }
        warn(failure());
        // A full storage is solved right here: the list below deletes.
        if (failureKind === "full") list.querySelector("[data-delete]")?.focus();
    }
    get("#slot-cancel").onclick = () => { reset(); input.focus(); };
    input.addEventListener("input",()=>selectedName=undefined);
    form.onsubmit = event => {
        event.preventDefault();
        const name = selectedName ?? input.value.trim();
        if (!name || /[\\/]/.test(name)) {
            warn(local("Bitte einen Namen ohne Schrägstriche eingeben.","Enter a name without slashes.","Inserisci un nome senza barre.","Entrez un nom sans barre oblique.","Escribe un nombre sin barras.","Voer een naam zonder schuine strepen in."));
            input.focus();
            return;
        }
        if (!names.includes(name)) return void write(name,false);
        warning.hidden = true;
        form.inert = list.inert = true;
        question.hidden = false;
        question.querySelector("p").textContent = local("Bisherigen Spielstand ersetzen?", "Replace the existing save?", "Sostituire il salvataggio?", "Remplacer cette sauvegarde ?", "¿Reemplazar la partida?", "Spel overschrijven?") + "  “" + slotLabel(name) + "”";
        get("#slot-overwrite").onclick = () => write(name,true);
        get("#slot-cancel").focus();
    };
    panel.scrollTop = 0;
}

// A4: when "save and leave" fails because the storage is full, offer the
// delete list inside that dialog. The game keeps running meanwhile.
export function offerCleanup(dialog, sync) {
    dialog.querySelector(".slot-cleanup")?.remove();
    if (failureKind !== "full") return;
    engine = sync;
    const section = document.createElement("section");
    section.className = "save-slots slot-cleanup";
    section.innerHTML = `<h3>${local("Platz schaffen","Free up space","Libera spazio","Libérer de l’espace","Liberar espacio","Ruimte vrijmaken")}</h3>
        <p role="status" hidden></p>${confirmMarkup()}<div class="slot-list"></div>`;
    dialog.querySelector("footer").before(section);
    const list = section.querySelector(".slot-list"), note = section.querySelector("[role=status]");
    const busy = on => { list.inert = on; };
    const warn = message => { note.textContent = message; note.hidden = false; };
    const fill = () => buildList(list, sync, {saving:false, pick:null, ask: (entry, opener) => {
        note.hidden = true;
        confirmDelete(section, sync, entry, opener, {busy, warn, done: () => {
            const index = [...list.querySelectorAll(".slot-row")].findIndex(row => row.dataset.name === entry.name);
            fill();
            focusRow(list, Math.max(0, index), dialog.querySelector("#save-leave"));
            warn(local("Spielstand gelöscht. Jetzt erneut speichern.","Save deleted. Now save again.","Salvataggio eliminato. Ora salva di nuovo.","Sauvegarde supprimée. Enregistrez à nouveau.","Partida borrada. Vuelve a guardar.","Spel verwijderd. Sla nu opnieuw op."));
        }});
    }});
    fill();
}
