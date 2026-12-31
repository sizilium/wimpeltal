import { copyCode } from "./copy-code.js";
import { revealMenuSection } from "./touch-ui.js";
import { leaveProfile } from "./storage.js";
import { codeProblem, transferProfile, providers, startSignIn, connect, credential, disconnect, pair, remaining, syncCurrentGame, syncStatus } from "./save-sync.js";
export function syncPanel(el, text, signal, signInNotice) {
    const panel = el("section"), content = el("div"), message = el("small");
    panel.className = "save-sync";
    const label = text("Spielstände synchronisieren","Sync saved games","Sincronizza salvataggi","Synchroniser les parties","Sincronizar partidas","Spellen synchroniseren");
    panel.setAttribute("aria-label",label);
    const auth=el("div");
    auth.className="profile-auth";
    panel.append(auth,content,message);
    const names={google:"Google",microsoft:"Microsoft",discord:"Discord",apple:"Apple",steam:"Steam"};
    const notices={
        taken:text("Konto schon vergeben. Bitte ein anderes wählen.","This account is linked to another profile.","Account già collegato a un altro profilo.","Ce compte est lié à un autre profil.","Esta cuenta está vinculada a otro perfil.","Dit account is gekoppeld aan een ander profiel."),
        error:text("Anmeldung fehlgeschlagen. Bitte erneut versuchen.","Sign-in failed. Try again.","Accesso non riuscito","Échec de connexion","Error de inicio de sesión","Aanmelden mislukt")
    };
    let offer=signInNotice?.ticket ? signInNotice : null;
    if (offer) signInNotice=null;
    let authGeneration=0;
    async function renderAuth(owner, refresh=false) {
        const generation=++authGeneration;
        if (!refresh) {
            auth.replaceChildren();
            if (notices[signInNotice]) auth.append(el("small",notices[signInNotice]));
            signInNotice=null;
        }
        let list;
        if (!refresh) panel.classList.toggle("checking-auth", !!owner);
        try { list=await providers(); }
        catch (error) {
            // A retired device can no longer complete the usual sync-before-
            // logout. Only an authenticated rejection permits a fresh scope.
            if (error.message==="invalid" && owner && owner===credential() && !signal.aborted &&
                    generation===authGeneration) {
                auth.replaceChildren();
                hide();
                content.replaceChildren(el("small",text(
                    "Zugang ungültig. Bei Neuanmeldung bleiben lokale Daten im alten Profil.",
                    "Access revoked. Signing in again leaves local data in the old profile.",
                    "Accesso revocato. I dati locali rimangono nel vecchio profilo.",
                    "Accès révoqué. Les données locales restent dans l’ancien profil.",
                    "Acceso revocado. Los datos locales quedan en el perfil anterior.",
                    "Toegang ingetrokken. Lokale gegevens blijven in het oude profiel.")));
                button("reset",text("Neu anmelden","Sign in again","Accedi di nuovo","Se reconnecter","Volver a acceder","Opnieuw aanmelden"),()=>{
                    if (owner!==credential()) return;
                    leaveProfile();
                    location.reload();
                },false);
                note();
            }
            return;
        }
        finally {
            if (generation===authGeneration) panel.classList.remove("checking-auth");
        }
        if (signal.aborted || generation!==authGeneration || owner!==credential()) return;
        if (owner && Array.isArray(list.linked)) {
            if (!list.linked.length && !content.querySelector(".code-identity")) {
                const status=el("small",text("Mit Code verbunden","Connected by code","Connessione con codice",
                    "Connexion par code","Conectado con código","Verbonden via code"));
                status.className="code-identity";
                content.prepend(status);
            } else if (list.linked.length) content.querySelector(".code-identity")?.remove();
        }
        if (!list.available?.length) return;
        // Keep code access if the linked provider is unavailable on this server.
        const signedIn=owner && Object.keys(names).some(p=>list.available.includes(p) && list.linked?.includes(p));
        if (refresh) {
            if (busy || (!signedIn && auth.querySelector("[data-provider]"))) return;
            auth.replaceChildren();
        }
        if (signedIn) {
            hide();
            content.querySelectorAll("[data-sync=pair],[data-sync=show]").forEach(b=>b.remove());
            panel.prepend(auth);
            if (!more.querySelector(".transfer-profile")) transferForm(more);
        } else if (window.self!==window.top) {
            const link=el("a",text("Zur Anmeldung in neuem Tab öffnen","Open a new tab to sign in","Apri una nuova scheda per accedere","Ouvrir un onglet pour se connecter","Abrir otra pestaña para iniciar sesión","Open een nieuw tabblad om in te loggen"));
            link.href=location.pathname;
            link.target="_blank";
            link.rel="noopener";
            auth.append(link);
            return;
        }
        // Keep an active code entry in place if providers arrived late.
        if (!owner && !busy && !content.contains(document.activeElement) && !content.querySelector("input")?.value) {
            const codes=el("details");
            codes.className="profile-codes";
            codes.append(el("summary",text("Mit Gerätecode spielen","Use a device code","Usa un codice dispositivo","Utiliser un code d’appareil","Usar código de dispositivo","Apparaatcode gebruiken")),...content.children);
            content.append(codes);
            codes.ontoggle=()=>{
                if (!codes.open && codes.isConnected) {
                    const input=codes.querySelector("input");
                    input.value="";
                    input.oninput();
                    input.inputMode="numeric";
                    input.placeholder=input.dataset.hint;
                    input.setAttribute("aria-label",input.placeholder);
                    codes.querySelector("[data-sync=restore]").hidden=false;
                }
            };
        }
        if (!signedIn) auth.append(el("strong",owner
            ? text("Anmeldung verknüpfen","Link a sign-in","Collega accesso","Associer un compte","Vincular cuenta","Aanmelding koppelen")
            : text("Anmelden","Sign in","Accedi","Se connecter","Iniciar sesión","Aanmelden")));
        for (const provider of Object.keys(names)) {
            if (!list.available.includes(provider)) continue;
            const saved=list.linked?.includes(provider);
            if (signedIn && !saved) continue;
            const name=names[provider];
            const b=el("button",saved ? text(
                `Mit ${name} verknüpft`,`Linked to ${name}`,`Collegato a ${name}`,
                `Associé à ${name}`,`Vinculado a ${name}`,`Gekoppeld aan ${name}`) + " ✓" : name);
            b.type="button";
            b.dataset.provider=provider;
            b.disabled=!!saved;
            b.onclick=async()=>{
                if (busy || saved) return;
                busy=true;
                state="busy";
                note();
                try { await startSignIn(provider,owner); }
                catch { busy=false; state="offline"; note(); }
            };
            auth.append(b);
        }
    }
    message.setAttribute("role","status");
    const messages = {
        idle:"",
        seats:text("Zuerst die alte Partie verlassen. Beide Profile dürfen nicht im selben Spielstand sitzen.","Leave the old match first. Both profiles cannot share a save.","Lascia la partita. I due profili non possono essere nello stesso salvataggio.","Quittez la partie. Les deux profils ne peuvent partager une sauvegarde.","Sal de la partida. Los perfiles no pueden compartir partida guardada.","Verlaat het spel. Beide profielen mogen niet samen in een opgeslagen spel zitten."),
        different:text("Nur ein Code-Profil kann übernommen werden. Code oder Anmeldung erneuern.","Only a code profile can be imported. Renew the code or sign in again.","Solo profili con codice. Rinnova il codice o accedi di nuovo.","Profil par code uniquement. Renouvelez le code ou reconnectez-vous.","Solo perfiles con código. Renueva el código o inicia sesión de nuevo.","Alleen een codeprofiel. Vernieuw de code of meld je opnieuw aan."),
        unsent:text("Abmeldung ausstehend. Bitte zuerst online alle Änderungen synchronisieren lassen.","Sign-out paused. Go online to finish syncing changes.","Disconnessione sospesa. Torna online per sincronizzare.","Déconnexion en attente. Revenez en ligne pour synchroniser.","Cierre de sesión pendiente. Conéctate para sincronizar.","Afmelden gepauzeerd. Ga online om te synchroniseren."),
        partial:text("Profil nicht vollständig übertragen. Verbindung prüfen.", "Check your connection to finish syncing the profile.", "Verifica la connessione per completare il profilo.", "Vérifiez la connexion pour terminer la synchronisation.", "Revisa la conexión para sincronizar el perfil.", "Controleer de verbinding om te synchroniseren."),
        done:"",
        pending:"",
        conflict:text("Zwei Versionen. Unter „Spiel laden“ auswählen.", "Choose a version under Load game.", "Scegli una versione in Carica partita.", "Choisissez une version dans Charger.", "Elige una versión en Cargar partida.", "Kies een versie bij Spel laden."),
        busy:"",
        invalid:text("Code falsch oder abgelaufen. Neuen Code anfordern.", "Invalid or expired code. Request a new one.", "Codice errato o scaduto. Richiedine uno nuovo.", "Code erroné ou expiré. Demandez un autre code.", "Código incorrecto o caducado. Pide otro.", "Code onjuist of verlopen. Vraag een nieuwe aan."),
        length:text("Code unvollständig. Gerätecode: 8 Ziffern. Wiederherstellungscode: 24 Zeichen.", "Incomplete code. Device code: 8 digits. Recovery code: 24 characters.", "Codice incompleto. Dispositivo: 8 cifre. Recupero: 24 caratteri.", "Code incomplet. Appareil : 8 chiffres. Secours : 24 caractères.", "Código incompleto. Dispositivo: 8 cifras. Recuperación: 24 caracteres.", "Code onvolledig. Apparaatcode: 8 cijfers. Herstelcode: 24 tekens."),
        letters:text("Tippfehler im Code. 0, 1, I und O kommen darin nicht vor.", "Typing error in the code. It never contains 0, 1, I or O.", "Errore di battitura. Il codice non contiene mai 0, 1, I e O.", "Faute de frappe. Le code ne contient jamais 0, 1, I ni O.", "Error al escribir. El código nunca contiene 0, 1, I ni O.", "Typfout in de code. 0, 1, I en O komen er niet in voor."),
        limited:text("Bitte später erneut versuchen","Try again later","Riprova più tardi","Réessayez plus tard","Vuelve a intentarlo más tarde","Probeer het later opnieuw"),
        secure:text("Spiel über HTTPS öffnen.", "Open the game over HTTPS.", "Apri il gioco con HTTPS.", "Ouvrez le jeu en HTTPS.", "Abre el juego con HTTPS.", "Open het spel via HTTPS."),
        quota:text("Speicher voll. Alte Spielstände prüfen.", "Storage full. Review old saves.", "Spazio esaurito. Controlla i salvataggi.", "Stockage plein. Vérifiez les sauvegardes.", "Espacio lleno. Revisa las partidas.", "Opslag vol. Controleer oude spellen."),
        format:text("Ungültiger Spielstand. Andere Sicherung wählen.", "Invalid save. Choose a different backup.", "Salvataggio non valido. Scegline un altro.", "Sauvegarde invalide. Choisissez-en une autre.", "Partida no válida. Elige otra copia.", "Ongeldig spel. Kies een andere kopie."),
        offline:text("Verbindung prüfen und erneut versuchen.", "Check your connection and try again.", "Controlla la connessione e riprova.", "Vérifiez la connexion et réessayez.", "Comprueba la conexión e inténtalo de nuevo.", "Controleer de verbinding en probeer opnieuw."),
        changed:"",
    };
    let busy=false, state=syncStatus(), timer, expire, linked=credential(), secret, more;
    function note() {
        const wait = remaining();
        message.textContent = content.querySelector("[data-sync=reset]") ? "" : wait ? (messages[state] || messages.limited)+" · "+wait+" s" : (messages[state] ?? messages.offline);
        // Provider buttons can also live under More. Their linked state survives sync events.
        for (const button of content.querySelectorAll("button[data-sync]")) {
            button.disabled = busy || (wait>0 && button.dataset.network==="1");
        }
        clearTimeout(timer);
        if (wait && !signal.aborted) timer=setTimeout(note,500);
    }
    function hide() {
        clearTimeout(expire);
        secret?.remove();
        secret=null;
        for (const b of content.querySelectorAll("[data-sync=show],[data-sync=pair]")) b.hidden=false;
    }
    function show(value, caption, temporary=false) {
        hide();
        secret=el("div");
        const code=el("code",value.match(/.{1,4}/g).join(" "));
        const copy=el("button");
        copyCode(copy,code,text("Kopieren","Copy","Copia","Copier","Copiar","Kopiëren"));
        secret.append(el("small",caption),code,copy);
        const source=content.querySelector(temporary ? "[data-sync=pair]" : "[data-sync=show]");
        if (!source) { hide(); return; }
        source.hidden=true;
        source.before(secret);
        secret.scrollIntoView({block:"nearest"});
        if (temporary) expire=setTimeout(hide,300000);
    }
    function button(id,title,action,network=true) {
        const b=el("button",title);
        b.type="button";
        b.dataset.sync=id;
        if (network) b.dataset.network="1";
        b.onclick=async()=>{
            if (busy) return;
            if (id==="restore") return action();
            busy=true;
            state="busy";
            note();
            try {
                await action();
                state=syncStatus();
            } catch(e) { state=e.message; }
            finally {
                busy=false;
                if (linked!==credential()) render();
                note();
                if (!signal.aborted && !secret && message.textContent && id!=="cancel") message.scrollIntoView({block:"nearest"});
            }
        };
        const advanced = id==="show" || id==="disconnect";
        (advanced ? more : content).append(b);
        return b;
    }
    function transferForm(parent, flow) {
        const owner=credential();
        const box=el(flow ? "div" : "details");
        box.className="transfer-profile";
        const label=text("Code-Profil übernehmen","Import code profile","Importa profilo con codice","Importer un profil par code","Importar perfil con código","Codeprofiel overnemen");
        box.append(el(flow ? "strong" : "summary",flow ? names[flow.provider]+" · "+label : label));
        const field=el("input");
        if (!flow) {
            codeField(field);
            field.autocomplete="off";
            field.setAttribute("aria-label",text("Alter Geräte- oder Wiederherstellungscode","Old device or recovery code","Vecchio codice dispositivo o recupero","Ancien code d’appareil ou de secours","Código de dispositivo o recuperación anterior","Oude apparaat- of herstelcode"));
            box.ontoggle=()=>{ if (!box.open) { field.value=""; field.oninput(); } };
        }
        box.append(el("small",text(
            "Freunde, Spielstände und Fortschritt ins Anmeldekonto übertragen? Das Code-Profil entfällt. Seine Geräte werden abgemeldet.",
            "Move friends, saves and progress to the sign-in account? The code profile will be removed and its devices signed out.",
            "Trasferire amici, salvataggi e progressi? Il profilo con codice verrà eliminato e i dispositivi disconnessi.",
            "Transférer amis, sauvegardes et progression ? Le profil par code sera supprimé et ses appareils déconnectés.",
            "¿Transferir amigos, partidas y progreso? Se eliminará el perfil con código y se cerrarán sus sesiones.",
            "Vrienden, spellen en voortgang overzetten? Het codeprofiel verdwijnt en de apparaten worden afgemeld.")));
        // Keep the action beside the input even when the keyboard covers half the dialog.
        if (!flow) box.append(el("small",field.getAttribute("aria-label")),field);
        const code=()=>field.value.toUpperCase().replace(/[\s-]/g,"");
        const move=button("transfer",label,()=>{
            if (!flow) checkCode(code());
            return transferProfile(owner,flow ? {ticket:flow.ticket} : {source:code()});
        });
        field.oninput=()=>{ if (!flow) { clearProblem(); showAction(field,move,!!field.value.trim()); } };
        field.oninput();
        box.append(move);
        if (flow) box.append(button("decline",text("Abbrechen","Cancel","Annulla","Annuler","Cancelar","Annuleren"),()=>{
            offer=null;
            render();
        },false));
        parent.append(box);
    }
    function showAction(input, action, visible) {
        if (action.hidden === !visible) return;
        action.hidden = !visible;
        if (visible && input === document.activeElement) revealMenuSection(input,action,"instant");
    }
    // The letters stay visible: a hidden code of 24 characters cannot be checked for typing errors.
    function codeField(input) {
        input.type="text";
        input.maxLength=64;
        input.spellcheck=false;
        input.setAttribute("autocapitalize","characters");
        input.setAttribute("autocorrect","off");
    }
    function checkCode(value, recoveryOnly) {
        const problem=codeProblem(value,recoveryOnly);
        if (problem) throw Error(problem);
    }
    function clearProblem() {
        if (!["length","letters","invalid"].includes(state)) return;
        state="idle";
        note();
    }
    function render() {
        linked=credential();
        panel.prepend(auth);
        if (offer && offer.owner===linked) {
            content.replaceChildren();
            transferForm(content,offer);
            return;
        }
        renderAuth(linked);
        hide();
        content.replaceChildren();
        if (!linked) {
            button("create",text("Neues Online-Profil erstellen","Create online profile","Crea profilo online","Créer un profil en ligne","Crear perfil en línea","Onlineprofiel maken"), async()=>{
                await connect();
                render();
                if (!signal.aborted && linked) await issuePin();
            });
            const input=el("input");
            codeField(input);
            input.inputMode="numeric";
            input.autocomplete="one-time-code";
            input.enterKeyHint="go";
            input.dataset.hint=input.placeholder=text("Gerätecode (8 Ziffern)","Device code (8 digits)","Codice dispositivo (8 cifre)","Code appareil (8 chiffres)","Código (8 cifras)","Apparaatcode (8 cijfers)");
            input.setAttribute("aria-label",input.placeholder);
            content.append(input);
            const join=button("join",text("Verbinden","Connect","Connetti","Associer","Conectar","Verbinden"),()=>{
                // A refused code stays in the field so that it can be corrected.
                checkCode(input.value,input.inputMode==="text");
                return connect(input.value);
            });
            const restore=button("restore",text("Wiederherstellungscode verwenden","Use recovery code","Usa codice di recupero","Utiliser un code de secours","Usar código de recuperación","Herstelcode gebruiken"),()=>{
                input.value="";
                input.oninput();
                input.inputMode="text";
                input.placeholder=text("Wiederherstellungscode","Recovery code","Codice di recupero","Code de secours","Código de recuperación","Herstelcode");
                input.setAttribute("aria-label",input.placeholder);
                restore.hidden=true;
                input.focus();
            },false);
            input.oninput=()=>{
                clearProblem();
                showAction(input,join,!!input.value.trim());
                join.disabled=busy || remaining()>0;
            };
            input.oninput();
            input.onkeydown=e=>{ if(e.key==="Enter") { e.preventDefault(); join.click(); } };
        } else {
            button("pair",text("Auf anderem Gerät anmelden …","Sign in on another device…","Accedi su un altro dispositivo…","Se connecter sur un autre appareil…","Iniciar sesión en otro dispositivo…","Aanmelden op een ander apparaat…"),issuePin);
            more=el("details");
            more.append(el("summary",text("Weitere Optionen","More options","Altre opzioni","Autres options","Más opciones","Meer opties")));
            more.ontoggle=({currentTarget:section})=>{
                if (!section.isConnected) return;
                if (section.open) return refreshLinks();
                if (section.contains(secret)) hide();
                const transfer=section.querySelector("details.transfer-profile[open]");
                if (transfer) transfer.open=false;
            };
            content.append(more);
            if (!auth.querySelector("small")) more.append(auth);
            button("show",text("Wiederherstellungscode sichern","Save recovery code","Salva codice di recupero","Conserver le code de secours","Guardar código de recuperación","Herstelcode bewaren"),backup,false);
            button("disconnect",text("Abmelden","Sign out","Esci","Se déconnecter","Cerrar sesión","Afmelden"),()=>{
                hide();
                const ask=text("Zurück mit verknüpftem Konto oder Code. Jetzt abmelden?","Sign back in with a linked account or code. Sign out?","Per rientrare serve un account collegato o un codice. Uscire?","Retour avec un compte associé ou un code. Se déconnecter ?","Para volver necesitas una cuenta vinculada o un código. ¿Cerrar sesión?","Terug met gekoppeld account of code. Afmelden?");
                ++authGeneration;
                panel.classList.remove("checking-auth");
                auth.replaceChildren();
                content.replaceChildren(el("small",ask));
                button("cancel",text("Abbrechen","Cancel","Annulla","Annuler","Cancelar","Annuleren"),render,false);
                button("confirm",text("Abmelden","Sign out","Esci","Se déconnecter","Cerrar sesión","Afmelden"),disconnect,false);
            },false);
        }
        note();
    }
    // A second device may have linked this same profile since the panel opened.
    function refreshLinks() {
        if (offer || document.hidden || signal.aborted || busy || !linked || linked!==credential() ||
            !content.contains(more) || panel.classList.contains("checking-auth") ||
            auth.querySelector("[data-provider]:disabled")) return;
        renderAuth(linked,true);
    }
    document.addEventListener("visibilitychange",refreshLinks,{signal});
    window.addEventListener("online",refreshLinks,{signal});
    async function issuePin() {
        const owner=credential();
        const pin=await pair();
        if (owner===credential() && !signal.aborted && content.querySelector("[data-sync=pair]"))
            show(pin,text("Auf dem anderen Gerät eingeben · einmalig, 5 Min.","Enter on other device · once, 5 min","Inserisci sull’altro dispositivo · una volta, 5 min","À saisir sur l’autre appareil · une fois, 5 min","Introduce en el otro dispositivo · un uso, 5 min","Op ander apparaat invoeren · eenmalig, 5 min"),true);
    }
    function backup() {
        if (linked===credential()) show(linked,text("Wiederherstellungscode · geheim halten","Private player code · keep safe","Codice privato · conservalo","Code joueur privé · à conserver","Código privado · guárdalo","Privéspelerscode · veilig bewaren"));
    }
    if (linked && !remaining()) syncCurrentGame().catch(e=>{
        if (!signal.aborted && linked===credential()) { state=e.message; note(); }
    });
    signal.addEventListener("abort",()=>{ clearTimeout(timer); hide(); },{once:true});
    document.addEventListener("wimpeltal-sync",()=>{
        if (busy) return;
        state=syncStatus();
        if (linked!==credential()) render();
        else note();
    },{signal});
    render();
    return panel;
}
