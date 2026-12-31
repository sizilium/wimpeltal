import { cleanPlayerName } from "./profile-sync.js";
import { localText } from "./locales.js";
import { portraitByIndex } from "./avatar.js";

const copy = {
    online:["Online","Online","Online","En ligne","En línea","Online"],
    away:["Offline","Offline","Offline","Hors ligne","Sin conexión","Offline"],
    chat:["Chat","Chat","Chat","Discussion","Chat","Chat"],
    message:["Nachricht","Message","Messaggio","Message","Mensaje","Bericht"],
    send:["Senden","Send","Invia","Envoyer","Enviar","Versturen"],
    plain:["Nur Text","Text only","Solo testo","Texte uniquement","Solo texto","Alleen tekst"],
    friends:["Freunde","Friends","Amici","Amis","Amigos","Vrienden"],
    incoming:["Freundschaftsanfragen","Friend requests","Richieste di amicizia","Demandes d’amitié","Solicitudes de amistad","Vriendschapsverzoeken"],
    outgoing:["Angefragt","Pending","In attesa","En attente","Pendientes","In afwachting"],
    invites:["Spieleinladungen","Game invitations","Inviti a giocare","Invitations à jouer","Invitaciones a jugar","Speluitnodigingen"],
    minimum:["Spieler suchen · ab 3 Zeichen","Find players · 3+ characters","Cerca giocatori · min. 3 caratteri","Chercher un joueur · 3 caractères min.","Buscar jugadores · mín. 3 letras","Spelers zoeken · min. 3 tekens"],
    empty:["Kein Treffer. Prüfe den Namen.","No results. Check the name.","Nessun risultato. Verifica il nome.","Aucun résultat. Vérifiez le nom.","Sin resultados. Comprueba el nombre.","Geen resultaten. Controleer de naam."],
    request:["Anfragen","Add friend","Aggiungi","Ajouter","Añadir","Toevoegen"],
    accept:["Annehmen","Accept","Accetta","Accepter","Aceptar","Accepteren"],
    decline:["Ablehnen","Decline","Rifiuta","Refuser","Rechazar","Weigeren"],
    withdraw:["Zurückziehen","Withdraw","Ritira","Retirer","Retirar","Intrekken"],
    invite:["Einladen","Invite","Invita","Inviter","Invitar","Uitnodigen"],
    sent:["Eingeladen","Invited","Invitato","Invitation envoyée","Invitado","Uitgenodigd"],
    join:["Mitspielen","Join","Partecipa","Rejoindre","Unirse","Meedoen"],
    remove:["Freund entfernen","Remove friend","Rimuovi amico","Retirer de mes amis","Eliminar amigo","Vriend verwijderen"],
    confirm:["Entfernen","Remove","Rimuovi","Retirer","Eliminar","Verwijderen"],
    cancel:["Abbrechen","Cancel","Annulla","Annuler","Cancelar","Annuleren"],
    missing:["Nicht mehr verfügbar. Bitte erneut suchen.","No longer available. Search again.","Non più disponibile. Ripeti la ricerca.","Indisponible. Relancez la recherche.","Ya no está disponible. Vuelve a buscar.","Niet meer beschikbaar. Zoek opnieuw."],
    conflict:["Bitte prüfe die offenen Anfragen und Partien.","Check pending requests and matches.","Controlla le richieste e le partite aperte.","Vérifiez les demandes et parties en cours.","Revisa las solicitudes y partidas pendientes.","Controleer openstaande verzoeken en partijen."],
    limited:["Bitte kurz warten und erneut versuchen.","Wait a moment and try again.","Attendi e riprova.","Patientez et réessayez.","Espera y vuelve a intentarlo.","Wacht even en probeer opnieuw."],
    auth:["Bitte erneut anmelden.","Sign in again.","Accedi di nuovo.","Reconnectez-vous.","Vuelve a iniciar sesión.","Meld je opnieuw aan."],
    invalid:["Bitte den Spielernamen prüfen.","Check the player name.","Controlla il nome del giocatore.","Vérifiez le nom du joueur.","Comprueba el nombre del jugador.","Controleer de spelersnaam."],
    offline:["Verbindung prüfen und erneut versuchen.","Check your connection and try again.","Controlla la connessione e riprova.","Vérifiez la connexion et réessayez.","Comprueba la conexión y vuelve a intentarlo.","Controleer je verbinding en probeer opnieuw."]
};

export const text = key => localText(...(copy[key] ?? []));
function make(tag,label,style) {
    const node = document.createElement(tag);
    if (style) node.className = style;
    if (label) node.textContent = label;
    return node;
}

// Profile panels are rebuilt on language and profile changes. Keep no global
// references to the old account or any of its search results.
document.addEventListener("wimpeltal-friends",event=>{
    for (const panel of document.querySelectorAll(".friends"))
        if (!panel.parentElement.closest("[hidden]")) panel.refresh?.(event.detail);
});

export function friendName(person) {
    return person.name || "#" + person.id.slice(0,5);
}

export function friendPortrait(sheets,person,open) {
    const button = make("button",null,"friend-chat");
    button.type = "button";
    button.friendId = person.id;
    button.dataset.online = !!person.online;
    if (person.unread) button.dataset.unread = person.unread;
    button.title = [text("chat"),friendName(person),text(person.online ? "online" : "away"),person.unread || ""].filter(Boolean).join(" · ");
    button.setAttribute("aria-label",button.title);
    button.setAttribute("aria-haspopup","dialog");
    button.append(portraitByIndex(sheets,person.avatar));
    button.onclick = () => open(person,button);
    return button;
}

export function friendsUI({sheets,request,invite,join,chat,lobby=false}) {
    const root = make("section",null,"friends");
    const heading = make("strong",text("friends"));
    const status = make("small",null,"friends-status");
    status.setAttribute("role","status");
    const groups = {};
    let snapshot = {}, results = [], removal, busy = false, revision = 0;
    let search, timer, queryVersion = 0, listWarning;
    if (!lobby) root.append(heading);
    function group(key) {
        groups[key] = make("div",null,"friends-" + key);
        root.append(groups[key]);
    }
    if (!lobby || lobby === "setup") group("invites");
    if (!lobby) {
        group("incoming");
        queueMicrotask(()=> {
            const name = root.closest(".game-profile")?.querySelector("#profile-name");
            name?.addEventListener("input",event => {
                if (!event.isComposing) validateName();
            });
        });
        const form = make("form");
        search = make("input");
        search.id = "friend-query";
        search.type = "search";
        search.maxLength = 24;
        search.autocomplete = "off";
        search.spellcheck = false;
        search.required = true;
        search.placeholder = text("minimum");
        search.setAttribute("aria-label",search.placeholder);
        search.enterKeyHint = "search";
        form.append(search);
        root.append(form);
        group("results");
        group("outgoing");
        // Searching never locks invitations or the next keystroke. An old
        // response must not restore cleared results or undo a newer list.
        async function find() {
            clearTimeout(timer);
            const query = search.value.trim();
            if (!root.isConnected || root.closest("[hidden]") || [...query].length < 3) return;
            const token = ++queryVersion;
            try {
                const data = await request("search",query);
                if (token !== queryVersion || !root.isConnected) return;
                results = data.results ?? [];
                filterKnown();
                status.textContent = results.length ? "" : text("empty");
                render();
            } catch (error) {
                if (token === queryVersion) status.textContent = text(error.message) || text("offline");
            }
        }
        search.oninput = event => {
            clearTimeout(timer);
            listWarning = null;
            queryVersion++;
            results = [];
            groups.results.replaceChildren();
            status.textContent = "";
            if (!event.isComposing) validateName();
            if (!event.isComposing && [...search.value.trim()].length >= 3)
                timer = setTimeout(find,400);
        };
        form.onsubmit = event => {
            event.preventDefault();
            const query = search.value.trim();
            if ([...query].length < 3) status.textContent = text("minimum");
            else find();
        };
    }
    root.append(status);
    group("list");

    function row(person,groupName) {
        const row = make("div",null,"friend-row");
        // An invitation can replace a friend row, or come from a former teammate.
        const contact = groupName === "list" ? person :
            groupName === "invites" && snapshot.friends?.find(p=>p.id === person.id);
        const portrait = chat && contact
            ? friendPortrait(sheets,contact,(peer,button)=>{ if (!busy) chat(peer,button); })
            : portraitByIndex(sheets,person.avatar);
        const suffix = "#" + person.id.slice(0,5);
        const label = make("bdi",friendName(person));
        if (groupName === "results" && results.some(p=>p.id !== person.id && p.name === person.name))
            label.append(make("small",suffix));
        row.append(portrait,label);
        function button(action,key=action,icon="") {
            const name = text(key);
            const control = make("button",icon || name);
            control.type = "button";
            control.dataset.friend = action;
            control.title = name;
            control.setAttribute("aria-label",name + " · " + label.textContent);
            control.onclick = () => {
                if (busy) return;
                if (action === "remove" || action === "cancel") {
                    removal = action === "remove" ? person.id : null;
                    render();
                    groups.list.querySelector('[data-friend=confirm]')?.focus();
                } else perform(action === "confirm" ? "remove" : action,person.id);
            };
            row.append(control);
        }
        switch (groupName) {
        case "results": button("request"); break;
        case "incoming": button("accept"); button("decline","decline","×"); break;
        case "outgoing": button("decline","withdraw"); break;
        case "invites": button("join"); button("dismiss","decline","×"); break;
        case "list":
            if (removal === person.id) {
                button("confirm");
                button("cancel","cancel","×");
            } else {
                if (snapshot.sent?.some(p=>p.id === person.id)) row.append(make("small",text("sent")));
                else if (!snapshot.invites?.some(p=>p.id === person.id)) button("invite");
                if (!lobby) button("remove","remove","×");
            }
        }
        return row;
    }

    function render() {
        for (const [key,group] of Object.entries(groups)) {
            const people = key === "list"
                ? snapshot.friends?.filter(p=>!groups.invites || !snapshot.invites?.some(other=>other.id===p.id))
                : key === "results" ? results : snapshot[key];
            group.replaceChildren();
            if (!people?.length) continue;
            if (lobby && key === "list") group.append(heading);
            if (copy[key]) group.append(make("strong",text(key)));
            for (const person of people) group.append(row(person,key));
        }
        root.hidden = !!lobby && !root.querySelector(".friend-row") && !status.textContent;
    }

    function filterKnown() {
        const known = new Set([snapshot.friends,snapshot.incoming,snapshot.outgoing].flat().map(p=>p?.id));
        results = results.filter(p=>!known.has(p.id));
    }

    function update(data) {
        if (!data?.friends) return;
        snapshot = data;
        filterKnown();
        if (!data.friends.some(p=>p.id===removal)) removal = null;
        render();
    }

    function validateName(sending = false) {
        const name = root.closest(".game-profile")?.querySelector("#profile-name");
        if (!name) return false;
        const missing = (sending || !!search.value.trim()) && !cleanPlayerName(name.value);
        name.setCustomValidity(missing ? text("invalid") : "");
        if (missing) name.setAttribute("aria-invalid","true");
        else name.removeAttribute("aria-invalid");
        if (missing && sending) {
            name.focus();
            name.reportValidity();
        }
        return !missing;
    }

    async function perform(action,id) {
        if (busy || (action === "request" && !validateName(true))) return;
        revision++;
        listWarning = null;
        const currentQuery = queryVersion;
        busy = true;
        status.textContent = "";
        // A profile invite closes the parent menu. Its own aria-busy lock
        // would block that navigation, so lock only these controls.
        root.classList.add("friends-pending");
        try {
            const data = await (action === "invite" ? invite(id) : action === "join" ? join(id) : request(action,id));
            if (action === "request" && currentQuery === queryVersion) {
                queryVersion++;
                search.value = "";
                validateName();
                results = [];
            }
            update(data);
        } catch (error) {
            status.textContent = text(error.message) || text("offline");
            root.hidden = false;
        } finally {
            busy = false;
            root.classList.remove("friends-pending");
        }
    }
    root.refresh = async data => {
        if (busy) return;
        const token = ++revision;
        try {
            const next = data?.friends ? data : await request("list");
            if (token !== revision) return;
            if (listWarning && status.textContent === listWarning) status.textContent = "";
            listWarning = null;
            if (JSON.stringify(next) !== JSON.stringify(snapshot)) update(next);
        } catch (error) {
            if (token === revision) {
                listWarning = status.textContent = text(error.message) || text("offline");
                root.hidden = false;
            }
        }
    };
    root.hidden = lobby;
    root.refresh();
    return root;
}
