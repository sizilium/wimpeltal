import { goods } from "./distribution.js";
import { goodIcon, sprite, types } from "./construction.js";
import { multiplayerName, playerPortrait } from "./avatar.js";

const languages = ["de","en","it","fr","es","nl","pt","pl","tr","sv", "zh", "hi", "ar"];
const messages = {
    need:["Ein Verbündeter braucht ebenfalls einen Händler.","An ally also needs a merchant.","Anche un alleato deve avere un mercante.","Un allié doit aussi avoir un marchand.","Un aliado también necesita un mercader.","Een bondgenoot heeft ook een handelaar nodig.","Um aliado também precisa de um mercador.","Sojusznik również musi mieć kupca.","Bir müttefikin de tüccarı olmalı.","En allierad behöver också en handlare.","盟友也需要一名商人。","सहयोगी के पास भी व्यापारी होना चाहिए।","يحتاج الحليف أيضًا إلى تاجر."],
    send:["Esel losschicken","Send donkey","Invia asino","Envoyer l’âne","Enviar burro","Ezel sturen","Enviar burro","Wyślij osła","Eşeği gönder","Skicka åsnan","派出驴子","गधा भेजें","إرسال الحمار"],
    once:["Einmal senden","Send once","Invia una volta","Envoi unique","Enviar una vez","Eenmalig sturen","Enviar uma vez","Wyślij raz","Bir kez gönder","Skicka en gång","发送一次","एक बार भेजें","إرسال مرة واحدة"],
    repeat:["Dauerauftrag","Repeat delivery","Invio ricorrente","Envoi régulier","Envío periódico","Vaste levering","Envio recorrente","Stałe zlecenie","Sürekli sipariş","Stående order","定期送货","बार-बार भेजें","توصيل متكرّر"],
    stop:["Stoppen","Stop","Ferma","Arrêter","Detener","Stoppen","Parar","Zatrzymaj","Durdur","Stoppa","停止","रोकें","إيقاف"],
    waiting:["Ausstehend","Waiting","In attesa","En attente","Pendiente","In afwachting","Aguardando","Oczekuje","Bekliyor","Väntar","等待中","प्रतीक्षा","في الانتظار"],
    transit:["Unterwegs","In transit","In viaggio","En route","En camino","Onderweg","A caminho","W drodze","Yolda","På väg","运输中","रास्ते में","في الطريق"],
    received:["Beim Händler","At the merchant","Dal mercante","Chez le marchand","En el puesto","Bij de handelaar","No mercador","U kupca","Tüccarda","Hos handlaren","已到商人处","व्यापारी के पास","عند التاجر"],
    paused:["Auftrag pausiert","Order paused","Ordine in pausa","Commande en pause","Pedido en pausa","Levering gepauzeerd","Pedido em pausa","Zlecenie wstrzymane","Sipariş duraklatıldı","Order pausad","订单已暂停","आदेश रुका है","الطلب متوقف مؤقتًا"],
    next:["Nächste Ladung","Next load","Prossimo carico","Prochain envoi","Próxima carga","Volgende lading","Próxima carga","Następny ładunek","Sonraki yük","Nästa last","下一批货物","अगली खेप","الحمولة التالية"],
    backhaul:["Rückladung","Return cargo","Carico di ritorno","Fret de retour","Carga de vuelta","Retourvracht","Carga de volta","Ładunek powrotny","Dönüş yükü","Returlast","回程货物","वापसी का सामान","حمولة العودة"],
    resupply:["Wartet auf Nachschub","Waiting for supplies","In attesa di scorte","En attente de provisions","Esperando suministros","Wacht op voorraad","Aguardando suprimentos","Czeka na zapasy","Malzeme bekleniyor","Väntar på varor","等待补给","आपूर्ति की प्रतीक्षा","بانتظار الإمدادات"],
    player:["Spieler","Player","Giocatore","Joueur","Jugador","Speler","Jogador","Gracz","Oyuncu","Spelare","玩家","खिलाड़ी","لاعب"],
    Disconnected:["Verbinde den Händler mit deiner Burg oder einem Lager.","Connect the merchant to your castle or a warehouse.","Collega il mercante al castello o a un magazzino.","Reliez le marchand au château ou à un entrepôt.","Conecta el puesto a tu castillo o a un almacén.","Verbind de handelaar met je kasteel of een pakhuis.","Ligue o mercador ao castelo ou a um armazém.","Połącz kupca z zamkiem lub magazynem.","Tüccarı kalene veya bir depoya bağla.","Anslut handlaren till din borg eller ett lager.","将商人和主堡或仓库连接起来。","व्यापारी को किले या गोदाम से जोड़ें।","اربط التاجر بقلعتك أو بمستودع."],
    Busy:["Bitte kurz warten.","Please wait.","Attendi un momento.","Patientez un instant.","Espera un momento.","Even geduld.","Aguarde um instante.","Zaczekaj chwilę.","Lütfen bekle.","Vänta lite.","请稍候。","कृपया रुकें।","انتظر قليلًا."],
    pack:["Ladung","Cargo","Carico","Chargement","Carga","Lading","Carga","Ładunek","Yük","Last","货物","सामान","الحمولة"],
    recipient:["Empfänger","Recipient","Destinatario","Destinataire","Destinatario","Ontvanger","Destinatário","Odbiorca","Alıcı","Mottagare","接收人","प्राप्तकर्ता","المستلم"],
    remove:["Entfernen","Remove","Rimuovi","Retirer","Quitar","Verwijderen","Remover","Usuń","Çıkar","Ta bort","移除","हटाएँ","إزالة"],
    home:["Rückweg","Returning","Rientro","Retour","Regreso","Terugweg","Regresso","Powrót","Dönüş","På väg hem","返回中","लौट रहा है","في طريق العودة"],
    Invalid:["Lieferung nicht möglich. Bitte erneut prüfen.","Unable to deliver. Check the shipment.","Consegna impossibile. Controlla la spedizione.","Livraison impossible. Vérifiez l’envoi.","Entrega imposible. Revisa el envío.","Levering mislukt. Controleer de zending.","Entrega impossível. Verifica o envio.","Nie można dostarczyć. Sprawdź przesyłkę.","Teslimat yapılamıyor. Yükü kontrol et.","Kan inte leverera. Kontrollera lasten.","无法送达。请检查货物。","सामान नहीं पहुँच सका। खेप जाँचें।","تعذّر التسليم. تحقّق من الشحنة."],
    Stock:["Zu wenig Vorräte.","Not enough supplies.","Scorte insufficienti.","Réserves insuffisantes.","Faltan provisiones.","Te weinig voorraad.","Provisões insuficientes.","Brak zapasów.","Yetersiz stok.","Otillräckligt förråd.","物资不足。","पर्याप्त सामान नहीं है।","الإمدادات غير كافية."],
    NoPath:["Kein Landweg. Prüfe das Gelände.","No land route. Check the terrain.","Nessun percorso via terra.","Aucun passage terrestre.","No hay ruta terrestre.","Geen route over land.","Sem rota terrestre.","Brak drogi lądowej.","Kara yolu yok.","Ingen landväg.","没有陆路，请检查地形。","ज़मीनी रास्ता नहीं। इलाका जाँचें।","لا طريق بري. تحقّق من التضاريس."],
    Full:["Ziellager voll.","Destination full.","Magazzino pieno.","Entrepôt plein.","Almacén lleno.","Pakhuis vol.","Armazém cheio.","Magazyn pełny.","Depo dolu.","Lagret fullt.","目标仓库已满。","गोदाम में जगह नहीं है।","المستودع المقصود ممتلئ."]
};

function item(tag, cls, text) {
    const el = document.createElement(tag);
    if (cls) el.className = cls;
    if (text) el.textContent = text;
    return el;
}

export function tradePanel(root, id, sheets, t, invoke) {
    const lang = languages.indexOf(document.documentElement.lang);
    const say = key => (messages[key] ?? messages.Invalid)[lang < 0 ? 1 : lang];
    const nameFor = seat => multiplayerName(11+seat) || say("player")+" "+(seat+1);
    const recipients = item("div","trade-targets");
    recipients.setAttribute("role","group");
    recipients.setAttribute("aria-label",say("recipient"));
    const need = item("div","trade-need");
    need.append(sprite(sheets,...types.Merchant.slice(0,2)),item("span","",say("need")));
    const shelf = item("div","trade-stock");
    const caption = item("strong","trade-caption");
    const pack = item("div","trade-pack");
    const trips = item("div","trade-trips");
    const error = item("div","trade-error");
    error.setAttribute("role","alert");
    const send = item("button","trade-send");
    const repeat = item("button","trade-repeat",say("repeat"));
    const actions = item("div","trade-actions");
    actions.append(send,repeat);
    const form = item("div","trade-form");
    form.append(shelf,caption,pack,actions);
    const active = item("div","trade-order");
    const heading = item("div","trade-heading");
    const mode = item("strong"), destination = item("span");
    const stop = item("button","trade-stop",say("stop"));
    heading.append(mode,destination,stop);
    const delivery = item("div","trade-delivery");
    const count = item("div","trade-count");
    count.setAttribute("role","status");
    const units = item("div","trade-units");
    delivery.append(count,units);
    active.append(heading,delivery);
    root.append(active,trips,need,recipients,form,error);
    const label = good => t(...goods[good]);
    let selected, ready = [], pending, previousTrips, data, failure, lastTrips = "", lastTargets = "", lastDelivery = "";
    function notice(key) {
        const text = key ? say(key) : "";
        if (error.textContent !== text) error.textContent = text;
    }
    const choices = [6,7,9,12,10,13,0,1,2,3,4,5,11,14,24,25,26].map(good => {
        const b = item("button");
        const amount = item("span");
        b.dataset.good = good;
        b.append(goodIcon(sheets,good),amount);
        b.onclick = () => {
            if (b.disabled || pending || ready.length >= 6) return;
            ready.push(good);
            failure = null;
            update();
        };
        shelf.append(b);
        return {b,good,amount};
    });
    const slots = Array.from({length:6}, (_,i) => {
        const slot = item("button");
        slot.onclick = () => {
            if (pending) return;
            ready.splice(i,1);
            failure = null;
            update();
        };
        pack.append(slot);
        return slot;
    });
    function update() {
        for (const b of recipients.children) b.disabled = !!pending;
        const left = data.stock.slice(), available = data.limit.slice();
        ready.forEach(good => { --left[good]; --available[good]; });
        for (const {b,amount,good} of choices) {
            const n = Math.max(0,left[good]);
            b.disabled = !!pending || !data.connected || ready.length >= 6 || available[good] <= 0;
            const waiting = !n && available[good] > 0;
            b.classList.toggle("trade-waiting",waiting);
            amount.textContent = String(n);
            b.dataset.tip = label(good) + (waiting ? " · " + say("waiting") + (data.preorder ? "" : " · " + available[good]) : "");
            b.setAttribute("aria-label",b.dataset.tip+" · "+n);
        }
        slots.forEach((slot,i) => {
            const good = ready[i];
            slot.disabled = !!pending || good == null;
            if (slot.dataset.value === String(good)) return;
            slot.dataset.value = String(good);
            slot.replaceChildren();
            slot.setAttribute("aria-label",good == null ? "—" : say("remove")+" · "+label(good));
            if (good != null) slot.append(goodIcon(sheets,good));
        });
        caption.textContent = say("pack")+" · "+ready.length+" / 6";
        send.textContent = pending?.[0] === 26 ? "…" : say(data.planning ? "once" : "send");
        repeat.hidden = !data.planning;
        repeat.textContent = pending?.[0] === 27 ? "…" : say("repeat");
        const missing = ready.some(g => available[g] < 0);
        send.disabled = !selected || !!pending || !ready.length || !data.connected || missing;
        repeat.disabled = send.disabled || !data.preorder && ready.some(g => left[g] < 0);
        if ((failure === "Stock" && !missing) || (failure === "Disconnected" && data.connected)) failure = null;
        notice(!data.connected ? "Disconnected" : missing ? "Stock" : failure);
    }
    function choose(target) {
        selected = target;
        for (const b of recipients.children) b.setAttribute("aria-pressed",String(Number(b.value) === target?.seat));
        failure = null;
    }
    function showOrder(order, away) {
        active.hidden = !order;
        if (!order) return;
        mode.textContent = say(order.repeat ? "repeat" : "pack");
        mode.classList.toggle("trade-recurring",order.repeat);
        destination.hidden = data.trips.some(t => t.own && !t.returning && !t.incoming) &&
            data.targets.filter(x => x.seat === order.seat).length === 1;
        heading.classList.toggle("trade-compact",destination.hidden);
        destination.textContent = "→ " + nameFor(order.seat);
        stop.disabled = !!pending;
        stop.textContent = pending ? "…" : say("stop");
        stop.setAttribute("aria-label",say("stop")+" · "+mode.textContent);
        // A second load can reach the post while the previous one is travelling.
        const key = JSON.stringify([order,away]);
        if (key === lastDelivery) return;
        lastDelivery = key;
        const received = order.state.filter(s => s === 2).length;
        count.replaceChildren(item("strong","",say(away && order.repeat ? "next" : "received")+" · "+received+" / "+order.goods.length));
        units.replaceChildren();
        order.goods.forEach((good,i) => {
            const state = order.state[i];
            const slot = item("span");
            slot.dataset.state = state;
            slot.setAttribute("role","img");
            slot.dataset.tip = label(good)+" · "+say(["waiting","transit","received"][state]);
            slot.setAttribute("aria-label",slot.dataset.tip);
            slot.append(goodIcon(sheets,good));
            units.append(slot);
        });
    }
    function refresh() {
        data = invoke("MerchantView",id);
        if (!data) {
            form.hidden = recipients.hidden = need.hidden = trips.hidden = active.hidden = true;
            notice("Invalid");
            return;
        }
        trips.hidden = false;
        // Ownership of the donkey does not change when it carries a return load.
        const away = data.trips.some(trip => trip.own);
        const busy = data.free <= 0 || !!data.order;
        if (busy) ready = [];
        const key = JSON.stringify(data.targets);
        if (lastTargets !== key) {
            lastTargets = key;
            recipients.replaceChildren();
            for (const target of data.targets) {
                const b = item("button");
                b.value = target.seat;
                b.append(playerPortrait(sheets,11+target.seat),item("span","",nameFor(target.seat)));
                b.onclick = () => { choose(target); invoke("ChoosePartner",id,target.seat); update(); };
                recipients.append(b);
            }
            const previous = data.targets.find(x => selected?.seat === x.seat);
            // Never silently redirect a packed load to a different ally.
            if (selected && !previous) ready = [];
            choose(previous ?? data.targets.find(x => x.seat === data.partner) ?? data.targets[0]);
        }
        need.hidden = busy || !!selected;
        form.hidden = recipients.hidden = busy || !selected;
        root.classList.toggle("trade-parallel",!form.hidden && data.trips.length > 0);
        showOrder(data.order,away);
        if (form.hidden) {
            notice(data.order && !data.connected ? "Disconnected" : data.order?.paused ? "paused" :
                data.order?.shortage ? "resupply" : failure);
        }
        const tripKey = lastTargets + JSON.stringify(data.trips.map(({progress,...rest}) => rest));
        if (lastTrips !== tripKey) {
            lastTrips = tripKey;
            trips.replaceChildren();
            for (const trip of data.trips) {
                const who = 11+trip.seat;
                const line = item("div","trade-trip");
                line.dataset.trip = trip.id;
                const name = (trip.incoming ? "← " : "→ ")+nameFor(trip.seat);
                const title = item("div","trade-route");
                title.append(item("strong","",trip.returning ? say("home") : name));
                if (trip.backhaul) title.append(item("small","",say("backhaul")));
                line.append(playerPortrait(sheets,who),title);
                for (const good of trip.goods) line.append(goodIcon(sheets,good));
                const meter = item("progress");
                meter.max = 100;
                meter.setAttribute("aria-label",name);
                line.append(meter);
                trips.append(line);
            }
        }
        trips.querySelectorAll("progress").forEach((p,i) => p.value = data.trips[i].progress);
        if (!form.hidden) update();
    }
    function submit(op) {
        if (pending || !data) return;
        const target = op === 28 ? [] : invoke("MerchantDestination",id,selected.seat);
        const status = op === 28 ? invoke("StopShipment",id) : !target.length ? "NoPath" :
            invoke(op === 27 ? "RepeatShipment" : "SendShipment",id,...target,ready);
        if (status === "Sent") {
            pending = [op,id,data.position];
            previousTrips = data.trips.filter(t => !t.incoming).map(t => t.id);
            if (op !== 28) pending.push(...target,...ready);
        }
        failure = pending ? null : status;
        refresh();
    }
    send.onclick = () => submit(26);
    repeat.onclick = () => submit(27);
    stop.onclick = () => submit(28);
    function confirmed({detail}) {
        if (!pending || detail.length !== pending.length || pending.some((n,i) => n !== detail[i])) return;
        pending = null;
        refresh();
        if (!data) return;
        // A visitor may be carrying an earlier load, unrelated to this command.
        const failed = detail[0] === 28 ? data.order :
            !data.order && !data.trips.some(t => !t.incoming && !previousTrips.includes(t.id));
        if (!failed && detail[0] !== 28 && !form.hidden) {
            ready = [];
            update();
        }
        if (failed && !error.textContent) {
            failure = "Invalid";
            notice(failure);
        }
    }
    window.addEventListener("wimpeltal-shipment",confirmed);
    refresh();
    const timer = setInterval(refresh,700);
    return () => { clearInterval(timer); window.removeEventListener("wimpeltal-shipment",confirmed); };
}
